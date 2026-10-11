using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     Pins the actor tile manifest store (plan slice A4): a manifest round-trips exactly under its key, never under
///     another, a corrupt or tampered entry reads as a miss and is deleted, and clearing removes every manifest. A
///     temporary directory stands in for the per-user cache.
/// </summary>
public sealed class ActorTileManifestStoreTests : IDisposable
{
    private const string KeyA = ActorTilePersistentKeys.ManifestRule + ";a";
    private const string KeyB = ActorTilePersistentKeys.ManifestRule + ";b";

    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "BMT-ActorTileManifests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    /// <summary>Every kind, path, limit, outcome and hash survives a store and a load, in order.</summary>
    [Fact]
    public void AManifestRoundTripsExactly()
    {
        var store = new ActorTileManifestStore(_root);
        var manifest = Manifest();

        store.Store(KeyA, manifest);
        var loaded = store.TryLoad(KeyA);

        Assert.NotNull(loaded);
        Assert.Equal(manifest.Items, loaded.Items);
    }

    /// <summary>A key that was never stored misses; another key's manifest is never returned.</summary>
    [Fact]
    public void AManifestIsFoundOnlyUnderItsOwnKey()
    {
        var store = new ActorTileManifestStore(_root);
        store.Store(KeyA, Manifest());

        Assert.Null(store.TryLoad(KeyB));
        Assert.NotNull(new ActorTileManifestStore(_root).TryLoad(KeyA));
    }

    /// <summary>A truncated entry, or one whose list is no longer canonical, is a miss and is deleted.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACorruptManifestIsAMissAndIsDeleted(bool truncate)
    {
        var store = new ActorTileManifestStore(_root);
        store.Store(KeyA, Manifest());
        var file = Assert.Single(Directory.EnumerateFiles(_root, "*.btm", SearchOption.AllDirectories));
        var bytes = File.ReadAllBytes(file);
        if (truncate)
        {
            File.WriteAllBytes(file, bytes[..^7]);
        }
        else
        {
            // The first stored path's last character: the list stays well formed but falls out of canonical order.
            var path = System.Text.Encoding.UTF8.GetBytes(@"meshes\a.nif");
            var at = bytes.AsSpan().IndexOf(path);
            Assert.True(at > 0);
            bytes[at + path.Length - 5] = (byte)'z';
            File.WriteAllBytes(file, bytes);
        }

        Assert.Null(store.TryLoad(KeyA));
        Assert.False(File.Exists(file));
    }

    /// <summary>Clearing deletes every manifest and an empty store clears trivially.</summary>
    [Fact]
    public void ClearingDeletesEveryManifest()
    {
        var store = new ActorTileManifestStore(_root);
        Assert.True(store.Clear(TestContext.Current.CancellationToken));
        store.Store(KeyA, Manifest());
        store.Store(KeyB, Manifest());

        Assert.True(store.Clear(TestContext.Current.CancellationToken));

        Assert.Null(store.TryLoad(KeyA));
        Assert.Null(store.TryLoad(KeyB));
        Assert.Empty(Directory.EnumerateFiles(_root, "*.btm", SearchOption.AllDirectories));
    }

    private static ActorTileDependencySet Manifest()
    {
        var set = ActorTileDependencySet.FromItems(
        [
            new ActorTileDependency(ActorTileDependencyKind.MeshRead, @"meshes\a.nif", 0,
                ActorTileDependencyOutcome.Read, Sha256(1)),
            new ActorTileDependency(ActorTileDependencyKind.MeshRead, @"meshes\b.egt", 0,
                ActorTileDependencyOutcome.Missing, null),
            new ActorTileDependency(ActorTileDependencyKind.TextureRead, @"textures\face.dds", 0,
                ActorTileDependencyOutcome.Read, Sha256(2)),
            new ActorTileDependency(ActorTileDependencyKind.MeshPathProbe, @"meshes\idle.kf", 0,
                ActorTileDependencyOutcome.Present, null),
            new ActorTileDependency(ActorTileDependencyKind.MeshBoundedRead, @"meshes\head.tri", 4096,
                ActorTileDependencyOutcome.Read, Sha256(3))
        ]);
        Assert.NotNull(set);
        return set;
    }

    private static string Sha256(byte value)
    {
        return Convert.ToHexStringLower(SHA256.HashData([value]));
    }
}
