using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Orchestration;
using BethesdaMultitool.Core.Vfs;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Pins the header census of a source (<see cref="AssetConsoleFormatCensus" />): only NIF and DDX files are read, and
///     only by prefix; a head that comes back is described whatever its length; a null answer leaves the node out and
///     counts as not read (a layer with no ranged reader, a compressed Skyrim Special Edition entry); the PlayStation 3
///     test is asked for big-endian heads only; progress every 100 files; a cancelled or retired run publishes nothing.
/// </summary>
public sealed class AssetConsoleFormatCensusTests : IDisposable
{
    private static readonly Func<string, bool> NeverPs3 = static _ => false;

    private readonly string _root = Directory.CreateTempSubdirectory("bmt-console-census-").FullName;

    /// <summary>Deletes only this test's temporary folder.</summary>
    public void Dispose() => Directory.Delete(_root, recursive: true);

    /// <summary>
    ///     A loose folder of synthetic heads: two big-endian NIFs, one little-endian, one 3PZO, a text file named .nif and
    ///     a 10-byte .nif. The last two were read and are not recognized; every candidate was read by prefix only, with the
    ///     head size of its kind; the .dds, .kf and .txt files were not read at all; no whole-file read was made; the
    ///     PlayStation 3 test was asked twice, for the two big-endian heads, with their source label.
    /// </summary>
    [Fact]
    public void LooseHeads_AreDescribed_AndOnlyNifAndDdxFilesAreReadByPrefix()
    {
        WriteFixture();
        var reads = new CountingFileSystem(new LooseFileSystem(_root));
        using var session = new AssetBrowseSession(reads, "fixture", _root, AssetTreeBuilder.Build(reads, "fixture"));
        var asked = new ConcurrentQueue<string>();

        var census = AssetConsoleFormatCensus.Run(session, source =>
        {
            asked.Enqueue(source);
            return false;
        }, null, TestContext.Current.CancellationToken);

        Assert.Equal(new[] { "a.nif", "b.nif", "c.nif", "notes.nif", "short.nif", "d.ddx" },
            census.Candidates.Select(node => node.Name));
        Assert.Equal(6, census.CandidateCount);
        Assert.Equal(0, census.NotRead);
        Assert.Equal(AssetConsoleFormat.ConsoleBigEndian, census.FormatOf(Node(session, "a.nif")));
        Assert.Equal(AssetConsoleFormat.ConsoleBigEndian, census.FormatOf(Node(session, "b.nif")));
        Assert.Equal(AssetConsoleFormat.PcForm, census.FormatOf(Node(session, "c.nif")));
        Assert.Equal(AssetConsoleFormat.Unrecognized, census.FormatOf(Node(session, "notes.nif")));
        Assert.Equal(AssetConsoleFormat.Unrecognized, census.FormatOf(Node(session, "short.nif")));
        Assert.Equal(AssetConsoleFormat.Ddx3Pzo, census.FormatOf(Node(session, "d.ddx")));
        Assert.Equal(AssetConsoleFormat.None, census.FormatOf(Node(session, "e.dds")));

        Assert.Equal(
            new[] { "a.nif=50", "b.nif=50", "c.nif=50", "d.ddx=4", "notes.nif=50", "short.nif=50" },
            reads.PrefixReads.Order(StringComparer.Ordinal));
        Assert.Equal(0, reads.WholeReads);
        Assert.Equal(new[] { reads.Label, reads.Label }, asked);
    }

    /// <summary>The summary counts only the rows it is given, so the line can follow the gallery's filter.</summary>
    [Fact]
    public void Summary_CountsTheGivenRowsOnly()
    {
        WriteFixture();
        var files = new LooseFileSystem(_root);
        using var session = new AssetBrowseSession(files, "fixture", _root, AssetTreeBuilder.Build(files, "fixture"));
        var census = AssetConsoleFormatCensus.Run(session, NeverPs3, null, TestContext.Current.CancellationToken);

        Assert.Equal(new AssetConsoleCensusSummary(5, 2, 1, 0, 0, 1, 0),
            AssetConsoleCensusSummary.Of(census, Leaves(session.Root)));
        Assert.Equal(new AssetConsoleCensusSummary(1, 1, 0, 0, 0, 0, 0),
            AssetConsoleCensusSummary.Of(census, [Node(session, "a.nif"), Node(session, "readme.txt")]));
        Assert.Equal(new AssetConsoleCensusSummary(0, 0, 1, 0, 0, 1, 0),
            AssetConsoleCensusSummary.Of(census, [Node(session, "d.ddx"), Node(session, "e.dds")]));
    }

    /// <summary>
    ///     A PC source (models read little-endian, no DDX, nothing unread) has nothing in console form, so Assets shows no
    ///     census line and no console command. ⛔ Controls: one console model, one DDX texture or one unread file each
    ///     keeps the line.
    /// </summary>
    [Fact]
    public void NothingInConsoleForm_OnlyForReadPcModels()
    {
        Assert.True(new AssetConsoleCensusSummary(20542, 0, 0, 0, 0, 0, 0).NothingInConsoleForm);
        Assert.False(new AssetConsoleCensusSummary(20542, 1, 0, 0, 0, 0, 0).NothingInConsoleForm);
        Assert.False(new AssetConsoleCensusSummary(20542, 0, 1, 0, 0, 1, 0).NothingInConsoleForm);
        Assert.False(new AssetConsoleCensusSummary(20542, 0, 0, 0, 0, 0, 1).NothingInConsoleForm);
    }

    /// <summary>
    ///     A filesystem whose prefix read answers null (no ranged reader, as a BA2) leaves every candidate out: blank
    ///     cells, counted as not read, never as not recognized.
    /// </summary>
    [Fact]
    public void NullPrefix_LeavesTheNodesOut_AndCountsThemAsNotRead()
    {
        var files = new FakeGameFileSystem((@"meshes\a.nif", 100), (@"textures\b.ddx", 100), (@"textures\c.dds", 10));
        using var session = new AssetBrowseSession(files, "fake", "fake", AssetTreeBuilder.Build(files, "fake"));

        var census = AssetConsoleFormatCensus.Run(session, NeverPs3, null, TestContext.Current.CancellationToken);

        Assert.Equal(2, census.CandidateCount);
        Assert.Empty(census.Formats);
        Assert.Equal(2, census.NotRead);
        Assert.Equal(AssetConsoleFormat.None, census.FormatOf(Node(session, "a.nif")));
        Assert.Equal(new AssetConsoleCensusSummary(1, 0, 1, 0, 0, 0, 2),
            AssetConsoleCensusSummary.Of(census, Leaves(session.Root)));
    }

    /// <summary>
    ///     A Skyrim Special Edition archive (BSA v105) whose NIF is stored compressed and declares 4,000 bytes: its LZ4
    ///     block cannot be cut to the 50-byte head, so the prefix read answers null and the census leaves it out rather
    ///     than calling it not recognized. Control: an uncompressed big-endian NIF in the same archive is read.
    /// </summary>
    [Fact]
    public void CompressedV105Entry_IsLeftOut_NotUnrecognized()
    {
        var path = Path.Combine(_root, "skyrim - meshes0.bsa");
        File.WriteAllBytes(path, V105Bsa(AssetConsoleFormatsTests.NifHead("Gamebryo File Format", "20.2.0.7", 0x14020007, 0)));
        using var session = AssetBrowseSession.OpenArchive(path);
        var packed = Node(session, "packed.nif");
        Assert.Null(session.FileSystem.TryReadPrefix(packed.VirtualPath, 50));

        var census = AssetConsoleFormatCensus.Run(session, NeverPs3, null, TestContext.Current.CancellationToken);

        Assert.Equal(2, census.CandidateCount);
        Assert.False(census.Formats.ContainsKey(packed));
        Assert.Equal(1, census.NotRead);
        Assert.Equal(AssetConsoleFormat.ConsoleBigEndian, census.FormatOf(Node(session, "plain.nif")));
    }

    /// <summary>Progress arrives at the start, at every hundredth file and at the end.</summary>
    [Fact]
    public void Progress_IsReportedEveryHundredFiles()
    {
        var files = new HeadFileSystem(Enumerable.Range(0, 250).Select(index => $@"meshes\m{index:D3}.nif"));
        using var session = new AssetBrowseSession(files, "heads", "heads", AssetTreeBuilder.Build(files, "heads"));
        var progress = new RecordingProgress();

        var census = AssetConsoleFormatCensus.Run(session, NeverPs3, progress, TestContext.Current.CancellationToken);

        Assert.Equal(250, census.Formats.Count);
        Assert.Equal(new[] { 0, 100, 200, 250 }, progress.Reports.Select(report => report.Completed).Order());
        Assert.All(progress.Reports, report => Assert.Equal(250, report.Total));
    }

    /// <summary>
    ///     A census cancelled before it starts, or while it reads, ends in a cancellation and publishes nothing: no
    ///     snapshot comes back and the final progress report is never made.
    /// </summary>
    [Fact]
    public void Cancellation_StopsTheRunAndPublishesNothing()
    {
        using var before = new CancellationTokenSource();
        before.Cancel();
        var idle = new HeadFileSystem([@"meshes\a.nif"]);
        using (var session = new AssetBrowseSession(idle, "heads", "heads", AssetTreeBuilder.Build(idle, "heads")))
        {
            Assert.ThrowsAny<OperationCanceledException>(() =>
                AssetConsoleFormatCensus.Run(session, NeverPs3, null, before.Token));
            Assert.Equal(0, idle.Reads);
        }

        using var during = new CancellationTokenSource();
        var files = new HeadFileSystem(Enumerable.Range(0, 300).Select(index => $@"meshes\m{index:D3}.nif"),
            during.Cancel);
        using var reading = new AssetBrowseSession(files, "heads", "heads", AssetTreeBuilder.Build(files, "heads"));
        var progress = new RecordingProgress();

        Assert.ThrowsAny<OperationCanceledException>(() =>
            AssetConsoleFormatCensus.Run(reading, NeverPs3, progress, during.Token));
        Assert.DoesNotContain(progress.Reports, report => report.Completed == report.Total);
        Assert.True(files.Reads < 300, "the reads went on after the cancellation");
    }

    /// <summary>A source retired before the census reads it ends the run as a cancellation, with the cause kept.</summary>
    [Fact]
    public void RetiredSource_EndsAsACancellation()
    {
        var files = new HeadFileSystem([@"meshes\a.nif"]);
        var session = new AssetBrowseSession(files, "heads", "heads", AssetTreeBuilder.Build(files, "heads"));
        session.Dispose();

        var stopped = Assert.ThrowsAny<OperationCanceledException>(() =>
            AssetConsoleFormatCensus.Run(session, NeverPs3, null, TestContext.Current.CancellationToken));

        Assert.IsType<ObjectDisposedException>(stopped.InnerException);
        Assert.Equal(0, files.Reads);
    }

    /// <summary>Writes the loose fixture: six candidates and three files the census must not read.</summary>
    private void WriteFixture()
    {
        Write(@"meshes\a.nif", AssetConsoleFormatsTests.NifHead("Gamebryo File Format", "20.2.0.7", 0x14020007, 0));
        Write(@"meshes\b.nif", AssetConsoleFormatsTests.NifHead("Gamebryo File Format", "20.2.0.7", 0x14020007, 0));
        Write(@"meshes\c.nif", AssetConsoleFormatsTests.NifHead("Gamebryo File Format", "20.2.0.7", 0x14020007, 1));
        Write(@"meshes\notes.nif", Encoding.ASCII.GetBytes(
            "These notes were saved with the wrong extension and hold no model at all."));
        Write(@"meshes\short.nif", Encoding.ASCII.GetBytes("Gamebryo F"));
        Write(@"meshes\idle.kf", AssetConsoleFormatsTests.NifHead("Gamebryo File Format", "20.2.0.7", 0x14020007, 0));
        Write(@"textures\d.ddx", [.. "3PZO"u8.ToArray(), .. new byte[60]]);
        Write(@"textures\e.dds", [.. "DDS "u8.ToArray(), .. new byte[60]]);
        Write("readme.txt", Encoding.ASCII.GetBytes("readme"));
    }

    /// <summary>Writes one file under the fixture root.</summary>
    private void Write(string relative, byte[] bytes)
    {
        var path = Path.Combine(_root, relative.Replace('\\', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }

    /// <summary>The one node with this name anywhere in the session's tree.</summary>
    private static AssetNode Node(AssetBrowseSession session, string name) =>
        Assert.Single(Leaves(session.Root), node => node.Name == name);

    /// <summary>Every file under a root.</summary>
    private static List<AssetNode> Leaves(AssetNode root)
    {
        var leaves = new List<AssetNode>();
        var pending = new Stack<AssetNode>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            foreach (var child in node.Children)
            {
                pending.Push(child);
            }

            if (node.Kind != AssetNodeKind.Folder)
            {
                leaves.Add(node);
            }
        }

        return leaves;
    }

    /// <summary>
    ///     A synthetic Skyrim Special Edition archive (v105: 24-byte folder records) with one folder, meshes, holding
    ///     packed.nif (compression toggled on, declaring 4,000 bytes behind 60 bytes that are never decoded) and
    ///     plain.nif (stored as given).
    /// </summary>
    private static byte[] V105Bsa(byte[] plainNif)
    {
        const string folder = "meshes";
        string[] names = ["packed.nif", "plain.nif"];
        var packed = new byte[64];
        BinaryPrimitives.WriteUInt32LittleEndian(packed, 4000);
        var namesLength = names.Sum(name => name.Length + 1);
        var dataOffset = 36 + 24 + 1 + folder.Length + 1 + 16 * names.Length + namesLength;

        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.ASCII);
        writer.Write("BSA\0"u8.ToArray());
        writer.Write(105u); // version: Skyrim Special Edition
        writer.Write(36u); // folder records follow the header
        writer.Write(0x3u); // directory and file names present, not compressed by default
        writer.Write(1u); // folders
        writer.Write((uint)names.Length); // files
        writer.Write((uint)(folder.Length + 1));
        writer.Write((uint)namesLength);
        writer.Write((ushort)0x1); // file flags: meshes
        writer.Write((ushort)0);

        writer.Write(0x1122334455667788ul); // folder name hash
        writer.Write((uint)names.Length);
        writer.Write(0u); // v105 padding
        writer.Write(0ul); // v105 64-bit folder offset (informational)

        writer.Write((byte)(folder.Length + 1));
        writer.Write(Encoding.ASCII.GetBytes(folder));
        writer.Write((byte)0);
        writer.Write(0x0101010101010101ul);
        writer.Write((uint)packed.Length | 0x40000000u); // bit 30 toggles compression on for this entry
        writer.Write((uint)dataOffset);
        writer.Write(0x0202020202020202ul);
        writer.Write((uint)plainNif.Length);
        writer.Write((uint)(dataOffset + packed.Length));
        foreach (var name in names)
        {
            writer.Write(Encoding.ASCII.GetBytes(name));
            writer.Write((byte)0);
        }

        writer.Write(packed);
        writer.Write(plainNif);
        writer.Flush();
        return stream.ToArray();
    }

    /// <summary>Records every progress report synchronously, from any thread.</summary>
    private sealed class RecordingProgress : IProgress<WorkProgress>
    {
        private readonly ConcurrentQueue<WorkProgress> _reports = new();

        /// <summary>The reports received, in arrival order.</summary>
        internal WorkProgress[] Reports => _reports.ToArray();

        /// <inheritdoc />
        public void Report(WorkProgress value) => _reports.Enqueue(value);
    }

    /// <summary>Counts prefix reads (with the size asked) and whole-file reads over a real loose source.</summary>
    private sealed class CountingFileSystem(IGameFileSystem inner) : IGameFileSystem
    {
        private int _wholeReads;

        private readonly ConcurrentQueue<string> _prefixReads = new();

        /// <summary>One entry per prefix read: the file name and the size asked, as name=size.</summary>
        internal string[] PrefixReads => _prefixReads.ToArray();

        /// <summary>How many whole or bounded payload reads were made.</summary>
        internal int WholeReads => Volatile.Read(ref _wholeReads);

        /// <inheritdoc />
        public string Label => inner.Label;

        /// <inheritdoc />
        public bool Exists(string path) => inner.Exists(path);

        /// <inheritdoc />
        public GameFileEntry? TryStat(string path) => inner.TryStat(path);

        /// <inheritdoc />
        public byte[]? TryReadAllBytes(string path)
        {
            Interlocked.Increment(ref _wholeReads);
            return inner.TryReadAllBytes(path);
        }

        /// <inheritdoc />
        public GameFileReadResult? TryReadAllBytesBounded(string path, long maximumBytes)
        {
            Interlocked.Increment(ref _wholeReads);
            return inner.TryReadAllBytesBounded(path, maximumBytes);
        }

        /// <inheritdoc />
        public GameFileReadResult? TryReadPrefix(string path, int count)
        {
            _prefixReads.Enqueue(Path.GetFileName(path.Replace('\\', '/')) + "=" + count);
            return inner.TryReadPrefix(path, count);
        }

        /// <inheritdoc />
        public IEnumerable<GameFileEntry> EnumerateFiles(string? prefix = null) => inner.EnumerateFiles(prefix);

        /// <inheritdoc />
        public GameFileEnumerationPage EnumerateFilesBounded(string? prefix, int maximumEntries) =>
            inner.EnumerateFilesBounded(prefix, maximumEntries);

        /// <inheritdoc />
        public void Dispose() => inner.Dispose();
    }

    /// <summary>
    ///     Lists the given NIF paths and answers each prefix read with a big-endian 20.2.0.7 head, calling an optional
    ///     action on the first read; whole-file reads are not served.
    /// </summary>
    private sealed class HeadFileSystem(IEnumerable<string> paths, Action? onFirstRead = null) : IGameFileSystem
    {
        private static readonly byte[] Head =
            AssetConsoleFormatsTests.NifHead("Gamebryo File Format", "20.2.0.7", 0x14020007, 0);

        private readonly GameFileEntry[] _entries = paths.Select(path => new GameFileEntry(path, Head.Length, "heads")).ToArray();
        private int _reads;

        /// <summary>How many prefix reads were made.</summary>
        internal int Reads => Volatile.Read(ref _reads);

        /// <inheritdoc />
        public string Label => "heads";

        /// <inheritdoc />
        public bool Exists(string path) => _entries.Any(entry => string.Equals(entry.Path, path, StringComparison.OrdinalIgnoreCase));

        /// <inheritdoc />
        public GameFileEntry? TryStat(string path) =>
            _entries.FirstOrDefault(entry => string.Equals(entry.Path, path, StringComparison.OrdinalIgnoreCase));

        /// <inheritdoc />
        public byte[]? TryReadAllBytes(string path) => null;

        /// <inheritdoc />
        public GameFileReadResult? TryReadAllBytesBounded(string path, long maximumBytes) => null;

        /// <inheritdoc />
        public GameFileReadResult? TryReadPrefix(string path, int count)
        {
            if (Interlocked.Increment(ref _reads) == 1)
            {
                onFirstRead?.Invoke();
            }

            return TryStat(path) is { } entry ? new GameFileReadResult(entry, Head[..Math.Min(count, Head.Length)]) : null;
        }

        /// <inheritdoc />
        public IEnumerable<GameFileEntry> EnumerateFiles(string? prefix = null) => _entries;

        /// <inheritdoc />
        public GameFileEnumerationPage EnumerateFilesBounded(string? prefix, int maximumEntries) =>
            new(_entries.Take(maximumEntries).ToArray(), _entries.Length > maximumEntries);

        /// <inheritdoc />
        public void Dispose()
        {
        }
    }
}
