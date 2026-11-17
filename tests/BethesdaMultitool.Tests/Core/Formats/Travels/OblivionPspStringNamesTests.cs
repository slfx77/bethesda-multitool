using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     The name search: maximal runs of 5 to 64 name bytes over the pack and the boot file, one distinct run per key.
///     Most cases go through <c>ScanBytes</c>, which feeds the accumulator the pack scan feeds, so chunk edges can be set
///     by the test; the last cases go through a pack file and an install. Keys are Measured pairs
///     (<see cref="OblivionPspKeyHashTests" />) or the fold's own value where the name is synthetic.
/// </summary>
public sealed class OblivionPspStringNamesTests : IDisposable
{
    private const uint HubKey = 0x01E0D3BC;
    private const uint ScampKey = 0x0615E674;
    private const uint DemoKey = 0x00B2FA28;
    private const uint RhaltaKey = 0x5CE6DEED;
    private const uint NetWaitingJuneKey = 0x09B4BFEB;

    private static readonly uint[] HubKeys = [HubKey];
    private static readonly uint[] ScampKeys = [ScampKey];
    private static readonly uint[] FloorKeys = [0x003EA7BD, ScampKey];
    private static readonly uint[] DemoKeys = [DemoKey];
    private static readonly uint[] RhaltaKeys = [RhaltaKey];
    private static readonly uint[] NetWaitingKeys = [NetWaitingJuneKey];
    private static readonly uint[] NoKeys = [];
    private static readonly byte[] Filler = [1, 2, 3, 4, 5];

    private static readonly string[] NineNames =
        ["bAcf8", "bAceY", "bAcdz", "abdE8", "abdDY", "abdCz", "abcf8", "abceY", "abcdz"];

    private static readonly string[] FirstEightFoundInOrdinalOrder =
        ["abceY", "abcf8", "abdCz", "abdDY", "abdE8", "bAcdz", "bAceY", "bAcf8"];

    private static readonly string[] TwoCandidates = ["abcdz", "abceY"];

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bmt-psp-names-{Guid.NewGuid():N}");

    public OblivionPspStringNamesTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, true);
        }
        catch (IOException)
        {
            // Temp cleanup only.
        }
    }

    /// <summary>One stored name names its key, found in the pack. Catches a search that does not run at all.</summary>
    [Fact]
    public void OneStoredName_NamesItsKey()
    {
        var names = PackOnly("\0Hub2_Malif_s1\0", HubKeys);

        var name = names.For(HubKey);
        Assert.NotNull(name);
        Assert.Equal("Hub2_Malif_s1", name.Name);
        Assert.Equal(1, name.CandidateCount);
        Assert.Equal(OblivionPspNamePlaces.Pack, name.Places);
        Assert.Equal(1, names.NamedKeys);
    }

    /// <summary>
    ///     Two distinct runs of one key leave it unnamed with both as candidates; one of them alone names it. Catches
    ///     "first found wins" and "last found wins".
    /// </summary>
    [Fact]
    public void TwoNamesOfOneKey_NameNothing()
    {
        var key = OblivionPspKeyHash.KeyOf(OblivionPspKeyRule.AddFold31, "abcdz");
        Assert.Equal(key, OblivionPspKeyHash.KeyOf(OblivionPspKeyRule.AddFold31, "abceY"));
        uint[] keys = [key];

        var two = PackOnly("abcdz abceY abcdz", keys).For(key);
        var one = PackOnly("abcdz", keys).For(key);

        Assert.NotNull(two);
        Assert.Null(two.Name);
        Assert.Equal(2, two.CandidateCount);
        Assert.Equal(TwoCandidates, two.Candidates);
        Assert.Equal(OblivionPspNamePlaces.None, two.Places);
        Assert.Equal("abcdz", one?.Name);
    }

    /// <summary>
    ///     The floor is 5: pHT1 (4 characters, whose key 003EA7BD it gives, m1-m7.txt line 58) names nothing, Scamp (5,
    ///     0615E674, line 60) is named. Catches a floor of 4 or less, and one of 6 or more.
    /// </summary>
    [Fact]
    public void RunsUnderFiveCharacters_AreIgnored()
    {
        var names = PackOnly("\0pHT1\0Scamp\0", FloorKeys);

        Assert.Null(names.For(0x003EA7BD));
        Assert.Equal("Scamp", names.For(ScampKey)?.Name);
    }

    /// <summary>
    ///     The bytes next to the three ranges and the underscore end a run: @ and [ beside A to Z, the backtick and {
    ///     beside a to z, / and : beside 0 to 9, ^ and the backtick beside the underscore. Catches a range one byte too
    ///     wide at either end (the run would be longer and hash to another key).
    /// </summary>
    [Theory]
    [InlineData("@Scamp[")]
    [InlineData("`Scamp{")]
    [InlineData("/Scamp:")]
    [InlineData("^Scamp`")]
    public void TheBytesBesideTheNameRanges_EndARun(string pack)
    {
        Assert.Equal("Scamp", PackOnly(pack, ScampKeys).For(ScampKey)?.Name);
    }

    /// <summary>
    ///     Only a MAXIMAL run is hashed: Hub2_Malif_s1 inside xHub2_Malif_s1 and Hub2_Malif_s1x names nothing. Catches a
    ///     search that tests the hash at every byte of a run (the slip of an incremental hash) and one that starts runs
    ///     inside runs.
    /// </summary>
    [Fact]
    public void ANameInsideALongerRun_IsNoName()
    {
        var names = PackOnly("\0xHub2_Malif_s1\0Hub2_Malif_s1x\0", HubKeys);

        Assert.Null(names.For(HubKey));
    }

    /// <summary>
    ///     64 characters are hashed; a run of 65 is skipped whole: with the keys of the whole 65 and of its first 64 in the
    ///     table, neither is named. Catches an off-by-one at 64 and a search that cuts a long run into 64 and the rest.
    /// </summary>
    [Fact]
    public void TheLongestName_Is64Characters()
    {
        var name64 = "A" + new string('b', 62) + "Z";
        var name65 = name64 + "q";
        var key64 = OblivionPspKeyHash.KeyOf(OblivionPspKeyRule.AddFold31, name64);
        var key65 = OblivionPspKeyHash.KeyOf(OblivionPspKeyRule.AddFold31, name65);
        uint[] keys = [key64, key65];

        var at64 = PackOnly("\0" + name64 + "\0", keys);
        var at65 = PackOnly("\0" + name65 + "\0", keys);

        Assert.Equal(name64, at64.For(key64)?.Name);
        Assert.Null(at65.For(key64));
        Assert.Null(at65.For(key65));
    }

    /// <summary>
    ///     Chunk edges (chunks of 8): a name on the source's last bytes (a run that ends at the source's end must be
    ///     closed); a name ending on a chunk's last byte; a name starting on a chunk's first byte after a separator
    ///     (named) and after a name character (not named: the run is xScamp); Demo3_AC1_TW2_CH3_S1 (00B2FA28,
    ///     PSP-CONV/measure/key-names-pack-2007-4-27.txt line 51) across three chunks. Catches run state dropped at a chunk
    ///     start and a last run never closed.
    /// </summary>
    [Fact]
    public void Runs_CrossChunkEdges()
    {
        Assert.NotEqual(ScampKey, OblivionPspKeyHash.KeyOf(OblivionPspKeyRule.AddFold31, "xScamp"));

        Assert.Equal("Hub2_Malif_s1", PackOnly("\0\0Hub2_Malif_s1", HubKeys, 8).For(HubKey)?.Name);
        Assert.Equal("Scamp", PackOnly("\0\0\0Scamp\0\0\0\0\0\0\0\0", ScampKeys, 8).For(ScampKey)?.Name);
        Assert.Equal("Scamp", PackOnly("\0\0\0\0\0\0\0\0Scamp\0", ScampKeys, 8).For(ScampKey)?.Name);
        Assert.Null(PackOnly("\0\0\0\0\0\0\0xScamp\0", ScampKeys, 8).For(ScampKey));
        Assert.Equal("Demo3_AC1_TW2_CH3_S1",
            PackOnly("\0Demo3_AC1_TW2_CH3_S1\0", DemoKeys, 8).For(DemoKey)?.Name);
    }

    /// <summary>
    ///     A 70-character run across chunks, a separator, then Hub2_Malif_s1: the second is named. Catches an over-long
    ///     mark that is never cleared (every later name lost).
    /// </summary>
    [Fact]
    public void AfterAnOverLongRun_TheNextNameIsFound()
    {
        var names = PackOnly(new string('q', 70) + "\0Hub2_Malif_s1\0", HubKeys, 8);

        Assert.Equal("Hub2_Malif_s1", names.For(HubKey)?.Name);
    }

    /// <summary>
    ///     The boot file is a second place: a name only there names the key (BootFile); in both places it is one name
    ///     (Pack | BootFile); abcdz in the pack and abceY in the boot file name nothing; a pack that ends in Hub2_ and a boot
    ///     file that starts with Malif_s1 do not join into Hub2_Malif_s1; and boot bytes whose state is not Read are not
    ///     searched. Catches a search of the pack only, places not merged, and a run carried from one source to the next.
    /// </summary>
    [Fact]
    public void TheBootFile_IsASecondPlace()
    {
        var abKey = OblivionPspKeyHash.KeyOf(OblivionPspKeyRule.AddFold31, "abcdz");
        uint[] abKeys = [abKey];

        var bootOnly = WithBoot("\0", "\0Hub2_Malif_s1\0", HubKeys);
        var both = WithBoot("\0Hub2_Malif_s1\0", "\0Hub2_Malif_s1\0", HubKeys);
        var split = WithBoot("abcdz", "abceY", abKeys);
        var joined = WithBoot("\0Hub2_", "Malif_s1\0", HubKeys);
        var notRead = OblivionPspStringNames.ScanBytes(OblivionPspStringFixtures.Ascii("\0"),
            OblivionPspStringFixtures.Ascii("\0Hub2_Malif_s1\0"), OblivionPspBootFileState.Absent, null,
            OblivionPspKeyRule.AddFold31, HubKeys, 1024);

        Assert.Equal(OblivionPspNamePlaces.BootFile, bootOnly.For(HubKey)?.Places);
        Assert.Equal("Hub2_Malif_s1", bootOnly.For(HubKey)?.Name);
        Assert.Equal(OblivionPspBootFileState.Read, bootOnly.BootState);
        Assert.Equal("EBOOT.BIN", bootOnly.BootName);
        Assert.Equal(OblivionPspNamePlaces.Pack | OblivionPspNamePlaces.BootFile, both.For(HubKey)?.Places);
        Assert.Equal(1, both.For(HubKey)?.CandidateCount);
        Assert.Null(split.For(abKey)?.Name);
        Assert.Equal(2, split.For(abKey)?.CandidateCount);
        Assert.Null(joined.For(HubKey));
        Assert.Null(notRead.For(HubKey));
    }

    /// <summary>
    ///     Nine names of one key: the count stops at 9 ("more than 8") and the list holds the first 8 FOUND, in ordinal
    ///     order (the ninth found, abcdz, is not listed though it sorts first). Catches an unbounded list, a list of the
    ///     first 8 in sort order, and an unsorted list.
    /// </summary>
    [Fact]
    public void NineNamesOfOneKey_AreCountedToNine_AndEightAreListed()
    {
        var key = OblivionPspKeyHash.KeyOf(OblivionPspKeyRule.AddFold31, NineNames[0]);
        Assert.All(NineNames, name => Assert.Equal(key, OblivionPspKeyHash.KeyOf(OblivionPspKeyRule.AddFold31, name)));
        uint[] keys = [key];

        var found = PackOnly(string.Join(' ', NineNames), keys).For(key);

        Assert.NotNull(found);
        Assert.Null(found.Name);
        Assert.Equal(OblivionPspStringNames.CandidateCountLimit, found.CandidateCount);
        Assert.Equal(FirstEightFoundInOrdinalOrder, found.Candidates);
    }

    /// <summary>
    ///     The member's own fold: net_waiting is the June key 09B4BFEB by the exclusive-or fold (j1-j3.txt line 9) and is
    ///     named with that rule, not with the add fold. Catches a search that always hashes with the later builds' rule.
    /// </summary>
    [Fact]
    public void TheSearch_UsesTheMembersFold()
    {
        var pack = OblivionPspStringFixtures.Ascii("\0net_waiting\0");

        var june = OblivionPspStringNames.ScanBytes(pack, ReadOnlySpan<byte>.Empty, OblivionPspBootFileState.NoInstall,
            null, OblivionPspKeyRule.XorFold32, NetWaitingKeys, 1024);
        var later = OblivionPspStringNames.ScanBytes(pack, ReadOnlySpan<byte>.Empty,
            OblivionPspBootFileState.NoInstall, null, OblivionPspKeyRule.AddFold31, NetWaitingKeys, 1024);

        Assert.Equal("net_waiting", june.For(NetWaitingJuneKey)?.Name);
        Assert.Equal(OblivionPspKeyRule.XorFold32, june.Rule);
        Assert.Null(later.For(NetWaitingJuneKey));
    }

    /// <summary>
    ///     An empty key set returns at once and reads nothing: on a pack whose file is gone it still answers, while one key
    ///     on the same source reads and fails. Catches a search that reads before it looks at the keys.
    /// </summary>
    [Fact]
    public void AnEmptyKeySet_ReadsNothing()
    {
        var path = Path.Combine(_root, "GR.ARC");
        File.WriteAllBytes(path, OblivionPspFixtures.Pack(("Rhalta_2", Filler)));
        using var pack = OblivionPspPackSource.OpenFile(path);
        File.Delete(path);
        var token = TestContext.Current.CancellationToken;

        var none = OblivionPspStringNames.Scan(pack, OblivionPspKeyRule.AddFold31, NoKeys, token);

        Assert.Equal(0, none.NamedKeys);
        Assert.Equal(0L, none.PackBytes);
        Assert.ThrowsAny<IOException>(() => OblivionPspStringNames.Scan(pack, OblivionPspKeyRule.AddFold31, RhaltaKeys,
            token));
    }

    /// <summary>
    ///     Through a pack file: a name stored only in the pack's NAME TABLE (the entry Rhalta_2, key 5CE6DEED, s1-s5.txt
    ///     line 40) names its key, so the whole file is searched, not only the members' payloads; a pack opened by itself
    ///     has no boot file; a cancelled token stops the search before its first chunk.
    /// </summary>
    [Fact]
    public void APackFile_IsSearchedWhole()
    {
        var path = Path.Combine(_root, "GR.ARC");
        File.WriteAllBytes(path, OblivionPspFixtures.Pack(("Rhalta_2", Filler)));
        using var pack = OblivionPspPackSource.OpenFile(path);

        var names = OblivionPspStringNames.Scan(pack, OblivionPspKeyRule.AddFold31, RhaltaKeys,
            TestContext.Current.CancellationToken);

        Assert.Equal("Rhalta_2", names.For(RhaltaKey)?.Name);
        Assert.Equal(OblivionPspNamePlaces.Pack, names.For(RhaltaKey)?.Places);
        Assert.Equal(OblivionPspBootFileState.NoInstall, names.BootState);
        Assert.Equal(new FileInfo(path).Length, names.PackBytes);
        Assert.Throws<OperationCanceledException>(() =>
            OblivionPspStringNames.Scan(pack, OblivionPspKeyRule.AddFold31, RhaltaKeys, new CancellationToken(true)));
    }

    /// <summary>
    ///     Through an install: a name stored only in EBOOT.BIN names its key (BootFile); without the boot file the key is
    ///     unnamed and the state Absent; the same tree as an ISO gives the same names and places; the tree's GR.ARC opened
    ///     by itself gives the pack's names only (NoInstall); with BOOT.BIN beside EBOOT.BIN a name only in BOOT.BIN is not
    ///     found; a name only in the firmware updater is not found; and a boot file over the bound is not searched.
    /// </summary>
    [Fact]
    public void AnInstall_SearchesItsBootFile()
    {
        var token = TestContext.Current.CancellationToken;
        var pack = OblivionPspFixtures.Pack(("Filler", Filler));
        var name = OblivionPspStringFixtures.Ascii("\0Hub2_Malif_s1\0");
        var withBoot = OblivionPspStringFixtures.Install(pack, eboot: name);
        var tree = OblivionPspStringFixtures.WriteTree(Path.Combine(_root, "tree"), withBoot);
        var bare = OblivionPspStringFixtures.WriteTree(Path.Combine(_root, "bare"),
            OblivionPspStringFixtures.Install(pack));
        var shadowed = OblivionPspStringFixtures.WriteTree(Path.Combine(_root, "shadowed"),
            OblivionPspStringFixtures.Install(pack, eboot: OblivionPspStringFixtures.Ascii("eboot"), bootBin: name));
        var updater = OblivionPspStringFixtures.WriteTree(Path.Combine(_root, "updater"),
            OblivionPspStringFixtures.Install(pack, updateEboot: name));
        var image = Path.Combine(_root, "tree.iso");
        File.WriteAllBytes(image, BosLevelSceneDiscFixture.Build(withBoot));

        var fromTree = ScanInstall(tree, token);
        var fromBare = ScanInstall(bare, token);
        var fromImage = ScanInstall(image, token);
        var fromShadowed = ScanInstall(shadowed, token);
        var fromUpdater = ScanInstall(updater, token);
        OblivionPspStringNames fromPackAlone;
        using (var alone = OblivionPspPackSource.OpenFile(OblivionPspStringFixtures.PackFile(tree)))
        {
            fromPackAlone = OblivionPspStringNames.Scan(alone, OblivionPspKeyRule.AddFold31, HubKeys, token);
        }

        OblivionPspStringNames fromTooLarge;
        using (var install = OblivionPspPackSource.OpenInstall(ArchiveReader.Opener, tree))
        {
            Assert.NotNull(install);
            fromTooLarge = OblivionPspStringNames.Scan(install, install.ReadBootFile(4), OblivionPspKeyRule.AddFold31,
                HubKeys, token);
        }

        Assert.Equal(OblivionPspNamePlaces.BootFile, fromTree.For(HubKey)?.Places);
        Assert.Equal("EBOOT.BIN", fromTree.BootName);
        Assert.Null(fromBare.For(HubKey));
        Assert.Equal(OblivionPspBootFileState.Absent, fromBare.BootState);
        Assert.Equal("Hub2_Malif_s1", fromImage.For(HubKey)?.Name);
        Assert.Equal(OblivionPspNamePlaces.BootFile, fromImage.For(HubKey)?.Places);
        Assert.Equal(OblivionPspBootFileState.Read, fromImage.BootState);
        Assert.Null(fromPackAlone.For(HubKey));
        Assert.Equal(OblivionPspBootFileState.NoInstall, fromPackAlone.BootState);
        Assert.Null(fromShadowed.For(HubKey));
        Assert.Null(fromUpdater.For(HubKey));
        Assert.Null(fromTooLarge.For(HubKey));
        Assert.Equal(OblivionPspBootFileState.TooLarge, fromTooLarge.BootState);
        Assert.Equal("names from the pack only: the install holds no PSP_GAME/SYSDIR/EBOOT.BIN or BOOT.BIN",
            OblivionPspStringDatabases.ScopeOf(fromBare));
        Assert.Equal("names from the pack only: the boot file is 15 bytes and the reader stops at 16 MiB",
            OblivionPspStringDatabases.ScopeOf(fromTooLarge));
    }

    private static OblivionPspStringNames PackOnly(string pack, uint[] keys, int chunkBytes = 1024)
    {
        return OblivionPspStringNames.ScanBytes(OblivionPspStringFixtures.Ascii(pack), ReadOnlySpan<byte>.Empty,
            OblivionPspBootFileState.NoInstall, null, OblivionPspKeyRule.AddFold31, keys, chunkBytes);
    }

    private static OblivionPspStringNames WithBoot(string pack, string boot, uint[] keys)
    {
        return OblivionPspStringNames.ScanBytes(OblivionPspStringFixtures.Ascii(pack),
            OblivionPspStringFixtures.Ascii(boot), OblivionPspBootFileState.Read, "EBOOT.BIN",
            OblivionPspKeyRule.AddFold31, keys, 1024);
    }

    private static OblivionPspStringNames ScanInstall(string root, CancellationToken token)
    {
        using var pack = OblivionPspPackSource.OpenInstall(ArchiveReader.Opener, root);
        Assert.NotNull(pack);
        return OblivionPspStringNames.Scan(pack, OblivionPspKeyRule.AddFold31, HubKeys, token);
    }
}
