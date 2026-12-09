using Miningcore.Contracts;
using Miningcore.Native;

namespace Miningcore.Crypto.Hashing.Algorithms;

/// <summary>
/// X15: X13 followed by Shabal and Whirlpool. Block hash of EverGreenCoin.
/// </summary>
[Identifier("x15")]
public unsafe class X15 : IHashAlgorithm
{
    public void Digest(ReadOnlySpan<byte> data, Span<byte> result, params object[] extra)
    {
        Contract.Requires<ArgumentException>(data.Length == 80);
        Contract.Requires<ArgumentException>(result.Length >= 32);

        fixed (byte* input = data)
        {
            fixed (byte* output = result)
            {
                Multihash.x15(input, output, (uint) data.Length);
            }
        }
    }
}
