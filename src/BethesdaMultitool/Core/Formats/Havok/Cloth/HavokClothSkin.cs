// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;
using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Havok.Cloth;

/// <summary>
///     Skins a buffer's vertices to the body (hclObjectSpaceSkinPNOperator, hclBoneSpaceSkinPNOperator). Each vertex is
///     the sum, over its influences, of the influence's local position carried by its transform: a bone's pose, after the
///     bone's bone-from-skin-mesh transform when the cloth skins in object space.
/// </summary>
/// <param name="Name">The operator's name.</param>
/// <param name="OutputBuffer">The buffer written.</param>
/// <param name="Bones">The skeleton bone of each transform.</param>
/// <param name="BoneFromSkin">Each transform's bone-from-skin-mesh transform; empty when the cloth skins in bone space.</param>
/// <param name="Vertices">The vertices written, each with its run of influences.</param>
/// <param name="Influences">The influences of every vertex, in runs.</param>
internal sealed record HavokClothSkin(
    string? Name,
    int OutputBuffer,
    ImmutableArray<string> Bones,
    ImmutableArray<Matrix4x4> BoneFromSkin,
    ImmutableArray<HavokClothSkinnedVertex> Vertices,
    ImmutableArray<HavokClothInfluence> Influences) : HavokClothOperator(Name);
