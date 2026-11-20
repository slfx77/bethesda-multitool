using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Core.AssetBrowse;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     DF-MODEL-PLACEMENTS on synthetic blocks: each list a block names a model in is counted under its kind, a dungeon
///     list the game never loads apart, a model no list names is placed nowhere, and the near misses the readings met
///     (21818 as a 16-bit value outside any model list, an unused reference slot, a record offset equal to an id) count
///     nothing. No archive, or one with a block that does not read, gives no answer. The words claim only the blocks.
/// </summary>
public sealed class DaggerfallModelPlacementsTests
{
    private const uint Target = 21818;

    private const string Limit = "Counted in BLOCKS.BSA. Quest files, saved games and the models the program loads " +
                                 "by number were not searched.";

    private const string PlacementInfoName =
        "AssetPreview_PlacementInfo.[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name";

    private static readonly EnglishResourceCatalog English = new(CultureInfo.InvariantCulture);

    private static readonly string[] NoBlocks = [];

    private static readonly string[] OneBlock = ["A.RMB"];

    private static readonly string[] FourBlocks = ["A.RMB", "B.RMB", "C.RDB", "D.RDB"];

    /// <summary>
    ///     A town block: a model in its one sub-block's exterior, three in its interior (1000 twice) and one at block
    ///     level, with 21818 as near misses: a flat's position, texture word and faction, a person's, a door's position
    ///     and rotations, a model's rotation and a block-level flat. <paramref name="placeTarget" /> adds 21818 as a
    ///     second block-level model.
    /// </summary>
    private static byte[] TownBlock(bool placeTarget = false)
    {
        var exterior = new DaggerfallBlockFixture.BlockData(
            [new DaggerfallBlockFixture.Model(310, 1, 3, 0, 0, 0, 0)],
            [new DaggerfallBlockFixture.Flat(21818, 0, 0, 21818, 21818, 0)],
            1,
            [new DaggerfallBlockFixture.Flat(0, 21818, 0, 0, 21818, 0)],
            [new DaggerfallBlockFixture.Door(21818, 0, 0, 21818, 21818, 4)]);
        var interior = new DaggerfallBlockFixture.BlockData(
            [
                new DaggerfallBlockFixture.Model(10, 0, 4, 0, 0, 0, 0),
                new DaggerfallBlockFixture.Model(10, 0, 4, 128, 0, 0, 21818),
                new DaggerfallBlockFixture.Model(410, 2, 4, 0, 0, 0, 0)
            ],
            []);
        var misc = new List<DaggerfallBlockFixture.Model> { new(520, 3, 0, 0, 0, 0, 0) };
        if (placeTarget)
        {
            misc.Add(new DaggerfallBlockFixture.Model(218, 18, 0, 0, 0, 0, 0));
        }

        return DaggerfallBlockFixture.Rmb("TOWNAA01",
            [new DaggerfallBlockFixture.SubRecord(1024, 1024, 0, 0x0F, 1, exterior, interior)], misc,
            [new DaggerfallBlockFixture.Flat(21818, 21818, 21818, 21818, 21818, 0)]);
    }

    /// <summary>
    ///     A 4 x 4 dungeon block: 61000 in list 0 and again in list 5 (both loaded), 61100 in list 2 (never loaded), an
    ///     unused slot whose text is 21818, and 21818 as a flat's texture word, a light's radius, a model's position
    ///     and its rotation.
    /// </summary>
    private static byte[] DungeonBlock()
    {
        return DaggerfallBlockFixture.Rdb(4, 4,
            [("61000", "DOR"), ("61100", "WAL"), ("21818", "GRD")],
            new Dictionary<int, IReadOnlyList<DaggerfallBlockFixture.RdbObject>>
            {
                [0] =
                [
                    new DaggerfallBlockFixture.RdbObject(1, 0, 0, 0, 0),
                    new DaggerfallBlockFixture.RdbObject(3, 0, 0, 0, TextureBits: 21818)
                ],
                [1] = [new DaggerfallBlockFixture.RdbObject(2, 0, 0, 0, Radius: 21818)],
                [2] = [new DaggerfallBlockFixture.RdbObject(1, 0, 0, 0, 1)],
                [5] = [new DaggerfallBlockFixture.RdbObject(1, 21818, 0, 0, 0, 21818)]
            });
    }

    private static DaggerfallModelPlacements CountInMemory(bool placeTarget = false)
    {
        return DaggerfallModelPlacements.Count(
        [
            ("TOWNAA01.RMB", TownBlock(placeTarget)),
            ("N0000001.RDB", DungeonBlock()),
            ("N0000001.RDI", new byte[DaggerfallBlocksFile.RdiLength]),
            ("TOWNAA02.RMB", TownBlock())
        ]);
    }

    /// <summary>
    ///     Each list is counted under its kind and each block is named once, in archive order; the archive totals are
    ///     the list counts (the readings' control totals in miniature). Near miss: the RDI holds no model record.
    /// </summary>
    [Fact]
    public void EachListIsCountedUnderItsKind()
    {
        var counted = CountInMemory();

        Assert.True(counted.IsComplete);
        Assert.Equal((2, 2, 6, 3, 1, 0),
            (counted.Totals.SubBlockExterior, counted.Totals.BlockLevel, counted.Totals.Interior,
                counted.Totals.Dungeon, counted.Totals.DungeonNeverLoaded, counted.Totals.DungeonUnresolved));
        Assert.Equal((2, 0, 0, 0, 2), Counts(counted.For(31001)));
        Assert.Equal("TOWNAA01.RMB|TOWNAA02.RMB", string.Join('|', counted.For(31001).Blocks));
        Assert.Equal((0, 4, 0, 0, 2), Counts(counted.For(1000)));
        Assert.Equal((0, 2, 0, 0, 2), Counts(counted.For(41002)));
        Assert.Equal((2, 0, 0, 0, 2), Counts(counted.For(52003)));
        Assert.Equal((0, 0, 2, 0, 1), Counts(counted.For(61000)));
        Assert.Equal("N0000001.RDB", string.Join('|', counted.For(61000).Blocks));
        Assert.Equal((0, 0, 0, 1, 1), Counts(counted.For(61100)));
        Assert.Equal(0, counted.For(61100).Total);
        Assert.Equal(6, counted.DistinctIds);
    }

    /// <summary>
    ///     A model no list names is placed nowhere, although 21818 sits in both kinds of block as every near miss the
    ///     fixtures carry (see <see cref="TownBlock" /> and <see cref="DungeonBlock" />, the unused slot among them).
    ///     ⛔ Control: the same counter sees 21818 at once when one block-level model names it.
    /// </summary>
    [Fact]
    public void ANeverPlacedModelCountsNothingAndItsNearMissesDoNotCount()
    {
        var never = CountInMemory().For(Target);
        var placed = CountInMemory(placeTarget: true).For(Target);

        Assert.Equal((0, 0, 0, 0, 0), Counts(never));
        Assert.Equal((1, 0, 0, 0, 1), Counts(placed));
        Assert.Equal("TOWNAA01.RMB", string.Join('|', placed.Blocks));
    }

    /// <summary>
    ///     A dungeon record's file offsets (an object's node and its model resource) are not ids: an id equal to either
    ///     counts nothing. ⛔ Control: the offsets are real, the ones the reader followed to a counted model.
    /// </summary>
    [Fact]
    public void ARecordOffsetEqualToAnIdIsNotAPlacement()
    {
        var model = DaggerfallRdbBlock.Parse(DungeonBlock(), "N0000001.RDB").ObjectRoots[0].Objects[0];
        var counted = CountInMemory();

        Assert.Equal(DaggerfallRdbResourceType.Model, model.Type);
        Assert.True(model.Position > 0 && model.ResourceOffset > model.Position);
        Assert.Equal((0, 0, 2, 0, 1), Counts(counted.For(61000)));
        Assert.Equal((0, 0, 0, 0, 0), Counts(counted.For((uint)model.Position)));
        Assert.Equal((0, 0, 0, 0, 0), Counts(counted.For((uint)model.ResourceOffset)));
    }

    /// <summary>
    ///     The loaded lists are j x width + i for i, j in {0, 1}: 0, 1, 4 and 5 of a 4 x 4 block, 0, 1, 8 and 9 of an
    ///     8 x 8.
    /// </summary>
    [Fact]
    public void OnlyTheFourCornerListsAreLoaded()
    {
        var small = DaggerfallRdbBlock.Parse(DungeonBlock(), "N0000001.RDB");
        var large = DaggerfallRdbBlock.Parse(DaggerfallBlockFixture.Rdb(8, 8, [("61000", "DOR")],
            new Dictionary<int, IReadOnlyList<DaggerfallBlockFixture.RdbObject>>()), "N0000002.RDB");

        Assert.Equal("0,1,4,5", string.Join(',',
            Enumerable.Range(0, 16).Where(list => DaggerfallModelPlacements.IsLoadedList(small, list))));
        Assert.Equal("0,1,8,9", string.Join(',',
            Enumerable.Range(0, 64).Where(list => DaggerfallModelPlacements.IsLoadedList(large, list))));
    }

    /// <summary>
    ///     The archive on disk counts as the records in hand do, the stray FOO and the RDI skipped; the directory's
    ///     index answers for it. ⛔ Controls: a directory with no BLOCKS.BSA answers nothing (never "never placed"), and
    ///     an archive with a block that does not read answers nothing, though its other block counted.
    /// </summary>
    [Fact]
    public void TheIndexAnswersOnlyForACompleteArchive()
    {
        using var complete = new CliExeRunner.TempDirectory();
        using var broken = new CliExeRunner.TempDirectory();
        using var empty = new CliExeRunner.TempDirectory();
        File.WriteAllBytes(Path.Combine(complete.Path, DaggerfallBlocksFile.FileName), DaggerfallBlockFixture.Archive(
            ("TOWNAA01.RMB", TownBlock()), ("N0000001.RDB", DungeonBlock()),
            ("N0000001.RDI", new byte[DaggerfallBlocksFile.RdiLength]), ("FOO", "FOO"u8.ToArray())));
        File.WriteAllBytes(Path.Combine(broken.Path, DaggerfallBlocksFile.FileName), DaggerfallBlockFixture.Archive(
            ("TOWNAA01.RMB", TownBlock()), ("BROKEN01.RMB", new byte[10])));

        var fromDisk = DaggerfallModelPlacements.Count(Path.Combine(complete.Path, DaggerfallBlocksFile.FileName));
        var partial = DaggerfallModelPlacementIndex.TryCount(Path.Combine(broken.Path, DaggerfallBlocksFile.FileName));
        var described = DaggerfallModelPlacementIndex.TryDescribe(complete.Path, 1000);
        var never = DaggerfallModelPlacementIndex.TryDescribe(complete.Path, Target);

        Assert.True(fromDisk.IsComplete);
        Assert.Equal((1, 1, 3, 3, 1, 0),
            (fromDisk.Totals.SubBlockExterior, fromDisk.Totals.BlockLevel, fromDisk.Totals.Interior,
                fromDisk.Totals.Dungeon, fromDisk.Totals.DungeonNeverLoaded, fromDisk.Totals.DungeonUnresolved));
        Assert.Equal((0, 2, 0, 0, 1), Counts(fromDisk.For(1000)));
        Assert.NotNull(described);
        Assert.Equal((0, 2, 0, 0, 1), Counts(described));
        Assert.NotNull(never);
        Assert.Equal((0, 0, 0, 0, 0), Counts(never));
        Assert.Null(DaggerfallModelPlacementIndex.TryDescribe(empty.Path, Target));
        Assert.NotNull(partial);
        Assert.Equal(1, partial.FailedBlocks);
        Assert.False(partial.IsComplete);
        Assert.Equal((0, 2, 0, 0, 1), Counts(partial.For(1000)));
        Assert.Null(DaggerfallModelPlacementIndex.TryDescribe(broken.Path, 1000));
        Assert.Null(DaggerfallModelPlacementIndex.TryDescribe(broken.Path, Target));
    }

    /// <summary>
    ///     The line names the blocks, never more: one kind in words, several kinds with their counts, once, never, and
    ///     only in never-loaded lists. Near miss: "unused" in any of the words.
    /// </summary>
    [Fact]
    public void TheLineSaysWhatTheBlocksShow()
    {
        Assert.Equal("Never placed by the game's blocks.",
            DaggerfallModelPlacementText.Line(English, new DaggerfallModelPlacement(Target, 0, 0, 0, 0, NoBlocks)));
        Assert.Equal("Placed by the game's blocks 862 times (interiors).",
            DaggerfallModelPlacementText.Line(English, new DaggerfallModelPlacement(1000, 0, 862, 0, 0, OneBlock)));
        Assert.Equal("Placed by the game's blocks 1,248 times (outside 19, dungeons 1,229).",
            DaggerfallModelPlacementText.Line(English, new DaggerfallModelPlacement(1, 19, 0, 1229, 0, OneBlock)));
        Assert.Equal("Placed by the game's blocks once (outside).",
            DaggerfallModelPlacementText.Line(English, new DaggerfallModelPlacement(1, 1, 0, 0, 0, OneBlock)));
        Assert.Equal("Never placed by the game's blocks (2 in dungeon lists the game never loads).",
            DaggerfallModelPlacementText.Line(English, new DaggerfallModelPlacement(9004, 0, 0, 0, 2, OneBlock)));
        Assert.All(DaggerfallModelPlacementText.Keys, key =>
            Assert.DoesNotContain("unused", English.GetString(key), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     The detail: counts by kind, the never-loaded records, at most three blocks with their number, and the limit
    ///     stated once; a never placed model shows the limit alone.
    /// </summary>
    [Fact]
    public void TheDetailCountsByKindNamesAFewBlocksAndStatesTheLimit()
    {
        var placed = new DaggerfallModelPlacement(41710, 19, 0, 24, 1, FourBlocks);

        Assert.Equal(
            "Outside, in town and wilderness blocks: 19. Building interiors: 0. Dungeons: 24.\n" +
            "Also 1 in dungeon lists the game never loads.\n" +
            "In 4 block(s), first A.RMB, B.RMB, C.RDB.\n" + Limit,
            string.Join('\n', DaggerfallModelPlacementText.DetailLines(English, placed)));
        var never = new DaggerfallModelPlacement(Target, 0, 0, 0, 0, NoBlocks);
        Assert.Equal(Limit, string.Join('\n', DaggerfallModelPlacementText.DetailLines(English, never)));
    }

    /// <summary>
    ///     The Assets status line carries the name, the node count and the placement line; only a canonical id has a
    ///     note (a repeated record <c>id~k</c> is not the one the game's lookup takes, and a name is no id).
    /// </summary>
    [Fact]
    public void TheStatusLineCarriesThePlacementAndOnlyACanonicalIdHasANote()
    {
        var note = new ClassicMeshPlacementNote(new DaggerfallModelPlacement(1000, 0, 862, 0, 0, OneBlock));

        Assert.Equal("1000 · 9 nodes · Placed by the game's blocks 862 times (interiors).",
            note.Status(English, "1000", 9));
        Assert.True(ClassicMeshPlacementNote.TryModelId("21818", out var id));
        Assert.Equal(Target, id);
        Assert.False(ClassicMeshPlacementNote.TryModelId("21818~1", out _));
        Assert.False(ClassicMeshPlacementNote.TryModelId("WALL.3D", out _));
    }

    /// <summary>Every key the words use exists in English, is not blank and has no em or en dash.</summary>
    [Fact]
    public void EveryPlacementKeyExistsInEnglish()
    {
        foreach (var key in DaggerfallModelPlacementText.Keys.Append(ClassicMeshPlacementNote.StatusKey)
                     .Append(PlacementInfoName))
        {
            Assert.True(EnglishResources.All.TryGetValue(key, out var text), key);
            Assert.False(string.IsNullOrWhiteSpace(text), key);
            Assert.DoesNotContain((char)0x2014, text);
            Assert.DoesNotContain((char)0x2013, text);
        }
    }

    /// <summary>
    ///     M2: a town block that declares 33 sub-blocks (its size table holds 32) makes BMT's reader throw
    ///     IndexOutOfRangeException; the count takes it as a failed block, throws nothing and claims nothing. ⛔
    ///     Control: the reader does throw on these bytes, and the same block declaring its 32 sub-blocks parses.
    /// </summary>
    [Fact]
    public void ABlockWhoseSubRecordsRunPastItsSizeTableIsAFailedBlock()
    {
        var bad = OverDeclaredBlock(33);

        Assert.Throws<IndexOutOfRangeException>(() => DaggerfallRmbBlock.Parse(bad, "BAD00001.RMB"));
        Assert.Equal(32, DaggerfallRmbBlock.Parse(OverDeclaredBlock(32), "GOOD0001.RMB").SubRecords.Count);
        var counted = DaggerfallModelPlacements.Count([("TOWNAA01.RMB", TownBlock()), ("BAD00001.RMB", bad)]);

        Assert.Equal(1, counted.FailedBlocks);
        Assert.False(counted.IsComplete);
        Assert.Equal((0, 2, 0, 0, 1), Counts(counted.For(1000)));
    }

    /// <summary>
    ///     M2: the archive with that block gives no note and no exception (the preview then shows the model without the
    ///     line); its incomplete count is kept, since the same bytes fail the same way. An archive that does not read
    ///     at all (its directory does not tile) gives no note and is not kept, so a later selection reads it again.
    ///     ⛔ Control: a complete archive is kept and answers.
    /// </summary>
    [Fact]
    public void AFailedCountGivesNoNoteAndAnUnreadableArchiveIsNotKept()
    {
        using var malformed = new CliExeRunner.TempDirectory();
        using var unreadable = new CliExeRunner.TempDirectory();
        using var complete = new CliExeRunner.TempDirectory();
        var malformedPath = Path.Combine(malformed.Path, DaggerfallBlocksFile.FileName);
        var unreadablePath = Path.Combine(unreadable.Path, DaggerfallBlocksFile.FileName);
        var completePath = Path.Combine(complete.Path, DaggerfallBlocksFile.FileName);
        File.WriteAllBytes(malformedPath, DaggerfallBlockFixture.Archive(
            ("TOWNAA01.RMB", TownBlock()), ("BAD00001.RMB", OverDeclaredBlock(33))));
        File.WriteAllBytes(unreadablePath, "not an XnGine archive"u8.ToArray());
        File.WriteAllBytes(completePath, DaggerfallBlockFixture.Archive(("TOWNAA01.RMB", TownBlock())));

        Assert.Null(ClassicMeshPlacementNote.TryDescribe(malformed.Path, 1000));
        Assert.True(DaggerfallModelPlacementIndex.Holds(malformedPath));
        Assert.Null(ClassicMeshPlacementNote.TryDescribe(unreadable.Path, 1000));
        Assert.Null(DaggerfallModelPlacementIndex.TryCount(unreadablePath));
        Assert.False(DaggerfallModelPlacementIndex.Holds(unreadablePath));
        var note = ClassicMeshPlacementNote.TryDescribe(complete.Path, 1000);
        Assert.NotNull(note);
        Assert.Equal((0, 2, 0, 0, 1), Counts(note.Placement));
        Assert.True(DaggerfallModelPlacementIndex.Holds(completePath));
    }

    /// <summary>
    ///     The block-read failures are the ones BMT's readers raise on malformed bytes, written out; a programming
    ///     fault is not swallowed. Near miss: NullReferenceException.
    /// </summary>
    [Fact]
    public void OnlyReadAndParseFailuresAreTakenAsNoClaim()
    {
        // The filters are tested on the runtime's own exception types, which the readers really throw.
#pragma warning disable CA2201
        Assert.True(DaggerfallModelPlacements.IsBlockParseFailure(new IndexOutOfRangeException()));
        Assert.True(DaggerfallModelPlacements.IsBlockParseFailure(new ArgumentOutOfRangeException()));
        Assert.True(DaggerfallModelPlacements.IsBlockParseFailure(new InvalidDataException()));
        Assert.True(DaggerfallModelPlacementIndex.IsArchiveReadFailure(new IOException()));
        Assert.True(DaggerfallModelPlacementIndex.IsArchiveReadFailure(new IndexOutOfRangeException()));
        Assert.False(DaggerfallModelPlacements.IsBlockParseFailure(new NullReferenceException()));
        Assert.False(DaggerfallModelPlacementIndex.IsArchiveReadFailure(new NullReferenceException()));
#pragma warning restore CA2201
    }

    /// <summary>
    ///     S1: the two models the readings found FALL.EXE's code loading by number say so in their detail, one line,
    ///     and still read "Never placed by the game's blocks." when no block holds them. ⛔ Control: 41710, placed by
    ///     blocks only, has no such line.
    /// </summary>
    [Fact]
    public void AModelTheProgramLoadsByNumberSaysSoInItsDetail()
    {
        const string ProgramLine = "FALL.EXE's code also loads this model by number.";
        var unplaced = new DaggerfallModelPlacement(41506, 0, 0, 0, 0, NoBlocks);
        var placedOnce = new DaggerfallModelPlacement(41508, 0, 1, 0, 0, OneBlock);
        var blocksOnly = new DaggerfallModelPlacement(41710, 19, 0, 24, 0, OneBlock);

        Assert.Equal("Never placed by the game's blocks.", DaggerfallModelPlacementText.Line(English, unplaced));
        Assert.Equal(ProgramLine + "\n" + Limit,
            string.Join('\n', DaggerfallModelPlacementText.DetailLines(English, unplaced)));
        Assert.Contains(ProgramLine, DaggerfallModelPlacementText.DetailLines(English, placedOnce));
        Assert.DoesNotContain(ProgramLine, DaggerfallModelPlacementText.DetailLines(English, blocksOnly));
        Assert.Equal("41506,41508", string.Join(',', DaggerfallModelPlacementText.ProgramLoadedModels));
    }

    /// <summary>
    ///     A town block with <paramref name="declared" /> in its sub-block count byte and 32 empty sub-blocks laid out:
    ///     33 runs one entry past the 32-entry size table.
    /// </summary>
    private static byte[] OverDeclaredBlock(byte declared)
    {
        var empty = new DaggerfallBlockFixture.BlockData([], []);
        var bytes = DaggerfallBlockFixture.Rmb("BADAA001",
            [.. Enumerable.Range(0, 32)
                .Select(_ => new DaggerfallBlockFixture.SubRecord(0, 0, 0, 0, 0, empty, empty))]);
        bytes[0] = declared;
        return bytes;
    }

    private static (int Outside, int Interior, int Dungeon, int NeverLoaded, int Blocks) Counts(
        DaggerfallModelPlacement placement)
    {
        return (placement.Outside, placement.Interior, placement.Dungeon, placement.NeverLoaded,
            placement.Blocks.Count);
    }
}
