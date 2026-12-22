using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

/// <summary>
///     A cell with no grass within the caller's grass reach is baked without its grass, and gets it when a caller's
///     reach comes to it. What the cell then holds is what a cache that baked everything at once holds: the same
///     placements in the same order and the same memory charged. Without its grass it holds the same placements but
///     the grass; those of one model in one bucket may stand in another order there. The cells are Oblivion's (flat
///     land, one grass with a 200-unit position range, so the margin is 202 units); the reach is 5,012 units.
/// </summary>
public sealed class DeferredGrassPlacementTests
{
    private const uint World = 0x0000003C;
    private const uint GrassLtex = 0x00000100;
    private const uint BareLtex = 0x00000101;
    private const uint GrassId = 0x00000201;
    private const int Rocks = 40;
    private const float ReachSquared = 5_012f * 5_012f;
    private const float Broadphase = 1_000_000f;

    [Fact]
    public void ACellBeyondTheReachIsBakedWithoutItsGrassAndGetsItWithinTheReach()
    {
        var cell = Cell(0, 0, GrassLtex);
        var cache = Cache();
        var direct = Cache();

        // 20,000 units east of the cell: none of its grass can pass a 5,012-unit reach.
        var far = Query(cache, cell, 24_096f, 100f);
        Assert.Equal(Rocks, far.Length);
        Assert.DoesNotContain(far, static placement => placement.IsGrass);
        Assert.True(cache.HasPlacementIndex(cell));
        Assert.Same(far, cache.GetPlacementListGrassOptional(cell));

        var near = Query(cache, cell, 100f, 100f);
        Assert.Contains(near, static placement => placement.IsGrass);
        Assert.Equal(direct.GetPlacementList(cell), near);
        Assert.Equal(ByFormId(far), ByFormId(near.Where(static placement => !placement.IsGrass)));
        Assert.Same(near, cache.GetPlacementList(cell));
        Assert.Same(near, cache.GetPlacementListGrassOptional(cell));
        // The far viewer reads the same list afterwards: a cell has one list at a time.
        Assert.Same(near, Query(cache, cell, 24_096f, 100f));

        Query(direct, cell, 100f, 100f);
        Assert.Equal(direct.GetStats().EstimatedBytes, cache.GetStats().EstimatedBytes);
        Assert.Equal(direct.GetStats().EntryCount, cache.GetStats().EntryCount);
    }

    [Fact]
    public void ACellWithoutGrassKeepsItsArrayAndItsIndex()
    {
        var cell = Cell(0, 0, BareLtex);
        var cache = Cache();
        var direct = Cache();

        var far = Query(cache, cell, 24_096f, 100f);
        var bytes = cache.GetStats().EstimatedBytes;
        Assert.Equal(Rocks, far.Length);

        Assert.Same(far, Query(cache, cell, 100f, 100f));
        Assert.Same(far, cache.GetPlacementList(cell));
        Assert.Equal(direct.GetPlacementList(cell), far);
        // The second query decoded the cell's terrain to look for grass; the list and the index are charged once.
        Query(direct, cell, 100f, 100f);
        Assert.True(cache.GetStats().EstimatedBytes > bytes);
        Assert.Equal(direct.GetStats().EstimatedBytes, cache.GetStats().EstimatedBytes);
        Assert.Equal(direct.GetStats().EntryCount, cache.GetStats().EntryCount);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(8)]
    public void BuildingAheadBakesGrassOnlyForTheCellsWithinTheReach(int workers)
    {
        var cells = Enumerable.Range(0, 6).Select(x => Cell(x, 0, GrassLtex)).ToArray();
        var cache = Cache();
        var direct = Cache();

        // From (100, 100) cell 1 begins 3,996 units away and cell 2 8,092: beyond the reach and the margin.
        Assert.Equal(6, cache.BuildMissingPlacementIndexes(cells, workers, 100f, 100f, ReachSquared));
        Assert.Equal(new[] { true, true, false, false, false, false }, cells.Select(cell => HasGrass(cache, cell)));
        Assert.Equal(0, cache.BuildMissingPlacementIndexes(cells, workers, 100f, 100f, ReachSquared));

        // From (8,092, 100) cells 2 and 3 are within the reach as well (cell 3 begins 4,196 units away, cell 4 8,292).
        Assert.Equal(2, cache.BuildMissingPlacementIndexes(cells, workers, 8_092f, 100f, ReachSquared));
        Assert.Equal(new[] { true, true, true, true, false, false }, cells.Select(cell => HasGrass(cache, cell)));
        Assert.Equal(0, cache.BuildMissingPlacementIndexes(cells, workers, 8_092f, 100f, ReachSquared));

        foreach (var cell in cells)
        {
            var full = direct.GetPlacementList(cell);
            var held = Query(cache, cell, 8_092f, 100f);
            if (HasGrass(cache, cell))
            {
                Assert.Equal(full, held);
            }
            else
            {
                Assert.Equal(ByFormId(full.Where(static placement => !placement.IsGrass)), ByFormId(held));
            }
        }

        // A caller without a grass reach wants every cell's grass.
        Assert.Equal(2, cache.BuildMissingPlacementIndexes(cells, workers));
        Assert.All(cells, cell => Assert.Equal(direct.GetPlacementList(cell), cache.GetPlacementList(cell)));
        foreach (var cell in cells)
        {
            Query(direct, cell, 100f, 100f);
        }

        Assert.Equal(direct.GetStats().EstimatedBytes, cache.GetStats().EstimatedBytes);
        Assert.Equal(direct.GetStats().EntryCount, cache.GetStats().EntryCount);
    }

    /// <summary>The placements by form id: every rock of a cell has its own.</summary>
    private static IEnumerable<RenderableReference> ByFormId(IEnumerable<RenderableReference> placements) =>
        placements.OrderBy(static placement => placement.FormId);

    [Fact]
    public void AQueryWithoutAGrassReachBakesTheGrass()
    {
        var cell = Cell(0, 0, GrassLtex);
        var found = new List<RenderableReference>();

        Cache().QueryPlacementCandidates(cell, 24_096f, 100f, Broadphase, null, 0f, found);

        Assert.Contains(found, static placement => placement.IsGrass);
    }

    [Fact]
    public void ACandidateQueryWithAGrassReachLeavesADistantCellsGrassOut()
    {
        var cell = Cell(0, 0, GrassLtex);
        var cache = Cache();
        var found = new List<RenderableReference>();

        cache.QueryPlacementCandidates(cell, 24_096f, 100f, Broadphase, null, 0f, found,
            grassReachSquared: ReachSquared);
        Assert.Equal(Rocks, found.Count);

        // The index existed before the second query, whichever list it describes: the census counts no new cell.
        Assert.True(cache.HasPlacementIndex(cell));
        found.Clear();
        cache.QueryPlacementCandidates(cell, 100f, 100f, Broadphase, null, 0f, found,
            grassReachSquared: ReachSquared);
        Assert.Contains(found, static placement => placement.IsGrass);
    }

    [Fact]
    public void GrassThatStandsOnTheWestNeighborCountsThroughTheMargin()
    {
        var own = Cell(0, 0, GrassLtex);
        var west = Cell(-1, 0, BareLtex);
        var world = new WorldspaceRecord { FormId = World, Cells = [own, west] };
        var cache = Cache();
        cache.ExteriorCellsByGrid = WorldRenderCache.BuildExteriorCellIndex([world]);

        var grass = cache.GetPlacementList(own).Where(static placement => placement.IsGrass).ToList();
        var westmost = grass.Min(static placement => placement.WorldMatrix.M41);
        // Some grass stands west of the cell's own square, none farther out than the margin of 202 units.
        Assert.True(westmost < 0f);
        Assert.All(grass, static placement =>
        {
            Assert.InRange(placement.WorldMatrix.M41, -202f, 4_096f + 202f);
            Assert.InRange(placement.WorldMatrix.M42, -202f, 4_096f + 202f);
        });

        // 5,100 units west of the square: beyond the reach for the square itself, within it for the grown one.
        Assert.False(GrassCellReach.MayReach(0, 0, 4_096f, GrassCellReach.RoundingMargin, -5_100f, 2_048f,
            ReachSquared));
        Assert.True(cache.WantsGrass(own, -5_100f, 2_048f, ReachSquared));
        Assert.False(cache.WantsGrass(own, -5_300f, 2_048f, ReachSquared));
    }

    [Fact]
    public void AGameWithoutGrassRecordsBakesEveryCellInFull()
    {
        var cell = Cell(0, 0, GrassLtex);
        var cache = new WorldRenderCache { Game = BethesdaGame.Oblivion };

        var far = Query(cache, cell, 24_096f, 100f);

        Assert.Equal(Rocks, far.Length);
        Assert.Same(far, cache.GetPlacementList(cell));
    }

    private static bool HasGrass(WorldRenderCache cache, CellRecord cell) =>
        cache.GetPlacementListGrassOptional(cell).Any(static placement => placement.IsGrass);

    private static RenderableReference[] Query(WorldRenderCache cache, CellRecord cell, float x, float y)
    {
        var ranges = new List<ReferencePlacementRange>();
        return cache.QueryPlacementRanges(cell, x, y, Broadphase, null, 0f, ranges, out _,
            grassReachSquared: ReachSquared);
    }

    private static WorldRenderCache Cache()
    {
        return new WorldRenderCache
        {
            Game = BethesdaGame.Oblivion,
            LandTextureIndex = new Dictionary<uint, LandscapeTextureRecord>
            {
                [GrassLtex] = new() { FormId = GrassLtex, GrassFormIds = [GrassId] },
                [BareLtex] = new() { FormId = BareLtex, GrassFormIds = [] }
            },
            GrassIndex = new Dictionary<uint, GrassRecord>
            {
                [GrassId] = new()
                {
                    FormId = GrassId,
                    ModelPath = "meshes/landscape/grass/testgrass.nif",
                    ModelBound = 32f,
                    Data = new GrassData
                    {
                        Density = 100,
                        MinSlope = 0,
                        MaxSlope = 90,
                        PositionRange = 200f,
                        HeightRange = 0f,
                        ColorRange = 0.5f,
                        WavePeriod = 10f
                    }
                }
            }
        };
    }

    /// <summary>A flat cell with one land texture over all four quadrants and 40 placed crates.</summary>
    private static CellRecord Cell(int gridX, int gridY, uint texture)
    {
        var placed = new List<PlacedReference>();
        for (var i = 0; i < Rocks; i++)
        {
            placed.Add(new PlacedReference
            {
                FormId = (uint)(0x00B00000 + ((gridX & 0xFF) << 8) + i),
                BaseFormId = 0x3000,
                ModelPath = $@"meshes\clutter\crate{i % 5}.nif",
                X = (gridX * 4_096f) + (i * 97f % 4_096f),
                Y = (gridY * 4_096f) + (i * 211f % 4_096f),
                Z = 0f,
                Scale = 1f,
                Bounds = new ObjectBounds { X1 = -32, Y1 = -32, Z1 = -32, X2 = 32, Y2 = 32, Z2 = 32 }
            });
        }

        return new CellRecord
        {
            FormId = 0x00A00000u | (uint)((gridX & 0xFF) << 8) | (uint)(gridY & 0xFF),
            GridX = gridX,
            GridY = gridY,
            CellWorldSize = 4_096f,
            WorldspaceFormId = World,
            PlacedObjects = placed,
            Heightmap = new LandHeightmap
            {
                HeightDeltas = new sbyte[33 * 33],
                ExactHeights = new float[33, 33],
                Origin = LandHeightmapOrigin.Record
            },
            LandVisualData = new LandVisualData
            {
                TextureLayers = Enumerable.Range(0, 4)
                    .Select(quadrant => new LandTextureLayer
                    {
                        Kind = LandTextureLayerKind.Base,
                        TextureFormId = texture,
                        Quadrant = (byte)quadrant
                    })
                    .ToList()
            }
        };
    }
}
