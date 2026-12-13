using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using Microsoft.IO;
using Miningcore.Blockchain.Cryptonote;
using Miningcore.Blockchain.Zecnero;
using Miningcore.Blockchain.Zecnero.DaemonResponses;
using Miningcore.Extensions;
using Miningcore.Mining;
using Miningcore.Stratum;
using Miningcore.Tests.Util;
using Newtonsoft.Json;
using NLog;
using Xunit;

namespace Miningcore.Tests.Blockchain.Zecnero;

/// <summary>
/// The template is one a zecnerod 1.0.0 Regtest node gave (NU2 from block 1,
/// one mempool transaction). The expected header, block identifier and block
/// were computed apart from this code, from the layout of the Zecnero
/// specification (sections 5.4.3 and 5.6).
/// </summary>
public class ZecneroJobTests : TestBase
{
    private static readonly byte[] InstanceId = { 0xa0, 0xa1, 0xa2, 0xa3, 0xa4, 0xa5, 0xa6, 0xa7 };

    private const string ExpectedBlob =
        "04000000ddb5b5e86a40e6f332544703bbe29d06975821a1a863007b64e4e784ecd388674ef034c82833c57a19d34226921454bc47b580d2f58a01cea5fc6a4d1403a26a0e8935cc4cee6f8be114e7995a96b884dcd2a008e6873f6ce7f1ffaa5a22e97d17b95569ffff7f200000000000000001a0a1a2a3a4a5a6a700000000000000000000000000000000";

    private const string ExpectedBlockHash = "ca81561e61e7ec6b8edf562b41f69ae76e4aaedd4ed0b446241db1eb188e9a63";
    private const int ExpectedBlockLength = 9414;
    private const string ExpectedBlockSha256 = "cc1ad8ab0462b23250cfa30a01fd387d358c73fbf3237629ae546bbbc336819a";

    private static ZecneroBlockTemplate Template()
    {
        using var stream = typeof(ZecneroJobTests).Assembly.GetManifestResourceStream("Miningcore.Tests.Fixtures.Zecnero.regtest-template.json");
        using var reader = new StreamReader(stream!);

        return JsonConvert.DeserializeObject<ZecneroBlockTemplate>(reader.ReadToEnd());
    }

    /// <summary>A job whose proof of work is whatever the test says it is.</summary>
    private sealed class FixedProofJob : ZecneroJob
    {
        public FixedProofJob(ZecneroBlockTemplate template, byte[] commitment) : base(template, InstanceId, "1", "test")
        {
            this.commitment = commitment;
        }

        private readonly byte[] commitment;

        protected override void ComputeProof(ReadOnlySpan<byte> input, Span<byte> hash, Span<byte> result)
        {
            hash.Clear();
            commitment.CopyTo(result);
        }
    }

    private static byte[] LittleEndian(BigInteger value)
    {
        var bytes = value.ToByteArray(true, false);
        Array.Resize(ref bytes, 32);
        return bytes;
    }

    private static (StratumConnection Worker, CryptonoteWorkerJob Job) Connect(ZecneroJob job, double difficulty)
    {
        var context = new CryptonoteWorkerContext();
        context.Init(difficulty, null, new MockMasterClock());

        var worker = new StratumConnection(new NullLogger(LogManager.LogFactory), new RecyclableMemoryStreamManager(), new MockMasterClock(), "zecnero", false);
        worker.SetContext(context);

        var workerJob = new CryptonoteWorkerJob("1", context.Difficulty);
        job.PrepareWorkerJob(workerJob, out _, out _);
        context.AddJob(workerJob, 4);

        return (worker, workerJob);
    }

    [Fact]
    public void WorkIsTheHeaderPrefixOfTheSpecification()
    {
        var job = new ZecneroJob(Template(), InstanceId, "1", "test");
        var workerJob = new CryptonoteWorkerJob("1", 1000);

        job.PrepareWorkerJob(workerJob, out var blob, out var target);

        Assert.Equal(1u, workerJob.ExtraNonce);
        Assert.Equal(ExpectedBlob, blob);
        Assert.Equal(280, blob.Length);
        // bytes 108 to 111 are the miner's and go out as zero
        Assert.Equal("00000000", blob.Substring(216, 8));
        // floor(2^32 / 1000) = 0x00418937, little-endian
        Assert.Equal("37894100", target);
        Assert.Equal(125u, workerJob.Height);
        Assert.Equal(job.BlockTemplate.SeedHash, workerJob.SeedHash);
    }

    [Fact]
    public void EachWorkerJobGetsItsOwnExtraNonce()
    {
        var job = new ZecneroJob(Template(), InstanceId, "1", "test");
        var first = new CryptonoteWorkerJob("1", 1);
        var second = new CryptonoteWorkerJob("2", 1);

        job.PrepareWorkerJob(first, out var blob1, out _);
        job.PrepareWorkerJob(second, out var blob2, out _);

        Assert.NotEqual(first.ExtraNonce, second.ExtraNonce);
        Assert.NotEqual(blob1, blob2);
        Assert.Equal(blob1[..224], blob2[..224]);
    }

    [Fact]
    public void TargetAndDifficultyComeFromTheBits()
    {
        var job = new ZecneroJob(Template(), InstanceId, "1", "test");

        Assert.Equal(new BigInteger(0x7fffff) << 232, job.NetworkTarget);
        Assert.InRange(job.Difficulty, 2.0, 2.000001);
        Assert.Equal(new BigInteger(0x7fffff) << 232, ZecneroJob.ExpandCompactTarget(0x207fffff));
        Assert.Equal(new BigInteger(0x00ffff) << 208, ZecneroJob.ExpandCompactTarget(0x1d00ffff));
        Assert.Throws<InvalidDataException>(() => ZecneroJob.ExpandCompactTarget(0x20800000));
        Assert.Throws<InvalidDataException>(() => ZecneroJob.ExpandCompactTarget(0x20000000));
        Assert.Equal("ffffffff", ZecneroJob.EncodeTarget(1));
    }

    [Fact]
    public void AShareUnderTheNetworkTargetIsABlockSerializedForSubmitblock()
    {
        var commitment = LittleEndian(BigInteger.One);
        var job = new FixedProofJob(Template(), commitment);
        var (worker, workerJob) = Connect(job, 1);

        var (share, blockHex) = job.ProcessShare("0a0b0c0d", workerJob.ExtraNonce, commitment.ToHexString(), worker);

        Assert.True(share.IsBlockCandidate);
        Assert.Equal(125, share.BlockHeight);
        Assert.Equal(ExpectedBlockHash, share.BlockHash);

        var block = blockHex.HexToByteArray();

        Assert.Equal(ExpectedBlockLength, block.Length);
        Assert.Equal(ExpectedBlockSha256, SHA256.HashData(block).ToHexString());
        // the miner's nonce at offset 108, then the empty solution
        Assert.Equal("0a0b0c0d", blockHex.Substring(216, 8));
        Assert.Equal(0x00, block[140]);
        // two transactions: the node's coinbase, then the mempool's one
        Assert.Equal(0x02, block[141]);
        Assert.Equal(job.BlockTemplate.CoinbaseTxn.Data, blockHex.Substring(284, job.BlockTemplate.CoinbaseTxn.Data.Length));
    }

    [Fact]
    public void AShareAboveTheNetworkTargetIsOnlyAShare()
    {
        // one above the network target: good for difficulty 1, not a block
        var commitment = LittleEndian((new BigInteger(0x7fffff) << 232) + BigInteger.One);
        var job = new FixedProofJob(Template(), commitment);
        var (worker, workerJob) = Connect(job, 1);

        var (share, blockHex) = job.ProcessShare("00000001", workerJob.ExtraNonce, commitment.ToHexString(), worker);

        Assert.False(share.IsBlockCandidate);
        Assert.Null(blockHex);
        Assert.Null(share.BlockHash);
        Assert.Equal(1, share.Difficulty);
    }

    [Fact]
    public void TheMinersResultIsNotTakenOnItsWord()
    {
        var job = new FixedProofJob(Template(), LittleEndian(BigInteger.One));
        var (worker, workerJob) = Connect(job, 1);

        var claimed = LittleEndian(new BigInteger(2)).ToHexString();

        var ex = Assert.Throws<StratumException>(() => job.ProcessShare("00000001", workerJob.ExtraNonce, claimed, worker));
        Assert.Equal("bad hash", ex.Message);
    }

    [Theory]
    [InlineData("0a0b0c")]
    [InlineData("0a0b0c0d0e")]
    [InlineData("0A0B0C0D")]
    [InlineData("zzzzzzzz")]
    [InlineData(null)]
    public void AMalformedNonceIsRefused(string nonce)
    {
        var commitment = LittleEndian(BigInteger.One);
        var job = new FixedProofJob(Template(), commitment);
        var (worker, workerJob) = Connect(job, 1);

        Assert.Throws<StratumException>(() => job.ProcessShare(nonce, workerJob.ExtraNonce, commitment.ToHexString(), worker));
    }

    [Fact]
    public void ATemplateThatDisagreesWithItselfIsRefused()
    {
        var wrongRoot = Template();
        wrongRoot.DefaultRoots.MerkleRoot = new string('0', 64);
        Assert.Throws<InvalidDataException>(() => new ZecneroJob(wrongRoot, InstanceId, "1", "test"));

        var wrongTarget = Template();
        wrongTarget.Target = "00" + wrongTarget.Target[2..];
        Assert.Throws<InvalidDataException>(() => new ZecneroJob(wrongTarget, InstanceId, "1", "test"));

        var droppedTransaction = Template();
        droppedTransaction.Transactions = Array.Empty<ZecneroTemplateTransaction>();
        Assert.Throws<InvalidDataException>(() => new ZecneroJob(droppedTransaction, InstanceId, "1", "test"));

        var tooLarge = Template();
        tooLarge.SizeLimit = 1000;
        Assert.Throws<InvalidDataException>(() => new ZecneroJob(tooLarge, InstanceId, "1", "test"));
    }

    [Theory]
    [InlineData("rx/zecnero")]
    [InlineData("rx/0")]
    [InlineData(null)]
    public void OnlyRandomXv2WorkIsServed(string algo)
    {
        var template = Template();
        template.Algo = algo;

        Assert.Throws<InvalidDataException>(() => new ZecneroJob(template, InstanceId, "1", "test"));
    }

    [Fact]
    public void TheTimeIsTheNodesHeldInsideItsBounds()
    {
        var late = Template();
        late.CurTime = late.MaxTime + 100;
        Assert.Equal(late.MaxTime, new ZecneroJob(late, InstanceId, "1", "test").Time);

        var early = Template();
        early.CurTime = early.MinTime - 1;
        Assert.Equal(early.MinTime, new ZecneroJob(early, InstanceId, "1", "test").Time);
    }
}
