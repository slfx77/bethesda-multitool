// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>One ordered child pose, retaining its source binding and unnormalized sampled components.</summary>
/// <param name="Transforms">Sampled transforms in animation-track order; float slots are outside this transform-only operation.</param>
/// <param name="Binding">Original binding, including its signed sparse track map and normal/additive hint.</param>
/// <param name="Weight">Evaluated child weight before the flags-zero blender clamps it to [0, 1].</param>
/// <param name="BoneWeights">Optional skeleton-indexed mask. An empty mask, or bones beyond its end, have weight one.</param>
internal sealed record Havok2010PoseLayer(
    ImmutableArray<Havok2010SplineTransform> Transforms,
    Havok2010AnimationBinding Binding,
    float Weight,
    ImmutableArray<float> BoneWeights);
