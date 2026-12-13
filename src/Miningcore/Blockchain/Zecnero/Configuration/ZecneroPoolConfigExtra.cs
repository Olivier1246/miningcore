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
}
