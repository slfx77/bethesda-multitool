using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     Pins the actor tile's in-memory identity: equal inputs give equal keys (Shared's cache can hit), every input
///     changes the key (two different tiles never alias), and a source that cannot be stated exactly is refused. Small
///     files in a temporary directory stand in for the masters and archives; no game data is read.
/// </summary>
public sealed class ActorThumbnailKeyTests : IDisposable
{
    private static readonly DateTime Stamp = new(2024, 1, 2, 3, 4, 5, DateTimeKind.Utc);

    private readonly string _master;
    private readonly string _meshes;
    private readonly string _otherMeshes;
    private readonly string _plugin;
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "BMT-ActorThumbnailKey-" + Guid.NewGuid().ToString("N"));
    private readonly string _textures;

    public ActorThumbnailKeyTests()
    {
        Directory.CreateDirectory(_root);
        _master = WriteFixture("FalloutNV.esm", [1, 2, 3, 4]);
        _plugin = WriteFixture("Mod.esp", [5, 6, 7]);
        _meshes = WriteFixture("Fallout - Meshes.bsa", [8, 9]);
        _otherMeshes = WriteFixture("Other - Meshes.bsa", [10, 11]);
        _textures = WriteFixture("Fallout - Textures.bsa", [12]);
    }

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
    }

    /// <summary>Two statements of the same files are one identity, and keys built on them are equal and hash alike.</summary>
    [Fact]
    public void EqualInputsGiveEqualKeys()
    {
        var first = Source(ActorThumbnailSourceKind.LoadOrder, _master, _plugin);
        var second = Source(ActorThumbnailSourceKind.LoadOrder, _master, _plugin);

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Equal(first, second);
        Assert.Equal(64, first.Digest.Length);
        var recipe = ActorThumbnailRecipe.ActorsTabHead(96, 1.0);
        var key = new ActorThumbnailKey(first, 0x00092BD2, recipe);
        var again = new ActorThumbnailKey(second, 0x00092BD2, recipe);
        Assert.Equal(key, again);
        Assert.Equal(key.GetHashCode(), again.GetHashCode());
    }

    /// <summary>The kind, the order, the list, either plan, a write time and a length each change the identity.</summary>
    [Fact]
    public void EverySourceInputChangesTheIdentity()
    {
        var baseline = Source(ActorThumbnailSourceKind.LoadOrder, _master, _plugin);
        var variants = new List<ActorThumbnailSourceIdentity?>
        {
            Source(ActorThumbnailSourceKind.Plugin, _master, _plugin),
            Source(ActorThumbnailSourceKind.LoadOrder, _plugin, _master),
            Source(ActorThumbnailSourceKind.LoadOrder, _master),
            ActorThumbnailSourceIdentity.TryCreate(ActorThumbnailSourceKind.LoadOrder, [_master, _plugin],
                Plan(_otherMeshes), Plan(_textures)),
            ActorThumbnailSourceIdentity.TryCreate(ActorThumbnailSourceKind.LoadOrder, [_master, _plugin],
                Plan(_meshes), null)
        };

        // A save that keeps the length but moves the write time.
        File.SetLastWriteTimeUtc(_plugin, Stamp.AddSeconds(1));
        variants.Add(Source(ActorThumbnailSourceKind.LoadOrder, _master, _plugin));

        // A save that keeps the write time but changes the length.
        File.WriteAllBytes(_plugin, [5, 6, 7, 8]);
        File.SetLastWriteTimeUtc(_plugin, Stamp);
        variants.Add(Source(ActorThumbnailSourceKind.LoadOrder, _master, _plugin));

        Assert.NotNull(baseline);
        Assert.All(variants, variant => Assert.NotNull(variant));
        Assert.DoesNotContain(baseline, variants);
        Assert.Equal(variants.Count, variants.Distinct().Count());
    }

    /// <summary>The FormID and every recipe field each change the key; equal recipes do not.</summary>
    [Fact]
    public void EveryKeyInputChangesTheKey()
    {
        var source = Source(ActorThumbnailSourceKind.Plugin, _master);
        var otherSource = Source(ActorThumbnailSourceKind.Plugin, _plugin);
        Assert.NotNull(source);
        Assert.NotNull(otherSource);
        var baseline = new ActorThumbnailKey(source, 0x10, Recipe());

        ActorThumbnailKey[] variants =
        [
            new(otherSource, 0x10, Recipe()),
            new(source, 0x11, Recipe()),
            new(source, 0x10, Recipe(renderer: "viewer-parity-gpu")),
            new(source, 0x10, Recipe(revision: 2)),
            new(source, 0x10, Recipe(headOnly: false)),
            new(source, 0x10, Recipe(noEquip: true)),
            new(source, 0x10, Recipe(noWeapon: true)),
            new(source, 0x10, Recipe(azimuth: 45f)),
            new(source, 0x10, Recipe(elevation: 30f)),
            new(source, 0x10, Recipe(cellPixels: 64)),
            new(source, 0x10, Recipe(deviceScale: 1.5)),
            new(source, 0x10, Recipe(previewPlayerLevel: 1))
        ];

        Assert.Equal(baseline, new ActorThumbnailKey(source, 0x10, Recipe()));
        Assert.DoesNotContain(baseline, variants);
        Assert.Equal(variants.Length, variants.Distinct().Count());
    }

    /// <summary>An empty list, a null, relative or missing source, or a plan with no mount is refused, not guessed.</summary>
    [Fact]
    public void SourcesThatCannotBeStatedAreRefused()
    {
        var meshes = Plan(_meshes);

        Assert.Null(ActorThumbnailSourceIdentity.TryCreate(ActorThumbnailSourceKind.Plugin, [], meshes, null));
        Assert.Null(ActorThumbnailSourceIdentity.TryCreate(ActorThumbnailSourceKind.Plugin, [null], meshes, null));
        Assert.Null(ActorThumbnailSourceIdentity.TryCreate(ActorThumbnailSourceKind.Plugin, ["FalloutNV.esm"], meshes,
            null));
        Assert.Null(ActorThumbnailSourceIdentity.TryCreate(ActorThumbnailSourceKind.Plugin,
            [Path.Combine(_root, "Missing.esm")], meshes, null));
        Assert.Null(ActorThumbnailSourceIdentity.TryCreate(ActorThumbnailSourceKind.MemoryDump, [_master, null],
            meshes, null));
        Assert.Null(ActorThumbnailSourceIdentity.TryCreate(ActorThumbnailSourceKind.Plugin, [_master],
            new AssetSourcePlan([]), null));
    }

    /// <summary>
    ///     Shared keys its cache by the request's equality, so two row objects of one actor under one key are one entry, a
    ///     different FormID is another, and a key cannot be paired with the wrong row.
    /// </summary>
    [Fact]
    public void RequestEqualityIsTheKeyAlone()
    {
        var source = Source(ActorThumbnailSourceKind.Plugin, _master);
        Assert.NotNull(source);
        var recipe = ActorThumbnailRecipe.ActorsTabHead(96, 1.0);
        var key = new ActorThumbnailKey(source, 0x00092BD2, recipe);
        var request = new ActorThumbnailRequest(key, Row(0x00092BD2));
        var sameActorOtherRow = new ActorThumbnailRequest(new ActorThumbnailKey(source, 0x00092BD2, recipe),
            Row(0x00092BD2));
        var otherActor = new ActorThumbnailRequest(new ActorThumbnailKey(source, 0x00092BD3, recipe),
            Row(0x00092BD3));

        Assert.Equal(request, sameActorOtherRow);
        Assert.Equal(request.GetHashCode(), sameActorOtherRow.GetHashCode());
        Assert.NotEqual(request, otherActor);
        Assert.Throws<ArgumentException>(() => new ActorThumbnailRequest(key, Row(0x00000001)));
    }

    private static ActorThumbnailRecipe Recipe(string renderer = ActorThumbnailRecipe.CpuSpriteRenderer,
        int revision = 1, bool headOnly = true, bool noEquip = false, bool noWeapon = false, float azimuth = 90f,
        float elevation = 0f, int cellPixels = 96, double deviceScale = 1.0, ushort? previewPlayerLevel = null)
    {
        return new ActorThumbnailRecipe(renderer, revision, headOnly, noEquip, noWeapon, azimuth, elevation,
            cellPixels, deviceScale, previewPlayerLevel);
    }

    private static NpcListItem Row(uint formId)
    {
        return new NpcListItem(formId, "Editor" + formId, "Name", false, 0x19);
    }

    private static AssetSourcePlan Plan(string archive)
    {
        return new AssetSourcePlan([new AssetMount(archive, AssetMountKind.Archive, "fixture")]);
    }

    private ActorThumbnailSourceIdentity? Source(ActorThumbnailSourceKind kind, params string[] files)
    {
        return ActorThumbnailSourceIdentity.TryCreate(kind, files, Plan(_meshes), Plan(_textures));
    }

    private string WriteFixture(string name, byte[] bytes)
    {
        var path = Path.Combine(_root, name);
        File.WriteAllBytes(path, bytes);
        File.SetLastWriteTimeUtc(path, Stamp);
        return path;
    }
}
