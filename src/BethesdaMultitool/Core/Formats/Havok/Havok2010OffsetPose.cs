// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;
using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Prepares the original Skyrim sparse offset operation for an explicitly fresh generator pose.</summary>
/// <remarks>
/// Uses BSOffsetAnimationGenerator::SetupOffset (0xD9B270), SampleOffsetData (0xD9AE70), and
/// BSOffsetAnimationGeneratorUtils::generateInternal (0xDC6170) in the same shipped TESV image identified
/// by <see cref="Havok2010PoseMixer"/>. The qualified authored range is zero to one. This operation is not
/// weighted blending: its variable selects a sample time, and the sampled raw delta directly precedes the child.
/// Each call represents fresh activation. The live generator's previous-fraction and integer-frame caches,
/// graph startup, variables, source selection, modifiers and resumed gameplay history are not modeled here.
/// </remarks>
internal sealed class Havok2010OffsetPose
{
    // Exact native isApproximatelyEqual tolerance, not an export or rendering fidelity allowance.
    private const float IdentityTolerance = 0.0010000000474974513f;
    private readonly Havok2010SplineAnimation animation;
    private readonly Havok2010AnimationBinding binding;
    private readonly Havok2010SplineSampler sampler;
    private readonly float firstSampleTime;

    private Havok2010OffsetPose(Havok2010SplineAnimation animation, Havok2010AnimationBinding binding,
        Havok2010SplineSampler sampler, float firstSampleTime)
    {
        this.animation = animation;
        this.binding = binding;
        this.sampler = sampler;
        this.firstSampleTime = firstSampleTime;
    }

    /// <summary>Decodes one immutable offset source once, retaining its exact animation binding and track order.</summary>
    /// <param name="animation">The original spline storage; no float tracks are admitted by this transform-only profile.</param>
    /// <param name="binding">The additive binding that references this exact animation object.</param>
    /// <param name="cancellationToken">Cancels validation or existing bounded spline decoding.</param>
    /// <returns>A reusable immutable source whose calls each evaluate a fresh offset pose.</returns>
    /// <exception cref="InvalidDataException">Storage, binding identity, maps or sample timing are malformed.</exception>
    /// <exception cref="NotSupportedException">The binding or animation is outside the qualified offset profile.</exception>
    internal static Havok2010OffsetPose Create(Havok2010SplineAnimation animation,
        Havok2010AnimationBinding binding, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(animation);
        ArgumentNullException.ThrowIfNull(binding);
        cancellationToken.ThrowIfCancellationRequested();
        if (binding.Animation != animation.Address || binding.TransformTrackToBoneIndices.IsDefault ||
            binding.FloatTrackToFloatSlotIndices.IsDefault ||
            (!binding.TransformTrackToBoneIndices.IsEmpty &&
             binding.TransformTrackToBoneIndices.Length != animation.TransformTrackCount))
        {
            throw new InvalidDataException("The offset binding must reference this animation and cover its original tracks.");
        }
        if (binding.BlendHint != 1 || animation.FloatTrackCount != 0 || !binding.FloatTrackToFloatSlotIndices.IsEmpty)
        {
            throw new NotSupportedException("The offset operation requires an additive animation without float tracks or bindings.");
        }

        var mapped = new HashSet<short>();
        foreach (var bone in binding.TransformTrackToBoneIndices)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (bone >= 0 && !mapped.Add(bone))
            {
                throw new InvalidDataException("The qualified offset binding cannot alias a destination bone.");
            }
        }

        var sampler = Havok2010SplineSampler.Create(animation, cancellationToken);
        var firstSampleTime = (float)((double)animation.Duration / (animation.FrameCount - 1));
        if (!float.IsFinite(firstSampleTime) || firstSampleTime <= 0)
        {
            throw new InvalidDataException("The offset animation has no finite positive first-frame sample time.");
        }
        cancellationToken.ThrowIfCancellationRequested();
        return new Havok2010OffsetPose(animation, binding, sampler, firstSampleTime);
    }

    /// <summary>Returns a newly activated offset pose without modifying the child, its presence mask or the source.</summary>
    /// <param name="childPose">Bone-local child transforms in skeleton order, including all original fourth lanes.</param>
    /// <param name="childBonePresence">Explicit output presence bits; reference-filled dense storage alone does not imply presence.</param>
    /// <param name="offsetVariable">Finite authored variable value, clamped to the qualified range before selecting sample time.</param>
    /// <param name="rangeStart">The qualified authored range start, exactly zero.</param>
    /// <param name="rangeEnd">The qualified authored range end, exactly one.</param>
    /// <param name="cancellationToken">Cancels validation, sampling or composition without publishing partial output.</param>
    /// <returns>The child pose with only present, mapped, nonidentity offset tracks composed before it.</returns>
    /// <exception cref="InvalidDataException">The child, binding bounds, variable or computed lanes are invalid.</exception>
    /// <exception cref="NotSupportedException">The authored range is outside the qualified zero-to-one profile.</exception>
    internal ImmutableArray<Havok2010SplineTransform> ApplyFresh(
        ImmutableArray<Havok2010SplineTransform> childPose, ImmutableArray<bool> childBonePresence,
        float offsetVariable, float rangeStart, float rangeEnd, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (childPose.IsDefaultOrEmpty || childBonePresence.IsDefault || childBonePresence.Length != childPose.Length ||
            !float.IsFinite(offsetVariable) || !float.IsFinite(rangeStart) || !float.IsFinite(rangeEnd))
        {
            throw new InvalidDataException("An offset pose requires finite values and an explicit presence bit for every child bone.");
        }
        if (rangeStart != 0 || rangeEnd != 1)
        {
            throw new NotSupportedException("Only the original Skyrim zero-to-one offset range is qualified.");
        }
        foreach (var transform in childPose)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ValidateFinite(transform);
        }
        for (var track = 0; track < animation.TransformTrackCount; track++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (BoneIndex(track) >= childPose.Length)
            {
                throw new InvalidDataException("An offset track escapes the child skeleton.");
            }
        }

        var fraction = Math.Clamp(offsetVariable, 0, 1);
        // SetupOffset stores h as Float32, then stores h + (duration - h) * fraction as Float32.
        // Even fraction zero samples the first frame interval, not time zero or an inactive blend.
        var time = (float)(firstSampleTime + ((double)animation.Duration - firstSampleTime) * fraction);
        var sample = sampler.Sample(time, cancellationToken);
        if (sample.Transforms.Length != animation.TransformTrackCount || !sample.Floats.IsEmpty)
        {
            throw new InvalidDataException("The offset sampler did not retain the qualified transform-only track layout.");
        }
        var result = childPose.ToArray();
        for (var track = 0; track < sample.Transforms.Length; track++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var delta = sample.Transforms[track];
            ValidateFinite(delta);
            var bone = BoneIndex(track);
            // generateInternal 0xDC6202 skips every negative signed binding entry, not only -1.
            if (bone < 0 || !childBonePresence[bone] || IsIdentity(delta))
            {
                continue;
            }
            result[bone] = Havok2010PoseMixer.ComposeRaw(result[bone], delta);
            ValidateFinite(result[bone]);
        }
        cancellationToken.ThrowIfCancellationRequested();
        return ImmutableArray.CreateRange(result);
    }

    private int BoneIndex(int track) =>
        binding.TransformTrackToBoneIndices.IsEmpty ? track : binding.TransformTrackToBoneIndices[track];

    private static bool IsIdentity(Havok2010SplineTransform transform)
    {
        var rotation = transform.Rotation.W < 0 ? -transform.Rotation : transform.Rotation;
        return NearZero(transform.Translation.X) && NearZero(transform.Translation.Y) && NearZero(transform.Translation.Z) &&
            NearZero(transform.Scale.X - 1) && NearZero(transform.Scale.Y - 1) && NearZero(transform.Scale.Z - 1) &&
            NearZero(rotation.X) && NearZero(rotation.Y) && NearZero(rotation.Z) && NearZero(rotation.W - 1);
    }

    private static bool NearZero(float value) => MathF.Abs(value) <= IdentityTolerance;

    private static void ValidateFinite(Havok2010SplineTransform transform)
    {
        if (!IsFinite(transform.Translation) || !IsFinite(transform.Scale) ||
            !float.IsFinite(transform.Rotation.X) || !float.IsFinite(transform.Rotation.Y) ||
            !float.IsFinite(transform.Rotation.Z) || !float.IsFinite(transform.Rotation.W))
        {
            throw new InvalidDataException("An offset pose contains non-finite transform components.");
        }
    }

    private static bool IsFinite(Vector4 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z) && float.IsFinite(value.W);
}
