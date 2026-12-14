using System.Reactive;
using System.Reactive.Linq;
using System.Security.Cryptography;
using Autofac;
using Miningcore.Blockchain.Cryptonote;
using Miningcore.Blockchain.Cryptonote.StratumRequests;
using Miningcore.Blockchain.Zecnero.Configuration;
using Miningcore.Blockchain.Zecnero.DaemonResponses;
using Miningcore.Configuration;
using Miningcore.Extensions;
using Miningcore.Messaging;
using Miningcore.Mining;
using Miningcore.Native;
using Miningcore.Notifications.Messages;
using Miningcore.Rpc;
using Miningcore.Stratum;
using Miningcore.Time;
using Miningcore.Util;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Contract = Miningcore.Contracts.Contract;
using static Miningcore.Util.ActionUtils;

namespace Miningcore.Blockchain.Zecnero;

public class ZecneroJobManager : JobManagerBase<ZecneroJob>
{
    public ZecneroJobManager(
        IComponentContext ctx,
        IMasterClock clock,
        IMessageBus messageBus) :
        base(ctx, messageBus)
    {
        Contract.RequiresNonNull(clock);

        this.clock = clock;
    }

    /// <summary>
    /// The Testnet's genesis block. zecnerod reports chain "test" on Regtest
    /// too, so the genesis block is what tells the two apart.
    /// </summary>
    public const string TestnetGenesisHash = "004aa9ae10c69d42dfba2ecd1485aab0881109c73d49796336a5c976461df0a8";

    private readonly IMasterClock clock;
    private byte[] instanceId;
    private DaemonEndpointConfig[] daemonEndpoints;
    private RpcClient rpc;
    private ZecneroWalletClient wallet;
    private ZecneroPoolConfigExtra extraPoolConfig;
    private ZecneroCoinTemplate coin;
    private string currentSeedHash;
    private string randomXRealm;
    private bool isRegtest;
    private string blockAcceptedOn;
    private string currentTransactionSetId;
    private DateTime currentJobSentAt;
    private readonly SemaphoreSlim blockSubmission = new(1, 1);

    protected async Task<bool> UpdateJob(CancellationToken ct, string via = null)
    {
        try
        {
            var response = await GetBlockTemplateAsync(ct);

            // may happen while the node is syncing or its mempool is starting
            if(response.Error != null || response.Response == null)
            {
                RpcConsumerDiagnostics.Write(logger, NLog.LogLevel.Warn, "ZecneroJobManager.UpdateJob", code: response.Error?.Code);
                return false;
            }

            var blockTemplate = response.Response;
            var job = currentJob;

            // The node shuffles the transactions of every template: the merkle root and
            // curtime change from one poll to the next while the work is the same.
            var transactionSetId = ZecneroTemplateChange.TransactionSetId(blockTemplate.Transactions);
            var decision = ZecneroTemplateChange.Decide(
                job?.PrevHash, currentTransactionSetId, currentJobSentAt,
                blockTemplate.PreviousBlockHash, transactionSetId, clock.Now,
                ZecneroTemplateChange.MinInterval(extraPoolConfig?.TemplateUpdateMinInterval));

            if(decision == ZecneroTemplateDecision.Keep)
                return false;

            var isNewBlock = decision == ZecneroTemplateDecision.NewBlock;

            // A template that does not agree with itself, or that asks for
            // another algorithm, throws here: the work in place stays.
            var newJob = new ZecneroJob(blockTemplate, instanceId, NextJobId(), randomXRealm);

            UpdateHashParams(blockTemplate);
            currentJob = newJob;
            currentTransactionSetId = transactionSetId;
            currentJobSentAt = clock.Now;

            if(isNewBlock)
            {
                messageBus.NotifyChainHeight(poolConfig.Id, blockTemplate.Height, poolConfig.Template);

                if(via != null)
                    logger.Info(() => $"Detected new block {blockTemplate.Height} [{via}]");
                else
                    logger.Info(() => $"Detected new block {blockTemplate.Height}");

                BlockchainStats.LastNetworkBlockTime = clock.Now;
            }

            else
                logger.Debug(() => $"Template update {blockTemplate.Height}: {newJob.Transactions.Length} transaction(s)");

            BlockchainStats.BlockHeight = blockTemplate.Height;
            BlockchainStats.NetworkDifficulty = newJob.Difficulty;
            BlockchainStats.NextNetworkTarget = blockTemplate.Target;
            BlockchainStats.NextNetworkBits = blockTemplate.Bits;

            return true;
        }

        catch(OperationCanceledException)
        {
            // ignored
        }

        catch(Exception ex)
        {
            RpcConsumerDiagnostics.Write(logger, NLog.LogLevel.Error, "ZecneroJobManager.UpdateJob", failure: ex);
        }

        return false;
    }

    /// <summary>
    /// Builds the RandomX machines of a new key before the work that needs
    /// them is published, then drops the previous key's.
    /// </summary>
    private void UpdateHashParams(ZecneroBlockTemplate blockTemplate)
    {
        if(currentSeedHash == blockTemplate.SeedHash)
            return;

        logger.Info(() => $"Detected new seed hash {blockTemplate.SeedHash} starting @ height {blockTemplate.Height}");

        if(poolConfig.EnableInternalStratum == true)
        {
            var previous = currentSeedHash;

            RandomXZecnero.CreateSeed(randomXRealm, blockTemplate.SeedHash, vmCount: Math.Max(1, extraPoolConfig?.RandomXVMCount ?? 1));

            currentSeedHash = blockTemplate.SeedHash;

            if(previous != null)
                RandomXZecnero.DeleteSeed(randomXRealm, previous);
        }

        else
            currentSeedHash = blockTemplate.SeedHash;
    }

    private async Task<RpcResponse<ZecneroBlockTemplate>> GetBlockTemplateAsync(CancellationToken ct)
    {
        return await rpc.ExecuteAsync<ZecneroBlockTemplate>(logger, ZecneroCommands.GetBlockTemplate, ct, Array.Empty<object>());
    }

    private async Task UpdateNetworkStatsAsync(CancellationToken ct)
    {
        try
        {
            var hashrate = await rpc.ExecuteAsync<JToken>(logger, ZecneroCommands.GetNetworkSolPs, ct, Array.Empty<object>());

            if(hashrate.Error == null && hashrate.Response != null)
                BlockchainStats.NetworkHashrate = hashrate.Response.Value<double>();

            var peers = await rpc.ExecuteAsync<JToken>(logger, ZecneroCommands.GetPeerInfo, ct, Array.Empty<object>());

            if(peers.Error == null && peers.Response is JArray list)
                BlockchainStats.ConnectedPeers = list.Count;
        }

        catch(Exception e)
        {
            RpcConsumerDiagnostics.Write(logger, NLog.LogLevel.Error, "ZecneroJobManager.UpdateNetworkStatsAsync", failure: e);
        }
    }

    /// <summary>
    /// submitblock answers null for a block it takes, and otherwise a word:
    /// duplicate, duplicate-inconclusive, inconclusive or rejected.
    /// </summary>
    private async Task<bool> SubmitBlockAsync(Share share, string blockHex)
    {
        var response = await rpc.ExecuteAsync<JToken>(logger, ZecneroCommands.SubmitBlock, CancellationToken.None, new[] { blockHex });

        var outcome = response.Response?.Type == JTokenType.String ? response.Response.Value<string>() : null;

        if(response.Error != null || outcome != null)
        {
            RpcConsumerDiagnostics.Write(logger, NLog.LogLevel.Warn, "ZecneroJobManager.SubmitBlockAsync", code: response.Error?.Code);
            logger.Warn(() => $"Block {share.BlockHeight} submission failed: {(response.Error != null ? "RPC error" : outcome)}");
            messageBus.SendMessage(new AdminNotification("Block submission failed", $"Pool {poolConfig.Id} {(!string.IsNullOrEmpty(share.Source) ? $"[{share.Source.ToUpper()}] " : string.Empty)}failed to submit block {share.BlockHeight}: {RpcConsumerDiagnostics.WithheldError}"));
            return false;
        }

        return true;
    }

    public void PrepareWorkerJob(CryptonoteWorkerJob workerJob, out string blob, out string target)
    {
        blob = null;
        target = null;

        var job = currentJob;

        if(job != null)
            job.PrepareWorkerJob(workerJob, out blob, out target);
    }

    public override ZecneroJob GetJobForStratum()
    {
        var job = currentJob;
        return job;
    }

    #region API-Surface

    public IObservable<Unit> Blocks { get; private set; }

    public ZecneroCoinTemplate Coin => coin;

    public BlockchainStats BlockchainStats { get; } = new();

    public override void Configure(PoolConfig pc, ClusterConfig cc)
    {
        Contract.RequiresNonNull(pc);
        Contract.RequiresNonNull(cc);

        logger = LogUtil.GetPoolScopedLogger(typeof(JobManagerBase<ZecneroJob>), pc);
        poolConfig = pc;
        clusterConfig = cc;
        extraPoolConfig = pc.Extra.SafeExtensionDataAs<ZecneroPoolConfigExtra>();
        coin = pc.Template.As<ZecneroCoinTemplate>();

        randomXRealm = !string.IsNullOrEmpty(extraPoolConfig?.RandomXRealm) ? extraPoolConfig.RandomXRealm : pc.Id;

        // the node; the wallet service is a daemon of category "wallet"
        daemonEndpoints = pc.Daemons
            .Where(x => string.IsNullOrEmpty(x.Category))
            .ToArray();

        var walletEndpoint = pc.Daemons.FirstOrDefault(x => x.Category?.ToLower() == ZecneroConstants.WalletDaemonCategory);

        if(walletEndpoint != null)
            wallet = new ZecneroWalletClient(walletEndpoint);

        ConfigureDaemons();
    }

    /// <summary>
    /// Whether the node knows the address as a unified address: the only kind
    /// a payment can go to, since every Zecnero payment is shielded.
    /// </summary>
    public async Task<bool> ValidateAddressAsync(string address, CancellationToken ct)
    {
        if(string.IsNullOrEmpty(address) || address.Length > 512 || !address.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'z'))
            return false;

        var response = await rpc.ExecuteAsync<JToken>(logger, ZecneroCommands.ValidateAddress, ct, new[] { address });

        if(response.Error != null || response.Response == null)
            return false;

        if(response.Response.Value<bool?>("isvalid") != true ||
           response.Response.Value<string>("address_type") != "unified")
            return false;

        // The wallet is the one that pays: it also refuses a unified address
        // it could not pay (no Orchard receiver). When it does not answer,
        // the node's word stands, so that miners are not turned away.
        if(wallet == null)
            return true;

        try
        {
            var check = await wallet.CallAsync(ZecneroWalletMethods.ValidateAddress, new { address }, ct);

            return !check.IsSuccess || check.Result.Value<bool?>("can_withdraw_to") == true;
        }

        catch(ZecneroWalletUnknownOutcomeException)
        {
            return true;
        }
    }

    /// <summary>
    /// Whether the pool address is one of the wallet's own: null when the
    /// wallet service is not configured or does not answer.
    /// </summary>
    private async Task<bool?> PoolAddressIsWalletsAsync(CancellationToken ct)
    {
        if(wallet == null)
            return null;

        try
        {
            var check = await wallet.CallAsync(ZecneroWalletMethods.ValidateAddress, new { address = poolConfig.Address }, ct);

            if(!check.IsSuccess)
                return null;

            return check.Result["own_index"] is { Type: JTokenType.Integer };
        }

        catch(ZecneroWalletUnknownOutcomeException)
        {
            return null;
        }
    }

    public async ValueTask<Share> SubmitShareAsync(StratumConnection worker,
        CryptonoteSubmitShareRequest request, CryptonoteWorkerJob workerJob, CancellationToken ct)
    {
        Contract.RequiresNonNull(worker);
        Contract.RequiresNonNull(request);

        var context = worker.ContextAs<CryptonoteWorkerContext>();

        // Work stays good while the tip it extends is the tip: a template
        // that only gained transactions does not retire the previous one.
        var job = workerJob.DifficultyTemplate as ZecneroJob;
        var current = currentJob;

        if(job == null || current == null || job.PrevHash != current.PrevHash || workerJob.Height != job.BlockTemplate.Height)
            throw new StratumException(StratumError.MinusOne, "block expired");

        if(string.IsNullOrEmpty(request.Nonce) || workerJob.Submissions.ContainsKey(request.Nonce))
            throw new StratumException(StratumError.MinusOne, "duplicate share");

        // validate & process
        var (share, blockHex) = job.ProcessShare(request.Nonce, workerJob.ExtraNonce, request.Hash, worker);

        if(!workerJob.Submissions.TryAdd(request.Nonce, true))
            throw new StratumException(StratumError.MinusOne, "duplicate share");

        // enrich share with common data
        share.PoolId = poolConfig.Id;
        share.IpAddress = worker.RemoteEndpoint.Address.ToString();
        share.Miner = context.Miner;
        share.Worker = context.Worker;
        share.UserAgent = context.UserAgent;
        share.Source = clusterConfig.ClusterName;
        share.NetworkDifficulty = job.Difficulty;
        share.Created = clock.Now;

        // if block candidate, submit & check if accepted by network
        if(share.IsBlockCandidate)
        {
            // One block per tip, one at a time: a second winning share on the
            // same tip is a competing block at the same height, which the
            // node would not take over the first. It stays an ordinary share.
            await blockSubmission.WaitAsync(ct);

            try
            {
                if(blockAcceptedOn == job.PrevHash)
                {
                    logger.Info(() => $"A block on this tip already went to the node, not submitting another at height {share.BlockHeight}");

                    share.IsBlockCandidate = false;
                    share.BlockHash = null;
                }

                else
                {
                    logger.Info(() => $"Submitting block {share.BlockHeight} [{share.BlockHash[..6]}]");

                    share.IsBlockCandidate = await SubmitBlockAsync(share, blockHex);

                    if(share.IsBlockCandidate)
                        blockAcceptedOn = job.PrevHash;
                }
            }

            finally
            {
                blockSubmission.Release();
            }

            if(share.IsBlockCandidate)
            {
                logger.Info(() => $"Daemon accepted block {share.BlockHeight} [{share.BlockHash[..6]}] (miner identity withheld)");

                OnBlockFound();

                share.TransactionConfirmationData = share.BlockHash;
            }

            else
            {
                // clear fields that no longer apply
                share.TransactionConfirmationData = null;
            }
        }

        return share;
    }

    #endregion // API-Surface

    #region Overrides

    protected override void ConfigureDaemons()
    {
        var jsonSerializerSettings = ctx.Resolve<JsonSerializerSettings>();

        rpc = new RpcClient(daemonEndpoints.First(), jsonSerializerSettings, messageBus, poolConfig.Id);
    }

    protected override async Task<bool> AreDaemonsHealthyAsync(CancellationToken ct)
    {
        var response = await rpc.ExecuteAsync<ZecneroBlockchainInfo>(logger, ZecneroCommands.GetBlockchainInfo, ct, Array.Empty<object>());

        return response.Error == null && response.Response != null;
    }

    protected override async Task<bool> AreDaemonsConnectedAsync(CancellationToken ct)
    {
        await DetectNetworkAsync(ct);

        // a Regtest node has no peers
        if(isRegtest)
            return true;

        var response = await rpc.ExecuteAsync<JToken>(logger, ZecneroCommands.GetPeerInfo, ct, Array.Empty<object>());

        return response.Error == null && response.Response is JArray { Count: > 0 };
    }

    protected override async Task EnsureDaemonsSynchedAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));

        var syncPendingNotificationShown = false;

        do
        {
            var response = await GetBlockTemplateAsync(ct);

            if(response.Error == null && response.Response != null)
            {
                logger.Info(() => "All daemons synched with blockchain");
                break;
            }

            var message = response.Error?.Message ?? string.Empty;

            // The node pays every block to its own miner_address: without one
            // it never gives out work, and waiting would not change that.
            if(message.Contains("miner_address") || message.Contains("miner parameters are required"))
                throw new TrustedPoolStartupException("The node has no miner address: set miner_address under [mining] in zecnerod.toml to the pool wallet's mining address and restart zecnerod", poolConfig.Id);

            if(!syncPendingNotificationShown)
            {
                logger.Info(() => "Daemon is still syncing with network. Manager will be started once synced.");
                syncPendingNotificationShown = true;
            }

            var info = await rpc.ExecuteAsync<ZecneroBlockchainInfo>(logger, ZecneroCommands.GetBlockchainInfo, ct, Array.Empty<object>());

            if(info.Response != null)
                logger.Info(() => $"Daemon is at height {info.Response.Blocks} of about {Math.Max(info.Response.Blocks, info.Response.EstimatedHeight ?? 0)}");
        } while(await timer.WaitForNextTickAsync(ct));
    }

    private async Task DetectNetworkAsync(CancellationToken ct)
    {
        var info = await rpc.ExecuteAsync<ZecneroBlockchainInfo>(logger, ZecneroCommands.GetBlockchainInfo, ct, Array.Empty<object>());

        if(info.Error != null || info.Response == null)
            throw new PoolStartupException("Init RPC failed", poolConfig.Id);

        string network;

        switch(info.Response.Chain)
        {
            case "main":
                network = "Main";
                break;

            case "regtest":
                network = "Regtest";
                break;

            case "test":
            {
                var genesis = await rpc.ExecuteAsync<JToken>(logger, ZecneroCommands.GetBlockHash, ct, new object[] { 0 });

                if(genesis.Error != null || genesis.Response == null)
                    throw new PoolStartupException("Init RPC failed", poolConfig.Id);

                network = genesis.Response.Value<string>() == TestnetGenesisHash ? "Test" : "Regtest";
                break;
            }

            default:
                throw new TrustedPoolStartupException("Unsupported network type; verify daemon network and coin configuration", poolConfig.Id);
        }

        isRegtest = network == "Regtest";
        BlockchainStats.NetworkType = network;
    }

    protected override async Task PostStartInitAsync(CancellationToken ct)
    {
        instanceId = new byte[ZecneroConstants.InstanceIdLength];
        RandomNumberGenerator.Fill(instanceId);

        if(clusterConfig.InstanceId.HasValue)
            instanceId[0] = clusterConfig.InstanceId.Value;

        await DetectNetworkAsync(ct);

        // The pool address is where shielded funds come back to: it must be
        // an address payments can reach.
        if(!await ValidateAddressAsync(poolConfig.Address, ct))
            throw new TrustedPoolStartupException("The pool address is not a unified address of this network", poolConfig.Id);

        switch(await PoolAddressIsWalletsAsync(ct))
        {
            case false:
                throw new TrustedPoolStartupException("The wallet service does not own the configured pool address", poolConfig.Id);

            case null when wallet != null:
                logger.Warn(() => "The wallet service did not confirm that it owns the pool address");
                break;
        }

        BlockchainStats.RewardType = "POW";

        await UpdateNetworkStatsAsync(ct);

        // Periodically update network stats
        Observable.Interval(TimeSpan.FromMinutes(1))
            .Select(via => Observable.FromAsync(() =>
                Guard(() => UpdateNetworkStatsAsync(ct),
                    ex => RpcConsumerDiagnostics.Write(logger, NLog.LogLevel.Error, "ZecneroJobManager.PostStartInitAsync", failure: ex))))
            .Concat()
            .Subscribe();

        SetupJobUpdates(ct);
    }

    protected virtual void SetupJobUpdates(CancellationToken ct)
    {
        var blockSubmission = blockFoundSubject.Synchronize();

        var triggers = new List<IObservable<string>>
        {
            blockSubmission.Select(_ => JobRefreshBy.BlockFound)
        };

        // zecnerod has no block notification socket: the template is polled
        var pollingInterval = poolConfig.BlockRefreshInterval > 0 ? poolConfig.BlockRefreshInterval : 1000;

        triggers.Add(Observable.Timer(TimeSpan.FromMilliseconds(pollingInterval))
            .TakeUntil(blockSubmission)
            .Select(_ => JobRefreshBy.Poll)
            .Repeat());

        triggers.Add(Observable.Interval(TimeSpan.FromMilliseconds(1000))
            .Select(_ => JobRefreshBy.Initial)
            .TakeWhile(_ => !hasInitialBlockTemplate));

        Blocks = triggers.Merge()
            .Select(via => Observable.FromAsync(() => UpdateJob(ct, via)))
            .Concat()
            .Where(isNew => isNew)
            .Do(_ => hasInitialBlockTemplate = true)
            .Select(_ => Unit.Default)
            .Publish()
            .RefCount();
    }

    #endregion // Overrides
}
