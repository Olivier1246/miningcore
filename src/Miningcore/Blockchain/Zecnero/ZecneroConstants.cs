namespace Miningcore.Blockchain.Zecnero;

public static class ZecneroConstants
{
    /// <summary>
    /// The proof-of-work input: every header field before solutionSize
    /// (Zecnero specification section 5.4.3).
    /// </summary>
    public const int PowInputLength = 140;

    /// <summary>
    /// The serialized header: the proof-of-work input, then a solutionSize of
    /// zero and an empty solution (specification section 5.6).
    /// </summary>
    public const int HeaderLength = 141;

    /// <summary>Offset of the four nonce bytes a miner varies.</summary>
    public const int NonceOffset = 108;

    public const int MinerNonceLength = 4;

    /// <summary>Offset of the part of nNonce the pool assigns.</summary>
    public const int ExtraNonceOffset = NonceOffset + MinerNonceLength;

    public const int ExtraNonceLength = 28;

    /// <summary>Random bytes that tell this pool instance's work apart.</summary>
    public const int InstanceIdLength = 8;

    /// <summary>RandomX v2 under the Zecnero salt, the proof of work from NU2.</summary>
    public const string AlgorithmV2 = "rx/zecnero2";

    /// <summary>
    /// RandomX v1 under the Zecnero salt, the Testnet's proof of work below
    /// NU2. This family does not serve it.
    /// </summary>
    public const string AlgorithmV1 = "rx/zecnero";

    /// <summary>JSON-RPC error code of a node that is not synced to the tip.</summary>
    public const int NotSyncedErrorCode = -10;

    /// <summary>Smallest unit: 1 ZMR = 10^8.</summary>
    public const decimal SmallestUnit = 100000000m;

    /// <summary>
    /// Blocks a reorganization can disconnect at most (specification
    /// "Maximum Reorganization Depth"); a block with one more confirmation is final.
    /// </summary>
    public const int ReorgDepth = 20;

    public const int FinalConfirmations = ReorgDepth + 1;

    /// <summary>Blocks before a coinbase output can be spent.</summary>
    public const int CoinbaseMaturity = 100;

    /// <summary>Category of the daemon entry that points to zecnero-wallet serve.</summary>
    public const string WalletDaemonCategory = "wallet";
}

public static class ZecneroCommands
{
    public const string GetBlockTemplate = "getblocktemplate";
    public const string SubmitBlock = "submitblock";
    public const string GetBlockchainInfo = "getblockchaininfo";
    public const string GetBlockHash = "getblockhash";
    public const string GetBlock = "getblock";
    public const string GetPeerInfo = "getpeerinfo";
    public const string GetBlockCount = "getblockcount";
    public const string GetBlockSubsidy = "getblocksubsidy";
    public const string GetNetworkSolPs = "getnetworksolps";
    public const string ValidateAddress = "z_validateaddress";
}
