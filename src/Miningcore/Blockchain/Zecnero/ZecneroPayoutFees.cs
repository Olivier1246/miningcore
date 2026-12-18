using System.Numerics;

namespace Miningcore.Blockchain.Zecnero;

/// <summary>
/// The sums of the transaction fees the miners pay, when the pool is set to
/// make them: fees are split between the payments of a transaction in
/// proportion to the balance each one settles.
/// </summary>
public static class ZecneroPayoutFees
{
    /// <summary>ZIP-317: zatoshis per logical action.</summary>
    public const long MarginalFee = 5000;

    /// <summary>ZIP-317: an Orchard transaction is padded to two actions.</summary>
    public const int MinimumActions = 2;

    /// <summary>The wallet never pays more than 0.01 ZMR of fee for a transaction.</summary>
    public const long MaximumFee = 1_000_000;

    /// <summary>
    /// The fee of a transaction that pays <paramref name="payments"/>
    /// addresses, when it spends no more notes than it has outputs: one
    /// action per payment and one for the change. The wallet's answer says
    /// what it really pays.
    /// </summary>
    public static long Expected(int payments) =>
        Math.Min(MaximumFee, MarginalFee * Math.Max(MinimumActions, payments + 1));

    /// <summary>
    /// Splits <paramref name="total"/> between the balances in proportion to
    /// each: rounded down, the units left over going one by one to the
    /// largest balances (the first of equals). The shares add up to the
    /// total exactly.
    /// </summary>
    public static long[] Split(long total, IReadOnlyList<long> balances)
    {
        ArgumentNullException.ThrowIfNull(balances);
        ArgumentOutOfRangeException.ThrowIfNegative(total);

        if(balances.Any(x => x <= 0))
            throw new ArgumentException("Balances must be positive", nameof(balances));

        var shares = new long[balances.Count];

        if(total == 0 || balances.Count == 0)
            return shares;

        var sum = balances.Aggregate(BigInteger.Zero, (acc, x) => acc + x);
        var given = 0L;

        for(var i = 0; i < balances.Count; i++)
        {
            shares[i] = (long) (new BigInteger(total) * balances[i] / sum);
            given += shares[i];
        }

        var left = total - given;

        foreach(var i in Enumerable.Range(0, balances.Count).OrderByDescending(i => balances[i]).ThenBy(i => i))
        {
            if(left == 0)
                break;

            shares[i]++;
            left--;
        }

        return shares;
    }
}
