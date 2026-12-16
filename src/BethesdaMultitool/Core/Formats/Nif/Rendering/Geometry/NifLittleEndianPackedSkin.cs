namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Geometry;

/// <summary>The rows of one skinned packed block, in their stored order: one skin partition after another.</summary>
/// <param name="VertexCount">The rows.</param>
/// <param name="Channels">Positions, normals, UVs, colors and the tangent frame.</param>
/// <param name="Weights">Four weights a row; an unused fourth reads 0.</param>
/// <param name="BoneIndices">The four bones the weights belong to, in the numbers of the row's partition.</param>
internal sealed record NifLittleEndianPackedSkin(
    int VertexCount,
    NifLittleEndianPackedChannels Channels,
    float[] Weights,
    byte[] BoneIndices);
