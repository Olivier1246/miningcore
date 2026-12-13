using Newtonsoft.Json.Linq;

namespace Miningcore.Blockchain.Zecnero;

/// <summary>
/// One payout cycle against `zecnero-wallet serve`: settle the batches in
/// flight, shield matured mined coins, pay what is due.
///
/// The rules it keeps:
/// - a batch is in the ledger before the wallet is asked, and leaves it only
///   when its outcome is known;
/// - balances are debited when a batch's transaction is final, never before;
/// - a request that got no answer is asked again under the same id, which the
///   wallet answers with the transaction it already built, if any;
/// - a rejected or expired transaction debits nothing: the balances are paid
///   again in a later cycle, under a new id;
/// - an address with a batch in flight when the cycle starts is not paid again
///   in that cycle, since the balances handed in were read before any debit.
/// </summary>
public class ZecneroPayoutCycle
{
    public delegate Task<ZecneroWalletResponse> WalletCall(string method, object parameters, CancellationToken ct);

    public ZecneroPayoutCycle(string poolId, ZecneroPayoutLedger ledger, WalletCall call,
        Func<ZecneroLedgerBatch, Task> persistFinal, Func<DateTime> now, Action<string> info, Action<string> warn)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(poolId);
        ArgumentNullException.ThrowIfNull(ledger);
        ArgumentNullException.ThrowIfNull(call);
        ArgumentNullException.ThrowIfNull(persistFinal);
        ArgumentNullException.ThrowIfNull(now);

        this.poolId = poolId;
        this.ledger = ledger;
        this.call = call;
        this.persistFinal = persistFinal;
        this.now = now;
        this.info = info ?? (_ => { });
        this.warn = warn ?? (_ => { });
    }

    /// <summary>The wallet takes at most 50 payments in one transaction.</summary>
    public const int MaximumPaymentsPerTransaction = 50;

    private readonly string poolId;
    private readonly ZecneroPayoutLedger ledger;
    private readonly WalletCall call;
    private readonly Func<ZecneroLedgerBatch, Task> persistFinal;
    private readonly Func<DateTime> now;
    private readonly Action<string> info;
    private readonly Action<string> warn;

    public async Task RunAsync(ZecneroLedgerPayment[] due, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(due);

        // The wallet only sends when it has scanned to the node's tip.
        ZecneroWalletResponse status;

        try
        {
            status = await call(ZecneroWalletMethods.GetInfo, null, ct);
        }

        catch(ZecneroWalletUnknownOutcomeException ex)
        {
            warn($"Payout deferred: {ex.Message}");
            return;
        }

        if(!status.IsSuccess || status.Result.Value<bool?>("caught_up") != true)
        {
            warn($"Payout deferred: the wallet service is not synced ({status.ErrorKind ?? "catching up"})");
            return;
        }

        var batches = ledger.Load();
        var busy = batches.SelectMany(x => x.Payments).Select(x => x.Address).ToHashSet(StringComparer.Ordinal);

        await SettleAsync(batches, ct);
        await ShieldAsync(ct);
        await SendAsync(batches, due, busy, ct);
    }

    private async Task SettleAsync(List<ZecneroLedgerBatch> batches, CancellationToken ct)
    {
        foreach(var batch in batches.ToArray())
        {
            // No transaction id: the answer to the send never arrived.
            if(string.IsNullOrEmpty(batch.TxId) && !await SubmitAsync(batches, batch, ct))
                continue;

            ZecneroWalletResponse status;

            try
            {
                status = await call(ZecneroWalletMethods.TxStatus, new { txid = batch.TxId }, ct);
            }

            catch(ZecneroWalletUnknownOutcomeException ex)
            {
                warn($"Could not read the status of payment {batch.TxId}: {ex.Message}");
                continue;
            }

            if(!status.IsSuccess)
            {
                warn($"Could not read the status of payment {batch.TxId}: {status.ErrorKind}");
                continue;
            }

            var state = status.Result.Value<string>("status");

            switch(state)
            {
                case "mined" when status.Result.Value<bool?>("final") == true:
                    // Debited first: were the ledger write to fail, the batch
                    // would settle again and the debit, keyed by its
                    // transaction, would be skipped as already made.
                    await persistFinal(batch);

                    batches.Remove(batch);
                    ledger.Save(batches);

                    info($"Payment {batch.TxId} is final: {batch.Payments.Length} address(es) debited");
                    break;

                case "rejected":
                case "expired":
                    batches.Remove(batch);
                    ledger.Save(batches);

                    warn($"Payment {batch.TxId} is {state}: its {batch.Payments.Length} balance(s) stay due");
                    break;

                default:
                    info($"Payment {batch.TxId} is {state}, waiting for it to be final");
                    break;
            }
        }
    }

    /// <summary>
    /// Moves matured mined coins into the wallet's Orchard address, where
    /// payments are made from. Nothing to shield is not an error.
    /// </summary>
    private async Task ShieldAsync(CancellationToken ct)
    {
        var requestId = $"shield-{poolId}-{now():yyyyMMddHHmmss}";

        try
        {
            var response = await call(ZecneroWalletMethods.Shield, new { request_id = requestId }, ct);

            if(response.IsSuccess)
                info($"Shielding mined coins: transaction {response.Result.Value<string>("txid")}");
            else if(response.ErrorKind != "InsufficientFunds")
                warn($"Mined coins were not shielded: {response.ErrorKind}");
        }

        catch(ZecneroWalletUnknownOutcomeException ex)
        {
            // A shield only moves the pool's own coins to itself: whatever
            // happened, the next cycle shields what is left.
            warn($"Mined coins may not have been shielded: {ex.Message}");
        }
    }

    private async Task SendAsync(List<ZecneroLedgerBatch> batches, ZecneroLedgerPayment[] due, HashSet<string> busy, CancellationToken ct)
    {
        var payable = due
            .Where(x => x.Amount > 0 && !busy.Contains(x.Address))
            .ToArray();

        if(payable.Length == 0)
            return;

        info($"Paying {payable.Sum(x => x.Amount) / ZecneroConstants.SmallestUnit:0.########} to {payable.Length} address(es)");

        foreach(var page in payable.Chunk(MaximumPaymentsPerTransaction))
        {
            var batch = new ZecneroLedgerBatch
            {
                RequestId = $"pay-{poolId}-{Guid.NewGuid():N}",
                Payments = page,
                Created = now(),
            };

            // On disk before the wallet hears of it.
            batches.Add(batch);
            ledger.Save(batches);

            if(!await SubmitAsync(batches, batch, ct))
                break;
        }
    }

    /// <summary>
    /// Asks the wallet for a batch's transaction. False when the wallet
    /// refused it (the batch is forgotten: nothing was sent) or did not
    /// answer (the batch stays, to be asked again under the same id).
    /// </summary>
    private async Task<bool> SubmitAsync(List<ZecneroLedgerBatch> batches, ZecneroLedgerBatch batch, CancellationToken ct)
    {
        ZecneroWalletResponse response;

        try
        {
            response = await call(ZecneroWalletMethods.Send, new
            {
                request_id = batch.RequestId,
                payments = batch.Payments.Select(x => new { address = x.Address, amount = x.Amount }).ToArray(),
            }, ct);
        }

        catch(ZecneroWalletUnknownOutcomeException ex)
        {
            warn($"No answer to payment request {batch.RequestId}; it will be asked again under the same id: {ex.Message}");
            return false;
        }

        if(!response.IsSuccess)
        {
            batches.Remove(batch);
            ledger.Save(batches);

            warn(response.ErrorKind is "InsufficientFunds" or "NotSynced"
                ? $"Payment of {batch.Payments.Length} balance(s) deferred: {response.ErrorKind}"
                : $"The wallet refused a payment of {batch.Payments.Length} balance(s): {response.ErrorKind}");

            return false;
        }

        var txId = response.Result.Value<string>("txid");

        if(string.IsNullOrEmpty(txId))
        {
            warn($"The wallet answered payment request {batch.RequestId} without a transaction id");
            return false;
        }

        batch.TxId = txId;
        ledger.Save(batches);

        info($"Payment request {batch.RequestId}: transaction {batch.TxId} for {batch.Payments.Length} address(es)");

        return true;
    }
}
