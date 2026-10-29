namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;

/// <summary>
///     The clock, key sampler and frame index of an NiFlipController as Oblivion.exe 1.2.0416 runs them (design OB-FIRE2
///     rules R7 to R9; docs/formats/oblivion-flame-attachment-20261028.md). Every step is float32 as the game's code
///     stores it.
///     <list type="bullet">
///         <item>
///             C1 (verifier CONFIRMED, Read and Emulated: unicorn over 0x007155A0 + 0x006BB270 equals this model on
///             480 / 480 samples): NiTimeController::ComputeScaledTime takes weighted = f32(frequency x delta +
///             weighted) and scaled = f32(weighted + phase); LOOP folds fmod(scaled - lo, span) + lo (+ span below lo),
///             REVERSE folds fmod(scaled, 2 span) WITHOUT subtracting lo (+ 2 span if negative, mirrored above span,
///             + lo), CLAMP keeps scaled; the result is clamped to [lo, hi], then flags bit 4 mirrors it.
///             DontDoUpdate 0x006C36B0 skips an inactive controller (flags bit 3 clear).
///         </item>
///         <item>
///             C2 (CONFIRMED): 0x006BB270 finds the first key whose time is not below the scaled time, p = (t - t_prev)
///             / (t_i - t_prev); STEP (0x006C23C0, <c>fld1; fcomp p</c>) takes the next key's value when p &gt;= 1,
///             LINEAR (0x006BF070) lerps. Gamebryo's STEP is nif.xml CONST_KEY, BMT's
///             <see cref="NifKeyInterpolation.Constant" /> (5).
///         </item>
///         <item>
///             C3 (verifier's emulated form, stated approximation A-4): NiFlipController::Update 0x006D1960 adds the
///             double 0.009999999776482582 (qword 0x00A3B150), forces x87 rounding to chop (0x006D19E1..0x006D19F3,
///             Ghidra prints ROUND), stores a 64-bit integer and clamps its low 32 bits UNSIGNED to Num Sources - 1.
///         </item>
///     </list>
///     <para>
///         Stated approximations: BMT evaluates the scaled time fresh from the viewer clock (weighted = f32(freq x t),
///         the game's first-update value) where the game accumulates f32(freq x delta + weighted) per update (equal on
///         the 480 emulated samples; a long session's float32 accumulation may differ by a frame); APP_INIT (flags bit
///         0) also counts from the viewer clock's zero, where the game counts from the controller's first update (no
///         retail flame flip sets it); past the last key BMT returns the last key's value where the game reads one key
///         past the array (unreachable on retail: the scaled time never exceeds the stop time, the last key's time);
///         the index sum is a double where the game keeps it in x87 extended precision (Open O-6).
///     </para>
/// </summary>
/// <param name="Flags">The stored NiTimeController flags.</param>
/// <param name="Frequency">The stored frequency.</param>
/// <param name="Phase">The stored phase.</param>
/// <param name="StartTime">The stored start time (lo).</param>
/// <param name="StopTime">The stored stop time (hi).</param>
/// <param name="KeyType">The NiFloatData key type (Constant = STEP, Linear).</param>
/// <param name="Keys">The NiFloatData keys in stored order; empty when the interpolator has no data.</param>
/// <param name="ConstantValue">The NiFloatInterpolator's stored value, used only when <paramref name="Keys" /> is empty.</param>
/// <param name="SourceCount">Num Sources, the frame count.</param>
internal sealed record NifFlipControllerPlayback(
    ushort Flags,
    float Frequency,
    float Phase,
    float StartTime,
    float StopTime,
    NifKeyInterpolation KeyType,
    NifFloatKey[] Keys,
    float? ConstantValue,
    int SourceCount)
{
    /// <summary>The double NiFlipController::Update adds before truncating (qword 0x00A3B150).</summary>
    public const double IndexBias = 0.009999999776482582;

    /// <summary>NiTimeController ACTIVE, flags bit 3.</summary>
    public bool IsActive => (Flags & 0x8) != 0;

    /// <summary>NiTimeController MANAGER_CONTROLLED, flags bit 5 (driven by an NiControllerSequence).</summary>
    public bool IsManagerControlled => (Flags & 0x20) != 0;

    /// <summary>
    ///     True when BMT plays the flip on its own clock: active, not manager-controlled, at least one source, and STEP
    ///     or LINEAR keys in ascending finite time (or no keys and a finite stored value).
    /// </summary>
    public bool IsPlayable =>
        IsActive && !IsManagerControlled && SourceCount > 0 &&
        (Keys.Length == 0
            ? ConstantValue is { } value && float.IsFinite(value)
            : KeyType is NifKeyInterpolation.Constant or NifKeyInterpolation.Linear && KeysAscending(Keys));

    /// <summary>R7: the scaled time at <paramref name="clockSeconds" />.</summary>
    /// <param name="clockSeconds">The viewer's animation clock (0 when animations are off).</param>
    /// <param name="phaseOverride">An attachment's phase (R6) in place of the stored phase, or null.</param>
    /// <returns>The scaled time, in [StartTime, StopTime] when they are ordered.</returns>
    public float ScaledTime(double clockSeconds, float? phaseOverride)
    {
        // Update takes a float argument: the time reaches the controller as float32.
        var time = (float)clockSeconds;
        if (!float.IsFinite(time))
        {
            time = 0f;
        }

        var weighted = (float)(Frequency * time);
        var scaled = (float)(weighted + (phaseOverride ?? Phase));
        var lo = StartTime;
        var hi = StopTime;
        float x;
        switch ((Flags >> 1) & 0x3)
        {
            case 0:
            {
                var span = (float)(hi - lo);
                if (span == 0f)
                {
                    x = lo;
                    break;
                }

                x = (float)((double)(float)(scaled - lo) % span);
                x = (float)(x + lo);
                if (lo > x)
                {
                    x = (float)(x + span);
                }

                break;
            }
            case 1:
            {
                var span = (float)(hi - lo);
                var twoSpan = (float)(span + span);
                x = (float)((double)scaled % twoSpan);
                if (x < 0f)
                {
                    x = (float)(x + twoSpan);
                }

                if (span < x)
                {
                    x = (float)(twoSpan - x);
                }

                x = (float)(x + lo);
                break;
            }
            default:
                x = scaled;
                break;
        }

        if (hi < x)
        {
            x = hi;
        }
        else if (!(lo <= x))
        {
            x = lo;
        }

        if ((Flags & 0x10) != 0)
        {
            x = (float)(hi - (float)(x - lo));
        }

        return x;
    }

    /// <summary>R8: the interpolated value at <paramref name="scaledTime" />.</summary>
    /// <param name="scaledTime">A time from <see cref="ScaledTime" />.</param>
    /// <returns>The sampled value.</returns>
    public float Value(float scaledTime)
    {
        if (Keys.Length == 0)
        {
            return ConstantValue ?? 0f;
        }

        if (Keys.Length == 1 || scaledTime == -float.MaxValue || scaledTime <= Keys[0].Time)
        {
            return Keys[0].Value;
        }

        var previous = 0;
        var next = 1;
        while (next < Keys.Length && Keys[next].Time < scaledTime)
        {
            previous = next;
            next++;
        }

        if (next >= Keys.Length)
        {
            return Keys[^1].Value;
        }

        var t0 = Keys[previous].Time;
        var t1 = Keys[next].Time;
        var p = t1 != t0
            ? (float)(((double)scaledTime - t0) / ((double)t1 - t0))
            : float.PositiveInfinity;
        var v0 = Keys[previous].Value;
        var v1 = Keys[next].Value;
        if (KeyType == NifKeyInterpolation.Linear)
        {
            return float.IsFinite(p) ? (float)(v0 + (float)(p * (float)(v1 - v0))) : v1;
        }

        return p >= 1f ? v1 : v0;
    }

    /// <summary>R9: the frame index NiFlipController::Update binds for <paramref name="value" />.</summary>
    /// <param name="value">A value from <see cref="Value" />.</param>
    /// <param name="sourceCount">Num Sources, at least 1.</param>
    /// <returns>trunc(value + 0.01) with its low 32 bits clamped unsigned to <paramref name="sourceCount" /> - 1.</returns>
    public static int Index(float value, int sourceCount)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sourceCount, 1);
        var sum = value + IndexBias;
        // fistp stores the integer indefinite 0x8000000000000000 for NaN, infinity and out-of-range values; its low
        // 32 bits are 0.
        var truncated = sum is >= -9223372036854775808.0 and < 9223372036854775808.0
            ? (long)Math.Truncate(sum)
            : long.MinValue;
        var low = unchecked((uint)truncated);
        return low < (uint)sourceCount ? (int)low : sourceCount - 1;
    }

    /// <summary>The frame shown at <paramref name="clockSeconds" />: R7, R8 and R9 in order.</summary>
    /// <param name="clockSeconds">The viewer's animation clock.</param>
    /// <param name="phaseOverride">An attachment's phase, or null for the stored phase.</param>
    /// <returns>A frame index in [0, SourceCount - 1].</returns>
    public int FrameIndex(double clockSeconds, float? phaseOverride)
    {
        return Index(Value(ScaledTime(clockSeconds, phaseOverride)), SourceCount);
    }

    /// <summary>
    ///     R6 (owner call 7.1, the design's recommendation): the phase of an attached flame's controllers. Read (verifier
    ///     F4): Load3D gives every controller on the clone, its NiTexturingProperty and its descendants one phase
    ///     (rand() % 1000) / 100.0 (0x004E2828..0x004E2845; srand(time) once, 0x0047DF80), which cannot be reproduced.
    ///     BMT takes k = SplitMix64(FormID &lt;&lt; 32 | ordinal) mod 1000, a deterministic stand-in in the game's
    ///     value set {0.00, 0.01, ..., 9.99}.
    /// </summary>
    /// <param name="referenceFormId">The placed reference's FormID.</param>
    /// <param name="ordinal">The attachment's ordinal in the walk's visiting order.</param>
    /// <returns>float32(k / 100.0).</returns>
    public static float AttachmentPhase(uint referenceFormId, int ordinal)
    {
        var z = unchecked((((ulong)referenceFormId << 32) | (uint)ordinal) + 0x9E3779B97F4A7C15UL);
        z = unchecked((z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL);
        z = unchecked((z ^ (z >> 27)) * 0x94D049BB133111EBUL);
        z ^= z >> 31;
        var k = (int)(z % 1000UL);
        return (float)(k / 100.0);
    }

    /// <summary>Admits finite key times and values in nondecreasing stored-time order.</summary>
    /// <param name="keys">The controller's stored key array.</param>
    /// <returns>True for an empty array or finite ordered keys; equal adjacent times are permitted.</returns>
    private static bool KeysAscending(NifFloatKey[] keys)
    {
        var prior = float.NegativeInfinity;
        foreach (var key in keys)
        {
            if (!float.IsFinite(key.Time) || !float.IsFinite(key.Value) || key.Time < prior)
            {
                return false;
            }

            prior = key.Time;
        }

        return true;
    }
}
