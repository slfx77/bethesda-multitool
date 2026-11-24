using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using BethesdaMultitool.Core.Vfs;
using DDXConv;
using Slfx77.Multitool.Core.Caching;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     Pins an actor tile's persistent identities (plan slice A4) under the full-identity rule: equal inputs give equal
///     keys; the composing code, every recipe field, the record kind, each record file's path, order and content, the
///     FormID and the actor kind each change the manifest key; every stated dependency changes the tile key; a write
///     time changes neither; and no actor identity can alias a DDS thumbnail or a movie poster. Small temporary files
///     stand in for the masters.
/// </summary>
public sealed class ActorTilePersistentKeysTests : IDisposable
{
    private static readonly Guid Code = new("2f1d3c4b-5a69-4788-9a0b-1c2d3e4f5061");
    private static readonly DateTime Stamp = new(2024, 1, 2, 3, 4, 5, DateTimeKind.Utc);

    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "BMT-ActorTileKeys-" + Guid.NewGuid().ToString("N"));

    public ActorTilePersistentKeysTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
    }

    /// <summary>The same inputs give byte-identical identities, the same manifest key and the same tile key.</summary>
    [Fact]
    public void EqualInputsGiveEqualKeys()
    {
        var master = Write("FalloutNV.esm", [1, 2, 3]);
        var first = Content(ActorThumbnailSourceKind.Plugin, master);
        var second = Content(ActorThumbnailSourceKind.Plugin, master);
        var dependencies = Dependencies(Read(@"meshes\head.nif", 1));

        var one = Manifest(first, Recipe());
        var two = Manifest(second, Recipe());

        Assert.Equal(one, two);
        Assert.Equal(ActorTilePersistentKeys.ManifestKeyText(one), ActorTilePersistentKeys.ManifestKeyText(two));
        Assert.Equal(ActorTilePersistentKeys.TryTileKey(one, dependencies),
            ActorTilePersistentKeys.TryTileKey(two, dependencies));
    }

    /// <summary>
    ///     The code, all ten recipe fields, the source kind, each file's path, order and content, an added file, the
    ///     FormID and the actor kind each give a different manifest key.
    /// </summary>
    [Fact]
    public void EveryManifestInputChangesTheManifestKey()
    {
        var master = Write("FalloutNV.esm", [1, 2, 3]);
        var plugin = Write("Mod.esp", [4, 5]);
        var renamed = Write("Renamed.esm", [1, 2, 3]);
        var baseline = Content(ActorThumbnailSourceKind.LoadOrder, master, plugin);
        var keys = new List<string>
        {
            Key(baseline, Recipe()),
            Key(baseline, Recipe(), code: new Guid("00000000-0000-0000-0000-000000000001")),
            Key(baseline, Recipe(renderer: "viewer-parity-gpu")),
            Key(baseline, Recipe(revision: 2)),
            Key(baseline, Recipe(headOnly: false)),
            Key(baseline, Recipe(noEquip: true)),
            Key(baseline, Recipe(noWeapon: true)),
            Key(baseline, Recipe(azimuth: 45f)),
            Key(baseline, Recipe(elevation: 30f)),
            Key(baseline, Recipe(cellPixels: 64)),
            Key(baseline, Recipe(deviceScale: 1.5)),
            Key(baseline, Recipe(previewPlayerLevel: 1)),
            Key(Content(ActorThumbnailSourceKind.Plugin, master, plugin), Recipe()),
            Key(Content(ActorThumbnailSourceKind.LoadOrder, plugin, master), Recipe()),
            Key(Content(ActorThumbnailSourceKind.LoadOrder, master), Recipe()),
            Key(Content(ActorThumbnailSourceKind.LoadOrder, renamed, plugin), Recipe()),
            Key(baseline, Recipe(), formId: 0x00092BD3),
            Key(baseline, Recipe(), creature: true)
        };

        // The same length and write time with different bytes: only the content hash can see it.
        Write("Mod.esp", [4, 6]);
        keys.Add(Key(Content(ActorThumbnailSourceKind.LoadOrder, master, plugin), Recipe()));

        Assert.Equal(keys.Count, keys.Distinct(StringComparer.Ordinal).Count());
    }

    /// <summary>Touching a file without changing its bytes keeps every key: no write time is part of either identity.</summary>
    [Fact]
    public void AWriteTimeIsNotPartOfAnyIdentity()
    {
        var master = Write("FalloutNV.esm", [1, 2, 3]);
        var before = Content(ActorThumbnailSourceKind.Plugin, master);
        File.SetLastWriteTimeUtc(master, Stamp.AddDays(1));
        var after = Content(ActorThumbnailSourceKind.Plugin, master);
        var dependencies = Dependencies(Read(@"meshes\head.nif", 1));

        Assert.NotEqual(before.Files[0].LastWriteTicks, after.Files[0].LastWriteTicks);
        Assert.Equal(Manifest(before, Recipe()), Manifest(after, Recipe()));
        Assert.Equal(ActorTilePersistentKeys.TryTileKey(Manifest(before, Recipe()), dependencies),
            ActorTilePersistentKeys.TryTileKey(Manifest(after, Recipe()), dependencies));
    }

    /// <summary>Each dependency's kind, path, limit, outcome and hash, and an added or a missing dependency, change the tile key.</summary>
    [Fact]
    public void EveryDependencyChangesTheTileKey()
    {
        var manifest = Manifest(Content(ActorThumbnailSourceKind.Plugin, Write("FalloutNV.esm", [1])), Recipe());
        var head = Read(@"meshes\head.nif", 1);
        var keys = new[]
        {
            TileKey(manifest, Dependencies(head, Read(@"textures\face.dds", 2))),
            TileKey(manifest, Dependencies(head)),
            TileKey(manifest, Dependencies(head, Read(@"textures\face.dds", 3))),
            TileKey(manifest, Dependencies(head, Read(@"textures\other.dds", 2))),
            TileKey(manifest, Dependencies(head, Read(@"textures\face.dds", 2), Read(@"textures\hair.dds", 4))),
            TileKey(manifest, Dependencies(head, Missing(@"textures\face.dds"))),
            TileKey(manifest, Dependencies(head with { Kind = ActorTileDependencyKind.TextureRead })),
            TileKey(manifest, Dependencies(Bounded(@"meshes\head.tri", 4096, 5))),
            TileKey(manifest, Dependencies(Bounded(@"meshes\head.tri", 8192, 5))),
            TileKey(manifest, Dependencies(Probe(@"meshes\idle.kf", true))),
            TileKey(manifest, Dependencies(Probe(@"meshes\idle.kf", false)))
        };

        Assert.Equal(keys.Length, keys.Distinct(StringComparer.Ordinal).Count());
    }

    /// <summary>
    ///     Both actor identities open with an actor-only rule in the field encoding the DDS and poster identities use,
    ///     whose first field is their own recipe, so neither can equal a texture or poster identity.
    /// </summary>
    [Fact]
    public void ActorIdentitiesCannotAliasTexturesOrPosters()
    {
        var manifest = Manifest(Content(ActorThumbnailSourceKind.Plugin, Write("FalloutNV.esm", [1])), Recipe());
        var firstFieldLength = BinaryPrimitives.ReadInt32LittleEndian(manifest);
        var firstField = Encoding.UTF8.GetString(manifest, 4, firstFieldLength);
        string[] actorRules = [ActorTilePersistentKeys.ManifestRule, ActorTilePersistentKeys.TileRule];
        string[] otherRecipes = [DdsThumbnailProducer.Recipe, VideoPosterProducer.Recipe];

        Assert.Equal(ActorTilePersistentKeys.ManifestRule, firstField);
        Assert.All(otherRecipes, recipe => Assert.DoesNotContain(recipe, actorRules));
        Assert.All(otherRecipes,
            recipe => Assert.False(recipe.StartsWith("bmt-actor-tile", StringComparison.Ordinal), recipe));

        // The shared cache holds both kinds side by side: an actor tile key and a DDS key never coincide.
        var read = new GameFileReadResult(new GameFileEntry(@"textures\a.dds", 1, _root), [1]);
        var dds = PersistentThumbnailKey.TryCreate(DdsThumbnailProducer.Recipe, _root, "textures/a.dds", read, 96, 1.0);
        Assert.NotNull(dds);
        Assert.NotEqual(dds.Digest, TileKey(manifest, Dependencies(Read(@"textures\a.dds", 1))));
    }

    /// <summary>A tile identity over the shared cache's 64 KiB bound is refused rather than truncated or hashed short.</summary>
    [Fact]
    public void AnIdentityOverTheBoundIsRefused()
    {
        var manifest = Manifest(Content(ActorThumbnailSourceKind.Plugin, Write("FalloutNV.esm", [1])), Recipe());
        var longPaths = Enumerable.Range(0, 100)
            .Select(index => Read(@"textures\" + new string('a', 1000) + index + ".dds", (byte)index))
            .ToArray();

        Assert.Null(ActorTilePersistentKeys.TryTileKey(manifest, Dependencies(longPaths)));
    }

    /// <summary>
    ///     The production code identity covers every assembly a CPU tile's pixels come from: it is the SHA-256 of the module
    ///     version ids of BethesdaMultitool, DDXConv and Shared's core, in that order, and so not BethesdaMultitool's own id
    ///     alone. Dropping one would let a stored tile outlive a change to that assembly's code.
    /// </summary>
    [Fact]
    public void TheCodeIdentityCoversEveryComposingAssembly()
    {
        var ids = new[]
            {
                typeof(ActorTilePersistentKeys).Assembly,
                typeof(DdxParser).Assembly,
                typeof(ThumbnailCacheKey).Assembly
            }
            .SelectMany(static assembly => assembly.ManifestModule.ModuleVersionId.ToByteArray())
            .ToArray();
        var expected = new Guid(SHA256.HashData(ids).AsSpan(0, 16));

        Assert.Equal(expected, ActorTilePersistentKeys.CodeIdentity);
        Assert.NotEqual(typeof(ActorTilePersistentKeys).Assembly.ManifestModule.ModuleVersionId,
            ActorTilePersistentKeys.CodeIdentity);
    }

    /// <summary>
    ///     In the Windows executable the native renderer that draws GPU tiles is compiled beside the registered
    ///     backend, not in the library (CORE-SPLIT), so the backend's assembly joins the hash last; without a
    ///     backend (the test host, the portable executable) the identity is the three-assembly one above. Near
    ///     miss: the three-assembly hash with a backend registered, which would let a stored GPU tile outlive a
    ///     change to the native renderer.
    /// </summary>
    [Fact]
    public void ARegisteredBackendsAssemblyJoinsTheCodeIdentity()
    {
        var host = typeof(ActorTilePersistentKeysTests).Assembly;
        var ids = new[]
            {
                typeof(ActorTilePersistentKeys).Assembly,
                typeof(DdxParser).Assembly,
                typeof(ThumbnailCacheKey).Assembly,
                host
            }
            .SelectMany(static assembly => assembly.ManifestModule.ModuleVersionId.ToByteArray())
            .ToArray();
        var expected = new Guid(SHA256.HashData(ids).AsSpan(0, 16));

        Assert.Equal(expected, ActorTilePersistentKeys.ComposeCodeIdentity(host));
        Assert.Equal(ActorTilePersistentKeys.CodeIdentity, ActorTilePersistentKeys.ComposeCodeIdentity(null));
        Assert.NotEqual(ActorTilePersistentKeys.ComposeCodeIdentity(null), expected);
    }

    private static ActorThumbnailRecipe Recipe(string renderer = ActorThumbnailRecipe.CpuSpriteRenderer,
        int revision = 1, bool headOnly = true, bool noEquip = false, bool noWeapon = false, float azimuth = 90f,
        float elevation = 0f, int cellPixels = 96, double deviceScale = 1.0, ushort? previewPlayerLevel = null)
    {
        return new ActorThumbnailRecipe(renderer, revision, headOnly, noEquip, noWeapon, azimuth, elevation,
            cellPixels, deviceScale, previewPlayerLevel);
    }

    private static byte[] Manifest(ActorSourceContent content, ActorThumbnailRecipe recipe, Guid? code = null,
        uint formId = 0x00092BD2, bool creature = false)
    {
        var identity = ActorTilePersistentKeys.TryManifestIdentity(code ?? Code, recipe, content, formId, creature);
        Assert.NotNull(identity);
        return identity;
    }

    private static string Key(ActorSourceContent content, ActorThumbnailRecipe recipe, Guid? code = null,
        uint formId = 0x00092BD2, bool creature = false)
    {
        return ActorTilePersistentKeys.ManifestKeyText(Manifest(content, recipe, code, formId, creature));
    }

    private static string TileKey(byte[] manifest, ActorTileDependencySet dependencies)
    {
        var key = ActorTilePersistentKeys.TryTileKey(manifest, dependencies);
        Assert.NotNull(key);
        return key.Digest;
    }

    private static ActorTileDependencySet Dependencies(params ActorTileDependency[] items)
    {
        var set = ActorTileDependencySet.FromItems(items);
        Assert.NotNull(set);
        return set;
    }

    private static ActorTileDependency Read(string path, byte content)
    {
        return new ActorTileDependency(ActorTileDependencyKind.MeshRead, path, 0, ActorTileDependencyOutcome.Read,
            Convert.ToHexStringLower(SHA256.HashData([content])));
    }

    private static ActorTileDependency Missing(string path)
    {
        return new ActorTileDependency(ActorTileDependencyKind.MeshRead, path, 0, ActorTileDependencyOutcome.Missing,
            null);
    }

    private static ActorTileDependency Bounded(string path, int maximumBytes, byte content)
    {
        return new ActorTileDependency(ActorTileDependencyKind.MeshBoundedRead, path, maximumBytes,
            ActorTileDependencyOutcome.Read, Convert.ToHexStringLower(SHA256.HashData([content])));
    }

    private static ActorTileDependency Probe(string path, bool present)
    {
        return new ActorTileDependency(ActorTileDependencyKind.MeshPathProbe, path, 0,
            present ? ActorTileDependencyOutcome.Present : ActorTileDependencyOutcome.Missing, null);
    }

    private static ActorSourceContent Content(ActorThumbnailSourceKind kind, params string[] files)
    {
        var content = ActorSourceContent.TryCompute(ActorRecordSources.Capture(kind, files),
            TestContext.Current.CancellationToken, out _);
        Assert.NotNull(content);
        return content;
    }

    private string Write(string name, byte[] bytes)
    {
        var path = Path.Combine(_root, name);
        File.WriteAllBytes(path, bytes);
        File.SetLastWriteTimeUtc(path, Stamp);
        return path;
    }
}
