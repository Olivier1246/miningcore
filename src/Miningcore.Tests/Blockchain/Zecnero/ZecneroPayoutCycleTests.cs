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
    private readonly List<ZecneroLedgerPayment[]> debits = new();
    private bool minersPayFees;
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
        public readonly Dictionary<string, long> Fees = new();
        public int Shields;

        /// <summary>Set: the wallet answers a send with this fee for that many payments.</summary>
        public Func<int, long> SendFee;

        /// <summary>Set: a shield succeeds and pays this fee.</summary>
        public long? ShieldFee;

        /// <summary>Set: what the wallet can spend; a send it cannot cover with its fee is refused.</summary>
        public long? Funds;

        public long FeesPaid;
        public int SendsRefused;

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

                    if(ShieldFee == null)
                        return Error("InsufficientFunds");

                    FeesPaid += ShieldFee.Value;
                    return Ok(new JObject { ["txid"] = $"shield{Shields:d4}", ["fee"] = ShieldFee.Value });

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
                        var sent = p["payments"]!.Sum(x => x.Value<long>("amount"));
                        var fee = SendFee?.Invoke(p["payments"]!.Count()) ?? 0;

                        if(Funds != null && sent + fee > Funds)
                        {
                            SendsRefused++;
                            return Error("InsufficientFunds");
                        }

                        Funds -= sent + fee;
                        FeesPaid += fee;
                        Fees[id] = fee;
                        known = ($"tx{Sends.Count + 1:d4}", payments);
                        Sends[id] = known;
                        Status[known.TxId] = "pending";
                    }

                    if(LoseSendAnswer)
                        throw new ZecneroWalletUnknownOutcomeException("timeout");

                    var answer = new JObject { ["txid"] = known.TxId, ["request_id"] = id };

                    if(SendFee != null)
                        answer["fee"] = Fees[id];

                    return Ok(answer);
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
        var cycle = new ZecneroPayoutCycle("test", ledger, wallet.Call, (batch, amounts) =>
        {
            debited.Add(batch);
            debits.Add(amounts);
            return Task.CompletedTask;
        }, () => new DateTime(2026, 12, 13, 0, 0, 0, DateTimeKind.Utc), null, warnings.Add, minersPayFees);

        return cycle.RunAsync(due.Select(x => new ZecneroLedgerPayment { Address = x.Address, Amount = x.Amount }).ToArray(), CancellationToken.None);
    }

    [Fact]
    public async Task ABalanceIsDebitedOnlyWhenItsTransactionIsFinal()
    {
        await RunAsync(("nu1a", 500), ("nu1b", 700));

        Assert.Single(wallet.Sends);
        Assert.Empty(debited);
        Assert.Single(ledger.Load().Batches);
        Assert.Equal("tx0001", ledger.Load().Batches[0].TxId);

        // still owed in the pool's books, but in flight: not sent again
        wallet.Status["tx0001"] = "mined";
        await RunAsync(("nu1a", 500), ("nu1b", 700));

        Assert.Single(wallet.Sends);
        Assert.Empty(debited);

        wallet.Status["tx0001"] = "final";
        await RunAsync(("nu1a", 500), ("nu1b", 700));

        Assert.Single(debited);
        Assert.Equal(new long[] { 500, 700 }, debited[0].Payments.Select(x => x.Amount));
        Assert.Equal(new long[] { 500, 700 }, debits[0].Select(x => x.Amount));
        Assert.Equal(0, ledger.Load().CarriedFees);
        Assert.Empty(ledger.Load().Batches);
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

        var batch = Assert.Single(ledger.Load().Batches);
        Assert.Null(batch.TxId);
        Assert.Single(wallet.Sends);

        wallet.LoseSendAnswer = false;
        await RunAsync(("nu1a", 500));

        // same id: the wallet answered with the transaction it had built
        Assert.Single(wallet.Sends);
        Assert.Equal(batch.RequestId, wallet.Sends.Keys.Single());
        Assert.Equal("tx0001", Assert.Single(ledger.Load().Batches).TxId);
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
        Assert.Empty(ledger.Load().Batches);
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

        Assert.Empty(ledger.Load().Batches);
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
        Assert.Equal(new[] { 50, 50, 20 }, ledger.Load().Batches.Select(x => x.Payments.Length));
        Assert.Equal(1, wallet.Shields);
    }

    private long[] SentAmounts(int send = -1)
    {
        var payments = send < 0 ? wallet.Sends.Values.Last().Payments : wallet.Sends.Values.ElementAt(send).Payments;

        return JArray.Parse(payments).Select(x => x.Value<long>("amount")).ToArray();
    }

    private async Task MakeFinalAsync(string txId, params (string Address, long Amount)[] due)
    {
        wallet.Status[txId] = "final";
        await RunAsync(due);
    }

    [Theory]
    [InlineData(1, 10_000)]
    [InlineData(2, 15_000)]
    [InlineData(50, 255_000)]
    public void TheExpectedFeeIsOneActionPerPaymentAndOneForTheChange(int payments, long fee)
    {
        // The wallet's documentation: 10,000 for one payment with change, about 255,000 for 50.
        Assert.Equal(fee, ZecneroPayoutFees.Expected(payments));
    }

    [Fact]
    public void FeesAreSplitInProportionAndAddUpExactly()
    {
        Assert.Equal(new long[] { 11_250, 3_750 }, ZecneroPayoutFees.Split(15_000, new long[] { 600_000_000, 200_000_000 }));

        // 10 between three equal balances: the unit left goes to the first.
        Assert.Equal(new long[] { 4, 3, 3 }, ZecneroPayoutFees.Split(10, new long[] { 7, 7, 7 }));

        // The units left go to the largest balances.
        Assert.Equal(new long[] { 1, 3, 6 }, ZecneroPayoutFees.Split(10, new long[] { 10, 30, 55 }));

        Assert.Equal(new long[] { 0, 0 }, ZecneroPayoutFees.Split(0, new long[] { 5, 9 }));

        var random = new Random(20261218);

        for(var i = 0; i < 500; i++)
        {
            var balances = Enumerable.Range(0, random.Next(1, 51)).Select(_ => random.NextInt64(1, 5_000_000_000)).ToArray();
            var total = random.NextInt64(0, 2_000_000);
            var shares = ZecneroPayoutFees.Split(total, balances);

            Assert.Equal(total, shares.Sum());

            for(var j = 0; j < balances.Length; j++)
            {
                var exact = (double) total * balances[j] / balances.Sum();
                Assert.InRange(shares[j], Math.Floor(exact) - 1, Math.Floor(exact) + 1);
            }
        }
    }

    [Fact]
    public async Task WithoutTheSettingThePoolPaysEveryFee()
    {
        wallet.SendFee = _ => 15_000;
        wallet.ShieldFee = 15_000;

        await RunAsync(("nu1a", 600_000_000), ("nu1b", 200_000_000));

        Assert.Equal(new long[] { 600_000_000, 200_000_000 }, SentAmounts());

        await MakeFinalAsync("tx0001");

        Assert.Equal(new long[] { 600_000_000, 200_000_000 }, debits[0].Select(x => x.Amount));
        Assert.Equal(0, ledger.Load().CarriedFees);
        Assert.DoesNotContain("MinersPayFees", File.ReadAllText(ledger.Path));
    }

    [Fact]
    public async Task MinersPayTheFeeOfTheirTransactionInProportion()
    {
        minersPayFees = true;
        wallet.SendFee = n => ZecneroPayoutFees.Expected(n);

        // exactly what is owed: nothing over to pay a fee with
        wallet.Funds = 800_000_000;

        await RunAsync(("nu1a", 600_000_000), ("nu1b", 200_000_000));

        Assert.Equal(new long[] { 599_988_750, 199_996_250 }, SentAmounts());
        Assert.Equal(0, wallet.Funds);
        Assert.Empty(debits);

        await MakeFinalAsync("tx0001");

        // the whole balance leaves the books: what was received and the share of the fee
        Assert.Equal(new long[] { 600_000_000, 200_000_000 }, debits[0].Select(x => x.Amount));
        Assert.Equal(0, ledger.Load().CarriedFees);
        Assert.Empty(ledger.Load().Batches);
    }

    [Fact]
    public async Task TheFeesOfShieldingAreChargedToTheNextPaymentOnce()
    {
        minersPayFees = true;
        wallet.SendFee = n => ZecneroPayoutFees.Expected(n);
        wallet.ShieldFee = 15_000;

        await RunAsync(("nu1a", 600_000_000), ("nu1b", 200_000_000));

        // 15,000 of shielding and 15,000 of payment, three quarters and one quarter
        Assert.Equal(new long[] { 599_977_500, 199_992_500 }, SentAmounts());
        Assert.Equal(15_000, ledger.Load().CarriedFees);

        // While that batch is in flight another address is paid: it bears the
        // new shield (15,000) and its own transaction (10,000), not the first shield again.
        await RunAsync(("nu1a", 600_000_000), ("nu1b", 200_000_000), ("nu1c", 100_000_000));

        Assert.Equal(new long[] { 99_975_000 }, SentAmounts());
        Assert.Equal(30_000, ledger.Load().CarriedFees);

        wallet.ShieldFee = null;
        wallet.Status["tx0001"] = "final";
        await MakeFinalAsync("tx0002");

        Assert.Equal(new long[] { 600_000_000, 200_000_000 }, debits[0].Select(x => x.Amount));
        Assert.Equal(new long[] { 100_000_000 }, debits[1].Select(x => x.Amount));
        Assert.Equal(0, ledger.Load().CarriedFees);

        // every unit of fee the wallet paid was charged to a miner
        var received = SentAmounts(0).Sum() + SentAmounts(1).Sum();
        Assert.Equal(wallet.FeesPaid, 900_000_000 - received);
    }

    [Fact]
    public async Task AFeeLowerThanExpectedStaysInTheMinersBalances()
    {
        minersPayFees = true;
        wallet.SendFee = _ => 10_000;

        await RunAsync(("nu1a", 600_000_000), ("nu1b", 200_000_000));

        Assert.Equal(new long[] { 599_988_750, 199_996_250 }, SentAmounts());

        await MakeFinalAsync("tx0001");

        // charged 7,500 and 2,500 of the 10,000 really paid: 3,750 and 1,250 stay owed
        Assert.Equal(new long[] { 599_996_250, 199_998_750 }, debits[0].Select(x => x.Amount));
        Assert.Equal(0, ledger.Load().CarriedFees);
    }

    [Fact]
    public async Task AFeeHigherThanExpectedIsCarriedToTheNextPayment()
    {
        minersPayFees = true;
        wallet.SendFee = _ => 25_000;

        await RunAsync(("nu1a", 600_000_000), ("nu1b", 200_000_000));
        await MakeFinalAsync("tx0001");

        Assert.Equal(new long[] { 600_000_000, 200_000_000 }, debits[0].Select(x => x.Amount));
        Assert.Equal(10_000, ledger.Load().CarriedFees);

        // next payment: its own expected 10,000 and the 10,000 carried; it costs 25,000 again
        await RunAsync(("nu1c", 100_000_000));

        Assert.Equal(new long[] { 99_980_000 }, SentAmounts());

        await MakeFinalAsync("tx0002");

        Assert.Equal(new long[] { 100_000_000 }, debits[1].Select(x => x.Amount));
        Assert.Equal(15_000, ledger.Load().CarriedFees);
        Assert.Equal(wallet.FeesPaid, 20_000 + 15_000 + ledger.Load().CarriedFees);
    }

    [Fact]
    public async Task AWalletShortOfTheRealFeeIsAskedAgainWithTheLargestFee()
    {
        minersPayFees = true;

        // five notes to spend for one payment: 25,000 where 10,000 was expected
        wallet.SendFee = _ => 25_000;
        wallet.Funds = 600_000_000;

        await RunAsync(("nu1a", 600_000_000));

        Assert.Equal(1, wallet.SendsRefused);
        Assert.Single(wallet.Sends);
        Assert.Equal(new long[] { 599_000_000 }, SentAmounts());
        Assert.Equal(1_000_000, Assert.Single(ledger.Load().Batches).ExpectedFee);

        await MakeFinalAsync("tx0001");

        // debited what it received and the 25,000 really paid; 975,000 stay owed to it
        Assert.Equal(new long[] { 599_025_000 }, debits[0].Select(x => x.Amount));
        Assert.Equal(0, ledger.Load().CarriedFees);
        Assert.Equal(975_000, wallet.Funds);
    }

    [Fact]
    public async Task AWalletShortOfFundsIsAskedTwiceAtMostAndNothingIsKept()
    {
        minersPayFees = true;
        wallet.SendFee = n => ZecneroPayoutFees.Expected(n);
        wallet.Funds = 1_000;

        await RunAsync(("nu1a", 600_000_000));

        Assert.Equal(2, wallet.SendsRefused);
        Assert.Empty(wallet.Sends);
        Assert.Empty(ledger.Load().Batches);
        Assert.Empty(debits);
    }

    [Fact]
    public async Task FeesThatReachABalanceDeferThePayment()
    {
        minersPayFees = true;
        wallet.SendFee = n => ZecneroPayoutFees.Expected(n);

        await RunAsync(("nu1a", 10_000));

        Assert.Empty(wallet.Sends);
        Assert.False(File.Exists(ledger.Path) && ledger.Load().Batches.Count > 0);
        Assert.Contains(warnings, x => x.Contains("deferred"));
    }

    [Theory]
    [InlineData("rejected")]
    [InlineData("expired")]
    public async Task ATransactionThatNeverWentOutChargesNoFee(string state)
    {
        minersPayFees = true;
        wallet.SendFee = n => ZecneroPayoutFees.Expected(n);
        wallet.ShieldFee = 15_000;

        await RunAsync(("nu1a", 600_000_000));

        wallet.ShieldFee = null;
        wallet.Status["tx0001"] = state;
        await RunAsync();

        Assert.Empty(debits);
        Assert.Empty(ledger.Load().Batches);

        // the shield is still to charge: the next payment takes it
        Assert.Equal(15_000, ledger.Load().CarriedFees);

        await RunAsync(("nu1a", 600_000_000));

        Assert.Equal(new long[] { 599_975_000 }, SentAmounts());
    }

    [Fact]
    public async Task AWalletThatDoesNotTellItsFeeIsTakenAtTheExpectedOne()
    {
        minersPayFees = true;

        await RunAsync(("nu1a", 600_000_000));
        await MakeFinalAsync("tx0001");

        Assert.Equal(new long[] { 599_990_000 }, SentAmounts());
        Assert.Equal(new long[] { 600_000_000 }, debits[0].Select(x => x.Amount));
        Assert.Equal(0, ledger.Load().CarriedFees);
    }

    [Fact]
    public async Task ALedgerWrittenBeforeTheSettingIsReadAndSettledAsItWas()
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(ledger.Path,
            "[{\"RequestId\":\"pay-test-old\",\"Payments\":[{\"Address\":\"nu1a\",\"Amount\":500}],\"TxId\":\"txold\",\"Created\":\"2026-12-13T00:00:00Z\"}]");

        minersPayFees = true;
        wallet.Status["txold"] = "final";

        await RunAsync();

        Assert.Equal(new long[] { 500 }, debits[0].Select(x => x.Amount));
        Assert.Equal(0, ledger.Load().CarriedFees);
        Assert.Empty(ledger.Load().Batches);
        Assert.StartsWith("{", File.ReadAllText(ledger.Path));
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
