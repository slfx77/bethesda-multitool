using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     NV-INFO-FLAGS, retail (RUN_BUCKET_B=1): the stored flags of every INFO of the installed FalloutNV.esm, read
///     through <see cref="StoredInfoFlags" />, against the counts the dialogue readers measured (DIALOGUE-SYSTEM-RE
///     L1-NV: A/out/flag_counts.txt and A-verify/out/measure.txt) and that this package's helper measured again on
///     November 17, 2026 (NV-INFO-FLAGS/out/fnv_info_flags.txt: the installed master, 245,650,747 bytes, 23,247 INFO
///     records, every one with a four-byte DATA). Each number is a prediction until this runs. Fallout 3 pins no count:
///     nothing was read in its program.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class StoredInfoFlagsRetailTests
{
    /// <summary>INFO, with DATA, Goodbye, Random, Say Once, Info Refusal, Random End, Say Once a Day.</summary>
    private static readonly int[] MeasuredCounts = [23_247, 23_247, 8_275, 6_656, 3_498, 48, 860, 105];

    [Fact]
    public async Task Every_New_Vegas_master_response_reads_the_measured_flag_counts()
    {
        var path = RealAssetPaths.Masters.FalloutNv();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage("FalloutNV.esm"));

        // Never disposed: RealAssetEsmCache owns the result and shares it across this collection.
        var result = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        var infos = result.Records.Dialogues
            .Where(info => info.Tes3 is null && !info.IsSynthesizedGreetingEntry)
            .ToList();
        var stored = infos.Select(info => StoredInfoFlags.For(info, BethesdaGame.FalloutNewVegas)).ToList();
        var counted = new[]
        {
            infos.Count,
            infos.Count(info => info.SerializedInfoData is not null),
            stored.Count(flags => flags.IsGoodbye),
            stored.Count(flags => flags.IsRandom),
            stored.Count(flags => flags.IsSayOnce),
            stored.Count(flags => flags.IsInfoRefusal),
            stored.Count(flags => flags.IsRandomEnd),
            stored.Count(flags => flags.IsSayOnceADay)
        };
        var report = string.Format(CultureInfo.InvariantCulture,
            "INFO {0}, with DATA {1}; Goodbye {2}, Random {3}, Say Once {4}, Info Refusal {5}, Random End {6}, " +
            "Say Once a Day {7}; the model's Goodbye {8}",
            counted[0], counted[1], counted[2], counted[3], counted[4], counted[5], counted[6], counted[7],
            infos.Count(info => info.IsGoodbye));
        TestContext.Current.TestOutputHelper?.WriteLine(report);

        // Measured: Goodbye 8,275 and Random 6,656 (A's flag_counts.txt and this package's helper); Say Once 3,498,
        // Info Refusal 48, Random End 860 and Say Once a Day 105 (the verifier's measure.txt and the helper).
        // Near misses: the old note's mapping gives Say Once 48 and Random End 3,498; InfoFlags gives 0 for every bit.
        Assert.True(counted.SequenceEqual(MeasuredCounts), report);

        // The converter's input is untouched: the plugin parser leaves InfoFlags 0 on every master response.
        Assert.Equal(0, infos.Count(info => info.InfoFlags != 0));
    }
}
