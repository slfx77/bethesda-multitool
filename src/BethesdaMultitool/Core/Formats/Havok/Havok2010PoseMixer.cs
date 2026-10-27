// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;
using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Mixes normal and additive local transforms for the qualified flags-zero Havok 2010 blender path.</summary>
/// <remarks>
/// This is transform arithmetic, not a behavior-graph evaluator. It does not select states, evaluate expressions,
/// sample clip times, blend float slots, mirror or retarget skeletons, or implement subtractive/parametric flags.
/// A mixed pose needs an active normal child; an all-additive generator has a different output contract.
/// Source: the shipped TESV.exe SHA256 311e71737b597ddc02a8d26d83bb5b0b2896c9041a69f580e1b4de875c4bb8bd,
/// named by its adjacent TESV.map SHA256 fed7f0b964ea752fe677f4c413c37c97b5cad21541755c69c701a66423b288b2.
/// getGeneratorWeight (0xDC1120), blendPose (0xDC11D0), addPose (0xDC1A80), and generateInternal (0xDC3C80)
/// establish clamping, normal accumulation/reference fill, then ordered additive composition.
/// Managed normalization preserves that arithmetic boundary, not the native reciprocal-square-root instruction's exact bits.
/// </remarks>
internal static class Havok2010PoseMixer
{
    // The native child-admission comparison uses this exact single-precision value, not float.Epsilon.
    private const float MinimumChildWeight = 1.1920928955078125e-7f;

    /// <summary>Returns a dense bone-local pose without changing input samples, masks or binding maps.</summary>
    /// <param name="referencePose">The authored skeleton reference transforms in bone order.</param>
    /// <param name="children">Children in authored order; normal children accumulate before additive children.</param>
    /// <param name="referencePoseWeightThreshold">Authored minimum normal weight before reference-pose fill.</param>
    /// <param name="cancellationToken">Cancels validation and mixing without publishing a partial pose.</param>
    /// <returns>Mixed transforms, retaining all translation and scale lanes.</returns>
    /// <exception cref="InvalidDataException">An input, binding, or computed transform is malformed or non-finite.</exception>
    /// <exception cref="NotSupportedException">A blend hint or all-additive output is outside this bounded operation.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static ImmutableArray<Havok2010SplineTransform> MixTransforms(
        ImmutableArray<Havok2010ReferenceTransform> referencePose,
        ImmutableArray<Havok2010PoseLayer> children,
        float referencePoseWeightThreshold,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (referencePose.IsDefaultOrEmpty || children.IsDefaultOrEmpty ||
            !float.IsFinite(referencePoseWeightThreshold) || referencePoseWeightThreshold < 0)
        {
            throw new InvalidDataException("A pose mix requires a reference pose, children and a finite nonnegative threshold.");
        }

        var pose = new Havok2010SplineTransform[referencePose.Length];
        var totals = new float[referencePose.Length];
        var present = new bool[referencePose.Length];
        var hasNormalChild = false;
        foreach (var child in children)
        {
            ValidateChild(child, referencePose.Length, cancellationToken);
            hasNormalChild |= child.Binding.BlendHint == 0 && child.Weight > MinimumChildWeight;
        }

        if (!hasNormalChild)
        {
            throw new NotSupportedException("An all-additive or inactive generator requires its own output contract.");
        }

        foreach (var child in children)
        {
            if (child.Binding.BlendHint != 0 || child.Weight <= MinimumChildWeight)
            {
                continue;
            }

            for (var track = 0; track < child.Transforms.Length; track++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var bone = BoneIndex(child, track);
                var weight = EffectiveWeight(child, bone);
                present[bone] = true;
                pose[bone] = Accumulate(pose[bone], child.Transforms[track], weight);
                totals[bone] += weight;
            }
        }

        for (var bone = 0; bone < pose.Length; bone++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var reference = referencePose[bone];
            var referenceTransform = new Havok2010SplineTransform(
                new Vector4(reference.Translation, reference.TranslationW), reference.Rotation,
                new Vector4(reference.Scale, reference.ScaleW));
            ValidateTransform(referenceTransform);
            if (!present[bone])
            {
                // generateInternal 0xDC4F69 copies an absent bone's reference lanes unchanged.
                pose[bone] = referenceTransform;
                continue;
            }

            if (totals[bone] == 0 && referencePoseWeightThreshold == 0)
            {
                pose[bone] = referenceTransform;
                totals[bone] = 1;
            }
            else if (totals[bone] < referencePoseWeightThreshold)
            {
                pose[bone] = Accumulate(pose[bone], referenceTransform, referencePoseWeightThreshold - totals[bone]);
                totals[bone] = referencePoseWeightThreshold;
            }

            var accumulated = pose[bone];
            pose[bone] = new Havok2010SplineTransform(
                accumulated.Translation * (1 / totals[bone]), Normalize(accumulated.Rotation),
                accumulated.Scale * (1 / totals[bone]));
            ValidateTransform(pose[bone]);
        }

        foreach (var child in children)
        {
            if (child.Binding.BlendHint != 1 || child.Weight <= MinimumChildWeight)
            {
                continue;
            }

            for (var track = 0; track < child.Transforms.Length; track++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var bone = BoneIndex(child, track);
                var weight = EffectiveWeight(child, bone);
                pose[bone] = Add(pose[bone], child.Transforms[track], weight);
                ValidateTransform(pose[bone]);
            }
        }

        return ImmutableArray.CreateRange(pose);
    }

    private static int BoneIndex(Havok2010PoseLayer child, int track) =>
        child.Binding.TransformTrackToBoneIndices.IsEmpty ? track : child.Binding.TransformTrackToBoneIndices[track];

    private static float EffectiveWeight(Havok2010PoseLayer child, int bone) =>
        Math.Clamp(child.Weight, 0, 1) * (bone < child.BoneWeights.Length ? child.BoneWeights[bone] : 1);

    private static Havok2010SplineTransform Accumulate(
        Havok2010SplineTransform accumulated, Havok2010SplineTransform sample, float weight)
    {
        var signedWeight = Quaternion.Dot(accumulated.Rotation, sample.Rotation) < 0 ? -weight : weight;
        return new Havok2010SplineTransform(
            accumulated.Translation + sample.Translation * weight,
            accumulated.Rotation + sample.Rotation * signedWeight,
            accumulated.Scale + sample.Scale * weight);
    }

    private static Havok2010SplineTransform Add(
        Havok2010SplineTransform basis, Havok2010SplineTransform delta, float weight)
    {
        var composed = ComposeRaw(basis, delta);
        var signedWeight = Quaternion.Dot(basis.Rotation, composed.Rotation) < 0 ? -weight : weight;
        return new Havok2010SplineTransform(
            basis.Translation * (1 - weight) + composed.Translation * weight,
            Normalize(basis.Rotation * (1 - weight) + composed.Rotation * signedWeight),
            basis.Scale * (1 - weight) + composed.Scale * weight);
    }

    /// <summary>Composes the native raw additive delta before a base transform without interpolation or normalization.</summary>
    /// <param name="basis">The existing bone-local transform.</param>
    /// <param name="delta">The unnormalized sampled offset transform.</param>
    /// <returns>All four translation and scale lanes, with the raw delta-before-base quaternion product.</returns>
    /// <remarks>Callers validate finite inputs and their final outputs. Both addPose and BSOffsetAnimationGenerator use this arithmetic.</remarks>
    internal static Havok2010SplineTransform ComposeRaw(
        Havok2010SplineTransform basis, Havok2010SplineTransform delta)
    {
        // addPose 0xDC1AD9-0xDC1B82 uses the raw delta quaternion and all four translation lanes.
        // There is no pre-normalization and no delta-scale multiplication of the base translation.
        var quaternion = new Vector4(delta.Rotation.X, delta.Rotation.Y, delta.Rotation.Z, delta.Rotation.W);
        var cross = new Vector4(Vector3.Cross(new Vector3(quaternion.X, quaternion.Y, quaternion.Z),
            new Vector3(basis.Translation.X, basis.Translation.Y, basis.Translation.Z)), 0);
        var dot = quaternion.X * basis.Translation.X + quaternion.Y * basis.Translation.Y +
            quaternion.Z * basis.Translation.Z;
        var rotated = (cross * quaternion.W +
            (basis.Translation * (quaternion.W * quaternion.W - 0.5f) + quaternion * dot)) * 2;
        var composedTranslation = rotated + delta.Translation;
        var composedRotation = delta.Rotation * basis.Rotation;
        return new Havok2010SplineTransform(
            composedTranslation, composedRotation, delta.Scale * basis.Scale);
    }

    private static Quaternion Normalize(Quaternion value)
    {
        var lengthSquared = value.LengthSquared();
        if (!float.IsFinite(lengthSquared) || lengthSquared <= 0)
        {
            throw new InvalidDataException("The mixed quaternion cannot be normalized to a finite rotation.");
        }

        var result = value * (1 / MathF.Sqrt(lengthSquared));
        if (!IsFinite(result))
        {
            throw new InvalidDataException("The mixed quaternion normalization overflowed.");
        }

        return result;
    }

    private static void ValidateChild(Havok2010PoseLayer child, int boneCount, CancellationToken cancellationToken)
    {
        if (child is null || child.Binding is null || child.Transforms.IsDefault || child.BoneWeights.IsDefault ||
            child.Binding.TransformTrackToBoneIndices.IsDefault || !float.IsFinite(child.Weight) ||
            child.Transforms.Length > boneCount || child.BoneWeights.Length > boneCount)
        {
            throw new InvalidDataException("The pose child has invalid storage, weight or skeleton bounds.");
        }

        if (child.Binding.BlendHint is not (0 or 1))
        {
            throw new NotSupportedException("Only normal and additive animation bindings are supported by this mixer.");
        }

        var map = child.Binding.TransformTrackToBoneIndices;
        if (!map.IsEmpty && map.Length != child.Transforms.Length)
        {
            throw new InvalidDataException("The transform binding must map every sampled track exactly once.");
        }

        var mapped = new HashSet<int>();
        for (var track = 0; track < child.Transforms.Length; track++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var bone = BoneIndex(child, track);
            if (bone < 0 || bone >= boneCount || !mapped.Add(bone))
            {
                throw new InvalidDataException("The transform binding contains an invalid or duplicate bone index.");
            }

            ValidateTransform(child.Transforms[track]);
        }

        foreach (var weight in child.BoneWeights)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!float.IsFinite(weight) || weight < 0 || weight > 1)
            {
                throw new InvalidDataException("The bone mask must contain finite weights in [0, 1].");
            }
        }
    }

    private static void ValidateTransform(Havok2010SplineTransform transform)
    {
        if (!IsFinite(transform.Translation) || !IsFinite(transform.Scale) || !IsFinite(transform.Rotation))
        {
            throw new InvalidDataException("A pose transform contains non-finite components.");
        }
    }

    private static bool IsFinite(Vector4 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z) && float.IsFinite(value.W);

    private static bool IsFinite(Quaternion value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z) && float.IsFinite(value.W);
}
