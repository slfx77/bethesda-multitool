// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;

namespace BethesdaMultitool.Tests.Helpers;

/// <summary>Original Skyrim v5 fetch descriptors paired with generated, framed surfaces.</summary>
internal static class SyntheticSkyrimDdx
{
    internal static byte[] Expanded()
    {
        // A 256-square BC1 chain and a separately described 512-square top surface.
        var header = Convert.FromHexString(
            "3358444F030000050000000300000001000000000000000000000000FFFF0000FFFF000082000002" +
            "00000052001FE0FF00000D100000020000008A0000030000000023B0000064F8000185B4");
        var top = Convert.FromHexString(
            "0000000300000001000000000000000000000000FFFF0000FFFF0000" +
            "8400000200000052003FE1FF00000D100000000000000A00");
        var mips = Frame(32768);
        var originalBase = Frame(32768);
        var largest = Frame(131072);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(0x40), mips.Length);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(0x44), originalBase.Length);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(0x48), largest.Length);
        return [.. header, .. mips, .. originalBase, .. top, .. largest];
    }

    internal static byte[] Compact()
    {
        // The existing compact fixture supplies a known rectangular scatter with a five-level packed tail.
        var chain = SyntheticXdrChain.Build(SyntheticDdxFiles.Dxt1, 32, 6, out _);
        var header = Convert.FromHexString(
            "33584452000000050000000300000001000000000000000000000000FFFF0000FFFF000081000002" +
            "000000520003E01F00000D100000014000002A0000004000000000680000000000000000");
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(0x40), chain.Length - 0x44);
        return [.. header, .. chain.AsSpan(0x44)];
    }

    private static byte[] Frame(int size)
    {
        using var output = new MemoryStream();
        SyntheticDdxFiles.WriteStream(output, SyntheticDdxFiles.IndexStampedBlocks(size / 8, 8));
        return output.ToArray();
    }
}
