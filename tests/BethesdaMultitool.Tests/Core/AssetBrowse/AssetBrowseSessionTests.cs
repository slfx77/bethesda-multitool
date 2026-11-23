using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Vfs;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Pins the <see cref="AssetBrowseSession" /> lifecycle: factory-built trees over a loose
///     directory and a synthetic BSA, filesystem ownership on dispose, and double-dispose safety.
/// </summary>
public sealed class AssetBrowseSessionTests
{
    private static string NewTempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "assetbrowse-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void DeleteTempDir(string dir)
    {
        try
        {
            Directory.Delete(dir, true);
        }
        catch (IOException)
        {
            // Best-effort cleanup; leaked temp dirs are harmless.
        }
    }

    [Fact]
    public void OpenFolder_BuildsExpectedTree_AndDoubleDisposeIsNoOp()
    {
        var dir = NewTempDir();
        try
        {
            Directory.CreateDirectory(Path.Combine(dir, "textures"));
            File.WriteAllBytes(Path.Combine(dir, "textures", "a.dds"), new byte[16]);
            File.WriteAllBytes(Path.Combine(dir, "readme.txt"), new byte[5]);

            var session = AssetBrowseSession.OpenFolder(dir);
            try
            {
                Assert.Equal(Path.GetFullPath(dir), session.SourcePath);
                Assert.Equal(Path.GetFileName(dir), session.SourceLabel);
                Assert.Equal(session.SourceLabel, session.Root.Name);
                Assert.Equal(AssetNodeKind.Folder, session.Root.Kind);

                Assert.Equal(2, session.Root.Children.Count);
                var textures = session.Root.Children[0]; // folders sort first
                Assert.Equal("textures", textures.Name);
                Assert.Equal(AssetNodeKind.Folder, textures.Kind);
                var dds = Assert.Single(textures.Children);
                Assert.Equal("a.dds", dds.Name);
                Assert.Equal(AssetNodeKind.Texture, dds.Kind);
                Assert.Equal(16L, dds.Size);
                Assert.Equal(@"textures\a.dds", dds.VirtualPath);

                var readme = session.Root.Children[1];
                Assert.Equal("readme.txt", readme.Name);
                Assert.Equal(AssetNodeKind.Text, readme.Kind);
                Assert.Equal(5L, readme.Size);

                Assert.True(session.FileSystem.Exists("textures/a.dds"));
            }
            finally
            {
                session.Dispose();
                session.Dispose(); // double-dispose must not throw
            }
        }
        finally
        {
            DeleteTempDir(dir);
        }
    }

    [Fact]
    public void OpenArchive_BuildsTreeFromSyntheticBsa()
    {
        var dir = NewTempDir();
        try
        {
            var bsaPath = Path.Combine(dir, "browse.bsa");
            using (var writer = new BsaWriter(false))
            {
                writer.AddFile(@"meshes\clutter\bucket.nif", new byte[32]);
                writer.AddFile(@"textures\clutter\bucket.dds", new byte[48]);
                writer.Write(bsaPath);
            }

            using var session = AssetBrowseSession.OpenArchive(bsaPath);

            Assert.Equal("browse.bsa", session.SourceLabel);
            Assert.Equal(Path.GetFullPath(bsaPath), session.SourcePath);
            Assert.Equal(new[] { "meshes", "textures" },
                session.Root.Children.Select(n => n.Name).ToArray());

            var meshes = session.Root.Children[0];
            var clutter = Assert.Single(meshes.Children);
            var nif = Assert.Single(clutter.Children);
            Assert.Equal("bucket.nif", nif.Name);
            Assert.Equal(AssetNodeKind.Model, nif.Kind);
            Assert.Equal(32L, nif.Size);

            Assert.Equal(32, session.FileSystem.TryReadAllBytes(@"meshes\clutter\bucket.nif")!.Length);
        }
        finally
        {
            DeleteTempDir(dir);
        }
    }

    [Fact]
    public void Dispose_DisposesOwnedFileSystemExactlyOnce()
    {
        var fake = new FakeGameFileSystem(("a.dds", 4));
        var root = AssetTreeBuilder.Build(fake, "fake");
        var session = new AssetBrowseSession(fake, "fake", "fake", root);

        Assert.Equal(0, fake.DisposeCount);
        session.Dispose();
        Assert.Equal(1, fake.DisposeCount);
        session.Dispose();
        Assert.Equal(1, fake.DisposeCount); // second dispose must not re-dispose the filesystem
        Assert.Same(root, session.Root); // the tree stays readable after dispose
    }

    /// <summary>Mounting and payload access do not enumerate; consumers share one complete tree thereafter.</summary>
    [Fact]
    public async Task DeferredTree_EnumeratesOnlyOnDemand_AndCachesOneSuccessfulConstruction()
    {
        var filesystem = new CountingFilesystem();
        using var session = new AssetBrowseSession(filesystem, "test", "test", sniffContent: false);
        Assert.False(session.IsTreePrepared);
        Assert.Equal(new byte[] { 7 }, session.FileSystem.TryReadAllBytes("test.dds"));
        Assert.Equal(0, filesystem.EnumerationCount);

        var first = session.EnsureTreeAsync(TestContext.Current.CancellationToken);
        var second = session.EnsureTreeAsync(TestContext.Current.CancellationToken);
        var root = await first;
        Assert.Same(root, await second);
        Assert.Same(root, await session.EnsureTreeAsync(TestContext.Current.CancellationToken));
        Assert.Same(root, session.Root);
        Assert.Equal(AssetNodeKind.Texture, Assert.Single(root.Children).Kind);
        Assert.Equal(1, filesystem.EnumerationCount);
    }

    /// <summary>One caller leaving cannot cancel construction still demanded by another caller.</summary>
    [Fact]
    public async Task DeferredTree_CancelingOneWaiterPreservesTheSharedConstruction()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        var filesystem = new CountingFilesystem
        {
            BeforeEnumeration = () =>
            {
                entered.TrySetResult();
                release.Wait(TestContext.Current.CancellationToken);
            }
        };
        using var session = new AssetBrowseSession(filesystem, "test", "test", sniffContent: false);
        using var canceled = new CancellationTokenSource();
        var first = session.EnsureTreeAsync(canceled.Token);
        var survivor = session.EnsureTreeAsync(TestContext.Current.CancellationToken);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            await canceled.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await first);
            Assert.False(survivor.IsCompleted);
            Assert.Equal(0, filesystem.DisposeCount);
        }
        finally
        {
            release.Set();
        }
        Assert.Same(await survivor, session.Root);
        Assert.Equal(1, filesystem.EnumerationCount);
    }

    /// <summary>A partially built tree is never published; the next actual demand retries the same mounted source.</summary>
    [Fact]
    public async Task DeferredTree_FailedEnumerationCanRetryWithoutPublishingPartialNodes()
    {
        var filesystem = new CountingFilesystem { Entries = EntriesWithFirstFailure };
        using var session = new AssetBrowseSession(filesystem, "test", "test", sniffContent: false);
        await Assert.ThrowsAsync<IOException>(async () =>
            await session.EnsureTreeAsync(TestContext.Current.CancellationToken));
        Assert.False(session.IsTreePrepared);
        var root = await session.EnsureTreeAsync(TestContext.Current.CancellationToken);
        Assert.Equal("complete.nif", Assert.Single(root.Children).Name);
        Assert.Equal(2, filesystem.EnumerationCount);
        Assert.Equal(0, filesystem.DisposeCount);
    }

    /// <summary>Retirement closes admission immediately but does not dispose a filesystem still being enumerated.</summary>
    [Fact]
    public async Task DeferredTree_RetirementDrainsTheWorkerAndRejectsLatePublication()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        var filesystem = new CountingFilesystem
        {
            BeforeEnumeration = () =>
            {
                entered.TrySetResult();
                release.Wait(TestContext.Current.CancellationToken);
            }
        };
        using var session = new AssetBrowseSession(filesystem, "test", "test", sniffContent: false);
        var preparation = session.EnsureTreeAsync(TestContext.Current.CancellationToken);
        Task? disposal = null;
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            disposal = Task.Run(session.Dispose, TestContext.Current.CancellationToken);
            Assert.True(SpinWait.SpinUntil(() => IsRetired(session), TimeSpan.FromSeconds(10)));
            Assert.False(disposal.IsCompleted);
            Assert.Equal(0, filesystem.DisposeCount);
        }
        finally
        {
            release.Set();
            if (disposal is not null)
            {
                await disposal;
            }
        }
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await preparation);
        Assert.False(session.IsTreePrepared);
        Assert.False(filesystem.DisposedDuringEnumeration);
        Assert.Equal(1, filesystem.DisposeCount);
        Assert.Throws<ObjectDisposedException>(() => session.Root);
    }

    /// <summary>Tree ownership must not bypass the existing explicit retry contract after filesystem cleanup fails.</summary>
    [Fact]
    public async Task DeferredTree_FailedDisposalRetainsTheSameFilesystemForRetry()
    {
        var filesystem = new CountingFilesystem { FailFirstDisposal = true };
        var session = new AssetBrowseSession(filesystem, "test", "test", sniffContent: false);
        var root = await session.EnsureTreeAsync(TestContext.Current.CancellationToken);
        Assert.Throws<IOException>(session.Dispose);
        Assert.Throws<ObjectDisposedException>(() => session.FileSystem);
        session.Dispose();
        session.Dispose();
        Assert.Equal(2, filesystem.DisposeCount);
        Assert.Equal(1, filesystem.EnumerationCount);
        Assert.Same(root, session.Root);
    }

    /// <summary>Sources never shown in Assets can retire without walking a single entry.</summary>
    [Fact]
    public void DeferredTree_DisposeBeforeDemandDoesNotEnumerate()
    {
        var filesystem = new CountingFilesystem();
        var session = new AssetBrowseSession(filesystem, "test", "test", sniffContent: false);
        session.Dispose();
        session.Dispose();
        Assert.Equal(0, filesystem.EnumerationCount);
        Assert.Equal(1, filesystem.DisposeCount);
        Assert.Throws<ObjectDisposedException>(() => { _ = session.EnsureTreeAsync(); });
    }

    /// <summary>Non-GUI callers retain the synchronous Root contract even for an explicitly deferred source.</summary>
    [Fact]
    public void DeferredTree_DirectRootConsumerBuildsAndCachesTheTree()
    {
        var filesystem = new CountingFilesystem();
        using var session = new AssetBrowseSession(filesystem, "test", "test", sniffContent: false);
        var root = session.Root;
        Assert.Same(root, session.Root);
        Assert.Equal(1, filesystem.EnumerationCount);
    }

    /// <summary>Cancellation applies to named entries too, including the final MoveNext that produces no entry.</summary>
    [Fact]
    public void TreeBuilder_CancellationAfterLastNamedEntryRejectsTheTree()
    {
        using var cancellation = new CancellationTokenSource();
        using var filesystem = new CountingFilesystem
        {
            Entries = _ => CancelAfterEntry(cancellation)
        };
        Assert.ThrowsAny<OperationCanceledException>(() =>
            AssetTreeBuilder.Build(filesystem, "test", cancellationToken: cancellation.Token));
    }

    private static IEnumerable<GameFileEntry> EntriesWithFirstFailure(int attempt)
    {
        yield return new GameFileEntry(attempt == 1 ? "partial.dds" : "complete.nif", 1, "test");
        if (attempt == 1)
        {
            throw new IOException("Synthetic enumeration failure.");
        }
    }

    private static IEnumerable<GameFileEntry> CancelAfterEntry(CancellationTokenSource cancellation)
    {
        yield return new GameFileEntry("test.dds", 1, "test");
        cancellation.Cancel();
    }

    private static bool IsRetired(AssetBrowseSession session)
    {
        try { _ = session.FileSystem; return false; }
        catch (ObjectDisposedException) { return true; }
    }

    /// <summary>Records the actual enumeration and disposal boundary, with controllable failure and worker gates.</summary>
    private sealed class CountingFilesystem : IGameFileSystem
    {
        private int _enumerations;
        private int _disposals;
        private volatile bool _enumerating;
        public int EnumerationCount => Volatile.Read(ref _enumerations);
        public int DisposeCount => Volatile.Read(ref _disposals);
        public bool DisposedDuringEnumeration { get; private set; }
        public bool FailFirstDisposal { get; init; }
        public Action? BeforeEnumeration { get; init; }
        public Func<int, IEnumerable<GameFileEntry>> Entries { get; init; } =
            _ => [new GameFileEntry("test.dds", 1, "test")];
        public string Label => "test";
        public bool Exists(string path) => path == "test.dds";
        public GameFileEntry? TryStat(string path) => Exists(path) ? new GameFileEntry(path, 1, Label) : null;
        public byte[]? TryReadAllBytes(string path) => Exists(path) ? [7] : null;
        public GameFileReadResult? TryReadAllBytesBounded(string path, long maximumBytes) =>
            maximumBytes >= 1 && TryStat(path) is { } entry ? new GameFileReadResult(entry, [7]) : null;
        public IEnumerable<GameFileEntry> EnumerateFiles(string? prefix = null)
        {
            var attempt = Interlocked.Increment(ref _enumerations);
            _enumerating = true;
            try
            {
                BeforeEnumeration?.Invoke();
                foreach (var entry in Entries(attempt))
                {
                    yield return entry;
                }
            }
            finally
            {
                _enumerating = false;
            }
        }
        public GameFileEnumerationPage EnumerateFilesBounded(string? prefix, int maximumEntries) =>
            new(EnumerateFiles(prefix).Take(maximumEntries).ToArray(), false);
        public void Dispose()
        {
            DisposedDuringEnumeration |= _enumerating;
            if (Interlocked.Increment(ref _disposals) == 1 && FailFirstDisposal)
            {
                throw new IOException("Synthetic disposal failure.");
            }
        }
    }
}
