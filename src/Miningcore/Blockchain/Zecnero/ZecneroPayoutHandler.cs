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

    /// <summary>JSON-RPC error of zecnerod for a block that is not in its best chain.</summary>
    private const int BlockNotInBestChain = -5;

    protected readonly IComponentContext ctx;
    private RpcClient rpcClient;
    private ZecneroWalletClient wallet;
    private ZecneroPayoutLedger ledger;
    private int minConfirmations;
    private bool minersPayTxFees;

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
        minersPayTxFees = extra?.MinersPayTxFees == true;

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
        var cycle = new ZecneroPayoutCycle(poolConfig.Id, ledger, wallet.CallAsync, PersistFinalAsync,
            () => clock.Now,
            message => logger.Info(() => $"[{LogCategory}] {message}"),
            message => logger.Warn(() => $"[{LogCategory}] {message}"),
            minersPayTxFees);

        var due = balances
            .Select(x => new ZecneroLedgerPayment { Address = x.Address, Amount = (long) Math.Floor(x.Amount * ZecneroConstants.SmallestUnit) })
            .ToArray();

        await cycle.RunAsync(due, ct);
    }

    /// <summary>Debits the balances of a batch whose transaction is final, and records the payments.</summary>
    private async Task PersistFinalAsync(ZecneroLedgerBatch batch, ZecneroLedgerPayment[] debits)
    {
        // What is recorded as paid is what leaves the balance: with the
        // miners paying the fees, the amount received plus the share of fees.
        var paid = debits
            .Select(x => new Balance { PoolId = poolConfig.Id, Address = x.Address, Amount = x.Amount / ZecneroConstants.SmallestUnit })
            .ToArray();

        await PersistPaymentsAsync(paid, batch.TxId);

        NotifyPayoutSuccess(poolConfig.Id, paid, new[] { batch.TxId }, null);
    }
}
