using BethesdaMultitool.Core.Formats.Nif.Rendering.Profiling;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Profiling;

/// <summary>
///     The row arithmetic of the live back-buffer readback (BethesdaRendererProfiler --profile-end-backbuffer): a
///     D3D12 readback pads every row out to the copy footprint's pitch, and the packed image must hold exactly the
///     pixels, row for row, with none of that padding.
/// </summary>
public sealed class ReadbackRowPackerTests
{
    [Theory]
    [InlineData(8)]
    [InlineData(12)]
    [InlineData(256)]
    public void Pack_KeepsEveryRowAndDropsAllPadding(int rowPitch)
    {
        // Three 2-pixel BGRA rows (8 bytes each) with distinct values, padding filled with a marker byte.
        byte[] expected = [.. Enumerable.Range(1, 24).Select(static value => (byte)value)];
        var readback = new byte[(rowPitch * 2) + 8 + 32];
        Array.Fill(readback, (byte)0xC7);
        for (var row = 0; row < 3; row++)
        {
            expected.AsSpan(row * 8, 8).CopyTo(readback.AsSpan(row * rowPitch));
        }

        Assert.Equal(expected, ReadbackRowPacker.Pack(readback, 8, rowPitch, 3));
    }

    [Fact]
    public void Pack_AcceptsAReadbackThatEndsRightAfterTheLastRow()
    {
        byte[] readback = [1, 2, 3, 4, 0xEE, 0xEE, 5, 6, 7, 8];
        var expected = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };

        Assert.Equal(expected, ReadbackRowPacker.Pack(readback, 4, 6, 2));
    }

    [Fact]
    public void Pack_WithAnUnpaddedPitchCopiesTheSourceVerbatim()
    {
        byte[] readback = [9, 8, 7, 6, 5, 4, 3, 2];

        var packed = ReadbackRowPacker.Pack(readback, 4, 4, 2);

        Assert.Equal(readback, packed);
        Assert.NotSame(readback, packed);
    }

    [Fact]
    public void Pack_RejectsAReadbackShorterThanItsLastRow()
    {
        // Two 4-byte rows at a 6-byte pitch need 10 bytes; the readback stops one short.
        var readback = new byte[9];

        Assert.Throws<ArgumentException>(() => ReadbackRowPacker.Pack(readback, 4, 6, 2));
    }

    [Theory]
    [InlineData(0, 4, 1)]
    [InlineData(-4, 4, 1)]
    [InlineData(4, 4, 0)]
    [InlineData(4, 3, 1)]
    public void Pack_RejectsInvalidDimensions(int rowBytes, int rowPitch, int rowCount)
    {
        var readback = new byte[64];

        Assert.Throws<ArgumentOutOfRangeException>(() => ReadbackRowPacker.Pack(readback, rowBytes, rowPitch, rowCount));
    }
}
