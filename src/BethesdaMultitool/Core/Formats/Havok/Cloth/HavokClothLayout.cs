// SPDX-License-Identifier: 0BSD
namespace BethesdaMultitool.Core.Formats.Havok.Cloth;

/// <summary>
///     The cloth classes' signatures and the offsets that differ between two Havok releases. The 2015.1 values
///     (Fallout 76) are the tag files' own type bodies and declaration hashes. The 2014.1 ones (Fallout 4) were read from
///     the fixups of Fallout 4's packfiles: there an operator has no used-buffer and used-transform-set arrays, so its own
///     members start 32 bytes earlier; the object-space deformer keeps four block kinds, not eight; and a simulated cloth
///     keeps its triangles at 88, not 352. A class the release never stores has signature 0.
/// </summary>
/// <param name="ClothData">hclClothData.</param>
/// <param name="ClothState">hclClothState.</param>
/// <param name="Buffer">hclBufferDefinition.</param>
/// <param name="ScratchBuffer">hclScratchBufferDefinition.</param>
/// <param name="SimCloth">hclSimClothData.</param>
/// <param name="ObjectSkin">hclObjectSpaceSkinPNOperator.</param>
/// <param name="BoneSkin">hclBoneSpaceSkinPNOperator.</param>
/// <param name="Copy">hclCopyVerticesOperator.</param>
/// <param name="GatherAll">hclGatherAllVerticesOperator.</param>
/// <param name="GatherSome">hclGatherSomeVerticesOperator.</param>
/// <param name="Deform">hclSimpleMeshBoneDeformOperator.</param>
/// <param name="OperatorBase">Where an operator's own members start.</param>
/// <param name="SimClothTriangles">Where a simulated cloth keeps its triangle indices.</param>
/// <param name="ObjectDeformerKinds">How many block kinds the object-space deformer keeps, most bones first.</param>
internal sealed record HavokClothLayout(
    uint ClothData,
    uint ClothState,
    uint Buffer,
    uint ScratchBuffer,
    uint SimCloth,
    uint ObjectSkin,
    uint BoneSkin,
    uint Copy,
    uint GatherAll,
    uint GatherSome,
    uint Deform,
    int OperatorBase,
    int SimClothTriangles,
    int ObjectDeformerKinds)
{
    /// <summary>Fallout 4's Havok 2014.1 packfiles, signatures from their class-name sections.</summary>
    internal static readonly HavokClothLayout Packfile2014 = new(0xf943cea2, 0x7b02cd1b, 0x7f4a5bfc, 0xa0130a2c,
        0xe6105187, 0x84488b96, 0, 0xe6db074c, 0xda737296, 0x85597cf0, 0x80d9769f, 32, 88, 4);

    /// <summary>Fallout 76's Havok 2015.1 tag files, hashes from their THSH sections.</summary>
    internal static readonly HavokClothLayout Tag2015 = new(0x2a5bddfa, 0x0f1025ac, 0x781b2382, 0xa5c30593,
        0xc9899432, 0xf1cec060, 0x88657f1f, 0x6374df69, 0x71d13cd8, 0, 0x1091de74, 64, 352, 8);
}
