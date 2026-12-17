using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Lighting;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Lighting;

/// <summary>
///     Lamps that flicker and pulse. The expected numbers were worked out apart from this code, from the listing of
///     each game's <c>TESObjectLIGH::Update</c>.
/// </summary>
public sealed class LampFlickerTests
{
    private const uint Seed = 0x00129688;
    private static LampFlickerNumbers None => default;
    private static readonly Vector3 OlderWaves = new(2f, 1.7f, 2.6f);

    [Theory]
    [InlineData(0f, 0f, 0f, 0.88365066f, 0.19623821f, -0.57693233f, -0.54007083f)]
    [InlineData(1f, 2f, 3f, 0.79909993f, -2.13782511f, -2.47595581f, 2.06882738f)]
    [InlineData(6f, 0.25f, 4.5f, 0.89395040f, 0.35156155f, 1.10944564f, -0.10004953f)]
    public void Older_games_turn_three_phases_into_the_brightness_and_place_of_the_listing(float first, float second,
        float third, float brightness, float x, float y, float z)
    {
        var moment = LampFlicker.Flicker(new Vector3(first, second, third), OlderWaves, 0.4f, 8f);

        Assert.Equal(brightness, moment.Brightness, 5);
        Assert.Equal(x, moment.Offset.X, 4);
        Assert.Equal(y, moment.Offset.Y, 4);
        Assert.Equal(z, moment.Offset.Z, 4);
    }

    [Theory]
    [InlineData(0f, 0f, 0f, 0.85456336f, 3.77173313f, 1.82346411f, 1.12399204f)]
    [InlineData(1f, 2f, 3f, 0.74887492f, 0.87450455f, 1.22459348f, -0.32277918f)]
    [InlineData(6f, 0.25f, 4.5f, 0.86743801f, 5.32483362f, 3.67307291f, -5.36792281f)]
    public void Newer_games_use_the_lamps_own_amount_and_movement(float first, float second, float third,
        float brightness, float x, float y, float z)
    {
        var moment = LampFlicker.Flicker(new Vector3(first, second, third), Vector3.One, 0.5f, 16f);

        Assert.Equal(brightness, moment.Brightness, 5);
        Assert.Equal(x, moment.Offset.X, 4);
        Assert.Equal(y, moment.Offset.Y, 4);
        Assert.Equal(z, moment.Offset.Z, 4);
    }

    [Theory]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.Oblivion)]
    public void A_flickering_lamp_stays_below_its_set_brightness_and_near_its_place(BethesdaGame game)
    {
        var all = Frames(game, LampFlicker.FlickerFlag, None, 60);

        Assert.InRange(all.Min(moment => moment.Brightness), 0.76f, 0.785f);
        Assert.InRange(all.Max(moment => moment.Brightness), 0.89f, 0.90667f);
        Assert.InRange(all.Average(moment => moment.Brightness), 0.81f, 0.835f);
        Assert.All(all, moment => Assert.True(moment.Offset.Length() < 4f * MathF.Sqrt(3f)));
        Assert.Contains(all, moment => moment.Offset.Length() > 2f);
    }

    /// <summary>
    ///     How often the brightness turns around in a second. The limits come from a separate simulation that steps the
    ///     listing frame by frame with fresh random numbers, 150 lamps for a minute each.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.FalloutNewVegas, LampFlicker.FlickerFlag, 10.5f, 12.5f)]
    [InlineData(BethesdaGame.FalloutNewVegas, LampFlicker.FlickerFlag | LampFlicker.FlickerSlowFlag, 6f, 8.5f)]
    [InlineData(BethesdaGame.FalloutNewVegas, LampFlicker.FlickerSlowFlag, 6f, 8.5f)]
    [InlineData(BethesdaGame.Oblivion, LampFlicker.FlickerFlag, 6f, 8f)]
    [InlineData(BethesdaGame.Oblivion, LampFlicker.FlickerSlowFlag, 3.5f, 6f)]
    public void Flicker_slow_and_Oblivion_flicker_less_often(BethesdaGame game, uint flags, float least,
        float most)
    {
        var all = Frames(game, flags, None, 60);
        var turns = Enumerable.Range(1, all.Count - 2).Count(at =>
            (all[at].Brightness - all[at - 1].Brightness) * (all[at + 1].Brightness - all[at].Brightness) < 0f);

        Assert.InRange(turns / 60f, least, most);
    }

    [Fact]
    public void The_same_time_gives_the_same_picture_and_two_lamps_differ()
    {
        var first = LampFlicker.At(BethesdaGame.FalloutNewVegas, LampFlicker.FlickerFlag, None, 1f, Seed, 12.34);
        var again = LampFlicker.At(BethesdaGame.FalloutNewVegas, LampFlicker.FlickerFlag, None, 1f, Seed, 12.34);
        var other = LampFlicker.At(BethesdaGame.FalloutNewVegas, LampFlicker.FlickerFlag, None, 1f, Seed + 1, 12.34);

        Assert.Equal(first, again);
        Assert.NotEqual(first, other);
    }

    [Theory]
    [InlineData(0.0, 0.9f)]
    [InlineData(2.75, 0.625f)]
    [InlineData(5.5, 0.35f)]
    [InlineData(11.0, 0.9f)]
    [InlineData(16.5, 0.35f)]
    public void A_pulse_of_the_older_games_walks_a_tenth_a_second_between_its_ends(double seconds, float expected)
    {
        var moment = LampFlicker.At(BethesdaGame.Fallout3, LampFlicker.PulseFlag, None, 1f, Seed, seconds);

        Assert.Equal(expected, moment.Brightness, 4);
        Assert.Equal(Vector3.Zero, moment.Offset);
    }

    [Theory]
    [InlineData(0.0, 0.95f)]
    [InlineData(13.0, 0.3f)]
    [InlineData(26.0, 0.95f)]
    public void Pulse_slow_walks_half_as_fast_and_turns_closer_to_its_ends(double seconds, float expected)
    {
        var moment = LampFlicker.At(BethesdaGame.Oblivion, LampFlicker.PulseSlowFlag, None, 1f, Seed, seconds);

        Assert.Equal(expected, moment.Brightness, 4);
    }

    [Theory]
    [InlineData(0.5f, 1f)]
    [InlineData(0.2f, 1f)]
    [InlineData(2.5f, 0.25f)]
    public void A_dim_or_very_bright_lamp_does_not_pulse_in_the_older_games(float fade, float expected)
    {
        foreach (var seconds in new[] { 0.0, 3.0, 8.0 })
        {
            Assert.Equal(expected,
                LampFlicker.At(BethesdaGame.FalloutNewVegas, LampFlicker.PulseFlag, None, fade, Seed, seconds).Brightness);
        }
    }

    [Fact]
    public void A_pulse_of_the_newer_games_is_a_cosine_that_also_moves_the_light()
    {
        var numbers = new LampFlickerNumbers(0.25f, 0.6f, 32f);
        var start = LampFlicker.At(BethesdaGame.Skyrim, LampFlicker.PulseFlag, numbers, 1f, Seed, 0);
        var quarter = LampFlicker.At(BethesdaGame.Skyrim, LampFlicker.PulseFlag, numbers, 1f, Seed, Math.PI * 2);
        var half = LampFlicker.At(BethesdaGame.Fallout4, LampFlicker.PulseSlowFlag, numbers, 1f, Seed, Math.PI * 4);

        Assert.Equal(1f, start.Brightness, 5);
        Assert.Equal(new Vector3(32f, 0f, 0f), start.Offset);
        Assert.Equal(0.7f, quarter.Brightness, 5);
        Assert.Equal(32f, quarter.Offset.Y, 3);
        Assert.Equal(0.4f, half.Brightness, 5);
        Assert.Equal(-32f, half.Offset.X, 3);
    }

    [Theory]
    [InlineData(BethesdaGame.FalloutNewVegas, 0u, false)]
    [InlineData(BethesdaGame.FalloutNewVegas, 0x227u, false)]
    [InlineData(BethesdaGame.FalloutNewVegas, 0x40u, true)]
    [InlineData(BethesdaGame.Skyrim, 0x40u, false)]
    [InlineData(BethesdaGame.Fallout4, 0x40u, false)]
    [InlineData(BethesdaGame.Skyrim, 0x8u, true)]
    [InlineData(BethesdaGame.Skyrim, 0x100u, true)]
    [InlineData(BethesdaGame.Morrowind, 0x8u, false)]
    [InlineData(BethesdaGame.Starfield, 0x8u, false)]
    public void Only_lamps_the_game_changes_are_changed(BethesdaGame game, uint flags, bool changes)
    {
        var numbers = new LampFlickerNumbers(1f, 0.5f, 16f);

        Assert.Equal(changes, LampFlicker.Changes(game, flags));
        Assert.Equal(changes, LampFlicker.At(game, flags, numbers, 1f, Seed, 4.2) != LampMoment.Steady);
    }

    private static List<LampMoment> Frames(BethesdaGame game, uint flags, LampFlickerNumbers numbers, int seconds)
    {
        return Enumerable.Range(0, seconds * 60)
            .Select(frame => LampFlicker.At(game, flags, numbers, 1f, Seed, frame / 60.0)).ToList();
    }
}
