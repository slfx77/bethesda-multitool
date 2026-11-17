using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Media.Sprite;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Sprite;

/// <summary>
///     The rate belongs to the sequence: per format a synthetic file whose two sequences store DIFFERENT frame periods,
///     decoded through the browser's route. Battlespire plays its stored period in milliseconds; a TEXTURE.nnn plays
///     its records' periods in units of FALL.EXE's game timer (re-pinned by SPRITE-RATES: the timer's rate was read
///     from the program, so the rates changed; the periods did not); a Redguard TEXBSI's BHDR +16 is not taken as a
///     period (no note ties it to RG.EXE's).
/// </summary>
public sealed class SpriteStoredPeriodTests
{
    /// <summary>
    ///     Records storing 142 and 514 play 142 and 514 game-timer units a frame: 142 x 46,871 x 10^7 / 45,937,500 =
    ///     1,448,855 ticks (floored) and 514 x ... = 5,244,450. Near misses: one rate per file (both alike); our 10
    ///     frames a second (1,000,000 ticks); the period taken as milliseconds (1,420,000 ticks).
    /// </summary>
    [Fact]
    public void EachTextureRecordPlaysItsStoredPeriodOnTheGamesTimer()
    {
        var animation = Decode(SpriteAnimationFixtures.Texture(142, 514), SpriteAnimationFixtures.TextureName);

        Assert.Equal(2, animation.Sequences.Count);
        Assert.Equal(SpriteFrameRate.Ticks(1_448_855, SpriteRateSource.GameTimerPeriod, 142), animation.RateOf(0));
        Assert.Equal(SpriteFrameRate.Ticks(5_244_450, SpriteRateSource.GameTimerPeriod, 514), animation.RateOf(1));
        Assert.Equal(0, animation.RateOf(0).PeriodMilliseconds);
    }

    /// <summary>
    ///     Images storing 71 and 142 play 71 ms and 142 ms a frame, and a stored 0 plays ours with its own words (the
    ///     game never clock-times it). Near misses: one rate per file; our 10 frames a second for a file that stores a
    ///     period; the words of a file that stores no period for an image that stores 0.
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
        Assert.Equal(SpriteFrameRate.PerSecond(10, SpriteRateSource.OursNeverClockTimed), none.RateOf(0));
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
