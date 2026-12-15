using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;

/// <summary>The emission a material holds at one moment: its color and its emission multiplier.</summary>
internal readonly record struct NifMaterialGlow(Vector3 Color, float Multiplier);

/// <summary>
///     The time rule of NiControllerSequence::ComputeScaledTime (0x82D83178) and NiTimeController::ComputeScaledTime
///     (0x82E47950) in the X360 MemDebug 2010-8-22: the cycle folds the scaled time into the window, then the result is
///     limited to the stop time, else to the start time. So a play-once controller holds its stop time, and a window of
///     no length holds one moment instead of letting the time run on.
/// </summary>
internal readonly record struct NifGlowClock(
    float Frequency, float Phase, float StartTime, float StopTime, NifCycleType Cycle)
{
    internal float Map(float timeSeconds)
    {
        var time = timeSeconds * Frequency + Phase;
        var length = StopTime - StartTime;
        // The engine leaves a window with an unset end (plus or minus FLT_MAX) unfolded; the difference then is not
        // finite or not positive.
        if (float.IsFinite(length) && length > 0f)
        {
            if (Cycle == NifCycleType.Loop)
            {
                time = StartTime + PositiveModulo(time - StartTime, length);
            }
            else if (Cycle == NifCycleType.Reverse)
            {
                var offset = PositiveModulo(time - StartTime, length * 2f);
                time = offset <= length ? StartTime + offset : StopTime - (offset - length);
            }
        }

        if (time > StopTime)
        {
            return StopTime;
        }

        return time < StartTime ? StartTime : time;
    }

    private static float PositiveModulo(float value, float modulus)
    {
        var result = value % modulus;
        return result < 0f ? result + modulus : result;
    }
}

/// <summary>The authored keys of a material's emission color and the clock that plays them.</summary>
internal sealed record NifGlowColorTrack(
    NifKeyInterpolation Interpolation,
    NifVec3Key[] Keys,
    Vector3 ConstantValue,
    NifGlowClock Clock)
{
    internal Vector3 Sample(float clockSeconds)
    {
        if (Keys.Length == 0)
        {
            return ConstantValue;
        }

        var time = Clock.Map(clockSeconds);
        if (time <= Keys[0].Time)
        {
            return Keys[0].Value;
        }

        if (time >= Keys[^1].Time)
        {
            return Keys[^1].Value;
        }

        var lower = 0;
        var upper = Keys.Length - 1;
        while (upper - lower > 1)
        {
            var middle = lower + (upper - lower) / 2;
            if (Keys[middle].Time <= time)
            {
                lower = middle;
            }
            else
            {
                upper = middle;
            }
        }

        var earlier = Keys[lower];
        var later = Keys[upper];
        var fraction = (time - earlier.Time) / (later.Time - earlier.Time);
        return Interpolation == NifKeyInterpolation.Quadratic
            ? NifQuadraticVectorCurve.Sample(
                earlier.Value, later.Value, earlier.Backward, later.Forward, fraction)
            : Vector3.Lerp(earlier.Value, later.Value, fraction);
    }
}

/// <summary>The authored keys of a material's emission multiplier and the clock that plays them.</summary>
internal sealed record NifGlowMultiplierTrack(NifMorphScalarCurve Curve, NifGlowClock Clock)
{
    internal float Sample(float clockSeconds) =>
        NifGeometryMorphEvaluator.Sample(Curve, Clock.Map(clockSeconds));
}

/// <summary>
///     A Fallout 3 / New Vegas material whose emission changes over time (signs, consoles, slot machine lights). Either
///     track may be missing; the material's stored value then stays, as the engine leaves the field alone.
///     <para>
///         Read in the X360 MemDebug 2010-8-22: NiMaterialColorController::Update (0x82DB90F8) limits each component to
///         0..1 and writes it over the material's emission color (target 3); BSMaterialEmittanceMultController::Update
///         (0x82AB7158) writes the sampled value over the emission multiplier without a limit. Both replace the stored
///         value, they never multiply it.
///     </para>
/// </summary>
internal sealed record NifMaterialGlowAnimation(
    Vector3 MaterialColor,
    float MaterialMultiplier,
    NifGlowColorTrack? Color,
    NifGlowMultiplierTrack? Multiplier)
{
    /// <summary>The emission at the renderer's animation clock; with animations off, the one at time zero.</summary>
    internal NifMaterialGlow Sample(double clockSeconds, bool animationsEnabled)
    {
        var time = animationsEnabled && double.IsFinite(clockSeconds) ? (float)clockSeconds : 0f;
        return new NifMaterialGlow(
            Color is { } color
                ? Vector3.Clamp(color.Sample(time), Vector3.Zero, Vector3.One)
                : MaterialColor,
            Multiplier?.Sample(time) ?? MaterialMultiplier);
    }
}
