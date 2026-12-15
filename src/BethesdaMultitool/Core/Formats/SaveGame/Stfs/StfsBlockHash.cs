using System.Buffers.Binary;
using System.Security.Cryptography;

namespace BethesdaMultitool.Core.Formats.SaveGame.Stfs;

/// <summary>The SHA-1 an STFS hash table holds for a 4 KB block, as a dictionary key.</summary>
internal readonly record struct StfsBlockHash(ulong First, ulong Second, uint Third)
{
    private const int Size = 20;

    internal static StfsBlockHash Of(ReadOnlySpan<byte> block)
    {
        Span<byte> hash = stackalloc byte[Size];
#pragma warning disable CA5350 // the package format prescribes SHA-1; it tells blocks apart here and secures nothing
        SHA1.HashData(block, hash);
#pragma warning restore CA5350
        return Read(hash);
    }

    internal static StfsBlockHash Read(ReadOnlySpan<byte> hash)
    {
        return new StfsBlockHash(BinaryPrimitives.ReadUInt64BigEndian(hash),
            BinaryPrimitives.ReadUInt64BigEndian(hash[8..]), BinaryPrimitives.ReadUInt32BigEndian(hash[16..]));
    }
}
