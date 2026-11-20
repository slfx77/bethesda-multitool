using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     Opt-in pins (<c>RUN_BUCKET_B=1</c>) of the placement count on the Steam install's BLOCKS.BSA and the 1.0 CD's
///     (byte-identical, md5 55256fca9a3cd8e6bb3877c94c96658b), against the two readings of 2026-11-18
///     (TestOutput/matrix-plan-20261116/DF-MODEL-21818: where/ANSWER.md, where-verify/VERIFY.md) and the package's own
///     Python reader (DF-MODEL-PLACEMENTS/tools/count_placements.py): the four control totals, 21818 and its whole kit
///     never placed, its placed twin 1000 862 times in interiors, the six placed floors 1,248 times, and 41710 43
///     times.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class DaggerfallModelPlacementsRetailTests
{
    private static readonly uint[] PlacedFloors = [1000, 1100, 1300, 1500, 1700, 1800];

    /// <summary>
    ///     The four control totals (9,982 sub-block exterior, 9,153 block-level, 226,268 interior, 22,961 dungeon
    ///     models, 78 of them in lists the game never loads), every block read; 21818 = 0 and the 576 records of its
    ///     kit (21000 to 21863) = 0; 1000 = 862, all interiors, in 253 blocks; the six floors 1,248; 41710 = 43 (19
    ///     outside, 24 dungeons) in 25 blocks. ⛔ Control: the same pass sees 41710 and 1000, so its zeros discriminate.
    /// </summary>
    [Fact]
    public void TheSteamInstallMatchesTheReadings()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var arena2 = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(arena2 is null, RealAssetPaths.SkipMessage("The Elder Scrolls II: Daggerfall"));

        AssertReadings(DaggerfallModelPlacements.Count(Path.Combine(arena2!, DaggerfallBlocksFile.FileName),
            TestContext.Current.CancellationToken));
    }

    /// <summary>The 1.0 CD keeps BLOCKS.BSA loose beside PACKED.DAT; it counts as the Steam install does.</summary>
    [Fact]
    public void TheCdCountsAsTheSteamInstallDoes()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var arena2 = RealAssetPaths.Classics.DaggerfallCdArena2();
        Assert.SkipWhen(arena2 is null, RealAssetPaths.SkipMessage("The Elder Scrolls II: Daggerfall 1.0 CD"));

        AssertReadings(DaggerfallModelPlacements.Count(Path.Combine(arena2!, DaggerfallBlocksFile.FileName),
            TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     <c>classic mesh info &lt;ARENA2&gt; -e 21818</c> prints the never-placed line and <c>-e 1000</c> the placed
    ///     one, through the shipped exe. ⛔ Control: the two lines differ, so the CLI reads the count, not a constant.
    /// </summary>
    [Fact]
    public async Task ClassicMeshInfoPrintsTheLine()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var arena2 = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(arena2 is null, RealAssetPaths.SkipMessage("The Elder Scrolls II: Daggerfall"));

        var never = await CliExeRunner.RunAsync(["classic", "mesh", "info", arena2!, "-e", "21818"],
            TestContext.Current.CancellationToken);
        var placed = await CliExeRunner.RunAsync(["classic", "mesh", "info", arena2!, "-e", "1000"],
            TestContext.Current.CancellationToken);

        Assert.True(never.ExitCode == 0, never.Describe());
        Assert.True(placed.ExitCode == 0, placed.Describe());
        Assert.Contains("Never placed by the game's blocks.", never.StandardOutput, StringComparison.Ordinal);
        Assert.Contains("Placed by the game's blocks 862 times (interiors).", placed.StandardOutput,
            StringComparison.Ordinal);
        Assert.DoesNotContain("Never placed", placed.StandardOutput, StringComparison.Ordinal);
    }

    private static void AssertReadings(DaggerfallModelPlacements counted)
    {
        Assert.True(counted.IsComplete);
        Assert.Equal((9982, 9153, 226268, 22961, 78, 0),
            (counted.Totals.SubBlockExterior, counted.Totals.BlockLevel, counted.Totals.Interior,
                counted.Totals.Dungeon, counted.Totals.DungeonNeverLoaded, counted.Totals.DungeonUnresolved));
        Assert.Equal(2474, counted.DistinctIds);

        var target = counted.For(21818);
        Assert.Equal((0, 0), (target.Total, target.NeverLoaded));
        var kit = Enumerable.Range(21000, 864).Select(id => counted.For((uint)id)).ToList();
        Assert.Equal(0, kit.Sum(placement => placement.Total + placement.NeverLoaded));

        var twin = counted.For(1000);
        Assert.Equal((0, 862, 0, 0, 253),
            (twin.Outside, twin.Interior, twin.Dungeon, twin.NeverLoaded, twin.Blocks.Count));
        Assert.Equal(1248, PlacedFloors.Sum(id => counted.For(id).Total));

        var known = counted.For(41710);
        Assert.Equal((19, 0, 24, 0, 25),
            (known.Outside, known.Interior, known.Dungeon, known.NeverLoaded, known.Blocks.Count));

        // The two models FALL.EXE's code loads by number (S1): 41506 in no block, 41508 once, in SHIPAA00.RMB.
        var byNumber = counted.For(41506);
        var onShip = counted.For(41508);
        Assert.Equal((0, 0), (byNumber.Total, byNumber.NeverLoaded));
        Assert.Equal((0, 1, 0, 0), (onShip.Outside, onShip.Interior, onShip.Dungeon, onShip.NeverLoaded));
        Assert.Equal("SHIPAA00.RMB", string.Join('|', onShip.Blocks));
    }
}
