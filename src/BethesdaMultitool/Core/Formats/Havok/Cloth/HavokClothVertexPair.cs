// SPDX-License-Identifier: 0BSD
namespace BethesdaMultitool.Core.Formats.Havok.Cloth;

/// <summary>A vertex copied between buffers.</summary>
/// <param name="Input">The vertex read.</param>
/// <param name="Output">The vertex written.</param>
internal readonly record struct HavokClothVertexPair(ushort Input, ushort Output);
