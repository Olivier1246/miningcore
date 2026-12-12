using System;
using System.Threading;
using System.Threading.Tasks;
using Miningcore.Blockchain.Bitcoin;
using Miningcore.Blockchain.Bitcoin.DaemonResponses;
using Miningcore.Persistence.Model;
using Miningcore.Rpc;
using Newtonsoft.Json.Linq;
using Xunit;
using DaemonBlock = Miningcore.Blockchain.Bitcoin.DaemonResponses.Block;

namespace Miningcore.Tests.Blockchain.Bitcoin;

public partial class BitcoinPayoutHandlerTests
{
    [Theory]
    [InlineData("litecoin", 102, "immature", 101, false)]
    [InlineData("litecoin", 102, "generate", 101, false)]
    [InlineData("litecoin", 102, "generate", 102, true)]
    [InlineData("litecoin", 102, "generate", 103, true)]
    [InlineData("dogecoin", 251, "generate", 61, false)]
    [InlineData("dogecoin", 251, "generate", 250, false)]
    [InlineData("dogecoin", 251, "generate", 251, true)]
    [InlineData("dogecoin", 251, "generate", 252, true)]
    [InlineData("dogecoin", 10, "generate", 10, true)]
    [InlineData("dogecoin", 500, "generate", 499, false)]
    [InlineData("dogecoin", 500, "generate", 500, true)]
    [InlineData("dogecoin", 10, "immature", 1000, false)]
    public async Task CustodialConfirmation_RequiresWalletMaturityAndOperatorThreshold(
        string coin, int threshold, string category, int confirmations, bool confirmed)
    {
        var fixture = await CreateFixtureAsync(coinTemplate: coin, minimumConfirmations: threshold);
        var block = PendingBlock("coinbase-txid");
        block.Reward = 75m;
        block.Type = coin == "litecoin" ? "merged-parent" : "auxpow";
        fixture.Handler.TransactionResponse = SuccessTransaction(category, 75m, confirmations);
        for(var cycle = 0; cycle < 2; cycle++)
        {
            Assert.Single(await fixture.Handler.ClassifyBlocksAsync(fixture.Pool,
                new[] { block }, CancellationToken.None));
            Assert.Equal(confirmed ? BlockStatus.Confirmed : BlockStatus.Pending, block.Status);
            Assert.Equal(confirmed, block.NotifyBlockUnlockedOnUpdate);
            Assert.Equal("coinbase-txid", block.TransactionConfirmationData);
            if(threshold > 0)
                Assert.Equal(75m, block.Reward);
            Assert.Equal(confirmed ? 1 : threshold > 0
                ? Math.Min(0.999d, (double) confirmations / threshold) : 0,
                block.ConfirmationProgress);
        }
    }

    // XtraPool: creditImmatureRewards lets the operator's threshold decide before maturity.
    [Theory]
    [InlineData("bitcoin", true, 6, "immature", 5, false)]
    [InlineData("bitcoin", true, 6, "immature", 6, true)]
    [InlineData("bitcoin", true, 6, "immature", 99, true)]
    [InlineData("bitcoin", true, 6, "generate", 150, true)]
    [InlineData("litecoin", true, 15, "immature", 14, false)]
    [InlineData("litecoin", true, 15, "immature", 15, true)]
    [InlineData("dogecoin", true, 30, "immature", 30, true)]
    [InlineData("bitcoin", false, 6, "immature", 6, false)]
    [InlineData("bitcoin", false, 6, "immature", 99, false)]
    [InlineData("bitcoin", false, 6, "generate", 101, true)]
    public async Task CustodialConfirmation_CreditImmatureRewards_UsesOperatorThresholdAlone(
        string coin, bool creditImmature, int threshold, string category, int confirmations, bool confirmed)
    {
        var fixture = await CreateFixtureAsync(coinTemplate: coin, minimumConfirmations: threshold,
            creditImmatureRewards: creditImmature);
        var block = PendingBlock("coinbase-txid");
        block.Reward = 75m;
        fixture.Handler.TransactionResponse = SuccessTransaction(category, 75m, confirmations);
        for(var cycle = 0; cycle < 2; cycle++)
        {
            Assert.Single(await fixture.Handler.ClassifyBlocksAsync(fixture.Pool,
                new[] { block }, CancellationToken.None));
            Assert.Equal(confirmed ? BlockStatus.Confirmed : BlockStatus.Pending, block.Status);
            Assert.Equal(confirmed, block.NotifyBlockUnlockedOnUpdate);
            // The wallet reports no credit while immature: the recorded reward is kept.
            Assert.Equal(75m, block.Reward);
        }
    }

    private static RpcResponse<JToken>[] ImmatureTransaction(int confirmations,
        params (string Address, decimal Amount)[] outputs) => new[]
    {
        new RpcResponse<JToken>(JObject.FromObject(new
        {
            amount = 0m, confirmations, generated = true, blockindex = 0,
            blockhash = "doge-block", txid = "coinbase-txid",
            details = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(outputs,
                o => new { address = o.Address, category = "immature", amount = o.Amount })),
        })),
    };

    // A pending block carries no reward: it is read from the outputs paid to the pool address.
    [Theory]
    [InlineData("pool-address", 49.5, null, 0, true, 49.5)]
    [InlineData("pool-address", 49.5, "fee-address", 0.5, true, 49.5)]
    [InlineData("fee-address", 0.5, null, 0, false, 0)]
    [InlineData("other-address", 49.5, "fee-address", 0.5, false, 0)]
    [InlineData(null, 49.5, null, 0, false, 0)]
    public async Task CustodialConfirmation_CreditImmatureRewards_TakesTheRewardPaidToThePoolAddress(
        string first, double firstAmount, string second, double secondAmount, bool confirmed, double reward)
    {
        var fixture = await CreateFixtureAsync(coinTemplate: "bitcoin", minimumConfirmations: 6,
            creditImmatureRewards: true);
        fixture.Config.Address = "pool-address";
        var block = PendingBlock("coinbase-txid");
        block.Reward = 0m;
        fixture.Handler.TransactionResponse = second == null
            ? ImmatureTransaction(20, (first, (decimal) firstAmount))
            : ImmatureTransaction(20, (first, (decimal) firstAmount), (second, (decimal) secondAmount));
        await fixture.Handler.ClassifyBlocksAsync(fixture.Pool, new[] { block }, CancellationToken.None);
        Assert.Equal(confirmed ? BlockStatus.Confirmed : BlockStatus.Pending, block.Status);
        Assert.Equal((decimal) reward, block.Reward);
    }

    [Fact]
    public async Task CustodialConfirmation_CreditImmatureRewards_NeedsAPoolAddress()
    {
        var fixture = await CreateFixtureAsync(coinTemplate: "bitcoin", minimumConfirmations: 6,
            creditImmatureRewards: true);
        var block = PendingBlock("coinbase-txid");
        block.Reward = 0m;
        fixture.Handler.TransactionResponse = ImmatureTransaction(20, (null, 49.5m));
        await fixture.Handler.ClassifyBlocksAsync(fixture.Pool, new[] { block }, CancellationToken.None);
        Assert.Equal(BlockStatus.Pending, block.Status);
        Assert.Equal(0m, block.Reward);
    }

    [Theory]
    [InlineData("chain-inactive")]
    [InlineData("chain-shallow")]
    public async Task CustodialConfirmation_CreditImmatureRewards_StillNeedsTheActiveChain(string fault)
    {
        var fixture = await CreateFixtureAsync(coinTemplate: "bitcoin", minimumConfirmations: 6,
            creditImmatureRewards: true);
        var block = PendingBlock("coinbase-txid");
        block.Reward = 75m;
        fixture.Handler.TransactionResponse = SuccessTransaction("immature", 75m, 20);
        fixture.Handler.BlockResponse = new RpcResponse<DaemonBlock>(new DaemonBlock
        {
            Hash = "doge-block", Height = 100,
            Confirmations = fault == "chain-inactive" ? -1 : 5,
            Transactions = new[] { "coinbase-txid" },
        });
        await fixture.Handler.ClassifyBlocksAsync(fixture.Pool, new[] { block }, CancellationToken.None);
        Assert.Equal(BlockStatus.Pending, block.Status);
    }

    [Theory]
    [InlineData(false, 250, false)]
    [InlineData(false, 251, true)]
    [InlineData(true, 101, false)]
    [InlineData(true, 102, true)]
    public async Task CustodialConfirmation_DefaultsToTemplateThenFamily(
        bool familyFallback, int confirmations, bool confirmed)
    {
        Assert.Equal(102, BitcoinConstants.CoinbaseMinConfimations);
        var fixture = await CreateFixtureAsync(useFamilyFallback: familyFallback);
        fixture.Handler.TransactionResponse = SuccessTransaction("generate", 50m, confirmations);
        var block = PendingBlock("coinbase-txid");
        await fixture.Handler.ClassifyBlocksAsync(fixture.Pool, new[] { block }, CancellationToken.None);
        Assert.Equal(confirmed ? BlockStatus.Confirmed : BlockStatus.Pending, block.Status);
    }

    [Theory]
    [InlineData("confirmations", "null")]
    [InlineData("confirmations", "0")]
    [InlineData("confirmations", "-1")]
    [InlineData("confirmations", "251.1")]
    [InlineData("confirmations", "\"251\"")]
    [InlineData("confirmations", "\"invalid\"")]
    [InlineData("confirmations", "true")]
    [InlineData("confirmations", "2147483648")]
    [InlineData("confirmations", "{}")]
    [InlineData("confirmations", null)]
    [InlineData("generated", "false")]
    [InlineData("generated", "\"true\"")]
    [InlineData("walletconflicts", "[\"conflict\"]")]
    [InlineData("blockindex", null)]
    [InlineData("blockindex", "1")]
    [InlineData("txid", "\"other\"")]
    [InlineData("blockhash", "\"other\"")]
    [InlineData("amount", "-1")]
    [InlineData("amount", "0")]
    [InlineData("amount", "null")]
    [InlineData("amount", "\"50\"")]
    [InlineData("details", "[null]")]
    [InlineData("details", "[{\"category\":\"orphan\"}]")]
    [InlineData("details", "[{\"category\":\"unknown\"}]")]
    [InlineData("details", "[{\"category\":\"generate\"},{\"category\":\"immature\"}]")]
    public async Task CustodialConfirmation_InvalidEvidencePreservesPendingReward(string field, string json)
    {
        var fixture = await CreateFixtureAsync();
        fixture.Handler.TransactionResponse = SuccessTransaction("generate", 50m, 251);
        var evidence = (JObject) fixture.Handler.TransactionResponse[0].Response;
        if(json == null) evidence.Remove(field);
        else evidence[field] = JToken.Parse(json);
        var block = PendingBlock("coinbase-txid");
        block.Reward = 25m;
        block.NotifyBlockUnlockedOnUpdate = true; // stale transient flags must be cleared
        block.ConfirmationProgress = 0.75;
        for(var cycle = 0; cycle < 2; cycle++)
        {
            await fixture.Handler.ClassifyBlocksAsync(fixture.Pool, new[] { block }, CancellationToken.None);
            Assert.Equal(BlockStatus.Pending, block.Status);
            Assert.Equal(25m, block.Reward);
            Assert.Equal("coinbase-txid", block.TransactionConfirmationData);
            Assert.Equal(0.75, block.ConfirmationProgress);
            Assert.False(block.NotifyBlockConfirmationProgressOnUpdate);
            Assert.False(block.NotifyBlockUnlockedOnUpdate);
        }
    }

    [Theory]
    [InlineData("unavailable")]
    [InlineData("hash")]
    [InlineData("coinbase")]
    [InlineData("height")]
    [InlineData("confirmations")]
    [InlineData("reorg")]
    public async Task CustodialConfirmation_RequiresIndependentActiveCoinbaseAndRecovers(string fault)
    {
        var fixture = await CreateFixtureAsync();
        fixture.Handler.TransactionResponse = SuccessTransaction("generate", 50m, 251);
        var original = fixture.Handler.BlockResponse;
        var evidence = new Miningcore.Blockchain.Bitcoin.DaemonResponses.Block
        {
            Hash = fault == "hash" ? "other" : "doge-block",
            Height = fault == "height" ? 101u : 100u,
            Confirmations = fault == "reorg" ? -1 : fault == "confirmations" ? 250 : 251,
            Transactions = new[] { fault == "coinbase" ? "other" : "coinbase-txid" },
        };
        fixture.Handler.BlockResponse = new RpcResponse<Miningcore.Blockchain.Bitcoin.DaemonResponses.Block>(
            fault == "unavailable" ? null : evidence);
        var block = PendingBlock("coinbase-txid");
        await fixture.Handler.ClassifyBlocksAsync(fixture.Pool, new[] { block }, CancellationToken.None);
        Assert.Equal(BlockStatus.Pending, block.Status);
        Assert.False(block.NotifyBlockUnlockedOnUpdate);
        fixture.Handler.BlockResponse = original;
        await fixture.Handler.ClassifyBlocksAsync(fixture.Pool, new[] { block }, CancellationToken.None);
        Assert.Equal(BlockStatus.Confirmed, block.Status);
    }
}
