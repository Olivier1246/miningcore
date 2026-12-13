using Autofac;
using AutoMapper;
using Miningcore.Blockchain.Zecnero.Configuration;
using Miningcore.Blockchain.Zecnero.DaemonResponses;
using Miningcore.Configuration;
using Miningcore.Extensions;
using Miningcore.Messaging;
using Miningcore.Mining;
using Miningcore.Payments;
using Miningcore.Persistence;
using Miningcore.Persistence.Model;
using Miningcore.Persistence.Repositories;
using Miningcore.Rpc;
using Miningcore.Time;
using Miningcore.Util;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Block = Miningcore.Persistence.Model.Block;
using Contract = Miningcore.Contracts.Contract;

namespace Miningcore.Blockchain.Zecnero;

/// <summary>
/// Zecnero payouts. The node has no wallet: blocks pay the transparent mining
/// address of the pool's zecnero-wallet, whose service shields the matured
/// coins and pays miners' unified addresses in Orchard.
///
/// A block is credited once it has the configured confirmations (never under
/// 21). Miners are then paid from what the wallet can already spend; coinbase
/// itself can only be shielded 100 blocks after it was mined.
///
/// A batch is recorded in the pool's payout ledger before the wallet is asked,
/// and balances are debited only when its transaction is final. An answer that
/// never arrived is asked for again under the same request id; a rejected or
/// expired transaction leaves the balances as they were.
/// </summary>
[CoinFamily(CoinFamily.Zecnero)]
public class ZecneroPayoutHandler : PayoutHandlerBase,
    IPayoutHandler
{
    public ZecneroPayoutHandler(
        IComponentContext ctx,
        IConnectionFactory cf,
        IMapper mapper,
        IShareRepository shareRepo,
        IBlockRepository blockRepo,
        IBalanceRepository balanceRepo,
        IPaymentRepository paymentRepo,
        IMasterClock clock,
        IMessageBus messageBus) :
        base(cf, mapper, shareRepo, blockRepo, balanceRepo, paymentRepo, clock, messageBus)
    {
        Contract.RequiresNonNull(ctx);
        Contract.RequiresNonNull(balanceRepo);
        Contract.RequiresNonNull(paymentRepo);

        this.ctx = ctx;
    }

    public const int DefaultMinimumConfirmations = 30;
    /// <summary>The wallet takes at most 50 payments in one transaction.</summary>
    public const int MaximumPaymentsPerTransaction = 50;

    /// <summary>JSON-RPC error of zecnerod for a block that is not in its best chain.</summary>
    private const int BlockNotInBestChain = -5;

    protected readonly IComponentContext ctx;
    private RpcClient rpcClient;
    private ZecneroWalletClient wallet;
    private ZecneroPayoutLedger ledger;
    private int minConfirmations;

    protected override string LogCategory => "Zecnero Payout Handler";

    internal int MinimumConfirmations => minConfirmations;

    /// <summary>The configured confirmations, held at 21 or more; 30 when unset.</summary>
    public static int EffectiveMinimumConfirmations(int? configured) =>
        Math.Max(ZecneroConstants.FinalConfirmations, configured ?? DefaultMinimumConfirmations);

    #region IPayoutHandler

    public virtual Task ConfigureAsync(ClusterConfig cc, PoolConfig pc, CancellationToken ct)
    {
        Contract.RequiresNonNull(pc);

        poolConfig = pc;
        clusterConfig = cc;
        logger = LogUtil.GetPoolScopedLogger(typeof(ZecneroPayoutHandler), pc);

        var extra = pc.PaymentProcessing?.Extra?.SafeExtensionDataAs<ZecneroPaymentProcessingConfigExtra>();

        minConfirmations = EffectiveMinimumConfirmations(extra?.MinimumConfirmations);

        var jsonSerializerSettings = ctx.Resolve<JsonSerializerSettings>();

        var daemonEndpoint = pc.Daemons.First(x => string.IsNullOrEmpty(x.Category));
        rpcClient = new RpcClient(daemonEndpoint, jsonSerializerSettings, messageBus, pc.Id);

        var walletEndpoint = pc.Daemons.FirstOrDefault(x => x.Category?.ToLower() == ZecneroConstants.WalletDaemonCategory);

        if(walletEndpoint == null)
            throw new TrustedPoolStartupException("The wallet service is not configured (a daemon of category 'wallet' pointing to zecnero-wallet serve, its token as password)", pc.Id);

        wallet = CreateWalletClient(walletEndpoint);

        ledger = new ZecneroPayoutLedger(Path.Combine(
            ShareRecoveryFatalState.ResolveStateDirectory(cc), $"zecnero-payouts-{pc.Id}.json"));

        return Task.CompletedTask;
    }

    /// <summary>Virtual so that tests can stand in for the service.</summary>
    protected virtual ZecneroWalletClient CreateWalletClient(DaemonEndpointConfig endpoint) => new(endpoint);

    public virtual async Task<Block[]> ClassifyBlocksAsync(IMiningPool pool, Block[] blocks, CancellationToken ct)
    {
        Contract.RequiresNonNull(poolConfig);
        Contract.RequiresNonNull(blocks);

        if(blocks.Length == 0)
            return blocks;

        var coin = poolConfig.Template.As<ZecneroCoinTemplate>();

        var tipResponse = await rpcClient.ExecuteAsync<JToken>(logger, ZecneroCommands.GetBlockCount, ct, Array.Empty<object>());

        if(tipResponse.Error != null || tipResponse.Response == null)
        {
            RpcConsumerDiagnostics.Write(logger, NLog.LogLevel.Warn, "ZecneroPayoutHandler.ClassifyBlocksAsync", code: tipResponse.Error?.Code);
            return Array.Empty<Block>();
        }

        var tip = tipResponse.Response.Value<long>();
        var result = new List<Block>();

        foreach(var block in blocks)
        {
            var response = await rpcClient.ExecuteAsync<JObject>(logger, ZecneroCommands.GetBlock, ct, new object[] { block.Hash, 2 });

            var confirmations = response.Response?.Value<long?>("confirmations") ?? 0;
            var notInBestChain = response.Error?.Code == BlockNotInBestChain ||
                (response.Error == null && response.Response != null && confirmations < 1);

            if(notInBestChain)
            {
                // The node never disconnects more than 20 blocks: past that
                // depth a block that is not in the chain never will be.
                if(tip >= (long) block.BlockHeight + ZecneroConstants.ReorgDepth)
                {
                    block.Status = BlockStatus.Orphaned;
                    block.Reward = 0;
                    result.Add(block);

                    logger.Info(() => $"[{LogCategory}] Block {block.BlockHeight} classified as orphaned: it is not in the node's chain");
                    messageBus.NotifyBlockUnlocked(poolConfig.Id, block, coin);
                }

                continue;
            }

            if(response.Error != null || response.Response == null)
            {
                RpcConsumerDiagnostics.Write(logger, NLog.LogLevel.Warn, "ZecneroPayoutHandler.ClassifyBlocksAsync", code: response.Error?.Code);
                continue;
            }

            block.ConfirmationProgress = Math.Min(1.0d, (double) confirmations / minConfirmations);
            result.Add(block);

            messageBus.NotifyBlockConfirmationProgress(poolConfig.Id, block, coin);

            if(confirmations < minConfirmations)
                continue;

            var reward = await MinerRewardAsync(response.Response, (long) block.BlockHeight, ct);

            // Without a readable reward the block waits: crediting nothing
            // would be final.
            if(reward == null)
            {
                block.ConfirmationProgress = Math.Min(block.ConfirmationProgress, 0.99d);
                continue;
            }

            block.ConfirmationProgress = 1;
            block.Reward = reward.Value / ZecneroConstants.SmallestUnit;
            block.Status = BlockStatus.Confirmed;

            logger.Info(() => $"[{LogCategory}] Unlocked block {block.BlockHeight} worth {FormatAmount(block.Reward)}");
            messageBus.NotifyBlockUnlocked(poolConfig.Id, block, coin);
        }

        return result.ToArray();
    }

    /// <summary>
    /// What the block's coinbase pays apart from the founder stream, in the
    /// smallest unit: the reward that reached the pool's mining address.
    /// </summary>
    private async Task<long?> MinerRewardAsync(JObject block, long height, CancellationToken ct)
    {
        if(block["tx"] is not JArray { Count: > 0 } transactions || transactions[0] is not JObject coinbase ||
           coinbase["vout"] is not JArray outputs)
            return null;

        var subsidy = await rpcClient.ExecuteAsync<JObject>(logger, ZecneroCommands.GetBlockSubsidy, ct, new object[] { height });

        if(subsidy.Error != null || subsidy.Response == null)
        {
            RpcConsumerDiagnostics.Write(logger, NLog.LogLevel.Warn, "ZecneroPayoutHandler.ClassifyBlocksAsync", code: subsidy.Error?.Code);
            return null;
        }

        // Absent once the founder stream has ended.
        var founders = (subsidy.Response["fundingstreams"] as JArray ?? new JArray())
            .Select(x => x.Value<string>("address"))
            .Where(x => !string.IsNullOrEmpty(x))
            .ToHashSet(StringComparer.Ordinal);

        long total = 0;

        foreach(var output in outputs)
        {
            var value = output.Value<long?>("valueZat");

            if(value is null or < 0)
                return null;

            var addresses = output["scriptPubKey"]?["addresses"] as JArray;

            if(addresses != null && addresses.Any(x => founders.Contains(x.Value<string>())))
                continue;

            total = checked(total + value.Value);
        }

        return total > 0 ? total : null;
    }

    public virtual async Task PayoutAsync(IMiningPool pool, Balance[] balances, CancellationToken ct)
    {
        Contract.RequiresNonNull(balances);

        await TrackPayoutAsync(balances, () => PayoutTrackedAsync(balances, ct));
    }

    public double AdjustBlockEffort(double effort)
    {
        return effort;
    }

    #endregion // IPayoutHandler

    private async Task PayoutTrackedAsync(Balance[] balances, CancellationToken ct)
    {
        // The wallet only sends when it has scanned to the node's tip.
        ZecneroWalletResponse info;

        try
        {
            info = await wallet.CallAsync(ZecneroWalletCommands.GetInfo, null, ct);
        }

        catch(ZecneroWalletUnknownOutcomeException ex)
        {
            logger.Warn(() => $"[{LogCategory}] Payout deferred: {ex.Message}");
            return;
        }

        if(!info.IsSuccess || info.Result.Value<bool?>("caught_up") != true)
        {
            logger.Warn(() => $"[{LogCategory}] Payout deferred: the wallet service is not synced ({info.ErrorKind ?? "catching up"})");
            return;
        }

        var batches = ledger.Load();

        // The balances handed in were read before this cycle settles anything.
        // An address with a batch in flight at this point is left alone for
        // the whole cycle, whatever its batch becomes: paying it again from a
        // balance read before its debit would pay it twice.
        var busy = batches.SelectMany(x => x.Payments).Select(x => x.Address).ToHashSet(StringComparer.Ordinal);

        await SettleAsync(batches, ct);
        await ShieldAsync(ct);
        await SendAsync(batches, balances, busy, ct);
    }

    /// <summary>
    /// Follows the batches in flight: debits those whose transaction is
    /// final, forgets those that can never be mined, asks again for those
    /// whose answer never arrived.
    /// </summary>
    private async Task SettleAsync(List<ZecneroLedgerBatch> batches, CancellationToken ct)
    {
        foreach(var batch in batches.ToArray())
        {
            if(string.IsNullOrEmpty(batch.TxId))
            {
                // Same id, same payments: the wallet returns the transaction
                // it already built, or builds the one it never got to.
                if(!await SubmitAsync(batches, batch, ct))
                    continue;
            }

            ZecneroWalletResponse status;

            try
            {
                status = await wallet.CallAsync(ZecneroWalletCommands.TxStatus, new { txid = batch.TxId }, ct);
            }

            catch(ZecneroWalletUnknownOutcomeException ex)
            {
                logger.Warn(() => $"[{LogCategory}] Could not read the status of payment {batch.TxId}: {ex.Message}");
                continue;
            }

            if(!status.IsSuccess)
            {
                logger.Warn(() => $"[{LogCategory}] Could not read the status of payment {batch.TxId}: {status.ErrorKind}");
                continue;
            }

            var state = status.Result.Value<string>("status");

            switch(state)
            {
                case "mined" when status.Result.Value<bool?>("final") == true:
                {
                    var paid = batch.Payments
                        .Select(x => new Balance { PoolId = poolConfig.Id, Address = x.Address, Amount = x.Amount / ZecneroConstants.SmallestUnit })
                        .ToArray();

                    await PersistPaymentsAsync(paid, batch.TxId);

                    batches.Remove(batch);
                    ledger.Save(batches);

                    logger.Info(() => $"[{LogCategory}] Payment {batch.TxId} is final: {FormatAmount(paid.Sum(x => x.Amount))} to {paid.Length} address(es)");
                    NotifyPayoutSuccess(poolConfig.Id, paid, new[] { batch.TxId }, null);
                    break;
                }

                case "rejected":
                case "expired":
                    // Nothing was debited: the balances are paid again in a
                    // later batch, under a new request id.
                    batches.Remove(batch);
                    ledger.Save(batches);

                    logger.Warn(() => $"[{LogCategory}] Payment {batch.TxId} is {state}: its {batch.Payments.Length} balance(s) stay due");
                    break;

                default:
                    logger.Info(() => $"[{LogCategory}] Payment {batch.TxId} is {state}, waiting for it to be final");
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
        var requestId = $"shield-{poolConfig.Id}-{clock.Now:yyyyMMddHHmmss}";

        try
        {
            var response = await wallet.CallAsync(ZecneroWalletCommands.Shield, new { request_id = requestId }, ct);

            if(response.IsSuccess)
                logger.Info(() => $"[{LogCategory}] Shielding mined coins: transaction {response.Result.Value<string>("txid")}");
            else if(response.ErrorKind != "InsufficientFunds")
                logger.Warn(() => $"[{LogCategory}] Mined coins were not shielded: {response.ErrorKind}");
        }

        catch(ZecneroWalletUnknownOutcomeException ex)
        {
            // A shield only moves the pool's own coins to itself: whatever
            // happened, the next cycle shields what is left.
            logger.Warn(() => $"[{LogCategory}] Mined coins may not have been shielded: {ex.Message}");
        }
    }

    private async Task SendAsync(List<ZecneroLedgerBatch> batches, Balance[] balances, HashSet<string> busy, CancellationToken ct)
    {
        var due = balances
            .Where(x => !busy.Contains(x.Address))
            .Select(x => new ZecneroLedgerPayment { Address = x.Address, Amount = (long) Math.Floor(x.Amount * ZecneroConstants.SmallestUnit) })
            .Where(x => x.Amount > 0)
            .ToArray();

        if(due.Length == 0)
            return;

        logger.Info(() => $"[{LogCategory}] Paying {FormatAmount(due.Sum(x => x.Amount) / ZecneroConstants.SmallestUnit)} to {due.Length} address(es)");

        foreach(var page in due.Chunk(MaximumPaymentsPerTransaction))
        {
            var batch = new ZecneroLedgerBatch
            {
                RequestId = $"pay-{poolConfig.Id}-{Guid.NewGuid():N}",
                Payments = page,
                Created = clock.Now,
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
    /// refused it (the batch is forgotten, nothing was sent) or did not
    /// answer (the batch stays, to be asked again under the same id).
    /// </summary>
    private async Task<bool> SubmitAsync(List<ZecneroLedgerBatch> batches, ZecneroLedgerBatch batch, CancellationToken ct)
    {
        ZecneroWalletResponse response;

        try
        {
            response = await wallet.CallAsync(ZecneroWalletCommands.Send, new
            {
                request_id = batch.RequestId,
                payments = batch.Payments.Select(x => new { address = x.Address, amount = x.Amount }).ToArray(),
            }, ct);
        }

        catch(ZecneroWalletUnknownOutcomeException ex)
        {
            logger.Warn(() => $"[{LogCategory}] No answer to payment request {batch.RequestId}; it will be asked again under the same id: {ex.Message}");
            return false;
        }

        if(!response.IsSuccess)
        {
            batches.Remove(batch);
            ledger.Save(batches);

            if(response.ErrorKind is "InsufficientFunds" or "NotSynced")
                logger.Warn(() => $"[{LogCategory}] Payment of {batch.Payments.Length} balance(s) deferred: {response.ErrorKind}");
            else
                logger.Error(() => $"[{LogCategory}] The wallet refused a payment of {batch.Payments.Length} balance(s): {response.ErrorKind}");

            return false;
        }

        batch.TxId = response.Result.Value<string>("txid");

        if(string.IsNullOrEmpty(batch.TxId))
        {
            logger.Error(() => $"[{LogCategory}] The wallet answered payment request {batch.RequestId} without a transaction id");
            batch.TxId = null;
            return false;
        }

        ledger.Save(batches);

        logger.Info(() => $"[{LogCategory}] Payment request {batch.RequestId}: transaction {batch.TxId} for {batch.Payments.Length} address(es)");

        return true;
    }
}
