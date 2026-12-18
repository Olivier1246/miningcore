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
///
/// When the miners pay the transaction fees:
/// - the fee of a payment transaction, and the fees of the shielding
///   transactions made since the last payment, are taken from the amounts
///   sent, in proportion to the balance each payment settles;
/// - the wallet only tells a transaction's fee once it has built it, so the
///   amounts are worked out from the fee expected for that many payments;
///   when the wallet says it lacks funds, the batch is asked once more with
///   the largest fee the wallet ever pays;
/// - when the transaction is final, each miner is debited what was sent plus
///   its share of what was really paid: a fee lower than expected stays in
///   the miners' balances, a fee higher than expected is carried to the next
///   batch;
/// - what the wallet has paid and no miner has been charged yet is kept in
///   the ledger file with the batches, so it is written with them.
/// </summary>
public class ZecneroPayoutCycle
{
    public delegate Task<ZecneroWalletResponse> WalletCall(string method, object parameters, CancellationToken ct);

    /// <summary>Debits the balances of a final batch: one entry per payment, the amount to debit.</summary>
    public delegate Task PersistFinal(ZecneroLedgerBatch batch, ZecneroLedgerPayment[] debits);

    public ZecneroPayoutCycle(string poolId, ZecneroPayoutLedger ledger, WalletCall call,
        PersistFinal persistFinal, Func<DateTime> now, Action<string> info, Action<string> warn,
        bool minersPayFees = false)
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
        this.minersPayFees = minersPayFees;
    }

    /// <summary>The wallet takes at most 50 payments in one transaction.</summary>
    public const int MaximumPaymentsPerTransaction = 50;

    private readonly string poolId;
    private readonly ZecneroPayoutLedger ledger;
    private readonly WalletCall call;
    private readonly PersistFinal persistFinal;
    private readonly bool minersPayFees;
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

        var state = ledger.Load();
        var busy = state.Batches.SelectMany(x => x.Payments).Select(x => x.Address).ToHashSet(StringComparer.Ordinal);

        await SettleAsync(state, ct);
        await ShieldAsync(state, ct);
        await SendAsync(state, due, busy, ct);
    }

    private static string Coins(long units) => $"{units / ZecneroConstants.SmallestUnit:0.########}";

    /// <summary>
    /// What a final batch debits from each balance, and what that leaves
    /// to carry: the fee the wallet paid less what the miners are charged.
    /// </summary>
    public static (ZecneroLedgerPayment[] Debits, long CarryChange) Settlement(ZecneroLedgerBatch batch)
    {
        ArgumentNullException.ThrowIfNull(batch);

        if(!batch.MinersPayFees)
        {
            return (batch.Payments
                .Select(x => new ZecneroLedgerPayment { Address = x.Address, Amount = x.Balance })
                .ToArray(), 0);
        }

        var fee = batch.Fee ?? batch.ExpectedFee;
        var withheld = batch.Payments.Sum(x => x.Balance - x.Amount);
        var owed = Math.Min(withheld, Math.Max(0, batch.CarriedIn + fee));
        var shares = ZecneroPayoutFees.Split(owed, batch.Payments.Select(x => x.Balance).ToArray());

        var debits = batch.Payments
            .Select((x, i) => new ZecneroLedgerPayment
            {
                Address = x.Address,
                Amount = Math.Min(x.Balance, x.Amount + shares[i]),
            })
            .ToArray();

        var charged = debits.Select((x, i) => x.Amount - batch.Payments[i].Amount).Sum();

        return (debits, fee - charged);
    }

    private async Task SettleAsync(ZecneroLedgerState state, CancellationToken ct)
    {
        var batches = state.Batches;

        foreach(var batch in batches.ToArray())
        {
            // No transaction id: the answer to the send never arrived.
            if(string.IsNullOrEmpty(batch.TxId) && await SubmitAsync(state, batch, ct) != null)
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

            var txState = status.Result.Value<string>("status");

            switch(txState)
            {
                case "mined" when status.Result.Value<bool?>("final") == true:
                    // Debited first: were the ledger write to fail, the batch
                    // would settle again and the debit, keyed by its
                    // transaction, would be skipped as already made.
                    var (debits, carryChange) = Settlement(batch);

                    await persistFinal(batch, debits);

                    // One write removes the batch and moves the carried
                    // fees: a batch that settles again after a failed write
                    // finds both as they were.
                    batches.Remove(batch);
                    state.CarriedFees += carryChange;
                    ledger.Save(state);

                    info(batch.MinersPayFees
                        ? $"Payment {batch.TxId} is final: {batch.Payments.Length} address(es) debited; " +
                          $"its fee: {Coins(batch.Fee ?? batch.ExpectedFee)}; fees charged to them, earlier shielding included: " +
                          $"{Coins(debits.Select((x, i) => x.Amount - batch.Payments[i].Amount).Sum())}; fees still to charge: {Coins(state.CarriedFees)}"
                        : $"Payment {batch.TxId} is final: {batch.Payments.Length} address(es) debited");
                    break;

                case "rejected":
                case "expired":
                    batches.Remove(batch);
                    ledger.Save(state);

                    warn($"Payment {batch.TxId} is {txState}: its {batch.Payments.Length} balance(s) stay due");
                    break;

                default:
                    info($"Payment {batch.TxId} is {txState}, waiting for it to be final");
                    break;
            }
        }
    }

    /// <summary>
    /// Moves matured mined coins into the wallet's Orchard address, where
    /// payments are made from. Nothing to shield is not an error.
    /// </summary>
    private async Task ShieldAsync(ZecneroLedgerState state, CancellationToken ct)
    {
        var requestId = $"shield-{poolId}-{now():yyyyMMddHHmmss}";

        try
        {
            var response = await call(ZecneroWalletMethods.Shield, new { request_id = requestId }, ct);

            if(response.IsSuccess)
            {
                var fee = response.Result.Value<long?>("fee") ?? 0;

                if(minersPayFees && fee > 0)
                {
                    state.CarriedFees += fee;
                    ledger.Save(state);
                }

                info($"Shielding mined coins: transaction {response.Result.Value<string>("txid")}" +
                    (minersPayFees ? $", fee {Coins(fee)} to charge to the next payment" : string.Empty));
            }

            else if(response.ErrorKind != "InsufficientFunds")
                warn($"Mined coins were not shielded: {response.ErrorKind}");
        }

        catch(ZecneroWalletUnknownOutcomeException ex)
        {
            // A shield only moves the pool's own coins to itself: whatever
            // happened, the next cycle shields what is left. Its fee, if it
            // went through, is not known here: the pool bears it.
            warn($"Mined coins may not have been shielded: {ex.Message}");
        }
    }

    private async Task SendAsync(ZecneroLedgerState state, ZecneroLedgerPayment[] due, HashSet<string> busy, CancellationToken ct)
    {
        var payable = due
            .Where(x => x.Amount > 0 && !busy.Contains(x.Address))
            .ToArray();

        if(payable.Length == 0)
            return;

        info($"Paying {Coins(payable.Sum(x => x.Amount))} to {payable.Length} address(es)");

        foreach(var page in payable.Chunk(MaximumPaymentsPerTransaction))
        {
            var refusal = await SendPageAsync(state, page, ZecneroPayoutFees.Expected(page.Length), ct);

            // The wallet spends as many notes as the amount needs, and a fee
            // grows with them: with no more funds than what is owed, the
            // expected fee can fall short of the real one.
            if(minersPayFees && refusal == "InsufficientFunds" && ZecneroPayoutFees.Expected(page.Length) < ZecneroPayoutFees.MaximumFee)
                refusal = await SendPageAsync(state, page, ZecneroPayoutFees.MaximumFee, ct);

            if(refusal != null)
                break;
        }
    }

    /// <summary>
    /// Builds one batch and asks the wallet for its transaction. Null when
    /// it was sent, otherwise why not (see <see cref="SubmitAsync"/>).
    /// </summary>
    private async Task<string> SendPageAsync(ZecneroLedgerState state, ZecneroLedgerPayment[] page, long expectedFee, CancellationToken ct)
    {
        var batch = new ZecneroLedgerBatch
        {
            RequestId = $"pay-{poolId}-{Guid.NewGuid():N}",
            Payments = page,
            Created = now(),
        };

        if(minersPayFees)
        {
            // Fees a batch in flight is already taking back are not asked twice.
            var carried = state.CarriedFees - state.Batches.Where(x => x.MinersPayFees).Sum(x => x.CarriedIn);
            var charged = Math.Max(0, expectedFee + carried);
            var shares = ZecneroPayoutFees.Split(charged, page.Select(x => x.Amount).ToArray());

            if(page.Where((x, i) => x.Amount <= shares[i]).Any())
            {
                warn($"Payment of {page.Length} balance(s) deferred: the transaction fees to charge ({Coins(charged)}) reach a balance to pay");
                return Deferred;
            }

            batch.MinersPayFees = true;
            batch.ExpectedFee = expectedFee;
            batch.CarriedIn = charged - expectedFee;
            batch.Payments = page
                .Select((x, i) => new ZecneroLedgerPayment { Address = x.Address, Amount = x.Amount - shares[i], Due = x.Amount })
                .ToArray();
        }

        // On disk before the wallet hears of it.
        state.Batches.Add(batch);
        ledger.Save(state);

        return await SubmitAsync(state, batch, ct);
    }

    private const string Deferred = "Deferred";
    private const string NoAnswer = "NoAnswer";

    /// <summary>
    /// Asks the wallet for a batch's transaction. Null when it has one;
    /// otherwise the wallet's error kind when it refused (the batch is
    /// forgotten: nothing was sent), or that it did not answer (the batch
    /// stays, to be asked again under the same id).
    /// </summary>
    private async Task<string> SubmitAsync(ZecneroLedgerState state, ZecneroLedgerBatch batch, CancellationToken ct)
    {
        var batches = state.Batches;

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
            return NoAnswer;
        }

        if(!response.IsSuccess)
        {
            batches.Remove(batch);
            ledger.Save(state);

            warn(response.ErrorKind is "InsufficientFunds" or "NotSynced"
                ? $"Payment of {batch.Payments.Length} balance(s) deferred: {response.ErrorKind}"
                : $"The wallet refused a payment of {batch.Payments.Length} balance(s): {response.ErrorKind}");

            return response.ErrorKind ?? "Refused";
        }

        var txId = response.Result.Value<string>("txid");

        if(string.IsNullOrEmpty(txId))
        {
            warn($"The wallet answered payment request {batch.RequestId} without a transaction id");
            return NoAnswer;
        }

        batch.TxId = txId;
        batch.Fee = response.Result.Value<long?>("fee");
        ledger.Save(state);

        info($"Payment request {batch.RequestId}: transaction {batch.TxId} for {batch.Payments.Length} address(es)" +
            (batch.MinersPayFees ? $", fee {(batch.Fee.HasValue ? Coins(batch.Fee.Value) : "not told")} (expected {Coins(batch.ExpectedFee)})" : string.Empty));

        return null;
    }
}
