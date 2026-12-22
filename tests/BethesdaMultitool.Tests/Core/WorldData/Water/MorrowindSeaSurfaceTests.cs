using System.Numerics;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Core.WorldData.Water;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.Water;

/// <summary>
///     Morrowind's sea on the 2D map (map-3.md section 5): frame 00 at the lattice UV with the fixed map anchor (cell
///     0, 0, so the pattern never moves while panning), World Alpha, the plane's light; under every grid, land or no
///     land, wherever the drawn ground is at or below the sea (LESSEQUAL). The frame is a synthetic 128 x 128 whose red
///     is the texel column and green the texel row; the ini is the shipped one (1228-unit period).
/// </summary>
public sealed class MorrowindSeaSurfaceTests
{
    private const int Edge = 65;
    private const float Period = 1228f;

    [Fact]
    public void TheFrameIsLaidOnTheLatticeFromTheMapAnchor()
    {
        var sea = Sea();

        // Texel (10, 20)'s centre: (i + 0.5) / 128 of a repeat east and north of the anchor's origin (-8192, -8192).
        var world = new Vector2(-8192f + 10.5f / 128f * Period, -8192f + 20.5f / 128f * Period);
        AssertClose(new Vector4(10f / 255f, 20f / 255f, 0f, 1f), sea.TexelAt(world, 1f));

        // Fixed anchor: the same texel a whole number of repeats away, wherever the view is.
        AssertClose(sea.TexelAt(world, 1f), sea.TexelAt(world + new Vector2(Period, 0f), 1f));
        AssertClose(sea.TexelAt(world, 1f), sea.TexelAt(world + new Vector2(-7f * Period, 30f * Period), 1f));
    }

    [Fact]
    public void ASeaSampleIsTheTexelUnderThePlanesLightAtWorldAlpha()
    {
        var sea = Sea();
        var world = new Vector2(-8192f + 10.5f / 128f * Period, -8192f + 20.5f / 128f * Period);

        var pixel = sea.Shade(world, 1f, Vector3.One);

        Assert.Equal(0.75f, sea.WorldAlpha);
        AssertClose(new Vector3(0.75f * 10f / 255f, 0.75f * 20f / 255f, 0f), pixel.Premultiplied);
        AssertClose(new Vector3(0.25f), pixel.GroundTransmission);
    }

    [Fact]
    public void TheSeaCoversGroundAtOrBelowIt_AndNoGroundAbove()
    {
        var look = MapWaterLook.Create(BethesdaGame.Morrowind, MapWaterLook.UnlitSky, Sea());
        var cache = new WorldRenderCache { Game = BethesdaGame.Morrowind };

        Assert.Null(look.BuildCellTile(LandCell(static (_, _) => 100f), cache, null, 33));

        // Ground exactly at the sea's -1: LESSEQUAL gives the tie to the sea, at World Alpha 0.75 (191 of 255). At 64
        // px a cell every sample sits at a square's centre, where the drawn height is exactly -1.
        var tie = Assert.IsType<byte[]>(look.BuildCellTile(LandCell(static (_, _) => -1f), cache, null, 64));
        Assert.All(Enumerable.Range(0, 64 * 64), i => Assert.Equal(191, tie[i * 4 + 3]));

        // A shore on the native 65 grid: vertex column 63 alone dips under (between x = 62.67 and 63.33 vertex units),
        // which the decimated 33 grid never sees. Pixel 129 of 132 samples x = 62.79.
        var shore = Assert.IsType<byte[]>(look.BuildCellTile(
            LandCell(static (x, _) => x == 63 ? -50f : 100f), cache, null, 132));
        Assert.Equal(0, shore[(66 * 132 + 0) * 4 + 3]);
        Assert.Equal(191, shore[(66 * 132 + 129) * 4 + 3]);
    }

    [Fact]
    public void TheSeaLiesUnderCellsWithoutLandAndGridsWithoutCells()
    {
        var look = MapWaterLook.Create(BethesdaGame.Morrowind, MapWaterLook.UnlitSky, Sea());
        var cache = new WorldRenderCache { Game = BethesdaGame.Morrowind };
        var noLand = new CellRecord { FormId = 0x600, GridX = 4, GridY = -3, CellWorldSize = 8192f };

        foreach (var tile in new[] { look.BuildCellTile(noLand, cache, null, 33), look.BuildOpenSeaTile(-30, 29, 33) })
        {
            var pixels = Assert.IsType<byte[]>(tile);
            Assert.All(Enumerable.Range(0, 33 * 33), i => Assert.Equal(191, pixels[i * 4 + 3]));
            // The frame shows through: not one flat colour (near miss: the navy (30, 55, 120) fill).
            Assert.True(Enumerable.Range(0, 33 * 33).Select(i => pixels[i * 4]).Distinct().Count() > 1);
        }

        // One texture period from the anchor's origin, for a wrap brush past the cells: 128 px of 1228 units, so pixel
        // column c (row 0 north, sample at its centre) shows texel column c, and the bottom row is texel row 0:
        // red 0.75 x 12 = 9 at column 12.
        var period = Assert.IsType<byte[]>(look.BuildOpenSeaPeriodTile(128));
        Assert.Equal(191, period[3]);
        Assert.Equal(9, period[(127 * 128 + 12) * 4]);
        Assert.Equal(0, period[(127 * 128 + 12) * 4 + 1]);
    }

    [Fact]
    public void TheHeightmapsSeaIsOpaque_OverTheCellsAndPastThem()
    {
        var look = MapWaterLook.Create(BethesdaGame.Morrowind, MapWaterLook.UnlitSky, Sea(), opaque: true);
        var cache = new WorldRenderCache { Game = BethesdaGame.Morrowind };

        foreach (var tile in new[]
                 {
                     look.BuildCellTile(LandCell(static (_, _) => -50f), cache, null, 33), look.BuildOpenSeaTile(-30, 29, 33)
                 })
        {
            var pixels = Assert.IsType<byte[]>(tile);
            Assert.All(Enumerable.Range(0, 33 * 33), i => Assert.Equal(255, pixels[i * 4 + 3]));
        }

        // The texel's own colour at full opacity: 12 at column 12, not World Alpha's 9.
        var period = Assert.IsType<byte[]>(look.BuildOpenSeaPeriodTile(128));
        Assert.Equal(255, period[3]);
        Assert.Equal(12, period[(127 * 128 + 12) * 4]);
    }

    [Fact]
    public void WithoutSettingsSeaOrFrameTheSeaIsNotDrawn_AndSaysWhy()
    {
        var settings = ShippedSettings();
        Assert.Null(MorrowindSeaSurface.TryCreate(null, Frame(), -1f, out var noSettings));
        Assert.Contains("[Water]", noSettings, StringComparison.Ordinal);
        Assert.Null(MorrowindSeaSurface.TryCreate(settings, Frame(), null, out var noSea));
        Assert.Contains("no exterior sea", noSea, StringComparison.Ordinal);
        Assert.Null(MorrowindSeaSurface.TryCreate(settings, null, -1f, out var noFrame));
        Assert.Contains(@"textures\water\water00.dds", noFrame, StringComparison.Ordinal);
        Assert.NotNull(MorrowindSeaSurface.TryCreate(settings, Frame(), -1f, out var none));
        Assert.Null(none);
    }

    private static MorrowindSeaSurface Sea()
    {
        return Assert.IsType<MorrowindSeaSurface>(MorrowindSeaSurface.TryCreate(ShippedSettings(), Frame(), -1f, out _));
    }

    private static MorrowindWaterSettings ShippedSettings()
    {
        return MorrowindWaterIni.ReadFromIniText(
            "[Water]\nWorld Alpha=0.75\nSurfaceTileCount=10\nTileTextureDivisor=4.75\n");
    }

    private static DecodedTexture Frame()
    {
        var pixels = new byte[128 * 128 * 4];
        for (var row = 0; row < 128; row++)
        {
            for (var column = 0; column < 128; column++)
            {
                var offset = (row * 128 + column) * 4;
                pixels[offset] = (byte)column;
                pixels[offset + 1] = (byte)row;
                pixels[offset + 3] = 255;
            }
        }

        return new DecodedTexture
        {
            MipLevels = [new DecodedTextureMipLevel { Pixels = pixels, Width = 128, Height = 128 }]
        };
    }

    private static CellRecord LandCell(Func<int, int, float> height)
    {
        var heights = new float[Edge, Edge];
        for (var y = 0; y < Edge; y++)
        {
            for (var x = 0; x < Edge; x++)
            {
                heights[y, x] = height(x, y);
            }
        }

        return new CellRecord
        {
            FormId = 0x500, GridX = 2, GridY = 1, CellWorldSize = 8192f,
            Heightmap = new LandHeightmap { HeightDeltas = new sbyte[Edge * Edge], ExactHeights = heights }
        };
    }

    private static void AssertClose(Vector4 expected, Vector4 actual)
    {
        Assert.InRange(Vector4.Distance(expected, actual), 0f, 1e-4f);
    }

    private static void AssertClose(Vector3 expected, Vector3 actual)
    {
        Assert.InRange(Vector3.Distance(expected, actual), 0f, 1e-4f);
    }
}
