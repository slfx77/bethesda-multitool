using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

/// <summary>Samples the validated local-space keys of a bound viewer track.</summary>
internal static class BethesdaViewerTrackSampler
{
    internal static Quaternion SampleRotation(
        BethesdaViewerQuaternionKey[] keys,
        float time,
        BethesdaViewerKeyInterpolation interpolation)
    {
        var (lower, upper, fraction) = Bracket(keys, time);
        if (lower == upper || interpolation == BethesdaViewerKeyInterpolation.Constant)
        {
            return Normalize(keys[lower].Value);
        }

        // Quadratic and TBC tangents are not retained by the current key model. Preserve the
        // authored enum but use the same labeled slerp approximation as the placed-world sampler.
        return Normalize(Quaternion.Slerp(keys[lower].Value, keys[upper].Value, fraction));
    }

    internal static Quaternion SampleEulerRotation(
        BethesdaViewerNodeAnimationTrack track,
        float time)
    {
        var x = track.EulerXKeys is { Length: > 0 } xKeys
            ? SampleFloat(xKeys, time, track.RotationInterpolation)
            : 0f;
        var y = track.EulerYKeys is { Length: > 0 } yKeys
            ? SampleFloat(yKeys, time, track.RotationInterpolation)
            : 0f;
        var z = track.EulerZKeys is { Length: > 0 } zKeys
            ? SampleFloat(zKeys, time, track.RotationInterpolation)
            : 0f;
        return Normalize(
            Quaternion.CreateFromAxisAngle(Vector3.UnitZ, z) *
            Quaternion.CreateFromAxisAngle(Vector3.UnitY, y) *
            Quaternion.CreateFromAxisAngle(Vector3.UnitX, x));
    }

    internal static Vector3 SampleTranslation(
        BethesdaViewerVector3Key[] keys,
        float time,
        BethesdaViewerKeyInterpolation interpolation)
    {
        var (lower, upper, fraction) = Bracket(keys, time);
        if (lower == upper || interpolation == BethesdaViewerKeyInterpolation.Constant)
        {
            return keys[lower].Value;
        }

        return interpolation == BethesdaViewerKeyInterpolation.Quadratic &&
               keys[lower].HasQuadraticTangents && keys[upper].HasQuadraticTangents
            ? NifQuadraticVectorCurve.Sample(
                keys[lower].Value, keys[upper].Value, keys[lower].Backward, keys[upper].Forward, fraction)
            : Vector3.Lerp(keys[lower].Value, keys[upper].Value, fraction);
    }

    internal static float SampleFloat(
        BethesdaViewerFloatKey[] keys,
        float time,
        BethesdaViewerKeyInterpolation interpolation)
    {
        var (lower, upper, fraction) = Bracket(keys, time);
        return lower == upper || interpolation == BethesdaViewerKeyInterpolation.Constant
            ? keys[lower].Value
            : float.Lerp(keys[lower].Value, keys[upper].Value, fraction);
    }

    private static (int Lower, int Upper, float Fraction) Bracket(
        BethesdaViewerQuaternionKey[] keys,
        float time)
    {
        if (keys.Length == 1 || time <= keys[0].Time)
        {
            return (0, 0, 0f);
        }

        if (time >= keys[^1].Time)
        {
            return (keys.Length - 1, keys.Length - 1, 0f);
        }

        var lower = 0;
        var upper = keys.Length - 1;
        while (upper - lower > 1)
        {
            var middle = (lower + upper) / 2;
            if (keys[middle].Time <= time) lower = middle;
            else upper = middle;
        }

        return Fraction(lower, upper, keys[lower].Time, keys[upper].Time, time);
    }

    private static (int Lower, int Upper, float Fraction) Bracket(
        BethesdaViewerVector3Key[] keys,
        float time)
    {
        if (keys.Length == 1 || time <= keys[0].Time)
        {
            return (0, 0, 0f);
        }

        if (time >= keys[^1].Time)
        {
            return (keys.Length - 1, keys.Length - 1, 0f);
        }

        var lower = 0;
        var upper = keys.Length - 1;
        while (upper - lower > 1)
        {
            var middle = (lower + upper) / 2;
            if (keys[middle].Time <= time) lower = middle;
            else upper = middle;
        }

        return Fraction(lower, upper, keys[lower].Time, keys[upper].Time, time);
    }

    private static (int Lower, int Upper, float Fraction) Bracket(
        BethesdaViewerFloatKey[] keys,
        float time)
    {
        if (keys.Length == 1 || time <= keys[0].Time)
        {
            return (0, 0, 0f);
        }

        if (time >= keys[^1].Time)
        {
            return (keys.Length - 1, keys.Length - 1, 0f);
        }

        var lower = 0;
        var upper = keys.Length - 1;
        while (upper - lower > 1)
        {
            var middle = (lower + upper) / 2;
            if (keys[middle].Time <= time) lower = middle;
            else upper = middle;
        }

        return Fraction(lower, upper, keys[lower].Time, keys[upper].Time, time);
    }

    private static (int Lower, int Upper, float Fraction) Fraction(
        int lower,
        int upper,
        float lowerTime,
        float upperTime,
        float time)
    {
        var span = upperTime - lowerTime;
        return (lower, upper, span <= 0f ? 0f : (time - lowerTime) / span);
    }

    internal static Quaternion Normalize(Quaternion value)
    {
        return value.LengthSquared() > 1e-12f ? Quaternion.Normalize(value) : Quaternion.Identity;
    }
}
