using System;
using System.Buffers.Binary;
using System.Linq;
using Miningcore.Crypto.Hashing.Algorithms;
using Miningcore.Extensions;
using Xunit;

namespace Miningcore.Tests.Crypto;

/// <summary>
/// Known answers that do not come from this code base: each algorithm must give the genesis
/// block hash its coin asserts in its own chain parameters.
/// </summary>
public class GenesisBlockHashingTests : TestBase
{
    private static byte[] Header(uint version, string merkleRoot, uint time, uint bits, uint nonce)
    {
        var header = new byte[80];
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0), version);
        // previous block hash: 32 zero bytes
        merkleRoot.HexToByteArray().Reverse().ToArray().CopyTo(header, 36);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(68), time);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(72), bits);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(76), nonce);
        return header;
    }

    private static string BlockHash(Miningcore.Crypto.IHashAlgorithm hasher, byte[] header)
    {
        var hash = new byte[32];
        hasher.Digest(header, hash);
        return hash.Reverse().ToArray().ToHexString();
    }

    [Fact]
    public void Quark_Dimecoin_Genesis()
    {
        var header = Header(112, "72596a6a36d42416b5486386c6e2b7e339782ef4eb49fb8a60ec7dc3475da545", 1387807823, 0x1e0fffff, 16888732);
        Assert.Equal("00000d5a9113f87575c77eb5442845ff8a0014f6e79e2dd2317d88946ef910da", BlockHash(new Quark(), header));
    }

    [Fact]
    public void Quark_Quark_Genesis()
    {
        var header = Header(112, "868b2fb28cb1a0b881480cc85eb207e29e6ae75cdd6d26688ed34c2d2d23c776", 1374408079, 0x1e0fffff, 12058113);
        Assert.Equal("00000c257b93a36e9a4318a64398d661866341331a984e2b486414fc5bb16ccd", BlockHash(new Quark(), header));
    }

    [Fact]
    public void C11_Chaincoin_Genesis()
    {
        var header = Header(1, "fa6ef9872494fa9662cf0fecf8c0135a6932e76d7a8764e1155207f3205c7c88", 1390078220, 0x1e0fffff, 2099366979);
        Assert.Equal("00000f639db5734b2b861ef8dbccc33aebd7de44d13de000a12d093bcc866c64", BlockHash(new C11(), header));
    }

    [Fact]
    public void Nist5_Bulwark_Genesis()
    {
        var header = Header(1, "77976d6bd593c84063ac3937525bc15e25188d96871b13d4451ffc382999f64f", 1512131946, 0x1e0fffff, 125854);
        Assert.Equal("0000068e7ab8e264f6759d2d81b29e8b917c10b04db47a9a0bb3cba3fba5d574", BlockHash(new Nist5(), header));
    }

    [Fact]
    public void X15_EverGreenCoin_Genesis()
    {
        var header = Header(1, "201817b2cc654357f5491cd1c2c0553e7d2001a057e1fb0d31ce7c4259c1cbe5", 1448956800, 0x1e0fffff, 4891360);
        Assert.Equal("00000a02cefbc063ba09034a6fbc123f7062b7ee0e4eed9128a1cadc7533e388", BlockHash(new X15(), header));
    }
}
