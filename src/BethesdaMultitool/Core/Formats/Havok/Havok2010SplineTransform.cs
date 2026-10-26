// SPDX-License-Identifier: 0BSD
using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>A sampled local transform before binding, quaternion normalization or scale reduction.</summary>
/// <param name="Translation">All four translation lanes.</param>
/// <param name="Rotation">Unnormalized sampled quaternion components.</param>
/// <param name="Scale">All four scale lanes, including independent XYZ components.</param>
internal readonly record struct Havok2010SplineTransform(Vector4 Translation, Quaternion Rotation, Vector4 Scale);
