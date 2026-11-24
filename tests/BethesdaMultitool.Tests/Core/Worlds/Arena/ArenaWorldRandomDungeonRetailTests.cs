using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Arena.Generation;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Core.Formats.Arena.Generation;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of random dungeons in the Arena world catalog on the retail install: all 112
///     named ones open in 2D and 3D from level 0 with their levels as children; every city's wilderness reports the
///     verifier's door census and lists its four nearest doors, each opening its dungeon; a model states the loose
///     RANDOM1.MIF it was built from (<see cref="ArenaRandomDungeonVectors" /> holds the census).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ArenaWorldRandomDungeonRetailTests
{
    /// <summary>The SHA-256 of the retail loose RANDOM1.MIF (Steam, the v1.07 CD and the v1.04 floppy disk 8 alike).</summary>
    private const string RetailRandom1Sha256 = "48d36718291522f626d258c7fdc6802d482ecf5ea00e6031aa66827323a73b97";

    /// <summary>The identity fragment of a wilderness entry's dungeon children (its window children carry /window/).</summary>
    private const string DungeonChild = "/wilderness/dungeon/";

    /// <summary>
    ///     The 112 named random dungeons (provinces 0 to 7, locals 34 to 47) each open a map and a scene of level 0, 64 x 32,
    ///     in one frame, and list one child per level when there are several (1 or 2 levels each).
    /// </summary>
    [Fact]
    public async Task EveryNamedRandomDungeon_OpensInBothViews()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.SkipWhen(source.RandomDungeonsUnavailableReason is not null,
            "Random dungeons are unavailable: " + source.RandomDungeonsUnavailableReason);

        var randoms = catalog.Entries.Where(static entry => entry.ParentId is null &&
                                                            entry.Label.StartsWith("Random dungeon", StringComparison.Ordinal))
            .ToList();
        Assert.Equal(8 * 14, randoms.Count);
        foreach (var entry in randoms)
        {
            Assert.True(entry.HasMap2D && entry.HasScene3D, entry.Id);
            var children = catalog.GetChildren(entry.Id);
            Assert.True(children.Count is 0 or 2, entry.Id);
            Assert.EndsWith(children.Count == 0 ? " of 14" : " of 14, 2 levels", entry.Label, StringComparison.Ordinal);
            Assert.Null(entry.ContentCount);
            var map = await source.LoadMapAsync(entry, token);
            var scene = await source.LoadSceneAsync(entry, token);
            Assert.NotNull(map);
            Assert.NotNull(scene);
            Assert.Equal(128 * 64, map.Document.Bounds.Width);
            Assert.Equal(128 * 32, map.Document.Bounds.Height);
            Assert.True(scene.Coordinates.HasSameFrame(map.Document.Coordinates), entry.Id);
            Assert.NotNull(scene.StartPose);
        }
    }

    /// <summary>
    ///     Every city's wilderness reports the verifier's census (56,241 doors around the 256 cities, 1,366 edge doors) and
    ///     lists the four nearest doors' dungeons first among its dungeon children, at the census's chunks (the windows it
    ///     also lists, and the dungeons of the other doors they show, are checked by ArenaWorldWildernessWindowRetailTests);
    ///     Thorkan Park's dungeons open, 64 x 64.
    /// </summary>
    [Fact]
    public async Task EveryWilderness_ListsItsNearestDoors_AndTheyOpen()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var result = await source.LoadCatalogResultAsync(token);
        Assert.SkipWhen(source.GeneratorUnavailableReason is not null,
            "The Arena city generator is unavailable: " + source.GeneratorUnavailableReason);
        Assert.SkipWhen(source.RandomDungeonsUnavailableReason is not null,
            "Random dungeons are unavailable: " + source.RandomDungeonsUnavailableReason);
        var (doors, edgeDoors, _, cities) = ArenaRandomDungeonVectors.Census();
        var catalog = result.Catalog;

        Assert.Equal(256, result.DoorCensus.Count);
        Assert.All(result.DoorCensus, static census => Assert.Null(census.Reason));
        Assert.Equal(doors, result.DoorCensus.Sum(static census => census.Doors));
        Assert.Equal(edgeDoors, result.DoorCensus.Sum(static census => census.EdgeDoors));
        foreach (var city in cities)
        {
            var wilderness = ArenaWorldIds.LocationWilderness(city.Province, city.Local);
            var listed = catalog.GetChildren(wilderness).Select(static child => child.Id)
                .Where(static id => id.Contains(DungeonChild, StringComparison.Ordinal))
                .Take(city.Nearest.Length);
            var expected = city.Nearest.Select(door =>
                ArenaWorldIds.LocationWildernessDungeon(city.Province, city.Local, door[0], door[1]));
            Assert.Equal(expected, listed);
        }

        var thorkan = Assert.Single(cities, static city => city.Name == "Thorkan Park");
        foreach (var child in catalog.GetChildren(ArenaWorldIds.LocationWilderness(thorkan.Province, thorkan.Local))
                     .Where(static entry => entry.Id.Contains(DungeonChild, StringComparison.Ordinal)))
        {
            Assert.True(child.HasMap2D && child.HasScene3D, child.Id);
            var map = await source.LoadMapAsync(child, token);
            var scene = await source.LoadSceneAsync(child, token);
            Assert.NotNull(map);
            Assert.NotNull(scene);
            Assert.Equal(128 * 64, map.Document.Bounds.Height);
            Assert.True(scene.Coordinates.HasSameFrame(map.Document.Coordinates), child.Id);
        }
    }

    /// <summary>
    ///     A named dungeon's model states the retail loose RANDOM1.MIF (48d36718..., residency loose: the install holds the
    ///     loose file, so the game never falls back to GLOBAL.BSA's) as its input, the rules with their addresses, and the
    ///     random dungeon diagnostic.
    /// </summary>
    [Fact]
    public async Task Model_NamesTheLooseRandom1AsItsInput()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.SkipWhen(source.RandomDungeonsUnavailableReason is not null,
            "Random dungeons are unavailable: " + source.RandomDungeonsUnavailableReason);
        Assert.True(catalog.TryGetEntry(ArenaWorldIds.Location(0, 34), out var entry));
        Assert.True(source.TryGetTarget(entry.Id, out var target));

        var model = await source.Content.LoadModelAsync(target.Document!.Id, token);

        Assert.NotNull(model);
        var row = Assert.Single(model.NativeStates, static state => state.Kind == ArenaWorldSource.GeneratedRowKind);
        Assert.Contains(RetailRandom1Sha256, row.PayloadJson, StringComparison.Ordinal);
        Assert.Contains("\"residency\":\"loose\"", row.PayloadJson, StringComparison.Ordinal);
        Assert.Contains("0000:2A73", row.PayloadJson, StringComparison.Ordinal);
        Assert.Contains(model.Diagnostics, static d => d.Code == ArenaWorldSource.RandomDungeonDiagnostic);
        Assert.NotEmpty(model.Images);
    }

    private static ArenaWorldSource OpenRetail()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Arena();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Elder Scrolls: Arena"));
        Assert.SkipWhen(!File.Exists(Path.Combine(root, ArenaLevelLibrary.GlobalArchiveName)),
            RealAssetPaths.SkipMessage("GLOBAL.BSA"));
        Assert.SkipWhen(!File.Exists(Path.Combine(root, ArenaRandomDungeonChunks.FileName)),
            RealAssetPaths.SkipMessage(ArenaRandomDungeonChunks.FileName));
        return ArenaWorldSource.Open(root);
    }
}
