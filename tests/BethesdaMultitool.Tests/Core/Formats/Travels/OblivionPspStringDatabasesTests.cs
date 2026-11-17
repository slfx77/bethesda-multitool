using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     Which string database member of a pack is read, what the others become, the statuses that say so, and the name
///     cache. Packs are written by <see cref="OblivionPspFixtures.Pack" />, members by <see cref="OblivionPspStringFixtures" />.
/// </summary>
public sealed class OblivionPspStringDatabasesTests : IDisposable
{
    private const string Us = "English__United_States_.sdb";
    private const string Britain = "English__Britain_.sdb";
    private const string French = "French__Standard_.sdb";
    private const string German = "German__Standard_.sdb";
    private const string Italian = "Italian.sdb";
    private const string Spanish = "Spanish__Traditional_Sort_.sdb";
    private const uint HubKey = 0x01E0D3BC;
    private const uint CarriageReturnKey = 0x7FE7DA64;

    private static readonly string[] RetailOrder = [Britain, Us, French, German, Italian, Spanish];
    private static readonly uint[] HubKeys = [HubKey];

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bmt-psp-sdbs-{Guid.NewGuid():N}");

    public OblivionPspStringDatabasesTests()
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

    /// <summary>
    ///     Six identical languages in the retail table order (Britain first): the United States file is read, the five
    ///     others are identical to it and say so by its name. A reader that takes the first .sdb in table order reads
    ///     Britain.
    /// </summary>
    [Fact]
    public void SixIdenticalLanguages_ReadTheUnitedStatesFile()
    {
        var sdb = Later("line one");
        var entries = RetailOrder.Select(name => (name, sdb)).Append(Quests()).ToArray();
        using var pack = OpenPack("six", entries);

        var databases = LoadFresh(pack);

        Assert.Equal(RetailOrder, databases.Members.Select(static member => member.Entry.Name));
        var read = Assert.Single(databases.Members, static member => member.State == OblivionPspStringMemberState.Read);
        Assert.Equal(Us, read.Entry.Name);
        Assert.Same(read.Database, databases.Read);
        Assert.Equal(
            "read: 2 keys (ascending), 2 heap strings, 1 named (names from the pack only: this input has no boot file); " +
            "the OPST records", read.Status);
        Assert.All(databases.Members.Where(static member => member.Entry.Name != Us), static member =>
        {
            Assert.Equal(OblivionPspStringMemberState.IdenticalToRead, member.State);
            Assert.Equal("identical to " + Us, member.Status);
            Assert.Null(member.Database);
        });
        Assert.Equal("Hub2_Malif_s1", databases.Names?.For(HubKey)?.Name);
    }

    /// <summary>
    ///     Without the United States file the first .sdb that parses is read, and the others name THAT file. A status that
    ///     always names the United States file is untrue here.
    /// </summary>
    [Fact]
    public void WithoutTheUnitedStatesFile_TheFirstParsingFileIsRead()
    {
        var sdb = Later("line one");
        using var pack = OpenPack("britain", (Britain, sdb), (German, sdb));

        var databases = LoadFresh(pack);

        Assert.Equal(OblivionPspStringMemberState.Read, databases.Members[0].State);
        Assert.Equal("identical to " + Britain, databases.Members[1].Status);
    }

    /// <summary>
    ///     A United States file that is refused (version 3) is not read; the next .sdb that parses is, in table order, and
    ///     the others name it. The refusal is the member's status, reason only.
    /// </summary>
    [Fact]
    public void ARefusedUnitedStatesFile_GivesWayToTheNextThatParses()
    {
        var sdb = Later("line one");
        var version3 = OblivionPspStringFixtures.Sdb(3, [(HubKey, 0)], OblivionPspStringFixtures.Heap("x"));
        using var pack = OpenPack("refused", (Britain, sdb), (Us, version3), (German, sdb));

        var databases = LoadFresh(pack);

        Assert.Equal(OblivionPspStringMemberState.Read, databases.Members[0].State);
        Assert.Equal(OblivionPspStringMemberState.Refused, databases.Members[1].State);
        Assert.Equal("refused: its version is 3; only version 2 is known (every retail database).",
            databases.Members[1].Status);
        Assert.Equal("identical to " + Britain, databases.Members[2].Status);
    }

    /// <summary>
    ///     A language with another text of the same length differs (a comparison by size calls it identical), and so
    ///     does one with the same keys and texts plus a string no key names (a comparison of the keys' texts calls it
    ///     identical): the rule compares bytes, and counts the keys and texts.
    /// </summary>
    [Fact]
    public void ADifferentLanguage_IsReportedNotRead()
    {
        var us = Later("line one");
        var french = Later("line two");
        var extra = OblivionPspStringFixtures.Sdb(2, [(HubKey, 0), (CarriageReturnKey, 9)],
            OblivionPspStringFixtures.Heap("line one", "\r", "extra"));
        Assert.Equal(us.Length, french.Length);
        using var pack = OpenPack("differs", (French, french), (German, extra), (Us, us));

        var databases = LoadFresh(pack);

        Assert.Equal(OblivionPspStringMemberState.Differs, databases.Members[0].State);
        Assert.Equal(
            "differs from English__United_States_.sdb: 2 keys (2 in common, 1 common keys with another text); " +
            "not shown as records", databases.Members[0].Status);
        Assert.Equal(
            "differs from English__United_States_.sdb: 2 keys (2 in common, 0 common keys with another text); " +
            "not shown as records", databases.Members[1].Status);
        Assert.Equal("line one", databases.Read?.Find(HubKey)?.Text);
    }

    /// <summary>
    ///     At most 64 members are read and compared; the 65th is not compared and says so. A reader without the bound reads
    ///     every member a hostile pack names.
    /// </summary>
    [Fact]
    public void MoreThan64Members_AreNotAllCompared()
    {
        var sdb = Later("line one");
        var entries = Enumerable.Range(0, 65).Select(i => ($"S{i:D2}.sdb", sdb)).ToArray();
        using var pack = OpenPack("many", entries);

        var databases = LoadFresh(pack);

        Assert.Equal(65, databases.Members.Count);
        Assert.Equal(OblivionPspStringMemberState.Read, databases.Members[0].State);
        Assert.Equal(63, databases.Members.Count(static member =>
            member.State == OblivionPspStringMemberState.IdenticalToRead));
        Assert.Equal(OblivionPspStringMemberState.Refused, databases.Members[64].State);
        Assert.Equal("not compared: the pack holds more than 64 string databases", databases.Members[64].Status);
    }

    /// <summary>
    ///     The June form: a pack with only String.db reads it with the exclusive-or fold (net_waiting names 09B4BFEB,
    ///     j1-j3.txt line 9) and states its stored order. A pack with both forms reads the .sdb and leaves String.db
    ///     unread. Catches a reader of .sdb members only and one that reads both forms.
    /// </summary>
    [Fact]
    public void TheJuneForm_IsReadWhereNoSdbExists()
    {
        var june = OblivionPspStringFixtures.Database((0xF3A72074, "MAIN MENU"), (0x09B4BFEB, "WAITING"));
        using var junePack = OpenPack("june", (OblivionPspKeyHash.JuneMemberName, june),
            ("Menus", OblivionPspStringFixtures.Ascii("\0net_waiting\0")));
        using var bothPack = OpenPack("both", (OblivionPspKeyHash.JuneMemberName, june), (Us, Later("line one")));

        var fromJune = LoadFresh(junePack);
        var fromBoth = LoadFresh(bothPack);

        Assert.Equal(OblivionPspKeyRule.XorFold32, fromJune.Read?.Rule);
        Assert.Equal(
            "read: 2 keys (stored order, 1 descents), 2 heap strings, 1 named (names from the pack only: this input has " +
            "no boot file); the OPST records", fromJune.Members[0].Status);
        Assert.Equal("net_waiting", fromJune.Names?.For(0x09B4BFEB)?.Name);
        Assert.Equal(OblivionPspStringMemberState.NotRead, fromBoth.Members[0].State);
        Assert.Equal("not read: this pack holds .sdb databases", fromBoth.Members[0].Status);
        Assert.Equal(OblivionPspStringMemberState.Read, fromBoth.Members[1].State);
    }

    /// <summary>
    ///     The size bound holds per member: with a bound of 64 a 64-byte member is read and a 66-byte one refused with
    ///     R0's text. An off-by-one, or a load that ignores its bound, fails one of the two. That the entry's size is
    ///     checked BEFORE its read is not shown: a check after the read gives the same status.
    /// </summary>
    [Fact]
    public void TheSizeBound_IsCheckedPerMember()
    {
        var fits = OblivionPspStringFixtures.Database((1, new string('a', 23)));
        var over = OblivionPspStringFixtures.Database((1, new string('a', 24)));
        Assert.Equal((64, 66), (fits.Length, over.Length));
        using var pack = OpenPack("bound", (Us, fits), (French, over));

        var databases = OblivionPspStringDatabases.Load(pack, new OblivionPspStringNameCache(), 64,
            TestContext.Current.CancellationToken);

        Assert.Equal(OblivionPspStringMemberState.Read, databases.Members[0].State);
        Assert.Equal(
            "refused: it is 66 bytes; the largest retail database is 169,096 bytes and the reader stops at 4 MiB.",
            databases.Members[1].Status);
    }

    /// <summary>A pack without a string database, or whose every member is refused, has no read database and no names.</summary>
    [Fact]
    public void NoDatabase_MeansNoNames()
    {
        using var none = OpenPack("none", Quests());
        using var refused = OpenPack("allrefused", (Us, OblivionPspStringFixtures.Sdb(3, [(1, 0)],
            OblivionPspStringFixtures.Heap("x"))));

        var fromNone = LoadFresh(none);
        var fromRefused = LoadFresh(refused);

        Assert.Empty(fromNone.Members);
        Assert.Null(fromNone.Read);
        Assert.Null(fromNone.Names);
        Assert.Single(fromRefused.Members);
        Assert.Null(fromRefused.Read);
        Assert.Null(fromRefused.Names);
    }

    /// <summary>
    ///     The read status carries the names' scope: an install with EBOOT.BIN names the boot file; the same tree's GR.ARC
    ///     opened by itself says it has none. A status that leaves the scope out cannot tell the two apart.
    /// </summary>
    [Fact]
    public void TheReadStatus_CarriesTheScope()
    {
        var tree = Tree("scope", OblivionPspStringFixtures.Ascii("\0nothing\0"));

        using var install = OblivionPspPackSource.OpenInstall(ArchiveReader.Opener, tree);
        using var alone = OblivionPspPackSource.OpenFile(OblivionPspStringFixtures.PackFile(tree));
        Assert.NotNull(install);

        Assert.Equal(
            "read: 2 keys (ascending), 2 heap strings, 1 named (names from the pack and EBOOT.BIN); the OPST records",
            LoadFresh(install).Members[0].Status);
        Assert.Contains("(names from the pack only: this input has no boot file)", LoadFresh(alone).Members[0].Status,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     A read member without keys searches nothing, and its status says that instead of a boot file state: for an
    ///     install with EBOOT.BIN, "this input has no boot file" would be untrue.
    /// </summary>
    [Fact]
    public void AMemberWithoutKeys_SaysNothingWasSearched()
    {
        var empty = OblivionPspStringFixtures.Sdb(2, Array.Empty<(uint Key, uint Offset)>(), Array.Empty<byte>());
        var tree = OblivionPspStringFixtures.WriteTree(Path.Combine(_root, "nokeys"),
            OblivionPspStringFixtures.Install(OblivionPspFixtures.Pack((Us, empty)),
                eboot: OblivionPspStringFixtures.Ascii("\0Hub2_Malif_s1\0")));

        using var install = OblivionPspPackSource.OpenInstall(ArchiveReader.Opener, tree);
        Assert.NotNull(install);

        Assert.Equal(
            "read: 0 keys (ascending), 0 heap strings, 0 named (no key to name: neither the pack nor a boot file was " +
            "searched); the OPST records", LoadFresh(install).Members[0].Status);
    }

    /// <summary>
    ///     A .sdb key above 0x7FFFFFFF can have no name (the later builds' fold never gives one) and the read status says
    ///     so after the key order; the June form, whose keys are full 32-bit values, carries no such clause. Catches a
    ///     status without the clause and one that states it for String.db.
    /// </summary>
    [Fact]
    public void TheReadStatus_StatesKeysAboveTheMask_ForASdbOnly()
    {
        var rows = OblivionPspStringFixtures.Database((0x7FFFFFFF, "low"), (0x80000000, "high"));
        using var later = OpenPack("above", (Us, rows));
        using var june = OpenPack("abovejune", (OblivionPspKeyHash.JuneMemberName, rows));

        Assert.Equal(
            "read: 2 keys (ascending), 1 keys above 0x7FFFFFFF (no name possible), 2 heap strings, 0 named (names from " +
            "the pack only: this input has no boot file); the OPST records", LoadFresh(later).Members[0].Status);
        Assert.Equal(
            "read: 2 keys (ascending), 2 heap strings, 0 named (names from the pack only: this input has no boot file); " +
            "the OPST records", LoadFresh(june).Members[0].Status);
    }

    /// <summary>
    ///     The cache, on its own instance: two loads of one install share one search; a pack whose last write time moves
    ///     a day gets a new one; the same pack opened by OpenFile and by OpenInstall gets two (their boot files differ).
    ///     Catches no cache, and a key without the host file's time or the boot file's state.
    /// </summary>
    [Fact]
    public void TheCache_SharesASearch_OnlyForTheSameInputs()
    {
        var tree = Tree("cache", OblivionPspStringFixtures.Ascii("\0Hub2_Malif_s1\0"));
        var packFile = OblivionPspStringFixtures.PackFile(tree);
        var cache = new OblivionPspStringNameCache();

        var first = LoadInstall(tree, cache);
        var second = LoadInstall(tree, cache);
        OblivionPspStringNames? alone;
        using (var pack = OblivionPspPackSource.OpenFile(packFile))
        {
            alone = Load(pack, cache).Names;
        }

        File.SetLastWriteTimeUtc(packFile, File.GetLastWriteTimeUtc(packFile).AddDays(1));
        var moved = LoadInstall(tree, cache);

        Assert.NotNull(first);
        Assert.Same(first, second);
        Assert.NotNull(alone);
        Assert.NotSame(first, alone);
        Assert.Equal(OblivionPspBootFileState.NoInstall, alone.BootState);
        Assert.Equal(OblivionPspBootFileState.Read, first.BootState);
        Assert.NotSame(first, moved);
    }

    /// <summary>
    ///     A cancelled load throws and stores nothing: a live load afterwards searches and finds the name. And a search
    ///     that throws inside the cache stores nothing for its key. Catches a cache built on a lazy value that keeps the
    ///     exception.
    /// </summary>
    [Fact]
    public void ACancelledLoad_StoresNothing()
    {
        var tree = Tree("cancel", OblivionPspStringFixtures.Ascii("\0Hub2_Malif_s1\0"));
        var cache = new OblivionPspStringNameCache();
        var key = CacheKey(0);
        var names = OblivionPspStringNames.ScanBytes(ReadOnlySpan<byte>.Empty, ReadOnlySpan<byte>.Empty,
            OblivionPspBootFileState.NoInstall, null, OblivionPspKeyRule.AddFold31, HubKeys, 1024);

        using (var pack = OblivionPspPackSource.OpenInstall(ArchiveReader.Opener, tree))
        {
            Assert.NotNull(pack);
            Assert.Throws<OperationCanceledException>(() => OblivionPspStringDatabases.Load(pack, cache,
                OblivionPspStringDatabase.MaximumMemberBytes, new CancellationToken(true)));
        }

        Assert.Throws<OperationCanceledException>(() =>
            cache.GetOrScan(key, static () => throw new OperationCanceledException()));

        Assert.Equal(1, LoadInstall(tree, cache)?.NamedKeys);
        Assert.Same(names, cache.GetOrScan(key, () => names));
    }

    /// <summary>
    ///     Least recently used goes out: with six stored and the first touched again, a seventh evicts the second, not the
    ///     first. Catches no bound, and a bound that evicts the oldest stored instead of the least recently used.
    /// </summary>
    [Fact]
    public void TheCache_EvictsTheLeastRecentlyUsed()
    {
        var cache = new OblivionPspStringNameCache();
        var scans = new int[OblivionPspStringNameCache.Capacity + 1];
        for (var i = 0; i < OblivionPspStringNameCache.Capacity; i++)
        {
            Store(cache, i, scans);
        }

        Store(cache, 0, scans);
        Store(cache, OblivionPspStringNameCache.Capacity, scans);
        Store(cache, 0, scans);
        Store(cache, 1, scans);

        Assert.Equal(1, scans[0]);
        Assert.Equal(2, scans[1]);
    }

    private static void Store(OblivionPspStringNameCache cache, int index, int[] scans)
    {
        cache.GetOrScan(CacheKey(index), () =>
        {
            scans[index]++;
            return OblivionPspStringNames.ScanBytes(ReadOnlySpan<byte>.Empty, ReadOnlySpan<byte>.Empty,
                OblivionPspBootFileState.NoInstall, null, OblivionPspKeyRule.AddFold31, HubKeys, 1024);
        });
    }

    private static OblivionPspStringNameCache.Key CacheKey(int index)
    {
        return new OblivionPspStringNameCache.Key($"host{index}", 1, DateTime.UnixEpoch, "pack", "directory", "member",
            OblivionPspKeyRule.AddFold31, OblivionPspBootFileState.NoInstall, null, string.Empty);
    }

    /// <summary>The later form of two keys: 01E0D3BC (Hub2_Malif_s1) with <paramref name="text" />, and 7FE7DA64 "\r".</summary>
    private static byte[] Later(string text)
    {
        return OblivionPspStringFixtures.Database((HubKey, text), (CarriageReturnKey, "\r"));
    }

    /// <summary>A member that stores the name Hub2_Malif_s1 as plain ASCII, as Quests does.</summary>
    private static (string Name, byte[] Data) Quests()
    {
        return ("Quests", OblivionPspStringFixtures.Ascii("\0Hub2_Malif_s1\0"));
    }

    private static OblivionPspStringDatabases LoadFresh(OblivionPspPackSource pack)
    {
        return Load(pack, new OblivionPspStringNameCache());
    }

    private static OblivionPspStringDatabases Load(OblivionPspPackSource pack, OblivionPspStringNameCache cache)
    {
        return OblivionPspStringDatabases.Load(pack, cache, OblivionPspStringDatabase.MaximumMemberBytes,
            TestContext.Current.CancellationToken);
    }

    private static OblivionPspStringNames? LoadInstall(string tree, OblivionPspStringNameCache cache)
    {
        using var pack = OblivionPspPackSource.OpenInstall(ArchiveReader.Opener, tree);
        Assert.NotNull(pack);
        return Load(pack, cache).Names;
    }

    private OblivionPspPackSource OpenPack(string name, params (string Name, byte[] Data)[] entries)
    {
        var path = Path.Combine(_root, name + ".arc");
        File.WriteAllBytes(path, OblivionPspFixtures.Pack(entries));
        return OblivionPspPackSource.OpenFile(path);
    }

    /// <summary>A tree: the pack (Quests holding <paramref name="quests" />, then the United States file) and EBOOT.BIN.</summary>
    private string Tree(string name, byte[] quests)
    {
        var pack = OblivionPspFixtures.Pack(("Quests", quests), (Us, Later("line one")));
        return OblivionPspStringFixtures.WriteTree(Path.Combine(_root, name),
            OblivionPspStringFixtures.Install(pack, eboot: OblivionPspStringFixtures.Ascii("\0Hub2_Malif_s1\0")));
    }
}
