// SPDX-License-Identifier: 0BSD
namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>The independently encoded translation, quaternion and scale channels of one track.</summary>
/// <param name="Translation">Translation component spline.</param>
/// <param name="Rotation">Quaternion component spline.</param>
/// <param name="Scale">Scale component spline.</param>
internal sealed record Havok2010SplineTransformChannels(
    Havok2010SplineChannel Translation, Havok2010SplineChannel Rotation, Havok2010SplineChannel Scale);
