// SPDX-License-Identifier: 0BSD

using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

/// <summary>
///     Plays a KF's NonAccum track (e.g. <c>Bip01 NonAccum</c>) from the node's static value. The viewer holds the
///     accumulation root (<c>Bip01</c>) in place, so the NonAccum keys cannot be played as authored: under the static
///     <c>Bip01</c> they would move and turn the whole body. Dropping them as well (the earlier rule) left the legs'
///     tracks, which are authored to cancel the NonAccum weight shift, moving the feet instead: New Vegas
///     <c>mtidle.kf</c> slid both feet 1.77 units sideways every 4 s while the pelvis stood still (owner, 2026-12-17:
///     "the feet sway, as if the character was strafing in midair"). The game plays NonAccum as an ordinary target
///     (<c>NiControllerSequence::StoreTargets</c>, X360 MemDebug 0x82D80928, accumulates only the root's own track).
///     <para>
///         The rebased track is <c>local(t) = K(t) · K(0)⁻¹ · S</c> (row vectors), K the authored track and S the
///         node's static local: time zero equals the static pose, and the authored motion relative to the first key is
///         kept, so the pelvis sways and the feet stay planted. With M = K(0)⁻¹ · S = scale m, rotation qm,
///         translation tm, every channel maps exactly: rotations become qm after them (slerp and the normalized
///         B-spline sum commute with it), translations p ↦ R(qm)(m·p) + tm (an affine map, exact for linear,
///         Hermite tangents and B-spline sums; tangents take the linear part only) and scales s ↦ s·m.
///     </para>
/// </summary>
internal static class BethesdaViewerNonAccumRebase
{
    private const float UniformScaleTolerance = 1e-4f;

    internal static bool TryRebase(
        BethesdaViewerNodeAnimationTrack track,
        Matrix4x4 staticLocal,
        out BethesdaViewerNodeAnimationTrack rebased)
    {
        rebased = track;
        if (track.HasEulerRotation && track.RotationKeys.Length == 0 && track.BsplineTransform is null)
        {
            return false;
        }

        if (!TryDecomposeUniform(staticLocal, out var staticScale, out var staticRotation, out var staticTranslation))
        {
            return false;
        }

        var (firstScale, firstRotation, firstTranslation) =
            SampleFirst(track, staticScale, staticRotation, staticTranslation);
        var first = Matrix4x4.CreateScale(firstScale) * Matrix4x4.CreateFromQuaternion(firstRotation);
        first.Translation = firstTranslation;
        if (!Matrix4x4.Invert(first, out var firstInverse) ||
            !TryDecomposeUniform(firstInverse * staticLocal, out var scale, out var rotation, out var translation))
        {
            return false;
        }

        Quaternion MapRotation(Quaternion value) =>
            BethesdaViewerTrackSampler.Normalize(Quaternion.Concatenate(value, rotation));

        Vector3 MapPoint(Vector3 value) => Vector3.Transform(value * scale, rotation) + translation;

        Vector3 MapTangent(Vector3 value) => Vector3.Transform(value * scale, rotation);

        if (track.BsplineTransform is { } bspline)
        {
            rebased = track with
            {
                BsplineTransform = bspline with
                {
                    RotationControlPoints = bspline.RotationControlPoints?.Select(MapRotation).ToArray(),
                    TranslationControlPoints = bspline.TranslationControlPoints?.Select(MapPoint).ToArray(),
                    ScaleControlPoints = bspline.ScaleControlPoints?.Select(value => value * scale).ToArray(),
                    DefaultRotation = MapRotation(bspline.DefaultRotation ?? staticRotation),
                    DefaultTranslation = MapPoint(bspline.DefaultTranslation ?? staticTranslation),
                    DefaultScale = (bspline.DefaultScale ?? staticScale) * scale
                }
            };
            return true;
        }

        var rotationKeys = track.RotationKeys.Length > 0
            ? track.RotationKeys.Select(key => key with { Value = MapRotation(key.Value) }).ToArray()
            : [new BethesdaViewerQuaternionKey(0f, MapRotation(staticRotation))];
        var translationKeys = track.TranslationKeys.Length > 0
            ? track.TranslationKeys.Select(key => key with
            {
                Value = MapPoint(key.Value),
                Forward = MapTangent(key.Forward),
                Backward = MapTangent(key.Backward)
            }).ToArray()
            : [new BethesdaViewerVector3Key(0f, MapPoint(staticTranslation))];
        var scaleKeys = track.ScaleKeys.Length > 0
            ? track.ScaleKeys.Select(key => key with { Value = key.Value * scale }).ToArray()
            : [new BethesdaViewerFloatKey(0f, staticScale * scale)];
        rebased = track with
        {
            RotationInterpolation = track.RotationKeys.Length > 0
                ? track.RotationInterpolation
                : BethesdaViewerKeyInterpolation.Constant,
            RotationKeys = rotationKeys,
            TranslationInterpolation = track.TranslationKeys.Length > 0
                ? track.TranslationInterpolation
                : BethesdaViewerKeyInterpolation.Constant,
            TranslationKeys = translationKeys,
            ScaleInterpolation = track.ScaleKeys.Length > 0
                ? track.ScaleInterpolation
                : BethesdaViewerKeyInterpolation.Constant,
            ScaleKeys = scaleKeys,
            EulerXKeys = null,
            EulerYKeys = null,
            EulerZKeys = null
        };
        return true;
    }

    /// <summary>The track at time zero, as the pose evaluator samples it, with the static value for an unkeyed channel.</summary>
    private static (float Scale, Quaternion Rotation, Vector3 Translation) SampleFirst(
        BethesdaViewerNodeAnimationTrack track,
        float staticScale,
        Quaternion staticRotation,
        Vector3 staticTranslation)
    {
        if (track.BsplineTransform is { } bspline)
        {
            var rotation = staticRotation;
            if (bspline.RotationControlPoints is { } rotations)
            {
                rotation = NifOpenUniformCubicBspline.Sample(rotations, bspline.StartTime, bspline.StopTime, 0f);
            }
            else if (bspline.DefaultRotation is { } defaultRotation)
            {
                rotation = BethesdaViewerTrackSampler.Normalize(defaultRotation);
            }

            var translation = bspline.TranslationControlPoints is { } translations
                ? NifOpenUniformCubicBspline.Sample(translations, bspline.StartTime, bspline.StopTime, 0f)
                : bspline.DefaultTranslation ?? staticTranslation;
            var scale = bspline.ScaleControlPoints is { } scales
                ? NifOpenUniformCubicBspline.Sample(scales, bspline.StartTime, bspline.StopTime, 0f)
                : bspline.DefaultScale ?? staticScale;
            return (scale, rotation, translation);
        }

        return (
            track.ScaleKeys.Length > 0
                ? BethesdaViewerTrackSampler.SampleFloat(track.ScaleKeys, 0f, track.ScaleInterpolation)
                : staticScale,
            track.RotationKeys.Length > 0
                ? BethesdaViewerTrackSampler.SampleRotation(track.RotationKeys, 0f, track.RotationInterpolation)
                : staticRotation,
            track.TranslationKeys.Length > 0
                ? BethesdaViewerTrackSampler.SampleTranslation(track.TranslationKeys, 0f, track.TranslationInterpolation)
                : staticTranslation);
    }

    private static bool TryDecomposeUniform(
        Matrix4x4 transform,
        out float scale,
        out Quaternion rotation,
        out Vector3 translation)
    {
        scale = 1f;
        rotation = Quaternion.Identity;
        translation = Vector3.Zero;
        if (!Matrix4x4.Decompose(transform, out var scales, out var decomposedRotation, out translation) ||
            !float.IsFinite(scales.X) || !float.IsFinite(translation.X) || !float.IsFinite(translation.Y) ||
            !float.IsFinite(translation.Z) || scales.X <= 0f ||
            MathF.Abs(scales.Y - scales.X) > UniformScaleTolerance * scales.X ||
            MathF.Abs(scales.Z - scales.X) > UniformScaleTolerance * scales.X)
        {
            return false;
        }

        scale = scales.X;
        rotation = BethesdaViewerTrackSampler.Normalize(decomposedRotation);
        return true;
    }
}
