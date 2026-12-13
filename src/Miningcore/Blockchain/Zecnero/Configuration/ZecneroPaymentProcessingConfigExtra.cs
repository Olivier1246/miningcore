namespace Miningcore.Blockchain.Zecnero.Configuration;

public class ZecneroPaymentProcessingConfigExtra
{
    /// <summary>
    /// Confirmations before a block is credited to miners. Default 30; never
    /// under 21, the first depth no reorganization can reach.
    /// </summary>
    public int? MinimumConfirmations { get; set; }
}
