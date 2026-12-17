// SPDX-License-Identifier: 0BSD
using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Havok.Cloth;

/// <summary>One transform's share of a skinned vertex.</summary>
/// <param name="Transform">The transform, an index into the skin's bones.</param>
/// <param name="Local">The local position scaled by the influence's weight, with the weight as its fourth lane.</param>
internal readonly record struct HavokClothInfluence(ushort Transform, Vector4 Local);
