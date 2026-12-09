using Miningcore.Contracts;
using Miningcore.Native;

namespace Miningcore.Crypto.Hashing.Algorithms;

/// <summary>
/// NIST5: BLAKE, Groestl, JH, Keccak and Skein in sequence. Block hash of Bulwark before its proof-of-stake phase.
/// </summary>
[Identifier("nist5")]
public unsafe class Nist5 : IHashAlgorithm
{
    public void Digest(ReadOnlySpan<byte> data, Span<byte> result, params object[] extra)
    {
        Contract.Requires<ArgumentException>(data.Length == 80);
        Contract.Requires<ArgumentException>(result.Length >= 32);

        fixed (byte* input = data)
        {
            fixed (byte* output = result)
            {
                Multihash.nist5(input, output, (uint) data.Length);
            }
        }
    }
}
