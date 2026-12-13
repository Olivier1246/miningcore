using Miningcore.Rpc;
using System.Globalization;
using System.Reactive;
using System.Reactive.Linq;
using System.Reactive.Threading.Tasks;
using Autofac;
using AutoMapper;
using Microsoft.IO;
using Miningcore.Blockchain.Cryptonote;
using Miningcore.Blockchain.Cryptonote.StratumRequests;
using Miningcore.Blockchain.Cryptonote.StratumResponses;
using Miningcore.Configuration;
using Miningcore.JsonRpc;
using Miningcore.Messaging;
using Miningcore.Mining;
using Miningcore.Nicehash;
using Miningcore.Notifications.Messages;
using Miningcore.Payments;
using Miningcore.Persistence;
using Miningcore.Persistence.Repositories;
using Miningcore.Stratum;
using Miningcore.Time;
using Newtonsoft.Json;
using static Miningcore.Util.ActionUtils;

namespace Miningcore.Blockchain.Zecnero;

/// <summary>
/// Zecnero: the stratum dialect of the CryptoNote family (login, job, submit,
/// keepalived), which XMRig speaks, over work cut from zecnerod templates.
/// </summary>
[CoinFamily(CoinFamily.Zecnero)]
public class ZecneroPool : PoolBase
{
    public ZecneroPool(IComponentContext ctx,
        JsonSerializerSettings serializerSettings,
        IConnectionFactory cf,
        IStatsRepository statsRepo,
        IMapper mapper,
        IMasterClock clock,
        IMessageBus messageBus,
        RecyclableMemoryStreamManager rmsm,
        NicehashService nicehashService) :
        base(ctx, serializerSettings, cf, statsRepo, mapper, clock, messageBus, rmsm, nicehashService)
    {
    }

    private long currentJobId;

    private ZecneroJobManager manager;
    private string minerAlgo;

    private async Task OnLoginAsync(StratumConnection connection, Timestamped<JsonRpcRequest> tsRequest, CancellationToken ct)
    {
        var request = tsRequest.Value;
        var context = connection.ContextAs<CryptonoteWorkerContext>();

        if(request.Id == null)
            throw new StratumException(StratumError.MinusOne, "missing request id");

        var loginRequest = request.ParamsAs<CryptonoteLoginRequest>();

        if(string.IsNullOrEmpty(loginRequest?.Login))
            throw new StratumException(StratumError.MinusOne, "missing login");

        // The login is the address payments go to, then an optional worker
        // name. A unified address has no dot in it.
        var split = loginRequest.Login.Split('.');
        context.Miner = split[0].Trim();
        context.Worker = split.Length > 1 ? split[1].Trim() : null;
        context.UserAgent = loginRequest.UserAgent?.Trim();

        // validate login
        var result = await manager.ValidateAddressAsync(context.Miner, ct);

        if(result)
        {
            // extract control vars from password
            var passParts = loginRequest.Password?.Split(PasswordControlVarsSeparator);
            var staticDiff = GetStaticDiffFromPassparts(passParts);

            // Nicehash support
            var nicehashDiff = await GetNicehashStaticMinDiff(context, manager.Coin.Name, manager.Coin.GetAlgorithmName(), ct);

            if(nicehashDiff.HasValue)
            {
                if(!staticDiff.HasValue || nicehashDiff > staticDiff)
                {
                    logger.Info(() => $"[{connection.ConnectionId}] Nicehash detected. Using API supplied difficulty of {nicehashDiff.Value}");

                    staticDiff = nicehashDiff;
                }

                else
                    logger.Info(() => $"[{connection.ConnectionId}] Nicehash detected. Using miner supplied difficulty of {staticDiff.Value}");
            }

            var assignmentGate = await EnterAssignmentAsync(connection, ct);
            try
            {
                assignmentGate.Activate();
                ct.ThrowIfCancellationRequested();
                // Static diff
                if(staticDiff.HasValue && CryptonoteDifficulty.TryApplyStaticHint(context, staticDiff.Value, logger))
                {

                    logger.Info(() => $"[{connection.ConnectionId}] Static difficulty set to {context.Difficulty}");
                }

                // respond
                var loginResponse = new CryptonoteLoginResponse
                {
                    Id = connection.ConnectionId,
                    Job = CreateWorkerJob(connection)
                };

                context.IsSubscribed = context.IsAuthorized = true;

                // Nicehash's stupid validator insists on "error" property present
                // in successful responses which is a violation of the JSON-RPC spec
                // [Respect the goddamn standards Nicehack :(]
                var response = new JsonRpcResponse<object>(loginResponse, request.Id);

                if(context.IsNicehash || poolConfig.EnableAsicBoost == true)
                {
                    response.Extra = new Dictionary<string, object>();
                    response.Extra["error"] = null;
                }

                await connection.RespondAsync(response);

                // log association
                logger.Info(() => $"[{connection.ConnectionId}] Authorized worker (identity withheld)");
            }
            catch(Exception ex)
            {
                FailAssignmentPublication(connection, ex, ct);
                throw;
            }
            finally { assignmentGate.Release(); }
        }

        else
        {
            context.IsSubscribed = context.IsAuthorized = false;
            await connection.RespondErrorAsync(StratumError.MinusOne, "invalid login", request.Id);

            if(clusterConfig?.Banning?.BanOnLoginFailure is null or true)
            {
                if(BanClient(connection, loginFailureBanTimeout))
                    logger.Info(() => $"[{connection.ConnectionId}] Banning unauthorized worker (identity withheld) for {loginFailureBanTimeout.TotalSeconds} sec");

                Disconnect(connection);
            }
        }
    }

    private async Task OnGetJobAsync(StratumConnection connection, Timestamped<JsonRpcRequest> tsRequest, CancellationToken ct)
    {
        var assignmentGate = await EnterAssignmentAsync(connection, ct);
        try
        {
            assignmentGate.Activate();
            ct.ThrowIfCancellationRequested();
            var request = tsRequest.Value;
            var context = connection.ContextAs<CryptonoteWorkerContext>();

            if(request.Id == null)
                throw new StratumException(StratumError.MinusOne, "missing request id");

            var getJobRequest = request.ParamsAs<CryptonoteGetJobRequest>();

            // validate worker
            if(connection.ConnectionId != getJobRequest?.WorkerId || !context.IsAuthorized)
                throw new StratumException(StratumError.MinusOne, "unauthorized");

            var job = CreateWorkerJob(connection);

            // Nicehash's stupid validator insists on "error" property present
            // in successful responses which is a violation of the JSON-RPC spec
            // [Respect the goddamn standards Nicehack :(]
            var response = new JsonRpcResponse<object>(job, request.Id);

            if(context.IsNicehash || poolConfig.EnableAsicBoost == true)
            {
                response.Extra = new Dictionary<string, object>();
                response.Extra["error"] = null;
            }

            // respond
            await connection.RespondAsync(response);
        }
        catch(Exception ex)
        {
            FailAssignmentPublication(connection, ex, ct);
            throw;
        }
        finally { assignmentGate.Release(); }
    }

    private CryptonoteJobParams CreateWorkerJob(StratumConnection connection)
    {
        var context = connection.ContextAs<CryptonoteWorkerContext>();
        context.ApplyPendingDifficulty();
        WarnAboveCandidateTarget(connection);
        var job = new CryptonoteWorkerJob(NextJobId(), context.Difficulty);

        manager.PrepareWorkerJob(job, out var blob, out var target);

        // should never happen
        if(string.IsNullOrEmpty(blob) || string.IsNullOrEmpty(target))
            return null;

        var result = new CryptonoteJobParams
        {
            JobId = job.Id,
            Blob = blob,
            Target = target,
            Height = job.Height,
            SeedHash = job.SeedHash,
        };

        if(!string.IsNullOrEmpty(minerAlgo))
            result.Algorithm = minerAlgo;

        // update context
        lock(context)
        {
            context.AddJob(job, 4);
        }

        return result;
    }

    private async Task OnSubmitAsync(StratumConnection connection, Timestamped<JsonRpcRequest> tsRequest, CancellationToken ct)
    {
        var request = tsRequest.Value;
        var context = connection.ContextAs<CryptonoteWorkerContext>();

        try
        {
            if(request.Id == null)
                throw new StratumException(StratumError.MinusOne, "missing request id");

            // authorized worker
            if(!context.IsAuthorized)
                throw new StratumException(StratumError.MinusOne, "unauthorized");

            // check age of submission (aged submissions are usually caused by high server load)
            var requestAge = clock.Now - tsRequest.Timestamp.UtcDateTime;

            if(requestAge > maxShareAge)
            {
                logger.Warn(() => $"[{connection.ConnectionId}] Dropping stale share submission request (server overloaded?)");
                return;
            }

            // check request
            var submitRequest = request.ParamsAs<CryptonoteSubmitShareRequest>();

            // validate worker
            if(connection.ConnectionId != submitRequest?.WorkerId)
                throw new StratumException(StratumError.MinusOne, "cheater");

            // recognize activity
            context.LastActivity = clock.Now;

            CryptonoteWorkerJob job;

            lock(context)
            {
                var jobId = submitRequest?.JobId;

                if((job = context.GetJob(jobId)) == null)
                    throw new StratumException(StratumError.MinusOne, "invalid jobid");
            }

            // submit
            var share = await manager.SubmitShareAsync(connection, submitRequest, job, ct);

            // Nicehash's stupid validator insists on "error" property present
            // in successful responses which is a violation of the JSON-RPC spec
            // [Respect the goddamn standards Nicehack :(]
            var response = new JsonRpcResponse<object>(new CryptonoteResponseBase(), request.Id);

            if(context.IsNicehash || poolConfig.EnableAsicBoost == true)
            {
                response.Extra = new Dictionary<string, object>();
                response.Extra["error"] = null;
            }

            await PublishShareAndAcknowledgeAsync(share,
                () => connection.RespondAsync(response));

            // telemetry
            PublishTelemetry(TelemetryCategory.Share, clock.Now - tsRequest.Timestamp.UtcDateTime, true);

            logger.Info(() => $"[{connection.ConnectionId}] Share accepted: D={Math.Round(share.Difficulty, 3)}");

            // update pool stats
            if(share.IsBlockCandidate)
                poolStats.LastPoolBlockTime = clock.Now;

            // update client stats
            context.Stats.ValidShares++;

            await UpdateVarDiffAsync(connection, false, ct);
        }

        catch(StratumException ex)
        {
            // telemetry
            PublishTelemetry(TelemetryCategory.Share, clock.Now - tsRequest.Timestamp.UtcDateTime, false);

            // update client stats
            context.Stats.InvalidShares++;
            RpcConsumerDiagnostics.Write(logger, NLog.LogLevel.Info, "ZecneroPool.OnSubmitAsync", failure: ex, connectionId: connection.ConnectionId);

            // banning
            ConsiderBan(connection, context, poolConfig.Banning);

            throw;
        }
    }

    private string NextJobId()
    {
        return Interlocked.Increment(ref currentJobId).ToString(CultureInfo.InvariantCulture);
    }

    private async Task OnNewJobAsync()
    {
        logger.Info(() => "Broadcasting jobs");

        await Guard(() => ForEachMinerAssignmentAsync(async (connection, ct) =>
        {
            // send job
            var job = CreateWorkerJob(connection);
            await connection.NotifyAsync(CryptonoteStratumMethods.JobNotify, job);
        }));
    }

    #region Overrides

    protected override async Task SetupJobManager(CancellationToken ct)
    {
        manager = ctx.Resolve<ZecneroJobManager>();
        manager.Configure(poolConfig, clusterConfig);

        await manager.StartAsync(ct);

        if(poolConfig.EnableInternalStratum == true)
        {
            minerAlgo = GetMinerAlgo();

            disposables.Add(manager.Blocks
                .Select(_ => Observable.FromAsync(() =>
                    Guard(OnNewJobAsync,
                        ex=> RpcConsumerDiagnostics.Write(logger, NLog.LogLevel.Debug, "ZecneroPool.SetupJobManager", failure: ex))))
                .Concat()
                .Subscribe(_ => { }, ex =>
                {
                    RpcConsumerDiagnostics.Write(logger, NLog.LogLevel.Debug, "ZecneroPool.SetupJobManager", failure: ex);
                }));

            // start with initial blocktemplate
            await manager.Blocks.Take(1).ToTask(ct);
        }

        else
        {
            // keep updating NetworkStats
            disposables.Add(manager.Blocks.Subscribe());
        }
    }

    private static string GetMinerAlgo() => ZecneroConstants.AlgorithmV2;

    protected override async Task InitStatsAsync(CancellationToken ct)
    {
        await base.InitStatsAsync(ct);

        blockchainStats = manager.BlockchainStats;
    }

    protected override WorkerContextBase CreateWorkerContext()
    {
        return new CryptonoteWorkerContext();
    }

    protected override async Task OnRequestAsync(StratumConnection connection,
        Timestamped<JsonRpcRequest> tsRequest, CancellationToken ct)
    {
        if(!await AdmitDifficultyRequestAsync(connection, tsRequest.Value))
            return;

        var request = tsRequest.Value;
        var context = connection.ContextAs<CryptonoteWorkerContext>();

        try
        {
            switch(request.Method)
            {
                case CryptonoteStratumMethods.Login:
                    await OnLoginAsync(connection, tsRequest, ct);
                    break;

                case CryptonoteStratumMethods.GetJob:
                    await OnGetJobAsync(connection, tsRequest, ct);
                    break;

                case CryptonoteStratumMethods.Submit:
                    await OnSubmitAsync(connection, tsRequest, ct);
                    break;

                case CryptonoteStratumMethods.KeepAlive:
                    // recognize activity
                    context.LastActivity = clock.Now;
                    
                    // For some reasons, we would never send a reply here :/
                    // But the official XMRig documentation is explicit, we should reply: https://xmrig.com/docs/extensions/keepalive
                    // XMRig is such a gift, i wish more mining pool operators value open-source, the same way the XMRig devs do

                    // Nicehash's stupid validator insists on "error" property present
                    // in successful responses which is a violation of the JSON-RPC spec
                    // [Respect the goddamn standards Nicehack :(]
                    var response = new JsonRpcResponse<object>(new CryptonoteKeepAliveResponse(), request.Id);

                    if(context.IsNicehash || poolConfig.EnableAsicBoost == true)
                    {
                        response.Extra = new Dictionary<string, object>();
                        response.Extra["error"] = null;
                    }

                    await connection.RespondAsync(response);
                    break;

                default:
                    RpcConsumerDiagnostics.Write(logger, NLog.LogLevel.Debug, "ZecneroPool.OnRequestAsync");

                    await connection.RespondErrorAsync(StratumError.Other, $"Unsupported request {request.Method}", request.Id);
                    break;
            }
        }

        catch(StratumException ex)
        {
            await connection.RespondErrorAsync(ex.Code, ex.Message, request.Id, false);
        }
    }

    public override void Configure(PoolConfig pc, ClusterConfig cc)
    {
        CryptonoteDifficulty.ValidateShortTargetPool(pc);
        base.Configure(pc, cc);
    }

    public override double HashrateFromShares(double shares, double interval)
    {
        var result = shares / interval;
        return result;
    }

    protected override bool UsesCandidateDifficultyPolicy => true;
    protected override double CandidateAssignmentLimit => manager?.CandidateDifficultyLimit ?? double.MaxValue;

    public override double ShareMultiplier => 1;

    protected override async Task OnVarDiffUpdateAsync(StratumConnection connection, double newDiff, CancellationToken ct)
    {
        await base.OnVarDiffUpdateAsync(connection, newDiff, ct);

        if(connection.Context.ApplyPendingDifficulty())
        {
            // re-send job
            var job = CreateWorkerJob(connection);
            await connection.NotifyAsync(CryptonoteStratumMethods.JobNotify, job);
        }
    }

    #endregion // Overrides
}
