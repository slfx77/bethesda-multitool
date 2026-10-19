using System.Buffers.Binary;
using System.Reflection;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Browsing;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Vfs;

/// <summary>Actual private archive and layered owners retain failures without reopening retired reads.</summary>
public sealed class GameFileSystemRetirementTests
{
    private static readonly byte[] ExpectedPayload = [7];
    private static readonly string[] SinglePath = ["test.bin"];

    [Fact]
    public void PrivateArchive_RetainsFailedHandleAndRejectsEveryReadRoute()
    {
        using var fixture = new ArchiveFixture();
        var archive = fixture.Archive;
        Assert.IsType<XnGineBsaBackend>(archive.Reader.Backend);
        Assert.Equal(ExpectedPayload, archive.TryReadAllBytes("TEST.BIN"));
        fixture.Handle.RemainingFailures = 1;
        Assert.Throws<IOException>(archive.Dispose);
        AssertArchiveClosed(archive);
        Assert.Equal(1, fixture.Handle.Attempts);
        Assert.Equal(0, fixture.Handle.Successes);
        archive.Dispose();
        archive.Dispose();
        Assert.Equal(2, fixture.Handle.Attempts);
        Assert.Equal(1, fixture.Handle.Successes);
    }

    [Fact]
    public async Task ActualBethesdaFinalLease_RetriesPrivateArchiveHandle()
    {
        using var fixture = new ArchiveFixture();
        fixture.Handle.RemainingFailures = 1;
        var session = new AssetBrowseSession(fixture.Archive, "archive", fixture.Path,
            AssetTreeBuilder.Build(fixture.Archive, "archive"));
        var source = new BethesdaBrowseSource(session);
        await using var browser = new BrowserSession();
        await browser.ReplaceAsync(source, TestContext.Current.CancellationToken);
        var lease = browser.Current!.AcquireLease();
        await browser.DisposeAsync();
        Assert.Equal(0, fixture.Handle.Attempts);
        await Assert.ThrowsAsync<IOException>(async () => await lease.DisposeAsync());
        AssertArchiveClosed(fixture.Archive);
        Assert.Throws<ObjectDisposedException>(() => session.FileSystem);
        await lease.DisposeAsync();
        await lease.DisposeAsync();
        Assert.Equal(2, fixture.Handle.Attempts);
        Assert.Equal(1, fixture.Handle.Successes);
    }

    [Fact]
    public void RetiredLazyArchive_NeverReopensAnUnopenedMount()
    {
        using var fixture = new ArchiveFixture();
        using var lazy = ArchiveFileSystem.CreateLazy(fixture.Path);
        lazy.Dispose();
        // A valid archive exists: a reopened mount would return its actual byte rather than reject.
        AssertArchiveClosed(lazy);
        Assert.Equal(ExpectedPayload, fixture.Archive.TryReadAllBytes("TEST.BIN"));
    }

    [Fact]
    public void PrivateArchive_ReentrantReleaseCannotReadOrReportSettlement()
    {
        using var fixture = new ArchiveFixture();
        fixture.Handle.OnRelease = () =>
        {
            Assert.Throws<InvalidOperationException>(fixture.Archive.Dispose);
            AssertArchiveClosed(fixture.Archive);
            Assert.Equal(0, fixture.Handle.Successes);
        };
        fixture.Archive.Dispose();
        Assert.Equal(1, fixture.Handle.Attempts);
        Assert.Equal(1, fixture.Handle.Successes);
    }

    [Fact]
    public async Task PrivateArchive_OverlappingReleaseRejectsOutsideTheOpenLock()
    {
        using var fixture = new ArchiveFixture();
        var token = TestContext.Current.CancellationToken;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Handle.OnRelease = () =>
        {
            entered.TrySetResult();
            finish.Task.WaitAsync(TimeSpan.FromSeconds(10), token).GetAwaiter().GetResult();
        };
        var first = Task.Run(fixture.Archive.Dispose, token);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), token);
            var overlap = Task.Run(() => Record.Exception(fixture.Archive.Dispose), token);
            Assert.IsType<InvalidOperationException>(
                await overlap.WaitAsync(TimeSpan.FromSeconds(10), token));
            Assert.Equal(1, fixture.Handle.Attempts);
        }
        finally
        {
            finish.TrySetResult();
            await first.WaitAsync(TimeSpan.FromSeconds(10), token);
        }
        Assert.Equal(1, fixture.Handle.Successes);
    }

    [Fact]
    public void LayeredRelease_AttemptsIndependentSiblingsAndRetriesOnlyFailures()
    {
        var first = new RetirementFilesystem { RemainingFailures = 1 };
        var middle = new RetirementFilesystem();
        var last = new RetirementFilesystem { RemainingFailures = 1 };
        using var layers = new LayeredGameFileSystem([first, middle, last]);
        var errors = Assert.Throws<AggregateException>(layers.Dispose);
        Assert.Collection(errors.InnerExceptions,
            error => Assert.IsType<IOException>(error),
            error => Assert.IsType<IOException>(error));
        Assert.Equal(1, first.Attempts);
        Assert.Equal(1, middle.Successes);
        Assert.Equal(1, last.Attempts);
        AssertLayeredClosed(layers);
        layers.Dispose();
        layers.Dispose();
        Assert.Equal(2, first.Attempts);
        Assert.Equal(1, middle.Attempts);
        Assert.Equal(2, last.Attempts);
        Assert.Equal(1, first.Successes);
        Assert.Equal(1, last.Successes);
    }

    [Fact]
    public void LayeredRelease_RetainsConstructionSnapshotAcrossCallerMutation()
    {
        var original = new RetirementFilesystem { RemainingFailures = 1 };
        var replacement = new RetirementFilesystem();
        var input = new List<IGameFileSystem> { original };
        using var layers = new LayeredGameFileSystem(input);
        input[0] = replacement;
        Assert.Same(original, Assert.Single(layers.Layers));
        Assert.Throws<AggregateException>(layers.Dispose);
        input.Clear();
        layers.Dispose();
        Assert.Equal(2, original.Attempts);
        Assert.Equal(0, replacement.Attempts);
    }

    [Fact]
    public void LayeredRelease_ReentryRejectsWithoutSuppressingIndependentChildren()
    {
        var first = new RetirementFilesystem();
        var second = new RetirementFilesystem();
        using var layers = new LayeredGameFileSystem([first, second]);
        first.OnRelease = () =>
        {
            Assert.Throws<InvalidOperationException>(layers.Dispose);
            AssertLayeredClosed(layers);
        };
        layers.Dispose();
        Assert.Equal(1, first.Successes);
        Assert.Equal(1, second.Successes);
        layers.Dispose();
        Assert.Equal(1, second.Attempts);
    }

    [Fact]
    public async Task LayeredRelease_ConcurrentAttemptCannotDrainTheSameOwnerCollection()
    {
        var token = TestContext.Current.CancellationToken;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var child = new RetirementFilesystem();
        using var layers = new LayeredGameFileSystem([child]);
        child.OnRelease = () =>
        {
            entered.TrySetResult();
            finish.Task.WaitAsync(TimeSpan.FromSeconds(10), token).GetAwaiter().GetResult();
        };
        var first = Task.Run(layers.Dispose, token);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), token);
            var overlap = Task.Run(() => Record.Exception(layers.Dispose), token);
            Assert.IsType<InvalidOperationException>(
                await overlap.WaitAsync(TimeSpan.FromSeconds(10), token));
            Assert.Equal(1, child.Attempts);
        }
        finally
        {
            finish.TrySetResult();
            await first.WaitAsync(TimeSpan.FromSeconds(10), token);
        }
        Assert.Equal(1, child.Successes);
    }

    [Fact]
    public void NonOwningLayeredRetirement_DoesNotReleaseItsBorrowedChildren()
    {
        using var child = new RetirementFilesystem();
        using var layers = new LayeredGameFileSystem([child], ownsLayers: false);
        layers.Dispose();
        AssertLayeredClosed(layers);
        Assert.Equal(0, child.Attempts);
        Assert.Equal(ExpectedPayload, child.TryReadAllBytes("test.bin"));
    }

    private static void AssertArchiveClosed(ArchiveFileSystem archive)
    {
        Assert.Throws<ObjectDisposedException>(() => archive.Reader);
        Assert.Throws<ObjectDisposedException>(() => archive.Exists("TEST.BIN"));
        Assert.Throws<ObjectDisposedException>(() => archive.TryStat("TEST.BIN"));
        Assert.Throws<ObjectDisposedException>(() => archive.TryReadAllBytes("TEST.BIN"));
        Assert.Throws<ObjectDisposedException>(() => archive.TryReadAllBytesBounded("TEST.BIN", 1));
        Assert.Throws<ObjectDisposedException>(() => archive.EnumerateFiles().ToArray());
        Assert.Throws<ObjectDisposedException>(() => archive.EnumerateFilesBounded(null, 1));
    }

    private static void AssertLayeredClosed(LayeredGameFileSystem layers)
    {
        Assert.Throws<ObjectDisposedException>(() => layers.Exists("test.bin"));
        Assert.Throws<ObjectDisposedException>(() => layers.TryStat("test.bin"));
        Assert.Throws<ObjectDisposedException>(() => layers.TryReadAllBytes("test.bin"));
        Assert.Throws<ObjectDisposedException>(() => layers.TryReadAllBytesBounded("test.bin", 1));
        Assert.Throws<ObjectDisposedException>(() => layers.EnumerateFiles().ToArray());
        Assert.Throws<ObjectDisposedException>(() => layers.EnumerateFilesBounded(null, 1));
        Assert.Throws<ObjectDisposedException>(() => layers.TryReadFirstAvailable(SinglePath));
    }

    /// <summary>Real XnGine mapping plus a controlled failing wrapper around its exact private owner.</summary>
    private sealed class ArchiveFixture : IDisposable
    {
        private static readonly FieldInfo HandleField = typeof(ArchiveFileSystem)
            .GetField("_handle", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Archive ownership injection seam changed.");

        public ArchiveFixture()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"retire-xngine-{Guid.NewGuid():N}.bsa");
            var bytes = new byte[23]; // 4-byte header, one payload byte, one 18-byte named directory record
            BinaryPrimitives.WriteUInt16LittleEndian(bytes, 1);
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), 0x0100);
            bytes[4] = 7;
            "TEST.BIN"u8.CopyTo(bytes.AsSpan(5));
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(19), 1);
            File.WriteAllBytes(Path, bytes);
            Archive = new ArchiveFileSystem(Path);
            Handle = new ForwardingHandle(Assert.IsType<ArchiveReader>(HandleField.GetValue(Archive)));
            HandleField.SetValue(Archive, Handle);
        }

        public string Path { get; }
        public ArchiveFileSystem Archive { get; }
        public ForwardingHandle Handle { get; }

        public void Dispose()
        {
            Handle.RemainingFailures = 0;
            Handle.OnRelease = null;
            Archive.Dispose();
            File.Delete(Path);
        }
    }

    private sealed class ForwardingHandle(ArchiveReader inner) : IDisposable
    {
        public int RemainingFailures { get; set; }
        public int Attempts { get; private set; }
        public int Successes { get; private set; }
        public Action? OnRelease { get; set; }

        public void Dispose()
        {
            Attempts++;
            OnRelease?.Invoke();
            if (RemainingFailures > 0)
            {
                RemainingFailures--;
#pragma warning disable S3877 // Fault injection must throw before releasing the private archive owner so retry retention is exercised.
                throw new IOException("Controlled private archive release failure.");
#pragma warning restore S3877
            }
            inner.Dispose();
            Successes++;
        }
    }
}

/// <summary>Small deterministic child retaining failed releases for tests of the actual outer owners.</summary>
internal sealed class RetirementFilesystem : IGameFileSystem
{
    private static readonly byte[] Payload = [7];
    private int _attempts;
    private int _successes;

    public int RemainingFailures { get; set; }
    public Action? OnRelease { get; set; }
    public int Attempts => Volatile.Read(ref _attempts);
    public int Successes => Volatile.Read(ref _successes);
    public string Label => "test";
    public bool Exists(string path) => path == "test.bin";
    public GameFileEntry? TryStat(string path) => Exists(path) ? new GameFileEntry(path, 1, Label) : null;
    public byte[]? TryReadAllBytes(string path)
    {
        ObjectDisposedException.ThrowIf(Successes > 0, this);
        return Exists(path) ? Payload.ToArray() : null;
    }
    public GameFileReadResult? TryReadAllBytesBounded(string path, long maximumBytes) =>
        maximumBytes >= 1 && TryStat(path) is { } entry && TryReadAllBytes(path) is { } bytes
            ? new GameFileReadResult(entry, bytes) : null;
    public IEnumerable<GameFileEntry> EnumerateFiles(string? prefix = null) =>
        [new GameFileEntry("test.bin", 1, Label)];
    public GameFileEnumerationPage EnumerateFilesBounded(string? prefix, int maximumEntries) =>
        new(EnumerateFiles(prefix).Take(maximumEntries).ToArray(), maximumEntries < 1);
    public void Dispose()
    {
        Interlocked.Increment(ref _attempts);
        OnRelease?.Invoke();
        if (RemainingFailures > 0)
        {
            RemainingFailures--;
#pragma warning disable S3877 // Fault injection must throw before counting a child release as successful so sibling cleanup and retry are exercised.
            throw new IOException("Controlled filesystem release failure.");
#pragma warning restore S3877
        }
        Interlocked.Increment(ref _successes);
    }
}
