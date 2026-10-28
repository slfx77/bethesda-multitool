using System.Numerics;

namespace BethesdaMultitool.Core.Media.Audio.Lip;

/// <summary>Portable head arithmetic witnessed in the New Vegas PC 1.4 runtime.</summary>
/// <remarks>
///     Explicit settings are resolved separately; this arithmetic does not admit a game, skeleton or actor.
///     The PC witness traces Scatter 004D5570, GetModifierValuesAsRotation 0064A100, Euler conversion 00A6E1F0
///     and the model-space P*S product at 00C66320. Trigonometric/runtime rounding is not claimed bit-exact.
/// </remarks>
internal static class FnvPcSpeechHeadMotion
{
    /// <summary>Identifies witnessed engine defaults, independently of any selected installation's settings.</summary>
    internal const string ProfileId = "fnv-pc-1.4-witnessed-head-defaults-2.0";

    /// <summary>The first head channel in the full sixteen-phoneme/seventeen-modifier row.</summary>
    internal const int PitchChannel = 30;

    /// <summary>The roll channel in the source row.</summary>
    internal const int RollChannel = 31;

    /// <summary>The yaw channel in the source row.</summary>
    internal const int YawChannel = 32;

    /// <summary>Scales one target before interpolation, without clamping it to the later current-value bounds.</summary>
    /// <exception cref="NotSupportedException">The source or scaled target is not finite.</exception>
    internal static float ScaleTarget(float value) => ScaleTarget(value, PitchChannel, FnvSpeechHeadSettings.Defaults);

    /// <summary>Multiplies the exact witnessed axis before interpolation, retaining signed and unclamped finite targets.</summary>
    internal static float ScaleTarget(float value, int channel, FnvSpeechHeadSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var multiplier = channel switch
        {
            PitchChannel => settings.Pitch,
            RollChannel => settings.Roll,
            YawChannel => settings.Yaw,
            _ => throw new ArgumentOutOfRangeException(nameof(channel))
        };
        var scaled = value * multiplier;
        if (!float.IsFinite(value) || !float.IsFinite(scaled))
        {
            throw new NotSupportedException("The witnessed New Vegas PC head profile requires finite source and scaled head targets.");
        }

        return scaled;
    }

    /// <summary>Converts already interpolated pitch/roll/yaw values into the witnessed speech offset in XYZW storage.</summary>
    /// <param name="currentWeights">A complete current speech row; the original values are borrowed and unchanged.</param>
    /// <returns>The signed Euler offset without normalization or a second settings multiplication.</returns>
    /// <exception cref="ArgumentException">The row is incomplete or a current head value is not finite.</exception>
    internal static Quaternion CreateOffset(ReadOnlySpan<float> currentWeights)
    {
        if (currentWeights.Length < LipSpeechSchedule.ChannelCount)
        {
            throw new ArgumentException("The current weights must hold every LIP track.", nameof(currentWeights));
        }

        var pitch = CurrentAngle(currentWeights[PitchChannel]);
        var roll = CurrentAngle(currentWeights[RollChannel]);
        var yaw = CurrentAngle(currentWeights[YawChannel]);
        var a = -yaw * 0.5f;
        var b = roll * 0.5f;
        var c = -pitch * 0.5f;
        var ca = (float)Math.Cos(a);
        var cb = (float)Math.Cos(b);
        var cc = (float)Math.Cos(c);
        var sa = (float)Math.Sin(a);
        var sb = (float)Math.Sin(b);
        var sc = (float)Math.Sin(c);
        // Preserve the two stored pair products described by the PC witness; return .NET's XYZW layout.
        var cbcc = cb * cc;
        var sbsc = sb * sc;
        return new Quaternion(
            (float)((double)sa * cbcc - (double)ca * sbsc),
            (float)((double)ca * sb * cc + (double)sa * cb * sc),
            (float)((double)ca * cb * sc - (double)sa * sb * cc),
            (float)((double)ca * cbcc + (double)sa * sbsc));
    }

    /// <summary>Applies speech to the current head model-space rotation as the witnessed Hamilton product P*S.</summary>
    /// <param name="posedHead">The current posed head rotation P, never the previously speech-modified result.</param>
    /// <param name="currentWeights">The already interpolated speech row that supplies offset S.</param>
    /// <returns>P*S without normalization; parent/local conversion and descendant updates remain the caller's work.</returns>
    /// <exception cref="ArgumentException">The current row or posed rotation is invalid, or the product is not finite.</exception>
    internal static Quaternion ComposeModelRotation(Quaternion posedHead, ReadOnlySpan<float> currentWeights)
    {
        if (!IsFinite(posedHead))
        {
            throw new ArgumentException("The posed head rotation must be finite.", nameof(posedHead));
        }

        var result = Quaternion.Multiply(posedHead, CreateOffset(currentWeights));
        if (!IsFinite(result))
        {
            throw new ArgumentException("The composed head rotation must remain finite.", nameof(posedHead));
        }

        return result;
    }

    /// <summary>Handles only positive FLT_MAX as neutral before bounding a finite current head angle.</summary>
    private static float CurrentAngle(float value)
    {
        if (!float.IsFinite(value))
        {
            throw new ArgumentException("A current head value must be finite.", nameof(value));
        }

        return value == float.MaxValue ? 0f : Math.Clamp(value, -MathF.PI / 2f, MathF.PI / 2f);
    }

    /// <summary>Tests quaternion storage without changing its length or sign.</summary>
    private static bool IsFinite(Quaternion value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z) && float.IsFinite(value.W);
}
