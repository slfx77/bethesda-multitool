// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;
using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Validated immutable component spline, or one constant value when degree is zero.</summary>
/// <param name="Degree">Zero for constants; one or three for the supported stored splines.</param>
/// <param name="Knots">Original byte knot values.</param>
/// <param name="Values">Decoded control values, with no quaternion normalization or sign changes.</param>
internal sealed record Havok2010SplineChannel(
    int Degree, ImmutableArray<byte> Knots, ImmutableArray<Vector4> Values);
