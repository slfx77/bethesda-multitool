using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Redguard;

/// <summary>
///     RG-3DC R8 and R9 on the 27 retail maps (design 4.2 item 7; D-1 and D-2 measured by the design's Python over the
///     raw RGM bytes, <c>design/scripts/ragr_tiling.py</c>, <c>mpob_actors.py</c> and <c>actor_census.py</c>; the ISLAND
///     table is the verifier's, C6). Nothing here is compared with the reader's own output.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class RedguardRgmAnimationsRetailTests
{
    /// <summary>
    ///     Every map's table reads (RAAN at the running position, every object's RAGR walk tiling the chunk); 213 objects own
    ///     RAAN entries, 212 of them have a group 0, which is their first RAGR record each time, and 192 of those 212 rest
    ///     somewhere other than (entry 0, frame 0) (C6). ISLAND: CYRUS rests on cyrsa004 frame 1 (near miss, the second
    ///     frame entry: frame 2), AVIK on avika001 frame 1, COYLE on coyla001 frame 1, GREMLIN on grema001 frame 92 (near
    ///     miss: frame 50).
    /// </summary>
    [Fact]
    public void EveryMap_ReadsItsTable_AndIslandsActorsRestWhereRgExePutsThem()
    {
        var maps = Maps();
        int animated = 0, withGroupZero = 0, firstIsZero = 0, moved = 0;
        foreach (var path in maps)
        {
            var map = RedguardRgmFile.Parse(File.ReadAllBytes(path), Path.GetFileName(path));
            Assert.False(map.Animations.IsRefused, Path.GetFileName(path) + ": " + map.Animations.Reason);
            foreach (var actor in map.Animations.Objects)
            {
                animated++;
                if (actor.Groups.Any(static group => group.Id == 0))
                {
                    withGroupZero++;
                    firstIsZero += actor.Groups[0].Id == 0 ? 1 : 0;
                    Assert.NotNull(actor.RestFrame);
                    moved += actor.RestFrame.MeshEntry != 0 || actor.RestFrame.Frame != 0 ? 1 : 0;
                }
            }
        }

        Assert.Equal((213, 212, 212, 192), (animated, withGroupZero, firstIsZero, moved));

        var island = RedguardRgmFile.Parse(File.ReadAllBytes(maps.Single(static p =>
            Path.GetFileName(p).Equals("ISLAND.RGM", StringComparison.OrdinalIgnoreCase))), "ISLAND.RGM").Animations;
        Assert.Equal(("cyrsa004", 1), Rest(island, "CYRUS"));
        Assert.Equal(("avika001", 1), Rest(island, "AVIK"));
        Assert.Equal(("coyla001", 1), Rest(island, "COYLE"));
        Assert.Equal(("grema001", 92), Rest(island, "GREMLIN"));
        Assert.NotEqual(("cyrsa004", 2), Rest(island, "CYRUS"));
        Assert.NotEqual(("grema001", 50), Rest(island, "GREMLIN"));
    }

    /// <summary>
    ///     The MPOB actor rows (D-2): 656 rows name no mesh and an animated object; 30 (CATACOMB's rats) have no RAGR group
    ///     0; the other 626 each draw through the legacy level loader, 591 as a still of a loose <c>.3DC</c> frame (396 of
    ///     them not (entry 0, frame 0)) and 35 as an inline single-frame ROB segment at frame 0; no actor still fails.
    /// </summary>
    [Fact]
    public void EveryActorRow_ResolvesThroughItsPlaceholderOrItsInlineSegment()
    {
        int rows = 0, noGroup = 0, loose = 0, inline = 0, looseMoved = 0;
        foreach (var path in Maps())
        {
            var map = RedguardRgmFile.Parse(File.ReadAllBytes(path), Path.GetFileName(path));
            using var level = RedguardLevelLoader.Load(path);
            Assert.Empty(level.MeshFailures);
            foreach (var row in map.Placements)
            {
                if (map.Animations.ActorFor(row) is not { } actor)
                {
                    continue;
                }

                rows++;
                if (actor.RestFrame is not { } rest)
                {
                    noGroup++;
                    Assert.Contains("no RAGR group 0", actor.RestFrameReason, StringComparison.Ordinal);
                    continue;
                }

                if (level.MeshOrigins.TryGetValue($"{rest.Stem}@{rest.Frame}", out var still) &&
                    still.Source == RedguardMeshSource.LooseAnimatedStill)
                {
                    loose++;
                    looseMoved += rest.MeshEntry != 0 || rest.Frame != 0 ? 1 : 0;
                }
                else
                {
                    Assert.Equal(0, rest.Frame);
                    Assert.Equal(RedguardMeshSource.RobSegment, level.MeshOrigins[rest.Stem].Source);
                    inline++;
                }
            }

            Assert.Equal(level.Scene.ActorsPlaced, level.Scene.ActorsResolved);
        }

        Assert.Equal((656, 30, 591, 35, 396), (rows, noGroup, loose, inline, looseMoved));
    }

    private static (string Stem, int Frame) Rest(RedguardRgmAnimationTable table, string label)
    {
        var rest = Assert.IsType<RedguardRgmRestFrame>(table.Find(label)?.RestFrame);
        return (rest.Stem, rest.Frame);
    }

    private static string[] Maps()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Redguard();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Redguard"));
        var maps = Directory.GetFiles(Path.Combine(root, "maps"), "*.RGM").Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(27, maps.Length);
        return maps;
    }
}
