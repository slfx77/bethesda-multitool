using BethesdaMultitool.Core.Imaging;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Imaging;

/// <summary>Tests for <see cref="Palette.WithEntry" />: one entry replaced, colour AND alpha, source untouched.</summary>
public sealed class PaletteWithEntryTests
{
    private static Palette Grey()
    {
        var rgb = new byte[Palette.RgbByteCount];
        Array.Fill(rgb, (byte)100);
        return Palette.FromRgb8(rgb);
    }

    [Fact]
    public void WithEntry_ReplacesColourAndAlphaOfThatEntryOnly()
    {
        var source = Grey();

        var changed = source.WithEntry(7, 1, 2, 3, 40);

        Assert.Equal(((byte)1, (byte)2, (byte)3, (byte)40), changed.GetEntry(7));
        Assert.Equal(((byte)100, (byte)100, (byte)100, (byte)255), changed.GetEntry(6));
        Assert.Equal(((byte)100, (byte)100, (byte)100, (byte)255), changed.GetEntry(8));
    }

    [Fact]
    public void WithEntry_LeavesTheSourcePaletteUnchanged()
    {
        var source = Grey();

        _ = source.WithEntry(0, 9, 9, 9, 0);

        Assert.Equal(((byte)100, (byte)100, (byte)100, (byte)255), source.GetEntry(0));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(256)]
    public void WithEntry_RejectsAnIndexOutsideThePalette(int index)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Grey().WithEntry(index, 0, 0, 0, 0));
    }
}
