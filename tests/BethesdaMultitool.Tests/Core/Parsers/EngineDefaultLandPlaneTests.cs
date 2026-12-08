using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.Terrain;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Parsers;

/// <summary>
///     TESObjectLAND::CreateLandscape's flat plane in a worldspace that does not remap its LAND (Fallout 3, New Vegas
///     and Skyrim: no PNAM bit 0 parent; Oblivion: no WNAM that resolves). TESObjectCELL::GetLand makes a LAND for a
///     gridded CELL without one and LoadVertices lays the grid down: four 17 x 17 quads at 128 units, normals (0, 0, 1),
///     vertex colors (1, 1, 1, 0), at the world's own DNAM default land height (Oblivion: -2048.0 always), drawn with the
///     game's default land texture; a LAND without VHGT loads over the same grid and keeps its own layers. Only XCLC byte 8
///     and Skyrim's WRLD DATA 0x10 hide it. Read in all four engines and independently verified
///     (TestOutput/flat-default-land-20261026; docs/formats/landscape-default-plane-20261026.md).
/// </summary>
public sealed class EngineDefaultLandPlaneTests
{
    private static LandHeightmap Heights(float offset)
    {
        return new LandHeightmap { HeightOffset = offset, HeightDeltas = new sbyte[1089] };
    }

    private static LandHeightmap Plane(float offset, LandHeightmapOrigin origin)
    {
        return new LandHeightmap { HeightOffset = offset, HeightDeltas = new sbyte[1089], Origin = origin };
    }

    private static PlacedReference Reference(uint formId, float x, float y)
    {
        return new PlacedReference { FormId = formId, BaseFormId = 0x7, X = x, Y = y };
    }

    private static CellRecord Cell(uint formId, int gridX, int gridY, LandHeightmap? heights = null,
        bool referenced = false, bool hasLandRecord = false, LandVisualData? visualData = null, byte? hideFlags = null)
    {
        var cell = new CellRecord
        {
            FormId = formId,
            GridX = gridX,
            GridY = gridY,
            Heightmap = heights,
            HasLandRecord = hasLandRecord,
            LandVisualData = visualData,
            LandHideFlags = hideFlags
        };
        if (referenced)
        {
            cell.PlacedObjects.Add(Reference(formId + 0x1000, gridX * 4096f + 100f, gridY * 4096f + 100f));
        }

        return cell;
    }

    private static WorldspaceRecord World(uint formId, float? defaultLandHeight, params CellRecord[] cells)
    {
        return new WorldspaceRecord { FormId = formId, DefaultLandHeight = defaultLandHeight, Cells = [.. cells] };
    }

    private static void AssertPlane(LandHeightmapOrigin origin, float offset, LandHeightmap? heightmap)
    {
        var plane = Assert.IsType<LandHeightmap>(heightmap);
        Assert.Equal(origin, plane.Origin);
        Assert.True(plane.IsEngineDefault);
        Assert.Equal(offset, plane.HeightOffset);
        Assert.Equal(1089, plane.HeightDeltas.Length);
        Assert.DoesNotContain(plane.HeightDeltas, static delta => delta != 0);
        Assert.Null(plane.SourceParentCellFormId); // never emitted as a cell's own LAND
        Assert.Null(plane.ExactHeights);
    }

    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Skyrim)]
    public void LandlessReferencedCell_HoldsThePlaneAtItsWorldsDefaultLandHeight(BethesdaGame game)
    {
        // The plane lies at the cell's own world's DNAM default land height, 1000.0 (VHGT offset 125; FO3NV-A2,
        // SK-A3-height), drawn: no remap, so no empty-list cull (near misses: -2048.0, ignoring the DNAM; no terrain at
        // all, as before; hiding it for an empty reference list).
        var landless = Cell(0x20, 5, 5, referenced: true);
        var worlds = new List<WorldspaceRecord> { World(0x1, 1000f, landless) };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worlds, game);

        AssertPlane(LandHeightmapOrigin.EngineDefaultNoLand, 125f, landless.Heightmap);
        Assert.Equal(1000f, EngineDefaultLandPlane.Height(landless.Heightmap!));
        Assert.Null(landless.LandVisualData);
        Assert.False(landless.HasLandRecord);
        Assert.Equal(0, landless.HiddenLandQuadrants);
    }

    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Skyrim)]
    public void ChildWithoutBitZero_HoldsThePlaneAtItsOwnDefaultLandHeight(BethesdaGame game)
    {
        // A child world whose PNAM lacks bit 0 does not remap its LAND, so its LAND-less cell holds the plane at its
        // own DNAM default land height, 1000.0 (VHGT offset 125): Fallout 3 and New Vegas read the cell's own world
        // only (FO3NV-A2), and Skyrim's GetDefaultLandHeight recurses into the parent only through
        // GetParentWorld(PU_LAND), which needs bit 0 (SK-A3-height). Near miss: the parent's -27000.0 (offset -3375),
        // which the parent's own cell at that grid holds and Skyrim's remapped-cell height rule would give the child.
        var parentCell = Cell(0x10, 4, 4, referenced: true);
        var child = Cell(0x20, 4, 4, referenced: true);
        var worlds = new List<WorldspaceRecord>
        {
            World(0x1, -27000f, parentCell),
            World(0x2, 1000f, child) with { ParentWorldspaceFormId = 0x1, ParentUseFlags = 0x0004 }
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worlds, game);

        AssertPlane(LandHeightmapOrigin.EngineDefaultNoLand, 125f, child.Heightmap);
        AssertPlane(LandHeightmapOrigin.EngineDefaultNoLand, -3375f, parentCell.Heightmap);
        Assert.Equal(0, child.HiddenLandQuadrants);
    }

    [Fact]
    public void Oblivion_HoldsThePlaneAtMinus2048WhateverItsDefaultLandHeight()
    {
        // Oblivion reads no DNAM default land height: the grid lies at TESWorldSpace::InitializeData's -2048.0 always
        // (OB-A0, OB-A1), and nothing culls it (OB-B1; near misses: the later games' DNAM rule, 125 here, and their XCLC
        // hide bits, which Oblivion's 8-byte XCLC never carries).
        var landless = Cell(0x20, 5, 5, referenced: true, hideFlags: 0x0F);
        var worlds = new List<WorldspaceRecord> { World(0x1, 1000f, landless) };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worlds, BethesdaGame.Oblivion);

        AssertPlane(LandHeightmapOrigin.EngineDefaultNoLand, -256f, landless.Heightmap);
        Assert.Equal(0, landless.HiddenLandQuadrants);
    }

    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Skyrim)]
    [InlineData(BethesdaGame.Oblivion)]
    public void LandWithoutHeights_HoldsThePlaneUnderItsOwnData(BethesdaGame game)
    {
        // A LAND without VHGT loads over the same flat grid and keeps its own VCLR and layers (SK-B2, OB-B2; Fallout 3
        // and New Vegas Inferred, FO3NV-B6), and a LAND with DATA alone holds the bare plane. Its LAND is known, so it
        // needs no reference and no authored neighbor (near misses: the island bound applied to it; dropping its visual
        // data; the plane a LAND-less cell holds, which names another origin).
        var visuals = new LandVisualData { VertexColors = new byte[3267] };
        var withColors = Cell(0x20, 40, 40, hasLandRecord: true, visualData: visuals);
        var dataOnly = Cell(0x21, 80, 80, hasLandRecord: true);
        var worlds = new List<WorldspaceRecord> { World(0x1, null, withColors, dataOnly) };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worlds, game);

        AssertPlane(LandHeightmapOrigin.EngineDefaultNoHeights, -256f, withColors.Heightmap);
        Assert.Same(visuals, withColors.LandVisualData);
        AssertPlane(LandHeightmapOrigin.EngineDefaultNoHeights, -256f, dataOnly.Heightmap);
    }

    [Theory]
    [InlineData(2, 0, true)]
    [InlineData(2, 2, true)] // Chebyshev distance 2 (near miss: Manhattan, 4)
    [InlineData(-2, 1, true)]
    [InlineData(1, -2, true)]
    [InlineData(3, 0, false)] // an island (near miss: a bound of 3)
    [InlineData(3, 3, false)]
    [InlineData(-1, 3, false)]
    public void LandlessUnreferencedCell_HoldsThePlaneOnlyWithinTwoCellsOfAuthoredContent(int dx, int dy,
        bool expected)
    {
        // Owner call O-2 (rule R2): the engine draws the plane wherever it loads the cell, but a LAND-less CELL with no
        // reference holds it only within Chebyshev distance 2 of an authored grid, a display bound kept in one place
        // (CellLinkageHandler.LandlessCellPlaneRadius).
        var authored = Cell(0x10, 10, 10, Heights(3f));
        var probe = Cell(0x20, 10 + dx, 10 + dy);
        var worlds = new List<WorldspaceRecord> { World(0x1, null, authored, probe) };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worlds, BethesdaGame.FalloutNewVegas);

        if (expected)
        {
            AssertPlane(LandHeightmapOrigin.EngineDefaultNoLand, -256f, probe.Heightmap);
        }
        else
        {
            Assert.Null(probe.Heightmap);
        }
    }

    [Fact]
    public void ReferencesLandRecordsAndPersistentKeysAreAuthored_APlaneIsNot()
    {
        // Authored grids: a cell with a reference of its own (which holds the plane itself), a LAND record without
        // heights, and the grid a world persistent reference keys to ((int)x >> 12, as
        // TESWorldSpace::AssignPersistentRefsToCell). The cell keyed to holds a reference and so the plane. A plane is
        // the engine's, not authored: the cell two beyond a plane-only neighbor stays an island (near miss: the bound
        // growing cell by cell across the grid).
        var referenced = Cell(0x10, 0, 0, referenced: true);
        var nearReference = Cell(0x11, 2, 0);
        var beyondThePlane = Cell(0x12, 4, 0);
        var landRecord = Cell(0x13, 20, 0, hasLandRecord: true);
        var nearLandRecord = Cell(0x14, 22, 2);
        var persistent = new CellRecord { FormId = 0x15, IsPersistentCell = true };
        persistent.PlacedObjects.Add(Reference(0x900, 40 * 4096f + 10f, 10f));
        var keyedHere = Cell(0x16, 40, 0);
        var nearKeyed = Cell(0x17, 41, 1);
        var worlds = new List<WorldspaceRecord>
        {
            World(0x1, null, referenced, nearReference, beyondThePlane, landRecord, nearLandRecord, persistent,
                keyedHere, nearKeyed)
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worlds, BethesdaGame.FalloutNewVegas);

        AssertPlane(LandHeightmapOrigin.EngineDefaultNoLand, -256f, referenced.Heightmap);
        AssertPlane(LandHeightmapOrigin.EngineDefaultNoLand, -256f, nearReference.Heightmap);
        Assert.Null(beyondThePlane.Heightmap);
        AssertPlane(LandHeightmapOrigin.EngineDefaultNoHeights, -256f, landRecord.Heightmap);
        AssertPlane(LandHeightmapOrigin.EngineDefaultNoLand, -256f, nearLandRecord.Heightmap);
        AssertPlane(LandHeightmapOrigin.EngineDefaultNoLand, -256f, keyedHere.Heightmap);
        AssertPlane(LandHeightmapOrigin.EngineDefaultNoLand, -256f, nearKeyed.Heightmap);
        Assert.Null(persistent.Heightmap);
    }

    [Fact]
    public void InteriorPersistentVirtualBucketAndGridlessCells_HoldNoPlane()
    {
        // The plane goes under a world's gridded exterior CELLs only: TESObjectCELL::GetLand makes no LAND for an
        // interior or a persistent cell (FO3NV-B1, SK-B1), and BMT's virtual tiles and unresolved buckets are not CELL
        // records. Each cell below sits beside authored terrain, and all but the persistent one hold a reference, so a
        // candidate test that dropped any one exclusion would lay a plane there (near miss). The virtual tile and the
        // bucket carry a grid, which a production bucket never does, so their flags alone decide; the gridless cell
        // tests the grid itself. The referenced ordinary cell is the control.
        var authored = Cell(0x10, 0, 0, Heights(3f));
        var control = Cell(0x11, 1, 0, referenced: true);
        var interior = new CellRecord { FormId = 0x12, GridX = 0, GridY = 1, Flags = 0x01u };
        var persistent = new CellRecord { FormId = 0x13, GridX = 1, GridY = 1, IsPersistentCell = true };
        var virtualTile = new CellRecord { FormId = 0x14, GridX = -1, GridY = 0, IsVirtual = true };
        var bucket = new CellRecord { FormId = 0x15, GridX = 0, GridY = -1, IsUnresolvedBucket = true };
        var gridless = new CellRecord { FormId = 0x16 };
        interior.PlacedObjects.Add(Reference(0x1012, 100f, 4096f + 100f));
        virtualTile.PlacedObjects.Add(Reference(0x1014, -4096f + 100f, 100f));
        bucket.PlacedObjects.Add(Reference(0x1015, 100f, -4096f + 100f));
        gridless.PlacedObjects.Add(Reference(0x1016, 100f, 100f));
        var worlds = new List<WorldspaceRecord>
        {
            World(0x1, null, authored, control, interior, persistent, virtualTile, bucket, gridless)
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worlds, BethesdaGame.FalloutNewVegas);

        AssertPlane(LandHeightmapOrigin.EngineDefaultNoLand, -256f, control.Heightmap);
        Assert.Null(interior.Heightmap);
        Assert.Null(persistent.Heightmap);
        Assert.Null(virtualTile.Heightmap);
        Assert.Null(bucket.Heightmap);
        Assert.Null(gridless.Heightmap);
    }

    [Theory]
    [InlineData(BethesdaGame.FalloutNewVegas, (byte)0x00, (byte)0x05)]
    [InlineData(BethesdaGame.Skyrim, (byte)0x00, (byte)0x05)]
    [InlineData(BethesdaGame.Skyrim, (byte)0x10, LandQuadrants.All)] // LabyrinthianMazeWorld's no-landscape bit
    [InlineData(BethesdaGame.Fallout3, (byte)0x10, (byte)0x05)] // the bit means nothing there
    public void OnlyXclcByteEightAndSkyrimsNoLandscapeBitHideAPlane(BethesdaGame game, byte worldFlags, byte expected)
    {
        // TESObjectCELL::GetHideLand alone culls a plane: XCLC byte 8 bit q, and in Skyrim WRLD DATA 0x10 (FO3NV-B2,
        // SK-B4-cull). The empty-reference cull needs the remap bit, so this unreferenced plane is drawn but for its
        // hidden quadrants (near miss: culling it whole for its empty list). The plane stays either way.
        var authored = Cell(0x10, 0, 0, Heights(3f));
        var hidden = Cell(0x11, 1, 0, hideFlags: 0x05);
        var worlds = new List<WorldspaceRecord> { World(0x1, null, authored, hidden) with { Flags = worldFlags } };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worlds, game);

        AssertPlane(LandHeightmapOrigin.EngineDefaultNoLand, -256f, hidden.Heightmap);
        Assert.Equal(expected, hidden.HiddenLandQuadrants);
    }

    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Skyrim)]
    public void RemappedWorld_HoldsNoPlaneOfItsOwn(BethesdaGame game)
    {
        // A PNAM bit 0 child's LAND loads its source's: a cell over source heights holds them, one over a source grid
        // without LAND the remapped flat default, culled whole for its empty reference list; never the plane a world
        // that does not remap lays (near miss: running the plane pass over a remapped world, which would also undo the
        // cull). The source's DNAM water lies below the remapped flat default (-2048.0), so Skyrim's has-water rule
        // drops the empty cell's water and it is not drawn as after a loading screen (Fallout 3 and New Vegas read the
        // child's own world, and keep the first attach whatever its water).
        var parentHeights = Heights(29f);
        var overLand = Cell(0x20, 0, 0, referenced: true);
        var overNothing = Cell(0x21, 1, 0);
        var worlds = new List<WorldspaceRecord>
        {
            World(0x1, null, Cell(0x10, 0, 0, parentHeights)) with { DefaultWaterHeight = -10_000f },
            World(0x2, null, overLand, overNothing) with { ParentWorldspaceFormId = 0x1, ParentUseFlags = 0x0001 }
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worlds, game);

        Assert.Same(parentHeights, overLand.Heightmap);
        AssertPlane(LandHeightmapOrigin.EngineDefaultRemapped, -256f, overNothing.Heightmap);
        Assert.Equal(LandQuadrants.All, overNothing.HiddenLandQuadrants);
    }

    [Theory]
    [InlineData(BethesdaGame.Fallout3, 125f)]
    [InlineData(BethesdaGame.Skyrim, -3375f)]
    public void RemappedChild_NeverLoadsItsSourceWorldsPlane(BethesdaGame game, float expectedOffset)
    {
        // A source world cell can hold a plane from an earlier pass. The plane is the engine's, not a LAND the child's
        // LAND can load, so the child holds its own remapped flat default: at its own DNAM in Fallout 3 and New Vegas,
        // at the source's in Skyrim, and never the source's plane object (near miss: borrowing it, origin and all).
        var sourceCell = Cell(0x10, 9, 9, referenced: true);
        var child = Cell(0x20, 9, 9, referenced: true);
        var worlds = new List<WorldspaceRecord>
        {
            World(0x1, -27000f, sourceCell),
            World(0x2, 1000f, child) with { ParentWorldspaceFormId = 0x1, ParentUseFlags = 0x0001 }
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worlds, game);
        var sourcePlane = sourceCell.Heightmap;
        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worlds, game);

        AssertPlane(LandHeightmapOrigin.EngineDefaultNoLand, -3375f, sourceCell.Heightmap);
        Assert.Same(sourcePlane, sourceCell.Heightmap);
        AssertPlane(LandHeightmapOrigin.EngineDefaultRemapped, expectedOffset, child.Heightmap);
        Assert.NotSame(sourcePlane, child.Heightmap);
        Assert.Equal(0, child.HiddenLandQuadrants);
    }

    [Fact]
    public void Oblivion_WnamChildHoldsNoPlane_AndItsRuleNeverBorrowsOne()
    {
        // Oblivion: a world whose WNAM resolves loads its parent's LAND (OB-B0), so its cells hold no plane, and the
        // TES4-era rule fills a LAND-less child cell from the parent's same-grid LAND heights only, never from a plane
        // the parent holds (near miss: borrowing the parent's plane on the second pass). The parent, without a WNAM,
        // holds the plane under its LAND-less referenced cell.
        var parentLandless = Cell(0x10, 3, 3, referenced: true);
        var child = Cell(0x20, 3, 3, referenced: true);
        var worlds = new List<WorldspaceRecord>
        {
            World(0x3C, null, parentLandless, Cell(0x11, 0, 0, Heights(5f))),
            World(0x2, null, child) with { ParentWorldspaceFormId = 0x3C }
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worlds, BethesdaGame.Oblivion);
        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worlds, BethesdaGame.Oblivion);

        AssertPlane(LandHeightmapOrigin.EngineDefaultNoLand, -256f, parentLandless.Heightmap);
        Assert.Null(child.Heightmap);
    }

    [Theory]
    [InlineData(BethesdaGame.Unknown)]
    [InlineData(BethesdaGame.Morrowind)]
    [InlineData(BethesdaGame.Fallout4)]
    [InlineData(BethesdaGame.Starfield)]
    public void GamesWithoutTheReadRule_HoldNoPlane(BethesdaGame game)
    {
        // The rule is read in Fallout 3, New Vegas, Skyrim and Oblivion only (near miss: laying it for every game).
        var landless = Cell(0x20, 0, 0, referenced: true);
        var withLand = Cell(0x21, 1, 0, hasLandRecord: true);
        var worlds = new List<WorldspaceRecord> { World(0x1, null, landless, withLand) };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worlds, game);

        Assert.Null(landless.Heightmap);
        Assert.Null(withLand.Heightmap);
    }

    [Fact]
    public void DumpScope_LaysNoPlaneButStillLoadsTheSourceLandAndCulls()
    {
        // A memory dump (EngineDefaultLandScope.None): BMT reads no LAND presence from a dump, so it lays no plane, while
        // the PNAM bit 0 child still holds its source's LAND and the cull still runs (near miss: the scope gating the
        // whole pass, which would leave the child without terrain).
        var parentHeights = Heights(29f);
        var landless = Cell(0x12, 5, 5, referenced: true);
        var child = Cell(0x20, 0, 0);
        var worlds = new List<WorldspaceRecord>
        {
            World(0x1, null, Cell(0x10, 0, 0, parentHeights), landless),
            World(0x2, null, child) with { ParentWorldspaceFormId = 0x1, ParentUseFlags = 0x0001 }
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worlds, BethesdaGame.FalloutNewVegas,
            EngineDefaultLandScope.None);

        Assert.Null(landless.Heightmap);
        Assert.Same(parentHeights, child.Heightmap);
        Assert.Equal(LandQuadrants.All, child.HiddenLandQuadrants);
    }

    [Fact]
    public void PluginScope_LaysALandlessPlaneOnlyUnderTheCellsThePluginOwns()
    {
        // Owner call O-3: a plugin parsed alone (one master) lays the plane without a LAND record only under its own
        // CELLs (file index 1 and up): a master's CELL it overrides may hold its LAND in the master (near miss: the
        // load-order scope, which lays one there too). A LAND record the plugin holds is known whoever owns the CELL.
        var own = Cell(0x01000020, 0, 0, referenced: true);
        var mastersCell = Cell(0x00000821, 1, 0, referenced: true);
        var mastersCellWithLand = Cell(0x00000822, 2, 0, hasLandRecord: true);
        var worlds = new List<WorldspaceRecord> { World(0x3C, null, own, mastersCell, mastersCellWithLand) };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worlds, BethesdaGame.FalloutNewVegas,
            EngineDefaultLandScope.Plugin(1));

        AssertPlane(LandHeightmapOrigin.EngineDefaultNoLand, -256f, own.Heightmap);
        Assert.Null(mastersCell.Heightmap);
        AssertPlane(LandHeightmapOrigin.EngineDefaultNoHeights, -256f, mastersCellWithLand.Heightmap);

        // Control: the same cells judged as a load order.
        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worlds, BethesdaGame.FalloutNewVegas);
        AssertPlane(LandHeightmapOrigin.EngineDefaultNoLand, -256f, mastersCell.Heightmap);
    }

    [Fact]
    public void PluginScope_WithoutAMasterCount_LaysNoLandlessPlane()
    {
        // A scan that carries no master count cannot tell the plugin's own CELLs, so it lays no plane without a LAND
        // record (near miss: treating every CELL as its own); the plane under a LAND record still goes down.
        var landless = Cell(0x01000020, 0, 0, referenced: true);
        var withLand = Cell(0x01000021, 1, 0, hasLandRecord: true);
        var worlds = new List<WorldspaceRecord> { World(0x3C, null, landless, withLand) };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worlds, BethesdaGame.Fallout3,
            EngineDefaultLandScope.Plugin(null));

        Assert.Null(landless.Heightmap);
        AssertPlane(LandHeightmapOrigin.EngineDefaultNoHeights, -256f, withLand.Heightmap);
    }

    [Theory]
    [InlineData(BethesdaGame.FalloutNewVegas, (ushort)0x0005, false)]
    [InlineData(BethesdaGame.Skyrim, (ushort)0x0001, false)]
    [InlineData(BethesdaGame.Oblivion, (ushort)0x0000, false)]
    [InlineData(BethesdaGame.FalloutNewVegas, (ushort)0x0004, true)] // no bit 0: it cannot remap
    public void PluginScope_LaysNoPlaneInAWorldThatMayRemapThroughAParentItLacks(BethesdaGame game,
        ushort parentUseFlags, bool planeAlone)
    {
        // The world names a parent the plugin does not hold. In game it may remap its LAND (Fallout 3 to Skyrim: PNAM bit
        // 0 and a WNAM; Oblivion: any WNAM), so the lone parse lays no plane in it (near miss: an unresolved parent read
        // as no remap, as the load-order scope reads it, the control below).
        var cell = Cell(0x01000020, 0, 0, referenced: true);
        var worlds = new List<WorldspaceRecord>
        {
            World(0x01000A74, null, cell) with { ParentWorldspaceFormId = 0x3C, ParentUseFlags = parentUseFlags }
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worlds, game, EngineDefaultLandScope.Plugin(1));

        if (planeAlone)
        {
            AssertPlane(LandHeightmapOrigin.EngineDefaultNoLand, -256f, cell.Heightmap);
        }
        else
        {
            Assert.Null(cell.Heightmap);
        }

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worlds, game);
        AssertPlane(LandHeightmapOrigin.EngineDefaultNoLand, -256f, cell.Heightmap);
    }

    [Fact]
    public void CellsWhoseLandTheCollectionCannotTell_HoldNoPlane()
    {
        // A load order that cannot tell a cell's LAND (two surviving LAND identities, or a CELL a missing master owns)
        // lays no plane under it, LAND record or not (near miss: a plane over a LAND it cannot name).
        var unknown = Cell(0x20, 0, 0, referenced: true, hasLandRecord: true);
        var known = Cell(0x21, 1, 0, referenced: true);
        var worlds = new List<WorldspaceRecord> { World(0x1, null, unknown, known) };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worlds, BethesdaGame.Skyrim,
            EngineDefaultLandScope.LoadOrder with { CellsWithUnknownLand = new HashSet<uint> { 0x20 } });

        Assert.Null(unknown.Heightmap);
        AssertPlane(LandHeightmapOrigin.EngineDefaultNoLand, -256f, known.Heightmap);
    }

    [Fact]
    public void ThePassIsIdempotent_AndAPlaneGoesOnceItsCellIsNoLongerEntitled()
    {
        // A second pass keeps the same plane object; once the authored neighbor loses its LAND the cell is an island
        // and its plane goes (near miss: a plane surviving every later pass as if it were a LAND).
        var authored = Cell(0x10, 0, 0, Heights(3f));
        var near = Cell(0x11, 1, 0);
        var worlds = new List<WorldspaceRecord> { World(0x1, null, authored, near) };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worlds, BethesdaGame.Fallout3);
        var plane = near.Heightmap;
        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worlds, BethesdaGame.Fallout3);
        Assert.NotNull(plane);
        Assert.Same(plane, near.Heightmap);

        authored.Heightmap = null;
        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worlds, BethesdaGame.Fallout3);

        Assert.Null(near.Heightmap);
        Assert.Null(authored.Heightmap);
    }

    [Fact]
    public void DefaultTextureAlone_OnlyOnAPlaneWithoutLayersOfItsOwn()
    {
        // A quad without BTXT draws the default land texture as its base, and the engine binds a quad's own textures
        // only (FO3NV-A8, SK-A5-binding, OB-A4): a plane without layers draws the default texture alone, no neighbor's
        // layer reaching its edge (near miss: the neighbor blend at a plane's edge); a plane under a LAND with layers
        // draws them.
        var plane = Plane(-256f, LandHeightmapOrigin.EngineDefaultNoLand);
        var bare = new CellRecord { FormId = 0x1, Heightmap = plane };
        var withLayer = new CellRecord
        {
            FormId = 0x2,
            Heightmap = plane,
            LandVisualData = new LandVisualData
            {
                TextureLayers = [new LandTextureLayer { Kind = LandTextureLayerKind.Base, TextureFormId = 0x1234 }]
            }
        };
        var withVtex = new CellRecord
        {
            FormId = 0x3, Heightmap = plane, LandVisualData = new LandVisualData { VtexTextureFormIds = [0x1234] }
        };
        var withColorsOnly = new CellRecord
        {
            FormId = 0x4, Heightmap = plane, LandVisualData = new LandVisualData { VertexColors = new byte[3267] }
        };
        var recordHeights = new CellRecord { FormId = 0x5, Heightmap = Heights(0f) };

        Assert.True(EngineDefaultLandPlane.DrawsDefaultTextureAlone(bare));
        Assert.False(EngineDefaultLandPlane.DrawsDefaultTextureAlone(withLayer));
        Assert.False(EngineDefaultLandPlane.DrawsDefaultTextureAlone(withVtex));
        Assert.True(EngineDefaultLandPlane.DrawsDefaultTextureAlone(withColorsOnly));
        Assert.False(EngineDefaultLandPlane.DrawsDefaultTextureAlone(recordHeights));
    }

    [Fact]
    public void TheGuiTerrainBuildersBindTheDefaultTextureAloneOnABarePlane()
    {
        // The 3D view's texture set (Core, compiled with the Windows GUI only) and the 2D map's blitter and tiles (App)
        // are outside the net10.0 test target, so their use of the predicates is pinned as source.
        var cpu = SourceContract.ReadSource("src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12",
            "TerrainCellCpuBuilder.cs");
        SourceContract.AssertOrder(cpu, "VtexCellWeightTableBuilder.Build(gridSize, key, vtexGrid, cells)",
            "if (EngineDefaultLandPlane.DrawsDefaultTextureAlone(cell))", "return null;",
            "var layers = cell.LandVisualData?.TextureLayers;");
        var blitter = SourceContract.ReadAppSource("WorldMapTextureBlitter.cs");
        Assert.Contains("if (cellByGrid is not null && !EngineDefaultLandPlane.DrawsDefaultTextureAlone(cell))", blitter,
            StringComparison.Ordinal);
        var layers = SourceContract.ReadAppSource("WorldMapLayerRenderer.cs");
        Assert.Equal(3, SourceContract.CountOccurrences(layers, "!WorldMapViewportMath.HasTerrainData(cell)"));
    }

    [Theory]
    [InlineData(true, -256f, 0f, true)] // Has-Water, the plane at -2048 below the water: kept
    [InlineData(false, -256f, 0f, false)] // no Has-Water flag: dropped (near miss: kept, as before)
    [InlineData(true, 125f, 0f, false)] // the plane at 1000 above the water: dropped
    [InlineData(true, 0f, 0f, false)] // level with it: dropped, the comparison is strict
    public void APlaneCellKeepsItsWaterOnlyWhenFlaggedAndUnderIt(bool hasWater, float planeOffset, float water,
        bool kept)
    {
        // On a cell's first load the loader sets Has-Water to (lowest land vertex < GetWaterHeight()), which is
        // -FLT_MAX without the flag (FO3NV-B9, SK-B4-water, OB-B4): the plane keeps its water only when flagged and below.
        var cell = new CellRecord
        {
            FormId = 0x20,
            GridX = 0,
            GridY = 0,
            Flags = hasWater ? 0x02u : 0u,
            WaterHeight = water,
            Heightmap = Plane(planeOffset, LandHeightmapOrigin.EngineDefaultNoLand)
        };

        Assert.Equal(kept, EngineDefaultLandPlane.KeepsWater(cell, water));
        Assert.Equal(kept ? (float?)water : null, WorldRenderCache.ResolveEffectiveWaterHeight(cell, -1000f));
    }

    [Fact]
    public void ACellWithLandHeightsKeepsItsWaterAsBefore()
    {
        // Control: the recompute is applied to planes only; a cell with LAND heights keeps the water its record and
        // world give it, flag or not (BMT reads no vertex minimum there).
        var cell = new CellRecord { FormId = 0x20, GridX = 0, GridY = 0, WaterHeight = 0f, Heightmap = Heights(125f) };

        Assert.True(EngineDefaultLandPlane.KeepsWater(cell, 0f));
        Assert.Equal((float?)0f, WorldRenderCache.ResolveEffectiveWaterHeight(cell, -1000f));
    }

    [Fact]
    public void Details_SayWhatDrawsAndWhereBmtDiffers()
    {
        // The Height row leads with the plane's own height, formatted in the current culture as the row formats it:
        // -2048 for the bare plane, 1000 for one at offset 125 (near miss: a fixed -2048, which the row's source text
        // names as well, so a bare "2048" could not fail).
        var bare = new CellRecord { FormId = 0x1, Heightmap = Plane(-256f, LandHeightmapOrigin.EngineDefaultNoLand) };
        var newVegas = EngineDefaultLandPlane.Details(bare, BethesdaGame.FalloutNewVegas)
            .ToDictionary(static row => row.Name, static row => row.Value);
        Assert.StartsWith($"{-2048f:0.###} (", newVegas["Height"], StringComparison.Ordinal);
        var raised = new CellRecord { FormId = 0x5, Heightmap = Plane(125f, LandHeightmapOrigin.EngineDefaultNoLand) };
        var raisedHeight = EngineDefaultLandPlane.Details(raised, BethesdaGame.FalloutNewVegas)
            .Single(static row => row.Name == "Height").Value;
        Assert.StartsWith($"{1000f:0.###} (", raisedHeight, StringComparison.Ordinal);
        Assert.Equal(@"textures\landscape\DirtWasteland01.dds + textures\landscape\DirtWasteland01_N.dds",
            newVegas["Texture"]);
        Assert.Equal("(0, 0, 1)", newVegas["Normals"]);
        Assert.Equal("(1, 1, 1, 0)", newVegas["Vertex colors"]);
        Assert.Equal("16 diffuse repeats per cell at the shipped settings", newVegas["Texture tiling"]);
        Assert.Contains("Approximation: distant LOD", newVegas.Keys);
        Assert.Contains("Open: vertex alpha", newVegas.Keys);
        Assert.DoesNotContain("Approximation: stale LoadedLandData base", newVegas.Keys);
        Assert.DoesNotContain("Approximation: triangulation", newVegas.Keys);

        // Skyrim: its own default texture, and the stale LoadedLandData base (SK-B5) on every plane, the PNAM remapped
        // default included: any LAND drawn without VHGT takes a pooled LoadedLandData whose base only VHGT writes (near
        // miss: the row on the planes Skyrim lays itself only). New Vegas, above and here, carries no such row.
        var skyrim = EngineDefaultLandPlane.Details(bare, BethesdaGame.Skyrim)
            .ToDictionary(static row => row.Name, static row => row.Value);
        Assert.Equal(@"textures\landscape\Dirt02.dds + textures\landscape\Dirt02_N.dds", skyrim["Texture"]);
        Assert.Equal("24 diffuse repeats per cell at the shipped settings", skyrim["Texture tiling"]);
        Assert.Contains("Approximation: stale LoadedLandData base", skyrim.Keys);
        var remapped = new CellRecord
        {
            FormId = 0x2, Heightmap = Plane(-256f, LandHeightmapOrigin.EngineDefaultRemapped)
        };
        Assert.Contains(EngineDefaultLandPlane.Details(remapped, BethesdaGame.Skyrim),
            static row => row.Name == "Approximation: stale LoadedLandData base");
        Assert.DoesNotContain(EngineDefaultLandPlane.Details(remapped, BethesdaGame.FalloutNewVegas),
            static row => row.Name == "Approximation: stale LoadedLandData base");

        // A LAND without VHGT keeps its own colors. BMT's 3D view draws every read game's alternating diagonal
        // (docs/formats/landscape-triangulation-20261027.md), so no game carries a triangulation row; the 2D map's
        // bilinear interpolation inside a square is the same in every game and is stated in that doc, not per cell.
        // Near miss: the row on Skyrim and Oblivion, as before. Control: the other rows stay, so a Details that
        // dropped rows wholesale fails.
        var underLand = new CellRecord
        {
            FormId = 0x3,
            Heightmap = Plane(-256f, LandHeightmapOrigin.EngineDefaultNoHeights),
            LandVisualData = new LandVisualData { VertexColors = new byte[3267] }
        };
        var oblivion = EngineDefaultLandPlane.Details(underLand, BethesdaGame.Oblivion)
            .ToDictionary(static row => row.Name, static row => row.Value);
        Assert.Equal("the LAND's VCLR", oblivion["Vertex colors"]);
        Assert.Equal(@"textures\landscape\Default.dds + textures\landscape\Default_n.dds", oblivion["Texture"]);
        Assert.Equal("16 diffuse repeats per cell at the shipped settings", oblivion["Texture tiling"]);
        Assert.DoesNotContain("Approximation: triangulation", oblivion.Keys);
        var skyrimUnderLand = EngineDefaultLandPlane.Details(underLand, BethesdaGame.Skyrim)
            .ToDictionary(static row => row.Name, static row => row.Value);
        Assert.Equal("the LAND's VCLR", skyrimUnderLand["Vertex colors"]);
        Assert.Equal("24 diffuse repeats per cell at the shipped settings", skyrimUnderLand["Texture tiling"]);
        Assert.Contains("Approximation: stale LoadedLandData base", skyrimUnderLand.Keys);
        Assert.DoesNotContain("Approximation: triangulation", skyrimUnderLand.Keys);
        Assert.DoesNotContain(EngineDefaultLandPlane.Details(underLand, BethesdaGame.Fallout3),
            static row => row.Name == "Approximation: triangulation");

        Assert.Empty(EngineDefaultLandPlane.Details(new CellRecord { FormId = 0x4, Heightmap = Heights(0f) },
            BethesdaGame.Skyrim));
        Assert.Equal("Engine default plane (no LAND record)",
            EngineDefaultLandPlane.Describe(LandHeightmapOrigin.EngineDefaultNoLand));
        Assert.Equal("LAND record", EngineDefaultLandPlane.Describe(LandHeightmapOrigin.Record));
    }
}
