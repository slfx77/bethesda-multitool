using System.Buffers.Binary;
using System.IO.MemoryMappedFiles;
using System.Text;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Analysis.FileAnalysis;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Inspection;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm;

/// <summary>
///     OB-X360-TOFT: the Oblivion Xbox 360 master moved its exterior blocks out of their worlds to the top level and
///     left an empty TOFT record, whose FormID word is the moved content's file offset, where they were
///     (<see cref="OblivionConsoleWorldRegions" />; TestOutput/matrix-plan-20261116/OB-X360-TOFT/measure). A synthetic
///     little-endian plugin with 20-byte headers in the measured shape, in miniature: an interior cell and two worlds,
///     each with its marker, a topic group with its marker, a TOFT record with data and the empty end marker at the top
///     level, then the moved groups: world A's (the persistent cell's type-9 group and a block), the interior cell's
///     type-9 group, world B's block. Both blocks hold a cell at grid (1, 2), so only the pointer tells them apart.
///     Every fact has a near miss that must read differently, or as before.
/// </summary>
public sealed class OblivionConsoleWorldRegionsTests
{
    private const uint WorldA = 0x0000003C;
    private const uint WorldB = 0x00023ECF;
    private const uint PersistentCell = 0x00023777;
    private const uint CellA = 0x00006622;
    private const uint CellB = 0x00023F10;
    private const uint InteriorCell = 0x000149B0;
    private const uint LandA = 0x00006E8B;
    private const uint LandB = 0x00023F11;
    private const uint RefInA = 0x00010001;
    private const uint RefInPersistentCell = 0x00010002;
    private const uint PersistentRef = 0x00010003;
    private const uint RefInInterior = 0x00010004;
    private const uint Topic = 0x000000C8;
    private const uint Info = 0x0008587C;
    private const uint InfoInToftData = 0x00086761;
    private const uint BaseObject = 0x00000007;
    private const uint DataToftId = 0xFFFFFFFE;
    private const uint NestedToftId = 0xFFFFFFFD;
    private const uint EndMarkerId = 0xFFFFFFFF;
    private const uint GapRecord = 0x00000F01;

    /// <summary>
    ///     The file analyzer's route (EsmFileAnalyzer, as SemanticFileLoader runs it) gives each moved block the world
    ///     whose marker points at it: CA to A, CB to B, their LAND likewise; the persistent cell keeps its own group's
    ///     world and stays the only container; the placed references keep their cells. Near miss: the same file today
    ///     (no region) leaves CA, CB and both LAND without a world (<see cref="OffByTwentyPointsAtNoTopLevelGroup" />
    ///     reads that way).
    /// </summary>
    [Fact]
    public async Task FileAnalyzer_GivesEachMovedBlockTheWorldItsMarkerPointsFrom()
    {
        var ct = TestContext.Current.CancellationToken;
        var master = BuildConsole(Variant.Retail);
        using var directory = CliExeRunner.CreateTempDirectory();
        var path = Path.Combine(directory.Path, "Oblivion.esm");
        await File.WriteAllBytesAsync(path, master.Bytes, ct);

        var result = await EsmFileAnalyzer.AnalyzeAsync(path, cancellationToken: ct);

        var scan = result.EsmRecords;
        Assert.NotNull(scan);
        Assert.Equal(BethesdaGame.Oblivion, scan.Game);
        Assert.Equal([(CellA, WorldA), (PersistentCell, WorldA), (CellB, WorldB)], Sorted(scan.CellToWorldspaceMap));
        Assert.Equal([(LandA, WorldA), (LandB, WorldB)], Sorted(scan.LandToWorldspaceMap));
        Assert.Equal([(LandA, CellA), (LandB, CellB)], Sorted(scan.LandToCellMap));
        Assert.Equal([RefInA], scan.CellToRefrMap[CellA]);
        Assert.Equal([PersistentRef, RefInPersistentCell], scan.CellToRefrMap[PersistentCell]);
        Assert.Equal([RefInInterior], scan.CellToRefrMap[InteriorCell]);
        Assert.Equal(PersistentCell, Assert.Single(scan.PersistentCellContainerFormIds));
        (long, long, uint)[] expected =
        [
            (master.WorldA, master.Interior - master.WorldA, WorldA),
            (master.WorldB, master.Bytes.Length - master.WorldB, WorldB)
        ];
        Assert.Equal(expected, Regions(scan.ConsoleWorldRegions));
    }

    /// <summary>
    ///     The walker hands over every empty TOFT record outside TOFT data, in file order, and visits none of them:
    ///     the interior cell's, world A's and world B's markers, the topic's and the top-level end marker. Near misses:
    ///     the TOFT record with data and the empty TOFT record inside its data are not markers, while the INFO inside
    ///     that data is still visited.
    /// </summary>
    [Fact]
    public void Walker_HandsOverEveryEmptyToftOutsideToftData()
    {
        var master = BuildConsole(Variant.Retail);
        var markers = new List<ToftMarker>();
        var visited = new List<(string Signature, uint FormId)>();
        var walker = new EsmTes4RecordWalker(master.Bytes, PluginFormat.Oblivion, false);
        walker.Walk((_, _, header) => visited.Add((header.Signature, header.FormId)), null, markers, null,
            TestContext.Current.CancellationToken);

        Assert.Equal([(uint)master.Interior, (uint)master.WorldA, (uint)master.WorldB, (uint)master.TopLevelInfo,
            EndMarkerId], markers.Select(m => m.Target));
        Assert.All(markers, marker =>
        {
            Assert.Equal("TOFT"u8.ToArray(), master.Bytes.AsSpan((int)marker.Offset, 4).ToArray());
            Assert.Equal(0u, BinaryPrimitives.ReadUInt32LittleEndian(master.Bytes.AsSpan((int)marker.Offset + 4)));
            Assert.Equal(marker.Target,
                BinaryPrimitives.ReadUInt32LittleEndian(master.Bytes.AsSpan((int)marker.Offset + 12)));
        });
        Assert.Equal(master.TopLevelInfo - 20, markers[^1].Offset);
        Assert.DoesNotContain(markers, m => m.Target is DataToftId or NestedToftId);
        Assert.DoesNotContain(visited, v => v.Signature == "TOFT");
        Assert.Contains(("INFO", InfoInToftData), visited);
        Assert.Equal(2, visited.Count(v => v == ("INFO", Info)));
    }

    /// <summary>
    ///     Near miss, a pointer 20 bytes off (world A's into its persistent cell's type-9 group, to a record; world
    ///     B's to its block's nested type-5 header): neither is a top-level group, so there is no region and both
    ///     blocks read as today, without a world; the persistent cell keeps its own group's world.
    /// </summary>
    [Fact]
    public void OffByTwentyPointsAtNoTopLevelGroup()
    {
        var maps = Maps(BuildConsole(Variant.OffByTwenty), out var regions);

        Assert.Empty(regions);
        Assert.Equal([(PersistentCell, WorldA)], Sorted(maps.CellToWorldspace));
        Assert.Empty(maps.LandToWorldspace);
        Assert.Equal([(LandA, CellA), (LandB, CellB)], Sorted(maps.LandToCell));
    }

    /// <summary>
    ///     A top-level record inside world A's moved run (a gap between its persistent children and its block) refuses
    ///     world A's region alone: CA and LA keep no world, world B's region and the persistent cell are unchanged.
    ///     Near miss: a rule that checked each group's type but not that the run is contiguous would still give CA
    ///     and LA to world A (the retail master has no gap: 57 of 57 regions contiguous).
    /// </summary>
    [Fact]
    public void AGapInAMovedRunRefusesThatWorldAlone()
    {
        var master = BuildConsole(Variant.GapInRunA);
        var maps = Maps(master, out var regions);

        (long, long, uint)[] expected = [(master.WorldB, master.Bytes.Length - master.WorldB, WorldB)];
        Assert.Equal(expected, Regions(regions));
        Assert.Equal([(PersistentCell, WorldA), (CellB, WorldB)], Sorted(maps.CellToWorldspace));
        Assert.Equal([(LandB, WorldB)], Sorted(maps.LandToWorldspace));
    }

    /// <summary>
    ///     Near miss, the two worlds' targets swapped: the pointer decides, not file order (the previous and the next
    ///     marker's world each scored 0 of the 28,570 retail cells), so CA reads B and CB reads A.
    /// </summary>
    [Fact]
    public void SwappedTargetsSwapTheWorlds()
    {
        var master = BuildConsole(Variant.Swapped);
        var maps = Maps(master, out var regions);

        (long, long, uint)[] expected =
        [
            (master.WorldA, master.Interior - master.WorldA, WorldB),
            (master.WorldB, master.Bytes.Length - master.WorldB, WorldA)
        ];
        Assert.Equal(expected, Regions(regions));
        Assert.Equal([(CellA, WorldB), (PersistentCell, WorldA), (CellB, WorldA)], Sorted(maps.CellToWorldspace));
        Assert.Equal([(LandA, WorldB), (LandB, WorldA)], Sorted(maps.LandToWorldspace));
    }

    /// <summary>
    ///     Every boundary ends the region before it, the interior cell's too (1,571 of the retail markers): world A's
    ///     region stops at the interior cell's moved type-9 group. Near miss: without that marker world A's region runs
    ///     on over the interior group up to world B's target. The topic marker points at an INFO, never at a group:
    ///     without it the regions are the same, and the INFO keeps its topic link (its base half in the topic group).
    /// </summary>
    [Fact]
    public void EveryBoundaryEndsARegionAndATopicMarkerIsNone()
    {
        var master = BuildConsole(Variant.Retail);
        var (markers, groups) = Walk(master);
        var regions = Regions(OblivionConsoleWorldRegions.Build(markers, groups, BethesdaGame.Oblivion));

        (long, long, uint)[] expected =
        [
            (master.WorldA, master.Interior - master.WorldA, WorldA),
            (master.WorldB, master.Bytes.Length - master.WorldB, WorldB)
        ];
        (long, long, uint)[] overTheInteriorGroup =
        [
            (master.WorldA, master.WorldB - master.WorldA, WorldA),
            (master.WorldB, master.Bytes.Length - master.WorldB, WorldB)
        ];
        Assert.Equal(expected, regions);
        var withoutInterior = markers.Where(m => m.Target != master.Interior).ToList();
        Assert.Equal(overTheInteriorGroup,
            Regions(OblivionConsoleWorldRegions.Build(withoutInterior, groups, BethesdaGame.Oblivion)));
        var withoutTopic = markers.Where(m => m.Target != master.TopLevelInfo).ToList();
        Assert.Equal(regions, Regions(OblivionConsoleWorldRegions.Build(withoutTopic, groups, BethesdaGame.Oblivion)));

        var maps = Maps(master, out _);
        Assert.Equal(Topic, Assert.Single(maps.TopicToInfo.Keys));
        Assert.Equal([Info], maps.TopicToInfo[Topic]);
    }

    /// <summary>
    ///     Near miss, New Vegas's shape: world B's marker points at a top-level World Children group (type 1)
    ///     labelled B. That region is refused; the group's own label links CB as today, and world A's region stands.
    /// </summary>
    [Fact]
    public void ARegionHoldingAWorldChildrenGroupIsNoRegion()
    {
        var master = BuildConsole(Variant.NewVegasShape);
        var maps = Maps(master, out var regions);

        Assert.Equal([(master.WorldA, master.Interior - master.WorldA, WorldA)], Regions(regions));
        Assert.Equal([(CellA, WorldA), (PersistentCell, WorldA), (CellB, WorldB)], Sorted(maps.CellToWorldspace));
        Assert.Equal([(LandA, WorldA), (LandB, WorldB)], Sorted(maps.LandToWorldspace));
    }

    /// <summary>
    ///     Near miss, a top-level type-0 group after world B's block: the last region runs to the end of the last
    ///     top-level group, so it holds the type-0 group and is refused; CB and its LAND read as today, and world A's
    ///     region stands.
    /// </summary>
    [Fact]
    public void ARegionHoldingATopGroupIsNoRegion()
    {
        var master = BuildConsole(Variant.TrailingTopGroup);
        var maps = Maps(master, out var regions);

        Assert.Equal([(master.WorldA, master.Interior - master.WorldA, WorldA)], Regions(regions));
        Assert.Equal([(CellA, WorldA), (PersistentCell, WorldA)], Sorted(maps.CellToWorldspace));
        Assert.Equal([(LandA, WorldA)], Sorted(maps.LandToWorldspace));
    }

    /// <summary>
    ///     The rule is Oblivion's alone: on the same markers and groups every other game value (New Vegas, Fallout 3
    ///     and Skyrim among them, whose console masters move whole type-1 groups) builds no region.
    /// </summary>
    [Fact]
    public void OnlyOblivionBuildsRegions()
    {
        var (markers, groups) = Walk(BuildConsole(Variant.Retail));

        foreach (var game in Enum.GetValues<BethesdaGame>())
        {
            Assert.Equal(game == BethesdaGame.Oblivion ? 2 : 0,
                OblivionConsoleWorldRegions.Build(markers, groups, game).Count);
        }
    }

    /// <summary>
    ///     The PC control: the same records in Steam's shape (each block inside its world's World Children group, no
    ///     TOFT record) give no region and the same maps the console now reads: the console reads as Steam.
    /// </summary>
    [Fact]
    public void SteamShapeHasNoRegionAndTheSameMaps()
    {
        var steam = Maps(BuildSteam(), out var steamRegions);
        var console = Maps(BuildConsole(Variant.Retail), out _);

        Assert.Empty(steamRegions);
        Assert.Equal([(CellA, WorldA), (PersistentCell, WorldA), (CellB, WorldB)], Sorted(steam.CellToWorldspace));
        Assert.Equal(Sorted(steam.CellToWorldspace), Sorted(console.CellToWorldspace));
        Assert.Equal(Sorted(steam.LandToWorldspace), Sorted(console.LandToWorldspace));
        Assert.Equal(Sorted(steam.LandToCell), Sorted(console.LandToCell));
    }

    /// <summary>
    ///     The placements browser, <c>show</c> and <c>esm cell</c> read a cell's world again from the scan
    ///     (PlacementQuery.ReadCells): CA reads A, CB reads B, the persistent cell A, the interior cell none. Near
    ///     miss: the same scan without its regions (today's reading) gives CA and CB no world.
    /// </summary>
    [Fact]
    public void PlacementCellsReadTheRegionsWorld()
    {
        var scan = EsmDescriptorScanner.Scan(BuildConsole(Variant.Retail).Bytes,
            cancellationToken: TestContext.Current.CancellationToken).ScanResult;
        var records = new RecordCollection { Game = BethesdaGame.Oblivion };
        records.Cells.AddRange(scan.MainRecords.Where(r => r.RecordType == "CELL")
            .Select(r => new CellRecord { FormId = r.FormId, Offset = r.Offset }));

        (uint, uint?)[] linked = [(InteriorCell, null), (PersistentCell, WorldA), (CellA, WorldA), (CellB, WorldB)];
        (uint, uint?)[] today = [(InteriorCell, null), (PersistentCell, WorldA), (CellA, null), (CellB, null)];
        Assert.Equal(linked, PlacementQuery.ReadCells(records, scan).Select(c => (c.FormId, c.WorldspaceFormId)));
        Assert.Equal(today, PlacementQuery.ReadCells(records, scan with { ConsoleWorldRegions = [] })
            .Select(c => (c.FormId, c.WorldspaceFormId)));
    }

    /// <summary>
    ///     A placement's world from its offset alone (PlacementQuery.Read with no parsed cell to borrow from): the
    ///     block's reference reads A, so does the persistent cell's moved reference, while the interior cell's moved
    ///     reference, between the two regions, reads none. Near miss: without the regions both moved references of
    ///     world A read none.
    /// </summary>
    [Fact]
    public void PlacementsReadTheRegionsWorld()
    {
        var bytes = BuildConsole(Variant.Retail).Bytes;
        var descriptor = EsmDescriptorScanner.Scan(bytes, cancellationToken: TestContext.Current.CancellationToken);
        using var mapping = MemoryMappedFile.CreateNew(null, bytes.Length);
        using var accessor = mapping.CreateViewAccessor(0, bytes.Length);
        accessor.WriteArray(0, bytes, 0, bytes.Length);

        (uint, uint?, uint?)[] linked =
        [
            (PersistentRef, PersistentCell, WorldA), (RefInPersistentCell, PersistentCell, WorldA),
            (RefInA, CellA, WorldA), (RefInInterior, InteriorCell, null)
        ];
        (uint, uint?, uint?)[] today =
        [
            (PersistentRef, PersistentCell, WorldA), (RefInPersistentCell, PersistentCell, null),
            (RefInA, CellA, null), (RefInInterior, InteriorCell, null)
        ];
        Assert.Equal(linked, Placements(descriptor.ScanResult));
        Assert.Equal(today, Placements(descriptor.ScanResult with { ConsoleWorldRegions = [] }));

        (uint, uint?, uint?)[] Placements(EsmRecordScanResult scan)
        {
            var raw = new AnalysisResult
            {
                FilePath = "Oblivion.esm",
                FileSize = bytes.Length,
                EsmRecords = scan,
                FormIdMap = descriptor.FormIdMap
            };
            var source = new PlacementQuerySource("Oblivion.esm", AnalysisFileType.EsmFile,
                new RecordCollection { Game = BethesdaGame.Oblivion }, FormIdResolver.Empty, raw, accessor);
            return PlacementQuery.Read(source, cancellationToken: TestContext.Current.CancellationToken)
                .Select(row => (row.FormId, row.ParentCellFormId, row.WorldspaceFormId)).ToArray();
        }
    }

    private enum Variant
    {
        Retail,
        OffByTwenty,
        Swapped,
        NewVegasShape,
        TrailingTopGroup,
        GapInRunA
    }

    /// <summary>The synthetic console master and the offsets its markers point at.</summary>
    private sealed record ConsoleMaster(byte[] Bytes, long WorldA, long Interior, long WorldB, long TopLevelInfo);

    private sealed record AllMaps(
        Dictionary<uint, uint> CellToWorldspace,
        Dictionary<uint, uint> LandToWorldspace,
        Dictionary<uint, List<uint>> TopicToInfo,
        Dictionary<uint, uint> LandToCell);

    private static AllMaps Maps(byte[] bytes, out IReadOnlyList<GrupHeaderInfo> regions)
    {
        var scan = EsmDescriptorScanner.Scan(bytes, cancellationToken: TestContext.Current.CancellationToken);
        regions = scan.ScanResult.ConsoleWorldRegions;
        var (cellToWorldspace, landToWorldspace, _, topicToInfo, landToCell, _) = EsmFileAnalyzer.BuildAllMaps(
            scan.ScanResult.MainRecords, scan.GrupHeaders, regions, TestContext.Current.CancellationToken);
        return new AllMaps(cellToWorldspace, landToWorldspace, topicToInfo, landToCell);
    }

    private static AllMaps Maps(ConsoleMaster master, out IReadOnlyList<GrupHeaderInfo> regions)
    {
        return Maps(master.Bytes, out regions);
    }

    private static (List<ToftMarker> Markers, List<GrupHeaderInfo> Groups) Walk(ConsoleMaster master)
    {
        var markers = new List<ToftMarker>();
        var groups = new List<GrupHeaderInfo>();
        var walker = new EsmTes4RecordWalker(master.Bytes, PluginFormat.Oblivion, false);
        walker.Walk((_, _, _) => { }, groups, markers, null, TestContext.Current.CancellationToken);
        return (markers, groups);
    }

    private static (uint Key, uint Value)[] Sorted(Dictionary<uint, uint> map)
    {
        return map.OrderBy(pair => pair.Key).Select(pair => (pair.Key, pair.Value)).ToArray();
    }

    private static (long Offset, long Size, uint World)[] Regions(IReadOnlyList<GrupHeaderInfo> regions)
    {
        Assert.All(regions, region => Assert.Equal(1, region.GroupType));
        return regions.Select(region => (region.Offset, (long)region.GroupSize,
            BinaryPrimitives.ReadUInt32LittleEndian(region.Label))).ToArray();
    }

    /// <summary>
    ///     TES4, then the CELL, WRLD and DIAL groups (each marker where its content was), the TOFT record with data,
    ///     the empty end marker and the top-level INFO response half, then the moved top-level groups.
    /// </summary>
    private static ConsoleMaster BuildConsole(Variant variant)
    {
        var persistentChildren = Group(9, PersistentCell, Reference(RefInPersistentCell));
        var blockA = Block(CellA, LandA, Reference(RefInA));
        var interiorChildren = Group(9, InteriorCell, Reference(RefInInterior));
        var blockB = Block(CellB, LandB);
        if (variant == Variant.NewVegasShape)
        {
            blockB = Group(1, WorldB, blockB);
        }

        byte[] trailing = variant == Variant.TrailingTopGroup ? TopGroup("GMST") : [];
        // A top-level response half like TopLevelInfo's, of its own FormID, so the gap adds no duplicate key.
        byte[] gap = variant == Variant.GapInRunA ? Record("INFO", GapRecord, ("NAM1", Text("Gap"))) : [];
        long headLength = Head(0, 0, 0, 0).Length;
        var worldA = headLength;
        var interior = worldA + persistentChildren.Length + gap.Length + blockA.Length;
        var worldB = interior + interiorChildren.Length;
        var topLevelInfo = headLength - TopLevelInfo().Length;
        var (targetA, targetB) = variant switch
        {
            Variant.OffByTwenty => (worldA + 20, worldB + 20),
            Variant.Swapped => (worldB, worldA),
            _ => (worldA, worldB)
        };
        byte[] bytes =
        [
            .. Head(interior, targetA, targetB, topLevelInfo), .. persistentChildren, .. gap, .. blockA,
            .. interiorChildren, .. blockB, .. trailing
        ];
        return new ConsoleMaster(bytes, worldA, interior, worldB, topLevelInfo);
    }

    private static byte[] Head(long interior, long worldA, long worldB, long topic)
    {
        return
        [
            .. Tes4(),
            .. TopGroup("CELL", Group(2, 0, Group(3, 0, Cell(InteriorCell, 1, null),
                Group(6, InteriorCell, Toft((uint)interior))))),
            .. TopGroup("WRLD",
                Named("WRLD", WorldA, "WorldA"),
                Group(1, WorldA, Cell(PersistentCell, 2, null),
                    Group(6, PersistentCell, Group(8, PersistentCell, Reference(PersistentRef)), Toft((uint)worldA))),
                Named("WRLD", WorldB, "WorldB"),
                Group(1, WorldB, Toft((uint)worldB))),
            .. TopGroup("DIAL", Named("DIAL", Topic, "Topic"),
                Group(7, Topic, Record("INFO", Info, ("DATA", new byte[3])), Toft((uint)topic))),
            .. Toft(DataToftId, Record("INFO", InfoInToftData, ("NAM1", Text("Moved"))), Toft(NestedToftId)),
            .. Toft(EndMarkerId),
            .. TopLevelInfo()
        ];
    }

    /// <summary>
    ///     The same records in Steam's shape: each block inside its world's World Children group, no TOFT record.
    /// </summary>
    private static byte[] BuildSteam()
    {
        return
        [
            .. Tes4(),
            .. TopGroup("CELL", Group(2, 0, Group(3, 0, Cell(InteriorCell, 1, null),
                Group(6, InteriorCell, Group(9, InteriorCell, Reference(RefInInterior)))))),
            .. TopGroup("WRLD",
                Named("WRLD", WorldA, "WorldA"),
                Group(1, WorldA, Cell(PersistentCell, 2, null),
                    Group(6, PersistentCell, Group(8, PersistentCell, Reference(PersistentRef)),
                        Group(9, PersistentCell, Reference(RefInPersistentCell))),
                    Block(CellA, LandA, Reference(RefInA))),
                Named("WRLD", WorldB, "WorldB"),
                Group(1, WorldB, Block(CellB, LandB))),
            .. TopGroup("DIAL", Named("DIAL", Topic, "Topic"),
                Group(7, Topic, Record("INFO", Info, ("DATA", new byte[3]), ("NAM1", Text("Line")))))
        ];
    }

    private static byte[] TopLevelInfo()
    {
        return Record("INFO", Info, ("NAM1", Text("Line")));
    }

    private static byte[] Block(uint cell, uint land, params byte[][] references)
    {
        return Group(4, 0, Group(5, 0, Cell(cell, 0, (1, 2)),
            Group(6, cell, Group(9, cell, [Record("LAND", land, ("DATA", new byte[4])), .. references]))));
    }

    private static byte[] Cell(uint formId, byte flags, (int X, int Y)? grid)
    {
        if (grid is not { } xy)
        {
            return Record("CELL", formId, ("DATA", new[] { flags }));
        }

        var xclc = new byte[8];
        BinaryPrimitives.WriteInt32LittleEndian(xclc, xy.X);
        BinaryPrimitives.WriteInt32LittleEndian(xclc.AsSpan(4), xy.Y);
        return Record("CELL", formId, ("DATA", new[] { flags }), ("XCLC", xclc));
    }

    private static byte[] Reference(uint formId)
    {
        var name = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(name, BaseObject);
        return Record("REFR", formId, ("NAME", name), ("DATA", new byte[24]));
    }

    private static byte[] Named(string signature, uint formId, string editorId)
    {
        return Record(signature, formId, ("EDID", Text(editorId)));
    }

    private static byte[] Tes4()
    {
        var hedr = new byte[12];
        BinaryPrimitives.WriteSingleLittleEndian(hedr, 1.0f);
        return Record("TES4", 0, ("HEDR", hedr));
    }

    /// <summary>
    ///     A record with Oblivion's 20-byte header: the builder's 24-byte record without its version trailer.
    /// </summary>
    private static byte[] Record(string signature, uint formId, params (string, byte[])[] fields)
    {
        var record = EsmTestFileBuilder.BuildRecord(signature, formId, 0, fields);
        return [.. record.AsSpan(0, 20), .. record.AsSpan(24)];
    }

    private static byte[] Toft(uint formId, params byte[][] data)
    {
        byte[] content = [.. data.SelectMany(part => part)];
        var record = new byte[20 + content.Length];
        "TOFT"u8.CopyTo(record);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(4), (uint)content.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(12), formId);
        content.CopyTo(record, 20);
        return record;
    }

    private static byte[] TopGroup(string signature, params byte[][] children)
    {
        return Group(0, BinaryPrimitives.ReadUInt32LittleEndian(Encoding.ASCII.GetBytes(signature)), children);
    }

    /// <summary>A group with Oblivion's 20-byte header (no trailing word).</summary>
    private static byte[] Group(int type, uint label, params byte[][] children)
    {
        byte[] content = [.. children.SelectMany(child => child)];
        var group = new byte[20 + content.Length];
        "GRUP"u8.CopyTo(group);
        BinaryPrimitives.WriteUInt32LittleEndian(group.AsSpan(4), (uint)group.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(group.AsSpan(8), label);
        BinaryPrimitives.WriteInt32LittleEndian(group.AsSpan(12), type);
        content.CopyTo(group, 20);
        return group;
    }

    private static byte[] Text(string value)
    {
        return Encoding.ASCII.GetBytes(value + "\0");
    }
}
