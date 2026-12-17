// SPDX-License-Identifier: 0BSD
using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Havok.Cloth;

/// <summary>A bone a triangle carries.</summary>
/// <param name="Bone">The skeleton bone set.</param>
/// <param name="A">The triangle's first corner.</param>
/// <param name="B">Its second corner.</param>
/// <param name="C">Its third corner.</param>
/// <param name="Local">The bone in the triangle's frame.</param>
internal readonly record struct HavokClothBoneFrame(string Bone, ushort A, ushort B, ushort C, Matrix4x4 Local);
