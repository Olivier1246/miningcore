using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Miningcore.Blockchain.Zecnero;
using Miningcore.Configuration;
using Newtonsoft.Json.Linq;
using Xunit;

namespace Miningcore.Tests.Blockchain.Zecnero;

public class ZecneroPayoutCycleTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "zecnero-ledger-" + Guid.NewGuid().ToString("N"));
    private readonly ZecneroPayoutLedger ledger;
    private readonly FakeWallet wallet = new();
    private readonly List<ZecneroLedgerBatch> debited = new();
    private readonly List<string> warnings = new();

    public ZecneroPayoutCycleTests()
    {
        ledger = new ZecneroPayoutLedger(Path.Combine(directory, "zecnero-payouts-test.json"));
    }

    public void Dispose()
    {
        if(Directory.Exists(directory))
            Directory.Delete(directory, true);
    }

    /// <summary>A stand-in for `zecnero-wallet serve` that keeps transactions by request id, as it does.</summary>
    private sealed class FakeWallet
    {
        public bool CaughtUp = true;
        public string SendError;
        public bool LoseSendAnswer;
        public readonly Dictionary<string, string> Status = new();
        public readonly Dictionary<string, (string TxId, string Payments)> Sends = new();
        public readonly List<string> Calls = new();
        public int Shields;

        public Task<ZecneroWalletResponse> Call(string method, object parameters, CancellationToken ct)
        {
            var p = parameters != null ? JObject.FromObject(parameters) : new JObject();
            Calls.Add(method);

            switch(method)
            {
                case ZecneroWalletMethods.GetInfo:
                    return Ok(new JObject { ["caught_up"] = CaughtUp });

                case ZecneroWalletMethods.Shield:
                    Shields++;
                    return Error("InsufficientFunds");

                case ZecneroWalletMethods.Send:
                {
                    if(SendError != null)
                        return Error(SendError);

                    var id = p.Value<string>("request_id");
                    var payments = p["payments"]!.ToString(Newtonsoft.Json.Formatting.None);

                    if(Sends.TryGetValue(id, out var known))
                    {
                        if(known.Payments != payments)
                            return Error("Refused");
                    }

                    else
                    {
                        known = ($"tx{Sends.Count + 1:d4}", payments);
                        Sends[id] = known;
                        Status[known.TxId] = "pending";
                    }

                    if(LoseSendAnswer)
                        throw new ZecneroWalletUnknownOutcomeException("timeout");

                    return Ok(new JObject { ["txid"] = known.TxId, ["request_id"] = id });
                }

                case ZecneroWalletMethods.TxStatus:
                {
                    var state = Status.GetValueOrDefault(p.Value<string>("txid"), "unknown");

                    return Ok(new JObject
                    {
                        ["status"] = state == "final" ? "mined" : state,
                        ["final"] = state == "final",
                    });
                }

                default:
                    throw new InvalidOperationException(method);
            }
        }

        private static Task<ZecneroWalletResponse> Ok(JToken result) => Task.FromResult(new ZecneroWalletResponse { Result = result });
        private static Task<ZecneroWalletResponse> Error(string kind) => Task.FromResult(new ZecneroWalletResponse { ErrorKind = kind, ErrorMessage = kind });
    }

    private Task RunAsync(params (string Address, long Amount)[] due)
    {
        var cycle = new ZecneroPayoutCycle("test", ledger, wallet.Call, batch =>
        {
            debited.Add(batch);
            return Task.CompletedTask;
        }, () => new DateTime(2026, 12, 13, 0, 0, 0, DateTimeKind.Utc), null, warnings.Add);

        return cycle.RunAsync(due.Select(x => new ZecneroLedgerPayment { Address = x.Address, Amount = x.Amount }).ToArray(), CancellationToken.None);
    }

    [Fact]
    public async Task ABalanceIsDebitedOnlyWhenItsTransactionIsFinal()
    {
        await RunAsync(("nu1a", 500), ("nu1b", 700));

        Assert.Single(wallet.Sends);
        Assert.Empty(debited);
        Assert.Single(ledger.Load());
        Assert.Equal("tx0001", ledger.Load()[0].TxId);

        // still owed in the pool's books, but in flight: not sent again
        wallet.Status["tx0001"] = "mined";
        await RunAsync(("nu1a", 500), ("nu1b", 700));

        Assert.Single(wallet.Sends);
        Assert.Empty(debited);

        wallet.Status["tx0001"] = "final";
        await RunAsync(("nu1a", 500), ("nu1b", 700));

        Assert.Single(debited);
        Assert.Equal(new long[] { 500, 700 }, debited[0].Payments.Select(x => x.Amount));
        Assert.Empty(ledger.Load());
    }

    [Fact]
    public async Task TheCycleThatDebitsABatchDoesNotPayItsAddressesAgain()
    {
        // Seen on the lab on 2026-12-13: the balances handed to a cycle are
        // read before it debits anything, so the cycle that found a payment
        // final paid the same balance a second time.
        await RunAsync(("nu1a", 500));
        wallet.Status["tx0001"] = "final";

        await RunAsync(("nu1a", 500), ("nu1c", 900));

        Assert.Single(debited);
        Assert.Equal(2, wallet.Sends.Count);
        Assert.DoesNotContain("nu1a", wallet.Sends.Values.Last().Payments);
        Assert.Contains("nu1c", wallet.Sends.Values.Last().Payments);
    }

    [Fact]
    public async Task ALostAnswerIsAskedAgainUnderTheSameRequestId()
    {
        wallet.LoseSendAnswer = true;
        await RunAsync(("nu1a", 500));

        var batch = Assert.Single(ledger.Load());
        Assert.Null(batch.TxId);
        Assert.Single(wallet.Sends);

        wallet.LoseSendAnswer = false;
        await RunAsync(("nu1a", 500));

        // same id: the wallet answered with the transaction it had built
        Assert.Single(wallet.Sends);
        Assert.Equal(batch.RequestId, wallet.Sends.Keys.Single());
        Assert.Equal("tx0001", Assert.Single(ledger.Load()).TxId);
        Assert.Empty(debited);
    }

    [Theory]
    [InlineData("rejected")]
    [InlineData("expired")]
    public async Task ARejectedOrExpiredTransactionLeavesTheBalanceDueUnderANewId(string state)
    {
        await RunAsync(("nu1a", 500));
        var first = wallet.Sends.Keys.Single();

        wallet.Status["tx0001"] = state;
        await RunAsync(("nu1a", 500));

        Assert.Empty(debited);
        Assert.Empty(ledger.Load());
        Assert.Single(wallet.Sends);

        await RunAsync(("nu1a", 500));

        Assert.Equal(2, wallet.Sends.Count);
        Assert.NotEqual(first, wallet.Sends.Keys.Last());
        Assert.Empty(debited);
    }

    [Theory]
    [InlineData("InsufficientFunds")]
    [InlineData("NotSynced")]
    [InlineData("ShieldedOnly")]
    public async Task ARefusedSendIsForgottenAndNothingIsDebited(string kind)
    {
        wallet.SendError = kind;
        await RunAsync(("nu1a", 500));

        Assert.Empty(ledger.Load());
        Assert.Empty(debited);
        Assert.Contains(warnings, x => x.Contains(kind));
    }

    [Fact]
    public async Task NothingIsSentWhileTheWalletIsCatchingUp()
    {
        wallet.CaughtUp = false;
        await RunAsync(("nu1a", 500));

        Assert.Equal(new[] { ZecneroWalletMethods.GetInfo }, wallet.Calls);
        Assert.False(File.Exists(ledger.Path));
    }

    [Fact]
    public async Task PaymentsGoInBatchesOfFiftyEachUnderItsOwnId()
    {
        var due = Enumerable.Range(0, 120).Select(i => ($"nu1x{i:d3}", 1000L + i)).ToArray();

        await RunAsync(due);

        Assert.Equal(3, wallet.Sends.Count);
        Assert.Equal(3, wallet.Sends.Keys.Distinct().Count());
        Assert.Equal(new[] { 50, 50, 20 }, ledger.Load().Select(x => x.Payments.Length));
        Assert.Equal(1, wallet.Shields);
    }

    [Fact]
    public async Task ZeroAmountsAreNotSent()
    {
        await RunAsync(("nu1a", 0));

        Assert.Empty(wallet.Sends);
    }

    [Fact]
    public void ALedgerThatCannotBeReadStopsThePayout()
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(ledger.Path, "[{\"RequestId\":\"\",\"Payments\":[]}]");

        Assert.Throws<InvalidDataException>(() => ledger.Load());
    }

    [Theory]
    [InlineData(null, 30)]
    [InlineData(5, 21)]
    [InlineData(21, 21)]
    [InlineData(60, 60)]
    public void ConfirmationsAreNeverUnderTwentyOne(int? configured, int expected)
    {
        Assert.Equal(expected, ZecneroPayoutHandler.EffectiveMinimumConfirmations(configured));
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public HttpRequestMessage Last;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Last = request;
            return Task.FromResult(answer(request));
        }
    }

    private static ZecneroWalletClient Client(StubHandler handler) =>
        new(new DaemonEndpointConfig { Host = "192.0.2.40", Port = 8735, Password = "0123456789abcdef0123456789abcdef" }, handler);

    private static HttpResponseMessage Json(HttpStatusCode code, string body) =>
        new(code) { Content = new StringContent(body) };

    [Fact]
    public async Task TheClientSendsTheTokenAndReadsAResult()
    {
        var handler = new StubHandler(_ => Json(HttpStatusCode.OK, "{\"jsonrpc\":\"2.0\",\"id\":1,\"result\":{\"txid\":\"ab\"}}"));

        var response = await Client(handler).CallAsync("send", new { request_id = "r" }, CancellationToken.None);

        Assert.True(response.IsSuccess);
        Assert.Equal("ab", response.Result.Value<string>("txid"));
        Assert.Equal("Bearer", handler.Last.Headers.Authorization!.Scheme);
        Assert.Equal("0123456789abcdef0123456789abcdef", handler.Last.Headers.Authorization.Parameter);
        Assert.Equal("http://192.0.2.40:8735/", handler.Last.RequestUri!.ToString());
    }

    [Fact]
    public async Task AWalletErrorIsARefusalWithItsKind()
    {
        var handler = new StubHandler(_ => Json(HttpStatusCode.OK,
            "{\"error\":{\"code\":-32000,\"data\":{\"kind\":\"InsufficientFunds\",\"needed\":1},\"message\":\"insufficient funds\"},\"id\":1,\"jsonrpc\":\"2.0\"}"));

        var response = await Client(handler).CallAsync("send", null, CancellationToken.None);

        Assert.False(response.IsSuccess);
        Assert.Equal("InsufficientFunds", response.ErrorKind);
    }

    [Fact]
    public async Task ARefusedTokenIsARefusal()
    {
        var handler = new StubHandler(_ => Json(HttpStatusCode.Unauthorized, "{\"error\":\"missing or wrong bearer token\"}"));

        var response = await Client(handler).CallAsync("send", null, CancellationToken.None);

        Assert.Equal("Unauthorized", response.ErrorKind);
    }

    [Fact]
    public async Task AnAnswerThatIsNotJsonRpcOrNoAnswerIsAnUnknownOutcome()
    {
        var html = new StubHandler(_ => Json(HttpStatusCode.BadGateway, "<html>502</html>"));
        await Assert.ThrowsAsync<ZecneroWalletUnknownOutcomeException>(() => Client(html).CallAsync("send", null, CancellationToken.None));

        var busy = new StubHandler(_ => Json(HttpStatusCode.ServiceUnavailable, "{\"error\":\"busy\"}"));
        await Assert.ThrowsAsync<ZecneroWalletUnknownOutcomeException>(() => Client(busy).CallAsync("send", null, CancellationToken.None));

        var down = new StubHandler(_ => throw new HttpRequestException("connection refused"));
        await Assert.ThrowsAsync<ZecneroWalletUnknownOutcomeException>(() => Client(down).CallAsync("send", null, CancellationToken.None));
    }

    [Fact]
    public void TheClientNeedsTheToken()
    {
        Assert.Throws<InvalidDataException>(() => new ZecneroWalletClient(new DaemonEndpointConfig { Host = "h", Port = 1 }));
    }
}
