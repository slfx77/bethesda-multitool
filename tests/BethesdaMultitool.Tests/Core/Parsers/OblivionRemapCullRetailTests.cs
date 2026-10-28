using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Terrain;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Parsers;

/// <summary>
///     Oblivion.esm under Oblivion 1.2.0416's remap cull (the OblivionCull_ cases of
///     <see cref="PnamParentLandInheritanceTests" />): every gridded cell of a world whose WNAM resolves hides all four
///     quadrants when it holds no reference or its CELL DATA has 0x08, and no other cell hides any. Every value below
///     is measured from the plugin bytes by three independent walkers applying BMT's reading of the file (block CELLs,
///     an XCLC-less one at (0, 0); own references of groups 8, 9 and 10; the world's persistent references keyed by
///     round half to even), not by running BMT: TestOutput/oblivion-remap-cull-20261026, integration c01 and c02, the
///     verifier's x10 and the design pass's d02 and d05.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class OblivionRemapCullRetailTests
{
    private const uint TalosPlazaWorld = 0x0002C10A; // ICTalosPlazaDistrict
    private const uint TalosPlazaCellDrawnByPersistentReference = 0x0001BDBD; // (6, 15)
    private const uint TalosPlazaKeyedReference = 0x000C4A3C; // ACHR of NPC_ 0x00016338 at (24587.922, 63244.688)

    /// <summary>(world, gridded cells, cells hidden whole, cells drawn) of the 30 WNAM children, by FormID.</summary>
    private static readonly WorldCull[] Children =
    [
        new(0x0000568F, 4, 4, 0), // EmptyWorld
        new(0x00011F7B, 108, 62, 46), // SETheFringe
        new(0x00011F7D, 36, 29, 7), // SENSBliss
        new(0x00011F7E, 44, 33, 11), // SENSCrucible
        new(0x000122E5, 47, 25, 22), // SENSPalace
        new(0x00014D44, 11, 8, 3), // SEVitharnWorld
        new(0x0001C318, 56, 45, 11), // BrumaWorld
        new(0x0001C319, 80, 67, 13), // BravilWorld
        new(0x0001C31A, 57, 40, 17), // AnvilWorld
        new(0x0001C31B, 67, 50, 17), // LeyawiinWorld
        new(0x0001C31C, 64, 49, 15), // CheydinhalWorld
        new(0x0001C31D, 56, 41, 15), // SkingradWorld
        new(0x0002C107, 60, 54, 6), // ICTheArcaneUniversity
        new(0x0002C108, 57, 50, 7), // ICMarketDistrict
        new(0x0002C109, 72, 65, 7), // ICArboretumDistrict
        new(0x0002C10A, 100, 92, 8), // ICTalosPlazaDistrict
        new(0x0002C10B, 68, 61, 7), // ICElvenGardensDistrict
        new(0x0002C10C, 59, 52, 7), // ICTempleDistrict
        new(0x0002C10D, 52, 45, 7), // ICArenaDistrict
        new(0x0002C10E, 42, 38, 4), // ICImperialPrisonDistrict
        new(0x0002C10F, 58, 50, 8), // ICImperialPalace
        new(0x00032AFE, 72, 56, 16), // KvatchPlaza
        new(0x0003633E, 57, 41, 16), // ChorrolWorld
        new(0x00038D48, 52, 48, 4), // AnvilCastleCourtyardWorld
        new(0x0004A250, 53, 44, 9), // ICImperialPalaceMQ16
        new(0x0004A251, 60, 53, 7), // ICTempleDistrictMQ16
        new(0x0005CF61, 59, 44, 15), // KvatchEast
        new(0x00071F7C, 65, 52, 13), // KvatchEntrance
        new(0x00091268, 300, 299, 1), // TGTempleOfTheEmperorZero
        new(0x00097CDA, 85, 71, 14) // E3Kvatch
    ];

    /// <summary>
    ///     The cells CELL DATA 0x08 hides though they hold references of their own: AnvilWorld 2, BravilWorld 1,
    ///     ChorrolWorld 1, LeyawiinWorld 2, SENSBliss 5, SENSCrucible 3. Ignoring the bit hides 1,654 cells, not 1,668.
    /// </summary>
    private static readonly uint[] HiddenByDataFlag =
    [
        0x00002D95, 0x0000665A, 0x000122EC, 0x000122EF, 0x000122F0, 0x000122F4, 0x000122F6, 0x000122F7, 0x000122FA,
        0x000122FD, 0x000370FD, 0x0003E052, 0x000CA058, 0x000CA059
    ];

    /// <summary>
    ///     Cells drawn only through the type 10 group LoadTempDataFromFile reads before their type 9 (SENSPalace 4,
    ///     SETheFringe 2). Never reading type 10, as Fallout 3 to Skyrim do, hides 1,674 cells.
    /// </summary>
    private static readonly uint[] DrawnThroughTypeTenGroups =
        [0x00012F5D, 0x00012F5E, 0x00012F60, 0x00019A53, 0x00041BCD, 0x0006FE92];

    /// <summary>
    ///     The 12 block CELLs without XCLC: the engine loads each as its world's (0, 0) cell, as BMT places it.
    /// </summary>
    private static readonly uint[] XclcLessCells =
    [
        0x00005690, 0x0002C115, 0x0002C11E, 0x0002C123, 0x0002C134, 0x0002C137, 0x0002C13B, 0x0002C143, 0x0002C14B,
        0x0002C15C, 0x0004A287, 0x0004A2BD
    ];

    /// <summary>The three Kvatch cells at (-345, -3), where Tamriel holds no LAND.</summary>
    private static readonly uint[] CellsWithoutRootLand = [0x00071F7F, 0x0008FF69, 0x00097CE4];

    [Fact]
    public async Task WnamChildCellsAreHiddenWholeWhereTheEngineCullsThem()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.Masters.Oblivion();
        Assert.SkipWhen(path is null, "Installed Oblivion.esm is unavailable");
        var result = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        var worlds = result.Records.Worldspaces;
        var worldIds = worlds.Select(static world => world.FormId).ToHashSet();
        var children = worlds
            .Where(world => world.ParentWorldspaceFormId is { } parent && worldIds.Contains(parent))
            .OrderBy(static world => world.FormId)
            .ToList();
        var cells = children.SelectMany(static world => world.Cells).Where(IsGridCell).ToList();

        // 1. Per world and in total: 1,668 of the 2,001 hidden whole, 333 drawn (near miss: no cull, 0 hidden). Every
        //    mask is all four or none (Oblivion has no per-quadrant hide data), and no cell outside the 30 hides any
        //    (near miss: the empty-list rule without the remap gate, which hides 18,830 more of the other 54 worlds).
        Assert.Equal(Children, children.Select(Measure).ToArray());
        Assert.Equal((2_001, 1_668, 333), (cells.Count, cells.Count(IsHiddenWhole), cells.Count(IsDrawn)));
        Assert.DoesNotContain(result.Records.Cells,
            static cell => cell.HiddenLandQuadrants is not (0 or LandQuadrants.All));
        var childIds = children.Select(static world => world.FormId).ToHashSet();
        var outsideChildren = worlds.Where(world => !childIds.Contains(world.FormId))
            .SelectMany(static world => world.Cells);
        Assert.DoesNotContain(outsideChildren, static cell => cell.HiddenLandQuadrants != 0);
        Assert.DoesNotContain(result.Records.Cells, static cell => !IsGridCell(cell) && cell.HiddenLandQuadrants != 0);

        // 2. CELL DATA 0x08: exactly these 14 child cells carry it; each holds references of its own and is hidden.
        var flagged = cells.Where(static cell => (cell.Flags & 0x08) != 0).OrderBy(static cell => cell.FormId).ToList();
        Assert.Equal(HiddenByDataFlag, flagged.Select(static cell => cell.FormId).ToArray());
        foreach (var cell in flagged)
        {
            Assert.Equal(LandQuadrants.All, cell.HiddenLandQuadrants);
            Assert.Contains(cell.PlacedObjects,
                reference => reference.OriginCellFormId is null || reference.OriginCellFormId == cell.FormId);
        }

        // 3. Drawn through a type 10 group.
        foreach (var formId in DrawnThroughTypeTenGroups)
        {
            Assert.Equal(0, Single(cells, formId).HiddenLandQuadrants);
        }

        // 4. ICTalosPlazaDistrict (6, 15) holds no reference loaded under a non-persistent cell, and exactly one of its
        //    world's persistent references keys to it by round half to even: its NPC's ACHR, which keeps it drawn (near
        //    miss: own children only, which hides 1,669). Where BMT's redistribution put that reference does not
        //    matter: the cull keys it by its position.
        var talosPlaza = Assert.Single(children, static world => world.FormId == TalosPlazaWorld);
        var persistentCells = talosPlaza.Cells.Where(static cell => cell.IsPersistentCell)
            .Select(static cell => cell.FormId).ToHashSet();
        var drawnByPersistentReference = Single(cells, TalosPlazaCellDrawnByPersistentReference);
        Assert.Equal((6, 15, (byte)0), (drawnByPersistentReference.GridX.GetValueOrDefault(),
            drawnByPersistentReference.GridY.GetValueOrDefault(), drawnByPersistentReference.HiddenLandQuadrants));
        Assert.DoesNotContain(drawnByPersistentReference.PlacedObjects,
            reference => reference.OriginCellFormId is not { } origin || !persistentCells.Contains(origin));
        var keyed = talosPlaza.Cells
            .SelectMany(cell => cell.PlacedObjects.Where(reference => reference.OriginCellFormId is { } origin
                ? persistentCells.Contains(origin)
                : cell.IsPersistentCell))
            .Where(static reference => KeyOf(reference) == (6, 15))
            .ToList();
        Assert.Equal(TalosPlazaKeyedReference, Assert.Single(keyed).FormId);

        // 5. The 12 XCLC-less CELLs: each at (0, 0) and hidden whole.
        foreach (var formId in XclcLessCells)
        {
            var cell = Single(cells, formId);
            Assert.Equal((0, 0, LandQuadrants.All),
                (cell.GridX.GetValueOrDefault(-1), cell.GridY.GetValueOrDefault(-1), cell.HiddenLandQuadrants));
        }

        // 6. Kvatch's three cells at (-345, -3): hidden whole, and BMT holds no heights there.
        foreach (var formId in CellsWithoutRootLand)
        {
            var cell = Single(cells, formId);
            Assert.Equal((-345, -3, LandQuadrants.All),
                (cell.GridX.GetValueOrDefault(), cell.GridY.GetValueOrDefault(), cell.HiddenLandQuadrants));
            Assert.Null(cell.Heightmap);
        }

        // 7. The cull is a draw rule: the cells keep the heights the TES4 rule gives them, which the engine's collision
        //    stands on (near miss: dropping the heights with the land). By each heightmap's provenance stamp, hidden
        //    cells hold another cell's LAND 1,504, their own 161 and none 3; drawn cells another's 121 and their own
        //    212. These change on purpose when the child cells draw the root ancestor's LAND, as the engine does
        //    (owner call O-4 of the design).
        Assert.Equal((1_504, 161, 3), Provenance(cells.Where(IsHiddenWhole)));
        Assert.Equal((121, 212, 0), Provenance(cells.Where(IsDrawn)));
    }

    private static WorldCull Measure(WorldspaceRecord world)
    {
        var cells = world.Cells.Where(IsGridCell).ToList();
        return new WorldCull(world.FormId, cells.Count, cells.Count(IsHiddenWhole), cells.Count(IsDrawn));
    }

    /// <summary>(another cell's LAND, the cell's own, none) by the stamp on the heightmap each cell holds.</summary>
    private static (int Another, int Own, int None) Provenance(IEnumerable<CellRecord> cells)
    {
        var another = 0;
        var own = 0;
        var none = 0;
        foreach (var cell in cells)
        {
            if (cell.Heightmap is not { } heights)
            {
                none++;
            }
            else if (heights.SourceParentCellFormId == cell.FormId)
            {
                own++;
            }
            else
            {
                another++;
            }
        }

        return (another, own, none);
    }

    /// <summary>GetKeyForWorldCoord's grid: fistp (round half to even), then an arithmetic shift right by 12.</summary>
    private static (int, int) KeyOf(PlacedReference reference)
    {
        return ((int)MathF.Round(reference.X, MidpointRounding.ToEven) >> 12,
            (int)MathF.Round(reference.Y, MidpointRounding.ToEven) >> 12);
    }

    private static CellRecord Single(List<CellRecord> cells, uint formId)
    {
        return Assert.Single(cells, cell => cell.FormId == formId);
    }

    private static bool IsGridCell(CellRecord cell)
    {
        return !cell.IsInterior && !cell.IsPersistentCell && cell.GridX.HasValue && cell.GridY.HasValue;
    }

    private static bool IsHiddenWhole(CellRecord cell)
    {
        return cell.HiddenLandQuadrants == LandQuadrants.All;
    }

    private static bool IsDrawn(CellRecord cell)
    {
        return cell.HiddenLandQuadrants == 0;
    }

    private sealed record WorldCull(uint World, int Cells, int AllHidden, int Drawn);
}
