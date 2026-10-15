using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     Opt-in check (<c>RUN_BUCKET_B=1</c>) that the Arena 3D view never opens in water on the retail install (owner ruling
///     2026-10-14, <see cref="ArenaWorldSceneBuilder" />): every start point a retail level carries stands on a floor, so the
///     never-in-water rule moves no retail start.
/// </summary>
/// <remarks>
///     The figures are an independent Python census (2026-10-14, <c>TestOutput/small-calls-20261014/receipts</c>): 119 of
///     the 550 retail maps carry a set start point (140 set slots), and in its starting level the voxel under each map's
///     first set point is a floor (no chasm on 119 of 119, slot 0 on 119 of 119); ACD.EXE v1.07, emulated, holds a floor
///     position after building each of the 257 cities, its skeleton's MHDR start point 0 (23 of 23 skeletons); the 112 named
///     random dungeons have 171 levels (the random dungeon verifier's count), each arriving at chunk cell (10, 11), a floor
///     in all 32 RANDOM1.MIF chunks, loose and archived.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ArenaWorldStartRetailTests
{
    private const int RetailMapsWithAStart = 119;
    private const int RetailCities = 257;
    private const int RetailNamedRandomDungeonLevels = 171;

    /// <summary>
    ///     Every map level, city and named random dungeon level with a start point: the voxel under the point is no chasm and
    ///     the start pose stands exactly on the point (the rule moved nothing): 119 maps, 257 cities and 171 random dungeon
    ///     levels, each document counted once. Rejects a start pose that ignored the start points, a census that counted a
    ///     document twice (a map's entry and its level's child open one document), and any retail start in a chasm.
    /// </summary>
    [Fact]
    public async Task EveryRetailStart_StandsOnAFloor_SoNoStartMoves()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Arena();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Elder Scrolls: Arena"));
        Assert.SkipWhen(!File.Exists(Path.Combine(root, ArenaLevelLibrary.GlobalArchiveName)),
            RealAssetPaths.SkipMessage("GLOBAL.BSA"));
        await using var source = ArenaWorldSource.Open(root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.SkipWhen(source.GeneratorUnavailableReason is not null,
            "The Arena city generator is unavailable: " + source.GeneratorUnavailableReason);
        Assert.SkipWhen(source.RandomDungeonsUnavailableReason is not null,
            "Random dungeons are unavailable: " + source.RandomDungeonsUnavailableReason);

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var counts = new Dictionary<ArenaWorldDocumentKind, int>();
        foreach (var entry in catalog.Entries)
        {
            if (!source.TryGetTarget(entry.Id, out var target) || target.Document is not { } document ||
                document.Kind is not (ArenaWorldDocumentKind.MifLevel or ArenaWorldDocumentKind.City
                    or ArenaWorldDocumentKind.RandomDungeon) || !seen.Add(document.Id))
            {
                continue;
            }

            var level = await source.LoadLevelAsync(document.Id, token);
            Assert.NotNull(level);
            var start = level.StartPoints.FirstOrDefault(static point => !point.IsUnset);
            if (start.IsUnset)
            {
                continue;
            }

            var point = ArenaWorldFrame.FromNative(level.Planes.Width, start.X, start.Y);
            Assert.True(ArenaWorldFrame.TryGetVoxel(level.Planes.Width, level.Planes.Depth, point.X, point.Y,
                out var column, out var row), document.Id + ": the start point is off the level");
            var collision = ArenaWorldSceneBuilder.Collision(level);
            Assert.True(collision.FloorAt(column, row) >= 0f, document.Id + ": the start point's voxel is a chasm");
            var pose = ArenaWorldSceneBuilder.StartPose(level, collision);
            Assert.Equal(((float)point.X, (float)point.Y), (pose.Position.X, pose.Position.Z));
            counts[document.Kind] = counts.GetValueOrDefault(document.Kind) + 1;
        }

        Assert.Equal((RetailMapsWithAStart, RetailCities, RetailNamedRandomDungeonLevels),
            (counts.GetValueOrDefault(ArenaWorldDocumentKind.MifLevel),
                counts.GetValueOrDefault(ArenaWorldDocumentKind.City),
                counts.GetValueOrDefault(ArenaWorldDocumentKind.RandomDungeon)));
    }
}
