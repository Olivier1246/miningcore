using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using Miningcore.Blockchain.Cryptonote;
using Miningcore.Blockchain.Zecnero.DaemonResponses;
using Miningcore.Extensions;
using Miningcore.Native;
using Miningcore.Stratum;
using Miningcore.Util;
using Contract = Miningcore.Contracts.Contract;

namespace Miningcore.Blockchain.Zecnero;

/// <summary>
/// One block template of zecnerod, and the work cut from it.
///
/// The proof-of-work input is the 140-byte header prefix of Zecnero
/// specification section 5.4.3: version (0-3), previous block (4-35), merkle
/// root (36-67), block commitments (68-99), time (100-103), bits (104-107),
/// the miner's nonce (108-111) and the pool's extra nonce (112-139). Under
/// rx/zecnero2 the value compared with the target is the commitment
/// BLAKE2b-256(input || RandomX v2 hash), read as a little-endian integer.
/// The coinbase transaction is the node's, unchanged.
/// </summary>
public class ZecneroJob : Miningcore.Mining.ICandidateCreditJob
{
    double Miningcore.Mining.ICandidateCreditJob.CandidateDifficulty => Difficulty;

    private static readonly BigInteger MaxTarget = (BigInteger.One << 256) - BigInteger.One;

    private readonly byte[] headerTemplate = new byte[ZecneroConstants.PowInputLength];
    private readonly byte[] instanceId;
    private int extraNonce;

    public ZecneroJob(ZecneroBlockTemplate blockTemplate, byte[] instanceId, string jobId, string randomXRealm)
    {
        Contract.RequiresNonNull(blockTemplate);
        Contract.RequiresNonNull(instanceId);
        Contract.Requires<ArgumentException>(instanceId.Length == ZecneroConstants.InstanceIdLength);
        Contract.Requires<ArgumentException>(!string.IsNullOrEmpty(jobId));

        BlockTemplate = blockTemplate;
        JobId = jobId;
        RandomXRealm = randomXRealm;
        this.instanceId = instanceId;

        if(blockTemplate.Algo != ZecneroConstants.AlgorithmV2)
            throw new InvalidDataException($"The template's algo is '{blockTemplate.Algo}'; this pool serves {ZecneroConstants.AlgorithmV2} only");

        if(!ProofHex.IsExact(blockTemplate.SeedHash, 64))
            throw new InvalidDataException("The template has no usable seedhash");

        if(blockTemplate.CoinbaseTxn?.Data == null || blockTemplate.CoinbaseTxn.Hash == null)
            throw new InvalidDataException("The template has no coinbasetxn");

        Transactions = blockTemplate.Transactions ?? Array.Empty<ZecneroTemplateTransaction>();

        // A merkle root or a target that does not describe the template it
        // arrived in would otherwise show only when the node rejects a block.
        var merkleRoot = ComputeMerkleRoot(blockTemplate.CoinbaseTxn, Transactions);
        var claimedRoot = ReversedHex(blockTemplate.DefaultRoots?.MerkleRoot, "defaultroots.merkleroot");

        if(!merkleRoot.AsSpan().SequenceEqual(claimedRoot))
            throw new InvalidDataException("The template's merkle root is not the root of its own transaction ids");

        var bits = uint.Parse(RequireHex(blockTemplate.Bits, 8, "bits"), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        NetworkTarget = ExpandCompactTarget(bits);

        var claimedTarget = new BigInteger(RequireHex(blockTemplate.Target, 64, "target").HexToByteArray(), true, true);

        if(claimedTarget != NetworkTarget)
            throw new InvalidDataException("The template's target is not its bits");

        if(blockTemplate.MinTime > blockTemplate.MaxTime)
            throw new InvalidDataException("The template's mintime is after its maxtime");

        Time = Math.Clamp(blockTemplate.CurTime, blockTemplate.MinTime, blockTemplate.MaxTime);
        Difficulty = (double) new BigRational(CryptonoteConstants.Diff1b, NetworkTarget);
        PrevHash = blockTemplate.PreviousBlockHash;

        var header = headerTemplate.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(header, blockTemplate.Version);
        ReversedHex(blockTemplate.PreviousBlockHash, "previousblockhash").CopyTo(header[4..]);
        merkleRoot.CopyTo(header[36..]);
        ReversedHex(blockTemplate.BlockCommitmentsHash, "blockcommitmentshash").CopyTo(header[68..]);
        BinaryPrimitives.WriteUInt32LittleEndian(header[100..], Time);
        BinaryPrimitives.WriteUInt32LittleEndian(header[104..], bits);

        // Bytes 108 to 111 stay zero in the work sent out: a non-zero value
        // there switches XMRig to nicehash mode, which narrows its nonce range.

        var size = BlockSize();

        if(blockTemplate.SizeLimit > 0 && size > blockTemplate.SizeLimit)
            throw new InvalidDataException($"The assembled block is {size} bytes, over the template's limit of {blockTemplate.SizeLimit}");

        Miningcore.Mining.CandidateShareCredit.Initialize(this);
    }

    #region API-Surface

    public ZecneroBlockTemplate BlockTemplate { get; }
    public ZecneroTemplateTransaction[] Transactions { get; }
    public string JobId { get; }
    public string PrevHash { get; }
    public string RandomXRealm { get; }
    public uint Time { get; }

    /// <summary>The target a block must meet, expanded from the template's bits.</summary>
    public BigInteger NetworkTarget { get; }

    /// <summary>2^256 / target: hashes a block takes on average.</summary>
    public double Difficulty { get; }

    /// <summary>What identifies the work: the tip it extends and its transactions.</summary>
    public string WorkId => PrevHash + BlockTemplate.DefaultRoots.MerkleRoot;

    public void PrepareWorkerJob(CryptonoteWorkerJob workerJob, out string blob, out string target)
    {
        CryptonoteDifficulty.ValidateShortAssignment(workerJob.Difficulty);
        workerJob.DifficultyTemplate = this;
        workerJob.Height = BlockTemplate.Height;
        workerJob.ExtraNonce = NextExtraNonce();
        workerJob.SeedHash = BlockTemplate.SeedHash;

        Span<byte> header = stackalloc byte[ZecneroConstants.PowInputLength];
        BuildHeader(header, workerJob.ExtraNonce);

        blob = header.ToHexString();
        target = EncodeTarget(workerJob.Difficulty);
    }

    public (Share Share, string BlockHex) ProcessShare(string nonce, uint workerExtraNonce, string workerResult, StratumConnection worker)
    {
        Contract.Requires<ArgumentException>(workerExtraNonce != 0);

        var context = worker.ContextAs<CryptonoteWorkerContext>();

        // validate nonce: the four bytes, in the order they sit in the blob
        if(!ProofHex.IsExact(nonce, 8) || !CryptonoteConstants.RegexValidNonce.IsMatch(nonce))
            throw new StratumException(StratumError.MinusOne, "malformed nonce");

        if(!ProofHex.IsExact(workerResult, 64))
            throw new StratumException(StratumError.MinusOne, "malformed result");

        Span<byte> header = stackalloc byte[ZecneroConstants.PowInputLength];
        BuildHeader(header, workerExtraNonce);
        nonce.HexToByteArray().CopyTo(header[ZecneroConstants.NonceOffset..]);

        // The value is never taken on the miner's word: it is recomputed.
        Span<byte> hash = stackalloc byte[32];
        Span<byte> commitment = stackalloc byte[32];
        ComputeProof(header, hash, commitment);

        var commitmentHex = commitment.ToHexString();

        if(!string.Equals(commitmentHex, workerResult, StringComparison.OrdinalIgnoreCase))
            throw new StratumException(StratumError.MinusOne, "bad hash");

        var value = commitment.ToBigInteger();

        if(value.IsZero)
            throw new StratumException(StratumError.MinusOne, "bad hash");

        var shareDiff = (double) new BigRational(CryptonoteConstants.Diff1b, value);
        var isBlockCandidate = value <= NetworkTarget;

        var stratumDifficulty = context.ValidateShareDifficulty(shareDiff, isBlockCandidate, ((object) this, workerExtraNonce));

        var result = new Share
        {
            BlockHeight = BlockTemplate.Height,
            Difficulty = CryptonoteDifficulty.ValidateShortAssignment(stratumDifficulty),
        };

        if(!isBlockCandidate)
            return (result, null);

        result.IsBlockCandidate = true;
        result.BlockHash = BlockHash(header);

        return (result, SerializeBlock(header));
    }

    #endregion // API-Surface

    /// <summary>
    /// RandomX v2 hash of the input under the template's key, and its
    /// commitment. Virtual so that tests can stand in for the machine.
    /// </summary>
    protected virtual void ComputeProof(ReadOnlySpan<byte> input, Span<byte> hash, Span<byte> commitment)
    {
        RandomXZecnero.CalculateHash(RandomXRealm, BlockTemplate.SeedHash, input, hash);
        RandomXZecnero.CalculateCommitment(input, hash, commitment);
    }

    private uint NextExtraNonce()
    {
        int previous, value;

        do
        {
            previous = Volatile.Read(ref extraNonce);
            value = previous == int.MaxValue ? 1 : previous + 1;
        } while(Interlocked.CompareExchange(ref extraNonce, value, previous) != previous);

        return (uint) value;
    }

    /// <summary>
    /// The header prefix for one connection's work: its extra nonce
    /// (big-endian), then this pool instance's random bytes, in bytes 112 on.
    /// </summary>
    private void BuildHeader(Span<byte> header, uint workerExtraNonce)
    {
        headerTemplate.CopyTo(header);

        var extra = header[ZecneroConstants.ExtraNonceOffset..];
        BinaryPrimitives.WriteUInt32BigEndian(extra, workerExtraNonce);
        instanceId.CopyTo(extra[4..]);
    }

    /// <summary>
    /// The target field of a job: the 32 most significant bits of 2^256 / D,
    /// little-endian, the short form XMRig reads.
    /// </summary>
    public static string EncodeTarget(double difficulty)
    {
        CryptonoteDifficulty.ValidateShortAssignment(difficulty);

        var target = MaxTarget / new BigInteger(difficulty);
        var top = (uint) (target >> 224);

        if(top < CryptonoteDifficulty.ShortTargetMinimum)
            throw new ArgumentOutOfRangeException(nameof(difficulty), "Difficulty exceeds the short-target precision limit");

        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, top);

        return bytes.ToHexString();
    }

    /// <summary>
    /// Expands a compact target (specification section 5.5.1). Bit 23 set, a
    /// zero target and one that does not fit 256 bits are refused.
    /// </summary>
    public static BigInteger ExpandCompactTarget(uint bits)
    {
        if((bits & 0x00800000) != 0)
            throw new InvalidDataException("The template's bits have bit 23 set");

        var size = (int) (bits >> 24);
        var mantissa = new BigInteger(bits & 0x007fffff);

        var target = size <= 3 ? mantissa >> (8 * (3 - size)) : mantissa << (8 * (size - 3));

        if(target.IsZero || target > MaxTarget)
            throw new InvalidDataException("The template's bits do not expand to a usable target");

        return target;
    }

    /// <summary>
    /// The merkle root of the block's transaction ids, coinbase first, as Zcash
    /// computes it: SHA-256d pairs, the last node repeated on an odd level.
    /// </summary>
    public static byte[] ComputeMerkleRoot(ZecneroTemplateTransaction coinbase, ZecneroTemplateTransaction[] transactions)
    {
        var level = new List<byte[]>(1 + transactions.Length) { ReversedHex(coinbase.Hash, "coinbasetxn.hash") };
        level.AddRange(transactions.Select(x => ReversedHex(x.Hash, "transactions.hash")));

        Span<byte> both = stackalloc byte[64];

        while(level.Count > 1)
        {
            if(level.Count % 2 == 1)
                level.Add(level[^1]);

            var next = new List<byte[]>(level.Count / 2);

            for(var i = 0; i < level.Count; i += 2)
            {
                level[i].CopyTo(both);
                level[i + 1].CopyTo(both[32..]);
                next.Add(Sha256d(both));
            }

            level = next;
        }

        return level[0];
    }

    /// <summary>
    /// The block identifier as the node prints it: SHA-256d of the 141-byte
    /// header, reversed. It is unrelated to the proof-of-work value.
    /// </summary>
    public static string BlockHash(ReadOnlySpan<byte> powInput)
    {
        Span<byte> header = stackalloc byte[ZecneroConstants.HeaderLength];
        powInput.CopyTo(header);

        var hash = Sha256d(header);
        Array.Reverse(hash);

        return hash.ToHexString();
    }

    private int BlockSize()
    {
        var size = ZecneroConstants.HeaderLength + CompactSize((ulong) (1 + Transactions.Length)).Length +
            BlockTemplate.CoinbaseTxn.Data.Length / 2;

        foreach(var transaction in Transactions)
            size += transaction.Data.Length / 2;

        return size;
    }

    /// <summary>
    /// The block as submitblock takes it: the 140 bytes, a solutionSize of
    /// zero, the transaction count, the coinbase, then the transactions.
    /// </summary>
    private string SerializeBlock(ReadOnlySpan<byte> powInput)
    {
        var block = new List<byte>(BlockSize());

        block.AddRange(powInput.ToArray());
        block.Add(0x00);
        block.AddRange(CompactSize((ulong) (1 + Transactions.Length)));
        block.AddRange(BlockTemplate.CoinbaseTxn.Data.HexToByteArray());

        foreach(var transaction in Transactions)
            block.AddRange(transaction.Data.HexToByteArray());

        return block.ToArray().ToHexString();
    }

    private static byte[] CompactSize(ulong value)
    {
        switch(value)
        {
            case <= 0xfc:
                return new[] { (byte) value };

            case <= 0xffff:
            {
                var bytes = new byte[3];
                bytes[0] = 0xfd;
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(1), (ushort) value);
                return bytes;
            }

            case <= 0xffffffff:
            {
                var bytes = new byte[5];
                bytes[0] = 0xfe;
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(1), (uint) value);
                return bytes;
            }

            default:
            {
                var bytes = new byte[9];
                bytes[0] = 0xff;
                BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(1), value);
                return bytes;
            }
        }
    }

    private static byte[] Sha256d(ReadOnlySpan<byte> data)
    {
        Span<byte> once = stackalloc byte[32];
        SHA256.HashData(data, once);

        return SHA256.HashData(once);
    }

    private static string RequireHex(string value, int characters, string field)
    {
        if(!ProofHex.IsExact(value, characters))
            throw new InvalidDataException($"The template's {field} is not {characters} hex characters");

        return value;
    }

    /// <summary>A 32-byte value the node prints in display order, in header order.</summary>
    private static byte[] ReversedHex(string value, string field)
    {
        var bytes = RequireHex(value, 64, field).HexToByteArray();
        Array.Reverse(bytes);

        return bytes;
    }
}
