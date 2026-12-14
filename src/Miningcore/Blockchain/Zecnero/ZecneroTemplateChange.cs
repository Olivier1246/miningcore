using Miningcore.Blockchain.Zecnero.DaemonResponses;

namespace Miningcore.Blockchain.Zecnero;

public enum ZecneroTemplateDecision
{
    /// <summary>The work in place still stands: nothing is sent.</summary>
    Keep,

    /// <summary>The tip moved: new work at once.</summary>
    NewBlock,

    /// <summary>Same tip, other transactions, and the last work is old enough.</summary>
    NewTransactions,
}

/// <summary>
/// Decides whether a polled block template calls for new work.
///
/// zecnerod picks the mempool transactions of a template in a random order (ZIP-317
/// block production), so two templates with the very same transactions have different
/// merkle roots. Neither the merkle root nor <c>curtime</c> says that anything changed:
/// only the tip and the set of transactions do.
/// </summary>
public static class ZecneroTemplateChange
{
    /// <summary>
    /// Default seconds between two works sent for the same tip (blocks are 75 s apart).
    /// </summary>
    public const int DefaultMinIntervalSeconds = 20;

    /// <summary>
    /// The transactions of a template whatever their order.
    /// </summary>
    public static string TransactionSetId(ZecneroTemplateTransaction[] transactions)
    {
        if(transactions == null || transactions.Length == 0)
            return string.Empty;

        return string.Join("\n", transactions
            .Select(x => x.Hash ?? x.Data ?? string.Empty)
            .OrderBy(x => x, StringComparer.Ordinal));
    }

    public static TimeSpan MinInterval(int? configuredSeconds)
    {
        return TimeSpan.FromSeconds(configuredSeconds is >= 0 ? configuredSeconds.Value : DefaultMinIntervalSeconds);
    }

    public static ZecneroTemplateDecision Decide(
        string currentPrevHash, string currentTransactionSetId, DateTime currentSentAt,
        string templatePrevHash, string templateTransactionSetId, DateTime now, TimeSpan minInterval)
    {
        if(currentPrevHash == null || !string.Equals(currentPrevHash, templatePrevHash, StringComparison.Ordinal))
            return ZecneroTemplateDecision.NewBlock;

        if(string.Equals(currentTransactionSetId, templateTransactionSetId, StringComparison.Ordinal))
            return ZecneroTemplateDecision.Keep;

        // the change is not lost: the next polls compare with the work in place again
        return now - currentSentAt >= minInterval ? ZecneroTemplateDecision.NewTransactions : ZecneroTemplateDecision.Keep;
    }
}
