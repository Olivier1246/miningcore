using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Miningcore.Blockchain.Zecnero;

/// <summary>One payment of a batch, in the smallest unit.</summary>
public class ZecneroLedgerPayment
{
    public string Address { get; set; }

    /// <summary>What the wallet is asked to send.</summary>
    public long Amount { get; set; }

    /// <summary>
    /// The balance this payment settles, when the miners pay the transaction
    /// fees: what is sent is that balance less the miner's share of the fees.
    /// Zero in a batch written without that setting: the balance is the
    /// amount sent.
    /// </summary>
    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    public long Due { get; set; }

    /// <summary>The balance this payment settles.</summary>
    [JsonIgnore]
    public long Balance => Due > 0 ? Due : Amount;
}

/// <summary>
/// One wallet transaction asked for and not settled yet. The request id is
/// what makes asking again safe: the wallet never builds a second transaction
/// for an id it has seen.
/// </summary>
public class ZecneroLedgerBatch
{
    public string RequestId { get; set; }
    public ZecneroLedgerPayment[] Payments { get; set; }

    /// <summary>Known once the wallet has answered the send.</summary>
    public string TxId { get; set; }

    public DateTime Created { get; set; }

    /// <summary>The miners of this batch pay the transaction fees.</summary>
    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    public bool MinersPayFees { get; set; }

    /// <summary>Fees paid earlier by the wallet that this batch takes back from its miners.</summary>
    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    public long CarriedIn { get; set; }

    /// <summary>The fee the batch's transaction was expected to cost when it was built.</summary>
    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    public long ExpectedFee { get; set; }

    /// <summary>The fee the wallet says the transaction pays; known with the transaction id.</summary>
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public long? Fee { get; set; }
}

/// <summary>What the ledger file of a pool holds.</summary>
public class ZecneroLedgerState
{
    public List<ZecneroLedgerBatch> Batches { get; set; } = new();

    /// <summary>
    /// When the miners pay the transaction fees: fees the wallet has paid
    /// and no settled batch has taken back yet, in the smallest unit.
    /// Negative when miners were charged more than the wallet has paid so
    /// far. The batches in flight are not counted here until they settle.
    /// </summary>
    public long CarriedFees { get; set; }
}

/// <summary>
/// The batches in flight of one pool, kept in a file of the state directory.
/// A batch is written before the wallet is asked and removed only once its
/// outcome is known, so a restart or a lost answer never pays twice: balances
/// are debited when the transaction is final, not when it is sent.
/// </summary>
public class ZecneroPayoutLedger
{
    public ZecneroPayoutLedger(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        this.path = path;
    }

    private readonly string path;

    public string Path => path;

    public ZecneroLedgerState Load()
    {
        if(!File.Exists(path))
            return new ZecneroLedgerState();

        // A file that cannot be read stops payouts rather than being taken
        // for an empty one: what it lists may already have been sent.
        ZecneroLedgerState state;

        try
        {
            var token = JToken.Parse(File.ReadAllText(path));

            // Before the miners could pay the fees the file was the list of
            // batches itself.
            state = token.Type == JTokenType.Array
                ? new ZecneroLedgerState { Batches = token.ToObject<List<ZecneroLedgerBatch>>() }
                : token.ToObject<ZecneroLedgerState>();
        }

        catch(JsonException ex)
        {
            throw new InvalidDataException($"The payout ledger {path} is not readable", ex);
        }

        if(state?.Batches == null || state.Batches.Any(x => string.IsNullOrEmpty(x?.RequestId) || x.Payments == null || x.Payments.Length == 0))
            throw new InvalidDataException($"The payout ledger {path} is not readable");

        return state;
    }

    public void Save(ZecneroLedgerState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        var directory = System.IO.Path.GetDirectoryName(path);

        if(!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        var temporary = path + ".tmp";

        using(var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            using var writer = new StreamWriter(stream);
            writer.Write(JsonConvert.SerializeObject(state, Formatting.Indented));
            writer.Flush();
            stream.Flush(true);
        }

        File.Move(temporary, path, true);
    }
}
