// SPDX-License-Identifier: 0BSD
namespace BethesdaMultitool.Core.Formats.Havok.Cloth;

/// <summary>
///     A vertex a skin writes. A block of the deformer always holds sixteen entries, so the last may repeat a vertex; each
///     entry writes the whole position, so a repeat writes the same value again.
/// </summary>
/// <param name="Vertex">The vertex of the output buffer.</param>
/// <param name="First">Its first influence.</param>
/// <param name="Count">How many influences follow.</param>
internal readonly record struct HavokClothSkinnedVertex(ushort Vertex, int First, byte Count);
