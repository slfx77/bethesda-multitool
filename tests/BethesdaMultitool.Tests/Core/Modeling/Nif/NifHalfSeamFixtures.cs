using System.Buffers.Binary;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>Original DDS words and independently specified EXR lane offsets for the bounded composition tests.</summary>
internal static class NifHalfSeamFixtures
{
    /// <summary>Writes two rows of literal DXGI10 samples, with an optional source R/G exchange and wider repeated rows.</summary>
    internal static byte[] Dds(bool swapped = false, int width = 4)
    {
        Assert.True(width is 4 or 64);
        var bytes = new byte[148 + width * 16];
        "DDS "u8.CopyTo(bytes);
        Put(bytes, 4, 124); Put(bytes, 8, 0x100f); Put(bytes, 12, 2); Put(bytes, 16, (uint)width);
        Put(bytes, 20, (uint)(width * 8)); Put(bytes, 28, 1); Put(bytes, 76, 32); Put(bytes, 80, 4);
        "DX10"u8.CopyTo(bytes.AsSpan(84));
        Put(bytes, 108, 0x1000); Put(bytes, 128, 10); Put(bytes, 132, 3); Put(bytes, 140, 1); Put(bytes, 144, 1);
        var words = Words(swapped);
        for (var index = 0; index < width * 8; index++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(148 + index * 2), words[index % words.Length]);
        }
        return bytes;
    }

    /// <summary>States every original HALF word, including signed zero, subnormals, negative and HDR values.</summary>
    internal static ushort[] Words(bool swapped = false)
    {
        ushort[] words = [0xc000, 0, 0x3800, 0x3c00, 0x3c01, 0x4400, 0x7bff, 0x3400,
            1, 0x0400, 0x8000, 0, 0xb800, 0x4c00, 0x4000, 0x3a00,
            0x3c00, 0x3800, 0x3400, 0x3000, 0x4200, 0xbc00, 0x4400, 0x3c00,
            0, 0x8001, 0x0401, 0x3800, 0x3555, 0x3c00, 0xc400, 0];
        if (swapped)
        {
            for (var index = 0; index < words.Length; index += 4)
            {
                (words[index], words[index + 1]) = (words[index + 1], words[index]);
            }
        }
        return words;
    }

    /// <summary>Checks exact source lane words at independently fixed A/B/G/R planar scanline offsets.</summary>
    internal static void AssertExr(ReadOnlySpan<byte> exr, bool swapped = false)
    {
        Assert.Equal(427, exr.Length);
        Assert.Equal(20000630u, BinaryPrimitives.ReadUInt32LittleEndian(exr));
        Assert.Equal(347ul, BinaryPrimitives.ReadUInt64LittleEndian(exr[331..]));
        Assert.Equal(387ul, BinaryPrimitives.ReadUInt64LittleEndian(exr[339..]));
        var words = Words(swapped);
        for (var row = 0; row < 2; row++)
        {
            Assert.Equal(row, BinaryPrimitives.ReadInt32LittleEndian(exr[(347 + row * 40)..]));
            Assert.Equal(32, BinaryPrimitives.ReadInt32LittleEndian(exr[(351 + row * 40)..]));
            for (var plane = 0; plane < 4; plane++)
            {
                for (var column = 0; column < 4; column++)
                {
                    var expected = words[row * 16 + column * 4 + 3 - plane];
                    Assert.Equal(expected, BinaryPrimitives.ReadUInt16LittleEndian(exr[(355 + row * 40 + plane * 8 + column * 2)..]));
                }
            }
        }
    }

    /// <summary>Writes one original little-endian header word without a production header builder.</summary>
    private static void Put(Span<byte> bytes, int offset, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(bytes[offset..], value);
}
