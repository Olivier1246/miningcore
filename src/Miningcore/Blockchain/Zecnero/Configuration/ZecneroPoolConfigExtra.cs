namespace Miningcore.Blockchain.Zecnero.Configuration;

public class ZecneroPoolConfigExtra
{
    /// <summary>
    /// Name of the set of RandomX machines this pool checks shares with.
    /// Pools on the same node may share one; defaults to the pool id.
    /// </summary>
    public string RandomXRealm { get; set; }

    /// <summary>
    /// Light-mode RandomX machines per key (256 MiB each). Default 1.
    /// </summary>
    public int RandomXVMCount { get; set; } = 1;

    /// <summary>
    /// Seconds between two works sent for the same tip when only the transactions of
    /// the template changed. A new tip always sends work at once. Default 20; 0 sends
    /// work as soon as the set of transactions changes.
    /// </summary>
    public int? TemplateUpdateMinInterval { get; set; }
}
