using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;

/// <summary>The emission a material holds at one moment: its color and its emission multiplier.</summary>
internal readonly record struct NifMaterialGlow(Vector3 Color, float Multiplier);

/// <summary>The authored keys of a material's emission color and the clock that plays them.</summary>
internal sealed record NifGlowColorTrack(
    NifKeyInterpolation Interpolation,
    NifVec3Key[] Keys,
    Vector3 ConstantValue,
    NifControllerClock Clock)
{
    internal Vector3 Sample(float clockSeconds)
    {
        return At(Clock.Map(clockSeconds));
    }

    /// <summary>The color where the clock rests (<see cref="NifControllerClock.RestTime" />).</summary>
    internal Vector3 Rest()
    {
        return At(Clock.RestTime);
    }

    private Vector3 At(float time)
    {
        if (Keys.Length == 0)
        {
            return ConstantValue;
        }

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
internal sealed record NifGlowMultiplierTrack(NifMorphScalarCurve Curve, NifControllerClock Clock)
{
    internal float Sample(float clockSeconds) =>
        NifGeometryMorphEvaluator.Sample(Curve, Clock.Map(clockSeconds));

    /// <summary>The multiplier where the clock rests (<see cref="NifControllerClock.RestTime" />).</summary>
    internal float Rest() => NifGeometryMorphEvaluator.Sample(Curve, Clock.RestTime);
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
    /// <summary>What a script plays on this material by the hour of the day; null for every other material.</summary>
    internal NifHourGroups<NifMaterialGlowAnimation>? HourGroups { get; init; }

    /// <summary>
    ///     This emission while its script can be playing <paramref name="playing" />: the group it has settled in, or this
    ///     one when no script drives it. A group that plays once has long ended, so it stands at its last key.
    /// </summary>
    internal NifMaterialGlowAnimation At(IReadOnlyList<string>? playing)
    {
        if (playing is null || HourGroups?.Settled(playing) is not { } settled)
        {
            return this;
        }

        return settled with
        {
            Color = settled.Color is { } color ? color with { Clock = color.Clock.Settled() } : null,
            Multiplier = settled.Multiplier is { } scale ? scale with { Clock = scale.Clock.Settled() } : null
        };
    }

    /// <summary>
    ///     The emission at the renderer's animation clock. With animations off each track holds its clock's rest
    ///     (<see cref="NifControllerClock.RestTime" />): a sign that plays once shows its last key, as it does in the
    ///     game after the first seconds, and not the first key it only starts from.
    /// </summary>
    internal NifMaterialGlow Sample(double clockSeconds, bool animationsEnabled)
    {
        if (!animationsEnabled)
        {
            return new NifMaterialGlow(
                Color is { } resting
                    ? Vector3.Clamp(resting.Rest(), Vector3.Zero, Vector3.One)
                    : MaterialColor,
                Multiplier?.Rest() ?? MaterialMultiplier);
        }

        var time = double.IsFinite(clockSeconds) ? (float)clockSeconds : 0f;
        return new NifMaterialGlow(
            Color is { } color
                ? Vector3.Clamp(color.Sample(time), Vector3.Zero, Vector3.One)
                : MaterialColor,
            Multiplier?.Sample(time) ?? MaterialMultiplier);
    }
}
