using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Terrain;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Terrain;

/// <summary>
///     Retail masters, each parsed alone, under the engines' LAND triangulation
///     (docs/formats/landscape-triangulation-20261027.md): four Tamriel square pins with odd controls, checked through
///     the sampler, the shared index buffer and the raycaster, and exact Tamriel censuses. Every figure is measured
///     from the plugin bytes by three independent walkers (the integration investigator's, the binding verifier's and
///     the stager's; the doc's receipts), never by running BMT; heights are exact integers in float32, so the sampler's
///     values compare exactly.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class TerrainCheckerboardRetailTests
{
    private const uint TamrielFormId = 0x0000003C;
    private const int GridSize = 33;
    private const float RayStartHeight = 30_000f;

    /// <summary>
    ///     A changing even square (I, J) of a Tamriel CELL and the odd square east of it. Center: fx = fy = 0.5, where
    ///     the two diagonals differ most. Probe: fx = 0.5, fy = 0.25, inside one triangle of either topology (no edge),
    ///     where the raycast aims.
    /// </summary>
    private sealed record SquarePin(
        string Name,
        uint CellFormId,
        int GridX,
        int GridY,
        int I,
        int J,
        float H00,
        float H10,
        float H01,
        float H11,
        float CenterCheckerboard,
        float CenterFixed,
        float ProbeCheckerboard,
        float ProbeFixed,
        float OddCenter,
        float OddCenterOpposite,
        float OddProbe);

    private sealed record Census(
        int Lands,
        long Squares,
        long NotPlanar,
        long EvenChanging,
        long OddNotPlanar,
        double CenterDifferenceSum,
        float CenterDifferenceMax);

    private sealed record CellCensus(uint CellFormId, int GridX, int GridY, int NotPlanar, int Changing, double Sum);

    private static readonly SquarePin[] SkyrimPins =
    [
        new("SK-P1", 0x00009D5F, 0, -29, 16, 4, 19728f, 18848f, 18512f, 19528f, 19628f, 18680f, 19458f, 18984f,
            19696f, 19360f, 19526f),
        new("SK-P2 POIPineForest15", 0x00009C58, -1, -21, 0, 16, 1448f, 2272f, 2448f, 1800f, 1624f, 2360f, 1742f,
            2110f, 2544f, 2484f, 2662f)
    ];

    private static readonly SquarePin[] OblivionPins =
    [
        new("OB-P1 FortRaylesExterior", 0x00007A02, -22, 28, 1, 29, 22640f, 22512f, 23520f, 22552f, 22596f, 23016f,
            22586f, 22796f, 22524f, 22488f, 22514f),
        new("OB-P2", 0x0000A6E7, -38, 12, 21, 21, -512f, -512f, 760f, -256f, -384f, 124f, -448f, -194f, -388f, -448f,
            -452f)
    ];

    [Fact]
    public async Task SkyrimSquarePinsDrawTheirEvenDiagonal()
    {
        // SK-P1 is in quadrant 1 and SK-P2 in quadrant 2, so a parity flip on those quadrants fails both.
        await AssertPinsAsync(RealAssetPaths.Masters.Skyrim(), "Skyrim.esm", BethesdaGame.Skyrim, SkyrimPins);
    }

    [Fact]
    public async Task OblivionSquarePinsDrawTheirEvenDiagonal()
    {
        // OB-P1 is in quadrant 2 and OB-P2 in quadrant 3.
        await AssertPinsAsync(RealAssetPaths.Masters.Oblivion(), "Oblivion.esm", BethesdaGame.Oblivion, OblivionPins);
    }

    [Fact]
    public async Task SkyrimTamrielCensusMatchesThePlugin()
    {
        await AssertCensusAsync(RealAssetPaths.Masters.Skyrim(), "Skyrim.esm", BethesdaGame.Skyrim,
            new Census(11_186, 11_454_464, 7_001_391, 3_501_439, 3_499_952, 31_459_640d, 948f),
            new CellCensus(0x000095AE, 20, 0, 962, 483, 13_400d));
    }

    [Fact]
    public async Task OblivionTamrielCensusMatchesThePlugin()
    {
        await AssertCensusAsync(RealAssetPaths.Masters.Oblivion(), "Oblivion.esm", BethesdaGame.Oblivion,
            new Census(14_686, 15_038_464, 9_733_595, 4_866_412, 4_867_183, 33_563_196d, 508f),
            new CellCensus(0x0000F0A0, -15, 57, 909, 463, 5_004d));
    }

    private static async Task<WorldspaceRecord> LoadTamrielAsync(string? path, string name)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(name));
        var result = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        return Assert.Single(result.Records.Worldspaces, world => world.FormId == TamrielFormId);
    }

    private static async Task AssertPinsAsync(string? path, string name, BethesdaGame game, SquarePin[] pins)
    {
        var tamriel = await LoadTamrielAsync(path, name);
        var drawnTopology = TerrainSurfaceTopology.ForGame(game);
        var drawnIndices = TerrainMeshBuilder.BuildSharedIndexBufferData(GridSize, drawnTopology);
        foreach (var pin in pins)
        {
            var cell = Assert.Single(tamriel.Cells, candidate => candidate.FormId == pin.CellFormId);
            Assert.Equal(pin.GridX, cell.GridX);
            Assert.Equal(pin.GridY, cell.GridY);
            Assert.True(cell.Heightmap is { IsEngineDefault: false }, $"{pin.Name}: the CELL lost its LAND heights");
            var heights = DecodedTerrainCell.Decode(cell).Heights;
            Assert.Equal(pin.H00, heights[pin.J * GridSize + pin.I]);
            Assert.Equal(pin.H10, heights[pin.J * GridSize + pin.I + 1]);
            Assert.Equal(pin.H01, heights[(pin.J + 1) * GridSize + pin.I]);
            Assert.Equal(pin.H11, heights[(pin.J + 1) * GridSize + pin.I + 1]);

            // (a) The even square: the drawn diagonal and the legacy one at the center and at the probe, exactly.
            Assert.Equal(pin.CenterCheckerboard, Sample(heights, pin.I, pin.J, 0.5f, 0.5f, drawnTopology));
            Assert.Equal(pin.CenterFixed,
                Sample(heights, pin.I, pin.J, 0.5f, 0.5f, TerrainTriangleTopology.FixedSouthEastNorthWest));
            Assert.Equal(pin.ProbeCheckerboard, Sample(heights, pin.I, pin.J, 0.5f, 0.25f, drawnTopology));
            Assert.Equal(pin.ProbeFixed,
                Sample(heights, pin.I, pin.J, 0.5f, 0.25f, TerrainTriangleTopology.FixedSouthEastNorthWest));

            // (b) The odd control: both topologies agree, and differ from the opposite phase's (h00 + h11) / 2.
            var odd = pin.I + 1;
            Assert.Equal(pin.OddCenter, Sample(heights, odd, pin.J, 0.5f, 0.5f, drawnTopology));
            Assert.Equal(pin.OddCenter,
                Sample(heights, odd, pin.J, 0.5f, 0.5f, TerrainTriangleTopology.FixedSouthEastNorthWest));
            Assert.Equal(pin.OddCenterOpposite,
                (heights[pin.J * GridSize + odd] + heights[(pin.J + 1) * GridSize + odd + 1]) / 2f);
            Assert.NotEqual(pin.OddCenter, pin.OddCenterOpposite);

            // (c) The drawn index buffer: the pin's two triangles share v00-v11, the control's v10-v01.
            Assert.Equal(SharedEdge.SouthWestNorthEast, Diagonal(drawnIndices, pin.I, pin.J));
            Assert.Equal(SharedEdge.SouthEastNorthWest, Diagonal(drawnIndices, odd, pin.J));

            // (e) The quadrant is drawn, so the raycast below cannot miss for a hidden quadrant.
            var quadrant = LandQuadrants.OfSquare(pin.I, pin.J, GridSize);
            Assert.False(LandQuadrants.IsHidden(cell.HiddenLandQuadrants, quadrant),
                $"{pin.Name}: the pin quadrant is hidden");

            // (d) Picking through a render cache of the game, and of Fallout 4 (unread, fixed) as the control. The two
            // planes differ by 210 to 474 units at the probes; float error near |x| = 1.5e5 is far below 0.5.
            var cellSize = cell.CellWorldSize > 0f ? cell.CellWorldSize : TerrainConstants.LandCellWorldSize;
            Assert.Equal(4096f, cellSize);
            AssertRaySurface(cell, ProbeOrigin(pin, pin.I, cellSize), game, pin.ProbeCheckerboard);
            AssertRaySurface(cell, ProbeOrigin(pin, pin.I, cellSize), BethesdaGame.Fallout4, pin.ProbeFixed);
            AssertRaySurface(cell, ProbeOrigin(pin, odd, cellSize), game, pin.OddProbe);
            AssertRaySurface(cell, ProbeOrigin(pin, odd, cellSize), BethesdaGame.Fallout4, pin.OddProbe);
        }
    }

    /// <summary>
    ///     Tamriel's gridded cells with record heights, every 32 x 32 square: the drawn topology equals the legacy one
    ///     at the center of every odd square, and on every even square that is not planar differs from it by exactly
    ///     half the twist h00 + h11 - h10 - h01. The cell count must equal the plugin's LAND count (Tamriel holds no
    ///     engine default plane, no remap and none of Oblivion's XCLC-less LANDs): a mismatch is a parse finding, not a
    ///     re-pin.
    /// </summary>
    private static async Task AssertCensusAsync(string? path, string name, BethesdaGame game, Census expected,
        CellCensus expectedCell)
    {
        var tamriel = await LoadTamrielAsync(path, name);
        var drawnTopology = TerrainSurfaceTopology.ForGame(game);
        var cells = tamriel.Cells
            .Where(static cell => !cell.IsInterior && !cell.IsPersistentCell && !cell.IsVirtual &&
                                  !cell.IsUnresolvedBucket && cell.GridX.HasValue && cell.GridY.HasValue &&
                                  cell.Heightmap is { IsEngineDefault: false })
            .ToList();
        Assert.Equal(expected.Lands, cells.Count);

        long squares = 0;
        long notPlanar = 0;
        long evenChanging = 0;
        long oddNotPlanar = 0;
        long mismatches = 0;
        var sum = 0d;
        var max = 0f;
        string? firstMismatch = null;
        CellCensus? measuredCell = null;
        foreach (var cell in cells)
        {
            var heights = DecodedTerrainCell.Decode(cell).Heights;
            var cellNotPlanar = 0;
            var cellChanging = 0;
            var cellSum = 0d;
            for (var j = 0; j < GridSize - 1; j++)
            {
                for (var i = 0; i < GridSize - 1; i++)
                {
                    squares++;
                    var twist = heights[j * GridSize + i] + heights[(j + 1) * GridSize + i + 1] -
                                heights[j * GridSize + i + 1] - heights[(j + 1) * GridSize + i];
                    var twisted = MathF.Abs(twist) > 0f;
                    var even = ((i + j) & 1) == 0;
                    if (twisted)
                    {
                        notPlanar++;
                        cellNotPlanar++;
                    }

                    if (even && !twisted)
                    {
                        continue;
                    }

                    var drawn = Sample(heights, i, j, 0.5f, 0.5f, drawnTopology);
                    var legacy = Sample(heights, i, j, 0.5f, 0.5f, TerrainTriangleTopology.FixedSouthEastNorthWest);
                    var difference = MathF.Abs(drawn - legacy);
                    var expectedDifference = even ? MathF.Abs(twist) / 2f : 0f;
                    if (MathF.Abs(difference - expectedDifference) > 0f)
                    {
                        mismatches++;
                        firstMismatch ??= $"CELL 0x{cell.FormId:X8} square ({i}, {j}): drawn {drawn}, " +
                                          $"legacy {legacy}, twist {twist}";
                    }

                    if (!even)
                    {
                        if (twisted)
                        {
                            oddNotPlanar++;
                        }

                        continue;
                    }

                    evenChanging++;
                    cellChanging++;
                    sum += difference;
                    cellSum += difference;
                    max = MathF.Max(max, difference);
                }
            }

            if (cell.FormId == expectedCell.CellFormId)
            {
                measuredCell = new CellCensus(cell.FormId, cell.GridX!.Value, cell.GridY!.Value, cellNotPlanar,
                    cellChanging, cellSum);
            }
        }

        Assert.True(mismatches == 0, $"{mismatches} squares break the checkerboard rule; first: {firstMismatch}");
        Assert.Equal(expected, new Census(cells.Count, squares, notPlanar, evenChanging, oddNotPlanar, sum, max));
        Assert.Equal(expectedCell, measuredCell);
    }

    private static float Sample(float[] heights, int i, int j, float fractionX, float fractionY,
        TerrainTriangleTopology topology)
    {
        Assert.True(TerrainSurfaceTopology.TrySampleTriangle(heights, GridSize, (i + fractionX) * 128f,
            (j + fractionY) * 128f, 128f, topology, out var height, out _));
        return height;
    }

    private static Vector3 ProbeOrigin(SquarePin pin, int i, float cellSize)
    {
        return new Vector3(pin.GridX * cellSize + i * 128f + 64f, pin.GridY * cellSize + pin.J * 128f + 32f,
            RayStartHeight);
    }

    private static void AssertRaySurface(CellRecord cell, Vector3 origin, BethesdaGame cacheGame, float expectedHeight)
    {
        var cache = new WorldRenderCache { Game = cacheGame };
        Assert.True(TerrainRaycaster.RaycastNearest(cell, origin, -Vector3.UnitZ, out var t, cache));
        Assert.InRange(RayStartHeight - t, expectedHeight - 0.5f, expectedHeight + 0.5f);
    }

    private enum SharedEdge
    {
        SouthWestNorthEast,
        SouthEastNorthWest
    }

    /// <summary>The edge both triangles of square (i, j) share in a shared index buffer of the 33 x 33 grid.</summary>
    private static SharedEdge Diagonal(ushort[] indices, int i, int j)
    {
        var v00 = j * GridSize + i;
        var corners = new[] { v00, v00 + 1, v00 + GridSize, v00 + GridSize + 1 };
        for (var k = 0; k < indices.Length; k += 6)
        {
            var group = indices[k..(k + 6)].Select(static index => (int)index).ToArray();
            if (!group.Distinct().Order().SequenceEqual(corners))
            {
                continue;
            }

            var shared = group[..3].Intersect(group[3..]).Order().ToArray();
            if (shared.SequenceEqual(new[] { v00, v00 + GridSize + 1 }))
            {
                return SharedEdge.SouthWestNorthEast;
            }

            Assert.Equal(new[] { v00 + 1, v00 + GridSize }, shared);
            return SharedEdge.SouthEastNorthWest;
        }

        Assert.Fail($"square ({i}, {j}) has no triangle pair in the index buffer");
        return default;
    }
}
