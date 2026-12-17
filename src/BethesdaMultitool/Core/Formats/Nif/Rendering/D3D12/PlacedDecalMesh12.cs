using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     The box that a placed decal is drawn with: a unit cube about the origin that carries the decal's material. Every
///     reference to the same decal shares it.
/// </summary>
internal static class PlacedDecalMesh12
{
    /// <summary>The name of the box among the cached models.</summary>
    /// <param name="baseFormId">The decal's texture set or, in Starfield, its own record.</param>
    internal static string CacheKey(uint baseFormId)
    {
        return $"placed-decal:{baseFormId:X8}";
    }

    /// <summary>Makes the box of one of Starfield's decals.</summary>
    /// <param name="materialPath">The path of its material.</param>
    /// <param name="material">What the material shows, or null.</param>
    /// <returns>The box; without a submesh when nothing of the material can be seen.</returns>
    internal static DecodedNifMesh12 Build(string materialPath, StarfieldDecalMaterial? material)
    {
        if (material is null)
        {
            return new DecodedNifMesh12([]);
        }

        // The mesh cache finds the color and bump textures through the path of the material.
        var clamps = material.SurfaceUv.AddressMode != StarfieldMaterialTextureAddressMode.Wrap;
        return new DecodedNifMesh12(
        [
            Box(NifTexturePathUtility.Normalize(materialPath), null) with
            {
                StarfieldMaterialColor = material.Color,
                MaterialAlpha = material.Opacity,
                DecalOpacityTexturePath = material.OpacityTexturePath,
                DecalUv = PlacedDecalUv.Of(material),
                ClampTextureU = clamps,
                ClampTextureV = clamps,
                DepthWritingBlend = material.Threshold > 0f, // turns the test on
                AlphaTest = material.Threshold > 0f,
                AlphaTestThreshold = material.Threshold
            }
        ]);
    }

    /// <summary>Makes the box of a texture set's decals.</summary>
    /// <param name="set">The decal's texture set.</param>
    /// <param name="game">The game of the load.</param>
    /// <param name="readMaterial">Reads a material file, or returns null.</param>
    /// <returns>The box; without a submesh when the set names no picture.</returns>
    internal static DecodedNifMesh12 Build(
        TextureSetRecord set, BethesdaGame game, Func<string, BgsmMaterial?> readMaterial)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(readMaterial);
        var path = Fallout4MaterialName.Prepare(set.MaterialPath);
        var material = path is null ? null : readMaterial(path);
        if (Texture(material?.Diffuse ?? set.DiffuseTexture) is not { } diffuse)
        {
            return new DecodedNifMesh12([]);
        }

        var box = Box(diffuse, Texture(material is null ? set.NormalTexture : material.Normal));
        if (game == BethesdaGame.Fallout4)
        {
            box = WithFallout4Light(box, set, material, path);
        }
        else if (game == BethesdaGame.Fallout76)
        {
            box = WithFallout76Light(box, set, material);
        }
        else if (box.HasBump && set.DecalData?.Shininess is > 0f and var shininess)
        {
            box = box with { SpecularColor = Vector3.One, Glossiness = shininess, SpecularEnabled = true };
        }

        return new DecodedNifMesh12([box]);
    }

    private static DecodedSubmesh12 Box(string diffuse, string? normal)
    {
        return new DecodedSubmesh12(
            Vertices(),
            Indices(),
            DiffuseTexturePath: diffuse,
            NormalMapTexturePath: normal,
            HasBump: normal is not null,
            AlphaRenderMode: NifAlphaRenderMode.Blend,
            AlphaBlend: true,
            AlphaTest: false,
            AlphaTestThreshold: 0f,
            AlphaTestFunction: 4,
            SrcBlendMode: 6,
            DstBlendMode: 7,
            MaterialAlpha: 1f,
            DoubleSided: false,
            IsEmissive: false,
            LocalBoundsCenter: Vector3.Zero,
            LocalBoundsRadius: 0.5f * MathF.Sqrt(3f),
            IsBillboard: false);
    }

    private static DecodedSubmesh12 WithFallout4Light(
        DecodedSubmesh12 box, TextureSetRecord set, BgsmMaterial? material, string? path)
    {
        // A set without a material file names its textures itself, in the engine's places, and has its gloss map at full.
        var facts = new Fallout4LightingBlockFacts
        {
            Flags1 = Fallout4MaterialPrecedence.SpecularFlag1,
            Smoothness = 1f,
            SpecularStrength = 1f,
            TextureSet =
                [set.DiffuseTexture, set.NormalTexture, null, null, null, null, null, set.Texture07]
        };
        var light = Fallout4MaterialPrecedence.Resolve(facts, material, path);
        return box with
        {
            Fallout4Lighting = new Vector4(light.Smoothness, light.SpecularScale, light.Backlight, light.Rolloff),
            SpecularEnabled = true,
            SpecularMapTexturePath = light.SpecularScale > 0f ? Texture(light.Slot(7)) : null,
            EnvironmentMapTexturePath = light.EnvironmentContributes ? Texture(light.EnvironmentCubePath) : null,
            EnvironmentMapScale = light.EnvironmentContributes ? light.EnvironmentScale : 0f,
            EnvironmentMapSmoothness = light.EnvironmentContributes ? light.Smoothness : 0f
        };
    }

    private static DecodedSubmesh12 WithFallout76Light(
        DecodedSubmesh12 box, TextureSetRecord set, BgsmMaterial? material)
    {
        var reflectance = Texture(material is null ? set.Texture08 : material.GetTexturePath(8));
        var lighting = Texture(material is null ? set.Texture09 : material.GetTexturePath(9));
        return reflectance is null || lighting is null
            ? box
            : box with { SpecularMapTexturePath = reflectance, LightingMapTexturePath = lighting };
    }

    private static string? Texture(string? path)
    {
        return string.IsNullOrWhiteSpace(path) ? null : NifTexturePathUtility.Normalize(path);
    }

    // The shader finds a decal's axes in the tangent, bitangent and normal, the corner's place across and down in the
    // coordinates and its place into the surface in the red of the color.
    private static GpuMeshUploader.GpuVertex[] Vertices()
    {
        var vertices = new GpuMeshUploader.GpuVertex[8];
        for (var corner = 0; corner < vertices.Length; corner++)
        {
            var place = new Vector3(corner & 1, (corner >> 1) & 1, (corner >> 2) & 1);
            vertices[corner] = new GpuMeshUploader.GpuVertex
            {
                Position = place - new Vector3(0.5f),
                Normal = Vector3.UnitZ,
                TexCoord = new Vector2(place.X, place.Y),
                VertexColor = new Vector4(place.Z, 1f, 1f, 1f),
                Tangent = Vector3.UnitX,
                Bitangent = Vector3.UnitY
            };
        }

        return vertices;
    }

    // Every side goes around against the clock when it is seen from outside.
    private static ushort[] Indices()
    {
        return
        [
            0, 2, 3, 0, 3, 1,
            4, 5, 7, 4, 7, 6,
            0, 1, 5, 0, 5, 4,
            2, 6, 7, 2, 7, 3,
            0, 4, 6, 0, 6, 2,
            1, 3, 7, 1, 7, 5
        ];
    }
}
