using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Terrain;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Semantic.LoadOrder;

/// <summary>
///     A load order folded with <c>RecordCollection.MergeWith</c> (the World Map for Skyrim, and for a memory dump
///     over its Load Order) merges plugins each parsed alone, so each applied the Fallout 3 / New Vegas / Skyrim WRLD
///     PNAM bit 0 rule and the engine's land cull to itself only.
///     <c>CellLinkageHandler.ApplyParentLandRulesToMergedRecords</c> applies them again over the merged records
///     (TestOutput/pnam-parent-terrain-20261022, round 4), and re-derives TESObjectLAND::CreateLandscape's flat plane
///     over them, Oblivion included (TestOutput/flat-default-land-20261026), and Oblivion's remap cull, which hides
///     every quad of a WNAM child's cell whose object list is empty or whose CELL DATA has 0x08
///     (TestOutput/oblivion-remap-cull-20261026).
/// </summary>
public sealed class MergedParentLandTests
{
    private const uint Tamriel = 0x3C;
    private const uint Whiterun = 0x1A26F;
    private const ushort WhiterunFlags = 0x007F; // WhiterunWorld's PNAM: bit 0 set
    private const uint TamrielCellAtChildGrid = 0x800; // (6, -3)
    private const uint TamrielCellAtEmptyGrid = 0x801; // (5, -3)
    private const uint DlcTamrielCell = 0x03000800; // (20, 20), far from the child
    private const uint WhiterunPersistentCell = 0x1A270;
    private const uint OverriddenChildCell = 0x1A277; // (6, -3)
    private const uint MasterOnlyChildCell = 0x1A278; // (5, -3)
    private const uint MasterReference = 0x900;
    private const uint DlcPersistentReference = 0x03000950;

    private const uint Wasteland = 0x3C;
    private const uint Megaton = 0xA74;
    private const ushort MegatonFlags = 0xFFC5; // Fallout 3's MegatonWorld: bits 0, 2 and 6-15 set
    private const ushort MegatonFlagsWithoutBitZero = 0xFFC4;
    private const uint WastelandCell = 0x810; // (1, 1)
    private const uint WastelandCellEast = 0x811; // (2, 1)
    private const uint ChildCell = 0x820; // (1, 1)
    private const uint ChildCellEast = 0x821; // (2, 1)
    private const uint ChildReference = 0x920;

    private const uint StripWorld = 0x13B308;
    private const uint StripCell = 0x13B362; // TheStripWorldNew (4,2): XCLC byte 8 = 0x04 in FalloutNV.esm
    private const uint StripReference = 0x930;

    // Oblivion: Tamriel (above) and two of its WNAM children.
    private const uint AnvilWorld = 0x1C31A;
    private const uint SkingradWorld = 0x1C31D;
    private const uint TamrielCellAtAnvil = 0x840; // (-48, -9)
    private const uint TamrielCellAtSkingrad = 0x841; // (-18, 1)
    private const uint TamrielLandlessCell = 0x842; // (-17, 1), referenced and LAND-less
    private const uint AnvilCell = 0x850; // (-48, -9)
    private const uint SkingradPersistentCell = 0x860;
    private const uint SkingradCell = 0x861; // (-18, 1)
    private const uint SkingradCellEast = 0x862; // (-17, 1)
    private const uint AnvilReference = 0x950;
    private const uint TamrielReference = 0x951;
    private const uint PluginPersistentReference = 0x01000960;
    private const uint PluginChildWorld = 0x01000A00;
    private const uint PluginChildCell = 0x01000A01; // (-48, -9)

    [Fact]
    public void DlcChildCellOverride_DrawsTheMastersSourceLandAndTheMergedReferences()
    {
        // HearthFires-shaped: the DLC carries Tamriel (DNAM -27000) and WhiterunWorld (PNAM bit 0) but no Tamriel LAND
        // at the child's grid, overrides the child CELL with no LAND, no reference and XCLC byte 8 = 0x04, and adds a
        // persistent reference keyed to an empty master cell. Parsed alone, the DLC holds the flat default at -27000
        // (VHGT offset -3375), hidden whole, and the fold keeps it (control: round 3's World Map). The engine searches
        // Tamriel's files from the last for a LAND at the grid and finds the master's; the master's REFR keeps the
        // overridden cell drawn but for its north-west quadrant, and the DLC's persistent reference draws the other.
        // The DLC is parsed as RecordParser parses a plugin alone (EngineDefaultLandScope.Plugin): its flat stand-in
        // lies below Tamriel's default water (0.0), but its LAND is not in the file, so it is not drawn as after a
        // loading screen (near miss: the stand-in drawn with only its XCLC bit, 0x04, in the parse).
        var masterLand = Heightmap(10f, TamrielCellAtChildGrid);
        var masterVisualData = VisualData(TamrielCellAtChildGrid);
        var masterLandAtEmptyGrid = Heightmap(20f, TamrielCellAtEmptyGrid);
        var masterVisualDataAtEmptyGrid = VisualData(TamrielCellAtEmptyGrid);
        var master = Parsed(BethesdaGame.Skyrim,
            World(Tamriel, null, null, -27000f,
                WithVisualData(GridCell(TamrielCellAtChildGrid, Tamriel, 6, -3, masterLand), masterVisualData),
                WithVisualData(GridCell(TamrielCellAtEmptyGrid, Tamriel, 5, -3, masterLandAtEmptyGrid),
                    masterVisualDataAtEmptyGrid)),
            World(Whiterun, Tamriel, WhiterunFlags, null,
                PersistentCell(WhiterunPersistentCell, Whiterun),
                GridCell(OverriddenChildCell, Whiterun, 6, -3, reference: MasterReference),
                GridCell(MasterOnlyChildCell, Whiterun, 5, -3)));
        var dlc = Parsed(BethesdaGame.Skyrim, EngineDefaultLandScope.Plugin(1),
            World(Tamriel, null, null, -27000f,
                GridCell(DlcTamrielCell, Tamriel, 20, 20, Heightmap(40f, DlcTamrielCell))),
            World(Whiterun, Tamriel, WhiterunFlags, null,
                PersistentCell(WhiterunPersistentCell, Whiterun, Reference(DlcPersistentReference, 5, -3)),
                GridCell(OverriddenChildCell, Whiterun, 6, -3, hideFlags: 0x04)));
        var masterOnlyParsed = Cell(master, MasterOnlyChildCell);
        var dlcOverrideParsed = Cell(dlc, OverriddenChildCell);

        var merged = master.MergeWith(dlc);
        merged.RelinkWorldspaceCells();
        Assert.Equal(-3375f, Cell(merged, OverriddenChildCell).Heightmap?.HeightOffset);
        Assert.Equal(LandQuadrants.All, Cell(merged, OverriddenChildCell).HiddenLandQuadrants);

        CellLinkageHandler.ApplyParentLandRulesToMergedRecords(merged);

        var overridden = Cell(merged, OverriddenChildCell);
        Assert.Same(masterLand, overridden.Heightmap);
        Assert.Same(masterVisualData, overridden.LandVisualData);
        // Neither the DLC's flat default nor the source visual data the master's parse drew, which the merge keeps
        // beside it, is a LAND of the cell (near miss: keeping drawn visual data without the provenance test files
        // the source's as the cell's own).
        Assert.Null(overridden.OwnLandHeightmap);
        Assert.Null(overridden.OwnLandVisualData);
        Assert.Equal(0x04, overridden.HiddenLandQuadrants);
        var masterOnly = Cell(merged, MasterOnlyChildCell);
        Assert.Same(masterLandAtEmptyGrid, masterOnly.Heightmap);
        Assert.Same(masterVisualDataAtEmptyGrid, masterOnly.LandVisualData);
        Assert.Null(masterOnly.OwnLandVisualData);
        Assert.Equal(0, masterOnly.HiddenLandQuadrants);
        var whiterun = Assert.Single(merged.Worldspaces, static world => world.FormId == Whiterun);
        Assert.Contains(whiterun.Cells, cell => ReferenceEquals(cell, masterOnly));

        // Each plugin's parse is left as it was, the master-only cell the merge shared with it included.
        Assert.NotSame(masterOnlyParsed, masterOnly);
        Assert.Equal(LandQuadrants.All, masterOnlyParsed.HiddenLandQuadrants);
        Assert.Equal(-3375f, dlcOverrideParsed.Heightmap?.HeightOffset);
        Assert.Equal(LandQuadrants.All, dlcOverrideParsed.HiddenLandQuadrants);
        Assert.False(dlcOverrideParsed.LandShownAfterLoadingScreen);
    }

    [Fact]
    public void OverrideParsedWithoutTheParentWorld_SetsItsOwnLandAsideOnceMerged()
    {
        // A plugin that overrides a child cell without the parent WRLD cannot remap it alone (GetParentWorld finds no
        // parent), so its parse drew the cell's own LAND. Merged, the child remaps: its own LAND, stamped with the
        // cell's FormID, moves aside and the parent's is drawn (near miss: dropping every drawn component of a
        // remapped cell, which loses the own LAND). The plugin sits at an identity slot, as its parse leaves it: the
        // TES4 load-order rebaser clones a plugin at any other slot and copies no provenance stamp, so that plugin's
        // own LAND is not kept in OwnLand* (a stated approximation; 0 retail cells).
        var parentLand = Heightmap(5f, WastelandCell);
        var ownLand = Heightmap(500f, ChildCell);
        var master = Parsed(BethesdaGame.Fallout3,
            World(Wasteland, null, null, null, GridCell(WastelandCell, Wasteland, 1, 1, parentLand)),
            World(Megaton, Wasteland, MegatonFlags, null,
                GridCell(ChildCell, Megaton, 1, 1, reference: ChildReference)));
        var plugin = Parsed(BethesdaGame.Fallout3,
            World(Megaton, Wasteland, MegatonFlags, null,
                GridCell(ChildCell, Megaton, 1, 1, ownLand, reference: ChildReference)));
        Assert.Same(ownLand, Cell(plugin, ChildCell).Heightmap);

        var merged = master.MergeWith(plugin);
        merged.RelinkWorldspaceCells();
        CellLinkageHandler.ApplyParentLandRulesToMergedRecords(merged);

        var cell = Cell(merged, ChildCell);
        Assert.Same(parentLand, cell.Heightmap);
        Assert.Same(ownLand, cell.OwnLandHeightmap);
        Assert.Equal(0, cell.HiddenLandQuadrants);
    }

    [Fact]
    public void LaterWorldRecordClearingBitZero_DrawsTheCellsOwnLandAgain()
    {
        // The master's parse drew the parent's LAND and set the cell's own aside; a later WRLD override without bit 0
        // stops the remap, so the cell draws its own LAND and nothing culls it for an empty list (near miss: keeping
        // the master's parent terrain and its empty-list cull). The east twin's own LAND is visual data only, set
        // aside the same way, and is drawn again too (near miss: drawing OwnLand* back only when it holds heights).
        var ownLand = Heightmap(500f, ChildCell);
        var ownVisualDataOnly = VisualData(ChildCellEast);
        var master = Parsed(BethesdaGame.Fallout3,
            World(Wasteland, null, null, null,
                GridCell(WastelandCell, Wasteland, 1, 1, Heightmap(5f, WastelandCell)),
                GridCell(WastelandCellEast, Wasteland, 2, 1, Heightmap(6f, WastelandCellEast))),
            World(Megaton, Wasteland, MegatonFlags, null,
                GridCell(ChildCell, Megaton, 1, 1, ownLand),
                WithVisualData(GridCell(ChildCellEast, Megaton, 2, 1), ownVisualDataOnly)));
        Assert.Same(ownLand, Cell(master, ChildCell).OwnLandHeightmap);
        Assert.Same(ownVisualDataOnly, Cell(master, ChildCellEast).OwnLandVisualData);
        var plugin = Parsed(BethesdaGame.Fallout3, World(Megaton, Wasteland, MegatonFlagsWithoutBitZero, null));

        var merged = master.MergeWith(plugin);
        merged.RelinkWorldspaceCells();
        CellLinkageHandler.ApplyParentLandRulesToMergedRecords(merged);

        var cell = Cell(merged, ChildCell);
        Assert.Same(ownLand, cell.Heightmap);
        Assert.Null(cell.OwnLandHeightmap);
        Assert.Equal(0, cell.HiddenLandQuadrants);
        var twin = Cell(merged, ChildCellEast);
        Assert.Same(ownVisualDataOnly, twin.LandVisualData);
        Assert.Null(twin.OwnLandVisualData);
        // Its LAND has no heights and the world no longer remaps, so it loads over CreateLandscape's flat grid at
        // Megaton's own default land height (no DNAM: -2048.0; near miss: no terrain under the visual data).
        AssertPlane(LandHeightmapOrigin.EngineDefaultNoHeights, -256f, twin.Heightmap);
    }

    [Fact]
    public void PluginOverrideWithoutXclcByteEight_HidesNothingWhateverItsMasterStored()
    {
        // TESObjectCELL::Load's DATA case re-creates the exterior data with byte 8 = 0 before XCLC fills it
        // (CreateCellData: Fallout 3 0x00741A20, New Vegas 0x823802E8), so an override whose 8-byte XCLC has no byte
        // 8 hides nothing though its master hid south-east (near miss: taking the master's byte, as a dump cell
        // does). The master's LAND survives the override, which ships none.
        var master = Parsed(BethesdaGame.Fallout3,
            World(Wasteland, null, null, null,
                GridCell(WastelandCell, Wasteland, 1, 1, Heightmap(5f, WastelandCell), hideFlags: 0x02)));
        var plugin = Parsed(BethesdaGame.Fallout3,
            World(Wasteland, null, null, null, GridCell(WastelandCell, Wasteland, 1, 1)));

        var merged = master.MergeWith(plugin);
        merged.RelinkWorldspaceCells();
        CellLinkageHandler.ApplyParentLandRulesToMergedRecords(merged);

        Assert.Equal(0, Cell(merged, WastelandCell).HiddenLandQuadrants);
        Assert.Equal(5f, Cell(merged, WastelandCell).Heightmap?.HeightOffset);
    }

    [Fact]
    public void DumpCellWithoutXclcByteEight_TakesTheLoadOrdersByte()
    {
        // BMT reads no XCLC byte 8 from a memory dump, so merged over the Load Order a dump of TheStripWorldNew (4,2)
        // drew the north-west quadrant FalloutNV.esm hides. Given the Load Order's records the helper takes their
        // byte; the dump's own terrain stays. Control: without them it is the plugin-only reading, which hides none.
        var loadOrder = Parsed(BethesdaGame.FalloutNewVegas,
            World(StripWorld, null, null, null,
                GridCell(StripCell, StripWorld, 4, 2, Heightmap(5f, StripCell), 0x04, StripReference)));
        var dump = Parsed(BethesdaGame.FalloutNewVegas,
            World(StripWorld, null, null, null,
                GridCell(StripCell, StripWorld, 4, 2, Heightmap(6f, StripCell), reference: StripReference)));

        var withRecords = loadOrder.MergeWith(dump);
        withRecords.RelinkWorldspaceCells();
        CellLinkageHandler.ApplyParentLandRulesToMergedRecords(withRecords, loadOrder);
        var withoutRecords = loadOrder.MergeWith(dump);
        withoutRecords.RelinkWorldspaceCells();
        CellLinkageHandler.ApplyParentLandRulesToMergedRecords(withoutRecords);

        Assert.Equal(0x04, Cell(withRecords, StripCell).HiddenLandQuadrants);
        Assert.Equal(6f, Cell(withRecords, StripCell).Heightmap?.HeightOffset);
        Assert.Equal(0, Cell(withoutRecords, StripCell).HiddenLandQuadrants);
    }

    [Fact]
    public void DumpPreviewMasterTerrainOff_PreservesCapturedTerrainAndLeavesTheMissingCellEmpty()
    {
        var (master, dump, merged) = DumpTerrainPreview(useMasterTerrain: false);
        var captured = Cell(dump, ChildCell);
        var mergedBefore = Cell(merged, ChildCell);
        Assert.Null(Cell(merged, ChildCellEast).Heightmap);

        CellLinkageHandler.ApplyParentLandRulesToMergedRecords(merged, master, preserveEffectiveTerrain: true);

        var cell = Cell(merged, ChildCell);
        Assert.NotSame(mergedBefore, cell);
        Assert.Same(captured.Heightmap, cell.Heightmap);
        Assert.Same(captured.LandVisualData, cell.LandVisualData);
        Assert.Same(captured.CapturedLandHeightmap, cell.CapturedLandHeightmap);
        Assert.Null(cell.OwnLandHeightmap);
        Assert.Null(cell.OwnLandVisualData);
        Assert.Null(Cell(merged, ChildCellEast).Heightmap);
        Assert.Null(Cell(merged, ChildCellEast).LandVisualData);
        Assert.Equal(0x04, cell.HiddenLandQuadrants);
        Assert.Equal(0x02, Cell(merged, ChildCellEast).HiddenLandQuadrants);
        Assert.Equal(LandQuadrants.All, captured.HiddenLandQuadrants);
        Assert.Null(Cell(dump, ChildCellEast).Heightmap);
    }

    [Fact]
    public void DumpPreviewMasterTerrainOn_PreservesCapturedFieldsAndTheSelectedMasterHoleFill()
    {
        var (master, dump, merged) = DumpTerrainPreview(useMasterTerrain: true);
        var captured = Cell(dump, ChildCell);
        var selectedFallback = Cell(merged, ChildCellEast);
        Assert.Same(Cell(master, ChildCellEast).Heightmap, selectedFallback.Heightmap);
        Assert.Same(Cell(master, ChildCellEast).LandVisualData!.VertexColors,
            selectedFallback.LandVisualData!.VertexColors);

        CellLinkageHandler.ApplyParentLandRulesToMergedRecords(merged, master, preserveEffectiveTerrain: true);

        var cell = Cell(merged, ChildCell);
        Assert.Same(captured.Heightmap, cell.Heightmap);
        Assert.Same(captured.LandVisualData!.VertexColors, cell.LandVisualData!.VertexColors);
        Assert.Same(captured.CapturedLandHeightmap, cell.CapturedLandHeightmap);
        Assert.Null(cell.OwnLandHeightmap);
        Assert.Same(selectedFallback.Heightmap, Cell(merged, ChildCellEast).Heightmap);
        Assert.Same(selectedFallback.LandVisualData, Cell(merged, ChildCellEast).LandVisualData);
        Assert.Null(Cell(merged, ChildCellEast).OwnLandHeightmap);
        Assert.Equal(0x04, cell.HiddenLandQuadrants);
        Assert.Equal(0x02, Cell(merged, ChildCellEast).HiddenLandQuadrants);
        Assert.Equal(LandQuadrants.All, captured.HiddenLandQuadrants);
        Assert.Null(Cell(dump, ChildCellEast).Heightmap);
    }

    [Theory]
    [InlineData(BethesdaGame.Oblivion)]
    [InlineData(BethesdaGame.Fallout4)]
    public void OtherGamesKeepCellsWithRecordHeightsAsMerged(BethesdaGame game)
    {
        // The TES4-era rule runs per plugin only and Fallout 4's land rules are unread, so the helper resets nothing.
        // Oblivion re-derives CreateLandscape's flat plane, which never writes a cell with record heights, and its
        // remap cull, which copies only a cell whose mask changes (this world does not remap), so that cell stays the
        // merged instance the plugins' parses share (near miss: copying every gridded cell).
        var first = Parsed(game,
            World(Wasteland, null, null, null, GridCell(WastelandCell, Wasteland, 1, 1, Heightmap(5f, WastelandCell))));
        var merged = first.MergeWith(Parsed(game, World(Megaton, Wasteland, MegatonFlags, null)));
        merged.RelinkWorldspaceCells();
        var before = Assert.Single(merged.Cells);

        CellLinkageHandler.ApplyParentLandRulesToMergedRecords(merged);

        Assert.Same(before, Assert.Single(merged.Cells));
    }

    [Fact]
    public void OblivionMerge_RedrawsPlanesOnlyInWorldsWithoutAResolvedWnam()
    {
        // Oblivion draws CreateLandscape's flat plane at -2048.0 in every world whose WNAM does not resolve, whatever its
        // DNAM. A plugin parsed without the child world's parent laid a plane under the child's LAND-less cell; merged,
        // the WNAM resolves, the child remaps and the plane goes (near miss: keeping the plugin's plane). The parent
        // world's LAND-less referenced cell holds the plane at -256 (near miss: the DNAM's 125). The remapped child's
        // cells are culled by their lists: the referenced one is drawn and the empty one beside it is hidden whole
        // (near miss: keeping the lone parse's mask, which culled nothing where the WNAM did not resolve).
        var master = Parsed(BethesdaGame.Oblivion,
            World(Wasteland, null, null, 1000f,
                GridCell(WastelandCell, Wasteland, 1, 1, Heightmap(5f, WastelandCell)),
                GridCell(WastelandCellEast, Wasteland, 2, 1, reference: ChildReference + 2)));
        var plugin = Parsed(BethesdaGame.Oblivion,
            World(Megaton, Wasteland, null, null, GridCell(ChildCellEast, Megaton, 2, 1, reference: ChildReference),
                GridCell(ChildCell, Megaton, 1, 1)));
        var pluginPlane = Cell(plugin, ChildCellEast).Heightmap;
        Assert.Equal(LandHeightmapOrigin.EngineDefaultNoLand, pluginPlane?.Origin);
        Assert.Equal(0, Cell(plugin, ChildCell).HiddenLandQuadrants);

        var merged = master.MergeWith(plugin);
        merged.RelinkWorldspaceCells();
        CellLinkageHandler.ApplyParentLandRulesToMergedRecords(merged);

        Assert.Null(Cell(merged, ChildCellEast).Heightmap);
        AssertPlane(LandHeightmapOrigin.EngineDefaultNoLand, -256f, Cell(merged, WastelandCellEast).Heightmap);
        Assert.Equal(5f, Cell(merged, WastelandCell).Heightmap?.HeightOffset);
        Assert.Equal(0, Cell(merged, ChildCellEast).HiddenLandQuadrants);
        Assert.Equal(LandQuadrants.All, Cell(merged, ChildCell).HiddenLandQuadrants);
        Assert.Null(Cell(merged, ChildCell).Heightmap);
        // The plugin's parse keeps its plane and its mask: the merge copied each cell before writing it.
        Assert.Same(pluginPlane, Cell(plugin, ChildCellEast).Heightmap);
        Assert.Equal(0, Cell(plugin, ChildCell).HiddenLandQuadrants);
    }

    [Fact]
    public void OblivionMerge_MasterReferencesKeepAnOverriddenChildCellDrawn()
    {
        // A plugin carries Tamriel and AnvilWorld and overrides a child CELL without its references. Parsed alone, the
        // override's list is empty, so its parse culls it whole, and the fold keeps that mask (MergeCellPair takes the
        // override's; the control). In game the master's references are listed in the cell under the override's CELL
        // record (V-4: the gates Read; the ESP startup listing and the override-DATA rule Inferred), so the merged cell
        // is drawn (near miss: keeping the override's mask). The plugin's parse keeps its own.
        var master = Parsed(BethesdaGame.Oblivion,
            World(Tamriel, null, null, null,
                GridCell(TamrielCellAtAnvil, Tamriel, -48, -9, Heightmap(5f, TamrielCellAtAnvil))),
            World(AnvilWorld, Tamriel, null, null,
                GridCell(AnvilCell, AnvilWorld, -48, -9, reference: AnvilReference, flags: 0x02)));
        var plugin = Parsed(BethesdaGame.Oblivion,
            World(Tamriel, null, null, null),
            World(AnvilWorld, Tamriel, null, null, GridCell(AnvilCell, AnvilWorld, -48, -9, flags: 0x02)));
        var pluginParsed = Cell(plugin, AnvilCell);
        Assert.Equal(LandQuadrants.All, pluginParsed.HiddenLandQuadrants);

        var merged = master.MergeWith(plugin);
        merged.RelinkWorldspaceCells();
        Assert.Equal(LandQuadrants.All, Cell(merged, AnvilCell).HiddenLandQuadrants);
        CellLinkageHandler.ApplyParentLandRulesToMergedRecords(merged);

        Assert.Equal(0, Cell(merged, AnvilCell).HiddenLandQuadrants);
        Assert.Single(Cell(merged, AnvilCell).PlacedObjects);
        Assert.Equal(LandQuadrants.All, pluginParsed.HiddenLandQuadrants);
    }

    [Fact]
    public void OblivionMerge_PluginPersistentReferenceDrawsAnEmptyMasterCell()
    {
        // A plugin overrides the child world's persistent cell with a new persistent reference whose position keys to a
        // master cell that holds none, and leaves that cell alone (DLCFrostcrag and DLCVileLair key theirs to drawn
        // cells). The master's parse culled the cell whole; merged, 0x004F03F0 lists the reference there, so it is
        // drawn (near miss: no recompute). The merge shares the master's instance, so the helper copies it (near miss:
        // writing the master's parse in place).
        var master = Parsed(BethesdaGame.Oblivion,
            World(Tamriel, null, null, null,
                GridCell(TamrielCellAtSkingrad, Tamriel, -18, 1, Heightmap(5f, TamrielCellAtSkingrad))),
            World(SkingradWorld, Tamriel, null, null,
                PersistentCell(SkingradPersistentCell, SkingradWorld), GridCell(SkingradCell, SkingradWorld, -18, 1)));
        var masterParsed = Cell(master, SkingradCell);
        Assert.Equal(LandQuadrants.All, masterParsed.HiddenLandQuadrants);
        var plugin = Parsed(BethesdaGame.Oblivion,
            World(SkingradWorld, Tamriel, null, null,
                PersistentCell(SkingradPersistentCell, SkingradWorld, Reference(PluginPersistentReference, -18, 1))));

        var merged = master.MergeWith(plugin);
        merged.RelinkWorldspaceCells();
        Assert.Same(masterParsed, Cell(merged, SkingradCell));
        CellLinkageHandler.ApplyParentLandRulesToMergedRecords(merged);

        var cell = Cell(merged, SkingradCell);
        Assert.Equal(0, cell.HiddenLandQuadrants);
        Assert.NotSame(masterParsed, cell);
        Assert.Equal(LandQuadrants.All, masterParsed.HiddenLandQuadrants);
        var world = Assert.Single(merged.Worldspaces, static candidate => candidate.FormId == SkingradWorld);
        Assert.Contains(world.Cells, candidate => ReferenceEquals(candidate, cell));
    }

    [Theory]
    [InlineData(0x02u, 0x0Au, LandQuadrants.All)]
    [InlineData(0x0Au, 0x02u, (byte)0)]
    public void OblivionMerge_OverrideDataGovernsTheHideLandFlag(uint masterFlags, uint overrideFlags, byte expected)
    {
        // LoadCell never reloads a CELL record already loaded, so the DATA in effect is the one an ESP's override
        // loaded at startup (V-4: the gates Read; the ESP startup listing and the override-DATA rule Inferred), as
        // MergeCellPair keeps it. The master's reference keeps the list from being empty, so DATA 0x08 alone decides
        // (near misses: the master's DATA winning; DATA 0x08 ignored).
        var master = Parsed(BethesdaGame.Oblivion,
            World(Tamriel, null, null, null),
            World(AnvilWorld, Tamriel, null, null,
                GridCell(AnvilCell, AnvilWorld, -48, -9, reference: AnvilReference, flags: masterFlags)));
        var plugin = Parsed(BethesdaGame.Oblivion,
            World(AnvilWorld, Tamriel, null, null, GridCell(AnvilCell, AnvilWorld, -48, -9, flags: overrideFlags)));

        var merged = master.MergeWith(plugin);
        merged.RelinkWorldspaceCells();
        CellLinkageHandler.ApplyParentLandRulesToMergedRecords(merged);

        Assert.Equal(overrideFlags, Cell(merged, AnvilCell).Flags);
        Assert.Equal(expected, Cell(merged, AnvilCell).HiddenLandQuadrants);
    }

    [Fact]
    public void OblivionMerge_PluginWithoutTheParentWorldRemapsOnceMerged()
    {
        // A plugin adds a child world whose WNAM names a master world it does not carry. Alone the WNAM does not
        // resolve, so nothing is culled; merged it resolves, and the plugin's empty cell is hidden whole (V-4: the
        // gates Read, the ESP startup listing Inferred; near miss: keeping the lone parse's mask). The plugin's parse
        // keeps its own.
        var master = Parsed(BethesdaGame.Oblivion,
            World(Tamriel, null, null, null,
                GridCell(TamrielCellAtAnvil, Tamriel, -48, -9, Heightmap(5f, TamrielCellAtAnvil))));
        var plugin = Parsed(BethesdaGame.Oblivion,
            World(PluginChildWorld, Tamriel, null, null, GridCell(PluginChildCell, PluginChildWorld, -48, -9)));
        Assert.Equal(0, Cell(plugin, PluginChildCell).HiddenLandQuadrants);

        var merged = master.MergeWith(plugin);
        merged.RelinkWorldspaceCells();
        CellLinkageHandler.ApplyParentLandRulesToMergedRecords(merged);

        Assert.Equal(LandQuadrants.All, Cell(merged, PluginChildCell).HiddenLandQuadrants);
        Assert.Equal(0, Cell(plugin, PluginChildCell).HiddenLandQuadrants);
    }

    [Fact]
    public void OblivionMerge_DumpPreviewStillCulls()
    {
        // A dump preview keeps the terrain its capture selected and lays no plane, but the cull is a draw rule over the
        // merged references and CELL records and still runs: the cell the plugin's persistent reference keys to is
        // drawn and its empty neighbor is hidden whole (near miss: returning before the cull, as the helper did). No
        // plane is re-derived: Tamriel's referenced LAND-less cell keeps the master parse's instance and its plane
        // (near miss: running the plane step, which copies it).
        var master = Parsed(BethesdaGame.Oblivion,
            World(Tamriel, null, null, null,
                GridCell(TamrielCellAtSkingrad, Tamriel, -18, 1, Heightmap(5f, TamrielCellAtSkingrad)),
                GridCell(TamrielLandlessCell, Tamriel, -17, 1, reference: TamrielReference)),
            World(SkingradWorld, Tamriel, null, null,
                PersistentCell(SkingradPersistentCell, SkingradWorld), GridCell(SkingradCell, SkingradWorld, -18, 1),
                GridCell(SkingradCellEast, SkingradWorld, -17, 1)));
        var masterPlaneCell = Cell(master, TamrielLandlessCell);
        Assert.Equal(LandHeightmapOrigin.EngineDefaultNoLand, masterPlaneCell.Heightmap?.Origin);
        var plugin = Parsed(BethesdaGame.Oblivion,
            World(SkingradWorld, Tamriel, null, null,
                PersistentCell(SkingradPersistentCell, SkingradWorld, Reference(PluginPersistentReference, -18, 1))));

        var preview = master.MergeWith(plugin);
        preview.RelinkWorldspaceCells();
        CellLinkageHandler.ApplyParentLandRulesToMergedRecords(preview, preserveEffectiveTerrain: true);

        Assert.Equal(0, Cell(preview, SkingradCell).HiddenLandQuadrants);
        Assert.Equal(LandQuadrants.All, Cell(preview, SkingradCellEast).HiddenLandQuadrants);
        Assert.Same(masterPlaneCell, Cell(preview, TamrielLandlessCell));
    }

    [Fact]
    public void DlcOverrideWithoutLand_KeepsTheMastersLand()
    {
        // A later plugin overrides a referenced Wasteland CELL and ships no LAND for it; judged alone, its parse laid a
        // flat plane there. The engine still loads the master's LAND for the cell, and the merge keeps it (near miss: the
        // override's plane winning over the master's heights, the order MergeCellPair takes for any other heightmap).
        var masterLand = Heightmap(5f, WastelandCell);
        var master = Parsed(BethesdaGame.Fallout3,
            World(Wasteland, null, null, null, GridCell(WastelandCell, Wasteland, 1, 1, masterLand)));
        var dlc = Parsed(BethesdaGame.Fallout3,
            World(Wasteland, null, null, null, GridCell(WastelandCell, Wasteland, 1, 1, reference: ChildReference)));
        Assert.Equal(LandHeightmapOrigin.EngineDefaultNoLand, Cell(dlc, WastelandCell).Heightmap?.Origin);

        var merged = master.MergeWith(dlc);
        merged.RelinkWorldspaceCells();
        CellLinkageHandler.ApplyParentLandRulesToMergedRecords(merged);

        Assert.Same(masterLand, Cell(merged, WastelandCell).Heightmap);
    }

    [Fact]
    public void LaterLandWithoutVhgtDrawsItsPlaneOverTheMastersHeights()
    {
        // A later plugin's LAND for the cell has no VHGT (its parse holds the plane under it, HasLandRecord set). That
        // LAND wins and loads over CreateLandscape's grid, so the merged cell draws the plane, not the master's heights
        // (near miss: the master's heights filling in, as they do under an override without a LAND).
        var master = Parsed(BethesdaGame.FalloutNewVegas,
            World(Wasteland, null, null, null, GridCell(WastelandCell, Wasteland, 1, 1, Heightmap(5f, WastelandCell))));
        var laterCell = GridCell(WastelandCell, Wasteland, 1, 1);
        laterCell.HasLandRecord = true;
        var plugin = Parsed(BethesdaGame.FalloutNewVegas, World(Wasteland, null, null, null, laterCell));
        Assert.Equal(LandHeightmapOrigin.EngineDefaultNoHeights, Cell(plugin, WastelandCell).Heightmap?.Origin);

        var merged = master.MergeWith(plugin);
        merged.RelinkWorldspaceCells();
        CellLinkageHandler.ApplyParentLandRulesToMergedRecords(merged);

        var cell = Cell(merged, WastelandCell);
        Assert.True(cell.HasLandRecord);
        AssertPlane(LandHeightmapOrigin.EngineDefaultNoHeights, -256f, cell.Heightmap);
    }

    [Fact]
    public void MergedPlaneTakesTheMergedDnam()
    {
        // A later WRLD override changes the DNAM default land height from 1000.0 to 500.0. The master's parse laid its
        // plane at 1000.0 (VHGT offset 125); merged, the plane is re-derived at the winning record's 500.0 (offset 62.5;
        // near miss: keeping the master parse's plane). The master's parse keeps its own.
        var master = Parsed(BethesdaGame.Fallout3,
            World(Wasteland, null, null, 1000f,
                GridCell(WastelandCell, Wasteland, 1, 1, Heightmap(5f, WastelandCell)),
                GridCell(WastelandCellEast, Wasteland, 2, 1, reference: ChildReference)));
        AssertPlane(LandHeightmapOrigin.EngineDefaultNoLand, 125f, Cell(master, WastelandCellEast).Heightmap);
        var plugin = Parsed(BethesdaGame.Fallout3, World(Wasteland, null, null, 500f));

        var merged = master.MergeWith(plugin);
        merged.RelinkWorldspaceCells();
        CellLinkageHandler.ApplyParentLandRulesToMergedRecords(merged);

        AssertPlane(LandHeightmapOrigin.EngineDefaultNoLand, 62.5f, Cell(merged, WastelandCellEast).Heightmap);
        AssertPlane(LandHeightmapOrigin.EngineDefaultNoLand, 125f, Cell(master, WastelandCellEast).Heightmap);
    }

    [Fact]
    public void MergeReDerivesTheIslandBound()
    {
        // A plugin adds two unreferenced LAND-less cells, two and three cells east of the master's LAND. Alone, nothing
        // authored lies near them, so its parse lays no plane; merged, the master's LAND lies within the bound of the
        // first, which holds the plane (near miss: keeping the parse's island), and the second stays an island: a plane
        // is not authored content (near miss: the bound growing cell by cell across the grid).
        var master = Parsed(BethesdaGame.Fallout3,
            World(Wasteland, null, null, null, GridCell(WastelandCell, Wasteland, 1, 1, Heightmap(5f, WastelandCell))));
        var plugin = Parsed(BethesdaGame.Fallout3,
            World(Wasteland, null, null, null,
                GridCell(0x01000830, Wasteland, 3, 1), GridCell(0x01000831, Wasteland, 4, 1)));
        Assert.Null(Cell(plugin, 0x01000830).Heightmap);

        var merged = master.MergeWith(plugin);
        merged.RelinkWorldspaceCells();
        CellLinkageHandler.ApplyParentLandRulesToMergedRecords(merged);

        AssertPlane(LandHeightmapOrigin.EngineDefaultNoLand, -256f, Cell(merged, 0x01000830).Heightmap);
        Assert.Null(Cell(merged, 0x01000831).Heightmap);
    }

    [Fact]
    public void DumpPreview_SynthesizesNoPlane()
    {
        // A dump preview keeps the terrain its capture selected: BMT reads no LAND presence from a dump, so a dump cell
        // without captured terrain gets no flat plane (near miss: the load-order scope), while the cull still runs (XCLC
        // byte 8 = 0x02 hides south-east). Control: the same records merged as a load order lay the plane.
        var master = Parsed(BethesdaGame.FalloutNewVegas,
            World(StripWorld, null, null, null, GridCell(StripCell, StripWorld, 4, 2, Heightmap(5f, StripCell))));
        var dumpWorld = World(StripWorld, null, null, null,
            GridCell(StripCell + 1, StripWorld, 5, 2, hideFlags: 0x02, reference: StripReference));
        var dump = new RecordCollection
        {
            Game = BethesdaGame.FalloutNewVegas, Worldspaces = [dumpWorld], Cells = [.. dumpWorld.Cells]
        };

        var preview = master.MergeWith(dump, carryBaseTerrainIntoCells: false);
        preview.RelinkWorldspaceCells();
        CellLinkageHandler.ApplyParentLandRulesToMergedRecords(preview, master, preserveEffectiveTerrain: true);
        var loadOrder = master.MergeWith(dump);
        loadOrder.RelinkWorldspaceCells();
        CellLinkageHandler.ApplyParentLandRulesToMergedRecords(loadOrder);

        Assert.Null(Cell(preview, StripCell + 1).Heightmap);
        Assert.Equal(0x02, Cell(preview, StripCell + 1).HiddenLandQuadrants);
        AssertPlane(LandHeightmapOrigin.EngineDefaultNoLand, -256f, Cell(loadOrder, StripCell + 1).Heightmap);
        Assert.Equal(0x02, Cell(loadOrder, StripCell + 1).HiddenLandQuadrants);
    }

    [Fact]
    public void DumpPreview_SkyrimCapturedLandUnderTheWater_IsDrawnAsAfterALoadingScreen()
    {
        // A dump preview keeps its captured terrain and decides the water over it: the captured child cell lies at
        // -14,400, below Tamriel's DNAM water (-14,000), so it keeps its water, and with an empty reference list it is
        // drawn as after a loading-screen arrival, hidden only by the master's XCLC byte 8 (0x02). Its master parse,
        // over Tamriel's LAND at -13,600, leaves it dry and hidden whole. Near misses: skipping the rule under
        // preserveEffectiveTerrain (All); deciding over the source LAND instead of the captured terrain (-13,600: dry,
        // All); dropping the master's byte (0).
        var master = Parsed(BethesdaGame.Skyrim,
            World(Tamriel, null, null, -27000f,
                GridCell(TamrielCellAtChildGrid, Tamriel, 1, 1, Heightmap(-1700f, TamrielCellAtChildGrid))) with
            {
                DefaultWaterHeight = -14_000f
            },
            World(Whiterun, Tamriel, WhiterunFlags, null,
                GridCell(OverriddenChildCell, Whiterun, 1, 1, hideFlags: 0x02)));
        Assert.Equal(LandQuadrants.All, Cell(master, OverriddenChildCell).HiddenLandQuadrants);
        Assert.False(Cell(master, OverriddenChildCell).LandShownAfterLoadingScreen);
        var captured = GridCell(OverriddenChildCell, Whiterun, 1, 1, Heightmap(-1800f, OverriddenChildCell)) with
        {
            HiddenLandQuadrants = LandQuadrants.All
        };
        var worlds = new List<WorldspaceRecord>
        {
            World(Tamriel, null, null, -27000f) with { DefaultWaterHeight = -14_000f },
            World(Whiterun, Tamriel, WhiterunFlags, null, captured)
        };
        var dump = new RecordCollection
        {
            Game = BethesdaGame.Skyrim, Worldspaces = worlds, Cells = [.. worlds.SelectMany(world => world.Cells)]
        };
        var merged = master.MergeWith(dump, carryBaseTerrainIntoCells: false);
        merged.RelinkWorldspaceCells();

        CellLinkageHandler.ApplyParentLandRulesToMergedRecords(merged, master, preserveEffectiveTerrain: true);

        var cell = Cell(merged, OverriddenChildCell);
        Assert.Same(captured.Heightmap, cell.Heightmap);
        Assert.Equal(0x02, cell.HiddenLandQuadrants);
        Assert.True(cell.LandShownAfterLoadingScreen);
    }

    [Fact]
    public void DumpPreview_SkyrimCapturedRuntimeMeshUnderTheWater_IsDrawnAsAfterALoadingScreen()
    {
        // A dump cell may hold only a runtime terrain mesh (no heightmap). Its LAND is loaded heights, not
        // CreateLandscape's stand-in, so a dump preview (scope None) decides the water over the mesh: flat at -14,400,
        // below Tamriel's DNAM water (-14,000), kept; drawn as after a loading-screen arrival, hidden only by the
        // master's XCLC byte 8 (0x02). Tamriel states no DNAM land height, so the default (-2048) would leave the cell
        // dry: only the mesh keeps the water. Near misses: HoldsLoadedHeights without its runtime-mesh branch (the
        // scope withholds the rule: All, flag false); the mesh ignored by the water rule (dry: All).
        var master = Parsed(BethesdaGame.Skyrim,
            World(Tamriel, null, null, null,
                GridCell(TamrielCellAtChildGrid, Tamriel, 1, 1, Heightmap(-1700f, TamrielCellAtChildGrid))) with
            {
                DefaultWaterHeight = -14_000f
            },
            World(Whiterun, Tamriel, WhiterunFlags, null,
                GridCell(OverriddenChildCell, Whiterun, 1, 1, hideFlags: 0x02)));
        Assert.Equal(LandQuadrants.All, Cell(master, OverriddenChildCell).HiddenLandQuadrants);
        var mesh = FlatRuntimeMesh(1, 1, -14_400f);
        var captured = GridCell(OverriddenChildCell, Whiterun, 1, 1) with
        {
            RuntimeTerrainMesh = mesh, HiddenLandQuadrants = LandQuadrants.All
        };
        var worlds = new List<WorldspaceRecord>
        {
            World(Tamriel, null, null, null) with { DefaultWaterHeight = -14_000f },
            World(Whiterun, Tamriel, WhiterunFlags, null, captured)
        };
        var dump = new RecordCollection
        {
            Game = BethesdaGame.Skyrim, Worldspaces = worlds, Cells = [.. worlds.SelectMany(world => world.Cells)]
        };
        var merged = master.MergeWith(dump, carryBaseTerrainIntoCells: false);
        merged.RelinkWorldspaceCells();

        CellLinkageHandler.ApplyParentLandRulesToMergedRecords(merged, master, preserveEffectiveTerrain: true);

        var cell = Cell(merged, OverriddenChildCell);
        Assert.Null(cell.Heightmap);
        Assert.Same(mesh, cell.RuntimeTerrainMesh);
        Assert.Equal(0x02, cell.HiddenLandQuadrants);
        Assert.True(cell.LandShownAfterLoadingScreen);
    }

    /// <summary>A complete 33 x 33 runtime mesh over cell (gridX, gridY), all at <paramref name="z" />.</summary>
    private static RuntimeTerrainMesh FlatRuntimeMesh(int gridX, int gridY, float z)
    {
        var vertices = new float[RuntimeTerrainMesh.VertexCount * 3];
        for (var y = 0; y < RuntimeTerrainMesh.GridSize; y++)
        {
            for (var x = 0; x < RuntimeTerrainMesh.GridSize; x++)
            {
                var index = y * RuntimeTerrainMesh.GridSize + x;
                vertices[index * 3] = gridX * 4096f + x * 128f;
                vertices[index * 3 + 1] = gridY * 4096f + y * 128f;
                vertices[index * 3 + 2] = z;
            }
        }

        return new RuntimeTerrainMesh { Vertices = vertices };
    }

    /// <summary>A dump with one captured child and one LAND hole, plus both source-world cells captured.</summary>
    private static (RecordCollection Master, RecordCollection Dump, RecordCollection Merged) DumpTerrainPreview(
        bool useMasterTerrain)
    {
        var master = Parsed(BethesdaGame.Fallout3,
            World(Wasteland, null, null, null,
                WithVisualData(GridCell(WastelandCell, Wasteland, 1, 1, Heightmap(5f, WastelandCell)),
                    VisualData(WastelandCell)),
                WithVisualData(GridCell(WastelandCellEast, Wasteland, 2, 1, Heightmap(6f, WastelandCellEast)),
                    VisualData(WastelandCellEast))),
            World(Megaton, Wasteland, MegatonFlags, null,
                GridCell(ChildCell, Megaton, 1, 1, hideFlags: 0x04, reference: ChildReference),
                GridCell(ChildCellEast, Megaton, 2, 1, hideFlags: 0x02, reference: ChildReference + 1)));
        var captured = GridCell(ChildCell, Megaton, 1, 1, Heightmap(500f, ChildCell),
            reference: ChildReference) with
        {
            LandVisualData = new LandVisualData
            {
                VertexColors = Enumerable.Repeat((byte)7, 3267).ToArray(), Source = VisualDataSource.Runtime,
                SourceParentCellFormId = ChildCell
            },
            CapturedLandHeightmap = Heightmap(400f, ChildCell),
            HiddenLandQuadrants = LandQuadrants.All
        };
        var worlds = new List<WorldspaceRecord>
        {
            // Different captured source heights make re-running plugin remapping a discriminating failure.
            World(Wasteland, null, null, null,
                GridCell(WastelandCell, Wasteland, 1, 1, Heightmap(10f, WastelandCell)),
                GridCell(WastelandCellEast, Wasteland, 2, 1, Heightmap(11f, WastelandCellEast))),
            World(Megaton, Wasteland, MegatonFlags, null,
                captured, GridCell(ChildCellEast, Megaton, 2, 1, reference: ChildReference + 1))
        };
        var dump = new RecordCollection
        {
            Game = BethesdaGame.Fallout3, Worldspaces = worlds, Cells = [.. worlds.SelectMany(world => world.Cells)]
        };
        var merged = master.MergeWith(dump, carryBaseTerrainIntoCells: useMasterTerrain);
        if (useMasterTerrain)
        {
            var enriched = EsmLandEnricher.EnrichCellsWithMasterEsmLandFallback(merged.Cells, master.Cells);
            for (var i = 0; i < merged.Cells.Count; i++)
            {
                merged.Cells[i] = enriched[i];
            }
        }
        merged.RelinkWorldspaceCells();
        return (master, dump, merged);
    }

    private static LandHeightmap Heightmap(float offset, uint landCell)
    {
        return new LandHeightmap
        {
            HeightOffset = offset, HeightDeltas = new sbyte[1089], SourceParentCellFormId = landCell
        };
    }

    private static LandVisualData VisualData(uint landCell)
    {
        return new LandVisualData { VertexColors = new byte[3267], SourceParentCellFormId = landCell };
    }

    private static PlacedReference Reference(uint formId, int gridX, int gridY)
    {
        return new PlacedReference
        {
            FormId = formId, BaseFormId = 0x7, X = gridX * 4096f + 100f, Y = gridY * 4096f + 100f
        };
    }

    private static CellRecord GridCell(uint formId, uint world, int gridX, int gridY, LandHeightmap? heightmap = null,
        byte? hideFlags = null, uint? reference = null, uint flags = 0)
    {
        var cell = new CellRecord
        {
            FormId = formId, WorldspaceFormId = world, GridX = gridX, GridY = gridY, Flags = flags,
            Heightmap = heightmap, LandHideFlags = hideFlags
        };
        if (reference is { } referenceFormId)
        {
            cell.PlacedObjects.Add(Reference(referenceFormId, gridX, gridY));
        }

        return cell;
    }

    private static CellRecord WithVisualData(CellRecord cell, LandVisualData visualData)
    {
        cell.LandVisualData = visualData;
        return cell;
    }

    private static CellRecord PersistentCell(uint formId, uint world, params PlacedReference[] references)
    {
        var cell = new CellRecord { FormId = formId, WorldspaceFormId = world, IsPersistentCell = true };
        cell.PlacedObjects.AddRange(references);
        return cell;
    }

    private static WorldspaceRecord World(uint formId, uint? parent, ushort? parentUseFlags, float? defaultLandHeight,
        params CellRecord[] cells)
    {
        return new WorldspaceRecord
        {
            FormId = formId,
            ParentWorldspaceFormId = parent,
            ParentUseFlags = parentUseFlags,
            DefaultLandHeight = defaultLandHeight,
            Cells = [.. cells]
        };
    }

    /// <summary>One plugin's parse: its cells linked to its worldspaces, then the land rules over it alone.</summary>
    private static RecordCollection Parsed(BethesdaGame game, params WorldspaceRecord[] worldspaces)
    {
        return Parsed(game, EngineDefaultLandScope.LoadOrder, worldspaces);
    }

    /// <summary>
    ///     One plugin's parse under <paramref name="scope" /> (RecordParser parses a plugin alone as Plugin).
    /// </summary>
    private static RecordCollection Parsed(BethesdaGame game, EngineDefaultLandScope scope,
        params WorldspaceRecord[] worldspaces)
    {
        List<WorldspaceRecord> worlds = [.. worldspaces];
        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worlds, game, scope);
        return new RecordCollection
        {
            Game = game, Worldspaces = worlds, Cells = [.. worlds.SelectMany(static world => world.Cells)]
        };
    }

    private static CellRecord Cell(RecordCollection records, uint formId)
    {
        return Assert.Single(records.Cells, cell => cell.FormId == formId);
    }

    private static void AssertPlane(LandHeightmapOrigin origin, float offset, LandHeightmap? heightmap)
    {
        var plane = Assert.IsType<LandHeightmap>(heightmap);
        Assert.Equal(origin, plane.Origin);
        Assert.Equal(offset, plane.HeightOffset);
        Assert.Equal(1089, plane.HeightDeltas.Length);
        Assert.DoesNotContain(plane.HeightDeltas, static delta => delta != 0);
        Assert.Null(plane.SourceParentCellFormId);
    }
}
