using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

/// <summary>
///     The 2D Terrain textures layer's per-sample rules: samples at pixel centres on the triangle the game draws, the
///     layer weights of that triangle's three vertices from a table at the drawn grid, k x k anti-aliasing below one
///     pixel per vertex interval, texture repeats per cell as the 3D view tiles them, vertex colour and light on the
///     same triangle, and unresolved textures left transparent (no stand-in colour).
/// </summary>
public sealed class DrawnGroundSamplingTests
{
    [Theory]
    [InlineData(33, 33, 1)] // one pixel per vertex interval and more: one sample
    [InlineData(33, 1056, 1)]
    [InlineData(33, 16, 2)]
    [InlineData(33, 8, 4)] // the aggregate's coarsest tier: every vertex interval sampled
    [InlineData(65, 33, 2)] // Morrowind at the 33 tier: no longer decimated to 256 units
    [InlineData(65, 66, 1)]
    [InlineData(129, 33, 4)] // Fallout 76 / Starfield at the 33 tier
    [InlineData(129, 132, 1)]
    [InlineData(129, 8, 4)] // capped: 16 a pixel
    public void SamplesPerSideFollowTheDrawnGridUpToTheCap(int edge, int pixelsPerCell, int expected)
    {
        Assert.Equal(expected, DrawnGroundSampling.SamplesPerSide(edge, pixelsPerCell));
    }

    [Theory]
    [InlineData(BethesdaGame.Oblivion, 256f, 32, 223)]
    [InlineData(BethesdaGame.Fallout3, 256f, 32, 223)]
    [InlineData(BethesdaGame.FalloutNewVegas, 256f, 32, 223)]
    [InlineData(BethesdaGame.Skyrim, 4096f / 24f, 48, 207)]
    [InlineData(BethesdaGame.Fallout4, 4096f / 12f, 24, 231)]
    public void CapturedCellPeriodReachesBothPixelCoordinates(
        BethesdaGame game, float period, byte expectedU, byte expectedV)
    {
        var surface = FlatSurface(game);
        Assert.Equal(period, surface.UnitsPerTextureRepeat);
        Assert.True(surface.TryGetHeights(out var heights));

        // The top-left pixel centre is (+32, -32) modulo the repeat, including a negative cell origin.
        var pixels = new byte[64 * 64 * 4];
        var texture = new UvAlbedo();
        DrawnGroundSampling.Fill(pixels, 64, surface, heights, -4096f, -4096f, false, null, ref texture, null);
        Assert.Equal(expectedU, pixels[0]);
        Assert.Equal(expectedV, pixels[1]);
        Assert.Equal((byte)255, pixels[3]);
    }

    [Fact]
    public void OtherCellSizesKeepTheirOwnPeriods()
    {
        Assert.Equal(512f, 8192f / TerrainTextureTiling.RepeatsPerCell(BethesdaGame.Morrowind));
        Assert.Equal(12.5f, 100f / TerrainTextureTiling.RepeatsPerCell(BethesdaGame.Starfield));
        Assert.Equal(8f, TerrainTextureTiling.RepeatsPerCell(BethesdaGame.Unknown));
    }

    [Fact]
    public void TileFractionsWrapNegativeCoordinates()
    {
        Assert.Equal(88f / 512f, DrawnGroundSampling.TileFraction(600f, 512f), 6);
        Assert.Equal(412f / 512f, DrawnGroundSampling.TileFraction(-100f, 512f), 6);
        Assert.Equal(0f, DrawnGroundSampling.TileFraction(1024f, 512f));
        Assert.Equal(0f, DrawnGroundSampling.TileFraction(0f, 512f));
    }

    [Fact]
    public void SamplesSitAtPixelCentresRowZeroNorth()
    {
        // Near miss: the old px * cell / (ppc - 1), which put the samples on the vertices and misregistered the tile by
        // up to half a pixel.
        Assert.Equal(512f, DrawnGroundSampling.SampleX(0, 0, 1, 1024f));
        Assert.Equal(3584f, DrawnGroundSampling.SampleY(0, 0, 1, 1024f, 4096f));
        Assert.Equal(256f, DrawnGroundSampling.SampleX(0, 0, 2, 1024f));
        Assert.Equal(1792f, DrawnGroundSampling.SampleX(1, 1, 2, 1024f));
        Assert.Equal(256f, DrawnGroundSampling.SampleY(3, 1, 2, 1024f, 4096f));
    }

    [Fact]
    public void LayerWeightsComeFromTheDrawnTrianglesThreeVertices()
    {
        // Each table vertex carries its own FormID. Even square (2, 2) splits south-west to north-east: (0.25, 0.75)
        // inside it lies on (00, 01, 11) with weights (0.25, 0.5, 0.25); odd square (3, 2) splits the other way:
        // (0.25, 0.5) lies on (00, 10, 01) with (0.25, 0.25, 0.5). The table counts rows from the north edge
        // (row 32 - r). Near misses: the four-corner bilinear blend, south-origin table rows, the fixed diagonal.
        var surface = FlatSurface(BethesdaGame.Skyrim);
        var table = new CellLayerWeightTable(33);
        for (var vy = 0; vy < 33; vy++)
        {
            for (var vx = 0; vx < 33; vx++)
            {
                table.At(vx, vy).Add(Id(vx, vy), 1f);
            }
        }

        AssertWeights(table, surface, 2.25f * 128f, 2.75f * 128f,
            new Dictionary<uint, float> { [Id(2, 30)] = 0.25f, [Id(2, 29)] = 0.5f, [Id(3, 29)] = 0.25f });
        AssertWeights(table, surface, 3.25f * 128f, 2.5f * 128f,
            new Dictionary<uint, float> { [Id(3, 30)] = 0.25f, [Id(4, 30)] = 0.25f, [Id(3, 29)] = 0.5f });
        Assert.Throws<ArgumentException>(() => DrawnGroundSampling.AccumulateLayerWeights(
            new CellLayerWeightTable(65), surface, 0, 1, 2, 1f, 0f, 0f, new LayerWeight[16]));
    }

    [Fact]
    public void OneSampleIsAlbedoTimesVertexColourTimesTheLight()
    {
        var colors = new byte[33 * 33 * 3];
        for (var i = 0; i < colors.Length; i += 3)
        {
            colors[i] = 255;
            colors[i + 1] = 51;
            colors[i + 2] = 0;
        }

        var surface = FlatSurface(BethesdaGame.FalloutNewVegas, new LandVisualData { VertexColors = colors });
        Assert.True(surface.TryGetHeights(out var heights));
        var albedo = new Vector3(0.5f, 1f, 1f);

        Assert.True(DrawnGroundSampling.TryShade(albedo, surface, heights, 300f, 300f, true, null, out var unlit));
        AssertClose(new Vector3(0.5f, 0.2f, 0f), unlit);
        Assert.True(DrawnGroundSampling.TryShade(albedo, surface, heights, 300f, 300f, false, null, out var raw));
        AssertClose(albedo, raw);
        Assert.True(DrawnGroundSampling.TryShade(albedo, surface, heights, 300f, 300f, true,
            MapGroundLight.FlatDiagnostic, out var flat));
        AssertClose(new Vector3(0.5f, 0.2f, 0f) * (0.4f + 0.6f / MathF.Sqrt(1.5f)), flat);

        // A game light above 1 is clamped only for the 8-bit tile, after the multiply.
        var bright = MapGroundLight.FromAtmosphere(AtmosphereState.Resolve(12f, game: BethesdaGame.FalloutNewVegas) with
        {
            SunWorldDirection = Vector3.UnitZ, SunColor = new Vector3(3f), AmbientColor = Vector3.Zero,
            DirectionalAmbient = null
        }, BethesdaGame.FalloutNewVegas, 12f);
        Assert.True(DrawnGroundSampling.TryShade(albedo, surface, heights, 300f, 300f, true, bright, out var lit));
        AssertClose(new Vector3(1f, 0.6f, 0f), lit);
    }

    [Fact]
    public void UnresolvedSamplesAreLeftTransparentAndReported()
    {
        // The west half has no texture: those pixels stay transparent (no beige stand-in, T3) and the FormID is
        // reported; the east half is drawn opaque. 2 pixels a cell on the 33 grid take 4 x 4 samples each.
        var surface = FlatSurface(BethesdaGame.Skyrim);
        Assert.True(surface.TryGetHeights(out var heights));
        var rgba = new byte[2 * 2 * 4];
        var reported = new List<uint>();
        var albedo = new WestHalfMissing(2048f);

        DrawnGroundSampling.Fill(rgba, 2, surface, heights, 0f, 0f, false, null, ref albedo, reported.Add);

        Assert.Equal(new byte[] { 0, 0, 0, 0 }, rgba[..4]);
        Assert.Equal(new byte[] { 128, 128, 128, 255 }, rgba[4..8]);
        Assert.Equal(new byte[] { 0, 0, 0, 0 }, rgba[8..12]);
        Assert.Equal(new byte[] { 128, 128, 128, 255 }, rgba[12..16]);
        Assert.Equal(32, reported.Count);
        Assert.All(reported, formId => Assert.Equal(7u, formId));
    }

    private static uint Id(int vx, int vy)
    {
        return (uint)(1000 + vy * 33 + vx);
    }

    private static void AssertWeights(CellLayerWeightTable table, DrawnTerrainSurface surface, float x, float y,
        Dictionary<uint, float> expected)
    {
        Assert.True(surface.TryLocate(x, y, out var i0, out var i1, out var i2, out var b0, out var b1, out var b2));
        var combined = new LayerWeight[16];
        var count = DrawnGroundSampling.AccumulateLayerWeights(table, surface, i0, i1, i2, b0, b1, b2, combined);

        Assert.Equal(expected.Count, count);
        for (var i = 0; i < count; i++)
        {
            Assert.True(expected.TryGetValue(combined[i].FormId, out var weight),
                $"unexpected FormID {combined[i].FormId}");
            Assert.Equal(weight, combined[i].Weight, 5);
        }
    }

    private static DrawnTerrainSurface FlatSurface(BethesdaGame game, LandVisualData? visual = null)
    {
        var cell = new CellRecord
        {
            FormId = 0x13,
            GridX = 0,
            GridY = 0,
            CellWorldSize = 4096f,
            Heightmap = new LandHeightmap { HeightDeltas = [], ExactHeights = new float[33, 33] },
            LandVisualData = visual
        };
        var surface = DrawnTerrainSurface.Create(cell, DecodedTerrainCell.Decode(cell), game, 4096f);
        Assert.NotNull(surface);
        return surface;
    }

    private static void AssertClose(Vector3 expected, Vector3 actual)
    {
        Assert.True(Vector3.Distance(expected, actual) <= 1e-5f, $"expected {expected}, got {actual}");
    }

    private readonly struct UvAlbedo : IDrawnGroundAlbedo
    {
        public bool TryAlbedo(float localX, float localY, float tileU, float tileV, int mipLevel, out Vector3 albedo,
            out uint? unresolvedFormId)
        {
            albedo = new Vector3(tileU, tileV, 0f);
            unresolvedFormId = null;
            return true;
        }
    }

    private readonly struct WestHalfMissing : IDrawnGroundAlbedo
    {
        private readonly float _east;

        internal WestHalfMissing(float east)
        {
            _east = east;
        }

        public bool TryAlbedo(float localX, float localY, float tileU, float tileV, int mipLevel, out Vector3 albedo,
            out uint? unresolvedFormId)
        {
            albedo = new Vector3(0.5f);
            unresolvedFormId = localX < _east ? 7u : null;
            return localX >= _east;
        }
    }
}
