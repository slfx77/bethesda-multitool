using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Xngine;

/// <summary>Exact raw-byte reuse within nested reads, with occurrence, budget, palette and lifetime controls.</summary>
public sealed class XnGineCompanionReadCacheTests
{
    [Fact]
    public async Task NestedReads_ReuseTheBufferButResolveAndAccountIndependently()
    {
        await using var scope = new BethesdaModelReadCache();
        var source = new CountingSource();
        var item = source.Add("TEXTURE.042", [1, 2, 3, 4]);
        var resolutions = 0;
        ModelCompanionResolver resolver = (_, _, _) =>
        {
            resolutions++;
            return ValueTask.FromResult<IReadOnlyList<ModelSourceItem>>([item]);
        };
        var first = Store(scope, item, resolver, 4);
        var second = Store(scope, item, resolver, 4);
        var a = Assert.IsType<XnGineCompanionFile>(first.TryRead("TEXTURE.042", out var aReason));
        var b = Assert.IsType<XnGineCompanionFile>(second.TryRead("texture.042", out var bReason));
        Assert.Null(aReason);
        Assert.Null(bReason);
        Assert.Same(a.Bytes, b.Bytes);
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, b.Bytes);
        Assert.Equal(a.Sha256, b.Sha256);
        Assert.Equal("texture.042", b.RequestedName);
        Assert.Equal(4L, first.BytesRead);
        Assert.Equal(4L, second.BytesRead);
        Assert.Equal(2, resolutions);
        Assert.Equal(1, source.Opens);
        Assert.Single(first.Loaded);
        Assert.Single(second.Loaded);
    }

    [Fact]
    public async Task Reuse_DoesNotBypassAmbiguityAllowanceOrCancellation()
    {
        await using var scope = new BethesdaModelReadCache();
        var source = new CountingSource();
        var item = source.Add("TEXTURE.042", [1, 2, 3, 4]);
        ModelCompanionResolver exact = (_, _, _) => ValueTask.FromResult<IReadOnlyList<ModelSourceItem>>([item]);
        Assert.NotNull(Store(scope, item, exact, 4).TryRead("TEXTURE.042", out _));
        Assert.Null(Store(scope, item, exact, 3).TryRead("TEXTURE.042", out var allowance));
        Assert.Contains("companion allowance", allowance);
        ModelCompanionResolver ambiguous = (_, _, _) => ValueTask.FromResult<IReadOnlyList<ModelSourceItem>>([item, item]);
        Assert.Null(Store(scope, item, ambiguous, 4).TryRead("TEXTURE.042", out var ambiguity));
        Assert.Contains("ambiguous", ambiguity);
        var canceled = Store(scope, item, exact, 4, new CancellationToken(true));
        Assert.Throws<OperationCanceledException>(() => canceled.TryRead("TEXTURE.042", out _));
        Assert.Equal(1, source.Opens);
    }

    [Fact]
    public async Task Reuse_DistinguishesSourceInstancesAndOccurrences()
    {
        await using var scope = new BethesdaModelReadCache();
        var first = new CountingSource();
        var other = new CountingSource(); // Same stable ID is deliberately insufficient.
        var a = first.Add("TEXTURE.042", [1], "first");
        var b = other.Add("TEXTURE.042", [2], "first");
        var c = first.Add("TEXTURE.042", [3], "second");
        foreach (var (item, value) in new[] { (a, (byte)1), (b, (byte)2), (c, (byte)3) })
        {
            ModelCompanionResolver resolver = (_, _, _) => ValueTask.FromResult<IReadOnlyList<ModelSourceItem>>([item]);
            var file = Assert.IsType<XnGineCompanionFile>(Store(scope, item, resolver, 1).TryRead("TEXTURE.042", out _));
            Assert.Equal(value, Assert.Single(file.Bytes));
        }

        Assert.Equal(2, first.Opens);
        Assert.Equal(1, other.Opens);
    }

    [Fact]
    public void Retention_BoundsBytesAndEmptyFileMetadata()
    {
        var source = new CountingSource();
        var a = File(source.Add("a", [1, 2, 3]), [1, 2, 3]);
        var b = File(source.Add("b", [4, 5]), [4, 5]);
        using var byteBound = new XnGineCompanionReadCache(4, 4);
        byteBound.Remember(a);
        byteBound.Remember(a); // The same buffer is charged once.
        byteBound.Remember(b);
        Assert.Same(a, byteBound.Find(a.Item));
        Assert.Null(byteBound.Find(b.Item));
        var emptyA = File(source.Add("empty-a", []), []);
        var emptyB = File(source.Add("empty-b", []), []);
        using var countBound = new XnGineCompanionReadCache(4, 1);
        countBound.Remember(emptyA);
        countBound.Remember(emptyB);
        Assert.Same(emptyA, countBound.Find(emptyA.Item));
        Assert.Null(countBound.Find(emptyB.Item));
    }

    [Fact]
    public async Task Disposal_DropsReuseWithoutRetiringTheSourceOrProducedPayload()
    {
        var scope = new BethesdaModelReadCache();
        var source = new CountingSource();
        var item = source.Add("TEXTURE.042", [1, 2]);
        ModelCompanionResolver resolver = (_, _, _) => ValueTask.FromResult<IReadOnlyList<ModelSourceItem>>([item]);
        var file = Assert.IsType<XnGineCompanionFile>(Store(scope, item, resolver, 2).TryRead("TEXTURE.042", out _));
        var payload = new SceneImagePayload("original", file.Bytes);
        await scope.DisposeAsync();
        Assert.Throws<ObjectDisposedException>(() => Store(scope, item, resolver, 2).TryRead("TEXTURE.042", out _));
        Assert.False(source.Disposed);
        Assert.Equal(new byte[] { 1, 2 }, payload.CopyContent());
        source.Add("TEXTURE.042", [3, 4]);
        await using var fresh = new BethesdaModelReadCache();
        var next = Assert.IsType<XnGineCompanionFile>(Store(fresh, item, resolver, 2).TryRead("TEXTURE.042", out _));
        Assert.Equal(new byte[] { 3, 4 }, next.Bytes);
        Assert.NotSame(file.Bytes, next.Bytes);
        Assert.Equal(2, source.Opens);
    }

    [Fact]
    public async Task SharedTextureBytes_KeepEachMeshesResolvedPaletteAndExactOriginal()
    {
        await using var scope = new BethesdaModelReadCache();
        var source = new CountingSource();
        var mesh = XnGineTextureTestSupport.Mesh(8, 0, XnGineTestTextureBuilder.Key(42, 0));
        var (texture, ranges) = XnGineTestTextureBuilder.TextureFile("shared",
            new XnGineTestTextureBuilder.TextureRecord(2, 1, [[1, 2]]));
        var tex = source.Add("TEXTURE.042", texture);
        var red = XnGineTestTextureBuilder.Rgb768(static _ => (255, 0, 0));
        var blue = XnGineTestTextureBuilder.Rgb768(static _ => (0, 0, 255));
        var palettes = new[] { source.Add("red/ART_PAL.COL", XnGineTestTextureBuilder.ColFile(red)),
            source.Add("blue/ART_PAL.COL", XnGineTestTextureBuilder.ColFile(blue)) };
        var originals = new List<SceneImagePayload>();
        for (var index = 0; index < 2; index++)
        {
            var owner = source.Add("mesh" + index + ".3D", mesh);
            var palette = palettes[index];
            ModelCompanionResolver resolver = (_, name, _) =>
                ValueTask.FromResult<IReadOnlyList<ModelSourceItem>>([name == "ART_PAL.COL" ? palette : tex]);
            using var input = new MemoryStream(mesh, false);
            var context = new ModelReadContext(owner, input, scope, appOptions: XnGineModelTestSupport.Game("daggerfall"),
                companionResolver: resolver, purpose: ModelReadPurpose.Preview);
            var document = new XnGineModelReader().Read(owner, context, CancellationToken.None).Document;
            SceneValidation.ValidateStructure(document);
            var image = Assert.Single(document.Images).Source!;
            Assert.Equal(texture[ranges[0].Start..ranges[0].End], image.Original!.CopyContent());
            var png = image.StandardPayload!.Payload.CopyContent();
            Assert.Equal(new byte[] { 1, 2 }, XnGineTextureTestSupport.Indices(png));
            Assert.Equal(index == 0 ? red : blue, XnGineTextureTestSupport.Plte(png));
            originals.Add(image.Original);
        }

        Assert.Equal(1, source.OpensFor(tex.Reference));
        Assert.Equal(3, source.Opens); // One shared texture and two different palettes.
        Assert.Equal(originals[0].Sha256, originals[1].Sha256);
    }

    [Fact]
    public void Accounting_IsLazyUniqueAndRetiredWithTheScope()
    {
        var registry = new ResourceRegistry();
        using var cache = new XnGineCompanionReadCache(4, 4, registry);
        Assert.Empty(registry.GetSnapshot());
        var source = new CountingSource();
        var file = File(source.Add("a", [1, 2, 3]), [1, 2, 3]);
        cache.Remember(file);
        cache.Remember(file);
        cache.Remember(File(source.Add("over-budget", [4, 5]), [4, 5]));
        var live = Assert.Single(registry.GetSnapshot());
        Assert.Equal(ResourceCategory.CpuCache, live.Category);
        Assert.Equal(3, live.Stats.EstimatedBytes);
        Assert.Equal(1, live.Stats.EntryCount);
        cache.Dispose();
        Assert.Empty(registry.GetSnapshot());
        var retired = Assert.Single(registry.GetRetiredSnapshot());
        Assert.Equal(0, retired.Stats.EstimatedBytes);
        Assert.Equal(0, retired.Stats.EntryCount);
        Assert.False(source.Disposed);
    }

    [Fact]
    public void Accounting_DoesNotRootAnAbandonedReadScopeOrSource()
    {
        var registry = new ResourceRegistry();
        var abandoned = AbandonScope(registry);
        try
        {
            for (var attempt = 0; attempt < 3 && abandoned.Any(static item => item.IsAlive); attempt++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
            }

            Assert.All(abandoned, static item => Assert.False(item.IsAlive));
            Assert.Single(registry.GetSnapshot()); // A missing disposal remains visible without retaining payloads.
        }
        finally
        {
            foreach (var registration in registry.GetRegistrations())
            {
                registration.Dispose();
            }
        }
    }

    /// <summary>Leaves only weak references to a deliberately undisposed scope and its borrowed contents.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference[] AbandonScope(ResourceRegistry registry)
    {
        var source = new CountingSource();
        var bytes = new byte[] { 1, 2, 3 };
        var cache = new XnGineCompanionReadCache(registry: registry);
        cache.Remember(File(source.Add("a", bytes), bytes));
        return [new WeakReference(cache), new WeakReference(source), new WeakReference(bytes)];
    }

    /// <summary>Creates a nested read borrowing the supplied scope and exact resolver.</summary>
    private static XnGineCompanionFiles Store(BethesdaModelReadCache scope, ModelSourceItem owner,
        ModelCompanionResolver resolver, long allowance, CancellationToken cancellationToken = default)
    {
        return new XnGineCompanionFiles(owner,
            new ModelReadContext(owner, Stream.Null, scope, companionResolver: resolver), allowance, cancellationToken);
    }

    /// <summary>A successfully read file used to exercise retention bounds independently of file size admission.</summary>
    private static XnGineCompanionFile File(ModelSourceItem item, byte[] bytes)
    {
        return new XnGineCompanionFile(item.Reference.Path, item, bytes, Convert.ToHexStringLower(SHA256.HashData(bytes)));
    }

    /// <summary>A deterministic exact-occurrence source with observable opens and caller-owned lifetime.</summary>
    private sealed class CountingSource : IAssetSource
    {
        private readonly Dictionary<AssetReference, byte[]> _files = [];
        private readonly Dictionary<AssetReference, int> _opens = [];
        public int Opens { get; private set; }
        public bool Disposed { get; private set; }
        public string Id => "same-source-id";
        public string DisplayName => Id;
        public StringComparer PathComparer => StringComparer.Ordinal;

        public ModelSourceItem Add(string path, byte[] bytes, string? occurrence = null)
        {
            var reference = new AssetReference(Id, path, occurrence);
            _files[reference] = bytes;
            return new ModelSourceItem(this, new AssetEntry(reference, bytes.Length));
        }

        public int OpensFor(AssetReference reference) => _opens.GetValueOrDefault(reference);

        public ValueTask<Stream> OpenReadAsync(AssetReference reference, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ObjectDisposedException.ThrowIf(Disposed, this);
            Opens++;
            _opens[reference] = _opens.GetValueOrDefault(reference) + 1;
            return ValueTask.FromResult<Stream>(new MemoryStream(_files[reference], false));
        }

        public async IAsyncEnumerable<AssetEntry> EnumerateAsync(string? prefix = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.CompletedTask;
            foreach (var (reference, bytes) in _files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (prefix is null || reference.Path.StartsWith(prefix, StringComparison.Ordinal))
                {
                    yield return new AssetEntry(reference, bytes.Length);
                }
            }
        }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }
}
