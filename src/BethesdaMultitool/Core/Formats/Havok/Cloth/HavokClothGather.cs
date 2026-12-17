// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Havok.Cloth;

/// <summary>
///     Copies vertices from one buffer into another: a range (hclCopyVerticesOperator), every vertex that has a source
///     (hclGatherAllVerticesOperator) or listed pairs (hclGatherSomeVerticesOperator).
/// </summary>
/// <param name="Name">The operator's name.</param>
/// <param name="InputBuffer">The buffer read.</param>
/// <param name="OutputBuffer">The buffer written.</param>
/// <param name="Pairs">Each vertex copied and where it goes.</param>
internal sealed record HavokClothGather(
    string? Name,
    int InputBuffer,
    int OutputBuffer,
    ImmutableArray<HavokClothVertexPair> Pairs) : HavokClothOperator(Name);
