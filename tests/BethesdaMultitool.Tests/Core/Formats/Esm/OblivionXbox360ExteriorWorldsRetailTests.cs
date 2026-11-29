using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Inspection;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm;

/// <summary>
///     Bucket-B pins for OB-X360-TOFT: the Oblivion Xbox 360 master's exterior cells read their worlds through the
///     empty TOFT records that point at the moved top-level blocks (OblivionConsoleWorldRegions). Every expected value
///     was measured outside BMT by read-only scripts over the two masters
///     (TestOutput/matrix-plan-20261116/OB-X360-TOFT: measure/linkage.txt for the per-world counts and the agreement
///     with Steam, measure/cell-fields.txt for the grids, tools/regions-mirror.txt for a mirror of the package's rule,
///     its 57 regions and LAND 0x00006E8B's heights). The console master is the 2006-2-13 build's data\Oblivion.esm
///     (SHA-256 ecaa3ad3...), the Steam master the 2022-6-18 build's (a26e21ea...); each fact runs only on the files
///     the lane measured: another file is skipped, not failed. Before the change no exterior cell of the console master
///     had a world (0 of 28,570).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionXbox360ExteriorWorldsRetailTests
{
    private const string SteamMasterSha256 = "a26e21ea8c3041f8737ffb3a266129dedb7f8a88590625ecfecd5eb7f66b4a70";
    private const string Xbox360MasterSha256 = "ecaa3ad3dce778936a4d1ecfd21c5707c9ad189d1dce4e5eca6ab65ff8d46221";
    private const uint Tamriel = 0x0000003C;

    // measure/linkage.txt (and tools/regions-mirror.txt): each console world's exterior CELL and LAND by the pointer,
    // both equal to the Steam master's counts for the same world.
    private static readonly Dictionary<uint, (int Cells, int Lands)> ConsoleWorlds = new()
    {
        [0x0000003C] = (14686, 14686), // Tamriel
        [0x00023ECF] = (2618, 2616), // TestGragtown
        [0x0004A99F] = (1908, 1908), // OblivionRD003
        [0x0002C4F8] = (1763, 1763), // MS13CheydinhalOblivionWorld
        [0x0003CA6F] = (704, 704), // DAPeryiteRealm
        [0x00099C14] = (576, 576), // DABoethiaRealm
        [0x00045F94] = (495, 495), // MQ14OblivionWorld
        [0x0003F551] = (483, 483), // OblivionRD002
        [0x00054A08] = (441, 441), // MQ10BrumaOblivionGate
        [0x0002C5E4] = (441, 441), // OblivionRD004
        [0x0004FAED] = (420, 420), // OblivionRD005
        [0x00017C71] = (417, 417), // CamoranParadise
        [0x000852F9] = (371, 149), // PalePassWorld
        [0x00000858] = (360, 357), // Toddland
        [0x00091268] = (300, 3), // TGTempleOfTheEmperorZero
        [0x00099C15] = (169, 169), // OblivionRD007
        [0x0001BB37] = (169, 152), // MS14World
        [0x0002C10A] = (100, 91), // ICTalosPlazaDistrict
        [0x00025B2B] = (100, 80), // MS37World
        [0x0001D0BC] = (99, 99), // OblivionMQKvatch
        [0x0005222A] = (90, 90), // OblivionRD006
        [0x000AAAAA] = (88, 30), // TestMatt
        [0x00097CDA] = (85, 67), // E3Kvatch
        [0x0003E50A] = (81, 81), // OblivionRD001
        [0x0001C319] = (80, 47), // BravilWorld
        [0x0002C109] = (72, 66), // ICArboretumDistrict
        [0x00032AFE] = (72, 21), // KvatchPlaza
        [0x0002C10B] = (68, 51), // ICElvenGardensDistrict
        [0x0001C31B] = (67, 38), // LeyawiinWorld
        [0x0002525F] = (65, 57), // TestWorld
        [0x00071F7C] = (65, 24), // KvatchEntrance
        [0x0001C31C] = (64, 19), // CheydinhalWorld
        [0x0002C107] = (60, 43), // ICTheArcaneUniversity
        [0x0004A251] = (60, 55), // ICTempleDistrictMQ16
        [0x0002C10C] = (59, 53), // ICTempleDistrict
        [0x0005CF61] = (59, 18), // KvatchEast
        [0x0002C10F] = (58, 47), // ICImperialPalace
        [0x0002C108] = (57, 48), // ICMarketDistrict
        [0x0001C31A] = (57, 22), // AnvilWorld
        [0x0003633E] = (57, 21), // ChorrolWorld
        [0x0001C318] = (56, 13), // BrumaWorld
        [0x0001C31D] = (56, 21), // SkingradWorld
        [0x0004A250] = (53, 53), // ICImperialPalaceMQ16
        [0x0002C10D] = (52, 40), // ICArenaDistrict
        [0x00038D48] = (52, 16), // AnvilCastleCourtyardWorld
        [0x000988A3] = (51, 25), // ArkvedsTowerWorld
        [0x0000145B] = (44, 44), // MQ15TestWorld3
        [0x0002C10E] = (42, 38), // ICImperialPrisonDistrict
        [0x00000879] = (42, 0), // ToddTestLand2
        [0x00025E52] = (40, 33), // TestFortRuinsExtWarehouse
        [0x0000CD21] = (25, 25), // TestHopeTrees
        [0x0000CC48] = (24, 22), // TestTree
        [0x000704CD] = (22, 19), // DreamWorld
        [0x000164F6] = (9, 9), // BloatedFloatAtSea
        [0x00085680] = (8, 6), // DreamWorld02
        [0x0018AE30] = (6, 0), // TestAlanBears
        [0x0000568F] = (4, 4) // EmptyWorld
    };

    private static readonly HashSet<string> VerifiedPaths = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    ///     Every exterior cell the console master stores (28,570, each in a moved block) carries the world, grid and
    ///     assignment source of the Steam CELL with its FormID (linkage.txt: 28,570 agree, 0 disagree; the grids and
    ///     DATA flags are equal on all 28,570, cell-fields.txt), the 30 cells without XCLC included, which take (0, 0)
    ///     only once their world is known; the 53 persistent cells keep theirs. All 27,316 LAND take the world of
    ///     their Steam twin (tools/regions-mirror.txt). PlacementQuery.ReadCells, the placements browser's reading,
    ///     gives each cell the same world. Near miss: before the change no exterior cell or LAND had a world.
    /// </summary>
    [Fact]
    public async Task ExteriorCellsTakeTheWorldAndGridOfTheirSteamTwins()
    {
        var ct = TestContext.Current.CancellationToken;
        var console = await LoadConsoleAsync(ct);
        var steam = await LoadSteamAsync(ct);

        var consoleCells = ExteriorCells(console);
        Assert.Equal(28570, consoleCells.Count);
        var steamCells = ExteriorCells(steam).ToDictionary(cell => cell.FormId);
        var disagree = consoleCells.Where(cell => !steamCells.TryGetValue(cell.FormId, out var twin) ||
                                                  Placement(cell) != Placement(twin))
            .Select(cell => $"0x{cell.FormId:X8} {Placement(cell)}").ToList();
        Assert.True(disagree.Count == 0,
            $"{disagree.Count} console cells differ from Steam: {string.Join("; ", disagree.Take(10))}");
        Assert.All(consoleCells, cell => Assert.NotNull(cell.WorldspaceFormId));
        var steamLands = steam.RawResult.EsmRecords!.LandToWorldspaceMap;
        Assert.Equal(27316, console.RawResult.EsmRecords!.LandToWorldspaceMap.Count(pair =>
            steamLands.TryGetValue(pair.Key, out var world) && world == pair.Value));

        var offsets = CellOffsets(console);
        var persistent = PlacementQuery.CollectCells(console.Records)
            .Where(cell => cell.IsPersistentCell && offsets.Contains(cell.Offset)).ToList();
        Assert.Equal(53, persistent.Count);
        Assert.All(persistent, cell => Assert.NotNull(cell.WorldspaceFormId));

        var read = PlacementQuery.ReadCells(console).ToDictionary(cell => (cell.FormId, cell.Offset));
        Assert.All(consoleCells, cell =>
            Assert.Equal(cell.WorldspaceFormId, read[(cell.FormId, cell.Offset)].WorldspaceFormId));
    }

    /// <summary>
    ///     Each of the 57 console worlds holds exactly its measured exterior CELL and LAND counts (linkage.txt, equal
    ///     to Steam's for the same world; 28,570 CELL and 27,316 LAND in all), the LAND by the scan's LAND-to-world
    ///     map. Near miss: every block to the first world (Tamriel) would give Tamriel 28,570 cells.
    /// </summary>
    [Fact]
    public async Task EachConsoleWorldHoldsItsMeasuredCellsAndLand()
    {
        var ct = TestContext.Current.CancellationToken;
        var console = await LoadConsoleAsync(ct);
        var scan = console.RawResult.EsmRecords!;

        var cells = ExteriorCells(console).GroupBy(cell => cell.WorldspaceFormId ?? 0)
            .ToDictionary(group => group.Key, group => group.Count());
        var lands = scan.LandToWorldspaceMap.Values.GroupBy(world => world)
            .ToDictionary(group => group.Key, group => group.Count());

        Assert.Equal(ConsoleWorlds.Keys.Order(), cells.Keys.Order());
        Assert.Equal(27316, scan.LandToWorldspaceMap.Count);
        foreach (var (world, (cellCount, landCount)) in ConsoleWorlds)
        {
            Assert.True(cells[world] == cellCount, $"World 0x{world:X8}: {cells[world]} cells, not {cellCount}.");
            Assert.True(lands.GetValueOrDefault(world) == landCount,
                $"World 0x{world:X8}: {lands.GetValueOrDefault(world)} LAND, not {landCount}.");
        }

        Assert.All(lands.Keys, world => Assert.Contains(world, ConsoleWorlds.Keys));
    }

    /// <summary>
    ///     Tamriel's grid index, the one the World viewer and the 2D map read
    ///     (WorldRenderCache.BuildExteriorCellIndex), holds the same 14,686 grids on the console as on Steam, with the
    ///     same heights at every grid. The one LAND that differs, 0x00006E8B at (21, -9), differs in BTXT, ATXT and the
    ///     three VHGT padding bytes only: its offset and its 1,089 deltas are Steam's (tools/regions-mirror.txt). Near
    ///     miss: before the change the console index held no Tamriel grid at all.
    /// </summary>
    [Fact]
    public async Task TamrielsGridIndexAndHeightsAreSteams()
    {
        var ct = TestContext.Current.CancellationToken;
        var console = await LoadConsoleAsync(ct);
        var steam = await LoadSteamAsync(ct);

        var consoleIndex = WorldRenderCache.BuildExteriorCellIndex(
            [Assert.Single(console.Records.Worldspaces, world => world.FormId == Tamriel)]);
        var steamIndex = WorldRenderCache.BuildExteriorCellIndex(
            [Assert.Single(steam.Records.Worldspaces, world => world.FormId == Tamriel)]);

        Assert.Equal(14686, consoleIndex.Count);
        Assert.Equal(steamIndex.Keys.Order(), consoleIndex.Keys.Order());
        var differing = consoleIndex.Where(pair => !SameHeights(pair.Value.Heightmap, steamIndex[pair.Key].Heightmap))
            .Select(pair => pair.Key).ToList();
        Assert.True(differing.Count == 0,
            $"{differing.Count} Tamriel grids differ in height: {string.Join("; ", differing.Take(10))}");
        Assert.NotNull(consoleIndex[(Tamriel, 21, -9)].Heightmap);
    }

    /// <summary>
    ///     The console scan holds 57 World Children regions, one for each console world (52 markers in a persistent
    ///     cell's children, 5 directly in a world's children: linkage.txt), and the Steam scan none; a placed reference
    ///     of a Tamriel cell (chosen through the Steam master and the console's own cell children) reads Tamriel and
    ///     its cell through PlacementQuery.Read. Near miss: before the change it read no world.
    /// </summary>
    [Fact]
    public async Task ConsoleScanHoldsOneRegionPerWorldAndPlacementsReadTheirWorld()
    {
        var ct = TestContext.Current.CancellationToken;
        var console = await LoadConsoleAsync(ct);
        var steam = await LoadSteamAsync(ct);
        var scan = console.RawResult.EsmRecords!;

        var regions = scan.ConsoleWorldRegions;
        Assert.Equal(57, regions.Count);
        Assert.All(regions, region => Assert.Equal(1, region.GroupType));
        Assert.Equal(ConsoleWorlds.Keys.Order(),
            regions.Select(region => BinaryPrimitives.ReadUInt32LittleEndian(region.Label)).Order());
        Assert.Empty(steam.RawResult.EsmRecords!.ConsoleWorldRegions);

        var tamrielCell = ExteriorCells(steam).Where(cell => cell.WorldspaceFormId == Tamriel)
            .OrderBy(cell => cell.FormId)
            .First(cell => scan.CellToRefrMap.TryGetValue(cell.FormId, out var references) && references.Count > 0)
            .FormId;
        var reference = scan.CellToRefrMap[tamrielCell][0];
        var rows = PlacementQuery.Read(console, reference, cancellationToken: ct);
        Assert.NotEmpty(rows);
        Assert.All(rows, row =>
        {
            Assert.Equal(Tamriel, row.WorldspaceFormId);
            Assert.Equal(tamrielCell, row.ParentCellFormId);
        });
    }

    // The exterior cells a master stores: parsed from a CELL record of the file, neither interior nor a world's
    // persistent cell.
    private static List<CellRecord> ExteriorCells(UnifiedAnalysisResult result)
    {
        var offsets = CellOffsets(result);
        return PlacementQuery.CollectCells(result.Records).Where(cell => offsets.Contains(cell.Offset) &&
            !cell.IsInterior && !cell.IsPersistentCell && !cell.IsVirtual && !cell.IsUnresolvedBucket).ToList();
    }

    private static HashSet<long> CellOffsets(UnifiedAnalysisResult result)
    {
        return result.RawResult.EsmRecords!.MainRecords.Where(record => record.RecordType == "CELL")
            .Select(record => record.Offset).ToHashSet();
    }

    private static (uint? World, int? X, int? Y, string? Source) Placement(CellRecord cell)
    {
        return (cell.WorldspaceFormId, cell.GridX, cell.GridY, cell.WorldspaceAssignmentSource);
    }

    private static bool SameHeights(LandHeightmap? console, LandHeightmap? steam)
    {
        if (console is null || steam is null)
        {
            return console is null && steam is null;
        }

        return console.HeightOffset.Equals(steam.HeightOffset) && console.Origin == steam.Origin &&
               console.HeightDeltas.AsSpan().SequenceEqual(steam.HeightDeltas);
    }

    private static Task<UnifiedAnalysisResult> LoadConsoleAsync(CancellationToken ct)
    {
        return LoadMeasuredAsync(RealAssetPaths.Consoles.OblivionX360Master(), Xbox360MasterSha256,
            "Oblivion.esm (Xbox 360)", ct);
    }

    private static Task<UnifiedAnalysisResult> LoadSteamAsync(CancellationToken ct)
    {
        return LoadMeasuredAsync(RealAssetPaths.Masters.Oblivion(), SteamMasterSha256, "Oblivion.esm", ct);
    }

    private static async Task<UnifiedAnalysisResult> LoadMeasuredAsync(string? path, string sha256, string what,
        CancellationToken ct)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage(what));
        if (!VerifiedPaths.Contains(path))
        {
            Assert.SkipUnless(await Sha256OfAsync(path, ct) == sha256,
                $"{path} is not the measured master (SHA-256 {sha256}).");
            VerifiedPaths.Add(path);
        }

        // Never disposed: RealAssetEsmCache owns the result. The two masters (525 MB) fit its budget together.
        var result = await RealAssetEsmCache.LoadAsync(path, ct);
        Assert.Equal(BethesdaGame.Oblivion, result.Records.Game);
        return result;
    }

    private static async Task<string> Sha256OfAsync(string path, CancellationToken ct)
    {
        await using var stream = new FileStream(path, new FileStreamOptions
        {
            Mode = FileMode.Open,
            Access = FileAccess.Read,
            Share = FileShare.Read,
            Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
            BufferSize = 1 << 20
        });
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, ct));
    }
}
