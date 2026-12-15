using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Textures;

public sealed class SelectedMaterialCacheTests
{
    private const string MaterialPath = @"materials\test\sample.bgsm";
    private const string DiffusePath = @"textures\test\first.dds";

    [Theory]
    [InlineData(2, false)]
    [InlineData(22, false)]
    [InlineData(2, true)]
    [InlineData(22, true)]
    public void MoreThanReceiptLimitLookupsReadOnceAndReplayTheOriginalReceipt(int version, bool effect)
    {
        using var files = new Files();
        var path = effect ? Path.ChangeExtension(MaterialPath, ".bgem") : MaterialPath;
        var bytes = Material(DiffusePath, version, effect);
        files.Write(0, path, bytes);
        using var resolver = files.Resolver();
        var selection = resolver.AssetSelection!;
        BgsmMaterial? expected = null;
        AssetSelectionReceipt? original = null;
        using var parent = selection.CaptureReads();

        for (var index = 0; index < 5000; index++)
        {
            using var reads = selection.CaptureReads();
            var request = index % 2 == 0 ? path : "C:/Build/PC/Data/" + path.Replace('\\', '/').ToUpperInvariant();
            var material = Assert.IsType<BgsmMaterial>(resolver.TryGetMaterial(request));
            var receipt = Assert.Single(reads.Receipts);
            if (expected is null) { expected = material; original = receipt; }
            else { Assert.Same(expected, material); Assert.Same(original, receipt); }
            Assert.Equal(DiffusePath, material.Diffuse);
            Assert.Equal(effect, material.IsEffect);
            Assert.Equal((byte)version, material.Version);
            Assert.Equal(0.75f, material.Alpha);
        }

        Assert.Equal(1, selection.Sequence);
        Assert.False(selection.ReceiptsTruncated);
        Assert.Equal(1, resolver.SelectedMaterialCacheEntryCount);
        Assert.Same(original, Assert.Single(parent.Receipts));
        Assert.Same(original, Assert.Single(selection.Receipts()));
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(bytes)), original!.PayloadSha256);
        Assert.Equal("read", Assert.Single(original.Attempts).Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CurrentQualificationSeesReplacementOrNewHigherPriorityCandidate(bool firstExisted)
    {
        using var files = new Files();
        files.Write(1, MaterialPath, Material(DiffusePath));
        if (firstExisted) files.Write(0, MaterialPath, Material(DiffusePath));
        using var resolver = files.Resolver();
        var old = Assert.IsType<BgsmMaterial>(resolver.TryGetMaterial(MaterialPath));
        var selection = resolver.AssetSelection!;
        var previous = selection.LastReceipt(MaterialPath)!;
        var replacement = Material(@"textures\test\other.dds"); // Same encoded length, different stat and payload.
        var winner = files.Write(0, MaterialPath, replacement);
        files.EndRevalidationEpoch();

        using var reads = selection.CaptureReads();
        var current = Assert.IsType<BgsmMaterial>(resolver.TryGetMaterial(MaterialPath));
        Assert.NotSame(old, current);
        Assert.Equal(@"textures\test\other.dds", current.Diffuse);
        var receipt = Assert.Single(reads.Receipts);
        Assert.NotSame(previous, receipt);
        Assert.Equal(winner, receipt.Selected!.SourcePath);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(replacement)), receipt.PayloadSha256);
        Assert.Same(current, resolver.TryGetMaterial(MaterialPath));
        Assert.Equal(2, selection.Sequence);
        Assert.Equal(1, resolver.SelectedMaterialCacheEntryCount);
    }

    [Fact]
    public void ReplacingOnePathDoesNotAccumulateMaterialVersions()
    {
        using var files = new Files();
        files.Write(0, MaterialPath, Material(DiffusePath));
        using var resolver = files.Resolver();
        for (var index = 0; index < 32; index++)
        {
            var diffuse = $@"textures\test\version-{index}.dds";
            files.Write(0, MaterialPath, Material(diffuse));
            Assert.Equal(diffuse, resolver.TryGetMaterial(MaterialPath)!.Diffuse);
            Assert.Equal(1, resolver.SelectedMaterialCacheEntryCount);
        }
        Assert.Equal(32, resolver.AssetSelection!.Sequence);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingAndMalformedMaterialsRemainRetryableAndRecoveryCanCache(bool malformed)
    {
        using var files = new Files();
        if (malformed) files.Write(0, MaterialPath, [1, 2, 3]);
        using var resolver = files.Resolver();
        for (var index = 0; index < 8; index++)
        {
            Assert.Null(resolver.TryGetMaterial(MaterialPath));
            Assert.Equal(index + 1, resolver.AssetSelection!.Sequence);
            Assert.Equal(0, resolver.SelectedMaterialCacheEntryCount);
        }
        files.Write(0, MaterialPath, Material(DiffusePath));
        Assert.Equal(DiffusePath, resolver.TryGetMaterial(MaterialPath)!.Diffuse);
        // The first recovered read may replace a failure-sequence qualification; the next clean read is stable.
        var cached = resolver.TryGetMaterial(MaterialPath);
        var sequence = resolver.AssetSelection!.Sequence;
        Assert.Same(cached, resolver.TryGetMaterial(MaterialPath));
        Assert.Equal(sequence, resolver.AssetSelection.Sequence);
        Assert.Equal(1, resolver.SelectedMaterialCacheEntryCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TemporarilyUnreadableCandidateIsRetriedWithoutMetadataChange(bool fallback)
    {
        using var files = new Files();
        var winner = files.Write(0, MaterialPath, Material(DiffusePath));
        if (fallback) files.Write(1, MaterialPath, Material(@"textures\test\lower.dds"));
        var stamp = File.GetLastWriteTimeUtc(winner);
        using var resolver = files.Resolver();
        using (var locked = new FileStream(winner, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            for (var index = 0; index < 3; index++)
            {
                Assert.Equal(fallback ? @"textures\test\lower.dds" : null, resolver.TryGetMaterial(MaterialPath)?.Diffuse);
                Assert.Equal(0, resolver.SelectedMaterialCacheEntryCount);
                Assert.Contains(resolver.AssetSelection!.LastReceipt(MaterialPath)!.Attempts,
                    attempt => attempt.Status.StartsWith("read-failed:", StringComparison.Ordinal));
            }
        }
        Assert.Equal(stamp, File.GetLastWriteTimeUtc(winner));
        Assert.Equal(DiffusePath, resolver.TryGetMaterial(MaterialPath)!.Diffuse);
        var cached = resolver.TryGetMaterial(MaterialPath);
        var sequence = resolver.AssetSelection!.Sequence;
        Assert.Same(cached, resolver.TryGetMaterial(MaterialPath));
        Assert.Equal(sequence, resolver.AssetSelection.Sequence);
        Assert.Equal(winner, resolver.AssetSelection.LastReceipt(MaterialPath)!.Selected!.SourcePath);
    }

    [Fact]
    public void MalformedHigherCandidateDoesNotCacheItsSuccessfulFallback()
    {
        using var files = new Files();
        files.Write(0, MaterialPath, [1, 2, 3]);
        files.Write(1, MaterialPath, Material(@"textures\test\lower.dds"));
        using var resolver = files.Resolver();
        for (var index = 0; index < 3; index++)
        {
            using var reads = resolver.AssetSelection!.CaptureReads();
            Assert.Equal(@"textures\test\lower.dds", resolver.TryGetMaterial(MaterialPath)!.Diffuse);
            var receipt = Assert.Single(reads.Receipts);
            Assert.Equal(AssetSelectionStatus.Selected, receipt.Status);
            Assert.Equal(new[] { "decode-unavailable", "read" }, receipt.Attempts.Select(attempt => attempt.Status));
            Assert.Equal(0, resolver.SelectedMaterialCacheEntryCount);
        }
        files.Write(0, MaterialPath, Material(DiffusePath));
        Assert.Equal(DiffusePath, resolver.TryGetMaterial(MaterialPath)!.Diffuse);
        Assert.Equal(0, resolver.AssetSelection!.LastReceipt(MaterialPath)!.Selected!.MountIndex);
    }

    [Fact]
    public void NewProbeFailureInvalidatesEvenWhenCandidateListIsUnchanged()
    {
        using var files = new Files();
        files.Write(1, MaterialPath, Material(DiffusePath));
        using var resolver = files.Resolver();
        var first = resolver.TryGetMaterial(MaterialPath);
        var before = resolver.AssetSelection!.LastReceipt(MaterialPath)!;
        files.RemoveEmptySource(0);
        files.EndRevalidationEpoch();

        using var reads = resolver.AssetSelection.CaptureReads();
        Assert.NotSame(first, resolver.TryGetMaterial(MaterialPath));
        var after = Assert.Single(reads.Receipts);
        Assert.Equal(before.Candidates.ToArray(), after.Candidates.ToArray());
        Assert.Contains(after.Attempts, attempt => attempt.Status.StartsWith("source-unavailable:", StringComparison.Ordinal));
        Assert.Equal(0, resolver.SelectedMaterialCacheEntryCount);
        files.Write(0, MaterialPath, Material(@"textures\test\other.dds"));
        Assert.Equal(@"textures\test\other.dds", resolver.TryGetMaterial(MaterialPath)!.Diffuse);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(8)]
    public async Task ConcurrentFirstLookupsShareOneReadPerPathAndEachScopeKeepsItsReceipt(int pathCount)
    {
        using var files = new Files();
        for (var index = 0; index < pathCount; index++)
            files.Write(0, PathFor(index), Material($@"textures\test\parallel-{index}.dds"));
        using var resolver = files.Resolver();
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks = Enumerable.Range(0, 32).Select(index => Task.Run(async () =>
        {
            await start.Task;
            var pathIndex = index % pathCount;
            var path = PathFor(pathIndex);
            using var reads = resolver.AssetSelection!.CaptureReads();
            var material = Assert.IsType<BgsmMaterial>(resolver.TryGetMaterial(path));
            var receipt = Assert.Single(reads.Receipts);
            Assert.Equal($@"textures\test\parallel-{pathIndex}.dds", material.Diffuse);
            Assert.Equal(path, receipt.RequestedPath);
            return (Path: path, Material: material, Receipt: receipt);
        })).ToArray();
        start.SetResult();
        var values = await Task.WhenAll(tasks);
        foreach (var group in values.GroupBy(value => value.Path))
        {
            var first = group.First();
            Assert.All(group, value =>
            {
                Assert.Same(first.Material, value.Material);
                Assert.Same(first.Receipt, value.Receipt);
            });
        }

        Assert.Equal(pathCount, resolver.AssetSelection!.Sequence);
        Assert.Equal(pathCount, resolver.SelectedMaterialCacheEntryCount);
        Assert.False(resolver.AssetSelection.ReceiptsTruncated);
    }

    [Fact]
    public void MaterialReceiptsNeverOverwriteTheTexturesDiffuseDependency()
    {
        using var files = new Files();
        files.Write(0, MaterialPath, Material(DiffusePath));
        files.Write(0, DiffusePath, PixelDds(31));
        using var resolver = files.Resolver();
        var texture = Assert.IsType<BethesdaMultitool.Core.Formats.Dds.DecodedTexture>(resolver.GetTexture(MaterialPath));
        var dependencies = resolver.ObservedReads(MaterialPath).ToArray();
        Assert.Equal(2, dependencies.Length);
        Assert.Contains(dependencies, receipt => receipt.RequestedPath == DiffusePath);

        using (var reads = resolver.AssetSelection!.CaptureReads())
        {
            var material = resolver.TryGetMaterial(MaterialPath);
            Assert.Same(material, resolver.TryGetMaterial(MaterialPath));
            Assert.Equal(MaterialPath, Assert.Single(reads.Receipts).RequestedPath);
        }
        Assert.Equal(dependencies, resolver.ObservedReads(MaterialPath));
        files.Write(0, DiffusePath, PixelDds(95));
        var changed = Assert.IsType<BethesdaMultitool.Core.Formats.Dds.DecodedTexture>(resolver.GetTexture(MaterialPath));
        Assert.NotSame(texture, changed);
        Assert.Equal(31, texture.MipLevels[0].Pixels[0]);
        Assert.Equal(95, changed.MipLevels[0].Pixels[0]);
    }

    [Fact]
    public void BoundedCacheEvictsLeastRecentMaterialAndDoesNotRelaxReceiptCap()
    {
        using var files = new Files();
        var bytes = Material(DiffusePath);
        for (var index = 0; index <= 4096; index++) files.Write(0, PathFor(index), bytes);
        using var resolver = files.Resolver();
        var first = resolver.TryGetMaterial(PathFor(0));
        var second = resolver.TryGetMaterial(PathFor(1));
        for (var index = 2; index < 4096; index++) Assert.NotNull(resolver.TryGetMaterial(PathFor(index)));
        Assert.Equal(4096, resolver.SelectedMaterialCacheEntryCount);
        Assert.Same(first, resolver.TryGetMaterial(PathFor(0))); // Keep zero most recent; one becomes the victim.
        Assert.NotNull(resolver.TryGetMaterial(PathFor(4096)));
        Assert.Equal(4096, resolver.SelectedMaterialCacheEntryCount);
        var sequence = resolver.AssetSelection!.Sequence;
        Assert.Same(first, resolver.TryGetMaterial(PathFor(0)));
        Assert.Equal(sequence, resolver.AssetSelection.Sequence);
        using var reads = resolver.AssetSelection.CaptureReads();
        Assert.NotSame(second, resolver.TryGetMaterial(PathFor(1)));
        Assert.Equal(sequence + 1, Assert.Single(reads.Receipts).Sequence);
        Assert.Equal(4096, resolver.SelectedMaterialCacheEntryCount);
        Assert.True(resolver.AssetSelection.ReceiptsTruncated); // 4,097 distinct actual reads still exceed the unchanged cap.
        Assert.Equal(4096, resolver.AssetSelection.Receipts().Length);
    }

    [Fact]
    public void DisposedResolverDropsEntriesAndCannotReplayAReleasedSourcesMaterial()
    {
        using var files = new Files();
        files.Write(0, MaterialPath, Material(DiffusePath));
        using var resolver = files.Resolver();
        Assert.NotNull(resolver.TryGetMaterial(MaterialPath));
        resolver.Dispose();
        Assert.Equal(0, resolver.SelectedMaterialCacheEntryCount);
        Assert.Throws<ObjectDisposedException>(() => resolver.TryGetMaterial(MaterialPath));
        Assert.Throws<ObjectDisposedException>(() => resolver.AssetSelection!.Probe(MaterialPath));
    }

    private static string PathFor(int index) => $@"materials\test\entry-{index}.bgsm";

    private static byte[] Material(string diffuse, int version = 2, bool effect = false)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        writer.Write(Encoding.ASCII.GetBytes(effect ? "BGEM" : "BGSM"));
        writer.Write((uint)version);
        writer.Write(new byte[(version == 2 ? 63 : 60) - 8]);
        var path = Encoding.ASCII.GetBytes(diffuse);
        writer.Write((uint)path.Length + 1);
        writer.Write(path);
        writer.Write((byte)0);
        var bytes = stream.ToArray();
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(28), 0.75f);
        return bytes;
    }

    private static byte[] PixelDds(byte red)
    {
        var bytes = new byte[132];
        "DDS "u8.CopyTo(bytes);
        Word(4, 124); Word(8, 0x100F); Word(12, 1); Word(16, 1); Word(20, 4); Word(28, 1);
        Word(76, 32); Word(80, 0x41); Word(88, 32);
        Word(92, 0x000000FF); Word(96, 0x0000FF00); Word(100, 0x00FF0000); Word(104, 0xFF000000);
        Word(108, 0x1000);
        bytes[128] = red; bytes[129] = 63; bytes[130] = 95; bytes[131] = 255;
        return bytes;
        void Word(int offset, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset, 4), value);
    }

    /// <summary>A clock that moves only when the test advances it.</summary>
    private sealed class ManualClock : TimeProvider
    {
        private long _timestamp = TimeSpan.TicksPerDay;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Interlocked.Read(ref _timestamp);

        internal void Advance(TimeSpan elapsed) => Interlocked.Add(ref _timestamp, elapsed.Ticks);
    }

    private sealed class Files : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), $"BmtSelectedMaterialCache-{Guid.NewGuid():N}");
        private readonly string[] _sources;
        private readonly ManualClock _clock = new();
        private int _writes;

        internal Files()
        {
            _sources = [Path.Combine(_root, "first"), Path.Combine(_root, "second")];
            foreach (var source in _sources) Directory.CreateDirectory(source);
        }

        internal string Write(int source, string path, byte[] bytes)
        {
            var full = Path.Combine(_sources[source], path.Replace('\\', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllBytes(full, bytes);
            File.SetLastWriteTimeUtc(full, new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(++_writes));
            return full;
        }

        internal void RemoveEmptySource(int source) => Directory.Delete(_sources[source]);
        internal NifTextureResolver Resolver() => new(AssetSourcePlan.FromPaths(_sources), _clock);

        /// <summary>A lookup may rely on what it saw earlier in the epoch; after it, every change on disk is seen.</summary>
        internal void EndRevalidationEpoch() => _clock.Advance(AssetSelectionSession.RevalidationEpochLength);

        public void Dispose() => Directory.Delete(_root, recursive: true);
    }
}
