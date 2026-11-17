using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Media.Sprite;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Sprite;

/// <summary>
///     The rates read from the games' programs (SPRITE-RATES, 2026-11-16): a Daggerfall TEXTURE record's period on
///     FALL.EXE's game timer (45,937,500 units in 46,871 seconds), Fallout's whole-millisecond delay and its default
///     for a stored 0, the riding view's two BIOS ticks and the weapon pictures the swing steps. Every expected length
///     is worked by hand from the program's numbers, never from the code under test.
/// </summary>
public sealed class SpriteGameRateTests
{
    /// <summary>
    ///     A record storing 142 shows a frame for 142 x 46,871 / 45,937,500 s = 0.14488559 s, floored to 1,448,855
    ///     ticks, about 6.902 frames a second. Near misses: our 10 frames a second (1,000,000 ticks); the program's
    ///     designed 999.6875 units a second without its truncation (1,420,443); the period as milliseconds (1,420,000).
    /// </summary>
    [Fact]
    public void ATextureRecordPlaysItsPeriodOnTheGamesTimer()
    {
        var rate = DecodeTexture(142).RateOf(0);

        Assert.Equal(SpriteRateSource.GameTimerPeriod, rate.Source);
        Assert.Equal(142, rate.StoredPeriod);
        Assert.Equal(142L * 46_871 * TimeSpan.TicksPerSecond / 45_937_500, rate.FrameTicks);
        Assert.Equal(TimeSpan.FromTicks(1_448_855), rate.FrameDuration);
        Assert.InRange(rate.PlayedFramesPerSecond, 6.9019, 6.9021);
    }

    /// <summary>
    ///     The frame is the game's (timer / period) mod the frame count, counted from the start: 289 ms into a
    ///     two-frame record of period 142 is 2,890,000 / 1,448,855 = 1 whole frame, so frame 1. Near misses: our 10
    ///     frames a second (2 frames: frame 0), the designed 999.6875 units (2,890,000 / 1,420,443 = 2: frame 0) and
    ///     1,000 units a second (frame 0).
    /// </summary>
    [Fact]
    public void TheFrameIsTheTimerOverThePeriodModTheCount()
    {
        var rate = DecodeTexture(142).RateOf(0);

        Assert.Equal(1, SpritePlaybackClock.PositionAt(0, 2, rate.FrameDuration, TimeSpan.FromTicks(2_890_000)));
        Assert.Equal(0, SpritePlaybackClock.PositionAt(0, 2, rate.FrameDuration, TimeSpan.FromTicks(2_897_710)));
    }

    /// <summary>
    ///     A stored 15 frames a second waits 1000 / 15 = 66 whole milliseconds (660,000 ticks, 15.15 frames a
    ///     second), as both programs divide; a stored 0 is the game's 10, 100 ms. Near misses: a second over the rate
    ///     (666,666 ticks); our 10 frames a second with the words of an unread default.
    /// </summary>
    [Fact]
    public void AFalloutArtWaitsTheGamesWholeMillisecondDelay()
    {
        var fifteen = SpriteAnimationFixtures.Decode(15).Animation;
        var zero = SpriteAnimationFixtures.Decode(0).Animation;

        Assert.NotNull(fifteen);
        Assert.NotNull(zero);
        Assert.Equal(TimeSpan.FromTicks(660_000), fifteen.Rate.FrameDuration);
        Assert.Equal(15, fifteen.Rate.FramesPerSecond);
        Assert.Equal(66, fifteen.Rate.PeriodMilliseconds);
        Assert.Equal(SpriteRateSource.Stored, fifteen.Rate.Source);
        Assert.Equal(TimeSpan.FromTicks(1_000_000), zero.Rate.FrameDuration);
        Assert.Equal(SpriteRateSource.EngineDefault, zero.Rate.Source);
    }

    /// <summary>
    ///     A stored rate above 1,000 frames a second gives the game a delay of 0 ms, whose handling is not read: it
    ///     plays ours, a second over the rate (1,001: 9,990 ticks), with the words of an unread rate. Near misses: a
    ///     0-tick frame, which TryCreate refuses; the game's words (Stored, "played as the game's 0 ms a frame").
    /// </summary>
    [Fact]
    public void ADelayOfZeroKeepsASecondOverTheRate()
    {
        var rate = SpriteAnimation.FalloutRate(1_001);

        Assert.Equal(SpriteRateSource.OursUnread, rate.Source);
        Assert.Equal(1_001, rate.FramesPerSecond);
        Assert.Equal(0, rate.PeriodMilliseconds);
        Assert.Equal(9_990, rate.FrameTicks);
        Assert.True(rate.IsPlayable);
        Assert.Equal(SpriteRateSource.Stored, SpriteAnimation.FalloutRate(1_000).Source);
    }

    /// <summary>
    ///     MRED00I0.CFA and MRED01I0.CFA show a picture for two BIOS ticks: 2 x 11 x 8,522 x 65,536 / (13,125,000
    ///     x 8,519) s = 0.10988950 s, 1,098,895 ticks. The moons keep ours. Near misses: our 10 frames a second
    ///     (1,000,000); the unprogrammed PIT's 18.2065 ticks a second (1,098,508).
    /// </summary>
    [Fact]
    public void TheRidingViewPlaysTwoBiosTicksAPicture()
    {
        var horse = SpriteAnimation.DaggerfallCfaRate("MRED01I0.CFA");

        Assert.Equal(2L * 11 * 8_522 * 65_536 * 10_000_000 / (13_125_000L * 8_519), horse.FrameTicks);
        Assert.Equal(1_098_895, horse.FrameTicks);
        Assert.Equal(SpriteRateSource.GameBiosTicks, horse.Source);
        Assert.Equal(SpriteRateSource.GameBiosTicks, SpriteAnimation.DaggerfallCfaRate("mred00i0.cfa").Source);
        Assert.Equal(SpriteAnimation.OursUnread, SpriteAnimation.DaggerfallCfaRate("MOON00I0.CFA"));
    }

    /// <summary>
    ///     The weapon pictures FALL.EXE loads (WEAPONnn.CIF, WEAPO1nn.CIF) play ours and say the swing steps them; a
    ///     spell hand and a name that only starts like one keep the words of an unread rate. Near miss: a prefix match
    ///     alone (WEAPONXX.CIF).
    /// </summary>
    [Fact]
    public void AWeaponsPicturesSayTheSwingStepsThem()
    {
        Assert.Equal(SpriteRateSource.OursSteppedBySwing, SpriteAnimation.DaggerfallCifRate("WEAPON04.CIF").Source);
        Assert.Equal(SpriteRateSource.OursSteppedBySwing, SpriteAnimation.DaggerfallCifRate("weapo101.cif").Source);
        Assert.Equal(TimeSpan.FromTicks(1_000_000), SpriteAnimation.DaggerfallCifRate("WEAPON11.CIF").FrameDuration);
        Assert.Equal(SpriteAnimation.OursUnread, SpriteAnimation.DaggerfallCifRate("FIRE00C6.CIF"));
        Assert.Equal(SpriteAnimation.OursUnread, SpriteAnimation.DaggerfallCifRate("WEAPONXX.CIF"));
    }

    private static SpriteAnimation DecodeTexture(int period)
    {
        var animation = SpriteRenderPipeline.DecodeBytes(SpriteAnimationFixtures.Texture(period, period),
            SpriteAnimationFixtures.TextureName, static _ => new byte[Palette.RgbByteCount]).Animation;
        Assert.NotNull(animation);
        return animation;
    }
}
