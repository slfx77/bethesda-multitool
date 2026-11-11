using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.Terrain;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Parsers;

/// <summary>
///     Fallout 3, New Vegas and Skyrim: a child worldspace whose WRLD PNAM sets bit 0 (PU_LAND, "Use Land Data")
///     holds its source worldspace's same-grid LAND in every exterior cell, its own LAND included, and the engine
///     draws a cell's terrain only where TESObjectLAND::Attach3D does not cull it. TESObjectLAND::SetCell sets a LAND's
///     0x400 flag from TESWorldSpace::GetParentWorld(PU_LAND); TESObjectLAND::Load then reads none of the own record's
///     terrain, LoadVertices lays CreateLandscape's flat grid down and LoadVerticesIntoArrays reads the LAND
///     TESWorldSpace::FindLandDataInFile finds, stepping to the parent only while each worldspace has bit 0 and a
///     parent; Attach3D culls every quad of a remapped LAND whose cell holds no reference, each quad its XCLC hide bit
///     names, and in Skyrim every quad of a world with WRLD DATA 0x10 (New Vegas X360 MemDebug, Skyrim TESV.exe, the
///     2021 Fallout 3 PC build; TestOutput/pnam-parent-terrain-20261022). The TES4-era terrain rule beside it
///     (<see cref="Tes4ParentTerrainInheritanceTests" />) is unchanged.
///     <para>
///         Oblivion has no PNAM: SetCell remaps every LAND of a world whose WNAM resolves, and Attach3D culls the Land
///         node of all four quads of such a LAND when the cell's object list is empty or its CELL DATA has 0x08
///         (Oblivion 1.2.0416, read and emulated; TestOutput/oblivion-remap-cull-20261026). The OblivionCull_ cases
///         pin it beside the TES4 terrain rule, which it leaves as it is.
///     </para>
/// </summary>
public class PnamParentLandInheritanceTests
{
    private const ushort UseLandData = 0x0001;
    private const ushort UseMapDataOnly = 0x0004;
    private const ushort OasisFlags = 0x0005; // Fallout 3's Oasis: Land and Map
    private const ushort MegatonFlags = 0xFFC5; // Fallout 3's MegatonWorld: bits 0, 2 and 6-15 set
    private const ushort DcWorldFlags = 0xFFC4; // Fallout 3's DCworld01: bits 2 and 6-15 set, bit 0 clear
    private const uint Tamriel = 0x3C; // Oblivion's root world
    private const uint AnvilWorld = 0x1C31A; // one of its 25 WNAM children

    private static LandHeightmap Heightmap(float baseHeight)
    {
        return new LandHeightmap
        {
            HeightOffset = baseHeight,
            HeightDeltas = new sbyte[1089]
        };
    }

    private static PlacedReference Reference(uint formId, float x = 100f, float y = 100f, uint? originCell = null)
    {
        return new PlacedReference { FormId = formId, BaseFormId = 0x7, X = x, Y = y, OriginCellFormId = originCell };
    }

    private static CellRecord Cell(uint formId, int gridX, int gridY, LandHeightmap? heightmap = null,
        LandVisualData? visualData = null, byte? hideFlags = null, PlacedReference[]? references = null,
        uint flags = 0)
    {
        var cell = new CellRecord
        {
            FormId = formId,
            GridX = gridX,
            GridY = gridY,
            Flags = flags,
            Heightmap = heightmap,
            LandVisualData = visualData,
            LandHideFlags = hideFlags
        };
        if (references is not null)
        {
            cell.PlacedObjects.AddRange(references);
        }

        return cell;
    }

    /// <summary>A cell that holds one reference of its own, so the engine's empty-list cull does not apply.</summary>
    private static CellRecord ReferencedCell(uint formId, int gridX, int gridY, LandHeightmap? heightmap = null,
        LandVisualData? visualData = null)
    {
        return Cell(formId, gridX, gridY, heightmap, visualData, references: [Reference(formId + 0x1000)]);
    }

    private static CellRecord PersistentCell(uint formId, params PlacedReference[] references)
    {
        var cell = new CellRecord { FormId = formId, IsPersistentCell = true };
        cell.PlacedObjects.AddRange(references);
        return cell;
    }

    private static WorldspaceRecord World(uint formId, uint? parent, ushort? parentUseFlags, params CellRecord[] cells)
    {
        return new WorldspaceRecord
        {
            FormId = formId,
            ParentWorldspaceFormId = parent,
            ParentUseFlags = parentUseFlags,
            Cells = [.. cells]
        };
    }

    /// <summary>
    ///     A Tamriel-shaped source world: DNAM water -14,000 and land -27,000, the values Skyrim's child worlds read at
    ///     the end of their PNAM bit 0 chain.
    /// </summary>
    private static WorldspaceRecord SeaSource(params CellRecord[] cells)
    {
        return World(0x3C, null, null, cells) with { DefaultWaterHeight = -14_000f, DefaultLandHeight = -27_000f };
    }

    private static void AssertEngineFlatDefault(float expectedOffset, LandHeightmap? heightmap)
    {
        var flat = Assert.IsType<LandHeightmap>(heightmap);
        Assert.Equal(expectedOffset, flat.HeightOffset);
        Assert.Equal(1089, flat.HeightDeltas.Length);
        Assert.DoesNotContain(flat.HeightDeltas, static delta => delta != 0);
        Assert.Null(flat.SourceParentCellFormId); // never emitted as a cell's own LAND
    }

    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Skyrim)]
    public void UseLandData_LandlessChildCellHoldsTheParentsSameGridLand(BethesdaGame game)
    {
        // Both cells hold the parent's heights (the engine loads them and builds collision from them); only the one
        // with a reference is drawn. Near miss: a rule without the empty-list cull draws the empty cell too.
        var parentHeightmap = Heightmap(29f);
        var parentVisuals = new LandVisualData();
        var emptyParentHeightmap = Heightmap(1f);
        var child = ReferencedCell(0x20, 4, -2);
        var empty = Cell(0x21, 5, -2);
        var worldspaces = new List<WorldspaceRecord>
        {
            World(0x3C, null, null,
                Cell(0x10, 4, -2, parentHeightmap, parentVisuals), Cell(0x11, 5, -2, emptyParentHeightmap)),
            World(0xA0C2B, 0x3C, OasisFlags, child, empty)
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, game);

        Assert.Same(parentHeightmap, child.Heightmap);
        Assert.Same(parentVisuals, child.LandVisualData);
        Assert.Null(child.OwnLandHeightmap); // nothing of its own to keep
        Assert.Null(child.OwnLandVisualData);
        Assert.Equal(0, child.HiddenLandQuadrants);
        Assert.Same(emptyParentHeightmap, empty.Heightmap);
        Assert.Equal(LandQuadrants.All, empty.HiddenLandQuadrants);
    }

    [Theory]
    [InlineData(UseMapDataOnly)] // every New Vegas child stores 0x0004
    [InlineData(DcWorldFlags)]
    [InlineData(null)] // no PNAM at all
    public void WithoutBitZero_ChildCellsKeepWhatTheyHaveAndDrawIt(ushort? parentUseFlags)
    {
        // No remap, so no empty-list cull either: Attach3D tests the remap bit before the reference list (near miss:
        // culling every LAND with no references, which would hide both cells). The LAND-less cell beside the owned
        // one holds CreateLandscape's flat plane at the child's own default land height (no DNAM: -2048.0, VHGT
        // offset -256), never the parent's same-grid LAND (near miss: remapping without bit 0, which would give it 1).
        var ownHeightmap = Heightmap(12f);
        var landless = Cell(0x20, 0, 0);
        var owned = Cell(0x21, 1, 0, ownHeightmap);
        var worldspaces = new List<WorldspaceRecord>
        {
            World(0x1, null, null, Cell(0x10, 0, 0, Heightmap(1f)), Cell(0x11, 1, 0, Heightmap(2f))),
            World(0x2, 0x1, parentUseFlags, landless, owned)
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, BethesdaGame.FalloutNewVegas);

        AssertEngineFlatDefault(-256f, landless.Heightmap);
        Assert.Equal(LandHeightmapOrigin.EngineDefaultNoLand, landless.Heightmap!.Origin);
        Assert.Null(landless.OwnLandHeightmap);
        Assert.Same(ownHeightmap, owned.Heightmap);
        Assert.Null(owned.OwnLandHeightmap);
        Assert.Equal(0, landless.HiddenLandQuadrants);
        Assert.Equal(0, owned.HiddenLandQuadrants);
    }

    [Fact]
    public void UseLandData_OwnLandCellDrawsTheParentsLandAndKeepsItsOwnBesideIt()
    {
        // The engine marks a record-loaded LAND too: Load skips its own VHGT/VNML/VCLR/BTXT/ATXT/VTXT and
        // LoadVerticesIntoArrays reads the parent's, textures included (MegatonWorld: 11 own LANDs, 0 with the
        // parent's VHGT bytes).
        var parentHeightmap = Heightmap(29f);
        var parentVisuals = new LandVisualData();
        var ownHeightmap = Heightmap(500f);
        var ownVisuals = new LandVisualData();
        var child = ReferencedCell(0x20, -3, 7, ownHeightmap, ownVisuals);
        var worldspaces = new List<WorldspaceRecord>
        {
            World(0x3C, null, null, Cell(0x10, -3, 7, parentHeightmap, parentVisuals)),
            World(0xA74, 0x3C, MegatonFlags, child)
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, BethesdaGame.Fallout3);

        Assert.Same(parentHeightmap, child.Heightmap);
        Assert.Same(parentVisuals, child.LandVisualData);
        Assert.Same(ownHeightmap, child.OwnLandHeightmap);
        Assert.Same(ownVisuals, child.OwnLandVisualData);
        Assert.Equal(0, child.HiddenLandQuadrants);
    }

    [Fact]
    public void UseLandData_ParentWithoutVisualDataLeavesTheChildDrawingNone()
    {
        // The drawn layers follow the parent's DATA flags, so a parent LAND with heights only clears the drawn
        // visual data; the child's own layers stay reachable.
        var parentHeightmap = Heightmap(29f);
        var ownVisuals = new LandVisualData();
        var child = ReferencedCell(0x20, 0, 0, Heightmap(3f), ownVisuals);
        var worldspaces = new List<WorldspaceRecord>
        {
            World(0x1, null, null, Cell(0x10, 0, 0, parentHeightmap)),
            World(0x2, 0x1, UseLandData, child)
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, BethesdaGame.Skyrim);

        Assert.Same(parentHeightmap, child.Heightmap);
        Assert.Null(child.LandVisualData);
        Assert.Same(ownVisuals, child.OwnLandVisualData);
    }

    [Fact]
    public void UseLandData_ChainStopsAtTheFirstParentWithoutBitZero()
    {
        // FindLandDataInFile recurses only while the worldspace it is in has bit 0: the middle world's own cells
        // are the source, never the root's (near miss: the root's same-grid terrain).
        var middleHeightmap = Heightmap(40f);
        var child = ReferencedCell(0x30, 2, 2);
        var worldspaces = new List<WorldspaceRecord>
        {
            World(0x1, null, null, Cell(0x10, 2, 2, Heightmap(5f))),
            World(0x2, 0x1, UseMapDataOnly, Cell(0x20, 2, 2, middleHeightmap)),
            World(0x3, 0x2, UseLandData, child)
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, BethesdaGame.FalloutNewVegas);

        Assert.Same(middleHeightmap, child.Heightmap);
    }

    [Fact]
    public void UseLandData_ChainPassesThroughParentsThatAlsoSetBitZero()
    {
        // A parent with bit 0 is never searched itself: the recursion goes on to ITS parent, for the child and for
        // the parent's own cells alike. The child is listed first: a direct-parent rule would read the middle
        // world's own heights before remapping them (near miss: the middle world's heights).
        var rootHeightmap = Heightmap(5f);
        var middleCell = ReferencedCell(0x20, 2, 2, Heightmap(40f));
        var child = ReferencedCell(0x30, 2, 2);
        var worldspaces = new List<WorldspaceRecord>
        {
            World(0x3, 0x2, UseLandData, child),
            World(0x2, 0x1, UseLandData, middleCell),
            World(0x1, null, null, Cell(0x10, 2, 2, rootHeightmap))
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, BethesdaGame.Skyrim);

        Assert.Same(rootHeightmap, child.Heightmap);
        Assert.Same(rootHeightmap, middleCell.Heightmap);
        Assert.Equal(40f, middleCell.OwnLandHeightmap?.HeightOffset);
    }

    [Fact]
    public void UseLandData_ChainGapIsNotSkipped()
    {
        // The middle world has no bit 0 and no cells: the engine searches it, finds no LAND, and keeps
        // CreateLandscape's flat grid at the child's default land height (no DNAM: -2048.0, VHGT offset -256). The
        // TES4 rule walks on to the nearest ancestor with cells; this one must not.
        var child = ReferencedCell(0x30, 2, 2);
        var worldspaces = new List<WorldspaceRecord>
        {
            World(0x1, null, null, Cell(0x10, 2, 2, Heightmap(5f))),
            World(0x2, 0x1, UseMapDataOnly),
            World(0x3, 0x2, UseLandData, child)
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, BethesdaGame.Fallout3);

        AssertEngineFlatDefault(-256f, child.Heightmap);
        Assert.Null(child.LandVisualData);
        Assert.Equal(0, child.HiddenLandQuadrants);

        // Control: the same worlds under the TES4 rule do reach the root.
        var rootHeightmap = Heightmap(5f);
        var tes4Child = Cell(0x30, 2, 2);
        CellLinkageHandler.InheritTerrainFromParentWorldspaces(
        [
            World(0x1, null, null, Cell(0x10, 2, 2, rootHeightmap)),
            World(0x2, 0x1, UseMapDataOnly),
            World(0x3, 0x2, UseLandData, tes4Child)
        ], BethesdaGame.Oblivion);
        Assert.Same(rootHeightmap, tes4Child.Heightmap);
    }

    [Fact]
    public void UseLandData_SourceWithoutLandAtTheGridHoldsTheEngineFlatDefault()
    {
        // FindLandDataInFile finds no LAND at (9,9) in the source, so LoadVerticesIntoArrays returns before reading
        // any record (New Vegas 0x8237877C) and CreateLandscape's flat grid stays, at the child's DNAM default land
        // height (1000.0: VHGT offset 125). The own LAND is still unread: it moves aside. The referenced cell draws
        // the flat grid, the empty one holds it hidden (near misses: no terrain at all, and keeping the own LAND).
        // No retail master has such a cell.
        var ownHeightmap = Heightmap(12f);
        var ownVisuals = new LandVisualData();
        var child = ReferencedCell(0x20, 9, 9, ownHeightmap, ownVisuals);
        var landless = Cell(0x21, 8, 9);
        var worldspaces = new List<WorldspaceRecord>
        {
            World(0x1, null, null, Cell(0x10, 0, 0, Heightmap(1f)), Cell(0x11, 9, 9)),
            World(0x2, 0x1, UseLandData, child, landless) with { DefaultLandHeight = 1000f }
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, BethesdaGame.Fallout3);

        AssertEngineFlatDefault(125f, child.Heightmap);
        Assert.Null(child.LandVisualData);
        Assert.Same(ownHeightmap, child.OwnLandHeightmap);
        Assert.Same(ownVisuals, child.OwnLandVisualData);
        Assert.Equal(0, child.HiddenLandQuadrants);
        AssertEngineFlatDefault(125f, landless.Heightmap);
        Assert.Null(landless.OwnLandHeightmap);
        Assert.Equal(LandQuadrants.All, landless.HiddenLandQuadrants);

        // A second pass finds the flat grid already drawn and keeps the own LAND.
        var flat = child.Heightmap;
        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, BethesdaGame.Fallout3);
        Assert.Same(flat, child.Heightmap);
        Assert.Same(ownHeightmap, child.OwnLandHeightmap);
    }

    [Theory]
    [InlineData(BethesdaGame.Fallout3, 125f)]
    [InlineData(BethesdaGame.FalloutNewVegas, 125f)]
    [InlineData(BethesdaGame.Skyrim, -3375f)]
    public void UseLandData_FlatDefaultHeightIsTheChildsOwnOrInSkyrimTheSources(BethesdaGame game, float offset)
    {
        // Fallout 3 and New Vegas read the cell's own worldspace's default land height (here 1000.0); Skyrim's
        // TESWorldSpace::GetDefaultLandHeight (0x005544F0) recurses into the PU_LAND parent, so it reads the
        // source's (Tamriel's DNAM -27000.0: VHGT offset -3375). Near miss: one rule for all three games.
        var child = ReferencedCell(0x20, 9, 9);
        var worldspaces = new List<WorldspaceRecord>
        {
            World(0x3C, null, null, Cell(0x10, 0, 0, Heightmap(1f))) with { DefaultLandHeight = -27000f },
            World(0x2, 0x3C, UseLandData, child) with { DefaultLandHeight = 1000f }
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, game);

        AssertEngineFlatDefault(offset, child.Heightmap);
    }

    [Fact]
    public void UseLandData_SourceLandWithoutHeightsHoldsTheFlatDefaultUnderItsVisualData()
    {
        // FindLandDataInFile takes any LAND at the grid; one without VHGT leaves the flat grid and supplies its
        // layers (Inferred: VHGT is the only height LoadVerticesIntoArrays writes). Near miss: a source map keyed on
        // heights alone draws nothing. No retail source cell is like this.
        var sourceVisuals = new LandVisualData();
        var child = ReferencedCell(0x20, 0, 0);
        var worldspaces = new List<WorldspaceRecord>
        {
            World(0x1, null, null, Cell(0x10, 0, 0, visualData: sourceVisuals)),
            World(0x2, 0x1, UseLandData, child)
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, BethesdaGame.Skyrim);

        AssertEngineFlatDefault(-256f, child.Heightmap);
        Assert.Same(sourceVisuals, child.LandVisualData);
    }

    [Fact]
    public void UseLandData_VisualOnlyOwnLandMovesAside()
    {
        // An own LAND with layers but no VHGT is unread too: it moves aside with or without a source LAND at the
        // grid (near misses: a guard or a move-aside keyed on heights alone). No retail bit 0 child has one.
        var noSourceVisuals = new LandVisualData();
        var noSource = ReferencedCell(0x20, 9, 9, visualData: noSourceVisuals);
        var withSourceVisuals = new LandVisualData();
        var withSource = ReferencedCell(0x21, 0, 0, visualData: withSourceVisuals);
        var parentHeightmap = Heightmap(5f);
        var worldspaces = new List<WorldspaceRecord>
        {
            World(0x1, null, null, Cell(0x10, 0, 0, parentHeightmap)),
            World(0x2, 0x1, UseLandData, noSource, withSource)
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, BethesdaGame.Fallout3);

        AssertEngineFlatDefault(-256f, noSource.Heightmap);
        Assert.Null(noSource.LandVisualData);
        Assert.Same(noSourceVisuals, noSource.OwnLandVisualData);
        Assert.Same(parentHeightmap, withSource.Heightmap);
        Assert.Null(withSource.LandVisualData);
        Assert.Same(withSourceVisuals, withSource.OwnLandVisualData);
    }

    [Theory]
    [InlineData(BethesdaGame.FalloutNewVegas, 0)]
    [InlineData(BethesdaGame.Skyrim, 0)]
    [InlineData(BethesdaGame.Fallout3, 1)]
    public void UseLandData_PersistentReferenceCountsAtTheGridItsPositionKeys(BethesdaGame game, int referencedX)
    {
        // TESWorldSpace keys a persistent reference by (int)x >> 12: New Vegas (fctiwz) and Skyrim (__ftol2) truncate
        // 4095.6 to 4095, grid 0; Fallout 3's fistp rounds it to 4096, grid 1 (round half to even, Assumed). Near
        // miss: one key rule for all three games.
        var atZero = Cell(0x20, 0, 0);
        var atOne = Cell(0x21, 1, 0);
        var worldspaces = new List<WorldspaceRecord>
        {
            World(0x1, null, null, Cell(0x10, 0, 0, Heightmap(1f)), Cell(0x11, 1, 0, Heightmap(2f))),
            World(0x2, 0x1, UseLandData, PersistentCell(0x2F, Reference(0x900, 4095.6f, 10f)), atZero, atOne)
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, game);

        Assert.Equal(referencedX == 0 ? 0 : LandQuadrants.All, atZero.HiddenLandQuadrants);
        Assert.Equal(referencedX == 1 ? 0 : LandQuadrants.All, atOne.HiddenLandQuadrants);
    }

    [Fact]
    public void UseLandData_PersistentReferenceKeyTruncatesTowardZero()
    {
        // x = -0.5 truncates to 0, so the reference keys to grid 0; floor(x / 4096), the grid BMT's redistribution
        // uses, would be -1 (near miss).
        var atZero = Cell(0x20, 0, 0);
        var atMinusOne = Cell(0x21, -1, 0);
        var worldspaces = new List<WorldspaceRecord>
        {
            World(0x1, null, null, Cell(0x10, 0, 0, Heightmap(1f)), Cell(0x11, -1, 0, Heightmap(2f))),
            World(0x2, 0x1, UseLandData, PersistentCell(0x2F, Reference(0x900, -0.5f, 2048f)), atZero, atMinusOne)
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, BethesdaGame.FalloutNewVegas);

        Assert.Equal(0, atZero.HiddenLandQuadrants);
        Assert.Equal(LandQuadrants.All, atMinusOne.HiddenLandQuadrants);
    }

    [Fact]
    public void UseLandData_MovedReferencesCountWhereTheEngineAddsThem()
    {
        // BMT's persistent-reference redistribution moves references and names their container. A reference from the
        // world's persistent cell counts where its position keys (AssignPersistentRefsToCell), not in the cell BMT put
        // it in; any other counts for the cell it was loaded under (ConstructObject). Near miss: counting each cell's
        // PlacedObjects where they sit, which draws the two hosts and hides the two owners.
        var keyedHere = Cell(0x20, 0, 0);
        var owner = Cell(0x21, 2, 0);
        var host = Cell(0x22, 1, 0, references:
        [
            Reference(0x900, 100f, 100f, originCell: 0x2F),
            Reference(0x901, 4200f, 100f, originCell: 0x21)
        ]);
        var worldspaces = new List<WorldspaceRecord>
        {
            World(0x1, null, null, Cell(0x10, 0, 0, Heightmap(1f)), Cell(0x11, 1, 0, Heightmap(2f)),
                Cell(0x12, 2, 0, Heightmap(3f))),
            World(0x2, 0x1, UseLandData, PersistentCell(0x2F), keyedHere, owner, host)
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, BethesdaGame.Skyrim);

        Assert.Equal(0, keyedHere.HiddenLandQuadrants);
        Assert.Equal(0, owner.HiddenLandQuadrants);
        Assert.Equal(LandQuadrants.All, host.HiddenLandQuadrants);
    }

    [Fact]
    public void UseLandData_InitiallyDisabledReferencesCount()
    {
        // TESObjectCELL::AddReference and AssignPersistentRefsToCell test no 0x800 flag (Read): an initially disabled
        // reference keeps the cell drawn. Retail cannot tell the readings apart: the one Skyrim cell whose list holds
        // only a disabled reference, WhiterunDragonsreachWorld (4,-2), sets all four XCLC bits and is culled anyway.
        var child = Cell(0x20, 0, 0, references: [Reference(0x900) with { IsInitiallyDisabled = true }]);
        var worldspaces = new List<WorldspaceRecord>
        {
            World(0x1, null, null, Cell(0x10, 0, 0, Heightmap(1f))),
            World(0x2, 0x1, UseLandData, child)
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, BethesdaGame.Skyrim);

        Assert.Equal(0, child.HiddenLandQuadrants);
    }

    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Skyrim)]
    public void HideFlags_HideTheirQuadrantsInEveryWorld(BethesdaGame game)
    {
        // TESObjectCELL::GetHideLand tests XCLC byte 8 bit q for quad q whether or not the LAND is remapped, and only
        // bits 0 to 3 (near miss: the high nibble). The heights stay.
        var ownHeightmap = Heightmap(12f);
        var plain = Cell(0x20, 0, 0, ownHeightmap, hideFlags: 0xF5);
        var remapped = Cell(0x30, 0, 0, hideFlags: 0x02, references: [Reference(0x900)]);
        var worldspaces = new List<WorldspaceRecord>
        {
            World(0x1, null, null, plain, Cell(0x10, 1, 0, Heightmap(1f))),
            World(0x3, 0x1, UseLandData, remapped)
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, game);

        Assert.Equal(0x05, plain.HiddenLandQuadrants);
        Assert.Same(ownHeightmap, plain.Heightmap);
        Assert.Equal(0x02, remapped.HiddenLandQuadrants);
    }

    [Theory]
    [InlineData(BethesdaGame.Skyrim, (byte)0x53, LandQuadrants.All)] // LabyrinthianMazeWorld's DATA
    [InlineData(BethesdaGame.Skyrim, (byte)0x43, (byte)0)] // KatariahWorld's: 0x53 without bit 0x10
    [InlineData(BethesdaGame.Fallout3, (byte)0x53, (byte)0)]
    [InlineData(BethesdaGame.FalloutNewVegas, (byte)0x53, (byte)0)]
    public void NoLandscapeWorldHidesEveryQuadrantInSkyrimOnly(BethesdaGame game, byte dataFlags, byte expected)
    {
        // Skyrim's GetHideLand tests the cell's own world's WRLD DATA 0x10 (GetNoLand) first; Fallout 3 and New Vegas
        // have no such test (near misses: applying it to them, or reading another DATA bit).
        var cell = Cell(0x20, 0, 0, Heightmap(12f), references: [Reference(0x900)]);
        var worldspaces = new List<WorldspaceRecord> { World(0x1, null, null, cell) with { Flags = dataFlags } };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, game);

        Assert.Equal(expected, cell.HiddenLandQuadrants);
    }

    [Fact]
    public void UseLandData_SkyrimEmptyCellWhoseWaterIsKept_DrawsItsLandAsAfterALoadingScreen()
    {
        // On a loading-screen arrival TESV's LoadVertices attaches no land under the loading menu, the auto-water
        // reference joins a kept cell's list, and AttachAllLand3D makes the land's first Attach3D with a non-empty
        // list: only GetHideLand hides (Read and Emulated in TESV.exe 2013-07-17). BMT draws every such cell so. The
        // water: the source's DNAM -14,000 at the end of the PNAM bit 0 chain, over land at -14,400 (kept) and
        // -13,600 (dry). Near misses: the first attach's cull (All, All, All); dropping XCLC after the load (0 for the
        // 0x05 cell); deciding by the child's own DNAM water -20,000 (the first two dry: All).
        var kept = Cell(0x20, 0, 0);
        var keptWithHideBits = Cell(0x21, 1, 0, hideFlags: 0x05);
        var dry = Cell(0x22, 2, 0);
        var worldspaces = new List<WorldspaceRecord>
        {
            SeaSource(Cell(0x10, 0, 0, Heightmap(-1800f)), Cell(0x11, 1, 0, Heightmap(-1800f)),
                Cell(0x12, 2, 0, Heightmap(-1700f))),
            World(0x2, 0x3C, UseLandData, kept, keptWithHideBits, dry) with { DefaultWaterHeight = -20_000f }
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, BethesdaGame.Skyrim);

        Assert.Equal(0, kept.HiddenLandQuadrants);
        Assert.True(kept.LandShownAfterLoadingScreen);
        Assert.Equal(0x05, keptWithHideBits.HiddenLandQuadrants);
        Assert.True(keptWithHideBits.LandShownAfterLoadingScreen);
        Assert.Equal(LandQuadrants.All, dry.HiddenLandQuadrants);
        Assert.False(dry.LandShownAfterLoadingScreen);
    }

    [Fact]
    public void UseLandData_SkyrimKeptWaterUnderFourHideBits_IsHiddenWholeAndNotFlagged()
    {
        // An empty cell whose water is kept (-14,400 under -14,000) but whose XCLC byte 8 hides all four quads: after
        // a loading screen GetHideLand still hides every quad, so the cell is hidden whole and not marked as shown
        // after a loading screen. Near miss: the flag from the list and the water alone (All with the flag true).
        var cell = Cell(0x20, 0, 0, hideFlags: 0x0F);
        var worldspaces = new List<WorldspaceRecord>
        {
            SeaSource(Cell(0x10, 0, 0, Heightmap(-1800f))),
            World(0x2, 0x3C, UseLandData, cell)
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, BethesdaGame.Skyrim);

        Assert.Equal(LandQuadrants.All, cell.HiddenLandQuadrants);
        Assert.False(cell.LandShownAfterLoadingScreen);
    }

    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void UseLandData_FalloutKeepsTheFirstAttachCull(BethesdaGame game)
    {
        // Fallout 3 and New Vegas keep the first attach (owner call O-1; 0 retail cells keep water in a hidden cell).
        // The child's own DNAM water (-10,000), which they read, lies above every cell's land, so the has-water rule
        // keeps all three (checked first). Near miss: the rule without its Skyrim gate (0, 0x05, 0).
        var first = Cell(0x20, 0, 0) with { WorldspaceFormId = 0x2 };
        var withHideBits = Cell(0x21, 1, 0, hideFlags: 0x05) with { WorldspaceFormId = 0x2 };
        var third = Cell(0x22, 2, 0) with { WorldspaceFormId = 0x2 };
        var worldspaces = new List<WorldspaceRecord>
        {
            SeaSource(Cell(0x10, 0, 0, Heightmap(-1800f)), Cell(0x11, 1, 0, Heightmap(-1800f)),
                Cell(0x12, 2, 0, Heightmap(-1700f))),
            World(0x2, 0x3C, UseLandData, first, withHideBits, third) with { DefaultWaterHeight = -10_000f }
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, game);

        var catalog = WorldWaterCatalog.Create(worldspaces, game);
        foreach (var cell in new[] { first, withHideBits, third })
        {
            Assert.NotNull(catalog.ResolveHeight(cell));
            Assert.Equal(LandQuadrants.All, cell.HiddenLandQuadrants);
            Assert.False(cell.LandShownAfterLoadingScreen);
        }
    }

    [Theory]
    [InlineData(1250f, 10623.6f, (byte)0, true)] // Riften-shaped: XCLW held as 10,624 over land at 10,000
    [InlineData(-1800f, -15_000f, LandQuadrants.All, false)] // XCLW below land at -14,400 that the default covers
    public void UseLandData_SkyrimCellWaterDecidesBeforeTheWorldDefault(float sourceOffset, float storedWater,
        byte expectedMask, bool expectedShown)
    {
        // GetWaterHeight reads the cell's own XCLW (rounded at load) before the world default. Near miss: deciding by
        // the default (-14,000) alone, which drops the first cell's water (All) and keeps the second's (0).
        var cell = Cell(0x20, 0, 0) with { StoredWaterHeight = storedWater };
        var worldspaces = new List<WorldspaceRecord>
        {
            SeaSource(Cell(0x10, 0, 0, Heightmap(sourceOffset))),
            World(0x2, 0x3C, UseLandData, cell)
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, BethesdaGame.Skyrim);

        Assert.Equal(expectedMask, cell.HiddenLandQuadrants);
        Assert.Equal(expectedShown, cell.LandShownAfterLoadingScreen);
    }

    [Fact]
    public void UseLandData_SkyrimNoLandscapeWorldHidesAWaterKeepingCellWhole()
    {
        // WRLD DATA 0x10 is GetHideLand's: it hides all four quads at every attach, the listed water reference or not
        // (near miss: the after-loading-screen state ignoring it, 0).
        var cell = Cell(0x20, 0, 0);
        var worldspaces = new List<WorldspaceRecord>
        {
            SeaSource(Cell(0x10, 0, 0, Heightmap(-1800f))),
            World(0x2, 0x3C, UseLandData, cell) with { Flags = 0x10 }
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, BethesdaGame.Skyrim);

        Assert.Equal(LandQuadrants.All, cell.HiddenLandQuadrants);
        Assert.False(cell.LandShownAfterLoadingScreen);
    }

    [Fact]
    public void UseLandData_SkyrimEqualityLeavesTheCellHidden()
    {
        // Land exactly at the water (-14,000): dry, so no auto-water reference and the first attach's cull stands
        // (near miss: "<=", which shows it).
        var cell = Cell(0x20, 0, 0);
        var worldspaces = new List<WorldspaceRecord>
        {
            SeaSource(Cell(0x10, 0, 0, Heightmap(-1750f))),
            World(0x2, 0x3C, UseLandData, cell)
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, BethesdaGame.Skyrim);

        Assert.Equal(LandQuadrants.All, cell.HiddenLandQuadrants);
        Assert.False(cell.LandShownAfterLoadingScreen);
    }

    [Theory]
    [InlineData("plugin", false)]
    [InlineData("dump", false)]
    [InlineData("parentsIncomplete", false)]
    [InlineData("unknownLand", false)]
    [InlineData("loadOrder", true)]
    public void UseLandData_SkyrimStandInIsShownOnlyInACompleteLoadOrder(string scopeName, bool shown)
    {
        // The source has no LAND at (0,0), so the child holds CreateLandscape's stand-in at the source's DNAM land
        // height (-27,000: VHGT offset -3375), below the water. Only a complete load order knows no file holds a LAND
        // there; a plugin alone, a dump, or the Load Order view missing a master (a parent world possibly missing, or a
        // cell of unknown LAND anywhere) may lack it, so the cell keeps the first attach (stated approximation SA-L5).
        // Near misses: dropping that check (plugin and dump shown, 0); a check of Planes and LandlessOnlyUnderOwnCells
        // alone (parentsIncomplete and unknownLand shown, 0); requiring record heights in a complete order too (load
        // order hidden, All).
        var scope = scopeName switch
        {
            "plugin" => EngineDefaultLandScope.Plugin(0),
            "dump" => EngineDefaultLandScope.None,
            "parentsIncomplete" => EngineDefaultLandScope.LoadOrder with { ParentWorldsComplete = false },
            "unknownLand" => EngineDefaultLandScope.LoadOrder with
            {
                CellsWithUnknownLand = new HashSet<uint> { 0x99 }
            },
            _ => EngineDefaultLandScope.LoadOrder
        };
        var cell = Cell(0x20, 0, 0);
        var worldspaces = new List<WorldspaceRecord>
        {
            SeaSource(ReferencedCell(0x10, 5, 5, Heightmap(1f))),
            World(0x2, 0x3C, UseLandData, cell)
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, BethesdaGame.Skyrim, scope);

        AssertEngineFlatDefault(-3375f, cell.Heightmap);
        Assert.Equal(LandHeightmapOrigin.EngineDefaultRemapped, cell.Heightmap!.Origin);
        Assert.Equal(shown ? (byte)0 : LandQuadrants.All, cell.HiddenLandQuadrants);
        Assert.Equal(shown, cell.LandShownAfterLoadingScreen);
    }

    [Fact]
    public void UseLandData_UnresolvedParentOrCycleLeavesCellsUntouched()
    {
        var orphan = Cell(0x20, 0, 0);
        var cycleA = Cell(0x40, 2, 2, Heightmap(7f), hideFlags: 0x08);
        var cycleB = Cell(0x41, 2, 2, Heightmap(8f));
        var worldspaces = new List<WorldspaceRecord>
        {
            World(0x2, 0x99, UseLandData, orphan), // parent not loaded: GetParentWorld is null
            World(0xA, 0xB, UseLandData, cycleA),
            World(0xB, 0xA, UseLandData, cycleB)
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, BethesdaGame.Skyrim);

        Assert.Null(orphan.Heightmap);
        Assert.Equal(7f, cycleA.Heightmap?.HeightOffset);
        Assert.Equal(8f, cycleB.Heightmap?.HeightOffset);
        Assert.Null(cycleA.OwnLandHeightmap);
        Assert.Equal(0, orphan.HiddenLandQuadrants);
        Assert.Equal(0x08, cycleA.HiddenLandQuadrants); // its hide flags alone
        Assert.Equal(0, cycleB.HiddenLandQuadrants);
    }

    [Fact]
    public void UseLandData_InteriorAndPersistentCellsAreNotGridTerrain()
    {
        var interior = new CellRecord { FormId = 0x21, Flags = 0x01, GridX = 0, GridY = 0, LandHideFlags = 0x0F };
        var persistent = new CellRecord { FormId = 0x22, IsPersistentCell = true, GridX = 0, GridY = 0 };
        var worldspaces = new List<WorldspaceRecord>
        {
            World(0x1, null, null, Cell(0x10, 0, 0, Heightmap(1f))),
            World(0x2, 0x1, UseLandData, interior, persistent)
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, BethesdaGame.FalloutNewVegas);

        Assert.Null(interior.Heightmap);
        Assert.Null(persistent.Heightmap);
        Assert.Equal(0, interior.HiddenLandQuadrants);
        Assert.Equal(0, persistent.HiddenLandQuadrants);
    }

    [Fact]
    public void UseLandData_RunningTwiceKeepsTheOwnLandAndTheMask()
    {
        var parentHeightmap = Heightmap(29f);
        var ownHeightmap = Heightmap(500f);
        var child = Cell(0x20, 0, 0, ownHeightmap);
        var worldspaces = new List<WorldspaceRecord>
        {
            World(0x1, null, null, Cell(0x10, 0, 0, parentHeightmap)),
            World(0x2, 0x1, UseLandData, child)
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, BethesdaGame.Fallout3);
        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, BethesdaGame.Fallout3);

        Assert.Same(parentHeightmap, child.Heightmap);
        Assert.Same(ownHeightmap, child.OwnLandHeightmap);
        Assert.Equal(LandQuadrants.All, child.HiddenLandQuadrants);
    }

    [Theory]
    [InlineData(BethesdaGame.Fallout4)]
    [InlineData(BethesdaGame.Fallout76)]
    [InlineData(BethesdaGame.Starfield)]
    public void UseLandData_IsUnreadPastSkyrim(BethesdaGame game)
    {
        var child = Cell(0x20, 0, 0, hideFlags: 0x0F);
        var worldspaces = new List<WorldspaceRecord>
        {
            World(0x1, null, null, Cell(0x10, 0, 0, Heightmap(1f))),
            World(0x2, 0x1, UseLandData, child)
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, game);

        Assert.Null(child.Heightmap);
        Assert.Equal(0, child.HiddenLandQuadrants);
    }

    [Fact]
    public void Tes4RuleIgnoresParentUseFlags()
    {
        // Oblivion has no PNAM: its rule fills only cells without a heightmap, whatever the flags say, and never moves
        // a cell's own LAND aside (near miss: the PNAM rule replacing the own heights). Its remap cull hides the empty
        // cell whole with the parent's heights kept, and draws the referenced one whatever its stored hide bits (near
        // miss: GetHideLand's XCLC bits, 0x0F here, which Oblivion's 8-byte XCLC never carries).
        var ownHeightmap = Heightmap(31f);
        var owned = Cell(0x21, 1, 0, ownHeightmap, hideFlags: 0x0F, references: [Reference(0x900)]);
        var landless = Cell(0x20, 0, 0);
        var parentHeightmap = Heightmap(29f);
        var worldspaces = new List<WorldspaceRecord>
        {
            World(0x3C, null, null, Cell(0x10, 0, 0, parentHeightmap), Cell(0x11, 1, 0, Heightmap(30f))),
            World(0x1C31A, 0x3C, UseLandData, landless, owned)
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, BethesdaGame.Oblivion);

        Assert.Same(parentHeightmap, landless.Heightmap);
        Assert.Equal(LandQuadrants.All, landless.HiddenLandQuadrants);
        Assert.Same(ownHeightmap, owned.Heightmap);
        Assert.Null(owned.OwnLandHeightmap);
        Assert.Equal(0, owned.HiddenLandQuadrants);
    }

    [Fact]
    public void OblivionCull_WnamChildCellWithoutAReferenceIsHiddenWholeAndKeepsItsHeights()
    {
        // SetCell sets 0x400 on every LAND of a world whose WNAM resolves, and Attach3D culls the Land node of all four
        // quads of such a LAND whose cell's object list is empty, after building its collision: the empty child cell
        // is hidden whole and keeps the parent's heights (near misses: no cull, as before; dropping the heights with
        // the land), and the referenced one is drawn. Tamriel's cells hold no reference either and stay drawn: their
        // LAND is not remapped (near miss: the empty-list rule without the 0x400 gate). A second run changes nothing.
        var parentHeights = Heightmap(-12f);
        var parentEastHeights = Heightmap(-13f);
        var tamrielCell = Cell(0x4100, -48, -9, parentHeights);
        var tamrielEastCell = Cell(0x4101, -47, -9, parentEastHeights);
        var empty = Cell(0x4200, -48, -9);
        var referenced = Cell(0x4201, -47, -9, references: [Reference(0x4900)]);
        var worldspaces = new List<WorldspaceRecord>
        {
            World(Tamriel, null, null, tamrielCell, tamrielEastCell),
            World(AnvilWorld, Tamriel, null, empty, referenced)
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, BethesdaGame.Oblivion);
        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, BethesdaGame.Oblivion);

        Assert.Equal(LandQuadrants.All, empty.HiddenLandQuadrants);
        Assert.Same(parentHeights, empty.Heightmap);
        Assert.Equal(0, referenced.HiddenLandQuadrants);
        Assert.Same(parentEastHeights, referenced.Heightmap);
        Assert.Equal(0, tamrielCell.HiddenLandQuadrants);
        Assert.Equal(0, tamrielEastCell.HiddenLandQuadrants);
    }

    [Fact]
    public void OblivionCull_CellDataFlag08HidesAReferencedWnamChildCellOnly()
    {
        // For an exterior cell CELL DATA bit 3 is read only by 0x004C9890, whose one caller is the remap-gated cull, so
        // it hides a referenced cell of a WNAM child whole (near miss: the bit ignored) and nothing in a world that
        // does not remap (near miss: the bit read outside the remap gate). An interior's bit 3 is another flag: this
        // interior is gridded and referenced, so only reading the bit there could hide it (near miss: bit 3 read on an
        // interior). Oblivion stores no hide bits (near miss: 0x05 read as GetHideLand's quadrants, as Fallout 3 to
        // Skyrim read XCLC byte 8).
        var hideLand = Cell(0x4210, 0, 0, references: [Reference(0x4910)], flags: 0x0A);
        var hasWater = Cell(0x4211, 1, 0, references: [Reference(0x4911)], flags: 0x02);
        var storedHideBits = Cell(0x4212, 2, 0, hideFlags: 0x05, references: [Reference(0x4912)], flags: 0x02);
        var interior = Cell(0x4213, 3, 0, references: [Reference(0x4913)], flags: 0x09);
        var tamrielHideLand = Cell(0x4110, 0, 0, Heightmap(29f), references: [Reference(0x4914)], flags: 0x0A);
        var worldspaces = new List<WorldspaceRecord>
        {
            World(Tamriel, null, null, tamrielHideLand),
            World(AnvilWorld, Tamriel, null, hideLand, hasWater, storedHideBits, interior)
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, BethesdaGame.Oblivion);

        Assert.Equal(LandQuadrants.All, hideLand.HiddenLandQuadrants);
        Assert.Equal(0, hasWater.HiddenLandQuadrants);
        Assert.Equal(0, storedHideBits.HiddenLandQuadrants);
        Assert.Equal(0, interior.HiddenLandQuadrants);
        Assert.Equal(0, tamrielHideLand.HiddenLandQuadrants);
    }

    [Fact]
    public void OblivionCull_UnresolvedWnamCullsNothing()
    {
        // SetCell tests the resolved WNAM: one naming no loaded world leaves 0x400 clear, so neither the empty list nor
        // DATA 0x08 hides anything, under a load order's scope and a lone plugin's alike (near miss: an unresolved WNAM
        // taken as remapped, the caution the plane pass takes when a plugin lacks the parent).
        foreach (var scope in new[] { EngineDefaultLandScope.LoadOrder, EngineDefaultLandScope.Plugin(1) })
        {
            var empty = Cell(0x01004220, 5, 5, flags: 0x0A);
            var worldspaces = new List<WorldspaceRecord> { World(0x01004320, Tamriel, null, empty) };

            CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, BethesdaGame.Oblivion, scope);

            Assert.Equal(0, empty.HiddenLandQuadrants);
        }
    }

    [Theory]
    [InlineData(4095.5f, 1)] // truncation, floor and floor(x / 4096) give 0
    [InlineData(-0.6f, -1)] // truncation gives 0
    [InlineData(-4096.5f, -1)] // half away from zero, floor and floor(x / 4096) give -2
    public void OblivionCull_PersistentReferenceKeysByRoundHalfToEven(float x, int keyedGridX)
    {
        // GetKeyForWorldCoord (0x004EFE40) converts with fistp, round half to even under the CRT's control word, then
        // shifts right 12 (Read and Emulated; the mode in play Inferred): Fallout 3's key, not the truncation BMT gave
        // Oblivion before. The world's one persistent reference keeps the cell its position keys to drawn, and the
        // three empty cells beside it are hidden whole.
        var cells = new[] { Cell(0x4230, -2, 0), Cell(0x4231, -1, 0), Cell(0x4232, 0, 0), Cell(0x4233, 1, 0) };
        var persistent = PersistentCell(0x422F, Reference(0x4930, x, 2048f));
        var worldspaces = new List<WorldspaceRecord>
        {
            World(Tamriel, null, null),
            World(AnvilWorld, Tamriel, null, persistent, cells[0], cells[1], cells[2], cells[3])
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, BethesdaGame.Oblivion);

        foreach (var cell in cells)
        {
            Assert.Equal(cell.GridX == keyedGridX ? (byte)0 : LandQuadrants.All, cell.HiddenLandQuadrants);
        }
    }

    [Fact]
    public void OblivionCull_WnamParentWithoutCellsStillRemaps()
    {
        // SetCell asks only whether the WNAM resolves: a parent world without cells still remaps the child, whose empty
        // cell is culled (near miss: tying the cull to the TES4 fill's nearest ancestor with cells, which finds none
        // here). The cell holds no heights, where the engine's LAND finds no root LAND and keeps its flat grid.
        var empty = Cell(0x4240, 3, 3);
        var worldspaces = new List<WorldspaceRecord>
        {
            World(Tamriel, null, null),
            World(AnvilWorld, Tamriel, null, empty)
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, BethesdaGame.Oblivion);

        Assert.Equal(LandQuadrants.All, empty.HiddenLandQuadrants);
        Assert.Null(empty.Heightmap);
    }

    [Fact]
    public void OblivionCull_MovedReferencesCountWhereTheEngineListsThem()
    {
        // A reference BMT's redistribution moved out of the world's persistent cell counts where its position keys
        // (0x004F03F0 lists it there), any other for the cell it was loaded under (the factory's AddReference). Near
        // miss: counting each cell's PlacedObjects where they sit, which draws the host and hides the other two.
        var keyed = Cell(0x4250, 4, 1);
        var loadedUnder = Cell(0x4251, 6, 1);
        var host = Cell(0x4252, 5, 1, references:
        [
            Reference(0x4950, 4 * 4096f + 7f, 4096f + 9f, originCell: 0x424F),
            Reference(0x4951, 5 * 4096f + 7f, 4096f + 9f, originCell: 0x4251)
        ]);
        var worldspaces = new List<WorldspaceRecord>
        {
            World(Tamriel, null, null, Cell(0x4150, 5, 1, Heightmap(2f))),
            World(AnvilWorld, Tamriel, null, PersistentCell(0x424F), keyed, loadedUnder, host)
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, BethesdaGame.Oblivion);

        Assert.Equal(0, keyed.HiddenLandQuadrants);
        Assert.Equal(0, loadedUnder.HiddenLandQuadrants);
        Assert.Equal(LandQuadrants.All, host.HiddenLandQuadrants);
    }

    [Fact]
    public void OblivionCull_InitiallyDisabledReferenceKeepsTheCellDrawn()
    {
        // AddReference (0x004D35D0) lists a reference before any flag test, so an initially disabled one keeps its cell
        // drawn (near miss: filtering disabled references; retail cannot tell, as no cell's list holds only disabled
        // ones).
        var disabledOnly = Cell(0x4260, 7, 7, references: [Reference(0x4960) with { IsInitiallyDisabled = true }]);
        var worldspaces = new List<WorldspaceRecord>
        {
            World(Tamriel, null, null),
            World(AnvilWorld, Tamriel, null, disabledOnly)
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, BethesdaGame.Oblivion);

        Assert.Equal(0, disabledOnly.HiddenLandQuadrants);
    }

    [Fact]
    public void OblivionCull_WnamCycleIsRemappedAndCulledByItsList()
    {
        // Two worlds naming each other: both WNAMs resolve, so both remap and their empty cells are culled. The
        // engine's FindLandDataInFile would recurse forever there; BMT's remap test asks only whether the WNAM
        // resolves, and the TES4 fill guards its walk (near miss: a cycle taken as no remap, which draws both). No
        // retail world has one.
        var first = Cell(0x4270, 8, 8);
        var second = Cell(0x4271, 8, 8);
        var worldspaces = new List<WorldspaceRecord>
        {
            World(0x4370, 0x4371, null, first),
            World(0x4371, 0x4370, null, second)
        };

        CellLinkageHandler.InheritTerrainFromParentWorldspaces(worldspaces, BethesdaGame.Oblivion);

        Assert.Equal(LandQuadrants.All, first.HiddenLandQuadrants);
        Assert.Equal(LandQuadrants.All, second.HiddenLandQuadrants);
    }
}
