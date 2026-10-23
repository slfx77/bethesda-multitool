using System.Text;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Vfs;

/// <summary>
///     The Xbox 360 Oblivion layout in miniature: no archive at the top of <c>Data</c>, <c>Data\Meshes\a.bsa</c> and
///     its byte-identical twin <c>Data2\Meshes\a.bsa</c>, <c>Data2\Voices Dialogue\b.bsa</c>, loose movies in both
///     folders (<c>Data2\Video\x.bik</c> only in Data2, <c>Data\Video\y.bik</c> only in Data, and
///     <c>Video\same.bik</c> in both with different bytes), and an <c>Oblivion.ini</c> at the disc root whose
///     <c>sArchiveList</c> names b before a in lowercase (<c>D:\data2\..</c>) and whose cache list pairs
///     <c>Data</c> with <c>data2</c>. Both archives carry <c>meshes\shared\a.nif</c> with different bytes, so list
///     order is visible: alphabetical order, the PC rule, would return a's copy. Every test names the reading it rules
///     out.
/// </summary>
public sealed class ConsoleArchiveListTests : IDisposable
{
    private const string ListLine = @"sArchiveList=D:\data2\Voices Dialogue\b.bsa, D:\data\Meshes\a.bsa";

    private const string CacheLine =
        @"sEssentialFileCacheList=Data\Oblivion.esm|data2\Oblivion.esm, Data\Meshes\a.bsa|Data2\Meshes\a.bsa";

    private readonly string _workspace;
    private readonly string _disc;

    public ConsoleArchiveListTests()
    {
        _workspace = Path.Combine(Path.GetTempPath(), "console-archive-list-" + Guid.NewGuid().ToString("N"));
        _disc = Path.Combine(_workspace, "disc");
        Directory.CreateDirectory(_disc);
    }

    private string Data => Path.Combine(_disc, "Data");

    private string Data2 => Path.Combine(_disc, "Data2");

    private string MeshesArchive => Path.Combine(_disc, "Data", "Meshes", "a.bsa");

    private string VoicesArchive => Path.Combine(_disc, "Data2", "Voices Dialogue", "b.bsa");

    public void Dispose()
    {
        try
        {
            Directory.Delete(_workspace, true);
        }
        catch (IOException)
        {
            // Best-effort cleanup; leaked temp dirs are harmless.
        }
    }

    private static void WriteBsa(string path, params (string Entry, string Text)[] files)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var writer = BsaWriter.CreateWithAutoFlags(files.Select(static file => file.Entry));
        foreach (var (entry, text) in files)
        {
            writer.AddFile(entry, Encoding.ASCII.GetBytes(text));
        }

        writer.Write(path, TestContext.Current.CancellationToken);
    }

    private static void WriteText(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text, Encoding.ASCII);
    }

    private void WriteIni(params string[] lines)
    {
        File.WriteAllText(Path.Combine(_disc, ConsoleArchiveList.IniFileName), string.Join("\r\n", lines),
            Encoding.Latin1);
    }

    /// <summary>The retail ini's shape: a [General] cache list pairing Data with data2, then the list.</summary>
    private void WriteDiscIni()
    {
        WriteIni("[General]", CacheLine, "[Archive]", "bUseArchives=1", ListLine);
    }

    /// <summary>The two archives, a's Data2 twin, the loose movies and a placeholder master in Data; no ini.</summary>
    private void WriteDisc()
    {
        WriteBsa(MeshesArchive, (@"meshes\shared\a.nif", "from a"), (@"meshes\only\a.nif", "only a"),
            (@"textures\only\a.dds", "texture a"));
        Directory.CreateDirectory(Path.Combine(Data2, "Meshes"));
        File.Copy(MeshesArchive, Path.Combine(Data2, "Meshes", "a.bsa"));
        WriteBsa(VoicesArchive, (@"meshes\shared\a.nif", "from b"), (@"sound\voice\b.xma", "voice b"));
        File.WriteAllBytes(Path.Combine(Data, "Oblivion.esm"), "TES4"u8.ToArray());
        WriteText(Path.Combine(Data2, "Video", "x.bik"), "x from Data2");
        WriteText(Path.Combine(Data, "Video", "y.bik"), "y from Data");
        WriteText(Path.Combine(Data, "Video", "same.bik"), "same from Data");
        WriteText(Path.Combine(Data2, "Video", "same.bik"), "same from Data2");
    }

    /// <summary>
    ///     The first key of the first [Archive] section, ignoring case, split on commas and trimmed. Near misses: a
    ///     reader that takes the key from any section reads the [General] decoy, one that lets a later key or section
    ///     win reads the second list, and one that honors a commented line reads the third.
    /// </summary>
    [Fact]
    public void ReadArchiveListTakesTheFirstKeyOfTheFirstArchiveSection()
    {
        var text = string.Join("\n",
            "[General]",
            @"sArchiveList=D:\decoy.bsa",
            "[Archive]",
            @"; sArchiveList=D:\commented.bsa",
            "bUseArchives=1",
            @"  SARCHIVELIST = D:\data\a.bsa ,D:\data2\b.bsa  ",
            @"sArchiveList=D:\second-key.bsa",
            "[Archive]",
            @"sArchiveList=D:\second-section.bsa");

        var stored = ConsoleArchiveList.ReadArchiveList(text);

        Assert.NotNull(stored);
        Assert.Equal([@"D:\data\a.bsa", @"D:\data2\b.bsa"], stored);
        Assert.Null(ConsoleArchiveList.ReadArchiveList("[Archive]\nbUseArchives=1\n[General]\nsArchiveList=D:\\x.bsa"));
    }

    /// <summary>
    ///     The first [General] section's two cache lists pair a folder with the first folder of each other
    ///     alternative of an item that names it, ignoring case, each once, a leading <c>D:\</c> dropped. Near misses:
    ///     collecting every alternative's folder adds Elsewhere and Data4 (their item names no Data), keeping the
    ///     drive reads <c>D:</c> for Data3, a bare file name (<c>Oblivion.esm|Other.esm</c>) pairs nothing, and a
    ///     later [General] section's Data5 never counts.
    /// </summary>
    [Fact]
    public void ReadAlternatesTakesTheOtherFolderOfEachCacheListPair()
    {
        var text = string.Join("\n",
            "[General]",
            @"sEssentialFileCacheList=Data\Oblivion.esm|Data2\Oblivion.esm, Data\Music\x.xma, Oblivion.esm|Other.esm",
            @"sUnessentialFileCacheList=DATA\Meshes\a.bsa|D:\Data3\Meshes\a.bsa|data2\Meshes\a.bsa, " +
            @"Elsewhere\a|Data4\a",
            "[General]",
            @"sEssentialFileCacheList=Data\x|Data5\x");

        Assert.Equal(["Data2", "Data3"], ConsoleArchiveList.ReadAlternates(text, "data"));
        Assert.Equal(["Data", "Data3"], ConsoleArchiveList.ReadAlternates(text, "Data2"));
        Assert.Empty(ConsoleArchiveList.ReadAlternates(text, "Music"));
        Assert.Empty(ConsoleArchiveList.ReadAlternates("[Archive]\n" + @"sArchiveList=D:\data\a.bsa", "Data"));
    }

    /// <summary>
    ///     Data mounts its loose tree, then Data2's (the folder the cache list pairs with it), then b, then a: list
    ///     order, so b's copy of the shared path wins, and Data's loose copy of <c>video\same.bik</c> wins over
    ///     Data2's. Near misses: alphabetical order returns "from a"; Data2 before Data returns "same from Data2"; no
    ///     Data2 layer loses <c>video\x.bik</c>; a recursive <c>*.bsa</c> sweep from Data mounts a alone (b sits under
    ///     Data2), and one from the disc root adds a's Data2 twin.
    /// </summary>
    [Fact]
    public void OpenDataFolderMountsTheListedArchivesInListOrder()
    {
        WriteDisc();
        WriteDiscIni();

        using var layered = GameFileSystem.OpenDataFolder(Data);

        Assert.Equal(4, layered.Layers.Count);
        Assert.IsType<LooseFileSystem>(layered.Layers[0]);
        Assert.Equal(Data, layered.Layers[0].Label);
        Assert.IsType<LooseFileSystem>(layered.Layers[1]);
        Assert.Equal(Data2, layered.Layers[1].Label);
        Assert.Equal(VoicesArchive, layered.Layers[2].Label);
        Assert.Equal(MeshesArchive, layered.Layers[3].Label);
        Assert.Equal("from b", Encoding.ASCII.GetString(layered.TryReadAllBytes(@"meshes\shared\a.nif")!));
        Assert.Equal(VoicesArchive, layered.TryStat("meshes/shared/a.nif")!.Source);
        Assert.Equal("only a", Encoding.ASCII.GetString(layered.TryReadAllBytes(@"meshes\only\a.nif")!));
        Assert.Equal("voice b", Encoding.ASCII.GetString(layered.TryReadAllBytes(@"sound\voice\b.xma")!));
        Assert.Equal("x from Data2", Encoding.ASCII.GetString(layered.TryReadAllBytes(@"video\x.bik")!));
        Assert.Equal(Data2, layered.TryStat(@"video\x.bik")!.Source);
        Assert.Equal("same from Data", Encoding.ASCII.GetString(layered.TryReadAllBytes(@"video\same.bik")!));
        Assert.Equal(Data, layered.TryStat(@"video\same.bik")!.Source);
    }

    /// <summary>
    ///     The control: an ini whose [General] pairs nothing mounts no Data2 loose layer (three layers, not four), and
    ///     without loose files no alternate mounts either.
    /// </summary>
    [Fact]
    public void WithoutACacheListPairTheDataFolderAloneIsTheLooseRoot()
    {
        WriteDisc();
        WriteIni("[Archive]", ListLine);

        using var layered = GameFileSystem.OpenDataFolder(Data);
        using var archivesOnly = GameFileSystem.OpenDataFolder(Data, includeLooseFiles: false);

        Assert.Equal(3, layered.Layers.Count);
        Assert.Null(layered.TryReadAllBytes(@"video\x.bik"));
        Assert.Empty(ConsoleArchiveList.TryRead(Data)!.AlternateDataFolders);
        Assert.Equal([VoicesArchive, MeshesArchive], archivesOnly.Layers.Select(static layer => layer.Label));
    }

    /// <summary>
    ///     <c>D:\</c> is the directory holding the ini, and each entry and paired folder resolves ignoring case to the
    ///     spelling on disk: the stored <c>data2</c> comes back as <c>Data2</c>. The near miss, a plain join, keeps the
    ///     stored spelling (which Windows would still open, so only the ordinal comparison can tell).
    /// </summary>
    [Fact]
    public void EachEntryResolvesIgnoringCaseToTheSpellingOnDisk()
    {
        WriteDisc();
        WriteDiscIni();

        var listed = ConsoleArchiveList.TryRead(Data);

        Assert.NotNull(listed);
        Assert.Equal(_disc, listed.DiscRoot);
        Assert.Equal([@"D:\data2\Voices Dialogue\b.bsa", @"D:\data\Meshes\a.bsa"],
            listed.Entries.Select(static entry => entry.Stored));
        Assert.Equal([VoicesArchive, MeshesArchive], listed.Archives);
        Assert.Contains(Path.DirectorySeparatorChar + "Data2" + Path.DirectorySeparatorChar, listed.Archives[0],
            StringComparison.Ordinal);
        Assert.Equal([Data2], listed.AlternateDataFolders);
        Assert.True(listed.NamesDiscPaths);
        Assert.Empty(listed.Diagnostics);

        // The ini is found from the disc root too (D:\ is the directory itself there, which no cache list pairs), and
        // from nowhere else.
        var fromRoot = ConsoleArchiveList.TryRead(_disc);
        Assert.NotNull(fromRoot);
        Assert.Equal(listed.Archives, fromRoot.Archives);
        Assert.Empty(fromRoot.AlternateDataFolders);
        Assert.Null(ConsoleArchiveList.TryRead(Path.Combine(_disc, "Data", "Meshes")));
    }

    /// <summary>The control: without the ini the folder mounts what it mounted before, the loose tree alone.</summary>
    [Fact]
    public void WithoutTheIniTheFolderMountsNoArchive()
    {
        WriteDisc();

        using var layered = GameFileSystem.OpenDataFolder(Data);

        Assert.Null(ConsoleArchiveList.TryRead(Data));
        Assert.IsType<LooseFileSystem>(Assert.Single(layered.Layers));
        Assert.Null(layered.TryReadAllBytes(@"meshes\only\a.nif"));
        Assert.Null(layered.TryReadAllBytes(@"video\x.bik"));
    }

    /// <summary>
    ///     A folder with an archive at its top level, the PC layout, never reads the ini, even one beside it that
    ///     names archives and pairs Data2: it mounts its own loose tree and archive only (two layers, not five).
    /// </summary>
    [Fact]
    public void AFolderWithATopLevelArchiveIgnoresTheList()
    {
        WriteDisc();
        WriteDiscIni();
        var top = Path.Combine(Data, "top.bsa");
        WriteBsa(top, (@"meshes\top.nif", "top"));

        using var layered = GameFileSystem.OpenDataFolder(Data);

        Assert.Equal(2, layered.Layers.Count);
        Assert.Equal(top, layered.Layers[1].Label);
        Assert.Null(layered.TryReadAllBytes(@"meshes\only\a.nif"));
        Assert.Null(layered.TryReadAllBytes(@"video\x.bik"));
    }

    /// <summary>
    ///     Skipped entries are kept in order with their reason and the rest still mount: a file that is not there, an
    ///     empty entry, a path without the disc drive, a climb out of the disc (an <c>outside.bsa</c> waits one level
    ///     above it, so a resolver that follows <c>..</c> would mount it), and a second mention of a, spelled
    ///     differently, which mounts once; then a paired folder that is not on the disc (Data3).
    /// </summary>
    [Fact]
    public void SkippedEntriesAreReportedAndTheRestStillMount()
    {
        WriteDisc();
        WriteBsa(Path.Combine(_workspace, "outside.bsa"), (@"meshes\outside.nif", "outside"));
        WriteIni("[General]",
            @"sEssentialFileCacheList=Data\Oblivion.esm|Data3\Oblivion.esm",
            "[Archive]",
            @"sArchiveList=D:\data\Missing\c.bsa, , Oblivion - Misc.bsa, D:\..\outside.bsa, D:\data\Meshes\a.bsa, " +
            @"D:\DATA\meshes\A.BSA");

        var listed = ConsoleArchiveList.TryRead(Data);
        using var layered = GameFileSystem.OpenDataFolder(Data);

        Assert.NotNull(listed);
        Assert.Equal(6, listed.Entries.Count);
        Assert.Equal([MeshesArchive], listed.Archives);
        Assert.Empty(listed.AlternateDataFolders);
        Assert.Equal(6, listed.Diagnostics.Count);
        Assert.StartsWith(@"sArchiveList entry 1 'D:\data\Missing\c.bsa' names no file", listed.Diagnostics[0],
            StringComparison.Ordinal);
        Assert.StartsWith("sArchiveList entry 2 '' is empty", listed.Diagnostics[1], StringComparison.Ordinal);
        Assert.StartsWith(@"sArchiveList entry 3 'Oblivion - Misc.bsa' is not a D:\ path", listed.Diagnostics[2],
            StringComparison.Ordinal);
        Assert.StartsWith(@"sArchiveList entry 4 'D:\..\outside.bsa' names no file", listed.Diagnostics[3],
            StringComparison.Ordinal);
        Assert.StartsWith(@"sArchiveList entry 6 'D:\DATA\meshes\A.BSA' names an archive an earlier entry named",
            listed.Diagnostics[4], StringComparison.Ordinal);
        Assert.StartsWith("cache-list folder 'Data3' paired with 'Data' names no folder under", listed.Diagnostics[5],
            StringComparison.Ordinal);
        Assert.Equal(MeshesArchive, listed.Entries[5].Path);
        Assert.Equal(2, layered.Layers.Count);
        Assert.Null(layered.TryReadAllBytes(@"meshes\outside.nif"));
    }

    /// <summary>
    ///     A PC-style ini (relative entries, as a PC <c>Oblivion.ini</c> writes them) names no <c>D:\</c> path, so its
    ///     list is not the console's: every entry is skipped and <see cref="ConsoleArchiveList.NamesDiscPaths" /> is
    ///     false, which keeps its skips out of the warnings. Near miss: a test of the first entry alone calls a list
    ///     that opens with a relative entry and goes on with a disc path a PC list (the second ini).
    /// </summary>
    [Fact]
    public void ARelativeListNamesNoDiscPath()
    {
        WriteDisc();
        WriteIni("[Archive]", @"sArchiveList=Data\Oblivion - Meshes.bsa, Data\Oblivion - Textures.bsa");

        var pc = ConsoleArchiveList.TryRead(Data);

        Assert.NotNull(pc);
        Assert.False(pc.NamesDiscPaths);
        Assert.Empty(pc.Archives);
        Assert.Equal(2, pc.Diagnostics.Count);

        WriteIni("[Archive]", @"sArchiveList=Data\Oblivion - Meshes.bsa, D:\data\Meshes\a.bsa");
        var mixed = ConsoleArchiveList.TryRead(Data);

        Assert.NotNull(mixed);
        Assert.True(mixed.NamesDiscPaths);
        Assert.Equal([MeshesArchive], mixed.Archives);
    }

    /// <summary>
    ///     Discovery reads the list in its order, from Data and from the disc root (through its Data descent), names
    ///     Data as the folder it settled on and Data2 as the folder paired with it. Near miss: alphabetical order puts
    ///     a before b.
    /// </summary>
    [Fact]
    public void DiscoveryFindsTheListedArchivesInListOrderAndNamesTheDataFolder()
    {
        WriteDisc();
        WriteDiscIni();

        var fromData = BsaDiscovery.DiscoverInDirectory(Data);
        var fromRoot = BsaDiscovery.DiscoverInDirectory(_disc);

        foreach (var discovery in new[] { fromData, fromRoot })
        {
            Assert.Equal([VoicesArchive, MeshesArchive], discovery.MeshesBsaPaths);
            Assert.Equal([MeshesArchive], discovery.TexturesBsaPaths);
            Assert.Equal(Data, discovery.DataDirectory);
            Assert.Equal([Data2], discovery.AlternateDataDirectories);
        }
    }

    /// <summary>
    ///     The selected-source plan mounts Data, then Data2, as loose roots before the listed archives. Near misses:
    ///     the old rule took the first archive's directory, <c>Data2\Voices Dialogue</c>, as the loose root, and a
    ///     plan without the pair leaves Data2's movies out.
    /// </summary>
    [Fact]
    public void AssetSourceDiscoveryUsesTheDataFolderAsTheLooseRoot()
    {
        WriteDisc();
        WriteDiscIni();

        var discovery = AssetSourceDiscovery.Discover(Path.Combine(Data, "Oblivion.esm"), includeLooseFiles: true,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(discovery.MeshPlan);
        Assert.Equal(
            [(Data, AssetMountKind.LooseDirectory), (Data2, AssetMountKind.LooseDirectory),
                (VoicesArchive, AssetMountKind.Archive), (MeshesArchive, AssetMountKind.Archive)],
            discovery.MeshPlan.Mounts.Select(static mount => (mount.Path, mount.Kind)));
    }

    /// <summary>
    ///     The asset-packing index, handed the disc root, settles on Data, indexes Data2's loose files after Data's
    ///     (first write wins) and the listed archives first-write-wins in list order. Near misses: indexing from the
    ///     root keeps <c>data2\video\x.bik</c> as a path; leaving Data2 out loses <c>video\x.bik</c>; Data2 first
    ///     resolves <c>video\same.bik</c> to Data2's copy; alphabetical order resolves the shared path to a.
    /// </summary>
    [Fact]
    public void TheAssetIndexReadsTheListFromTheDiscRoot()
    {
        WriteDisc();
        WriteDiscIni();

        using var index = new DataFolderIndex(_disc, xbox360FormatHint: true);
        index.Build();

        Assert.True(index.TryResolveExact(@"meshes\only\a.nif", out var only));
        Assert.Equal(MeshesArchive, Assert.IsType<BsaAssetSource>(only).ArchivePath);
        Assert.True(index.TryResolveExact(@"meshes\shared\a.nif", out var shared));
        Assert.Equal(VoicesArchive, Assert.IsType<BsaAssetSource>(shared).ArchivePath);
        Assert.True(index.TryResolveExact(@"video\y.bik", out _));
        Assert.True(index.TryResolveExact(@"video\x.bik", out var x));
        Assert.Equal(Path.Combine(Data2, "Video", "x.bik"), Assert.IsType<LooseFileAssetSource>(x).AbsolutePath);
        Assert.True(index.TryResolveExact(@"video\same.bik", out var same));
        Assert.Equal(Path.Combine(Data, "Video", "same.bik"), Assert.IsType<LooseFileAssetSource>(same).AbsolutePath);
        Assert.False(index.TryResolveExact(@"data2\video\x.bik", out _));
    }
}

/// <summary>
///     The log level of a skipped entry follows <see cref="ConsoleArchiveList.NamesDiscPaths" />: a warning for a
///     console list, nothing at the default Info level for a PC-style one. In the Logger collection because the level
///     is process-wide.
/// </summary>
[Collection("Logger")]
public sealed class ConsoleArchiveListLoggingTests : IDisposable
{
    private readonly StringWriter _output = new();
    private readonly string _workspace;
    private readonly string _data;

    public ConsoleArchiveListLoggingTests()
    {
        Logger.Instance.Reset();
        Logger.SetOutput(_output);
        _workspace = Path.Combine(Path.GetTempPath(), "console-archive-list-log-" + Guid.NewGuid().ToString("N"));
        _data = Path.Combine(_workspace, "Data");
        Directory.CreateDirectory(_data);
    }

    public void Dispose()
    {
        Logger.Instance.Reset();
        _output.Dispose();
        try
        {
            Directory.Delete(_workspace, true);
        }
        catch (IOException)
        {
            // Best-effort cleanup; leaked temp dirs are harmless.
        }
    }

    private void WriteIni(string listLine)
    {
        File.WriteAllText(Path.Combine(_workspace, ConsoleArchiveList.IniFileName), "[Archive]\r\n" + listLine,
            Encoding.Latin1);
    }

    /// <summary>
    ///     A disc list's missing entry is a warning. Near miss: logging every list at Debug hides it at Info.
    /// </summary>
    [Fact]
    public void ADiscListWarnsOfItsSkippedEntries()
    {
        WriteIni(@"sArchiveList=D:\Data\Missing\c.bsa");

        using var layered = GameFileSystem.OpenDataFolder(_data);

        Assert.IsType<LooseFileSystem>(Assert.Single(layered.Layers));
        Assert.Contains(@"[WRN] Vfs: ", _output.ToString(), StringComparison.Ordinal);
        Assert.Contains(@"'D:\Data\Missing\c.bsa' names no file", _output.ToString(), StringComparison.Ordinal);
    }

    /// <summary>
    ///     A PC-style list's skips are logged at Debug, so the default Info level prints none. Near miss: the first
    ///     staging warned once per entry on every mount.
    /// </summary>
    [Fact]
    public void APcStyleListLogsNothingAtTheDefaultLevel()
    {
        WriteIni(@"sArchiveList=Data\Oblivion - Meshes.bsa, Data\Oblivion - Textures.bsa");

        using var layered = GameFileSystem.OpenDataFolder(_data);

        Assert.IsType<LooseFileSystem>(Assert.Single(layered.Layers));
        Assert.Equal(LogLevel.Info, Logger.Instance.Level);
        Assert.DoesNotContain("Vfs: ", _output.ToString(), StringComparison.Ordinal);
    }
}

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) on the Oblivion Xbox 360 retail build (2006-2-13), whose ten BSAs sit one
///     folder below <c>data</c> and <c>Data2</c>, so a one-level <c>*.bsa</c> enumeration mounted none. The expected
///     values were measured with the standard library on the same tree (package
///     console-oblivion-x360-archives-20261022, receipts/out/oblivion_x360_archives.txt): the ini's six entries and
///     where they resolve, the folder its cache lists pair with data (Data2), the six archives' 118,641 entries over
///     111,947 distinct paths (Voices Dialogue and Voices NonDialogue share 6,694, byte-identical), the four movies
///     only Data2 holds, and the probes' stored and decompressed sizes.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionX360ArchiveListRetailTests
{
    private const string Mesh = @"meshes\architecture\anvil\altarcloth01.nif";
    private const string Voice = @"sound\voice\oblivion.esm\argonian\f\arenadialogue_greeting_0002a7c1_1.xma";

    /// <summary>A voice line both voice archives carry: the earlier entry, Voices Dialogue, provides it.</summary>
    private const string SharedVoice = @"sound\voice\oblivion.esm\argonian\f\dageneric_infogeneral_000ace4a_1.xma";

    /// <summary>The intro movie the ini names (line 62), which only <c>Data2\Video</c> holds.</summary>
    private const string Intro = @"video\oblivionintro.bik";

    /// <summary>The main-menu movie the ini names (line 60), which only <c>data\Video</c> holds.</summary>
    private const string MenuLoop = @"video\map loop.bik";

    /// <summary>The six archives in list order, relative to the build root, spelled as on disk.</summary>
    private static readonly string[] Listed =
    [
        @"data\Meshes\Oblivion - Meshes.bsa",
        @"data\Textures\Oblivion - Textures.bsa",
        @"data\Sounds\Oblivion - Sounds.bsa",
        @"Data2\Voices Dialogue\Oblivion - Voices Dialogue.bsa",
        @"data\Voices NonDialogue\Oblivion - Voices Nondialogue.bsa",
        @"data\Misc\Oblivion - Misc.bsa"
    ];

    private static string Build()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var build = RealAssetPaths.Consoles.OblivionX360Build();
        Assert.SkipWhen(build is null, RealAssetPaths.SkipMessage("The Oblivion Xbox 360 build (2006-2-13)"));
        return Path.GetFullPath(build);
    }

    private static string Relative(string build, string path)
    {
        return Path.GetRelativePath(build, path).Replace(Path.DirectorySeparatorChar, '\\');
    }

    /// <summary>
    ///     The build's own ini names six archives, each resolving on disk with no diagnostic; the stored
    ///     <c>D:\data2</c> comes back as <c>Data2</c>, and its cache lists pair data with Data2. Near miss: the shallow
    ///     enumeration this replaces found 0.
    /// </summary>
    [Fact]
    public void TheBuildsIniListsSixArchivesThatResolveOnDisk()
    {
        var build = Build();

        var listed = ConsoleArchiveList.TryRead(Path.Combine(build, "data"));

        Assert.NotNull(listed);
        Assert.Equal(build, listed.DiscRoot);
        Assert.Equal(Listed.Select(static path => @"D:\" + path.Replace("Data2", "data2", StringComparison.Ordinal)),
            listed.Entries.Select(static entry => entry.Stored));
        Assert.Equal(Listed, listed.Archives.Select(path => Relative(build, path)));
        Assert.Equal(["Data2"], listed.AlternateDataFolders.Select(path => Relative(build, path)));
        Assert.True(listed.NamesDiscPaths);
        Assert.Empty(listed.Diagnostics);
        Assert.Empty(Directory.GetFiles(Path.Combine(build, "data"), "*.bsa"));
    }

    /// <summary>
    ///     The Data folder mounts its loose tree, Data2's, and the six in list order (eight layers; the four Data2
    ///     twins stay out) and resolves a mesh from Meshes, compressed (6,956 stored bytes, 11,054 decoded), a voice
    ///     line from Data2's Voices Dialogue, its only copy (53,428 bytes, RIFF), the intro movie from Data2's loose
    ///     tree (136,080,540 bytes) and the menu movie from data's (15,019,716 bytes). Near misses: alphabetical order
    ///     would mount Misc second of the six; no Data2 layer loses the intro; a recursive sweep from data mounts five
    ///     archives and misses Voices Dialogue (six layers), and one from the build root mounts all ten, twins
    ///     included (eleven).
    /// </summary>
    [Fact]
    public void TheDataFolderMountsTheSixInListOrderAndResolvesFromThem()
    {
        var build = Build();
        var data = Path.Combine(build, "data");

        using var layered = GameFileSystem.OpenDataFolder(data);

        Assert.Equal(8, layered.Layers.Count);
        Assert.IsType<LooseFileSystem>(layered.Layers[0]);
        Assert.Equal("data", Relative(build, layered.Layers[0].Label));
        Assert.IsType<LooseFileSystem>(layered.Layers[1]);
        Assert.Equal("Data2", Relative(build, layered.Layers[1].Label));
        Assert.Equal(Listed, layered.Layers.Skip(2).Select(layer => Relative(build, layer.Label)));

        var mesh = layered.TryStat(Mesh);
        Assert.NotNull(mesh);
        Assert.Equal(Listed[0], Relative(build, mesh.Source));
        Assert.Equal(6_956L, mesh.Size);
        var meshBytes = layered.TryReadAllBytes(Mesh);
        Assert.NotNull(meshBytes);
        Assert.Equal(11_054, meshBytes.Length);
        Assert.Equal("Gamebryo File Format", Encoding.ASCII.GetString(meshBytes, 0, 20));

        var voice = layered.TryStat(Voice);
        Assert.NotNull(voice);
        Assert.Equal(Listed[3], Relative(build, voice.Source));
        var voiceBytes = layered.TryReadAllBytes(Voice);
        Assert.NotNull(voiceBytes);
        Assert.Equal(53_428, voiceBytes.Length);
        Assert.Equal("RIFF", Encoding.ASCII.GetString(voiceBytes, 0, 4));

        Assert.Equal(Listed[3], Relative(build, layered.TryStat(SharedVoice)!.Source));

        var intro = layered.TryStat(Intro);
        Assert.NotNull(intro);
        Assert.Equal("Data2", Relative(build, intro.Source));
        Assert.Equal(136_080_540L, intro.Size);
        var menu = layered.TryStat(MenuLoop);
        Assert.NotNull(menu);
        Assert.Equal("data", Relative(build, menu.Source));
        Assert.Equal(15_019_716L, menu.Size);
    }

    /// <summary>
    ///     Without the loose trees the mount enumerates every distinct archive path once: 111,947, from 118,641 entries
    ///     (the near miss, counting each archive's entries, gives the larger figure).
    /// </summary>
    [Fact]
    public void TheSixArchivesEnumerateTheirDistinctPathsOnce()
    {
        var build = Build();

        using var layered = GameFileSystem.OpenDataFolder(Path.Combine(build, "data"), includeLooseFiles: false);

        Assert.Equal(6, layered.Layers.Count);
        Assert.Equal(111_947, layered.EnumerateFiles().Count());
    }

    /// <summary>
    ///     Discovery from the build root descends into data and classifies the listed archives by their content flags:
    ///     Meshes (0x41) for meshes, Textures (0x2) for textures, and names data as the loose root and Data2 as the
    ///     folder paired with it.
    /// </summary>
    [Fact]
    public void DiscoveryFromTheBuildRootFindsTheMeshesAndTexturesArchives()
    {
        var build = Build();

        var discovery = BsaDiscovery.DiscoverInDirectory(build);

        Assert.Equal([Listed[0]], discovery.MeshesBsaPaths.Select(path => Relative(build, path)));
        Assert.Equal([Listed[1]], discovery.TexturesBsaPaths.Select(path => Relative(build, path)));
        Assert.Equal(Path.Combine(build, "data"), discovery.DataDirectory, ignoreCase: true);
        Assert.Equal(["Data2"], discovery.AlternateDataDirectories.Select(path => Relative(build, path)));
    }

    /// <summary>
    ///     The asset-packing index, handed the build root, resolves both archive probes from their listed archives and
    ///     the intro movie from Data2's loose tree.
    /// </summary>
    [Fact]
    public void TheAssetIndexResolvesBothProbesFromTheBuildRoot()
    {
        var build = Build();

        using var index = new DataFolderIndex(build, xbox360FormatHint: true);
        index.Build();

        Assert.True(index.TryResolveExact(Mesh, out var mesh));
        Assert.Equal(Listed[0], Relative(build, Assert.IsType<BsaAssetSource>(mesh).ArchivePath));
        Assert.True(index.TryResolveExact(Voice, out var voice));
        Assert.Equal(Listed[3], Relative(build, Assert.IsType<BsaAssetSource>(voice).ArchivePath));
        Assert.True(index.TryResolveExact(Intro, out var intro));
        Assert.Equal(@"Data2\Video\OblivionIntro.bik",
            Relative(build, Assert.IsType<LooseFileAssetSource>(intro).AbsolutePath));
    }
}
