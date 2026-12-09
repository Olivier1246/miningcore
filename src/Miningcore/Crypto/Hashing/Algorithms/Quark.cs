using Miningcore.Contracts;
using Miningcore.Native;

namespace Miningcore.Crypto.Hashing.Algorithms;

/// <summary>
/// Quark: nine rounds over BLAKE, BMW, Groestl, JH, Keccak and Skein. Block hash of Quark and Dimecoin.
/// </summary>
[Identifier("quark")]
public unsafe class Quark : IHashAlgorithm
{
    public void Digest(ReadOnlySpan<byte> data, Span<byte> result, params object[] extra)
    {
        Contract.Requires<ArgumentException>(data.Length == 80);
        Contract.Requires<ArgumentException>(result.Length >= 32);

        fixed (byte* input = data)
        {
            fixed (byte* output = result)
            {
                Multihash.quark(input, output, (uint) data.Length);
            }
        }
    }
}
