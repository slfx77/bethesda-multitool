using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Imaging;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>
///     Vectors for <see cref="ArenaLightLevelTexels" />: which animations are ghosts, and how their
///     light-level texels are drawn. The retail census (exactly the twelve GHOST/WRAITH CFAs) and
///     the re-measurement of the shade table from NORMAL.LGT live in
///     <c>ArenaSpritePaletteRetailTests</c>.
/// </summary>
public sealed class ArenaLightLevelTexelsTests
{
    private static IndexedBitmap Frame(params byte[] indices)
    {
        return new IndexedBitmap(indices.Length, 1, indices);
    }

    /// <summary>A palette whose entry i is (i, 255 - i, i / 2): every entry distinct and recognisable.</summary>
    private static Palette Ramp()
    {
        var rgb = new byte[Palette.RgbByteCount];
        for (var i = 0; i < Palette.EntryCount; i++)
        {
            rgb[i * 3] = (byte)i;
            rgb[i * 3 + 1] = (byte)(255 - i);
            rgb[i * 3 + 2] = (byte)(i / 2);
        }

        return Palette.FromRgb8(rgb);
    }

    [Theory]
    [InlineData(new byte[] { 0, 1, 12, 14 }, true)]
    [InlineData(new byte[] { 13 }, true)]
    [InlineData(new byte[] { 0, 1, 2, 3, 15 }, true)]
    [InlineData(new byte[] { 0, 1, 16 }, false)]
    [InlineData(new byte[] { 0, 1, 255 }, false)]
    [InlineData(new byte[] { 0, 0, 0 }, false)]
    [InlineData(new byte[] { 0, 14, 15 }, false)]
    public void UsesOnlyLightLevelTexels_ClaimsOnlyAllLowIndexFrames(byte[] indices, bool expected)
    {
        Assert.Equal(expected, ArenaLightLevelTexels.UsesOnlyLightLevelTexels([Frame(indices)]));
    }

    [Fact]
    public void UsesOnlyLightLevelTexels_OneOrdinaryTexelInAnyFrameDisqualifiesTheFile()
    {
        // The moon DFAs mix light-level texels with ordinary colours; a mixed file is not a ghost.
        Assert.False(ArenaLightLevelTexels.UsesOnlyLightLevelTexels([Frame(1, 2, 3), Frame(4, 5, 200)]));
    }

    [Fact]
    public void Shade_DrawsLightLevelsAsTranslucentBlack_AndTexels14And15As158And159()
    {
        var source = Ramp().WithTransparentIndex(0);

        var shaded = ArenaLightLevelTexels.Shade(source);

        // Index 0 keeps the caller's transparency.
        Assert.Equal((0, 255, 0, 0), ToTuple(shaded.GetEntry(0)));

        // Texel t selects light-table row t - 1; row 0 is the identity, so texel 1 is invisible.
        for (var texel = 1; texel <= 13; texel++)
        {
            Assert.Equal((0, 0, 0, (int)ArenaLightLevelTexels.ShadeAlpha[texel - 1]), ToTuple(shaded.GetEntry(texel)));
        }

        Assert.Equal((158, 97, 79, 255), ToTuple(shaded.GetEntry(14)));
        Assert.Equal((159, 96, 79, 255), ToTuple(shaded.GetEntry(15)));

        // Every other entry is untouched.
        Assert.Equal(ToTuple(source.GetEntry(16)), ToTuple(shaded.GetEntry(16)));
        Assert.Equal(ToTuple(source.GetEntry(158)), ToTuple(shaded.GetEntry(158)));
    }

    [Fact]
    public void ShadeAlpha_StartsAtZeroAndDeepensMonotonically()
    {
        var alpha = ArenaLightLevelTexels.ShadeAlpha;

        Assert.Equal(13, alpha.Length);
        Assert.Equal(0, alpha[0]);
        for (var i = 1; i < alpha.Length; i++)
        {
            Assert.True(alpha[i] > alpha[i - 1], $"row {i} ({alpha[i]}) must be darker than row {i - 1} ({alpha[i - 1]})");
        }

        // The measured table, pinned so an edit has to be deliberate. The Bucket-B suite
        // re-derives these from the retail NORMAL.LGT and PAL.COL.
        Assert.Equal(
            new byte[] { 0, 14, 26, 39, 51, 64, 78, 90, 104, 117, 130, 144, 156 },
            alpha.ToArray());
    }

    private static (int R, int G, int B, int A) ToTuple((byte R, byte G, byte B, byte A) entry)
    {
        return (entry.R, entry.G, entry.B, entry.A);
    }
}
