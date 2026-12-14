using System;
using System.Linq;
using Miningcore.Blockchain.Zecnero;
using Miningcore.Blockchain.Zecnero.DaemonResponses;
using Xunit;

namespace Miningcore.Tests.Blockchain.Zecnero;

public class ZecneroTemplateChangeTests
{
    private const string TipA = "00000000aaaa";
    private const string TipB = "00000000bbbb";

    private static readonly DateTime Sent = new(2026, 12, 14, 12, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Twenty = TimeSpan.FromSeconds(20);

    private static ZecneroTemplateTransaction[] Txs(params string[] hashes)
    {
        return hashes.Select(x => new ZecneroTemplateTransaction { Hash = x, Data = "00" }).ToArray();
    }

    private static string Set(params string[] hashes)
    {
        return ZecneroTemplateChange.TransactionSetId(Txs(hashes));
    }

    [Fact]
    public void TransactionSetId_Ignores_The_Order_The_Node_Returned()
    {
        // what a mainnet node does between two polls one second apart
        Assert.Equal(Set("419ff7", "d2e5df", "e9ddec", "08b2c0"), Set("08b2c0", "d2e5df", "419ff7", "e9ddec"));
        Assert.Equal(Set("a", "b"), Set("b", "a"));
    }

    [Fact]
    public void TransactionSetId_Differs_When_A_Transaction_Comes_Or_Goes()
    {
        Assert.NotEqual(Set("a", "b"), Set("a", "b", "c"));
        Assert.NotEqual(Set("a", "b"), Set("a"));
        Assert.NotEqual(Set("a", "b"), Set("a", "c"));
        Assert.NotEqual(Set("ab"), Set("a", "b"));
        Assert.NotEqual(Set("a"), Set());
    }

    [Fact]
    public void TransactionSetId_Of_No_Transaction_Is_Empty()
    {
        Assert.Equal(string.Empty, ZecneroTemplateChange.TransactionSetId(null));
        Assert.Equal(string.Empty, Set());
    }

    [Fact]
    public void First_Template_Is_New_Work()
    {
        Assert.Equal(ZecneroTemplateDecision.NewBlock,
            ZecneroTemplateChange.Decide(null, null, default, TipA, Set("a"), Sent, Twenty));
    }

    [Fact]
    public void New_Tip_Sends_Work_At_Once_Even_Just_After_The_Last_One()
    {
        Assert.Equal(ZecneroTemplateDecision.NewBlock,
            ZecneroTemplateChange.Decide(TipA, Set("a"), Sent, TipB, Set("a"), Sent.AddMilliseconds(1), Twenty));
        Assert.Equal(ZecneroTemplateDecision.NewBlock,
            ZecneroTemplateChange.Decide(TipA, Set("a"), Sent, TipB, Set(), Sent, Twenty));
    }

    [Fact]
    public void Same_Tip_Same_Transactions_In_Another_Order_Sends_Nothing_However_Long()
    {
        var current = Set("419ff7", "d2e5df", "e9ddec", "08b2c0");

        foreach(var seconds in new[] { 1, 19, 20, 21, 75, 3600 })
        {
            Assert.Equal(ZecneroTemplateDecision.Keep,
                ZecneroTemplateChange.Decide(TipA, current, Sent,
                    TipA, Set("08b2c0", "e9ddec", "d2e5df", "419ff7"), Sent.AddSeconds(seconds), Twenty));
        }
    }

    [Fact]
    public void Same_Tip_No_Transaction_Sends_Nothing()
    {
        Assert.Equal(ZecneroTemplateDecision.Keep,
            ZecneroTemplateChange.Decide(TipA, Set(), Sent, TipA, Set(), Sent.AddSeconds(60), Twenty));
    }

    [Fact]
    public void Same_Tip_Other_Transactions_Waits_For_The_Minimum_Interval()
    {
        var current = Set("a", "b");
        var changed = Set("a", "b", "c");

        Assert.Equal(ZecneroTemplateDecision.Keep,
            ZecneroTemplateChange.Decide(TipA, current, Sent, TipA, changed, Sent.AddSeconds(1), Twenty));
        Assert.Equal(ZecneroTemplateDecision.Keep,
            ZecneroTemplateChange.Decide(TipA, current, Sent, TipA, changed, Sent.AddSeconds(19.999), Twenty));
        Assert.Equal(ZecneroTemplateDecision.NewTransactions,
            ZecneroTemplateChange.Decide(TipA, current, Sent, TipA, changed, Sent.AddSeconds(20), Twenty));
        Assert.Equal(ZecneroTemplateDecision.NewTransactions,
            ZecneroTemplateChange.Decide(TipA, current, Sent, TipA, changed, Sent.AddSeconds(45), Twenty));
    }

    [Fact]
    public void One_Second_Polls_Of_A_Shuffling_Node_Send_One_Work_Per_Tip()
    {
        // the mainnet finding: one tip, four transactions reshuffled at every poll
        var orders = new[]
        {
            new[] { "419ff7", "d2e5df", "e9ddec", "08b2c0" },
            new[] { "08b2c0", "d2e5df", "419ff7", "e9ddec" },
            new[] { "e9ddec", "d2e5df", "08b2c0", "419ff7" },
            new[] { "d2e5df", "e9ddec", "419ff7", "08b2c0" },
        };

        string prev = null, set = null;
        var sentAt = default(DateTime);
        var sent = 0;

        for(var second = 0; second < 75; second++)
        {
            var now = Sent.AddSeconds(second);
            var polled = Set(orders[second % orders.Length]);

            if(ZecneroTemplateChange.Decide(prev, set, sentAt, TipA, polled, now, Twenty) == ZecneroTemplateDecision.Keep)
                continue;

            prev = TipA;
            set = polled;
            sentAt = now;
            sent++;
        }

        Assert.Equal(1, sent);
    }

    [Fact]
    public void A_Mempool_That_Grows_Every_Second_Sends_Work_Every_Minimum_Interval()
    {
        string prev = null, set = null;
        var sentAt = default(DateTime);
        var sent = 0;

        for(var second = 0; second < 75; second++)
        {
            var now = Sent.AddSeconds(second);
            var polled = Set(Enumerable.Range(0, second + 1).Select(x => $"tx{x:D3}").Reverse().ToArray());

            if(ZecneroTemplateChange.Decide(prev, set, sentAt, TipA, polled, now, Twenty) == ZecneroTemplateDecision.Keep)
                continue;

            prev = TipA;
            set = polled;
            sentAt = now;
            sent++;
        }

        // at 0, 20, 40 and 60 seconds
        Assert.Equal(4, sent);
    }

    [Fact]
    public void MinInterval_Defaults_To_Twenty_Seconds_And_Accepts_Zero()
    {
        Assert.Equal(TimeSpan.FromSeconds(20), ZecneroTemplateChange.MinInterval(null));
        Assert.Equal(TimeSpan.FromSeconds(20), ZecneroTemplateChange.MinInterval(-1));
        Assert.Equal(TimeSpan.Zero, ZecneroTemplateChange.MinInterval(0));
        Assert.Equal(TimeSpan.FromSeconds(5), ZecneroTemplateChange.MinInterval(5));

        // with 0, a changed set is sent at the next poll
        Assert.Equal(ZecneroTemplateDecision.NewTransactions,
            ZecneroTemplateChange.Decide(TipA, Set("a"), Sent, TipA, Set("a", "b"), Sent, TimeSpan.Zero));
        Assert.Equal(ZecneroTemplateDecision.Keep,
            ZecneroTemplateChange.Decide(TipA, Set("a"), Sent, TipA, Set("a"), Sent.AddSeconds(9), TimeSpan.Zero));
    }
}
