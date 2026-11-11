using System.Numerics;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Core.WorldData.ObjectLod;
using BethesdaMultitool.Tests.Core.WorldData.ObjectLod;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>FO76 distant objects through the model reader, including retained companion ownership and bounded expansion.</summary>
public sealed class NifDistantObjectInstancesTests
{
    internal const string BlockPath = "meshes/terrain/Appalachia/objects/Appalachia.8.-190.-221.bto";
    private const string TreePath = "meshes/lod/landscape/trees/test_lod_1.nif";
    private const string OtherTreePath = "meshes/lod/landscape/trees/other_lod_1.nif";

    /// <summary>The stored row-vector rotation, scale and offset all affect visible vertices, without doubling the node offset.</summary>
    [Fact]
    public async Task PlacementRotatesScalesAndTranslatesVisibleGeometry()
    {
        await using var source = new TrackedSource();
        var tree = source.Add(TreePath, NifK7Fallout76Fixtures.TerrainScene());
        float[] quarterTurn = [0f, 1f, 0f, 0f, -1f, 0f, 0f, 0f, 0f, 0f, 1f, 0f, 10f, 20f, 30f, 2f];
        var result = Read(Block(Instance(TreePath, quarterTurn)), Resolver(TreePath, tree));
        SceneValidation.ValidateStructure(result.Document);
        var node = Assert.Single(result.Document.Nodes, node => node.MeshIndex is not null);
        var mesh = result.Document.Meshes[node.MeshIndex!.Value];
        var primitive = Assert.Single(mesh.Primitives);
        var world = WorldOf(result.Document, node);
        Assert.Equal(new Vector3(110f, 220f, 330f), Vector3.Transform(primitive.Vertices[0].Position, world));
        Assert.Equal(new Vector3(110f, 224f, 330f), Vector3.Transform(primitive.Vertices[1].Position, world));
        Assert.Equal(new Vector3(104f, 220f, 330f), Vector3.Transform(primitive.Vertices[2].Position, world));
        Assert.Equal([0, 1, 2], primitive.Indices);
        Assert.Equal(1, source.OpenCount);
    }

    /// <summary>Repeated placements and repeated resource rows share one decoded mesh and one source payload read.</summary>
    [Fact]
    public async Task RepeatedResourceUsesOneMeshAndOneRead()
    {
        await using var source = new TrackedSource();
        var tree = source.Add(TreePath, NifK7Fallout76Fixtures.TerrainScene());
        var bytes = Block(Instance(TreePath, Identity(1f), Identity(2f)), Instance(TreePath, Identity(3f)));
        var result = Read(bytes, Resolver(TreePath, tree));
        SceneValidation.ValidateStructure(result.Document);
        Assert.Single(result.Document.Meshes);
        var nodes = result.Document.Nodes.Where(node => node.MeshIndex is not null).ToArray();
        Assert.Equal(3, nodes.Length);
        Assert.Single(nodes.Select(node => node.MeshIndex).Distinct());
        Assert.Equal(1, source.OpenCount);
        Assert.Equal(3, nodes.Select(node => WorldOf(result.Document, node)).Distinct().Count());
    }

    /// <summary>Companion materials survive model composition instead of being replaced by an untextured placeholder.</summary>
    [Fact]
    public async Task CompanionMaterialIsRetained()
    {
        await using var source = new TrackedSource();
        var tree = source.Add(TreePath, NifK7Fallout76Fixtures.Scene());
        var result = Read(Block(Instance(TreePath, Identity())), Resolver(TreePath, tree));
        SceneValidation.ValidateStructure(result.Document);
        var material = Assert.Single(result.Document.Materials);
        var primitive = Assert.Single(Assert.Single(result.Document.Meshes).Primitives);
        Assert.NotNull(primitive.MaterialIndex);
        Assert.Same(material, result.Document.Materials[primitive.MaterialIndex.Value]);
    }

    /// <summary>Unsupported parent transforms, repeated ancestry or hidden source nodes cannot produce visible misplaced instances.</summary>
    [Theory]
    [InlineData("root-translation")]
    [InlineData("node-rotation")]
    [InlineData("node-scale")]
    [InlineData("indirect-parent")]
    [InlineData("repeated-child")]
    [InlineData("hidden-root")]
    [InlineData("hidden-node")]
    public void UnsupportedSourcePlacementIsRejectedBeforeResolution(string variation)
    {
        var bytes = ObjectLodTestFixtures.InstancedBto(8, -190, -221, (100f, 200f, 300f),
            [Instance(TreePath, Identity())], [],
            rootTranslation: variation == "root-translation" ? (100f, 0f, 0f) : null,
            nodeRotation: variation == "node-rotation" ? [0f, -1f, 0f, 1f, 0f, 0f, 0f, 0f, 1f] : null,
            nodeScale: variation == "node-scale" ? 2f : 1f,
            indirectParent: variation == "indirect-parent", repeatedChild: variation == "repeated-child",
            rootFlags: variation == "hidden-root" ? 0x0Fu : 0x0Eu,
            nodeFlags: variation == "hidden-node" ? 0x0Fu : 0x0Eu);
        var calls = 0;
        ModelCompanionResolver resolver = (_, _, _) =>
        {
            calls++;
            return ValueTask.FromResult<IReadOnlyList<ModelSourceItem>>([]);
        };
        Assert.Throws<NotSupportedException>(() => Read(bytes, resolver));
        Assert.Equal(0, calls);
    }

    /// <summary>An unavailable resource leaves the authored block native-only and cannot invent geometry.</summary>
    [Fact]
    public void MissingResourceLeavesNativeBlockWithoutGeometry()
    {
        var result = Read(Block(Instance(TreePath, Identity())), (_, _, _) =>
            ValueTask.FromResult<IReadOnlyList<ModelSourceItem>>([]));
        Assert.Empty(result.Document.Meshes);
        Assert.Contains(result.Coverage.Classifications,
            row => row.ElementIdentity == "block:1" && row.Kind == ModelSourceCoverageKind.NativeOnly);
        Assert.Contains(result.Document.Diagnostics, row => row.Code == NifDistantObjectInstances.UnresolvedDiagnostic);
    }

    /// <summary>Hash collisions are ambiguous; choosing the first returned item would render the wrong resource.</summary>
    [Fact]
    public async Task AmbiguousResourceDoesNotOpenEitherCandidate()
    {
        await using var first = new TrackedSource("first");
        await using var second = new TrackedSource("second");
        var a = first.Add(TreePath, NifK7Fallout76Fixtures.TerrainScene());
        var b = second.Add(TreePath, NifK7Fallout76Fixtures.TerrainScene());
        var result = Read(Block(Instance(TreePath, Identity())), Resolver(TreePath, a, b));
        Assert.Empty(result.Document.Meshes);
        Assert.Equal(0, first.OpenCount);
        Assert.Equal(0, second.OpenCount);
        Assert.Contains(result.Document.Diagnostics, row => row.Code == NifDistantObjectInstances.UnresolvedDiagnostic);
    }

    /// <summary>The companion-byte limit is checked before a declared oversized NIF is opened.</summary>
    [Fact]
    public async Task DeclaredCompanionBudgetIsCheckedBeforeOpening()
    {
        var payload = NifK7Fallout76Fixtures.TerrainScene();
        await using var source = new TrackedSource();
        var tree = source.Add(TreePath, payload);
        await using var cache = new NifModelReadCache(payload.Length - 1);
        Assert.Throws<NotSupportedException>(() => Read(Block(Instance(TreePath, Identity())), Resolver(TreePath, tree), cache));
        Assert.Equal(0, source.OpenCount);
        Assert.Equal(0, cache.AccountedBytes);
    }

    /// <summary>An untextured mesh that exactly fits the remaining encoded-byte allowance still produces geometry.</summary>
    [Fact]
    public async Task ExactFitCompanionNeedsNoAdditionalByteAllowance()
    {
        var payload = NifK7Fallout76Fixtures.TerrainScene();
        await using var source = new TrackedSource();
        var tree = source.Add(TreePath, payload);
        await using var cache = new NifModelReadCache(payload.Length);
        var result = Read(Block(Instance(TreePath, Identity())), Resolver(TreePath, tree), cache);
        Assert.Single(result.Document.Meshes);
        Assert.Equal((long)payload.Length, cache.AccountedBytes);
        Assert.Equal(1, source.OpenCount);
    }

    /// <summary>Two resources spend one parent budget; a fresh child cache must not reset the allowance.</summary>
    [Fact]
    public async Task CompanionBudgetIsSharedAcrossDistinctResources()
    {
        var payload = NifK7Fallout76Fixtures.TerrainScene();
        await using var source = new TrackedSource();
        var first = source.Add(TreePath, payload);
        var second = source.Add(OtherTreePath, payload);
        await using var cache = new NifModelReadCache(payload.Length);
        var firstName = Request(TreePath);
        ModelCompanionResolver resolver = (_, name, _) =>
            ValueTask.FromResult<IReadOnlyList<ModelSourceItem>>(name == firstName ? [first] : [second]);
        Assert.Throws<NotSupportedException>(() =>
            Read(Block(Instance(TreePath, Identity()), Instance(OtherTreePath, Identity())), resolver, cache));
        Assert.Equal(1, source.OpenCount);
        Assert.Equal((long)payload.Length, cache.AccountedBytes);
    }

    /// <summary>A nested instanced resource is refused after its one bounded read, before recursive resolution.</summary>
    [Fact]
    public async Task NestedResourceCycleDoesNotRecurse()
    {
        await using var source = new TrackedSource();
        var nested = source.Add(TreePath, Block(Instance(TreePath, Identity())));
        var resolutions = 0;
        var inner = Resolver(TreePath, nested);
        ModelCompanionResolver resolver = (owner, name, token) =>
        {
            resolutions++;
            return inner(owner, name, token);
        };
        Assert.Throws<NotSupportedException>(() => Read(Block(Instance(TreePath, Identity())), resolver));
        Assert.Equal(1, resolutions);
        Assert.Equal(1, source.OpenCount);
        Assert.Equal(1, source.ClosedStreams);
    }

    /// <summary>A resource resolving to the exact root occurrence is refused before a second root payload read.</summary>
    [Fact]
    public async Task SelfReferenceDoesNotReopenTheRoot()
    {
        var bytes = Block(Instance(BlockPath, Identity()));
        await using var source = new TrackedSource();
        var root = source.Add(BlockPath, bytes);
        using var input = new MemoryStream(bytes, false);
        await using var cache = new NifModelReadCache();
        var context = new ModelReadContext(root, input, cache, companionResolver: Resolver(BlockPath, root));
        Assert.Throws<InvalidDataException>(() => new NifModelReader().Read(root, context, CancellationToken.None));
        Assert.Equal(0, source.OpenCount);
    }

    /// <summary>A block exceeding the placement cap is refused before any companion lookup or allocation.</summary>
    [Fact]
    public void ExcessPlacementsAreRejectedBeforeResolution()
    {
        var transforms = Enumerable.Range(0, NifDistantObjectInstances.MaximumInstances + 1)
            .Select(_ => Identity()).ToArray();
        var calls = 0;
        ModelCompanionResolver resolver = (_, _, _) =>
        {
            calls++;
            return ValueTask.FromResult<IReadOnlyList<ModelSourceItem>>([]);
        };
        Assert.Throws<NotSupportedException>(() => Read(Block(Instance(TreePath, transforms)), resolver));
        Assert.Equal(0, calls);
    }

    /// <summary>A block cannot trigger an unbounded series of distinct mesh lookups even below its placement cap.</summary>
    [Fact]
    public void ExcessResourcesAreRejectedBeforeResolution()
    {
        var instances = Enumerable.Range(0, NifDistantObjectInstances.MaximumUniqueResources + 1)
            .Select(index => new FixtureInstance((uint)index, ObjectLodTestFixtures.NifExtension, 0, [], [Identity()]))
            .ToArray();
        var calls = 0;
        ModelCompanionResolver resolver = (_, _, _) =>
        {
            calls++;
            return ValueTask.FromResult<IReadOnlyList<ModelSourceItem>>([]);
        };
        Assert.Throws<NotSupportedException>(() => Read(Block(instances), resolver));
        Assert.Equal(0, calls);
    }

    /// <summary>A stream-retirement failure remains owned by the caller's cache until the same cursor retires successfully.</summary>
    [Fact]
    public async Task FailedCompanionRetirementPropagatesAndCanBeRetried()
    {
        var failure = new IOException("companion cursor retirement failed");
        FailingDisposeStream? failing = null;
        await using var source = new TrackedSource
        {
            StreamFactory = (path, bytes, closed) => path == OtherTreePath
                ? failing = new FailingDisposeStream(bytes, closed, failure)
                : new TrackedStream(bytes, closed)
        };
        var payload = NifK7Fallout76Fixtures.TerrainScene();
        var first = source.Add(TreePath, payload);
        var second = source.Add(OtherTreePath, payload);
        var firstRequest = Request(TreePath);
        ModelCompanionResolver resolver = (_, name, _) =>
            ValueTask.FromResult<IReadOnlyList<ModelSourceItem>>(name == firstRequest ? [first] : [second]);
        await using var cache = new NifModelReadCache();
        var thrown = Assert.Throws<IOException>(() =>
            Read(Block(Instance(TreePath, Identity()), Instance(OtherTreePath, Identity())), resolver, cache));
        Assert.Same(failure, thrown);
        Assert.NotNull(failing);
        Assert.Equal(1, failing.DisposeAttempts);
        Assert.Equal(1, source.ClosedStreams);
        Assert.False(source.IsDisposed);
        var retirement = await Assert.ThrowsAsync<AggregateException>(() => cache.DisposeAsync().AsTask());
        Assert.Contains(failure, retirement.Flatten().InnerExceptions);
        Assert.Equal(2, failing.DisposeAttempts);
        await cache.DisposeAsync();
        Assert.Equal(3, failing.DisposeAttempts);
        Assert.Equal(2, source.ClosedStreams);
        Assert.False(source.IsDisposed);
    }

    /// <summary>Cancellation already requested must not enter companion resolution or acquire a payload stream.</summary>
    [Fact]
    public void CanceledReadDoesNotResolveCompanions()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var calls = 0;
        ModelCompanionResolver resolver = (_, _, _) =>
        {
            calls++;
            return ValueTask.FromResult<IReadOnlyList<ModelSourceItem>>([]);
        };
        Assert.ThrowsAny<OperationCanceledException>(() =>
            Read(Block(Instance(TreePath, Identity())), resolver, cancellationToken: cancellation.Token));
        Assert.Equal(0, calls);
    }

    /// <summary>Cancellation from a resolver propagates; it is not reclassified as an absent mesh.</summary>
    [Fact]
    public async Task CancellationDuringResolutionDoesNotOpenTheReturnedItem()
    {
        using var cancellation = new CancellationTokenSource();
        await using var source = new TrackedSource();
        var item = source.Add(TreePath, NifK7Fallout76Fixtures.TerrainScene());
        ModelCompanionResolver resolver = (_, _, _) =>
        {
            cancellation.Cancel();
            return ValueTask.FromResult<IReadOnlyList<ModelSourceItem>>([item]);
        };
        Assert.ThrowsAny<OperationCanceledException>(() =>
            Read(Block(Instance(TreePath, Identity())), resolver, cancellationToken: cancellation.Token));
        Assert.Equal(0, source.OpenCount);
    }

    /// <summary>Reads close their companion streams while source, root stream and cache remain owned by the caller.</summary>
    [Fact]
    public async Task ReadBorrowsSourcesAndLeavesRootInputOpen()
    {
        await using var source = new TrackedSource();
        var tree = source.Add(TreePath, NifK7Fallout76Fixtures.TerrainScene());
        var bytes = Block(Instance(TreePath, Identity()));
        var root = NifModelTestSupport.Open(bytes, BlockPath);
        using var input = root.Input;
        await using var cache = new NifModelReadCache();
        var context = new ModelReadContext(root.Item, input, cache, companionResolver: Resolver(TreePath, tree));
        var result = new NifModelReader().Read(root.Item, context, CancellationToken.None);
        Assert.True(input.CanRead);
        Assert.False(source.IsDisposed);
        Assert.Equal(1, source.ClosedStreams);
        Assert.NotEmpty(cache.Digests);
        await source.DisposeAsync();
        await cache.DisposeAsync();
        SceneValidation.ValidateStructure(result.Document);
        Assert.NotEmpty(result.Document.Meshes);
        Assert.Throws<ObjectDisposedException>(() => { _ = source.OpenReadAsync(tree.Reference); });
    }

    internal static ModelReadResult Read(byte[] bytes, ModelCompanionResolver resolver,
        NifModelReadCache? cache = null, CancellationToken cancellationToken = default, string path = BlockPath)
    {
        var root = NifModelTestSupport.Open(bytes, path);
        using var input = root.Input;
        var ownedCache = cache is null ? new NifModelReadCache() : null;
        var context = new ModelReadContext(root.Item, input, cache ?? ownedCache!,
            companionResolver: resolver);
        try
        {
            return new NifModelReader().Read(root.Item, context, cancellationToken);
        }
        finally
        {
            ownedCache?.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    internal static Matrix4x4 WorldOf(ModelDocument document, SceneNode node)
    {
        // The fixture vertices and retail REFR pins are in authored Bethesda units and Z-up coordinates.
        // These assertions concern static placement, independently of material, skin or camera-facing preparation.
        Assert.InRange(document.Nodes.Count, 1, 65536);
        var parents = new int[document.Nodes.Count];
        Array.Fill(parents, -1);
        for (var parent = 0; parent < document.Nodes.Count; parent++)
        {
            foreach (var child in document.Nodes[parent].Children)
            {
                Assert.InRange(child, 0, parents.Length - 1);
                Assert.Equal(-1, parents[child]);
                parents[child] = parent;
            }
        }

        var index = Enumerable.Range(0, document.Nodes.Count).Single(i => ReferenceEquals(document.Nodes[i], node));
        var chain = new Stack<int>();
        while (index >= 0)
        {
            Assert.True(chain.Count < document.Nodes.Count, "The source parent chain contains a cycle.");
            chain.Push(index);
            index = parents[index];
        }

        var world = Matrix4x4.Identity;
        while (chain.TryPop(out index))
        {
            var current = document.Nodes[index];
            Assert.Null(current.Granny2Transform);
            Assert.Equal(SceneWorldComposition.Standard, current.WorldComposition);
            world = current.LocalTransform * world;
        }

        return world;
    }

    private static byte[] Block(params FixtureInstance[] instances) =>
        ObjectLodTestFixtures.InstancedBto(8, -190, -221, (100f, 200f, 300f), instances, []);

    private static FixtureInstance Instance(string path, params float[][] transforms)
    {
        var (file, _, directory) = ObjectLodTestFixtures.Triple(path);
        return new FixtureInstance(file, ObjectLodTestFixtures.NifExtension, directory, [], transforms);
    }

    private static float[] Identity(float scale = 1f) =>
        [1f, 0f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 1f, 0f, 10f, 20f, 30f, scale];

    private static string Request(string path)
    {
        var (file, _, directory) = ObjectLodTestFixtures.Triple(path);
        return BethesdaObjectLodCompanionRequest.Format(new ObjectLodResourceId(file, 0x0066696E, directory));
    }

    private static ModelCompanionResolver Resolver(string path, params ModelSourceItem[] items)
    {
        var request = Request(path);
        return (_, name, token) =>
        {
            token.ThrowIfCancellationRequested();
            return ValueTask.FromResult<IReadOnlyList<ModelSourceItem>>(name == request ? items : []);
        };
    }

    private sealed class TrackedSource(string id = "distant-resources") : IAssetSource
    {
        private readonly InMemoryAssetSource _inner = new(id);
        public int OpenCount { get; private set; }
        public int ClosedStreams { get; private set; }
        public bool IsDisposed { get; private set; }
        public Func<string, byte[], Action, Stream>? StreamFactory { get; init; }
        public string Id => _inner.Id;
        public string DisplayName => _inner.DisplayName;
        public StringComparer PathComparer => _inner.PathComparer;

        public ModelSourceItem Add(string path, byte[] data) => new(this, _inner.Add(path, data));

        public IAsyncEnumerable<AssetEntry> EnumerateAsync(string? prefix = null,
            CancellationToken cancellationToken = default) => _inner.EnumerateAsync(prefix, cancellationToken);

        public ValueTask<Stream> OpenReadAsync(AssetReference reference, CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(IsDisposed, this);
            cancellationToken.ThrowIfCancellationRequested();
            using var original = _inner.OpenReadAsync(reference, cancellationToken).GetAwaiter().GetResult();
            using var copy = new MemoryStream();
            original.CopyTo(copy);
            OpenCount++;
            var bytes = copy.ToArray();
            Action closed = () => ClosedStreams++;
            return ValueTask.FromResult(StreamFactory?.Invoke(reference.Path, bytes, closed) ??
                new TrackedStream(bytes, closed));
        }

        public ValueTask DisposeAsync()
        {
            IsDisposed = true;
            return _inner.DisposeAsync();
        }
    }

    private sealed class TrackedStream(byte[] bytes, Action closed) : MemoryStream(bytes, false)
    {
        private bool _closed;

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_closed)
            {
                _closed = true;
                closed();
            }

            base.Dispose(disposing);
        }
    }

    private sealed class FailingDisposeStream(byte[] bytes, Action closed, IOException failure) : MemoryStream(bytes, false)
    {
        private bool _closed;
        public int DisposeAttempts { get; private set; }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_closed)
            {
                DisposeAttempts++;
                if (DisposeAttempts <= 2)
                {
                    throw failure;
                }

                _closed = true;
                closed();
            }

            base.Dispose(disposing);
        }
    }
}
