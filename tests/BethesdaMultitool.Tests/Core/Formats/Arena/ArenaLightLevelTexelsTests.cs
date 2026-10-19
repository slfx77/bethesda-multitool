using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Imaging;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>
///     Vectors for <see cref="ArenaLightLevelTexels" />: which animations are ghosts, how the game
///     draws their texels over a backdrop (texel t reads light-table row t; read from ACD.EXE and
///     emulated, <c>TestOutput/arena-sprite-palettes-re-20261016-verify/VERDICT.txt</c>), and the
///     no-backdrop fallback. The shading and compositing vectors fail under the former row t - 1
///     rule. The retail census (exactly the twelve GHOST/WRAITH CFAs), the composite over retail
///     walls and tables and the re-measurement of the shade table live in
///     <c>ArenaSpritePaletteRetailTests</c>.
/// </summary>
public sealed class ArenaLightLevelTexelsTests
{
    private static IndexedBitmap Frame(params byte[] indices)
    {
        return new IndexedBitmap(indices.Length, 1, indices);
    }

    /// <summary>A palette whose entry i is (i, 255 - i, i / 2): every entry distinct and recognizable.</summary>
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

    /// <summary>
    ///     A light table whose row r maps index i of 16 and up to 16 + (i - 16 + 7r) mod 240 and leaves
    ///     0..15 alone, as both retail tables do: row 0 is the identity, and no two rows agree on any
    ///     index from 16 up.
    /// </summary>
    private static ArenaLightTable SyntheticLightTable()
    {
        var bytes = new byte[ArenaLightTable.FileLength];
        for (var row = 0; row < ArenaLightTable.LevelCount; row++)
        {
            for (var index = 0; index < Palette.EntryCount; index++)
            {
                bytes[row * Palette.EntryCount + index] = (byte)(index < 16 ? index : 16 + (index - 16 + 7 * row) % 240);
            }
        }

        return ArenaLightTable.Parse(bytes);
    }

    private static byte[] DrawTable(ArenaTranslucentCreature creature)
    {
        return ArenaLightLevelTexels.BuildDrawTable(SyntheticLightTable(), ArenaLightLevelTexels.SilhouetteColor, creature);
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
        // A file that mixes low indices with ordinary colors is not a ghost (the moons, for one, put
        // the sky entry 4 beside ordinary colors).
        Assert.False(ArenaLightLevelTexels.UsesOnlyLightLevelTexels([Frame(1, 2, 3), Frame(4, 5, 200)]));
    }

    [Fact]
    public void Shade_DrawsTexelTAtRowTsDarkening_13AsTheFogColor_And14And15As158And159()
    {
        var source = Ramp().WithTransparentIndex(0);

        var shaded = ArenaLightLevelTexels.Shade(source);

        // Index 0 keeps the caller's transparency.
        Assert.Equal((0, 255, 0, 0), ToTuple(shaded.GetEntry(0)));

        // Texel t applies light-table row t (0000:9546..95B1), so texel 1 darkens. The former row
        // t - 1 rule gave it row 0, the identity, and drew it fully transparent.
        Assert.Equal((0, 0, 0, 14), ToTuple(shaded.GetEntry(1)));
        Assert.Equal((0, 0, 0, 156), ToTuple(shaded.GetEntry(12)));
        for (var texel = 1; texel <= 12; texel++)
        {
            Assert.Equal((0, 0, 0, (int)ArenaLightLevelTexels.ShadeAlpha[texel]), ToTuple(shaded.GetEntry(texel)));
        }

        // Texel 13 is the silhouette row: the opaque fog color, entry 0x70, where the former rule drew
        // black at row 12's opacity.
        Assert.Equal((112, 143, 56, 255), ToTuple(shaded.GetEntry(13)));
        Assert.Equal((158, 97, 79, 255), ToTuple(shaded.GetEntry(14)));
        Assert.Equal((159, 96, 79, 255), ToTuple(shaded.GetEntry(15)));

        // Every other entry is untouched.
        Assert.Equal(ToTuple(source.GetEntry(16)), ToTuple(shaded.GetEntry(16)));
        Assert.Equal(ToTuple(source.GetEntry(0x70)), ToTuple(shaded.GetEntry(0x70)));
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

        // The measured table, one entry per ROW (texel t takes entry t), pinned so an edit has to be
        // deliberate. The Bucket-B suite re-derives these from the retail NORMAL.LGT and PAL.COL.
        Assert.Equal(
            new byte[] { 0, 14, 26, 39, 51, 64, 78, 90, 104, 117, 130, 144, 156 },
            alpha.ToArray());
    }

    [Fact]
    public void BuildDrawTable_CopiesTheLgtRows_AddsTheSilhouette_AndFillsRows14And15PerCreature()
    {
        var light = SyntheticLightTable();

        var ghost = ArenaLightLevelTexels.BuildDrawTable(light, ArenaLightLevelTexels.SilhouetteColor,
            ArenaTranslucentCreature.Ghost);
        var wraith = ArenaLightLevelTexels.BuildDrawTable(light, ArenaLightLevelTexels.FogSilhouetteColor,
            ArenaTranslucentCreature.Wraith, ArenaDrawTableState.Rebuilt);

        Assert.Equal(16 * 256, ghost.Length);
        Assert.Equal(16 * 256, wraith.Length);
        for (var row = 0; row < ArenaLightTable.LevelCount; row++)
        {
            Assert.Equal(light.Level(row).ToArray(), ghost.AsSpan(row * 256, 256).ToArray());
            Assert.Equal(light.Level(row).ToArray(), wraith.AsSpan(row * 256, 256).ToArray());
        }

        // Row 13 as 0000:AAA2 builds it at level load: 16 zeros, then 240 times the fog color. After
        // a rebuild (here FOG.LGT's, 2294:0C8D..0C9D) the whole row is the fog color.
        Assert.Equal(new byte[16], ghost.AsSpan(13 * 256, 16).ToArray());
        Assert.All(ghost.AsSpan(13 * 256 + 16, 240).ToArray(), value => Assert.Equal(0x70, value));
        Assert.All(wraith.AsSpan(13 * 256, 256).ToArray(), value => Assert.Equal(0x64, value));

        // Rows 14 and 15 (1194:8CEE..8D11): 0x9E and 0x9E for a ghost, 0x9E and 0x9F for a wraith.
        Assert.All(ghost.AsSpan(14 * 256, 512).ToArray(), value => Assert.Equal(0x9E, value));
        Assert.All(wraith.AsSpan(14 * 256, 256).ToArray(), value => Assert.Equal(0x9E, value));
        Assert.All(wraith.AsSpan(15 * 256, 256).ToArray(), value => Assert.Equal(0x9F, value));
    }

    [Fact]
    public void Composite_TexelTReadsRowTOverTheBackground_WhereTheFormerRuleLeftTexelOneUnchanged()
    {
        var table = DrawTable(ArenaTranslucentCreature.Wraith);
        var backdrop = new IndexedBitmap(1, 1, [200]);

        var drawn = ArenaLightLevelTexels.Composite(Frame(0, 1, 2, 12, 13, 14, 15), backdrop, table);

        // out = LT[t * 256 + 200], row r mapping 200 to 16 + (184 + 7r) mod 240: texel 0 leaves the
        // background, 1, 2 and 12 take rows 1, 2 and 12, 13 the fog color, 14 and 15 a wraith's fills.
        Assert.Equal(new byte[] { 200, 207, 214, 44, 0x70, 0x9E, 0x9F }, drawn.Indices);

        // The control: the former rule read row t - 1, which for texel 1 is row 0, the identity, so it
        // left the background as it was where the game darkens it.
        Assert.Equal(200, table[200]);
        Assert.NotEqual(table[200], drawn.Indices[1]);
    }

    [Fact]
    public void Composite_SilhouetteDrawsZeroOverBackgroundIndicesBelow16()
    {
        var drawn = ArenaLightLevelTexels.Composite(
            Frame(13, 13), new IndexedBitmap(2, 1, [15, 16]), DrawTable(ArenaTranslucentCreature.Ghost));

        Assert.Equal(new byte[] { 0, 0x70 }, drawn.Indices);
    }

    [Fact]
    public void Composite_AfterARebuild_TheSilhouetteDrawsTheFogColorOverEveryBackgroundIndex()
    {
        var rebuilt = ArenaLightLevelTexels.BuildDrawTable(SyntheticLightTable(),
            ArenaLightLevelTexels.SilhouetteColor, ArenaTranslucentCreature.Ghost, ArenaDrawTableState.Rebuilt);

        var drawn = ArenaLightLevelTexels.Composite(Frame(13, 13, 1), new IndexedBitmap(3, 1, [15, 16, 200]), rebuilt);

        // 2294:0BCB..0BDB fills rows 13 and 14 whole with the fog color, so background index 15, which
        // the level-load table maps to 0 (the vector above), takes 0x70. The .LGT rows are unchanged:
        // texel 1 over 200 still reads row 1's 207.
        Assert.Equal(new byte[] { 0x70, 0x70, 207 }, drawn.Indices);
    }

    [Fact]
    public void Composite_TilesTheBackdropFromTheFramesCorner_AndKeepsItsSizeAndOffsets()
    {
        var frame = new IndexedBitmap(3, 2, [0, 0, 0, 0, 0, 1], 5, -7);
        var backdrop = new IndexedBitmap(2, 1, [100, 101]);

        var drawn = ArenaLightLevelTexels.Composite(frame, backdrop, DrawTable(ArenaTranslucentCreature.Ghost));

        Assert.Equal((3, 2, 5, -7), (drawn.Width, drawn.Height, drawn.XOffset, drawn.YOffset));

        // Both rows tile 100, 101, 100; the one texel 1 lies over 100 and takes row 1's 107.
        Assert.Equal(new byte[] { 100, 101, 100, 100, 101, 107 }, drawn.Indices);
    }

    [Fact]
    public void Composite_RefusesATexelWithoutARow_AndATableOfAnotherSize()
    {
        var table = DrawTable(ArenaTranslucentCreature.Ghost);
        var backdrop = new IndexedBitmap(1, 1, [100]);

        Assert.Throws<ArgumentException>(() => ArenaLightLevelTexels.Composite(Frame(16), backdrop, table));
        Assert.Throws<ArgumentException>(() =>
            ArenaLightLevelTexels.Composite(Frame(1), backdrop, table.AsSpan(0, 13 * 256)));
        Assert.Throws<ArgumentOutOfRangeException>(() => DrawTable((ArenaTranslucentCreature)2));
        Assert.Throws<ArgumentOutOfRangeException>(() => ArenaLightLevelTexels.BuildDrawTable(SyntheticLightTable(),
            ArenaLightLevelTexels.SilhouetteColor, ArenaTranslucentCreature.Ghost, (ArenaDrawTableState)2));
    }

    private static (int R, int G, int B, int A) ToTuple((byte R, byte G, byte B, byte A) entry)
    {
        return (entry.R, entry.G, entry.B, entry.A);
    }
}
