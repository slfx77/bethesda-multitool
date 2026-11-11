using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Rendering.Level2D;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The 2D Maps pane opens an Arena <c>.MIF</c> at the level the 3D pane shows: the one the player
///     enters on (MHDR byte 18), clamped into the levels the file carries. It used to open level 0 whatever
///     the map said, so a map that starts on another level showed one level in 3D and another in 2D.
/// </summary>
/// <remarks>
///     The map is built as real bytes, as in <c>Level2DSourceTests</c>: every voxel plane reuses the
///     hand-derived LZHUF "AAB" vector, so no encoder is needed. Level 0 authors only FLOR and every later
///     level also authors MAP1, so the chosen level shows in the layer list as well as in the display name. The pane's own
///     load (<see cref="AssetLevel2DSource.TryOpenForPane" />), which outside an installed game decides a file's Assets
///     card, is pinned on the same map: what it opens, what it refuses, and how it answers a fault and a cancellation.
/// </remarks>
public sealed class AssetLevel2DSourceArenaTests
{
    private const int LzhufAabLength = 3;
    private static readonly byte[] LzhufAab = [0xE6, 0xE2, 0xF3, 0x80];

    private static List<byte> Chunk(string tag, IEnumerable<byte> payload)
    {
        var body = payload.ToList();
        var bytes = new List<byte>(Encoding.ASCII.GetBytes(tag))
        {
            (byte)(body.Count & 0xFF),
            (byte)((body.Count >> 8) & 0xFF)
        };
        bytes.AddRange(body);
        return bytes;
    }

    /// <summary>A 1x1 map entered on <paramref name="startingLevel" /> with <paramref name="levels" /> levels.</summary>
    private static byte[] Map(int startingLevel, int levels)
    {
        var header = new byte[ArenaMifFile.HeaderPayloadSize];
        header[18] = (byte)startingLevel;
        header[19] = (byte)levels;
        header[21] = 1; // width
        header[23] = 1; // depth

        var plane = new List<byte> { LzhufAabLength & 0xFF, (LzhufAabLength >> 8) & 0xFF };
        plane.AddRange(LzhufAab);

        var bytes = Chunk("MHDR", header);
        for (var level = 0; level < levels; level++)
        {
            var chunks = Chunk("FLOR", plane);
            if (level > 0)
            {
                chunks.AddRange(Chunk("MAP1", plane));
            }

            bytes.AddRange(Chunk("LEVL", chunks));
        }

        return [.. bytes];
    }

    private static AssetBrowseSession Session(byte[] mif)
    {
        var fileSystem = new MemoryGameFileSystem("fixture", ("TESTMAP.MIF", mif));
        return new AssetBrowseSession(fileSystem, "fixture", "fixture", AssetTreeBuilder.Build(fileSystem, "fixture"));
    }

    [Theory]
    [InlineData(1, "TESTMAP L01", true)]
    [InlineData(0, "TESTMAP L00", false)]
    [InlineData(5, "TESTMAP L01", true)]
    public void ATwoLevelMapOpensAtTheLevelThePlayerEntersOn(int startingLevel, string expectedName, bool expectsWalls)
    {
        using var session = Session(Map(startingLevel, 2));
        var node = Assert.Single(session.Root.Children, n => n.Name == "TESTMAP.MIF");

        var source = AssetLevel2DSource.TryOpen(session, node, TestContext.Current.CancellationToken);

        Assert.NotNull(source);
        Assert.Equal(expectedName, source.DisplayName);
        Assert.Equal(expectsWalls ? 2 : 1, source.Layers.Count);
        Assert.Equal(Level2DLayer.Floor, source.Layers[0]);
        Assert.Equal(expectsWalls, source.Layers.Contains(Level2DLayer.Walls));
    }

    [Theory]
    [InlineData(0, 3, 0)]
    [InlineData(2, 3, 2)]
    [InlineData(9, 3, 2)]
    [InlineData(4, 1, 0)]
    public void ThePreviewLevelIsTheStartingLevelClampedIntoTheFile(int startingLevel, int levels, int expected)
    {
        var map = ArenaMifFile.Parse(Map(startingLevel, levels), "TESTMAP.MIF");

        Assert.Equal(levels, map.Levels.Count);
        Assert.Equal(expected, ArenaLevelPreview.PreviewLevelIndex(map));
    }

    [Fact]
    public void AMapWithNoLevelsGetsNoView()
    {
        var bytes = Map(0, 0);
        using var session = Session(bytes);
        var node = Assert.Single(session.Root.Children, n => n.Name == "TESTMAP.MIF");

        Assert.Equal(0, ArenaLevelPreview.PreviewLevelIndex(ArenaMifFile.Parse(bytes, "TESTMAP.MIF")));
        Assert.Null(AssetLevel2DSource.TryOpen(session, node, TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     The pane's load opens what TryOpen opens and refuses what it refuses, the map with no level included, and
    ///     neither is a fault. ⛔ Control: the same map with one level opens.
    /// </summary>
    [Fact]
    public void ThePanesLoad_OpensAndRefusesAsTryOpenDoes_WithoutAFault()
    {
        var faults = new List<Exception>();
        using var opened = Session(Map(0, 1));
        using var empty = Session(Map(0, 0));

        Assert.NotNull(AssetLevel2DSource.TryOpenForPane(opened, MapNode(opened), faults.Add,
            TestContext.Current.CancellationToken));
        Assert.Null(AssetLevel2DSource.TryOpenForPane(empty, MapNode(empty), faults.Add,
            TestContext.Current.CancellationToken));
        Assert.Empty(faults);
        Assert.Throws<ArgumentNullException>(() => AssetLevel2DSource.TryOpenForPane(null!, MapNode(opened), faults.Add,
            TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentNullException>(() => AssetLevel2DSource.TryOpenForPane(opened, null!, faults.Add,
            TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentNullException>(() => AssetLevel2DSource.TryOpenForPane(opened, MapNode(opened), null!,
            TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     A reader failure outside TryOpen's own list is "cannot open" in the pane's load, reported once with the
    ///     exception itself: an <see cref="InvalidOperationException" /> from the file system, an
    ///     <see cref="OperationCanceledException" /> a reader raises while the load's token is live (the job would drop it
    ///     unapplied, leaving the card provisional and the previous map in the Maps pane) and an
    ///     <see cref="OutOfMemoryException" />. ⛔ Control: TryOpen itself lets each one through.
    /// </summary>
    /// <param name="fault">Which failure the file system raises.</param>
    [Theory]
    [InlineData("invalid-operation")]
    [InlineData("reader-cancellation")]
    [InlineData("out-of-memory")]
    public void AReaderFault_IsCannotOpen_ReportedOnce(string fault)
    {
        var thrown = Fault(fault);
        var faults = new List<Exception>();
        using var session = FaultingSession(() => throw thrown);
        var node = MapNode(session);

        Assert.Null(AssetLevel2DSource.TryOpenForPane(session, node, faults.Add, TestContext.Current.CancellationToken));
        Assert.Same(thrown, Assert.Single(faults));
        Assert.Same(thrown, Assert.ThrowsAny<Exception>(() =>
            AssetLevel2DSource.TryOpen(session, node, TestContext.Current.CancellationToken)));
    }

    /// <summary>
    ///     A canceled load throws and reports nothing, and so does a fault raised after its token was canceled (the file
    ///     system cancels the load, then fails): both belong to a superseded load, which the preview job drops.
    ///     ⛔ Control: the same fault with the token live is reported (<see cref="AReaderFault_IsCannotOpen_ReportedOnce" />).
    /// </summary>
    [Fact]
    public void ACanceledLoad_ThrowsAndReportsNothing()
    {
        var faults = new List<Exception>();
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        using var map = Session(Map(0, 1));
        Assert.ThrowsAny<OperationCanceledException>(() =>
            AssetLevel2DSource.TryOpenForPane(map, MapNode(map), faults.Add, canceled.Token));

        using var superseded = new CancellationTokenSource();
        var late = new InvalidOperationException("The fixture's reader failed after its load was superseded.");
        using var faulting = FaultingSession(() =>
        {
            superseded.Cancel();
            throw late;
        });
        Assert.Same(late, Assert.Throws<InvalidOperationException>(() =>
            AssetLevel2DSource.TryOpenForPane(faulting, MapNode(faulting), faults.Add, superseded.Token)));
        Assert.Empty(faults);
    }

    /// <summary>The session's one map leaf.</summary>
    private static AssetNode MapNode(AssetBrowseSession session)
    {
        return Assert.Single(session.Root.Children, n => n.Name == "TESTMAP.MIF");
    }

    /// <summary>The failure a theory row names.</summary>
    private static Exception Fault(string name)
    {
        return name switch
        {
            "invalid-operation" => new InvalidOperationException("The fixture's reader failed."),
            "reader-cancellation" => new OperationCanceledException("A reader canceled its own work."),
#pragma warning disable CA2201 // The pane's load must answer the runtime's own out-of-memory type.
            "out-of-memory" => new OutOfMemoryException("An allocation past the array limit."),
#pragma warning restore CA2201
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, "No such fixture failure.")
        };
    }

    /// <summary>A session listing TESTMAP.MIF whose full read runs <paramref name="read" />.</summary>
    private static AssetBrowseSession FaultingSession(Func<byte[]?> read)
    {
        var fileSystem = new FaultingFileSystem(read);
        return new AssetBrowseSession(fileSystem, "fixture", "fixture", AssetTreeBuilder.Build(fileSystem, "fixture"));
    }

    /// <summary>
    ///     Lists one map, TESTMAP.MIF, and runs a test's reader for its full read, so a test can fail the pane's load with
    ///     any exception, or cancel the load first. Nothing else is read.
    /// </summary>
    private sealed class FaultingFileSystem(Func<byte[]?> read) : IGameFileSystem
    {
        private static readonly GameFileEntry Entry = new("TESTMAP.MIF", 16, "fixture");

        /// <inheritdoc />
        public string Label => "fixture";

        /// <inheritdoc />
        public bool Exists(string path) => IsEntry(path);

        /// <inheritdoc />
        public GameFileEntry? TryStat(string path) => IsEntry(path) ? Entry : null;

        /// <inheritdoc />
        public byte[]? TryReadAllBytes(string path) => read();

        /// <inheritdoc />
        public GameFileReadResult? TryReadAllBytesBounded(string path, long maximumBytes) => null;

        /// <inheritdoc />
        public IEnumerable<GameFileEntry> EnumerateFiles(string? prefix = null) => [Entry];

        /// <inheritdoc />
        public GameFileEnumerationPage EnumerateFilesBounded(string? prefix, int maximumEntries) => new([Entry], false);

        /// <inheritdoc />
        public void Dispose()
        {
        }

        private static bool IsEntry(string path) => path.Equals(Entry.Path, StringComparison.OrdinalIgnoreCase);
    }
}
