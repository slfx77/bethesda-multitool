using System.Diagnostics;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the string databases of the six Oblivion PSP prototype builds, against the
///     measurements in <c>TestOutput/mobile-20261111/PSP-SDB/measure/</c>: <c>sdb-measure.txt</c> (MEAS), <c>NOTES.md</c>,
///     <c>m1-m7.txt</c> (M17), <c>s1-s5.txt</c> (S15), <c>j1-j3.txt</c> (J13) and <c>strings-&lt;build&gt;.txt</c> (STR),
///     each pin naming its line key. Those measurements were made by scripts that share no code with the reader.
/// </summary>
/// <remarks>
///     Cost: every install load reads the whole pack (39 to 216 MB) and its boot file for names; the loads are kept for
///     the class's other cases, except the timed one, which reads the tree and the image afresh.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionPspStringDatabasesRetailTests
{
    private static readonly Dictionary<string, OblivionPspStringDatabases> Loaded = new(StringComparer.Ordinal);
    private static readonly Lock LoadedLock = new();

    /// <summary>The alphabet line (STR-2007-4-27 line 90, STR-2006-11-21 line 55, STR-2006-6-9 line 1), U+00A3 included.</summary>
    private static readonly string Alphabet =
        "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz1234567890!\"" + (char)0xA3 + "$%^&*()_+-=:@~;'#,.<>/";

    /// <summary>The census of each build's read member.</summary>
    private static readonly Dictionary<string, Census> Censuses = new(StringComparer.Ordinal)
    {
        // J13 "J1|2006-6-9|String.db" (keys, descents, above the mask), "J1|2006-6-9|texts" (empty, longest, 0x0A
        // over 9 distinct texts, 0x0D), "J1|2006-6-9|heap" (units, heap strings, shared offsets and keys, largest
        // group). 2 control units: J13 "J1|2006-6-9|texts" tabUnits=2, and STR-2006-6-9 line 138 holds both tab units
        // and no other unit below 0x20 but the line feeds.
        ["2006-6-9"] = new Census(1_059, 919, 28_259, 0, 374, 91, 231, 12, 0, 22, 2, 543, 610,
            OblivionPspKeyHash.JuneMemberName, 1),
        // MEAS lines 9 to 13 (2006-11-21 English__United_States_.sdb), NOTES.md line 21; 0x0D units: M17
        // "M4|2006-11-21" textsWithCarriageReturn=3 with MEAS "controls=0D:3" (one unit each, no such text shared);
        // NOTES.md line 48: 0x0D is the only control unit; NOTES.md line 93: no key above 0x7FFFFFFF.
        ["2006-11-21"] = new Census(1_167, 1_100, 39_969, 2, 277, 41, 108, 9, 3, 0, 0, 0, 0,
            OblivionPspStringDatabases.PreferredMember, 6),
        // MEAS lines 51 to 55; NOTES.md line 22; M17 "M4|2007-1-11".
        ["2007-1-11"] = new Census(1_493, 1_395, 54_118, 22, 361, 49, 147, 22, 12, 0, 0, 0, 0,
            OblivionPspStringDatabases.PreferredMember, 6),
        // MEAS lines 93 to 97; NOTES.md line 23; M17 "M4|2007-1-31".
        ["2007-1-31"] = new Census(1_496, 1_398, 54_185, 22, 361, 49, 147, 22, 12, 0, 0, 0, 0,
            OblivionPspStringDatabases.PreferredMember, 6),
        // MEAS lines 135 to 139; NOTES.md line 24; M17 "M4|2007-2-1".
        ["2007-2-1"] = new Census(1_496, 1_398, 54_185, 22, 361, 49, 147, 22, 12, 0, 0, 0, 0,
            OblivionPspStringDatabases.PreferredMember, 6),
        // MEAS lines 177 to 181; NOTES.md line 25; M17 "M4|2007-4-27".
        ["2007-4-27"] = new Census(1_894, 1_721, 76_968, 64, 435, 58, 231, 64, 17, 0, 0, 0, 0,
            OblivionPspStringDatabases.PreferredMember, 6)
    };

    /// <summary>
    ///     The read member's census, its key order, its oddities and the members around it. The five later builds read
    ///     the United States file and find the five other languages identical (MEAS lines 212 to 237); June reads its one
    ///     String.db (S15 line 680). A reader that takes offsets as bytes, masks June's keys or refuses June's order fails
    ///     the counts.
    /// </summary>
    /// <param name="date">The build's date.</param>
    [Theory]
    [InlineData("2006-6-9")]
    [InlineData("2006-11-21")]
    [InlineData("2007-1-11")]
    [InlineData("2007-1-31")]
    [InlineData("2007-2-1")]
    [InlineData("2007-4-27")]
    public void TheReadMember_HasTheMeasuredCensus(string date)
    {
        var expected = Censuses[date];

        var databases = Install(date);

        var read = databases.Read;
        Assert.NotNull(read);
        Assert.Equal(expected.Keys, read.Entries.Count);
        Assert.Equal(expected.HeapStrings, read.HeapStrings);
        Assert.Equal(expected.HeapUnits, read.HeapUnits);
        Assert.Equal(expected.EmptyTextKeys, read.Entries.Count(static entry => entry.Text.Length == 0));
        Assert.Equal(expected.Longest, read.Entries.Max(static entry => entry.Text.Length));
        var shared = read.Entries.GroupBy(static entry => entry.Offset).Where(static group => group.Count() > 1)
            .ToList();
        Assert.Equal(expected.SharedOffsets, shared.Count);
        Assert.Equal(expected.KeysOnSharedOffsets, shared.Sum(static group => group.Count()));
        Assert.Equal(expected.LargestGroup, shared.Max(static group => group.Count()));
        Assert.All(read.Entries, static entry => Assert.True(entry.KeysAtOffset >= 1));
        Assert.Equal(expected.CarriageReturns, read.CarriageReturns);
        Assert.Equal(expected.LineFeeds, read.LineFeeds);
        Assert.Equal(expected.ControlUnits, read.ControlUnits);
        Assert.Equal(expected.KeyDescents, read.KeyDescents);
        Assert.Equal(expected.KeyDescents == 0 ? OblivionPspKeyOrder.Ascending : OblivionPspKeyOrder.Stored,
            read.KeyOrder);
        Assert.Equal(expected.KeysAboveMask, read.KeysAboveMask);
        // MEAS "unreferenced=0" and "surrogates=0" for the later builds; S15 line 682 and J13 "J1|2006-6-9|texts".
        Assert.Equal(0, read.UnreferencedStrings);
        Assert.Equal(0, read.LoneSurrogates);
        Assert.Equal(expected.Members, databases.Members.Count);
        var member = Assert.Single(databases.Members,
            static candidate => candidate.State == OblivionPspStringMemberState.Read);
        Assert.Equal(expected.ReadMember, member.Entry.Name);
        Assert.All(databases.Members.Where(candidate => !ReferenceEquals(candidate, member)),
            static candidate => Assert.Equal(OblivionPspStringMemberState.IdenticalToRead, candidate.State));
    }

    /// <summary>Texts by key: offset in units and the stored text, the escapes of the STR files undone.</summary>
    [Fact]
    public void Texts_2007_4_27()
    {
        var read = Install("2007-4-27").Read;
        Assert.NotNull(read);

        AssertText(read, 0x000169C7, 1335, "Rat Room."); // STR-2007-4-27 line 1
        AssertText(read, 0x04FE704C, 1, Alphabet); // STR-2007-4-27 line 90
        AssertText(read, 0x00B2FA28, 65220,
            "I don" + (char)0x2019 + "t know anything about any door, or any Runes."); // line 22
        AssertText(read, 0x00B38689, 65362,
            "What other marks did you have in mind?" + (char)0xA0 +
            "Only Powerful Runes could have broken the Temple's enchantment."); // line 23
        AssertText(read, 0x01E0D3BC, 16885,
            "I need to get out of this place. I feel like I cannot protect my wife here. We're not getting any " +
            "supplies!"); // line 39
        AssertText(read, 0x03101151, 42509, "Argonian description\r"); // line 56
        AssertText(read, 0x7FE7DA64, 66532, "\r"); // line 1894
        AssertText(read, 0x002710B3, 0, string.Empty); // line 5
        Assert.Equal(64, read.Find(0x002710B3)?.KeysAtOffset); // NOTES.md line 44: 64 empty-text keys at offset 0
    }

    /// <summary>Texts by key in the two older later builds.</summary>
    [Fact]
    public void Texts_2006_11_21_And_2007_1_11()
    {
        var november = Install("2006-11-21").Read;
        var january = Install("2007-1-11").Read;
        Assert.NotNull(november);
        Assert.NotNull(january);

        AssertText(november, 0x000169C7, 1344, "Rat Room."); // STR-2006-11-21 line 1
        AssertText(november, 0x04FE704C, 12, Alphabet); // STR-2006-11-21 line 55
        AssertText(november, 0x4E069A80, 35872,
            "Oblivion saves data automatically at certain points. Do not remove the Memory Stick" + (char)0x2122 +
            " or switch off the PSP" + (char)0xAE + " when the Memory Stick Duo" + (char)0x2122 +
            " access indicator is flashing. Insertion of Memory Stick" + (char)0x2122 +
            " beyond this point may cause data to be overwritten.\r"); // STR-2006-11-21 line 719
        AssertText(january, 0x03101151, 42437, "Argonian description\r"); // STR-2007-1-11 line 38
    }

    /// <summary>
    ///     Texts by key in the June 2006 String.db, keys in full 32 bits, one text with four line feeds and three units
    ///     from 0x80 to 0x82 kept as stored.
    /// </summary>
    [Fact]
    public void Texts_2006_6_9()
    {
        var read = Install("2006-6-9").Read;
        Assert.NotNull(read);

        AssertText(read, 0xF9404F66, 0, Alphabet); // STR-2006-6-9 line 1; S15 line 683
        AssertText(read, 0xF3A72074, 291, "MAIN MENU"); // STR-2006-6-9 line 15
        AssertText(read, 0x08D00869, 18648,
            "Tutorial: Combat\nPress } to perform a light attack\nPress " + (char)0x80 +
            " to perform a hard attack\nPress " + (char)0x81 + " to jump\nPress " + (char)0x82 +
            " to grab an enemy"); // STR-2006-6-9 line 700
    }

    /// <summary>
    ///     Names over the pack and the boot file of the install: how many keys are named, by which place, none with two
    ///     names, and the boot file's name and size. S15 "S2|&lt;build&gt;" (lines 85, 174, 289, 404, 519) and M17
    ///     "M7|&lt;build&gt;" (lines 74, 89, 104, 119, 134) for the later builds, J13 "J2|2006-6-9|boot=EBOOT.BIN" for June.
    ///     A search of the pack only, or one that joins the two places, gives other numbers.
    /// </summary>
    [Theory]
    [InlineData("2006-6-9", 234, 100, 131, 3, "EBOOT.BIN", 3_560_112L)]
    [InlineData("2006-11-21", 773, 687, 79, 7, "EBOOT.BIN", 3_965_316L)]
    [InlineData("2007-1-11", 907, 795, 99, 13, "BOOT.BIN", 4_041_420L)]
    [InlineData("2007-1-31", 909, 797, 99, 13, "EBOOT.BIN", 4_048_900L)]
    [InlineData("2007-2-1", 909, 797, 99, 13, "EBOOT.BIN", 4_049_028L)]
    [InlineData("2007-4-27", 910, 767, 127, 16, "EBOOT.BIN", 4_672_212L)]
    public void AnInstall_NamesTheMeasuredKeys(string date, int named, int packOnly, int bootOnly, int both,
        string bootName, long bootBytes)
    {
        var databases = Install(date);

        var names = databases.Names;
        Assert.NotNull(names);
        Assert.Equal(OblivionPspBootFileState.Read, names.BootState);
        Assert.Equal(bootName, names.BootName);
        Assert.Equal(bootBytes, names.BootBytes);
        Assert.Equal(named, names.NamedKeys);
        var single = names.ByKey.Values.Where(static name => name.CandidateCount == 1).ToList();
        Assert.Equal(packOnly, single.Count(static name => name.Places == OblivionPspNamePlaces.Pack));
        Assert.Equal(bootOnly, single.Count(static name => name.Places == OblivionPspNamePlaces.BootFile));
        Assert.Equal(both,
            single.Count(static name => name.Places == (OblivionPspNamePlaces.Pack | OblivionPspNamePlaces.BootFile)));
        Assert.DoesNotContain(names.ByKey.Values, static name => name.CandidateCount > 1);
        Assert.Contains($"{named} named (names from the pack and {bootName})", databases.Members
            .Single(static member => member.State == OblivionPspStringMemberState.Read).Status, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Names from the pack alone (the tree's GR.ARC opened by itself, no boot file): M17 "M2|&lt;build&gt;" lines 21 to
    ///     25 for the later builds. A search that finds the install around a loose pack gives the install's counts.
    /// </summary>
    [Theory]
    // J13 "J2|2006-6-9|boot=EBOOT.BIN": byPackOnly=100, byBoth=3, twoOrMore=0, so 103 keys have one pack name (the same
    // sum gives M2's counts in the later builds, 687 + 7 = 694 and so on).
    [InlineData("2006-6-9", 103)]
    [InlineData("2006-11-21", 694)]
    [InlineData("2007-1-11", 808)]
    [InlineData("2007-1-31", 810)]
    [InlineData("2007-2-1", 810)]
    [InlineData("2007-4-27", 783)]
    public void APackAlone_NamesThePacksKeysOnly(string date, int named)
    {
        var databases = PackAlone(date);

        var names = databases.Names;
        Assert.NotNull(names);
        Assert.Equal(OblivionPspBootFileState.NoInstall, names.BootState);
        Assert.Equal(named, names.NamedKeys);
        Assert.DoesNotContain(names.ByKey.Values, static name => name.CandidateCount > 1);
        Assert.Contains("(names from the pack only: this input has no boot file)", databases.Members
            .Single(static member => member.State == OblivionPspStringMemberState.Read).Status, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Single names and where they were found, on the install. A pin of the pack means the name is not among the
    ///     boot file's names of that build (S15 "S2b" lists every key the boot file names: 86, 112, 112, 112 and 143 lines,
    ///     the S2 boot-only plus both counts).
    /// </summary>
    /// <param name="date">The build's date.</param>
    /// <param name="key">The key.</param>
    /// <param name="name">Its single name.</param>
    /// <param name="places">Where it was found.</param>
    [Theory]
    // NOTES.md lines 95-96; in the pack: PSP-CONV/measure/key-names-pack-2007-4-27.txt; absent from S15 lines 522-664.
    [InlineData("2007-4-27", 0x01E0D3BCu, "Hub2_Malif_s1", OblivionPspNamePlaces.Pack)]
    [InlineData("2007-4-27", 0x026C69D3u, "race_darkelf", OblivionPspNamePlaces.Pack)]
    [InlineData("2007-4-27", 0x031C6E36u, "wpn_glassbow", OblivionPspNamePlaces.Pack)]
    [InlineData("2007-4-27", 0x061B3746u, "Text_Rhalta_7_1", OblivionPspNamePlaces.Pack)]
    [InlineData("2007-4-27", 0x0679A7E5u, "RP1_PQ1_TITLE", OblivionPspNamePlaces.Pack)]
    [InlineData("2007-4-27", 0x079483AFu, "HU1_SQ1_QL1", OblivionPspNamePlaces.Pack)]
    // M17 lines 60 and 61 (M3s|2007-4-27|L=5); absent from S15 lines 522-664.
    [InlineData("2007-4-27", 0x0615E674u, "Scamp", OblivionPspNamePlaces.Pack)]
    [InlineData("2007-4-27", 0x073A3E37u, "chest", OblivionPspNamePlaces.Pack)]
    // S15 line 522 (S2b|2007-4-27|003EA7BD|skillup_restoration|boot only).
    [InlineData("2007-4-27", 0x003EA7BDu, "skillup_restoration", OblivionPspNamePlaces.BootFile)]
    // S15 line 178 (S2b|2007-1-11|03101151|CC_Race_Argonian_Description|boot only), read from BOOT.BIN (S15 line 174).
    [InlineData("2007-1-11", 0x03101151u, "CC_Race_Argonian_Description", OblivionPspNamePlaces.BootFile)]
    // S15 line 40 (S1a|2007-1-31|5CE6DEED|Rhalta_2|entry=Rhalta_2|pack).
    [InlineData("2007-1-31", 0x5CE6DEEDu, "Rhalta_2", OblivionPspNamePlaces.Pack)]
    // S15 lines 88 and 168; M17 line 28 (DUMMY; absent from S15 lines 88-173).
    [InlineData("2006-11-21", 0x01C0276Du, "psp_autosave_disable", OblivionPspNamePlaces.BootFile)]
    [InlineData("2006-11-21", 0x0B3FE23Fu, "msg_box_back", OblivionPspNamePlaces.Pack | OblivionPspNamePlaces.BootFile)]
    [InlineData("2006-11-21", 0x04FE704Cu, "DUMMY", OblivionPspNamePlaces.Pack)]
    // J13 lines 9 to 11 (J2n) and 14, 17, 21 (J2s).
    [InlineData("2006-6-9", 0x09B4BFEBu, "net_waiting", OblivionPspNamePlaces.BootFile)]
    [InlineData("2006-6-9", 0xF3BA8CD4u, "main_start", OblivionPspNamePlaces.Pack)]
    [InlineData("2006-6-9", 0xAA57CC92u, "main_load", OblivionPspNamePlaces.Pack)]
    [InlineData("2006-6-9", 0x01C72163u, "move_list_quake_smash", OblivionPspNamePlaces.BootFile)]
    [InlineData("2006-6-9", 0x07CE0323u, "movies_mov_trailer1_seq", OblivionPspNamePlaces.Pack)]
    [InlineData("2006-6-9", 0x0D3FFD33u, "net_joining_game", OblivionPspNamePlaces.BootFile)]
    internal void AnInstall_GivesTheMeasuredNames(string date, uint key, string name, OblivionPspNamePlaces places)
    {
        var names = Install(date).Names;

        Assert.NotNull(names);
        var found = names.For(key);
        Assert.NotNull(found);
        Assert.Equal(name, found.Name);
        Assert.Equal(places, found.Places);
    }

    /// <summary>
    ///     Keys with no single name of 5 or more characters: 000169C7 and 0001EFB3 in every later build (S15 "S2p" lines
    ///     86-87, 175-176, 290-291, 405-406, 520-521), 7FE7DA64 in 2007-4-27 (J13 "J3|2007-4-27|7FE7DA64"), main_title's
    ///     June key F3A72074 (J13 "J2n|2006-6-9|main_title"); and 003EA7BD of 2007-4-27 with the pack alone (its name is
    ///     in the boot file only, S15 line 522; pHT1 is below the floor, M17 line 58). A floor of 4 names 003EA7BD from the
    ///     pack alone (pHT1); a floor of 3 names 0001EFB3 in 2006-11-21 (qqq, its only run of 3 there).
    /// </summary>
    [Fact]
    public void KeysWithoutAName_StayUnnamed()
    {
        foreach (var date in new[] { "2006-11-21", "2007-1-11", "2007-1-31", "2007-2-1", "2007-4-27" })
        {
            var names = Install(date).Names;
            Assert.NotNull(names);
            Assert.Null(names.For(0x000169C7)?.Name);
            Assert.Null(names.For(0x0001EFB3)?.Name);
        }

        Assert.Null(Install("2007-4-27").Names?.For(0x7FE7DA64)?.Name);
        Assert.Null(Install("2006-6-9").Names?.For(0xF3A72074)?.Name);
        var packAlone = PackAlone("2007-4-27").Names;
        Assert.NotNull(packAlone);
        Assert.Null(packAlone.For(0x003EA7BD)?.Name);
    }

    /// <summary>
    ///     The image gives the tree's names key for key, name for name and place for place, read afresh from both (no
    ///     cache), and the measured count; both wall times are written to the test output (not asserted; the ruling: over
    ///     ten seconds out of the image is to be looked at). Skips when the image is not staged.
    /// </summary>
    /// <param name="date">The build's date.</param>
    /// <param name="image">The image's file name under <c>../Media/&lt;build&gt;</c>, without its extension.</param>
    /// <param name="named">The install's named count (as <see cref="AnInstall_NamesTheMeasuredKeys" />).</param>
    [Theory]
    [InlineData("2006-6-9", "iND-TESTO090606", 234)]
    [InlineData("2006-11-21", "iND-TESTO211106", 773)]
    [InlineData("2007-1-11", "jan 11th 07Oblivion 2", 907)]
    [InlineData("2007-1-31", "iND-TESTO310107", 909)]
    [InlineData("2007-2-1", "iND-TESTO010207", 909)]
    [InlineData("2007-4-27", "iND-TESTO270407", 910)]
    public void AnImage_GivesTheTreesNames(string date, string image, int named)
    {
        var tree = Tree(date);
        var build = $"The Elder Scrolls Travels - Oblivion ({date}, PSP - Prototype)";
        var disc = RealAssetPaths.DiscMedia(build, image + ".iso");
        Assert.SkipWhen(disc is null, RealAssetPaths.SkipMessage(build + " disc image"));

        var clock = Stopwatch.StartNew();
        var fromTree = LoadFresh(tree).Names;
        var treeTime = clock.Elapsed;
        clock.Restart();
        var fromImage = LoadFresh(disc).Names;
        var imageTime = clock.Elapsed;

        Assert.NotNull(fromTree);
        Assert.NotNull(fromImage);
        Assert.Equal(named, fromTree.NamedKeys);
        Assert.Equal(fromTree.ByKey.Count, fromImage.ByKey.Count);
        foreach (var (key, name) in fromTree.ByKey)
        {
            var other = fromImage.For(key);
            Assert.NotNull(other);
            Assert.Equal((name.Name, name.Places, name.CandidateCount), (other.Name, other.Places, other.CandidateCount));
        }

        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{date}: names from the tree in {treeTime.TotalSeconds:F1} s, from {Path.GetFileName(disc)} in {imageTime.TotalSeconds:F1} s"));
    }

    private static void AssertText(OblivionPspStringDatabase read, uint key, int offset, string text)
    {
        var entry = read.Find(key);
        Assert.NotNull(entry);
        Assert.Equal(offset, entry.Offset);
        Assert.Equal(text, entry.Text);
    }

    /// <summary>The build's tree, or a skip naming it.</summary>
    private static string Tree(string date)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var tree = RealAssetPaths.Travels.OblivionPspBuild(date);
        Assert.SkipWhen(tree is null || !File.Exists(Path.Combine(tree, "PSP_GAME", "USRDIR", "GR.ARC")),
            RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP " + date));
        return tree;
    }

    /// <summary>The install's load (the tree, with its boot file), kept for the class's other cases.</summary>
    private static OblivionPspStringDatabases Install(string date)
    {
        var tree = Tree(date);
        lock (LoadedLock)
        {
            if (!Loaded.TryGetValue("install " + date, out var databases))
            {
                databases = LoadFresh(tree);
                Loaded["install " + date] = databases;
            }

            return databases;
        }
    }

    /// <summary>The tree's GR.ARC opened by itself, kept for the class's other cases.</summary>
    private static OblivionPspStringDatabases PackAlone(string date)
    {
        var tree = Tree(date);
        lock (LoadedLock)
        {
            if (!Loaded.TryGetValue("pack " + date, out var databases))
            {
                using var pack = OblivionPspPackSource.OpenFile(Path.Combine(tree, "PSP_GAME", "USRDIR", "GR.ARC"));
                databases = OblivionPspStringDatabases.Load(pack, new OblivionPspStringNameCache(),
                    OblivionPspStringDatabase.MaximumMemberBytes, TestContext.Current.CancellationToken);
                Loaded["pack " + date] = databases;
            }

            return databases;
        }
    }

    /// <summary>A load through OpenInstall with a cache of its own, so the names are searched afresh.</summary>
    private static OblivionPspStringDatabases LoadFresh(string root)
    {
        using var pack = OblivionPspPackSource.OpenInstall(ArchiveReader.Opener, root);
        Assert.NotNull(pack);
        return OblivionPspStringDatabases.Load(pack, new OblivionPspStringNameCache(),
            OblivionPspStringDatabase.MaximumMemberBytes, TestContext.Current.CancellationToken);
    }

    /// <summary>One build's measured census of its read member.</summary>
    private sealed record Census(
        int Keys,
        int HeapStrings,
        int HeapUnits,
        int EmptyTextKeys,
        int Longest,
        int SharedOffsets,
        int KeysOnSharedOffsets,
        int LargestGroup,
        int CarriageReturns,
        int LineFeeds,
        int ControlUnits,
        int KeyDescents,
        int KeysAboveMask,
        string ReadMember,
        int Members);
}
