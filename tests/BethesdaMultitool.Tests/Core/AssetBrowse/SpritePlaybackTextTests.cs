using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Media.Sprite;
using BethesdaMultitool.Tests.Core.Media.Sprite;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The words of sprite playback, resolved from the English catalog the GUI compiles: the status line names the
///     sequence, the rate and where it comes from, and the placement; every key the code and the toggle use exists.
/// </summary>
public sealed class SpritePlaybackTextTests
{
    private static readonly EnglishResourceCatalog English = new(CultureInfo.InvariantCulture);

    /// <summary>Every key <see cref="SpritePlaybackText.Keys" /> names, one row each.</summary>
    public static TheoryData<string> PlaybackKeys
    {
        get
        {
            var keys = new TheoryData<string>();
            foreach (var key in SpritePlaybackText.Keys)
            {
                keys.Add(key);
            }

            return keys;
        }
    }

    /// <summary>
    ///     Direction 1 of the 12 fps fixture, its second frame (decoded frame 4 of 6, 4 x 2): the line names the
    ///     sequence, the position in it, the file's own rate with the game's 83 ms delay (re-pinned by SPRITE-RATES)
    ///     and the bottom-center rule as ours.
    /// </summary>
    [Fact]
    public void TheStatusLineNamesTheSequenceTheRateAndItsSource()
    {
        var animation = SpriteAnimationFixtures.Decode(12).Animation;
        Assert.NotNull(animation);

        var status = SpritePlaybackText.Status(English, 4, 2, 4, 6, animation, 1, 1);

        Assert.Equal("4 × 2 pixels; frame 4 of 6 (zero-based); playing direction 1 (its frame 1 of 3) at 12 " +
                     "frames per second, the file's own rate, played as the game's 83 ms a frame, looping; frames " +
                     "bottom-centered, their stored offsets not applied (ours)", status);
    }

    /// <summary>
    ///     A stored period's words (re-pinned by SPRITE-RATES, which read both games' clocks): Battlespire's says
    ///     milliseconds on the game's clock, no longer inferred; a TEXTURE record's names its stored number in units
    ///     of the game's clock, about 6.9 frames a second for 142 (no parenthesis: the condition stays in the
    ///     constant's comment, by the coordinator's ruling); a Battlespire image storing 0
    ///     says the game never clock-times it. Near misses: "the game's is not read" for a file that stores a period;
    ///     the TEXTURE period presented as milliseconds; "inferred" kept.
    /// </summary>
    [Fact]
    public void AStoredPeriodIsNamedWithItsBasis()
    {
        Assert.Equal("71 ms a frame, the image's stored frame period (BHDR +0x10), on the game's clock",
            SpritePlaybackText.RateWords(English, SpriteAnimation.BattlespireRate(71)));
        Assert.Equal("142 units a frame of the game's clock, about 6.9 frames a second",
            SpritePlaybackText.RateWords(English, SpriteAnimation.TextureRecordRate(142)));
        Assert.Equal("10 frames per second, our rate: the game never times a stored period of 0 by its clock",
            SpritePlaybackText.RateWords(English, SpriteAnimation.BattlespireRate(0)));
        Assert.Equal("10 frames per second, our rate: the file stores no frame period here",
            SpritePlaybackText.RateWords(English, SpriteAnimation.TextureRecordRate(0)));
    }

    /// <summary>
    ///     The words of the other rates read from the programs: Fallout's default for a stored 0 and its delay, the
    ///     riding view's two BIOS ticks (about 9.1 frames a second), and a weapon's swing. Near misses: "not read" for
    ///     any of them; the delay of a second over the rate (66.7 ms) for 15 frames a second.
    /// </summary>
    [Fact]
    public void TheRatesReadFromTheProgramsSayWhereTheyComeFrom()
    {
        Assert.Equal("10 frames per second, the game's default for a stored 0 (100 ms a frame)",
            SpritePlaybackText.RateWords(English, SpriteAnimation.FalloutRate(0)));
        Assert.Equal("15 frames per second, the file's own rate, played as the game's 66 ms a frame",
            SpritePlaybackText.RateWords(English, SpriteAnimation.FalloutRate(15)));
        Assert.Equal("two BIOS ticks a frame, the game's rate, about 9.1 frames a second",
            SpritePlaybackText.RateWords(English, SpriteAnimation.DaggerfallCfaRate("MRED00I0.CFA")));
        Assert.Equal("10 frames per second, our rate: the game steps these pictures with the weapon's swing",
            SpritePlaybackText.RateWords(English, SpriteAnimation.DaggerfallCifRate("WEAPON04.CIF")));
    }

    /// <summary>
    ///     A stepped frame shown on its sequence's canvas names the stored size, the canvas and the placement (an
    ///     FRM's is ours). HANPWRBD.FRM direction 5's first frame: 53 x 71 on 157 x 119 (the reviewer's measurement).
    ///     Near miss: the stored size alone, as before the fix.
    /// </summary>
    [Fact]
    public void ASteppedPlacedFrameNamesItsCanvas()
    {
        var line = SpritePlaybackText.Stepped(English, 53, 71, 157, 119, 110, 132, SpriteFramePlacement.BottomCenter);

        Assert.Equal("53 \u00d7 71 pixels, shown on its sequence's 157 \u00d7 119 canvas, frames bottom-centered, " +
                     "their stored offsets not applied (ours); frame 110 of 132 (zero-based)", line);
    }

    /// <summary>A Tactics sequence names its animation's index, name and direction.</summary>
    [Fact]
    public void ATacticsSequenceNamesItsAnimationAndDirection()
    {
        var label = SpritePlaybackText.SequenceLabel(English,
            new SpriteSequenceKey(SpriteSequenceKind.Animation, 3, 5, "PA Stand"));

        Assert.Equal("animation 3 (PA Stand), direction 5", label);
    }

    /// <summary>Each key exists in the English catalog, is not blank and uses no em or en dash.</summary>
    /// <param name="key">The resource key.</param>
    [Theory]
    [MemberData(nameof(PlaybackKeys))]
    public void EveryPlaybackKeyExistsInEnglish(string key)
    {
        Assert.True(EnglishResources.All.TryGetValue(key, out var text), key);
        Assert.False(string.IsNullOrWhiteSpace(text), key);
        Assert.DoesNotContain((char)0x2014, text);
        Assert.DoesNotContain((char)0x2013, text);
    }

    /// <summary>
    ///     Every rate source and every placement has its own words, all among the keys. Near miss: two sources sharing
    ///     one sentence, which would present our rate as the file's.
    /// </summary>
    [Fact]
    public void EveryRateSourceAndPlacementHasItsOwnWords()
    {
        var rates = Enum.GetValues<SpriteRateSource>().Select(SpritePlaybackText.RateKey).ToArray();
        var placements = Enum.GetValues<SpriteFramePlacement>().Select(SpritePlaybackText.PlacementKey).ToArray();

        Assert.Equal(rates.Length, rates.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(placements.Length, placements.Distinct(StringComparer.Ordinal).Count());
        Assert.All(rates, key => Assert.Contains(key, SpritePlaybackText.Keys));
        Assert.All(placements, key => Assert.Contains(key, SpritePlaybackText.Keys));
    }
}
