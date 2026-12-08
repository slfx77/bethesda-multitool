using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Vegetation;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Vegetation;

/// <summary>
///     Oblivion.exe 1.2.0416's grass placement (OB-GRASS; docs/formats/oblivion-grass-creategrass-20261028.md) on
///     synthetic LAND built in each test. Every expected value is restated from the rule in the comment beside it and
///     was computed with the package's Python mirror of this code (TestOutput/re-wave-20261028/OB-GRASS/package/
///     evidence/test_vectors.py), the same mirror that reproduces the executable's own instance lists on three
///     Tamriel cells; each test names the near miss it rules out.
/// </summary>
public sealed class Tes4GrassPlacementRulesTests
{
    private const uint BaseLtex = 0x00000100;
    private const uint NoGrassLtex = 0x00000101;
    private const uint LayerLtex = 0x00000102;
    private const uint GrassA = 0x00000201;
    private const uint GrassB = 0x00000202;
    private const uint GrassC = 0x00000203;
    private const uint GrassD = 0x00000204;
    private const uint MissingGrass = 0x000002FF;
    private const int FirstCenter = 2 * 17 + 2;
    private const uint OutsideWorld = 0x0000003C;

    private static readonly int[] NeighborOffsets = [-18, -17, -16, -1, 0, 1, 16, 17, 18];

    private static GrassScatterProfile Profile => GrassScatterProfile.ForGame(BethesdaGame.Oblivion);

    [Fact]
    public void CrtRandom_MatchesTheMsvcStream()
    {
        // MSVC rand(): state * 214013 + 2531011, then (state >> 16) & 0x7FFF.
        var one = new Tes4GrassRandom(1);
        Assert.Equal([41, 18467, 6334, 26500], new[] { one.Rand(), one.Rand(), one.Rand(), one.Rand() });
        Assert.Equal(0xE7847115u, one.State);
        Assert.Equal(4, one.Calls);

        var start = new Tes4GrassRandom(Tes4GrassRandom.CellStartState);
        var first = start.Rand();
        Assert.Equal(13289, first);
        // Near miss: the draw without the 0x7FFF mask is 46057.
        Assert.Equal(46057, (int)(start.State >> 16));
        Assert.NotEqual(first, (int)(start.State >> 16));
        Assert.Equal([23359, 19469, 24737], new[] { start.Rand(), start.Rand(), start.Rand() });
        Assert.Equal(0xE0A1FCBCu, start.State);

        start.Srand(7);
        Assert.Equal(7u, start.State);
    }

    [Fact]
    public void SignedUnit_DoublesOneDraw()
    {
        // 0x0047E140: f32((r + r) / 32767 - 1) with r = 13289, the first draw from S0.
        var random = new Tes4GrassRandom(Tes4GrassRandom.CellStartState);
        var value = random.SignedUnit();

        Assert.Equal(-0.188879058f, value);
        Assert.Equal(1, random.Calls);
        // Near miss: two draws added, (13289 + 23359) / 32767 - 1.
        Assert.NotEqual(0.118442334f, value);
        Assert.Equal(0.118442334f, (float)((13289 + 23359) / 32767.0 - 1.0));
    }

    [Fact]
    public void AreaParams_ThresholdAndMeanRule()
    {
        // A full-coverage base texture (weight 1 everywhere). Density 31: nine 0.31f survive the mean test.
        var kept = FirstEvalCell(BaseLayers(), Textures((BaseLtex, new[] { GrassA })), Grasses(Grass(GrassA, density: 31)));
        Assert.All(Assert.Single(kept.Params).Density, value => Assert.Equal(0.31f, value));

        // Density 30: nine 0.3f summed in float are 2.6999998, whose mean is below f32(0.3) = 0.30000001192:
        // the grid is cleared, and the parameter is still present (it counts toward the three and the sixteen).
        // So every GRAS of density 30 or less never grows (39 of Oblivion.esm's 108).
        var thirty = Assert.Single(
            FirstEvalCell(BaseLayers(), Textures((BaseLtex, new[] { GrassA })), Grasses(Grass(GrassA, density: 30))).Params);
        Assert.True(thirty.IsAllZero);
        var accumulated = 0f;
        for (var i = 0; i < 9; i++)
        {
            accumulated = (float)((double)0.3f + accumulated);
        }

        Assert.True(accumulated / 9.0 < 0.3f);

        // Near miss: threshold 0 (BMT before) keeps density 30's grid at 0.3f.
        var threshold0 = Profile with { TexturePercentageThreshold = 0f };
        var land = Land(Cell(0, 0, BaseLayers()), Textures((BaseLtex, new[] { GrassA })));
        var nearMiss = Tes4GrassPlacementRules.BuildAreaParams(
            land, Textures((BaseLtex, new[] { GrassA })), Grasses(Grass(GrassA, density: 30)), threshold0)[0];
        Assert.All(Assert.Single(nearMiss.Params).Density, value => Assert.Equal(0.3f, value));

        // A vertex whose base weight is EXACTLY f32(0.3): a layer opacity 0.7f gives 1 - 0.69999998807907104 =
        // 0.30000001192092896, which is not above the threshold, so that grid value is 0 (strict >; near miss >=).
        var layers = BaseLayers();
        layers.Add(Alpha(0, 0, NoGrassLtex, (FirstCenter + 1, 0.7f)));
        var textures = Textures((BaseLtex, new[] { GrassA }), (NoGrassLtex, Array.Empty<uint>()));
        var exactLand = Land(Cell(0, 0, layers), textures);
        Assert.Equal((double)0.3f, exactLand.BaseRemaining(0, FirstCenter + 1));
        var exact = Assert.Single(
            Tes4GrassPlacementRules.BuildAreaParams(exactLand, textures, Grasses(Grass(GrassA)), Profile)[0].Params);
        Assert.Equal([1f, 1f, 1f, 1f, 1f, 0f, 1f, 1f, 1f], exact.Density);
    }

    [Fact]
    public void AreaParams_LayerGateIsAboveOneTenth()
    {
        // A layer joins only when one of the nine vertices around the center has an opacity above (double)0.1f
        // (the qword at 0x00A2FC80); the base texture names no grass, so the layer is the only source.
        Assert.Empty(LayerOnlyEvalCell(0.1f).Params);
        Assert.Single(LayerOnlyEvalCell(0.1000001f).Params);
        // Near miss: BMT's former 25/255 gate admits 0.1f.
        Assert.True(0.1f > 25f / 255f);
    }

    [Fact]
    public void AreaParams_TakesThreeResolvedGnamsAndCountsZeroGrids()
    {
        // GNAM [A, missing, B, C, D]: the missing one is skipped and not counted, and the `jg` stop on taken > 2
        // takes three. Near miss: a fourth entry (D) or the missing one counted (A, B only).
        var textures = Textures((BaseLtex, new[] { GrassA, MissingGrass, GrassB, GrassC, GrassD }));
        var all = Grasses(Grass(GrassA), Grass(GrassB), Grass(GrassC), Grass(GrassD));
        var cell = FirstEvalCell(BaseLayers(), textures, all);
        Assert.Equal([GrassA, GrassB, GrassC], cell.Params.Select(static p => p.Grass.FormId));

        // A at density 0 is still taken (its grid is zero): near miss, "a cleared parameter does not count", which
        // would take B, C and D.
        var zeroA = Grasses(Grass(GrassA, density: 0), Grass(GrassB), Grass(GrassC), Grass(GrassD));
        var withZero = FirstEvalCell(BaseLayers(), textures, zeroA);
        Assert.Equal([GrassA, GrassB, GrassC], withZero.Params.Select(static p => p.Grass.FormId));
        Assert.True(withZero.Params[0].IsAllZero);
        Assert.False(withZero.Params[1].IsAllZero);
    }

    [Fact]
    public void AreaParams_StopAtSixteen()
    {
        // The base texture and eight layer slots, each texture naming three GRAS: 27 candidates, 16 taken in
        // base-first, slot order. Near miss: a 17th (slot 4's second GRAS).
        var layers = BaseLayers();
        var textures = new Dictionary<uint, LandscapeTextureRecord>
        {
            [BaseLtex] = new() { FormId = BaseLtex, GrassFormIds = [0x300, 0x301, 0x302] }
        };
        var grasses = new Dictionary<uint, GrassRecord>();
        foreach (var id in new uint[] { 0x300, 0x301, 0x302 })
        {
            grasses[id] = Grass(id);
        }

        var everywhere = Enumerable.Range(0, Tes4GrassLand.VerticesPerQuadrant)
            .Select(static vertex => ((int)vertex, 0.5f))
            .ToArray();
        for (var slot = 0; slot < 8; slot++)
        {
            var texture = (uint)(0x400 + slot);
            var ids = new[] { (uint)(0x500 + slot * 4), (uint)(0x501 + slot * 4), (uint)(0x502 + slot * 4) };
            textures[texture] = new LandscapeTextureRecord { FormId = texture, GrassFormIds = [.. ids] };
            foreach (var id in ids)
            {
                grasses[id] = Grass(id);
            }

            layers.Add(Alpha(0, (ushort)slot, texture, everywhere));
        }

        var land = Land(Cell(0, 0, layers), textures);
        var cell = Tes4GrassPlacementRules.BuildAreaParams(land, textures, grasses, Profile)[0];

        Assert.Equal(Tes4GrassPlacementRules.MaxParamsPerEvalCell, cell.Params.Count);
        Assert.Equal([0x300u, 0x301u, 0x302u, 0x500u, 0x501u, 0x502u], cell.Params.Take(6).Select(static p => p.Grass.FormId));
        Assert.Equal(0x510u, cell.Params[15].Grass.FormId);
        Assert.DoesNotContain(cell.Params, static p => p.Grass.FormId == 0x511u);
        // The base weight is 1 - 8 x 0.5 = -3 here: its parameters are zero grids and still count.
        Assert.True(cell.Params[0].IsAllZero);
    }

    [Theory]
    [InlineData(39.4f, 12)] // trunc(512 / 39.4) = trunc(12.99)
    [InlineData(40f, 12)]
    [InlineData(85f, 6)]
    [InlineData(100f, 5)]
    [InlineData(0f, 0)] // 512 / 0 = +inf: the x87 integer indefinite 0x80000000, whose low 16 bits are 0
    [InlineData(-1f, 65024)] // -512 & 0xFFFF
    public void CandidateCount_TruncatesTheQuotient(float positionRange, int expected)
    {
        Assert.Equal(expected, Tes4GrassPlacementRules.CandidateCount(positionRange, 512));
    }

    [Fact]
    public void CreateGrass_CountTruncatesAndCreepsTheDensity()
    {
        // posRange 39.4: count 12 > 6, so every density is divided IN PLACE by f32(6 / 12) = 0.5 (it rises to 1.0)
        // and a second build of the same parameter raises it again (2.0): the engine's density creep.
        var textures = Textures((BaseLtex, new[] { GrassA }));
        var land = Land(Cell(0, 0, BaseLayers()), textures);
        var grass = Grass(GrassA, positionRange: 39.4f);
        var param = new Tes4GrassAreaParam(grass, grass.Data!, Enumerable.Repeat(0.5f, 9).ToArray(), BaseLtex, false);
        var cell = new Tes4GrassEvalCell(0, FirstCenter, [param]);
        var random = new Tes4GrassRandom(Tes4GrassRandom.CellStartState);
        var statistics = default(Tes4GrassBuildStatistics);
        var into = new List<Tes4GrassInstance>();

        Tes4GrassPlacementRules.CreateGrass(land, cell, param, ref random, null, null, Profile, into, ref statistics);
        Assert.All(param.Density, value => Assert.Equal(1f, value));
        Assert.Equal(36, statistics.Candidates);
        Tes4GrassPlacementRules.CreateGrass(land, cell, param, ref random, null, null, Profile, into, ref statistics);
        Assert.All(param.Density, value => Assert.Equal(2f, value));

        // Near miss: a rounded count (13) would scale by f32(6 / 13) and give 1.0833334f.
        Assert.Equal(1.08333337f, (float)(0.5 / (float)(6.0 / 13)));
        Assert.NotEqual(1.08333337f, 1f);

        // posRange 100: count 5, no rescale; posRange 0: count 0, no candidate and no draw.
        var five = Grass(GrassA, positionRange: 100f);
        var untouched = new Tes4GrassAreaParam(five, five.Data!, Enumerable.Repeat(0.5f, 9).ToArray(), BaseLtex, false);
        var fresh = new Tes4GrassRandom(Tes4GrassRandom.CellStartState);
        var counted = default(Tes4GrassBuildStatistics);
        Tes4GrassPlacementRules.CreateGrass(land, new Tes4GrassEvalCell(0, FirstCenter, [untouched]), untouched,
            ref fresh, null, null, Profile, into, ref counted);
        Assert.All(untouched.Density, value => Assert.Equal(0.5f, value));
        Assert.Equal(25, counted.Candidates);
        var none = Grass(GrassA, positionRange: 0f);
        var nothing = new Tes4GrassAreaParam(none, none.Data!, Enumerable.Repeat(0.5f, 9).ToArray(), BaseLtex, false);
        var idle = new Tes4GrassRandom(Tes4GrassRandom.CellStartState);
        var zero = default(Tes4GrassBuildStatistics);
        Assert.Equal(0, Tes4GrassPlacementRules.CreateGrass(land, new Tes4GrassEvalCell(0, FirstCenter, [nothing]),
            nothing, ref idle, null, null, Profile, into, ref zero));
        Assert.Equal(0, zero.Candidates);
        Assert.Equal(0, idle.Calls);
    }

    [Theory]
    [InlineData(6, new[] { 0, 0, 1, 2, 2, 2 })] // g = 0, 0.5, 1, 1.5, 2, 2.5: halves round to even
    [InlineData(5, new[] { 0, 1, 1, 2, 2 })] // g = 0, 0.6, 1.2, 1.8, 2.4
    [InlineData(4, new[] { 0, 1, 2, 2 })] // g = 0, 0.75, 1.5, 2.25
    public void DensityIndex_RoundsToNearestEven(int count, int[] expected)
    {
        var actual = Enumerable.Range(0, count).Select(c => Tes4GrassPlacementRules.DensityIndex(c, count)).ToArray();
        Assert.Equal(expected, actual);
        if (count == 6)
        {
            // Near miss: floor gives 0, 0, 1, 1, 2, 2.
            Assert.NotEqual(new[] { 0, 0, 1, 1, 2, 2 }, actual);
        }
    }

    [Fact]
    public void CandidateDensity_RoundsHalvesToEvenAtCountSix()
    {
        // count 6: step3 = f32(3 / 6) = 0.5, so candidates 1, 3 and 5 sit on the ties g = 0.5, 1.5 and 2.5, and they
        // reach BlendDensity, the rounding CreateGrass takes. On row 0 (c1 = 0, so fy = 0) the blend is
        // f32(dX fx + d(b) (1 - fx)), dX the east neighbor (the cell itself at b = 2) only when fx > 0.01.
        // Round to nearest even gives b = 0, 2, 2: 0.375, 0.1875 and 0.125.
        float[] grid = [0.25f, 0.5f, 0.125f, 0.75f, 0f, 0f, 0f, 0f, 0f];
        int[] candidates = [1, 3, 5];
        var actual = candidates.Select(c => Tes4GrassPlacementRules.CandidateDensity(grid, c, 0, 6)).ToArray();

        Assert.Equal([RowBlend(grid, 0.5f, 0), RowBlend(grid, 1.5f, 2), RowBlend(grid, 2.5f, 2)], actual);
        Assert.Equal([0.375f, 0.1875f, 0.125f], actual);
        // Near miss: round half away from zero gives b = 1, 2, 3 (3 reads past the row, grid slot 3): 0.75, 0.1875,
        // 1.125.
        float[] halfAway = [RowBlend(grid, 0.5f, 1), RowBlend(grid, 1.5f, 2), RowBlend(grid, 2.5f, 3)];
        Assert.Equal([0.75f, 0.1875f, 1.125f], halfAway);
        Assert.NotEqual(halfAway, actual);
        // Near miss: floor gives b = 0, 1, 2: 0.375, 0.3125, 0.125.
        float[] floor = [RowBlend(grid, 0.5f, 0), RowBlend(grid, 1.5f, 1), RowBlend(grid, 2.5f, 2)];
        Assert.Equal([0.375f, 0.3125f, 0.125f], floor);
        Assert.NotEqual(floor, actual);
    }

    [Fact]
    public void CreateGrass_OneSidedBlendUsesNegativeFractions()
    {
        // count 5, candidate (1, 0): g = f32(1 x f32(3 / 5)) = 0.6f, index RNE 1, fx = f32(0.6f - 1) = -0.39999998f
        // (not above 0.01, so no neighbor), fy = 0: density = f32(d1 x (1 - fx)) with 1 - fx = 1.39999998 in
        // double.
        float[] grid = [0.1f, 0.2f, 0.3f, 0.4f, 0.5f, 0.6f, 0.7f, 0.8f, 0.9f];
        var step3 = (float)(3.0 / 5);
        var gx = (float)(1 * (double)step3);
        var fx = (float)((double)gx - 1);
        var expected = (float)(grid[1] * (1.0 - fx));

        var density = Tes4GrassPlacementRules.CandidateDensity(grid, 1, 0, 5);

        Assert.Equal(expected, density);
        Assert.Equal(0.280000001f, density);
        // Near miss: a symmetric bilinear at 0.6 between d0 and d1.
        Assert.NotEqual((float)(grid[0] * 0.4 + grid[1] * 0.6), density);
        // The chance the engine forms from it: trunc(density x 32768).
        Assert.Equal(9175, (int)(density * 32768.0));
    }

    [Fact]
    public void CreateGrass_FloorsXyBeforeTheQuery()
    {
        // Cell (-1, -1), full coverage, density 100, posRange 512 (count 1: every candidate accepted). The first
        // candidate's jittered x is -4096 + 0.42576 x 512 = -3878.0098: floored to -3879 (packed x -3878.5, the flat
        // normal packing 0.5). Near miss: truncation gives -3878 (packed -3877.5).
        var result = Run(Cell(-1, -1, BaseLayers()), Textures((BaseLtex, new[] { GrassA })), Grasses(Grass(GrassA)));

        Assert.Equal(61, result.Instances.Count);
        var first = result.Instances[0];
        Assert.Equal(new Vector3(-3878.5f, -3999.5f, 0.970000029f), first.Packed);
        Assert.NotEqual(-3877.5f, first.Packed.X);
        Assert.All(result.Instances, instance =>
        {
            Assert.Equal(MathF.Floor(instance.Packed.X), instance.Packed.X - 0.5f);
            Assert.Equal(MathF.Floor(instance.Packed.Y), instance.Packed.Y - 0.5f);
        });
        // Three candidates fell west or south of the cell; without a neighbor delegate they are dropped (SA-5).
        Assert.Equal(3, result.Statistics.NeighborLand);
        Assert.Equal(3, result.Statistics.NeighborMissing);
    }

    [Fact]
    public void FindTriangle_LatticeLinesGoToThePreviousSquare()
    {
        // K1 and K2 (0x004C3161..0x004C3282): the index is trunc(v / size), less one when trunc(v) is a non-zero
        // multiple of the size.
        var land = Land(Cell(0, 0, BaseLayers()), Textures((BaseLtex, Array.Empty<uint>())));
        AssertTriangle(land.FindTriangle(768f, 100f), 0, 5, 128f);
        AssertTriangle(land.FindTriangle(768.4375f, 100f), 0, 5, 128.4375f);
        AssertTriangle(land.FindTriangle(2048f, 100f), 0, 15, 128f);
        AssertTriangle(land.FindTriangle(4096f, 100f), 1, 15, 128f);
        AssertTriangle(land.FindTriangle(0f, 100f), 0, 0, 0f);
        Assert.Null(land.FindTriangle(4096.5f, 100f));
        Assert.Null(land.FindTriangle(-0.5f, 100f));
        // Near miss: floor would put 768 in square 6 with fx 0.
        Assert.NotEqual(6, land.FindTriangle(768f, 100f)!.Value.SquareX);
        Assert.Equal(5, Tes4GrassLand.LatticeIndex(768f, 128));
        Assert.Equal(6, Tes4GrassLand.LatticeIndex(769f, 128));
    }

    [Fact]
    public void Height_IsTheCheckerboardPlane()
    {
        // Square (0, 0) (even, SW-NE) and square (1, 2) (odd, SE-NW), each with only its v11 corner at 64.
        var heights = new float[33 * 33];
        heights[1 * 33 + 1] = 64f;
        heights[3 * 33 + 2] = 64f;
        var land = Land(Cell(0, 0, BaseLayers(), heights: heights), Textures((BaseLtex, Array.Empty<uint>())));

        // Even square at its center: fx <= fy, apex v01, the plane through v00, v01 and v11: 64 x 64 / 128 = 32.
        var center = land.FindTriangle(64f, 64f)!.Value;
        Assert.False(center.OddParity);
        Assert.True(center.UpperHalf);
        Assert.Equal(32f, land.Height(center));
        Assert.Equal(16f, land.Height(land.FindTriangle(32f, 96f)!.Value));

        // Odd square at its center: fx + fy = 128, the lower triangle through v00, v10 and v01, all 0.
        var odd = land.FindTriangle(192f, 320f)!.Value;
        Assert.True(odd.OddParity);
        Assert.False(odd.UpperHalf);
        Assert.Equal(0f, land.Height(odd));

        // Near misses at the centers: the opposite diagonal gives 0 (even) and 32 (odd), so it differs by 32;
        // bilinear gives 16 in both.
        Assert.NotEqual(0f, land.Height(center));
        Assert.NotEqual(16f, land.Height(center));
        Assert.NotEqual(32f, land.Height(odd));
        Assert.NotEqual(16f, land.Height(odd));
    }

    [Fact]
    public void CreateGrass_FloorsZAfterTheWaterGate()
    {
        // A plane rising 8 a vertex eastward (h = x / 16), a type-0 GRAS (h >= water - 0) and water at 60.25: a
        // candidate at h in [60.25, 61) passes the gate on h and is then floored to 60 (packed 60.97, below the
        // water). Near miss: gating floor(h) rejects those (that build keeps 1,715).
        var heights = new float[33 * 33];
        for (var i = 0; i < heights.Length; i++)
        {
            heights[i] = i % 33 * 8f;
        }

        var result = Run(Cell(0, 0, BaseLayers(), heights: heights), Textures((BaseLtex, new[] { GrassA })),
            Grasses(Grass(GrassA, positionRange: 40f)), waterHeight: 60.25f);

        Assert.Equal(1724, result.Instances.Count);
        Assert.Contains(result.Instances, static instance => MathF.Floor(instance.Packed.Z) == 60f);
        Assert.DoesNotContain(result.Instances, static instance => MathF.Floor(instance.Packed.Z) < 60f);
        Assert.Equal(535, result.Statistics.WaterRejected);
    }

    [Fact]
    public void SlopeGate_ReadsTheKeyVertexNormal()
    {
        // A 45-degree plane whose stored VNML is (0, 0, 127) everywhere and a GRAS with maxSlope 30: every candidate
        // passes on the stored normal and packs z 0.97. Near miss: the face normal (n.z = 0.7071) is below
        // cos(30 deg) = 0.866 and would reject them all.
        var heights = new float[33 * 33];
        for (var i = 0; i < heights.Length; i++)
        {
            heights[i] = i % 33 * 128f;
        }

        var result = Run(Cell(0, 0, BaseLayers(), heights: heights, normals: Repeat(0, 0, 127)),
            Textures((BaseLtex, new[] { GrassA })), Grasses(Grass(GrassA, maxSlope: 30, positionRange: 40f)));

        Assert.Equal(2260, result.Instances.Count);
        Assert.Equal(0, result.Statistics.SlopeRejected);
        Assert.All(result.Instances, static instance =>
            Assert.InRange(instance.Packed.Z - MathF.Floor(instance.Packed.Z), 0.969f, 0.971f));
        Assert.True(Tes4GrassPlacementRules.SlopeCosine(30) > 0.7072f);
        Assert.Equal(0.866025388f, Tes4GrassPlacementRules.SlopeCosine(30));
    }

    [Fact]
    public void KeyVertex_LatticePointTakesTheLatticeVertex()
    {
        // K4: at local (128, 128) the triangle is square (0, 0) (K1) and the key is the lattice vertex itself,
        // (128 / 128) x 17 + 128 / 128 = 18, the square's NE corner. Near miss: the SW corner (vertex 0).
        var land = Land(Cell(0, 0, BaseLayers()), Textures((BaseLtex, Array.Empty<uint>())));
        var lattice = land.FindTriangle(128f, 128f)!.Value;
        Assert.Equal((0, 0), (lattice.SquareX, lattice.SquareY));
        Assert.True(lattice.LatticeKey);
        Assert.Equal(18, lattice.Key);
        Assert.NotEqual(0, lattice.Key);

        // Off the lattice the key is the nearest of (apex, diag0, diag1): at (130.6, 128) the odd square (1, 0)'s
        // upper triangle has apex 19, diagonal 2 and 18, and 18 is 2.6 away. Near miss: the apex.
        var nearest = land.FindTriangle(130.6f, 128f)!.Value;
        Assert.False(nearest.LatticeKey);
        Assert.Equal((19, 2, 18), (nearest.Apex, nearest.Diag0, nearest.Diag1));
        Assert.Equal(18, nearest.Key);
        Assert.NotEqual(nearest.Apex, nearest.Key);
    }

    [Fact]
    public void FitToSlope_RenormalizesTwiceTheNormalUnlessVertexLit()
    {
        // VNML (-127, -127, 100): n = normalize3(-1, -1, 0.787). Fit to slope without vertex lighting (flags 0x04)
        // packs normalize3(2n), whose bits differ from n; with vertex lighting (0x05) n as stored. Near miss:
        // (0, 0, 127), where both are equal.
        var normals = Repeat(-127, -127, 100);
        var fit = Run(Cell(0, 0, BaseLayers(), normals: normals), Textures((BaseLtex, new[] { GrassA })),
            Grasses(Grass(GrassA, flags: 0x04)));
        var lit = Run(Cell(0, 0, BaseLayers(), normals: normals), Textures((BaseLtex, new[] { GrassA })),
            Grasses(Grass(GrassA, flags: 0x05)));

        Assert.Equal(new Vector3(-0.617801905f, -0.617801905f, 0.486458182f), fit.Instances[0].KeyNormal);
        Assert.Equal(new Vector3(-0.617801964f, -0.617801964f, 0.486458242f), lit.Instances[0].KeyNormal);
        Assert.NotEqual(fit.Instances[0].KeyNormal, lit.Instances[0].KeyNormal);
        var flat = Tes4GrassLand.Normalize3(Vector3.UnitZ);
        Assert.Equal(flat, Tes4GrassLand.Normalize3(flat * 2f));
    }

    [Theory]
    [InlineData(1f, 0.970000029f)] // 1.0 clamps (near miss: unclamped 1.0)
    [InlineData(0f, 0.5f)]
    [InlineData(-1f, 0f)]
    [InlineData(0.25f, 0.625f)]
    [InlineData(0.9f, 0.949999988f)]
    public void Packing_ClampsAtPointNineSeven(float component, float expected)
    {
        Assert.Equal(expected, Tes4GrassPlacementRules.PackComponent(component));
        Assert.True(Tes4GrassPlacementRules.PackComponent(component) < 0.971f);
    }

    [Fact]
    public void AddGrass_ReseedsPerInstance()
    {
        // P (100.5, 200.5): key 100 << 16 | 200 = 6553800; srand(key), r1 = 4487, r2 = 3804; with dimmer 0.5,
        // colorRange 0.25 and heightRange 0.3: v = 0.31677926, W = floor(-24.78) + v = -23.68322.
        var grass = Grass(GrassA, heightRange: 0.3f, colorRange: 0.25f);
        var param = new Tes4GrassAreaParam(grass, grass.Data!, new float[9], BaseLtex, false);
        Assert.Equal(6553800u, Tes4GrassPlacementRules.InstanceKey(new Vector3(100.5f, 200.5f, 0f)));
        Assert.Equal(-23.6832199f, AddOne(param, new Vector3(100.5f, 200.5f, 0f)));

        // A negative y keeps its low 16 bits: floor(-200.25) = -201, so the key is 6618935.
        Assert.Equal(6618935u, Tes4GrassPlacementRules.InstanceKey(new Vector3(100.5f, -200.25f, 0f)));
        Assert.Equal(-6.66787004f, AddOne(param, new Vector3(100.5f, -200.25f, 0f)));

        // Near miss: no reseed, the draws taken from S0 instead (13289, 23359), gives 12.325173.
        Assert.NotEqual(12.3251734f, AddOne(param, new Vector3(100.5f, 200.5f, 0f)));
    }

    [Fact]
    public void Outside_UsesTheNeighborLandAndItsInterpolatedColor()
    {
        // posRange 200 jitters candidates west of the cell, onto (-1, 0), whose land stands at 800 with VNML
        // (127, 0, 0) and VCLR (255, 0, 0): those instances take that height, that key normal and the dimmer of
        // the interpolated color (1, 0, 0), 0.31.
        var textures = Textures((BaseLtex, new[] { GrassA }));
        var grasses = Grasses(Grass(GrassA, positionRange: 200f));
        var west = Land(Cell(-1, 0, [], heights: Enumerable.Repeat(800f, 33 * 33).ToArray(),
            normals: Repeat(127, 0, 0), colors: Repeat(255, 0, 0)), textures);
        var own = Land(Cell(0, 0, BaseLayers()), textures);

        var withNeighbor = Tes4GrassPlacementRules.Run(own, textures, grasses,
            (x, y) => (x, y) == (-1, 0) ? west : null, null, Profile);
        var outside = withNeighbor.Instances.Where(static instance => instance.OutsideOwnLand).ToList();
        Assert.Equal(249, withNeighbor.Instances.Count);
        Assert.Equal(6, outside.Count);
        Assert.All(outside, instance =>
        {
            Assert.Equal(Vector3.UnitX, instance.KeyNormal);
            Assert.Equal(0.310000002f, instance.Dimmer);
            Assert.Equal(800.5f, instance.Packed.Z);
        });
        Assert.Equal(13, withNeighbor.Statistics.NeighborLand);
        Assert.Equal(7, withNeighbor.Statistics.NeighborMissing);

        // Without a delegate every candidate off the cell is dropped and counted (SA-5).
        var without = Tes4GrassPlacementRules.Run(own, textures, grasses, null, null, Profile);
        Assert.Equal(243, without.Instances.Count);
        Assert.DoesNotContain(without.Instances, static instance => instance.OutsideOwnLand);
        Assert.Equal(13, without.Statistics.NeighborMissing);
    }

    [Fact]
    public void InterpolatedColor_TakesTheK1TriangleAndFmodFractions()
    {
        // VCLR (7 x column, 7 x row, 128): at x 768.4375 the K1 triangle is square 5 (fx 128.4375), with the fmod
        // fraction 0.4375 / 128. Near miss: the investigator's floor rule (square 6) gives R 0.164752975.
        var colors = new byte[33 * 33 * 3];
        for (var i = 0; i < 33 * 33; i++)
        {
            colors[i * 3] = (byte)(i % 33 * 7);
            colors[i * 3 + 1] = (byte)(i / 33 * 7);
            colors[i * 3 + 2] = 128;
        }

        var land = Land(Cell(0, 0, BaseLayers(), colors: colors), Textures((BaseLtex, Array.Empty<uint>())));
        var color = land.InterpolatedColor(768.4375f, 64.25f);

        Assert.Equal(new Vector3(0.150973886f, 0.0137791056f, 0.501960814f), color);
        Assert.NotEqual(0.164752975f, color.GetValueOrDefault().X);
        Assert.Null(land.InterpolatedColor(-1f, 64f));
    }

    // Two local unit vertices interpreted independently from retail GRASS2022.vso, with W=0 and wind disabled.
    [Theory]
    [InlineData(8.5f, .875f, .75f, -.09278990f, -.55175334f, .82762998f, .89659911f, -.05710148f, .08565222f)]
    [InlineData(8.875f, .5f, .75f, -.55175334f, .09278990f, .82762998f, -.05710148f, -.89659911f, .08565222f)]
    [InlineData(8.875f, .75f, .5f, -.54982024f, .82473046f, -.11930133f, -.07341620f, .11012431f, .89345795f)]
    [InlineData(8.75f, .25f, .875f, -.05302286f, -.84692425f, -.52926755f, .89982694f, .22792564f, -.44793421f)]
    [InlineData(8.875f, .25f, .75f, -.52260858f, .06627847f, .85019135f, -.45568576f, -.89894778f, -.21541920f)]
    [InlineData(8.5f, .5f, .97f, -.05529417f, -.99826837f, 0f, .93837231f, -.05882359f, 0f)]
    public void FittedAxesMatchGrass2022(float px, float py, float pz, float xx, float xy, float xz,
        float yx, float yy, float yz)
    {
        var packed = new Vector3(px, py, pz);
        var world = Tes4GrassPlacementBuilder.ComposeWorldMatrix(packed, 0f, true, false);
        Assert.InRange(Vector3.Distance(new(xx, xy, xz), new(world.M11, world.M12, world.M13)), 0f, .000002f);
        Assert.InRange(Vector3.Distance(new(yx, yy, yz), new(world.M21, world.M22, world.M23)), 0f, .000002f);
        Assert.Equal(Tes4GrassPlacementBuilder.DecodePackedNormal(packed), new Vector3(world.M31, world.M32, world.M33));
    }

    [Fact]
    public void ComposeWorldMatrix_YawFromPositionAndPayload()
    {
        // GRASS2020: c = 2 (frac((x + y) x f32(1/17)) - 0.5), s = +sqrt(1 - c^2); local x maps to (c, s, 0) and local
        // y to (-s, c, 0); scale 1 + 0.01 W on z alone without the uniform flag; translation P; w-lanes the decoded
        // normal and frac(W).
        var packed = new Vector3(100.5f, 200.5f, 3000.97f);
        const float w = -23.6832199f;
        var world = Tes4GrassPlacementBuilder.ComposeWorldMatrix(packed, w, false, false);

        Assert.Equal(0x3D70F0F1, BitConverter.SingleToInt32Bits(Tes4GrassPlacementBuilder.YawPhaseFactor));
        Assert.Equal((0.411766052f, 0.911289632f), Tes4GrassPlacementBuilder.Yaw(100.5f, 200.5f));
        Assert.Equal(new Vector3(0.411766052f, 0.911289632f, 0f), new Vector3(world.M11, world.M12, world.M13));
        Assert.Equal(new Vector3(-0.911289632f, 0.411766052f, 0f), new Vector3(world.M21, world.M22, world.M23));
        Assert.Equal(new Vector3(0f, 0f, 0.763167799f), new Vector3(world.M31, world.M32, world.M33));
        Assert.Equal(packed, world.Translation);
        Assert.Equal(new Vector3(0f, 0f, 0.939941406f), new Vector3(world.M14, world.M24, world.M34));
        Assert.Equal(0.31678009f, world.M44);

        // The decode is quantized by P's own float precision: P.x -165119.5625 decodes to -0.125.
        Assert.Equal(-0.125f, Tes4GrassPlacementBuilder.DecodePackedNormal(new Vector3(-165119.5625f, 0.5f, 0.5f)).X);

        // Near misses: the listing's printed 0.0588235 (bits 0x3D70F0E9) gives c 0.411746979, and BMT's former
        // ComposeWorldMatrix maps local x to (s, -c, 0).
        var printed = BitConverter.Int32BitsToSingle(0x3D70F0E9);
        var printedPhase = (float)((double)(float)(100.5 + 200.5) * printed);
        Assert.Equal(0.411746979f, (float)((double)(float)(Tes4GrassPlacementBuilder.Frac(printedPhase) - 0.5) * 2.0));
        Assert.NotEqual(new Vector3(0.911289632f, -0.411766052f, 0f), new Vector3(world.M11, world.M12, world.M13));
    }

    [Fact]
    public void Build_IsDeterministicAndOrderIndependent()
    {
        // Each cell's stream restarts at CellStartState (SA-1), so two adjacent cells bake the same lists in
        // either order. Near miss: a stream carried across cells, here S0 + 1 at the second cell, moves its list.
        var textures = Textures((BaseLtex, new[] { GrassA }));
        var grasses = Grasses(Grass(GrassA, positionRange: 60f));
        var a = Cell(0, 0, BaseLayers());
        var b = Cell(1, 0, BaseLayers());
        var heights = new float[33 * 33];
        (CellRecord Cell, float[] Heights)? Neighbor(int x, int y) => (x, y) switch
        {
            (0, 0) => (a, heights),
            (1, 0) => (b, heights),
            _ => null
        };

        var firstA = Tes4GrassPlacementBuilder.Build(a, heights, textures, grasses, null, Neighbor);
        var firstB = Tes4GrassPlacementBuilder.Build(b, heights, textures, grasses, null, Neighbor);
        var secondB = Tes4GrassPlacementBuilder.Build(b, heights, textures, grasses, null, Neighbor);
        var secondA = Tes4GrassPlacementBuilder.Build(a, heights, textures, grasses, null, Neighbor);
        Assert.NotEmpty(firstA);
        Assert.Equal(firstA.Select(static p => p.WorldMatrix), secondA.Select(static p => p.WorldMatrix));
        Assert.Equal(firstB.Select(static p => p.WorldMatrix), secondB.Select(static p => p.WorldMatrix));

        var land = Land(b, textures);
        var fromStart = Tes4GrassPlacementRules.Run(land, textures, grasses, null, null, Profile);
        var carried = Tes4GrassPlacementRules.Run(land, textures, grasses, null, null, Profile,
            startState: Tes4GrassRandom.CellStartState + 1);
        Assert.Equal(2258, fromStart.Instances.Count);
        Assert.Equal(2257, carried.Instances.Count);
    }

    [Fact]
    public void Land_ReadsTheLoaderRules()
    {
        // X1 (SA-12): z = round(the VHGT sum) x 8, so a BMT height 123.456 (sum 15.432) loads as 120; an opacity above
        // 1 is divided by 100; 0 or less stores 0; an ATXT layer index above 7 is clamped to 7; an LTEX the plugin
        // lacks is no texture. Near misses: 123.456 kept, 50 kept, slot 9 dropped.
        var layers = BaseLayers();
        layers.Add(Alpha(1, 9, LayerLtex, (0, 50f), (1, -1f), (2, 0.25f)));
        layers.Add(Alpha(2, 0, 0x00000999, (0, 0.5f)));
        var heights = Enumerable.Repeat(123.456f, 33 * 33).ToArray();
        var land = Land(Cell(0, 0, layers, heights: heights), Textures((BaseLtex, Array.Empty<uint>()), (LayerLtex, Array.Empty<uint>())));

        Assert.Equal(120f, land.Height(0, 0));
        Assert.Equal(LayerLtex, land.LayerTexture(1, 7));
        Assert.Equal(0.5f, land.Opacity(1, 0, 7));
        Assert.Equal(0f, land.Opacity(1, 1, 7));
        Assert.Equal(0.25f, land.Opacity(1, 2, 7));
        Assert.Equal(0u, land.LayerTexture(2, 0));
        Assert.Equal(0.5f, land.Opacity(2, 0, 0));
        Assert.Equal(BaseLtex, land.BaseTexture(3));
        Assert.Equal(Vector3.UnitZ, land.Normal(0, 0));
        Assert.Equal(Vector3.One, land.Color(0, 0));
        Assert.Equal(new Vector2(256f, 256f), land.VertexWorldXY(0, FirstCenter));
        Assert.Equal(new Vector2(2048f + 256f, 2048f + 256f), land.VertexWorldXY(3, FirstCenter));
    }

    [Fact]
    public void Land_EngineDefaultPlaneTakesTheCreateLandscapeNormal()
    {
        // A cell drawing CreateLandscape's plane keeps its VCLR and layers but takes (0, 0, 1) normals (Inferred;
        // no Tamriel LAND lacks VHGT). Near miss: the record's VNML.
        var normals = Repeat(127, 0, 0);
        var plane = Cell(0, 0, BaseLayers(), normals: normals, origin: LandHeightmapOrigin.EngineDefaultNoHeights);
        var record = Cell(0, 0, BaseLayers(), normals: normals, origin: LandHeightmapOrigin.Record);
        var textures = Textures((BaseLtex, Array.Empty<uint>()));

        Assert.Equal(Vector3.UnitZ, Land(plane, textures).Normal(0, 0));
        Assert.Equal(Vector3.UnitX, Land(record, textures).Normal(0, 0));
    }

    [Fact]
    public void Build_OblivionEmitsGrassPlacementsWithTheRecordInTheWLanes()
    {
        // Every emitted placement is grass, Plants, no wind multiplier, and carries the decoded normal and frac(W)
        // in its w-lanes; a GRAS without a model consumes its draws and emits nothing.
        var textures = Textures((BaseLtex, new[] { GrassA }));
        var cell = Cell(0, 0, BaseLayers());
        var heights = new float[33 * 33];
        var placements = Tes4GrassPlacementBuilder.Build(cell, heights, textures, Grasses(Grass(GrassA)), null, null);

        Assert.Equal(56, placements.Count);
        Assert.All(placements, static placement =>
        {
            Assert.True(placement.IsGrass);
            Assert.Equal(0f, placement.GrassWaveMultiplier);
            Assert.Equal(new Vector3(0f, 0f, 0.940000057f), new Vector3(
                placement.WorldMatrix.M14, placement.WorldMatrix.M24, placement.WorldMatrix.M34));
            Assert.InRange(placement.WorldMatrix.M44, 0f, 0.99f);
            Assert.Equal(placement.WorldMatrix.Translation, placement.BoundsCenter);
        });

        var modelless = Grass(GrassA) with { ModelPath = null };
        Assert.Empty(Tes4GrassPlacementBuilder.Build(cell, heights, textures, Grasses(modelless), null, null));
    }

    [Fact]
    public void GrassInstancePayload_CarriesTheWLanesAndLeavesAffineMatricesAlone()
    {
        var placement = Tes4GrassPlacementBuilder.ComposeWorldMatrix(new Vector3(100.5f, 200.5f, 3000.97f),
            -23.6832199f, false, false);
        var derived = Matrix4x4.CreateRotationZ(0.3f) * Matrix4x4.CreateTranslation(5f, 6f, 7f);

        var carried = GrassInstancePayload.CarryFrom(derived, placement);
        Assert.Equal(new Vector4(placement.M14, placement.M24, placement.M34, placement.M44),
            new Vector4(carried.M14, carried.M24, carried.M34, carried.M44));
        Assert.Equal(derived.Translation, carried.Translation);
        Assert.Equal(derived.M11, carried.M11);

        // An affine placement carries (0, 0, 0, 1), which an affine derived matrix already has. Near miss: the
        // delta x placement product BMT drew before rotates the record and adds the delta's translation into M44.
        var affine = Matrix4x4.CreateTranslation(1f, 2f, 3f);
        Assert.Equal(derived, GrassInstancePayload.CarryFrom(derived, affine));
        var mixed = derived * placement;
        Assert.NotEqual(placement.M44, mixed.M44);
    }

    [Fact]
    public void WorldRenderCache_OblivionGrassBakeReadsTheNeighborLand()
    {
        // The bake's wiring, through WorldRenderCache.GetPlacementList (the 3D view's and render world's path): the
        // Outside fixture's two cells in one worldspace. With ExteriorCellsByGrid the bake hands the rules a neighbor
        // delegate, so the 6 candidates the jitter moves onto (-1, 0) stand on its LAND at 800.5 (249 placements, as
        // Outside_UsesTheNeighborLandAndItsInterpolatedColor's 249 instances).
        var (own, west, textures, grasses) = OutsideCells();
        var world = new WorldspaceRecord { FormId = OutsideWorld, Cells = [own, west] };

        var withIndex = OblivionGrassCache(textures, grasses, WorldRenderCache.BuildExteriorCellIndex([world]))
            .GetPlacementList(own);
        var outside = withIndex.Where(IsWestOrSouthOfTheCell).ToList();
        Assert.Equal(249, withIndex.Length);
        Assert.All(withIndex, static placement => Assert.True(placement.IsGrass));
        Assert.Equal(6, outside.Count);
        Assert.All(outside, static placement => Assert.Equal(800.5f, placement.WorldMatrix.M43));

        // Near miss: no index (the delegate dropped), every candidate off the cell is dropped (SA-5): 243, none west.
        var withoutIndex = OblivionGrassCache(textures, grasses, null).GetPlacementList(own);
        Assert.Equal(243, withoutIndex.Length);
        Assert.DoesNotContain(withoutIndex, static placement => IsWestOrSouthOfTheCell(placement));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BuildExteriorCellIndex_KeepsTheGridLookupWinner(bool dummyFirst)
    {
        // Two cells claim (-1, 0): the real west cell (800) and a worldspace persistent dummy that reached the grid
        // (400, no VNML or VCLR). WorldSpatialIndex.PreferGridLookupCell never lets the dummy evict the real cell, in
        // either order, so the bake's 6 west placements stand at 800.5. Near miss: an inverted winner keeps the
        // dummy in one of the two orders, and its placements stand near 400.97.
        var (own, west, textures, grasses) = OutsideCells();
        var dummy = Cell(-1, 0, [], heights: Enumerable.Repeat(400f, 33 * 33).ToArray()) with
        {
            FormId = 0x00A1FF00u,
            WorldspaceFormId = OutsideWorld,
            IsPersistentCell = true
        };
        List<CellRecord> cells = dummyFirst ? [own, dummy, west] : [own, west, dummy];
        var world = new WorldspaceRecord { FormId = OutsideWorld, Cells = cells };
        var index = WorldRenderCache.BuildExteriorCellIndex([world]);

        Assert.Same(west, index[(OutsideWorld, -1, 0)]);
        Assert.Same(own, index[(OutsideWorld, 0, 0)]);
        var outside = OblivionGrassCache(textures, grasses, index).GetPlacementList(own)
            .Where(IsWestOrSouthOfTheCell)
            .ToList();
        Assert.Equal(6, outside.Count);
        Assert.All(outside, static placement => Assert.Equal(800.5f, placement.WorldMatrix.M43));
    }

    private static void AssertTriangle(Tes4LandTriangle? triangle, int quadrant, int squareX, float fx)
    {
        Assert.NotNull(triangle);
        Assert.Equal(quadrant, triangle.Value.Quadrant);
        Assert.Equal(squareX, triangle.Value.SquareX);
        Assert.Equal(fx, triangle.Value.Fx);
    }

    private static float AddOne(Tes4GrassAreaParam param, Vector3 packed)
    {
        var instances = new List<Tes4GrassInstance> { new(GrassA, packed, 0f, 0.5f, Vector3.UnitZ, false, false) };
        var random = new Tes4GrassRandom(Tes4GrassRandom.CellStartState);
        Tes4GrassPlacementRules.AddGrass(param, instances, 0, ref random);
        return instances[0].W;
    }

    private static Tes4GrassEvalCell FirstEvalCell(
        List<LandTextureLayer> layers,
        Dictionary<uint, LandscapeTextureRecord> textures,
        Dictionary<uint, GrassRecord> grasses)
    {
        var land = Land(Cell(0, 0, layers), textures);
        return Tes4GrassPlacementRules.BuildAreaParams(land, textures, grasses, Profile)[0];
    }

    private static Tes4GrassEvalCell LayerOnlyEvalCell(float opacity)
    {
        var layers = BaseLayers(NoGrassLtex);
        layers.Add(Alpha(0, 0, LayerLtex, NeighborOffsets.Select(offset => (FirstCenter + offset, opacity)).ToArray()));
        return FirstEvalCell(layers, Textures((NoGrassLtex, Array.Empty<uint>()), (LayerLtex, new[] { GrassA })), Grasses(Grass(GrassA)));
    }

    private static Tes4GrassBuildResult Run(
        CellRecord cell,
        Dictionary<uint, LandscapeTextureRecord> textures,
        Dictionary<uint, GrassRecord> grasses,
        float? waterHeight = null)
    {
        return Tes4GrassPlacementRules.Run(Land(cell, textures), textures, grasses, null, waterHeight, Profile);
    }

    private static float RowBlend(float[] grid, float g, int b)
    {
        // Row 0 of BlendDensity at a chosen index b (fy = 0): f32(dX fx + d(b) (1 - fx)), dX only when fx > 0.01.
        double fx = (float)((double)g - b);
        var eastIndex = b < 2 ? b + 1 : b;
        var east = fx > 0.01 ? grid[eastIndex] : 0.0;
        return (float)(east * fx + grid[b] * (1.0 - fx));
    }

    private static (CellRecord Own, CellRecord West, Dictionary<uint, LandscapeTextureRecord> Textures,
        Dictionary<uint, GrassRecord> Grasses) OutsideCells()
    {
        // Outside_UsesTheNeighborLandAndItsInterpolatedColor's cells, both in one worldspace.
        var textures = Textures((BaseLtex, new[] { GrassA }));
        var grasses = Grasses(Grass(GrassA, positionRange: 200f));
        var own = Cell(0, 0, BaseLayers()) with { WorldspaceFormId = OutsideWorld };
        var west = Cell(-1, 0, [], heights: Enumerable.Repeat(800f, 33 * 33).ToArray(),
            normals: Repeat(127, 0, 0), colors: Repeat(255, 0, 0)) with { WorldspaceFormId = OutsideWorld };
        return (own, west, textures, grasses);
    }

    private static WorldRenderCache OblivionGrassCache(
        Dictionary<uint, LandscapeTextureRecord> textures,
        Dictionary<uint, GrassRecord> grasses,
        IReadOnlyDictionary<(uint World, int X, int Y), CellRecord>? exteriorCells)
    {
        return new WorldRenderCache
        {
            Game = BethesdaGame.Oblivion,
            LandTextureIndex = textures,
            GrassIndex = grasses,
            ExteriorCellsByGrid = exteriorCells
        };
    }

    private static bool IsWestOrSouthOfTheCell(RenderableReference placement)
    {
        // The own cell spans [0, 4096) and a placement's translation is its packed position.
        return placement.WorldMatrix.M41 < 0f || placement.WorldMatrix.M42 < 0f;
    }

    private static Tes4GrassLand Land(CellRecord cell, Dictionary<uint, LandscapeTextureRecord> textures)
    {
        var heights = cell.Heightmap?.ExactHeights is { } exact ? Flatten(exact) : new float[33 * 33];
        var land = Tes4GrassLand.TryCreate(cell, heights, textures);
        Assert.NotNull(land);
        return land;
    }

    private static float[] Flatten(float[,] grid)
    {
        var flat = new float[33 * 33];
        for (var y = 0; y < 33; y++)
        {
            for (var x = 0; x < 33; x++)
            {
                flat[y * 33 + x] = grid[y, x];
            }
        }

        return flat;
    }

    private static CellRecord Cell(
        int gridX,
        int gridY,
        List<LandTextureLayer> layers,
        float[]? heights = null,
        byte[]? normals = null,
        byte[]? colors = null,
        LandHeightmapOrigin origin = LandHeightmapOrigin.Record)
    {
        var grid = new float[33, 33];
        if (heights is not null)
        {
            for (var i = 0; i < heights.Length; i++)
            {
                grid[i / 33, i % 33] = heights[i];
            }
        }

        return new CellRecord
        {
            FormId = 0x00A00000u | (uint)((gridX & 0xFF) << 8) | (uint)(gridY & 0xFF),
            GridX = gridX,
            GridY = gridY,
            CellWorldSize = 4096f,
            Heightmap = new LandHeightmap { HeightDeltas = new sbyte[33 * 33], ExactHeights = grid, Origin = origin },
            LandVisualData = new LandVisualData { TextureLayers = layers, VertexNormals = normals, VertexColors = colors }
        };
    }

    private static List<LandTextureLayer> BaseLayers(uint texture = BaseLtex)
    {
        return Enumerable.Range(0, 4)
            .Select(quadrant => new LandTextureLayer
            {
                Kind = LandTextureLayerKind.Base,
                TextureFormId = texture,
                Quadrant = (byte)quadrant
            })
            .ToList();
    }

    private static LandTextureLayer Alpha(byte quadrant, ushort layer, uint texture,
        params (int Position, float Opacity)[] entries)
    {
        return new LandTextureLayer
        {
            Kind = LandTextureLayerKind.Alpha,
            TextureFormId = texture,
            Quadrant = quadrant,
            Layer = layer,
            BlendEntries = entries
                .Select(static entry => new LandTextureBlendEntry((ushort)entry.Position, 0, 0, entry.Opacity))
                .ToList()
        };
    }

    private static Dictionary<uint, LandscapeTextureRecord> Textures(params (uint FormId, uint[] Grasses)[] textures)
    {
        return textures.ToDictionary(
            static texture => texture.FormId,
            static texture => new LandscapeTextureRecord { FormId = texture.FormId, GrassFormIds = [.. texture.Grasses] });
    }

    private static Dictionary<uint, GrassRecord> Grasses(params GrassRecord[] grasses)
    {
        return grasses.ToDictionary(static grass => grass.FormId);
    }

    private static GrassRecord Grass(
        uint formId,
        byte density = 100,
        byte maxSlope = 90,
        float positionRange = 512f,
        float heightRange = 0f,
        float colorRange = 0.5f,
        byte flags = 0)
    {
        return new GrassRecord
        {
            FormId = formId,
            ModelPath = "meshes/landscape/grass/testgrass.nif",
            ModelBound = 32f,
            Data = new GrassData
            {
                Density = density,
                MinSlope = 0,
                MaxSlope = maxSlope,
                PositionRange = positionRange,
                HeightRange = heightRange,
                ColorRange = colorRange,
                WavePeriod = 10f,
                Flags = flags
            }
        };
    }

    private static byte[] Repeat(int x, int y, int z)
    {
        var bytes = new byte[33 * 33 * 3];
        for (var i = 0; i < 33 * 33; i++)
        {
            bytes[i * 3] = unchecked((byte)(sbyte)x);
            bytes[i * 3 + 1] = unchecked((byte)(sbyte)y);
            bytes[i * 3 + 2] = unchecked((byte)z);
        }

        return bytes;
    }
}
