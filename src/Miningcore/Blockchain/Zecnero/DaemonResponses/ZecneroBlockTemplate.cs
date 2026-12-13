using Newtonsoft.Json;

namespace Miningcore.Blockchain.Zecnero.DaemonResponses;

public class ZecneroTemplateTransaction
{
    /// <summary>The serialized transaction, hex, as it goes into the block.</summary>
    public string Data { get; set; }

    /// <summary>
    /// The transaction id, in display order. It cannot be derived from the
    /// bytes by hashing them: Zecnero transactions are version 5 (ZIP 244).
    /// </summary>
    public string Hash { get; set; }

    public long Fee { get; set; }
}

public class ZecneroDefaultRoots
{
    [JsonProperty("merkleroot")]
    public string MerkleRoot { get; set; }
}

/// <summary>
/// The parts of zecnerod's getblocktemplate answer the pool reads. Hashes are
/// in display order (reversed in a header), except <see cref="SeedHash"/>.
/// </summary>
public class ZecneroBlockTemplate
{
    public uint Version { get; set; }

    [JsonProperty("previousblockhash")]
    public string PreviousBlockHash { get; set; }

    [JsonProperty("blockcommitmentshash")]
    public string BlockCommitmentsHash { get; set; }

    [JsonProperty("defaultroots")]
    public ZecneroDefaultRoots DefaultRoots { get; set; }

    public ZecneroTemplateTransaction[] Transactions { get; set; }

    /// <summary>The coinbase the node built, founder output included: used as it is.</summary>
    [JsonProperty("coinbasetxn")]
    public ZecneroTemplateTransaction CoinbaseTxn { get; set; }

    [JsonProperty("longpollid")]
    public string LongPollId { get; set; }

    /// <summary>The expanded target, big-endian hex; must agree with <see cref="Bits"/>.</summary>
    public string Target { get; set; }

    [JsonProperty("mintime")]
    public uint MinTime { get; set; }

    [JsonProperty("curtime")]
    public uint CurTime { get; set; }

    [JsonProperty("maxtime")]
    public uint MaxTime { get; set; }

    /// <summary>The compact target, big-endian hex of the 32-bit value.</summary>
    public string Bits { get; set; }

    public uint Height { get; set; }

    [JsonProperty("sizelimit")]
    public long SizeLimit { get; set; }

    /// <summary>The RandomX key, hex, in the byte order RandomX consumes (not reversed).</summary>
    [JsonProperty("seedhash")]
    public string SeedHash { get; set; }

    [JsonProperty("seedheight")]
    public uint? SeedHeight { get; set; }

    /// <summary>rx/zecnero below NU2, rx/zecnero2 from NU2 on.</summary>
    public string Algo { get; set; }
}

public class ZecneroBlockchainInfo
{
    /// <summary>main, test (the Testnet and Regtest alike) or regtest.</summary>
    public string Chain { get; set; }

    public uint Blocks { get; set; }

    [JsonProperty("estimatedheight")]
    public uint? EstimatedHeight { get; set; }

    [JsonProperty("bestblockhash")]
    public string BestBlockHash { get; set; }
}
