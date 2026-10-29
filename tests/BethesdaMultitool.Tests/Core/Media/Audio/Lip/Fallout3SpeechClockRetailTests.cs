using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Media.Audio.Lip;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Audio.Lip;

/// <summary>
///     FO3-IDENTITY R4 on retail data: Fallout3.exe 1.7.0.4 runs New Vegas's LIP clock (C7, C8), so Fallout 3's
///     flags-1 grids keep <see cref="LipSpeechSchedule.Create" />. The masters and archive are the staged Fallout 3 build's
///     (its Fallout3.esm is the installed one byte for byte); pinned by editor ID and value, never by a hash.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class Fallout3SpeechClockRetailTests
{
    /// <summary>The DATA bytes 7B 14 2E 3E read little-endian: float32 0.17000000178813934, as in FalloutNV.esm.</summary>
    private const int SpeechDelayBits = 0x3E2E147B;

    /// <summary>Requires the repository's explicit real-asset test opt-in.</summary>
    public Fallout3SpeechClockRetailTests() => BucketBTestGuard.SkipUnlessEnabled();

    /// <summary>
    ///     D-3: Fallout3.esm overrides fSpeechDelay to 0.17f (the exe default is 0.0, C8). Control: an inventory without
    ///     the setting resolves to no value, never the static zero.
    /// </summary>
    [Fact]
    public async Task Fallout3SpeechDelay_IsTheMastersGmst()
    {
        var esm = RealAssetPaths.Fallout3Builds.Steam2026();
        Assert.SkipUnless(esm is not null, RealAssetPaths.SkipMessage("the Fallout 3 build's Fallout3.esm"));
        var settings = (await RealAssetEsmCache.LoadAsync(esm, TestContext.Current.CancellationToken)).Records.GameSettings;

        var resolution = SpeechDelayResolver.Resolve([new GameSettingSource("Fallout3.esm", settings)],
            TestContext.Current.CancellationToken);

        Assert.Equal(SpeechDelayResolutionStatus.Resolved, resolution.Status);
        Assert.Equal("fSpeechDelay", resolution.Winner!.Record.EditorId, ignoreCase: true);
        Assert.Equal(SpeechDelayBits, BitConverter.SingleToInt32Bits(resolution.Value!.Value));
        var without = settings.Where(setting =>
            !string.Equals(setting.EditorId, "fSpeechDelay", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(SpeechDelayResolutionStatus.Missing,
            SpeechDelayResolver.Resolve([new GameSettingSource("Fallout3.esm", without)],
                TestContext.Current.CancellationToken).Status);
    }

    /// <summary>
    ///     Every .lip in Fallout - MenuVoices.bsa decodes as a flags-1 grid whose signed starting frame lies in -37..23
    ///     (docs/formats/lip-fo3-fnv.md: the combined FO3/FNV corpus range), and its audio delay at fSpeechDelay 0.17f
    ///     equals both of C8's forms: the float32 form this schedule uses and the x87 binary64 form (D-5: they agree on
    ///     every lead 0..37, so 0 disagreements are expected). This projects each original header onto a neutral
    ///     grid to isolate its clock; original out-of-range phonemes remain unsupported for playback.
    /// </summary>
    [Fact]
    public void Fallout3MenuVoices_AudioDelayIsPrecisionIndependent()
    {
        var archive = RealAssetPaths.Fallout3Builds.Steam2026("Fallout - MenuVoices.bsa");
        Assert.SkipUnless(archive is not null, RealAssetPaths.SkipMessage("the Fallout 3 build's Fallout - MenuVoices.bsa"));
        const float delay = 0.17f;
        Assert.Equal(SpeechDelayBits, BitConverter.SingleToInt32Bits(delay));

        var lips = 0;
        var unsupportedPhonemeGrids = 0;
        var disagreements = new List<string>();
        using var extractor = new BsaExtractor(archive);
        foreach (var record in extractor.Archive.AllFiles)
        {
            TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
            if (!record.FullPath.EndsWith(".lip", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var timeline = LipDecoder.Decode(extractor.ExtractFile(record), TestContext.Current.CancellationToken);
            lips++;
            Assert.Equal(1u, timeline.Flags);
            Assert.InRange(timeline.StartingFrame, -37, 23);
            var lead = timeline.StartingFrame < 0 ? -timeline.StartingFrame : 0;
            var schedule = LipSpeechSchedule.Create(LipSpeechFixture.Blank(timeline.StartingFrame, 1), delay,
                TestContext.Current.CancellationToken);
            if (schedule.AudioDelayMilliseconds != Float32Delay(lead, delay) ||
                schedule.AudioDelayMilliseconds != Binary64Delay(lead, delay))
            {
                disagreements.Add(record.FullPath);
            }
            if (HasOutOfRangePhoneme(timeline))
            {
                var refusal = Assert.Throws<NotSupportedException>(() =>
                    LipSpeechSchedule.Create(timeline, delay, TestContext.Current.CancellationToken));
                Assert.Contains("outside [0, 1]", refusal.Message, StringComparison.Ordinal);
                unsupportedPhonemeGrids++;
            }
        }

        Assert.True(lips > 0, "Fallout - MenuVoices.bsa holds no .lip.");
        Assert.True(unsupportedPhonemeGrids > 0, "The original out-of-range phoneme regression was not exercised.");
        Assert.True(disagreements.Count == 0,
            $"{disagreements.Count} of {lips} lines disagree: {string.Join(", ", disagreements.Take(10))}");
    }

    /// <summary>Finds original phoneme values that the playback profile deliberately refuses without clamping.</summary>
    private static bool HasOutOfRangePhoneme(LipTimeline timeline)
    {
        for (var row = 0; row < timeline.FrameCount; row++)
        {
            for (var channel = 0; channel < LipSpeechSchedule.PhonemeChannelCount; channel++)
            {
                if (timeline.GetValue(row, channel) is < 0f or > 1f)
                {
                    return true;
                }
            }
        }
        return false;
    }

    /// <summary>trunc(float32(float32(q + d) x 1000f)), q = float32(lead x float32(1/30)).</summary>
    private static int Float32Delay(int lead, float delay)
    {
        var q = (float)lead * (1f / 30f);
        return (int)((float)(q + delay) * 1000f);
    }

    /// <summary>trunc(float32(((double)q + (double)d) x 1000.0)): the actors' x87 form at 53 bits.</summary>
    private static int Binary64Delay(int lead, float delay)
    {
        var q = (float)lead * (1f / 30f);
        return (int)(float)(((double)q + delay) * 1000d);
    }
}
