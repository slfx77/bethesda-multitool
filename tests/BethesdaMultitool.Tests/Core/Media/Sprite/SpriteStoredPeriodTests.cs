using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Media.Sprite;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Sprite;

/// <summary>
///     The rate belongs to the sequence: per format a synthetic file whose two sequences store DIFFERENT frame periods,
///     decoded through the browser's route. Battlespire plays its stored period in milliseconds; a TEXTURE.nnn carries
///     its records' periods in the words but plays ours (the timer the game divides is not read); a Redguard TEXBSI's
///     BHDR +16 is not taken as a period (no note ties it to RG.EXE's).
/// </summary>
public sealed class SpriteStoredPeriodTests
{
    /// <summary>
    ///     Records storing 142 and 514 report (10 fps, OursPeriodUnitUnread, 142) and (..., 514). Near misses: one rate
    ///     per file (both alike); our rate with "the game's is not read" (OursUnread, the stored period lost); the
    ///     period assumed to be milliseconds (PeriodMilliseconds 142, which no note reads).
    /// </summary>
    [Fact]
    public void EachTextureRecordCarriesItsStoredPeriodButPlaysOurs()
    {
        var animation = Decode(SpriteAnimationFixtures.Texture(142, 514), SpriteAnimationFixtures.TextureName);

        Assert.Equal(2, animation.Sequences.Count);
        Assert.Equal(SpriteFrameRate.PerSecond(10, SpriteRateSource.OursPeriodUnitUnread, 142), animation.RateOf(0));
        Assert.Equal(SpriteFrameRate.PerSecond(10, SpriteRateSource.OursPeriodUnitUnread, 514), animation.RateOf(1));
        Assert.Equal(0, animation.RateOf(0).PeriodMilliseconds);
    }

    /// <summary>
    ///     Images storing 71 and 142 play 71 ms and 142 ms a frame, and a stored 0 plays ours with its own words. Near
    ///     misses: one rate per file; our 10 frames a second for a file that stores a period.
    /// </summary>
    [Fact]
    public void EachBattlespireImagePlaysItsStoredPeriod()
    {
        var animation = Decode(SpriteAnimationFixtures.Bsi(71, 142), "TWOFIRES.BSI");

        Assert.Equal(2, animation.Sequences.Count);
        Assert.Equal(SpriteFrameRate.Period(71, SpriteRateSource.StoredPeriodMilliseconds), animation.RateOf(0));
        Assert.Equal(SpriteFrameRate.Period(142, SpriteRateSource.StoredPeriodMilliseconds), animation.RateOf(1));
        Assert.Equal(TimeSpan.FromTicks(1_420_000), animation.RateOf(1).FrameDuration);

        var none = Decode(SpriteAnimationFixtures.Bsi(0, 71), "TWOFIRES.BSI");
        Assert.Equal(SpriteFrameRate.PerSecond(10, SpriteRateSource.OursNoStoredPeriod), none.RateOf(0));
    }

    /// <summary>
    ///     Two TEXBSI images whose BHDR +16 words differ (71, 114) both play ours with the words for an unread timer.
    ///     Near miss: reading +16 as the period (71 and 114 ms), a field the notes do not tie to RG.EXE's division.
    /// </summary>
    [Fact]
    public void ARedguardTexBsiPlaysOursWithItsReason()
    {
        var animation = Decode(SpriteAnimationFixtures.TexBsi(), SpriteAnimationFixtures.TexBsiName);

        Assert.Equal(2, animation.Sequences.Count);
        Assert.Equal(SpriteFrameRate.PerSecond(10, SpriteRateSource.OursTimerNotRead), animation.RateOf(0));
        Assert.Equal(animation.RateOf(0), animation.RateOf(1));
    }

    private static SpriteAnimation Decode(byte[] bytes, string name)
    {
        var animation = SpriteRenderPipeline.DecodeBytes(bytes, name,
            static _ => new byte[Palette.RgbByteCount]).Animation;
        Assert.NotNull(animation);
        return animation;
    }
}
