using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Core.WorldData.ObjectLod;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling;

/// <summary>Resource-ID companion resolution preserves winning paths, ambiguity and bounded source ownership.</summary>
public sealed class BethesdaObjectLodCompanionTests
{
    private const string TreePath = "meshes/lod/landscape/trees/chargen/treemaplepw01or_lod_1.nif";
    private static readonly ObjectLodResourceId TreeId = new(494906954, 0x0066696E, 787631339);

    /// <summary>The independently measured retail resource ID resolves without reading bytes, to the ordinary path occurrence.</summary>
    [Fact]
    public async Task ResourceIdAndPathShareAnOccurrenceWithoutReadingPayloads()
    {
        var files = new MemoryGameFileSystem("mesh-owner", (TreePath, [1, 2, 3]));
        await using var companions = new BethesdaTextureCompanions(files, "mesh-owner");
        var (owner, input) = NifModelTestSupport.Open([0]);
        await using var ownerInput = input;
        var token = TestContext.Current.CancellationToken;

        var byId = Assert.Single(await companions.ResolveAsync(owner,
            BethesdaObjectLodCompanionRequest.Format(TreeId), token));
        var byPath = Assert.Single(await companions.ResolveAsync(owner, TreePath.ToUpperInvariant(), token));

        Assert.Equal(TreePath, byId.Reference.Path);
        Assert.Equal(byPath.Reference, byId.Reference);
        Assert.Equal("mesh-owner", byId.Entry.Provenance);
        Assert.Equal(0, files.Reads);
        await using var opened = await byId.OpenReadAsync(token);
        Assert.Equal(1, opened.ReadByte());
        Assert.Equal(1, files.Reads);
    }

    /// <summary>Two different stem names with the same CRC remain ambiguous rather than selecting enumeration order.</summary>
    [Fact]
    public async Task HashCollisionsReturnBothWinningPaths()
    {
        // Independently generated CRC collision: initial zero, polynomial EDB88320, no final complement.
        const string prefix = "meshes/lod/landscape/trees/chargen/";
        var files = new MemoryGameFileSystem("collision-owner",
            (prefix + "f0xzrd6jor8o.nif", [1]), (prefix + "93eooxywjj6f.nif", [2]));
        await using var companions = new BethesdaTextureCompanions(files, "collision-owner");
        var (owner, input) = NifModelTestSupport.Open([0]);
        await using var ownerInput = input;

        var found = await companions.ResolveAsync(owner,
            BethesdaObjectLodCompanionRequest.Format(new ObjectLodResourceId(0x0199E0CD, 0x0066696E, 787631339)),
            TestContext.Current.CancellationToken);

        Assert.Equal(new[] { prefix + "93eooxywjj6f.nif", prefix + "f0xzrd6jor8o.nif" },
            found.Select(static item => item.Reference.Path));
        Assert.Equal(0, files.Reads);
    }

    /// <summary>Missing and malformed reserved requests do not resolve an unrelated ordinary path.</summary>
    [Theory]
    [InlineData("bmt-object-lod:FFFFFFFF:0066696E:2EF248EB")]
    [InlineData("bmt-object-lod:123:0066696E:2EF248EB")]
    [InlineData("bmt-object-lod:00000000:0066696E:GGGGGGGG")]
    [InlineData("bmt-object-lod:00000000:0066696E:00000000:extra")]
    public async Task InvalidOrAbsentResourceDoesNotResolve(string request)
    {
        await using var companions = NifModelTestSupport.Companions((TreePath, [1]));
        var (owner, input) = NifModelTestSupport.Open([0]);
        await using var ownerInput = input;
        Assert.Empty(await companions.ResolveAsync(owner, request, TestContext.Current.CancellationToken));
    }

    /// <summary>A partial catalog cannot prove that the requested hash has one winner.</summary>
    [Fact]
    public async Task TruncatedCatalogRefusesBeforePayloadRead()
    {
        var files = new TruncatedCatalog();
        await using var companions = new BethesdaTextureCompanions(files, "truncated-owner");
        var (owner, input) = NifModelTestSupport.Open([0]);
        await using var ownerInput = input;

        await Assert.ThrowsAsync<NotSupportedException>(async () =>
            await companions.ResolveAsync(owner, BethesdaObjectLodCompanionRequest.Format(TreeId),
                TestContext.Current.CancellationToken));

        Assert.Equal(0, files.Reads);
    }

    /// <summary>Cancellation refuses catalog work while the owning input and source remain usable.</summary>
    [Fact]
    public async Task CancellationLeavesCallerOwnedSourceUsable()
    {
        var files = new MemoryGameFileSystem("mesh-owner", (TreePath, [1]));
        await using var companions = new BethesdaTextureCompanions(files, "mesh-owner");
        var (owner, input) = NifModelTestSupport.Open([0]);
        await using var ownerInput = input;
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await companions.ResolveAsync(owner, BethesdaObjectLodCompanionRequest.Format(TreeId), cancellation.Token));
        Assert.Single(await companions.ResolveAsync(owner, TreePath, TestContext.Current.CancellationToken));
        Assert.True(input.CanRead);
        Assert.Equal(0, files.Reads);
    }

    /// <summary>A source that deliberately reports a partial listing, while its named payload remains readable.</summary>
    private sealed class TruncatedCatalog : IGameFileSystem
    {
        private readonly MemoryGameFileSystem _inner = new("truncated-owner", (TreePath, [1]));

        /// <summary>Payload reads must remain zero when the catalog is refused.</summary>
        public int Reads => _inner.Reads;

        /// <inheritdoc />
        public string Label => _inner.Label;

        /// <inheritdoc />
        public bool Exists(string path) => _inner.Exists(path);

        /// <inheritdoc />
        public GameFileEntry? TryStat(string path) => _inner.TryStat(path);

        /// <inheritdoc />
        public byte[]? TryReadAllBytes(string path) => _inner.TryReadAllBytes(path);

        /// <inheritdoc />
        public GameFileReadResult? TryReadAllBytesBounded(string path, long maximumBytes) =>
            _inner.TryReadAllBytesBounded(path, maximumBytes);

        /// <inheritdoc />
        public IEnumerable<GameFileEntry> EnumerateFiles(string? prefix = null) => _inner.EnumerateFiles(prefix);

        /// <inheritdoc />
        public GameFileEnumerationPage EnumerateFilesBounded(string? prefix, int maximumEntries) =>
            new(_inner.EnumerateFiles(prefix).ToArray(), true);

        /// <inheritdoc />
        public void Dispose() => _inner.Dispose();
    }
}
