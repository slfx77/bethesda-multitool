using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Terrain;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Core.WorldData.Water;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.Water;

/// <summary>
///     The 2D map's game-look water (<see cref="MapWaterLook" />): each pixel is the game's own zenith formula at the
///     drawn ground's real depth, with no shoreline band (W1), no fixed 180 coverage (W2), no mask-as-depth colour (W3),
///     no blur (W4) and no navy stand-in (W5); Fallout 4, Fallout 76 and Starfield draw none and say why. The fixtures
///     are a New Vegas world with its water at 0 and one WATR (Shallow (51, 102, 153), Deep (0, 51, 102), Reflection
///     (102, 102, 102), ANAM 75) under a sun at (0, 0.6, 0.8).
/// </summary>
public sealed class MapWaterLookTests
{
    private const uint WorldFormId = 0x100;
    private const uint WaterFormId = 0x300;
    private const int Grid = 33;

    private static readonly ZenithSky Noon = new(new Vector3(0f, 0.6f, 0.8f), new Vector3(1f, 0.9f, 0.8f), 1f,
        new Vector3(0.2f), new Vector3(0.3f, 0.5f, 0.9f), true, true);

    [Fact]
    public void EachPixelIsTheGamesFormulaAtItsOwnDepth_WithNoShoreBand()
    {
        // The ground falls 25 units a vertex from +100 at the west edge, so the water's edge is at x = 512 and each
        // pixel's depth is linear in x. Near misses: the old 8-unit band gave land up to +8 partial coverage; the old
        // mask lerped Shallow to Deep by blur coverage and capped the alpha at 180.
        var (cache, appearance) = FalloutWorld();
        var cell = TerrainCell(0, 0, static (x, _) => 100f - 25f * x);
        var look = MapWaterLook.Create(BethesdaGame.FalloutNewVegas, Noon);

        var tile = Assert.IsType<byte[]>(look.BuildCellTile(cell, cache, null, Grid));

        for (var px = 0; px < Grid; px++)
        {
            var localX = (px + 0.5f) / Grid * 4096f;
            var depth = -(100f - 25f * localX / 128f);
            var offset = (16 * Grid + px) * 4;
            if (depth <= 0f)
            {
                Assert.Equal(0, tile[offset + 3]); // dry ground, the waterline itself included, gets no water
                continue;
            }

            var expected = ZenithWater.FalloutClassic(depth, appearance, Noon);
            AssertPixel(expected, tile, offset);
        }

        // Real depth: the deep east edge is not the shallow west water's colour.
        Assert.NotEqual(tile[(16 * Grid + 5) * 4 + 3], tile[(16 * Grid + 32) * 4 + 3]);
    }

    /// <summary>
    ///     The Heightmap layer's water (owner decision of December 21: "It should just be opaque"). Near misses: the game's
    ///     opacity kept (the heights show through), full opacity in the colour of each depth (the heights still shade it),
    ///     and the premultiplied colour written as it is (too dark).
    /// </summary>
    [Fact]
    public void OpaqueWaterIsOneColourWhateverTheGroundUnderIt()
    {
        var (cache, appearance) = FalloutWorld();
        var cell = TerrainCell(0, 0, static (x, _) => 100f - 25f * x);

        var tile = Assert.IsType<byte[]>(MapWaterLook.Create(BethesdaGame.FalloutNewVegas, Noon, opaque: true)
            .BuildCellTile(cell, cache, null, Grid));

        var deep = ZenithWater.FalloutClassic(1e6f, appearance, Noon);
        var alpha = 1f - deep.GroundTransmission.X;
        Assert.InRange(alpha, 0.01f, 0.999f); // the game's own water is not opaque even here
        var expected = new ZenithWaterPixel(deep.Premultiplied / alpha, Vector3.Zero);
        AssertPixel(expected, tile, (16 * Grid + 6) * 4); // about 70 units deep
        AssertPixel(expected, tile, (16 * Grid + 32) * 4); // about 690
        Assert.Equal(0, tile[(16 * Grid) * 4 + 3]); // dry ground stays dry

        // Nothing of the ground is left under it.
        var ground = Enumerable.Repeat((byte)255, Grid * Grid * 4).ToArray();
        MapWaterLook.CompositeOver(tile, ground);
        Assert.Equal(tile[((16 * Grid + 6) * 4)..((16 * Grid + 6) * 4 + 4)],
            ground[((16 * Grid + 6) * 4)..((16 * Grid + 6) * 4 + 4)]);
    }

    [Fact]
    public void WaterTheGameDrawsFullyTransparentStaysSo()
    {
        var clear = new ZenithWaterPixel(Vector3.Zero, Vector3.One);
        Assert.Equal(clear, MapWaterLook.AsOpaque(clear));
    }

    [Fact]
    public void DeepWaterTakesTheFormulasAlpha_NotAFixedCoverage()
    {
        // At 5000 units every New Vegas lane saturates: transmission 0.24375, alpha 193 of 255 (near miss: 180).
        var (cache, appearance) = FalloutWorld();
        var tile = Assert.IsType<byte[]>(MapWaterLook.Create(BethesdaGame.FalloutNewVegas, Noon)
            .BuildCellTile(TerrainCell(0, 0, static (_, _) => -5000f), cache, null, 66));

        var expected = ZenithWater.FalloutClassic(5000f, appearance, Noon);
        Assert.All(Enumerable.Range(0, 66 * 66), i => AssertPixel(expected, tile, i * 4));
        Assert.Equal(193, tile[3]);
    }

    [Theory]
    [InlineData(33)]
    [InlineData(66)]
    [InlineData(132)]
    [InlineData(264)]
    [InlineData(528)]
    [InlineData(1056)]
    public void ACellWhollyAboveTheWaterHasNoTile_AtEveryTier(int pixelsPerCell)
    {
        // The catalog drops the cell's water: its lowest height is not below 0 (EngineCellWater).
        var (cache, _) = FalloutWorld();
        var look = MapWaterLook.Create(BethesdaGame.FalloutNewVegas, Noon);

        Assert.Null(look.BuildCellTile(TerrainCell(0, 0, static (_, _) => 80f), cache, null, pixelsPerCell));
        Assert.Null(look.BuildCellTile(TerrainCell(0, 0, static (_, _) => 0f), cache, null, pixelsPerCell));
    }

    [Fact]
    public void LandJustAboveTheWaterIsDry_NoShoreBand()
    {
        // The west half is flat at +4, the east half at -200, so the cell keeps its water. Every pixel over the +4
        // ground is dry (near miss: the old band gave it (0 - 4 + 8) / 16 of 180, alpha 45).
        var (cache, _) = FalloutWorld();
        var cell = TerrainCell(0, 0, static (x, _) => x <= 15 ? 4f : -200f);
        var tile = Assert.IsType<byte[]>(MapWaterLook.Create(BethesdaGame.FalloutNewVegas, Noon)
            .BuildCellTile(cell, cache, null, 132));

        for (var py = 0; py < 132; py++)
        {
            for (var px = 0; px < 60; px++) // pixel centres west of x = 1920, the last +4 vertex column
            {
                Assert.Equal(0, tile[(py * 132 + px) * 4 + 3]);
            }

            Assert.NotEqual(0, tile[(py * 132 + 131) * 4 + 3]);
        }
    }

    [Fact]
    public void WaterWhoseWatrResolvesNoColourIsNotDrawn_NeverANavyStandIn()
    {
        // No WATR loaded (not even New Vegas's DefaultWater 0x18): W5's (30, 55, 120) is gone.
        var (cache, _) = FalloutWorld(withWater: false);
        var look = MapWaterLook.Create(BethesdaGame.FalloutNewVegas, Noon);

        Assert.Null(look.NotDrawnReason);
        Assert.Null(look.BuildCellTile(TerrainCell(0, 0, static (_, _) => -500f), cache, null, Grid));
    }

    [Theory]
    [InlineData(BethesdaGame.Fallout4)]
    [InlineData(BethesdaGame.Fallout76)]
    [InlineData(BethesdaGame.Starfield)]
    public void UnreadGamesDrawNoWater_AndSayWhy(BethesdaGame game)
    {
        // Owner decision 3: no water until it is read from the executable; the reason is what the map shows.
        var (cache, _) = FalloutWorld();
        var look = MapWaterLook.Create(game, Noon);

        Assert.Equal(ZenithWater.NotReadReason(game), look.NotDrawnReason);
        Assert.Null(look.BuildCellTile(TerrainCell(0, 0, static (_, _) => -500f), cache, null, Grid));
        Assert.Null(look.BuildOpenSeaTile(0, 0, Grid));
    }

    [Fact]
    public void MorrowindWithoutItsSeaFrameSaysSo_AndDrawsNothing()
    {
        var look = MapWaterLook.Create(BethesdaGame.Morrowind, Noon, null, "Morrowind sea not drawn: no frame.");

        Assert.Equal("Morrowind sea not drawn: no frame.", look.NotDrawnReason);
        Assert.Null(look.MorrowindSea);
        Assert.Null(look.BuildOpenSeaTile(3, -2, Grid));
    }

    [Fact]
    public void ACellHiddenWholeWithNoHeightsIsOpenWater_AnyOtherHeightlessCellHasNone()
    {
        // The catalog keeps a heightless cell's water by the world's default land height (-2048 < 0); hidden whole, it
        // is open water (infinite depth) over the whole tile. Not hidden, a cell without land shows no water (SA-11).
        var (cache, appearance) = FalloutWorld();
        var look = MapWaterLook.Create(BethesdaGame.FalloutNewVegas, Noon);
        var hidden = new CellRecord
        {
            FormId = 0x501, WorldspaceFormId = WorldFormId, GridX = 1, GridY = 0, CellWorldSize = 4096f,
            HiddenLandQuadrants = LandQuadrants.All
        };
        var shown = hidden with { FormId = 0x502, GridX = 2 };
        shown.HiddenLandQuadrants = 0;

        var tile = Assert.IsType<byte[]>(look.BuildCellTile(hidden, cache, null, Grid));
        var open = ZenithWater.FalloutClassic(float.PositiveInfinity, appearance, Noon);
        Assert.All(Enumerable.Range(0, Grid * Grid), i => AssertPixel(open, tile, i * 4));
        Assert.Null(look.BuildCellTile(shown, cache, null, Grid));
    }

    [Fact]
    public void TheUnlitLookHasNoSkyAndALightStraightOverhead()
    {
        // Lighting off (the diagnostic) or no weather: the reflection is the WATR's own colour and the body takes the
        // key light from +Z, never a zero direction.
        Assert.Equal(Vector3.UnitZ, MapWaterLook.UnlitSky.SunToLight);
        Assert.False(MapWaterLook.UnlitSky.SkyEnabled);
        Assert.False(MapWaterLook.UnlitSky.Lit);
    }

    [Fact]
    public void WriteTile_IsPremultipliedColourWithOneMinusTransmissionAlpha()
    {
        var field = new[]
        {
            TopDownWaterPixel.Dry,
            new TopDownWaterPixel(1f, new ZenithWaterPixel(new Vector3(0.2f, 0.4f, 0.6f), new Vector3(0.25f))),
            new TopDownWaterPixel(0.5f, new ZenithWaterPixel(new Vector3(2f, 0f, 0f), new Vector3(0.5f)))
        };
        var rgba = new byte[field.Length * 4];

        Assert.True(MapWaterLook.WriteTile(field, rgba));

        Assert.Equal(new byte[] { 0, 0, 0, 0 }, rgba[..4]);
        Assert.Equal(new byte[] { 51, 102, 153, 191 }, rgba[4..8]);
        Assert.Equal(new byte[] { 255, 0, 0, 128 }, rgba[8..12]); // a specular above 1 saturates the byte
        Assert.False(MapWaterLook.WriteTile([TopDownWaterPixel.Dry], new byte[4]));
    }

    [Fact]
    public void CompositeOver_IsSourceOverOfPremultipliedBytes()
    {
        byte[] ground = [200, 100, 50, 255, 10, 20, 30, 255];
        byte[] water = [51, 102, 153, 191, 0, 0, 0, 0];

        MapWaterLook.CompositeOver(water, ground);

        // water + ground x (255 - 191) / 255, rounded; a transparent water pixel leaves the ground as it was.
        Assert.Equal(new byte[] { 101, 127, 166, 255, 10, 20, 30, 255 }, ground);
    }

    internal static (WorldRenderCache Cache, WaterAppearance Water) FalloutWorld(bool withWater = true)
    {
        var world = new WorldspaceRecord { FormId = WorldFormId, DefaultWaterHeight = 0f, WaterFormId = WaterFormId };
        var record = new WaterRecord
        {
            FormId = WaterFormId, Opacity = 75, NoiseTexture = @"water\ripples.dds", VisualProperties = new Dictionary<string, object?>
            {
                ["ShallowColor"] = 0x996633u, ["DeepColor"] = 0x663300u, ["ReflectionColor"] = 0x666666u
            }
        };
        var waters = withWater
            ? new Dictionary<uint, WaterRecord> { [WaterFormId] = record }
            : new Dictionary<uint, WaterRecord>();
        var cache = new WorldRenderCache
        {
            WaterCatalog = WorldWaterCatalog.Create([world], BethesdaGame.FalloutNewVegas),
            WaterRecords = waters,
            Game = BethesdaGame.FalloutNewVegas
        };
        return (cache, Assert.IsType<WaterAppearance>(WaterAppearance.FromWaterRecord(record)));
    }

    internal static CellRecord TerrainCell(int gridX, int gridY, Func<int, int, float> height)
    {
        var heights = new float[Grid, Grid];
        for (var y = 0; y < Grid; y++)
        {
            for (var x = 0; x < Grid; x++)
            {
                heights[y, x] = height(x, y);
            }
        }

        return new CellRecord
        {
            FormId = (uint)(0x400 + gridX), WorldspaceFormId = WorldFormId, GridX = gridX, GridY = gridY,
            CellWorldSize = 4096f,
            Heightmap = new LandHeightmap { HeightDeltas = new sbyte[Grid * Grid], ExactHeights = heights }
        };
    }

    // One byte of tolerance: the test's float depth and the drawn triangle's interpolation may round apart.
    internal static void AssertPixel(ZenithWaterPixel expected, byte[] tile, int offset)
    {
        var alpha = 1f - expected.GroundTransmission.X;
        Assert.InRange(tile[offset], ToByte(expected.Premultiplied.X) - 1, ToByte(expected.Premultiplied.X) + 1);
        Assert.InRange(tile[offset + 1], ToByte(expected.Premultiplied.Y) - 1, ToByte(expected.Premultiplied.Y) + 1);
        Assert.InRange(tile[offset + 2], ToByte(expected.Premultiplied.Z) - 1, ToByte(expected.Premultiplied.Z) + 1);
        Assert.InRange(tile[offset + 3], ToByte(alpha) - 1, ToByte(alpha) + 1);
    }

    private static int ToByte(float value)
    {
        return (int)Math.Clamp(MathF.Round(value * 255f), 0f, 255f);
    }
}
