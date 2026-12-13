using Newtonsoft.Json;

namespace Miningcore.Blockchain.Zecnero;

/// <summary>One payment of a batch, in the smallest unit.</summary>
public class ZecneroLedgerPayment
{
    public string Address { get; set; }
    public long Amount { get; set; }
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

    public List<ZecneroLedgerBatch> Load()
    {
        if(!File.Exists(path))
            return new List<ZecneroLedgerBatch>();

        // A file that cannot be read stops payouts rather than being taken
        // for an empty one: what it lists may already have been sent.
        var batches = JsonConvert.DeserializeObject<List<ZecneroLedgerBatch>>(File.ReadAllText(path));

        if(batches == null || batches.Any(x => string.IsNullOrEmpty(x?.RequestId) || x.Payments == null || x.Payments.Length == 0))
            throw new InvalidDataException($"The payout ledger {path} is not readable");

        return batches;
    }

    public void Save(List<ZecneroLedgerBatch> batches)
    {
        var directory = System.IO.Path.GetDirectoryName(path);

        if(!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        var temporary = path + ".tmp";

        using(var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            using var writer = new StreamWriter(stream);
            writer.Write(JsonConvert.SerializeObject(batches, Formatting.Indented));
            writer.Flush();
            stream.Flush(true);
        }

        File.Move(temporary, path, true);
    }
}
