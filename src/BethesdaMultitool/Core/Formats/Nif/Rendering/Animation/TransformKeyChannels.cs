// SPDX-License-Identifier: 0BSD
using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;

/// <summary>
///     One key of each channel of an NiTransformData block; a channel without keys is null, and the interpolator's fixed
///     value stands for it.
/// </summary>
internal readonly record struct TransformKeyChannels(Quaternion? Rotation, Vector3? Translation, float? Scale);
