namespace Miningcore.Blockchain.Zecnero.Configuration;

public class ZecneroPaymentProcessingConfigExtra
{
    /// <summary>
    /// Confirmations before a block is credited to miners. Default 30; never
    /// under 21, the first depth no reorganization can reach.
    /// </summary>
    public int? MinimumConfirmations { get; set; }

    /// <summary>
    /// The miners pay the fees of the payout transactions and of the
    /// shielding transactions before them, each in proportion to what it is
    /// paid. Off by default: the pool's wallet pays them.
    /// </summary>
    public bool MinersPayTxFees { get; set; }
}
