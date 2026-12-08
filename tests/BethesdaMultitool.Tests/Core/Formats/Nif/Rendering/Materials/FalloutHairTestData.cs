using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Materials;

/// <summary>
///     The synthetic FO3/FNV eyebrow of DESIGN-2 test (h): BsVersion 34, BSShaderPPLightingProperty, ShaderType 1,
///     ShaderFlags 0x82040101 (Specular bit 0, Hair bit 18), ShaderFlags2 0x1, texture slots Eyebrow.dds,
///     Eyebrow_n.dds and Eyebrow_hl.dds, tangents, bitangents and glossiness 38, with
///     <see cref="RenderableSubmesh.FalloutHair" /> resolved the way extraction resolves it.
/// </summary>
internal static class FalloutHairTestData
{
    /// <summary>Retail eyebrow flags: Specular (bit 0), bit 8, Hair (bit 18), bit 25 and bit 31.</summary>
    internal const uint EyebrowShaderFlags = 0x82040101u;

    /// <summary>The same flags with the Hair bit cleared: an ordinary FO3/FNV PP specular shape.</summary>
    internal const uint NonHairShaderFlags = 0x82000101u;

    /// <summary>The eyebrow flags with the Specular bit cleared (SM3002).</summary>
    internal const uint NoSpecularShaderFlags = 0x82040100u;

    internal const uint EyebrowShaderFlags2 = 0x1u;

    internal const string Diffuse = @"textures\characters\hair\Eyebrow.dds";
    internal const string Normal = @"textures\characters\hair\Eyebrow_n.dds";
    internal const string Layer = @"textures\characters\hair\Eyebrow_hl.dds";

    /// <summary>A FO3/FNV NIF header (20.2.0.7, user version 11) with the given BS version.</summary>
    internal static NifInfo Nif(uint bsVersion = 34) => new()
    {
        BinaryVersion = 0x14020007u,
        UserVersion = 11u,
        BsVersion = bsVersion
    };

    /// <summary>The shader block metadata of the eyebrow, with optional flag and slot-2 changes.</summary>
    internal static NifShaderTextureMetadata Metadata(
        uint shaderFlags = EyebrowShaderFlags,
        uint shaderFlags2 = EyebrowShaderFlags2,
        string? layer = Layer,
        string propertyType = "BSShaderPPLightingProperty") => new()
    {
        PropertyType = propertyType,
        ShaderType = 1u,
        ShaderFlags = shaderFlags,
        ShaderFlags2 = shaderFlags2,
        TextureSlots = [Diffuse, Normal, layer]
    };

    /// <summary>
    ///     One triangle of the eyebrow, lit by its normal map, with <see cref="RenderableSubmesh.FalloutHair" /> resolved
    ///     from <see cref="Metadata" /> under <paramref name="bsVersion" />.
    /// </summary>
    /// <param name="shaderFlags">BSShaderFlags of the shape.</param>
    /// <param name="bsVersion">The header's BS version.</param>
    /// <param name="layer">Texture-set slot 2.</param>
    /// <param name="specularColor">NiMaterialProperty specular color; black as on retail hair.</param>
    /// <param name="vertexColors">Authored RGBA bytes per vertex; when set the shape uses vertex colors.</param>
    /// <param name="normal">One vertex normal for all three vertices; +Z by default.</param>
    /// <param name="frontFacingOnSprite">
    ///     Winds the triangle so the CPU sprite's top-down projection sees its front (NifScanlineRasterizer culls a
    ///     positive edge-function denominator).
    /// </param>
    internal static RenderableSubmesh Eyebrow(
        uint shaderFlags = EyebrowShaderFlags,
        uint bsVersion = 34,
        string? layer = Layer,
        (float R, float G, float B)? specularColor = null,
        byte[]? vertexColors = null,
        (float X, float Y, float Z)? normal = null,
        bool frontFacingOnSprite = false)
    {
        var metadata = Metadata(shaderFlags, layer: layer);
        var (nx, ny, nz) = normal ?? (0f, 0f, 1f);
        // Any unit tangent frame around the normal: T = normalize(cross(+Y, N)), B = cross(N, T).
        var tangent = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, new Vector3(nx, ny, nz)));
        var bitangent = Vector3.Cross(new Vector3(nx, ny, nz), tangent);
        return new RenderableSubmesh
        {
            ShapeName = "Eyebrow:0",
            Positions = [0f, 0f, 0f, 16f, 0f, 0f, 0f, 16f, 0f],
            Triangles = frontFacingOnSprite ? new ushort[] { 0, 2, 1 } : new ushort[] { 0, 1, 2 },
            Normals = [nx, ny, nz, nx, ny, nz, nx, ny, nz],
            Tangents =
            [
                tangent.X, tangent.Y, tangent.Z, tangent.X, tangent.Y, tangent.Z,
                tangent.X, tangent.Y, tangent.Z
            ],
            Bitangents =
            [
                bitangent.X, bitangent.Y, bitangent.Z, bitangent.X, bitangent.Y, bitangent.Z,
                bitangent.X, bitangent.Y, bitangent.Z
            ],
            UVs = [0f, 0f, 1f, 0f, 0f, 1f],
            VertexColors = vertexColors,
            UseVertexColors = vertexColors is not null,
            DiffuseTexturePath = Diffuse,
            NormalMapTexturePath = Normal,
            MaterialGlossiness = 38f,
            MaterialAlpha = 1f,
            SpecularColor = specularColor ?? (0f, 0f, 0f),
            ShaderMetadata = metadata,
            FalloutHair = FalloutHairMaterialPolicy.Resolve(Nif(bsVersion), metadata)
        };
    }

    /// <summary>
    ///     The per-draw alpha state ReferenceMeshCache12.BuildAlphaState caches for a decoded FO3/FNV shape (its Starfield
    ///     cutout branch aside): the authored test only for a shape that does not blend or a depth-writing blend, so a
    ///     tested hair-program blend keeps its test and an untested eyebrow keeps the -1 sentinel. The production text is
    ///     pinned by FalloutHairAlphaPolicyTests.DecodedPayload_TakesTheDepthWritingBlendWithItsTest.
    /// </summary>
    internal static Vector4 CachedAlphaState(DecodedSubmesh12 sub)
    {
        var alphaTestEnabled = (sub.AlphaRenderMode != NifAlphaRenderMode.Blend || sub.DepthWritingBlend) && sub.AlphaTest;
        return new Vector4(
            alphaTestEnabled ? sub.AlphaTestThreshold : 0f,
            alphaTestEnabled ? sub.AlphaTestFunction : -1f,
            Math.Clamp(sub.MaterialAlpha, 0f, 8f),
            sub.AlphaRenderMode == NifAlphaRenderMode.Blend ? 1f : 0f);
    }
}
