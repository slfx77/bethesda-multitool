using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Browsing;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>Checks archive ownership at the shared browser adapter boundary.</summary>
public sealed class BethesdaBrowseSourceTests
{
    /// <summary>Archive framing and compressed data cannot supply the shared browser's decoded byte count.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task NamedBsa_OnlyReportsKnownDecodedLength(bool compressed, bool embeddedNames)
    {
        const string member = @"textures\pattern.dds";
        var path = Path.Combine(Path.GetTempPath(), $"browse-length-{Guid.NewGuid():N}.bsa");
        var token = TestContext.Current.CancellationToken;
        byte[] bytes = new byte[512];
        try
        {
            using (var writer = new BsaWriter(compressed, embedFileNames: embeddedNames))
            {
                writer.AddFile(member, bytes);
                writer.Write(path, token);
            }
            using var session = AssetBrowseSession.OpenArchive(path, false, token);
            await using var source = new BethesdaBrowseSource(session);
            var entries = new List<AssetEntry>();
            await foreach (var item in source.EnumerateAsync(cancellationToken: token))
            {
                entries.Add(item);
            }
            var entry = Assert.Single(entries);
            var native = Assert.IsType<GameFileEntry>(source.Session.FileSystem.TryStat(member));
            Assert.Equal(compressed || embeddedNames, native.HasStoredSizeOnly);
            long? expected = compressed || embeddedNames ? null : bytes.LongLength;
            Assert.Equal(expected, entry.Length);
            await using var opened = await source.OpenReadAsync(entry.Reference, token);
            Assert.Equal(bytes.LongLength, opened.Length);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>The actual Data mount can defer its tree without changing loose/archive precedence or leaf kinds.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DataDirectory_TreeDemandPreservesPrecedenceAndEagerCallerCompatibility(bool deferTree)
    {
        var directory = Path.Combine(Path.GetTempPath(), "browse-data-demand-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllBytes(Path.Combine(directory, "shared.dds"), [7, 8]);
            using (var writer = new BsaWriter(false))
            {
                writer.AddFile("shared.dds", [1]);
                writer.AddFile("archived.nif", [2, 3, 4]);
                writer.Write(Path.Combine(directory, "assets.bsa"));
            }
            var plan = new ExploreSourcePlan(directory, directory, ExploreAssetSourceKind.DataDirectory,
                null, AnalysisFileType.Unknown, []);
            await using var source = BethesdaBrowseSource.Open(plan, sniffContent: true,
                cancellationToken: TestContext.Current.CancellationToken, deferDataTree: deferTree);
            Assert.Equal(!deferTree, source.Session.IsTreePrepared);
            // This file did not exist at mount time: its presence proves the actual loose layer was not enumerated.
            File.WriteAllBytes(Path.Combine(directory, "later.txt"), [9]);
            var root = await source.Session.EnsureTreeAsync(TestContext.Current.CancellationToken);
            Assert.Equal(deferTree, root.Children.Any(node => node.Name == "later.txt"));
            var loose = Assert.Single(root.Children, node => node.Name == "shared.dds");
            Assert.Equal(2, loose.Size);
            Assert.Equal(AssetNodeKind.Texture, loose.Kind);
            Assert.Equal(directory, loose.Source);
            Assert.Equal(AssetNodeKind.Model, Assert.Single(root.Children, node => node.Name == "archived.nif").Kind);
            Assert.Equal(new byte[] { 7, 8 }, source.Session.FileSystem.TryReadAllBytes("shared.dds"));
            Assert.Same(root, await source.Session.EnsureTreeAsync(TestContext.Current.CancellationToken));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>A decoder lease retains an old filesystem until work ends after source replacement.</summary>
    [Fact]
    public async Task SourceReplacement_RetainsFilesystemUntilDecoderLeaseEnds()
    {
        var firstFilesystem = new TrackingFilesystem();
        var first = Wrap(firstFilesystem);
        var secondFilesystem = new TrackingFilesystem();
        await using var browser = new BrowserSession();
        await browser.ReplaceAsync(first, TestContext.Current.CancellationToken);
        var snapshot = browser.Current!;
        var decoder = snapshot.AcquireLease();
        await browser.ReplaceAsync(Wrap(secondFilesystem), TestContext.Current.CancellationToken);
        Assert.True(snapshot.CancellationToken.IsCancellationRequested);
        Assert.False(browser.IsCurrent(snapshot));
        Assert.Equal(0, firstFilesystem.DisposalCount);
        await using (var stream = await first.OpenReadAsync(new AssetReference(first.Id, "test.bin"), TestContext.Current.CancellationToken))
            Assert.Equal(7, stream.ReadByte());
        await decoder.DisposeAsync();
        Assert.Equal(1, firstFilesystem.DisposalCount);
        Assert.Equal(0, secondFilesystem.DisposalCount);
    }

    /// <summary>Identical virtual paths from distinct sources cannot be accidentally substituted.</summary>
    [Fact]
    public async Task OpenRead_RejectsReferenceFromAnotherSource()
    {
        await using var source = Wrap(new TrackingFilesystem());
        await Assert.ThrowsAsync<ArgumentException>(async () =>
            await source.OpenReadAsync(new AssetReference("another-source", "test.bin"), TestContext.Current.CancellationToken));
    }

    /// <summary>Releasing Assets does not dispose the source still owned by the Explore workspace.</summary>
    [Fact]
    public async Task PaneDetach_LeavesWorkspaceSourceReadable()
    {
        var filesystem = new TrackingFilesystem();
        var source = Wrap(filesystem);
        await using var workspace = new BrowserSession();
        await workspace.ReplaceAsync(source, TestContext.Current.CancellationToken);
        var snapshot = workspace.Current!;
        var pane = snapshot.AcquireLease();
        await pane.DisposeAsync();
        Assert.True(workspace.IsCurrent(snapshot));
        Assert.False(snapshot.CancellationToken.IsCancellationRequested);
        Assert.Equal(0, filesystem.DisposalCount);
        await using var stream = await source.OpenReadAsync(new AssetReference(source.Id, "test.bin"),
            TestContext.Current.CancellationToken);
        Assert.Equal(7, stream.ReadByte());
    }

    /// <summary>Replacement retains the old filesystem until both pane and decoder release it, exactly once.</summary>
    [Fact]
    public async Task Replacement_RetiresOldSourceOnlyAfterItsFinalLease()
    {
        var oldFilesystem = new TrackingFilesystem();
        var oldSource = Wrap(oldFilesystem);
        var newFilesystem = new TrackingFilesystem();
        await using var workspace = new BrowserSession();
        await workspace.ReplaceAsync(oldSource, TestContext.Current.CancellationToken);
        var old = workspace.Current!;
        var pane = old.AcquireLease();
        var decoder = old.AcquireLease();
        await workspace.ReplaceAsync(Wrap(newFilesystem), TestContext.Current.CancellationToken);
        Assert.False(workspace.IsCurrent(old));
        Assert.True(old.CancellationToken.IsCancellationRequested);
        await pane.DisposeAsync();
        Assert.Equal(0, oldFilesystem.DisposalCount);
        await using (var stream = await oldSource.OpenReadAsync(new AssetReference(oldSource.Id, "test.bin"),
                         TestContext.Current.CancellationToken))
        {
            Assert.Equal(7, stream.ReadByte());
        }
        await decoder.DisposeAsync();
        Assert.Equal(1, oldFilesystem.DisposalCount);
        Assert.Equal(0, newFilesystem.DisposalCount);
        await pane.DisposeAsync();
        await decoder.DisposeAsync();
        Assert.Equal(1, oldFilesystem.DisposalCount);
    }

    private static BethesdaBrowseSource Wrap(TrackingFilesystem filesystem) =>
        new(new AssetBrowseSession(filesystem, "test", "test", AssetTreeBuilder.Build(filesystem, "test")));

    /// <summary>An in-memory filesystem that exposes precisely when its owning source is released.</summary>
    private sealed class TrackingFilesystem : IGameFileSystem
    {
        public int DisposalCount { get; private set; }
        public string Label => "test";
        public bool Exists(string path) => path == "test.bin";
        public GameFileEntry? TryStat(string path) => Exists(path) ? new GameFileEntry(path, 1, Label) : null;
        public byte[]? TryReadAllBytes(string path)
        {
            ObjectDisposedException.ThrowIf(DisposalCount > 0, this);
            return Exists(path) ? [7] : null;
        }
        public GameFileReadResult? TryReadAllBytesBounded(string path, long maximumBytes) =>
            maximumBytes >= 1 && TryStat(path) is { } entry && TryReadAllBytes(path) is { } bytes
                ? new GameFileReadResult(entry, bytes) : null;
        public IEnumerable<GameFileEntry> EnumerateFiles(string? prefix = null) =>
            [new GameFileEntry("test.bin", 1, Label)];
        public GameFileEnumerationPage EnumerateFilesBounded(string? prefix, int maximumEntries) =>
            new(EnumerateFiles(prefix).Take(maximumEntries).ToArray(), maximumEntries < 1);
        public void Dispose() => DisposalCount++;
    }
}
