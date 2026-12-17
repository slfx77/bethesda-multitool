// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Havok.Cloth;

/// <summary>
///     Sets bones from triangles of a buffer (hclSimpleMeshBoneDeformOperator). A triangle's frame has as axes its first
///     two corners, each less the centroid, and their cross product, and the centroid as origin; each bone is its local
///     transform carried by that frame.
/// </summary>
/// <param name="Name">The operator's name.</param>
/// <param name="InputBuffer">The buffer whose triangles carry the bones.</param>
/// <param name="Bones">Each bone and its triangle.</param>
internal sealed record HavokClothBoneDeform(
    string? Name,
    int InputBuffer,
    ImmutableArray<HavokClothBoneFrame> Bones) : HavokClothOperator(Name);
