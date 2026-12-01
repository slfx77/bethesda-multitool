using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Terrain;

/// <summary>
///     Morrowind.exe's land-texture blend (0x4cd460 per square, 0x4cbf10 at cell borders; morrowind-engine.md, "Morrowind
///     land texture blending"). The expected alpha grids are the ones the reading of 0x4cd460's assembly states for each
///     neighbourhood, written top row first (row 4, the north edge) with the west edge on the left, as the reading
///     prints them. The implementation was written from the reading's branch list, not from these grids.
/// </summary>
public sealed class MorrowindLandTexturingTests
{
    private const uint S = 0x0F000101u;
    private const uint X = 0x0F000202u;
    private const uint Y = 0x0F000303u;

    public static TheoryData<string, uint, uint, uint, uint, string> Neighbourhoods => new()
    {
        { "only N differs", X, S, S, X, "0 127 255 255 255 / 0 0 127 127 127 / 0 0 0 0 0 / 0 0 0 0 0 / 0 0 0 0 0" },
        { "N = NW, W = S", X, S, X, X, "255 255 255 255 255 / 127 127 127 127 127 / 0 0 0 0 0 / 0 0 0 0 0 / 0 0 0 0 0" },
        { "N = W = NW", X, X, X, X, "255 255 255 255 255 / 255 127 127 127 127 / 255 127 0 0 0 / 255 127 0 0 0 / 255 127 0 0 0" },
        { "only W differs", S, X, S, X, "0 0 0 0 0 / 127 0 0 0 0 / 255 127 0 0 0 / 255 127 0 0 0 / 255 127 0 0 0" },
        { "W = NW, N = S", S, X, X, X, "255 127 0 0 0 / 255 127 0 0 0 / 255 127 0 0 0 / 255 127 0 0 0 / 255 127 0 0 0" },
        { "N = W, NW = S", X, X, S, X, "0 127 255 255 255 / 127 127 127 127 127 / 255 127 0 0 0 / 255 127 0 0 0 / 255 127 0 0 0" },
        { "only NW differs", S, S, X, X, "255 127 0 0 0 / 127 0 0 0 0 / 0 0 0 0 0 / 0 0 0 0 0 / 0 0 0 0 0" },
        { "all default (case A)", 0, 0, 0, 0, "255 255 255 255 255 / 255 255 127 127 127 / 255 127 0 0 0 / 255 127 0 0 0 / 255 127 0 0 0" },
        // N and W differ from S and from each other: only N is blended and the west edge stays hard (step 2c).
        { "N, W differ, NW = S", X, Y, S, X, "0 127 255 255 255 / 0 0 127 127 127 / 0 0 0 0 0 / 0 0 0 0 0 / 0 0 0 0 0" },
        { "N, W differ, NW = N", X, Y, X, X, "255 255 255 255 255 / 127 127 127 127 127 / 0 0 0 0 0 / 0 0 0 0 0 / 0 0 0 0 0" }
    };

    [Theory]
    [MemberData(nameof(Neighbourhoods))]
    public void BlendSquare_WritesTheEngineAlphaGrid(string name, uint n, uint w, uint nw, uint partner, string grid)
    {
        // Near miss: the bilinear table OpenMW interpolates, which gives the corner vertex v16 a quarter weight (63)
        // where the engine writes 0 or 127, and blends both N and W where the engine keeps one partner.
        Span<byte> alpha = stackalloc byte[MorrowindLandTexturing.VerticesPerSquare];
        MorrowindLandTexturing.BlendSquare(S, n, w, nw, alpha, out var hasPartner, out var actualPartner);

        Assert.True(hasPartner, name);
        Assert.Equal(partner, actualPartner);
        Assert.Equal(grid, Format(alpha));
    }

    [Fact]
    public void BlendSquare_SameTexturesAllRoundIsBaseOnly()
    {
        Span<byte> alpha = stackalloc byte[MorrowindLandTexturing.VerticesPerSquare];
        MorrowindLandTexturing.BlendSquare(S, S, S, S, alpha, out var hasPartner, out _);
        Assert.False(hasPartner);
        Assert.Equal(-1, alpha.IndexOfAnyExcept((byte)0));

        // A default square among default neighbours gets no property at all: it draws the default.
        MorrowindLandTexturing.BlendSquare(0, 0, 0, 0, alpha, out hasPartner, out _);
        Assert.False(hasPartner);
    }

    [Fact]
    public void BlendSquare_ADefaultSquareTakesItsNeighbourAsPartner()
    {
        Span<byte> alpha = stackalloc byte[MorrowindLandTexturing.VerticesPerSquare];
        MorrowindLandTexturing.BlendSquare(0, X, 0, 0, alpha, out var hasPartner, out var partner);
        Assert.True(hasPartner);
        Assert.Equal(X, partner);
    }

    [Fact]
    public void Build_SamplesNorthWestAndTheDiagonalAcrossTheCellBorder()
    {
        // The north row reads the north cell's row 0, the west column the west cell's column 15, and the north-west
        // corner square the diagonal cell. Near miss: BMT's former table, which read the east, north and north-east
        // neighbours.
        var own = Filled(S);
        var texturing = MorrowindLandTexturing.Build(own, west: Filled(Y), north: Filled(X), northWest: Filled(S),
            northLandExists: true, westLandExists: true);

        // (5, 15): N = X (north row 0), W = S, NW = X (north row 0) -> "N = NW, W = S".
        AssertSquare(texturing, 5, 15, X,
            "255 255 255 255 255 / 127 127 127 127 127 / 0 0 0 0 0 / 0 0 0 0 0 / 0 0 0 0 0");
        // (0, 7): N = S, W = Y (west column 15), NW = Y -> "W = NW, N = S".
        AssertSquare(texturing, 0, 7, Y,
            "255 127 0 0 0 / 255 127 0 0 0 / 255 127 0 0 0 / 255 127 0 0 0 / 255 127 0 0 0");
        // (0, 15): N = X, W = Y, NW = S (the diagonal cell) -> only N blended, the west edge hard.
        AssertSquare(texturing, 0, 15, X,
            "0 127 255 255 255 / 0 0 127 127 127 / 0 0 0 0 0 / 0 0 0 0 0 / 0 0 0 0 0");
        // Never toward the east or south: an interior square among its own texture is base only.
        Assert.False(texturing.TryGetPartner(7 * 16 + 7, out _));
        Assert.Equal(S, texturing.BaseOf(7 * 16 + 7));
    }

    [Fact]
    public void Build_TheNorthWestCornerKeepsTheFirstPassWhenTheNorthIsDefault()
    {
        // 0x4cbf10 re-blends the corner only from the north pass when a north land exists, and only when its N or NW
        // sample is not the default: otherwise the first pass stands, which had no west sample either (case A).
        var withNorthLand = MorrowindLandTexturing.Build(Filled(S), west: Filled(Y), north: Filled(0),
            northWest: null, northLandExists: true, westLandExists: true);
        AssertSquare(withNorthLand, 0, 15, 0,
            "255 255 255 255 255 / 255 255 127 127 127 / 255 127 0 0 0 / 255 127 0 0 0 / 255 127 0 0 0");

        // Without a north land the west pass re-blends the corner with its real west sample. Near miss: applying the
        // first-pass rule whatever the north land.
        var withoutNorthLand = MorrowindLandTexturing.Build(Filled(S), west: Filled(Y), north: null,
            northWest: null, northLandExists: false, westLandExists: true);
        AssertSquare(withoutNorthLand, 0, 15, 0,
            "255 255 255 255 255 / 127 127 127 127 127 / 0 0 0 0 0 / 0 0 0 0 0 / 0 0 0 0 0");

        // The next square down the west column is re-blended by the west pass in both cases.
        AssertSquare(withNorthLand, 0, 14, Y,
            "255 127 0 0 0 / 255 127 0 0 0 / 255 127 0 0 0 / 255 127 0 0 0 / 255 127 0 0 0");
    }

    [Fact]
    public void Build_TheCornerReadsTheDiagonalLandOnlyWithBothItsNeighbours()
    {
        // 0x48e150 hands the blend the north-west land only when the north and west lands both exist; otherwise the
        // corner's north-west point is looked up in the north or west land, falls outside it and reads as the default.
        // Near miss: always reading the diagonal cell's (15, 0) square.
        var withBoth = MorrowindLandTexturing.Build(Filled(S), west: Filled(S), north: Filled(S), northWest: Filled(X),
            northLandExists: true, westLandExists: true);
        AssertSquare(withBoth, 0, 15, X,
            "255 127 0 0 0 / 127 0 0 0 0 / 0 0 0 0 0 / 0 0 0 0 0 / 0 0 0 0 0");

        // The west cell has no LAND: N = S, W = 0 and NW = 0 (not X) -> "W = NW, N = S", toward the default. Reading
        // the diagonal's X would give the "only W differs" grid (0 0 0 0 0 / 127 0 0 0 0 / ...).
        var withoutWest = MorrowindLandTexturing.Build(Filled(S), west: null, north: Filled(S), northWest: Filled(X),
            northLandExists: true, westLandExists: false);
        AssertSquare(withoutWest, 0, 15, 0,
            "255 127 0 0 0 / 255 127 0 0 0 / 255 127 0 0 0 / 255 127 0 0 0 / 255 127 0 0 0");
    }

    [Fact]
    public void Build_ALandWithoutTheTextureFlagRunsNoTexturePass()
    {
        // Without LAND DATA's texture flag the TES3 parser leaves the grid null and the engine runs neither pass
        // (0x4cc4d9, 0x4cbf10): no square blends, not even toward a textured neighbour. With the flag and no VTEX the
        // grid is all default and the passes still run. Near miss: treating both alike.
        Assert.False(MorrowindLandTexturing.Build(null, null, Filled(X), null, northLandExists: true,
            westLandExists: false).HasAuthoredTexture);
        var flaggedWithoutVtex = MorrowindLandTexturing.Build(new uint[MorrowindLandTexturing.SquareCount], null,
            Filled(X), null, northLandExists: true, westLandExists: false);
        Assert.True(flaggedWithoutVtex.HasAuthoredTexture);
        Assert.Equal(0u, flaggedWithoutVtex.BaseOf(15 * 16 + 5));
        Assert.True(flaggedWithoutVtex.TryGetPartner(15 * 16 + 5, out var partner));
        Assert.Equal(X, partner);
        Assert.False(MorrowindLandTexturing.Build(null, null, null, null, northLandExists: false,
            westLandExists: false).HasAuthoredTexture);
    }

    [Fact]
    public void Build_FromCellsCountsAnUntexturedLandAsALand()
    {
        // A north neighbour with colours but no texture flag still exists for the corner rule: its N and NW read as the
        // default, so the corner keeps its first pass (case A) although the west neighbour is textured.
        var origin = new CellRecord
        {
            GridX = 0, GridY = 0, LandVisualData = new LandVisualData { VtexTextureFormIds = Filled(S) }
        };
        var cells = new Dictionary<(int gx, int gy), CellRecord>
        {
            [(0, 0)] = origin,
            [(-1, 0)] = new()
            {
                GridX = -1, GridY = 0, LandVisualData = new LandVisualData { VtexTextureFormIds = Filled(Y) }
            },
            [(0, 1)] = new()
            {
                GridX = 0, GridY = 1, LandVisualData = new LandVisualData { VertexColors = new byte[65 * 65 * 3] }
            }
        };
        var texturing = MorrowindLandTexturing.Build((0, 0), origin, cells);
        AssertSquare(texturing, 0, 15, 0,
            "255 255 255 255 255 / 255 255 127 127 127 / 255 127 0 0 0 / 255 127 0 0 0 / 255 127 0 0 0");
        // One square down, the west pass blends toward the west texture.
        AssertSquare(texturing, 0, 14, Y,
            "255 127 0 0 0 / 255 127 0 0 0 / 255 127 0 0 0 / 255 127 0 0 0 / 255 127 0 0 0");
    }

    [Fact]
    public void SampleAlpha_IsTheVertexAlphaAtEveryVertex()
    {
        var texturing = OnlyNorthDiffers(out var square);
        var alphas = texturing.AlphasOf(square);
        for (var r = 0; r <= 4; r++)
        {
            for (var c = 0; c <= 4; c++)
            {
                Assert.Equal(alphas[r * 5 + c] / 255f, texturing.SampleAlpha(square, c, r), 6);
            }
        }
    }

    [Fact]
    public void SampleAlpha_FollowsTheDiagonalTheEngineDraws()
    {
        // Quad (column 0, row 3) of an "only N differs" square has corner alphas 0 (v15), 0 (v16), 0 (v20) and 127
        // (v21). Its column + row is odd, so the engine splits it south-east to north-west: the centre lies on that
        // diagonal and takes 0. Near miss: the south-west to north-east split, which gives the centre 63.5.
        var texturing = OnlyNorthDiffers(out var square);
        Assert.Equal(0f, texturing.SampleAlpha(square, 0.5f, 3.5f), 6);
        Assert.Equal((127f - 0.8f * 127f) / 255f, texturing.SampleAlpha(square, 0.6f, 3.6f), 5);

        // Quad (1, 3) is even: south-west to north-east, through v16 (0) and v22 (255).
        Assert.Equal(127.5f / 255f, texturing.SampleAlpha(square, 1.5f, 3.5f), 5);
    }

    private static MorrowindLandTexturing OnlyNorthDiffers(out int square)
    {
        var own = Filled(S);
        own[6 * 16 + 5] = X; // north of square (5, 5)
        square = 5 * 16 + 5;
        return MorrowindLandTexturing.Build(own, null, null, null, northLandExists: false, westLandExists: false);
    }

    private static void AssertSquare(MorrowindLandTexturing texturing, int sx, int sy, uint partner, string grid)
    {
        var square = sy * 16 + sx;
        Assert.True(texturing.TryGetPartner(square, out var actual));
        Assert.Equal(partner, actual);
        Assert.Equal(grid, Format(texturing.AlphasOf(square)));
    }

    private static uint[] Filled(uint value)
    {
        var grid = new uint[MorrowindLandTexturing.SquareCount];
        Array.Fill(grid, value);
        return grid;
    }

    private static string Format(ReadOnlySpan<byte> alpha)
    {
        var rows = new string[5];
        for (var r = 4; r >= 0; r--)
        {
            rows[4 - r] = string.Join(' ', alpha.Slice(r * 5, 5).ToArray());
        }

        return string.Join(" / ", rows);
    }
}
