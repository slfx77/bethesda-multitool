using System.Numerics;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Lighting;

/// <summary>
///     How lamps with the flags Flicker, Flicker Slow, Pulse and Pulse Slow change, as each game's program does it.
/// </summary>
/// <remarks>
///     <para>Read from <c>TESObjectLIGH::Update</c>, which the games call for every lamp of a loaded cell each frame:</para>
///     <list type="bullet">
///         <item>New Vegas, Xbox 360 of 2010-8-22 with symbols (MemDebug): VA <c>0x8234C708</c>.</item>
///         <item>Fallout 3, Steam: VA <c>0x0072D8C0</c>. Same numbers.</item>
///         <item>Oblivion, Steam: the function around VA <c>0x004B1A77</c>. Half the random step.</item>
///         <item>Skyrim, development build with symbols: VA <c>0x004DF1A0</c>; Special Edition, Steam: RVA <c>0x274BF0</c>.</item>
///         <item>Fallout 4 with symbols: RVA <c>0x3216A0</c>. Same as Skyrim Special Edition.</item>
///     </list>
///     <para>
///         Flicker wins over pulse when a lamp has both. Skyrim Special Edition and Fallout 4 never look at Flicker
///         Slow, so a lamp with that flag alone is steady there. In the older games the movement is the INI setting
///         <c>fFlickerMovement:bLightAttenuation</c>, which ships as 8.
///     </para>
///     <para>Morrowind, Fallout 76 and Starfield have not been read; their lamps stay steady.</para>
/// </remarks>
internal static class LampFlicker
{
    internal const uint FlickerFlag = 0x0000_0008;
    internal const uint FlickerSlowFlag = 0x0000_0040;
    internal const uint PulseFlag = 0x0000_0080;
    internal const uint PulseSlowFlag = 0x0000_0100;

    private static readonly LampFlickerNumbers OlderGames = new(1f, 0.4f, 8f);
    private static readonly LampFlickerNumbers OlderGamesSlow = OlderGames with { Speed = 0.5f };

    private static readonly Rule OblivionRule = new(new Vector3(6f, 6f, 9f), new Vector3(2f, 1.7f, 2.6f), false);
    private static readonly Rule FalloutRule = new(new Vector3(12f, 12f, 18f), new Vector3(2f, 1.7f, 2.6f), false);
    private static readonly Rule SkyrimRule = new(new Vector3(12f, 12f, 18f), Vector3.One, true);

    /// <summary>Whether a lamp with these flags changes at all in this game.</summary>
    internal static bool Changes(BethesdaGame game, uint flags)
    {
        return RuleFor(game) is { } rule && (Flickers(rule, flags) || (flags & (PulseFlag | PulseSlowFlag)) != 0);
    }

    /// <summary>The lamp at one moment.</summary>
    /// <param name="game">The game whose program is followed.</param>
    /// <param name="flags">The flags of the LIGH record.</param>
    /// <param name="numbers">The lamp's own numbers. Only Skyrim and Fallout 4 have them; the older games ignore this.</param>
    /// <param name="fade">
    ///     The lamp's set brightness (the record's FNAM, with the placement's own change if it has one). Only the pulse
    ///     of the older games depends on it.
    /// </param>
    /// <param name="seed">A number of the lamp's own, such as the placement's FormID.</param>
    /// <param name="seconds">The time.</param>
    internal static LampMoment At(BethesdaGame game, uint flags, LampFlickerNumbers numbers, float fade, uint seed,
        double seconds)
    {
        if (RuleFor(game) is not { } rule)
        {
            return LampMoment.Steady;
        }

        if (Flickers(rule, flags))
        {
            var own = numbers;
            if (!rule.NumbersPerLamp)
            {
                own = (flags & FlickerSlowFlag) != 0 ? OlderGamesSlow : OlderGames;
            }
            var phases = new Vector3(
                LampDrift.Phase(0, 1.1f, rule.Spread.X, own.Speed, seed, seconds),
                LampDrift.Phase(1, 1.2f, rule.Spread.Y, own.Speed, seed, seconds),
                LampDrift.Phase(2, 1.3f, rule.Spread.Z, own.Speed, seed, seconds));
            return Flicker(phases, rule.MovementWaves, own.Amount, own.Movement);
        }

        if ((flags & (PulseFlag | PulseSlowFlag)) == 0)
        {
            return LampMoment.Steady;
        }

        return rule.NumbersPerLamp
            ? Pulse(numbers, seconds)
            : new LampMoment(Ramp(MathF.Abs(fade), (flags & PulseSlowFlag) != 0 ? 0.05f : 0.1f, seconds), Vector3.Zero);
    }

    /// <summary>A flickering lamp with its three phases given.</summary>
    /// <param name="phases">The phases in radians.</param>
    /// <param name="movementWaves">What each phase is multiplied with for the movement.</param>
    /// <param name="amount">The share of the brightness that flickers.</param>
    /// <param name="movement">How far the light moves.</param>
    internal static LampMoment Flicker(Vector3 phases, Vector3 movementWaves, float amount, float movement)
    {
        var (first, second, third) = (phases.X + 1.7f, phases.Y + 0.5f, phases.Z + 0.3f);
        var waves = new Vector3(MathF.Sin(first * movementWaves.X), MathF.Sin(second * movementWaves.Y),
            MathF.Sin(third * movementWaves.Z));
        var reach = movement * waves.X * waves.Y * 0.5f;
        if (movement + reach <= 0f)
        {
            reach = 0f;
        }

        var slow = (MathF.Sin(first * 1.1f) + 1f) * (MathF.Sin(second * 1.3f) + 1f) / 12f;
        var wave = Math.Clamp(slow + MathF.Sin(third * 3f) * 0.2f, -1f, 1f);
        return new LampMoment(1f - amount * 0.5f + amount * 0.5f * wave, waves * reach);
    }

    /// <summary>Skyrim's and Fallout 4's pulse: a cosine that takes 2 pi times the editor's period for one round.</summary>
    private static LampMoment Pulse(LampFlickerNumbers numbers, double seconds)
    {
        var (sine, cosine) = MathF.SinCos((float)(Math.Max(seconds, 0d) * numbers.Speed % Math.Tau));
        return new LampMoment(1f - numbers.Amount * 0.5f + numbers.Amount * 0.5f * cosine,
            new Vector3(cosine, sine, sine * cosine) * numbers.Movement);
    }

    /// <summary>
    ///     The older games' pulse: the brightness walks at a fixed speed between the set brightness and a quarter of it,
    ///     and turns around one step before either end.
    /// </summary>
    /// <remarks>
    ///     The game picks the next end by asking whether the last one was above 0.5. So a lamp set to 0.5 or less stays
    ///     at its brightness, and one set above 2 stays at a quarter. All lamps of a cell start together, so they pulse
    ///     together. The first walk after a cell loads, which heads for 1 whatever the lamp is set to, is left out.
    /// </remarks>
    private static float Ramp(float fade, float step, double seconds)
    {
        if (fade <= 0.5f)
        {
            return 1f;
        }

        if (fade > 2f)
        {
            return 0.25f;
        }

        var (low, high) = (fade * 0.25f + step, fade - step);
        var walked = Math.Max(seconds, 0d) * step % (2d * (high - low));
        return (float)(low + Math.Abs(high - low - walked)) / fade;
    }

    private static bool Flickers(Rule rule, uint flags)
    {
        return (flags & (rule.NumbersPerLamp ? FlickerFlag : FlickerFlag | FlickerSlowFlag)) != 0;
    }

    private static Rule? RuleFor(BethesdaGame game)
    {
        return game switch
        {
            BethesdaGame.Oblivion => OblivionRule,
            BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas => FalloutRule,
            BethesdaGame.Skyrim or BethesdaGame.Fallout4 => SkyrimRule,
            _ => null
        };
    }

    /// <summary>What differs between the games.</summary>
    /// <param name="Spread">The largest random step of each phase, in radians a second, on top of 1.1, 1.2 and 1.3.</param>
    /// <param name="MovementWaves">What each phase is multiplied with for the movement.</param>
    /// <param name="NumbersPerLamp">Whether each lamp has its own speed, amount and movement.</param>
    private sealed record Rule(Vector3 Spread, Vector3 MovementWaves, bool NumbersPerLamp);
}
