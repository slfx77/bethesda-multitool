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
///     second step a bit 0 child shows holes and its own unused sculpts. TES4 output of the view is unchanged.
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
        // parse set aside is reset, and nothing is hidden without the remap.
        var view = View(BethesdaGame.Fallout3, 0x0004);

        Assert.Null(Cell(view, LandlessChildCell).Heightmap);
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
}
