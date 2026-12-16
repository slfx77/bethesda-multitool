// SPDX-License-Identifier: 0BSD
namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Particles;

/// <summary>The streams of a drawn particle system: four vertices and six indices for each quad.</summary>
/// <param name="Positions">The corners.</param>
/// <param name="Normals">The fronts.</param>
/// <param name="TextureCoordinates">The places in the texture.</param>
/// <param name="Tangents">For cards the middle of the quad, for ribbons the direction of the texture.</param>
/// <param name="Bitangents">For cards the corner seen from the middle, for ribbons the direction across.</param>
/// <param name="Colors">The colors.</param>
/// <param name="Triangles">The indices.</param>
internal sealed record ParticleGeometry(
    float[] Positions,
    float[] Normals,
    float[] TextureCoordinates,
    float[] Tangents,
    float[] Bitangents,
    byte[] Colors,
    ushort[] Triangles);
