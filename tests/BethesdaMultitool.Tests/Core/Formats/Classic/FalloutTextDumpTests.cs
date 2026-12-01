using System.Text;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     The message files <c>classic text</c> prints for a Fallout install (F12-TEXT, <see cref="FalloutTextDump" />), on
///     FalloutRecordFixtures' install of bytes: DIALOG\Test.MSG, DIALOG\Twin.MSG and GAME\Stuff.MSG are its message files;
///     DIALOG\SUB\Deep.MSG (one folder too deep) and DIALOG\Notes.TXT are not. Expected values are the fixture's text.
/// </summary>
public sealed class FalloutTextDumpTests
{
    private static readonly string[] MessagePaths =
    [
        @"TEXT\ENGLISH\DIALOG\Test.MSG",
        @"TEXT\ENGLISH\DIALOG\Twin.MSG",
        @"TEXT\ENGLISH\GAME\Stuff.MSG"
    ];

    [Fact]
    public void TheMessageFilesOfAFolderUnderTextEnglishAreListedInPathOrder()
    {
        // Near misses: a recursive listing (DIALOG\SUB\Deep.MSG, "Too deep"), any file of the folder (Notes.TXT), or
        // the mount's own order instead of the path order: Alpha.MSG is added last, so the mount lists it last, and it
        // sorts first.
        using var files = FalloutRecordFixtures.Files(
            (@"TEXT\ENGLISH\DIALOG\Alpha.MSG", Encoding.Latin1.GetBytes("{1}{}{A}")));
        using var install = new FalloutScriptInstall(BethesdaGame.Fallout2, files);

        var paths = FalloutTextDump.Paths(install, TestContext.Current.CancellationToken);

        Assert.Equal(
            [@"TEXT\ENGLISH\DIALOG\Alpha.MSG", .. MessagePaths],
            paths.Select(static path => path.Path));
        Assert.Equal(@"TEXT\ENGLISH\DIALOG\Alpha.MSG",
            files.EnumerateFiles(@"TEXT\ENGLISH\").Last(static entry => entry.Path.EndsWith(".MSG",
                StringComparison.OrdinalIgnoreCase)).Path);
        Assert.All(paths, static path => Assert.Equal("memory", path.Layer));
    }

    [Fact]
    public void EachFileHoldsEveryEntryInFileOrder()
    {
        using var files = FalloutRecordFixtures.Files();
        using var install = new FalloutScriptInstall(BethesdaGame.Fallout2, files);

        var dump = FalloutTextDump.Files(install, TestContext.Current.CancellationToken).ToList();

        Assert.Equal(MessagePaths, dump.Select(static file => file.Path));
        var twin = dump[1].Lines;
        Assert.NotNull(twin);
        Assert.Equal(["100", "101", "100 (2nd)", "102"], twin.Select(static line => line.Number));
        Assert.Equal("tw_101", twin[1].Speech);
        Assert.Equal("[laughs] Hi", twin[3].Text);
        Assert.Equal(6, dump[0].Lines!.Count);
        Assert.Equal([new FalloutMessageLine("1", "", "Game text")], dump[2].Lines!);
    }

    [Fact]
    public void ALooseCopyShadowsTheArchivesCopy()
    {
        // The install's mount resolves a path to its first layer: the loose data folder before the DATs. Near miss:
        // the archive layer's copy (Twin's four entries) or a layer name that is not the winning one.
        using var loose = new MemoryGameFileSystem("loose-data",
            (@"TEXT\ENGLISH\DIALOG\Twin.MSG", Encoding.Latin1.GetBytes("{100}{}{Patched}")));
        using var archive = FalloutRecordFixtures.Files();
        using var layered = new LayeredGameFileSystem([loose, archive], ownsLayers: false);
        using var install = new FalloutScriptInstall(BethesdaGame.Fallout2, layered);

        var twin = Assert.Single(FalloutTextDump.Files(install, TestContext.Current.CancellationToken),
            static file => file.Path.EndsWith("Twin.MSG", StringComparison.Ordinal));

        Assert.Equal("loose-data", twin.Layer);
        Assert.Equal([new FalloutMessageLine("100", "", "Patched")], twin.Lines!);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("twin", true)]
    [InlineData("dialog\\TW", true)]
    [InlineData("Twin.TXT", false)]
    public void APathMatchesAFilterIgnoringCase(string? filter, bool expected)
    {
        var file = new FalloutTextDumpFile(@"TEXT\ENGLISH\DIALOG\Twin.MSG", "memory", []);

        Assert.Equal(expected, file.PathMatches(filter));
    }

    [Fact]
    public void AReaderThatStopsEarlyReadsNoMoreFiles()
    {
        // The files are read as the enumeration reaches them, so `classic text --limit` stops reading where it stops
        // printing. Near miss: every file read before the first is returned (three message-file reads).
        using var inner = FalloutRecordFixtures.Files();
        using var files = new ReadCounter(inner);
        using var install = new FalloutScriptInstall(BethesdaGame.Fallout2, files);

        var first = FalloutTextDump.Files(install, TestContext.Current.CancellationToken).First();

        Assert.Equal(MessagePaths[0], first.Path);
        Assert.Equal([MessagePaths[0]], files.Read);
    }

    /// <summary>A layer that records the paths whose payload is read whole, and delegates everything.</summary>
    private sealed class ReadCounter(IGameFileSystem inner) : IGameFileSystem
    {
        /// <summary>The paths read whole, in order.</summary>
        public List<string> Read { get; } = [];

        /// <inheritdoc />
        public string Label => inner.Label;

        /// <inheritdoc />
        public bool Exists(string path) => inner.Exists(path);

        /// <inheritdoc />
        public GameFileEntry? TryStat(string path) => inner.TryStat(path);

        /// <inheritdoc />
        public byte[]? TryReadAllBytes(string path)
        {
            Read.Add(path);
            return inner.TryReadAllBytes(path);
        }

        /// <inheritdoc />
        public GameFileReadResult? TryReadAllBytesBounded(string path, long maximumBytes) =>
            inner.TryReadAllBytesBounded(path, maximumBytes);

        /// <inheritdoc />
        public IEnumerable<GameFileEntry> EnumerateFiles(string? prefix = null) => inner.EnumerateFiles(prefix);

        /// <inheritdoc />
        public GameFileEnumerationPage EnumerateFilesBounded(string? prefix, int maximumEntries) =>
            inner.EnumerateFilesBounded(prefix, maximumEntries);

        /// <inheritdoc />
        public void Dispose()
        {
        }
    }
}
