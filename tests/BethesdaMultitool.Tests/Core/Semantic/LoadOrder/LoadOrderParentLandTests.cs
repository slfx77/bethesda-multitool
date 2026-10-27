using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Terrain;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Semantic.LoadOrder;

/// <summary>
///     The selected view resets every cell to its winning LAND, then applies the Fallout 3 / New Vegas / Skyrim WRLD
///     PNAM bit 0 rule and the engine's land cull over the selected records (TestOutput/pnam-parent-terrain-20261022).
///     The Fallout 3 and New Vegas World Map draws this view for an ESM or ESP, a single one included, so without the
///     second step a bit 0 child shows holes and its own unused sculpts. TES4 output of the view is unchanged. The same
///     pass lays TESObjectLAND::CreateLandscape's flat plane in a world that does not remap its LAND, except where the
///     view cannot know a cell's LAND (TestOutput/flat-default-land-20261026).
/// </summary>
public sealed class LoadOrderParentLandTests
{
    private const uint ParentWorld = 0x3C;
    private const uint ChildWorld = 0xA74;
    private const uint ParentCellAt00 = 0x800;
    private const uint ParentCellAt10 = 0x801;
    private const uint ParentCellAt20 = 0x802;
    private const uint LandlessChildCell = 0x810;
    private const uint OwnLandChildCell = 0x811;
    private const uint EmptyChildCell = 0x812;
    private const uint LandlessChildReference = 0x910;
    private const uint OwnLandChildReference = 0x911;

    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Skyrim)]
    public void Selected_view_draws_a_use_land_data_childs_cells_from_its_parent(BethesdaGame game)
    {
        var view = View(game, 0x0005);

        var parentAt00 = Cell(view, ParentCellAt00);
        var parentAt10 = Cell(view, ParentCellAt10);
        var owned = Cell(view, OwnLandChildCell);
        var empty = Cell(view, EmptyChildCell);
        Assert.NotNull(parentAt00.Heightmap);
        Assert.Same(parentAt00.Heightmap, Cell(view, LandlessChildCell).Heightmap);
        Assert.Same(parentAt10.Heightmap, owned.Heightmap);
        Assert.Equal(50f, owned.OwnLandHeightmap?.HeightOffset);
        var child = Assert.Single(view.Records.Worldspaces, static world => world.FormId == ChildWorld);
        Assert.Contains(child.Cells, cell => ReferenceEquals(cell, owned));

        // The selected references keep two cells drawn; the third holds the parent's heights with every quadrant
        // hidden (near miss: a view that draws every remapped cell). The parent's stale mask is reset.
        Assert.Equal(0, Cell(view, LandlessChildCell).HiddenLandQuadrants);
        Assert.Equal(0, owned.HiddenLandQuadrants);
        Assert.Same(Cell(view, ParentCellAt20).Heightmap, empty.Heightmap);
        Assert.Equal(LandQuadrants.All, empty.HiddenLandQuadrants);
        Assert.Equal(0, parentAt00.HiddenLandQuadrants);
    }

    [Fact]
    public void Selected_view_keeps_a_child_without_bit_zero_on_its_own_land()
    {
        // Near miss: a rule keyed on WNAM alone, or on any parent-use flag, would borrow here. The own LAND a plugin
        // parse set aside is reset, and nothing is hidden without the remap. The child does not remap its LAND, so both
        // LAND-less cells hold CreateLandscape's flat plane at its own default land height (no DNAM: -2048.0), the
        // referenced one and the empty one beside the owned cell alike (near miss: the parent's 10 and 30).
        var view = View(BethesdaGame.Fallout3, 0x0004);

        AssertPlane(LandHeightmapOrigin.EngineDefaultNoLand, -256f, Cell(view, LandlessChildCell).Heightmap);
        AssertPlane(LandHeightmapOrigin.EngineDefaultNoLand, -256f, Cell(view, EmptyChildCell).Heightmap);
        Assert.False(Cell(view, LandlessChildCell).HasLandRecord);
        Assert.Equal(50f, Cell(view, OwnLandChildCell).Heightmap?.HeightOffset);
        Assert.Null(Cell(view, OwnLandChildCell).OwnLandHeightmap);
        Assert.Equal(0, Cell(view, EmptyChildCell).HiddenLandQuadrants);
        Assert.Equal(0, Cell(view, ParentCellAt00).HiddenLandQuadrants);
    }

    [Fact]
    public void Selected_view_output_for_oblivion_is_unchanged()
    {
        // Control: the view applies no TES4-era rule, so the same records under Oblivion keep the winning LANDs only.
        // Only Complete's reset clears what the plugin parse left (the seeded own LAND and hidden quadrants).
        var view = View(BethesdaGame.Oblivion, 0x0005);

        Assert.Null(Cell(view, LandlessChildCell).Heightmap);
        Assert.Equal(50f, Cell(view, OwnLandChildCell).Heightmap?.HeightOffset);
        Assert.Null(Cell(view, OwnLandChildCell).OwnLandHeightmap);
        Assert.Equal(0, Cell(view, EmptyChildCell).HiddenLandQuadrants);
        Assert.Equal(0, Cell(view, ParentCellAt00).HiddenLandQuadrants);
    }

    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Skyrim)]
    public void Selected_view_lays_the_plane_by_the_winning_land_identities(BethesdaGame game)
    {
        // Three cells of a world that does not remap, DNAM default land height 1000.0 (VHGT offset 125). Two surviving
        // LAND identities leave a cell without terrain, and the view cannot tell which LAND the engine loads, so it holds
        // no plane (near miss: a plane under a LAND record without heights). One LAND with visual data alone holds the
        // plane under it, and a LAND-less referenced cell holds one too (near miss: -2048.0, ignoring the DNAM).
        var order = PluginLoadOrder.Create(["A.esm"], false, _ => []);
        var versions = new List<LoadOrderRecordVersion>
        {
            V(ParentWorld, "WRLD"), V(ParentCellAt00, "CELL"), V(ParentCellAt10, "CELL"), V(ParentCellAt20, "CELL"),
            V(0x900, "LAND"), V(0x904, "LAND"), V(0x905, "LAND"), V(LandlessChildReference, "REFR")
        };
        var visuals = new LandVisualData();
        var records = new RecordCollection
        {
            Game = game,
            Worldspaces = [new() { FormId = ParentWorld, DefaultLandHeight = 1000f }],
            Cells =
            [
                GridCell(ParentCellAt00, ParentWorld, 0), GridCell(ParentCellAt10, ParentWorld, 1),
                GridCell(ParentCellAt20, ParentWorld, 2, LandlessChildReference)
            ]
        };
        var terrain = new List<SelectedLandComponent>
        {
            Land(0x900, ParentCellAt00, 10f), Land(0x904, ParentCellAt00, 20f),
            new(0x905, ParentCellAt10, "A.esm", "A.esm", 0x905, 24, null, visuals)
        };

        var view = LoadOrderSelectionView.FromSources(order, LoadOrderRecordIndex.Create(order, versions),
            [(order.Entries[0], records)], terrain);

        var ambiguous = Cell(view, ParentCellAt00);
        Assert.True(ambiguous.HasLandRecord);
        Assert.Null(ambiguous.Heightmap);
        var withoutHeights = Cell(view, ParentCellAt10);
        Assert.True(withoutHeights.HasLandRecord);
        AssertPlane(LandHeightmapOrigin.EngineDefaultNoHeights, 125f, withoutHeights.Heightmap);
        Assert.Same(visuals, withoutHeights.LandVisualData);
        var landless = Cell(view, ParentCellAt20);
        Assert.False(landless.HasLandRecord);
        AssertPlane(LandHeightmapOrigin.EngineDefaultNoLand, 125f, landless.Heightmap);
    }

    [Fact]
    public void Selected_view_with_a_missing_master_lays_no_plane_where_that_master_may_hold_the_land()
    {
        // B.esp loads without its master A.esm. A CELL the master owns may hold its LAND there, so it gets no plane even
        // with a reference (near miss: the reference alone drawing a plane over the master's terrain); B.esp's own
        // LAND-less CELL beside it gets one. B.esp's own world names a parent only A.esm holds, with PNAM bit 0: it may
        // remap in game, so no cell of it gets a plane (near miss: the unresolved parent read as no remap), while the
        // gate stays per world (near miss: no plane anywhere once a master is missing).
        var order = PluginLoadOrder.Create(["B.esp"], true, _ => ["A.esm"]);
        const uint masterWorld = 0x01000A10;
        const uint ownChildWorld = 0x00000A74;
        const uint masterCell = 0x01000810;
        const uint ownCell = 0x00000812;
        const uint ownChildCell = 0x00000814;
        var versions = new List<LoadOrderRecordVersion>
        {
            VB(0x00000A10, masterWorld, "WRLD"), VB(0x01000A74, ownChildWorld, "WRLD"),
            VB(0x00000810, masterCell, "CELL"), VB(0x01000812, ownCell, "CELL"), VB(0x01000814, ownChildCell, "CELL"),
            VB(0x01000910, 0x00000910, "REFR"), VB(0x01000911, 0x00000911, "REFR"), VB(0x01000912, 0x00000912, "REFR")
        };
        var records = new RecordCollection
        {
            Game = BethesdaGame.FalloutNewVegas,
            Worldspaces =
            [
                new() { FormId = 0x00000A10 },
                new() { FormId = 0x01000A74, ParentWorldspaceFormId = 0x00000A00, ParentUseFlags = 0x0005 }
            ],
            Cells =
            [
                GridCell(0x00000810, 0x00000A10, 0, 0x01000910), GridCell(0x01000812, 0x00000A10, 1, 0x01000911),
                GridCell(0x01000814, 0x01000A74, 0, 0x01000912)
            ]
        };

        var view = LoadOrderSelectionView.FromSources(order, LoadOrderRecordIndex.Create(order, versions),
            [(order.Entries[0], records)]);

        Assert.Equal("A.esm", order.GetOwner(masterCell));
        Assert.Null(Cell(view, masterCell).Heightmap);
        AssertPlane(LandHeightmapOrigin.EngineDefaultNoLand, -256f, Cell(view, ownCell).Heightmap);
        Assert.Null(Cell(view, ownChildCell).Heightmap);
    }

    private static LoadOrderSelectionView View(BethesdaGame game, ushort childParentUseFlags)
    {
        var order = PluginLoadOrder.Create(["A.esm"], false, _ => []);
        var versions = new List<LoadOrderRecordVersion>
        {
            V(ParentWorld, "WRLD"), V(ChildWorld, "WRLD"),
            V(ParentCellAt00, "CELL"), V(ParentCellAt10, "CELL"), V(ParentCellAt20, "CELL"),
            V(LandlessChildCell, "CELL"), V(OwnLandChildCell, "CELL"), V(EmptyChildCell, "CELL"),
            V(0x900, "LAND"), V(0x901, "LAND"), V(0x902, "LAND"), V(0x903, "LAND"),
            V(LandlessChildReference, "REFR"), V(OwnLandChildReference, "REFR")
        };
        var records = new RecordCollection
        {
            Game = game,
            Worldspaces =
            [
                new() { FormId = ParentWorld },
                new()
                {
                    FormId = ChildWorld, ParentWorldspaceFormId = ParentWorld,
                    ParentUseFlags = childParentUseFlags
                }
            ],
            Cells =
            [
                // A plugin parse leaves derived values on its cells; Complete must reset all of them.
                GridCell(ParentCellAt00, ParentWorld, 0) with { HiddenLandQuadrants = LandQuadrants.All },
                GridCell(ParentCellAt10, ParentWorld, 1), GridCell(ParentCellAt20, ParentWorld, 2),
                GridCell(LandlessChildCell, ChildWorld, 0, LandlessChildReference),
                GridCell(OwnLandChildCell, ChildWorld, 1, OwnLandChildReference) with
                {
                    OwnLandHeightmap = new LandHeightmap { HeightDeltas = new sbyte[1089], HeightOffset = 99f }
                },
                GridCell(EmptyChildCell, ChildWorld, 2)
            ]
        };
        var terrain = new List<SelectedLandComponent>
        {
            Land(0x900, ParentCellAt00, 10f), Land(0x902, ParentCellAt10, 20f), Land(0x903, ParentCellAt20, 30f),
            Land(0x901, OwnLandChildCell, 50f)
        };
        return LoadOrderSelectionView.FromSources(order, LoadOrderRecordIndex.Create(order, versions),
            [(order.Entries[0], records)], terrain);
    }

    private static CellRecord Cell(LoadOrderSelectionView view, uint formId)
    {
        return Assert.Single(view.Records.Cells, cell => cell.FormId == formId);
    }

    private static CellRecord GridCell(uint formId, uint worldspace, int gridX, uint? reference = null)
    {
        var cell = new CellRecord { FormId = formId, WorldspaceFormId = worldspace, GridX = gridX, GridY = 0 };
        if (reference is { } referenceFormId)
        {
            cell.PlacedObjects.Add(new PlacedReference
            {
                FormId = referenceFormId, BaseFormId = 0x7, X = gridX * 4096f + 100f, Y = 100f
            });
        }

        return cell;
    }

    private static SelectedLandComponent Land(uint formId, uint parentCell, float baseHeight)
    {
        var heightmap = new LandHeightmap { HeightDeltas = new sbyte[1089], HeightOffset = baseHeight };
        return new SelectedLandComponent(formId, parentCell, "A.esm", "A.esm", formId, 24, heightmap, null);
    }

    private static LoadOrderRecordVersion V(uint id, string signature)
    {
        return new LoadOrderRecordVersion("A.esm", "A.esm", id, id, signature, null, 0, 24);
    }

    private static LoadOrderRecordVersion VB(uint fileLocal, uint loadOrder, string signature)
    {
        return new LoadOrderRecordVersion("B.esp", "B.esp", fileLocal, loadOrder, signature, null, 0, 24);
    }

    private static void AssertPlane(LandHeightmapOrigin origin, float offset, LandHeightmap? heightmap)
    {
        var plane = Assert.IsType<LandHeightmap>(heightmap);
        Assert.Equal(origin, plane.Origin);
        Assert.True(plane.IsEngineDefault);
        Assert.Equal(offset, plane.HeightOffset);
        Assert.Equal(1089, plane.HeightDeltas.Length);
        Assert.DoesNotContain(plane.HeightDeltas, static delta => delta != 0);
    }
}
