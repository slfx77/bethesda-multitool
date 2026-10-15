using BethesdaMultitool.Core.Formats.RenderWare;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>What the GE draws one world material with (<see cref="OblivionPspWorldMaterialRules" />).</summary>
/// <param name="Index">The material's index in the world's list.</param>
/// <param name="Material">The material.</param>
/// <param name="Texture">The bound raster, or null when the material draws untextured.</param>
/// <param name="Sampler">The sampler of the bound raster's word, or null without a texture.</param>
/// <param name="SamplerDefined">Whether the word's filter byte has a GE filter (false keeps the viewer's filtering).</param>
/// <param name="Used">Whether a triangle with three distinct corners uses it (the model draws a primitive for it).</param>
/// <param name="DrawnUnlit">Whether a triangle of it sits in an unlit sector.</param>
/// <param name="DrawnLit">Whether a triangle of it sits in a lit sector.</param>
/// <param name="PrelitBelowOpaque">Whether a prelit corner of its triangles is below 255 (prelit worlds).</param>
/// <param name="MaterialAlphaApplies">Whether the GE multiplies its alpha in somewhere.</param>
/// <param name="AlphaMode">The portable alpha mode (<see cref="OblivionPspWorldAlpha" />).</param>
internal sealed record OblivionPspWorldMaterialRule(
    int Index,
    RwWorldMaterial Material,
    OblivionPspDecodedTexture? Texture,
    SceneSampler? Sampler,
    bool SamplerDefined,
    bool Used,
    bool DrawnUnlit,
    bool DrawnLit,
    bool PrelitBelowOpaque,
    bool MaterialAlphaApplies,
    SceneAlphaMode AlphaMode);

/// <summary>
///     Resolves every material of a loaded Oblivion PSP zone world to what the GE draws it with: its bound texture and
///     sampler (<see cref="OblivionPspWorldSampler" />), where it is drawn lit or unlit
///     (<see cref="OblivionPspWorldLights" />) and its alpha mode (<see cref="OblivionPspWorldAlpha" />).
/// </summary>
/// <remarks>
///     A material binds its texture only when the world carries texture coordinates (flags 0x84): the immediate path sets
///     up the sampler and raster only then, and drops the coordinate stream otherwise (materials verifier REPORT.md section
///     2 items 1 and 3; every retail world that names a texture has 0x04). A texture that does not resolve leaves the
///     material untextured (<see cref="OblivionPspWorldTextures" />), as the game draws a material it finds no raster for.
/// </remarks>
internal static class OblivionPspWorldMaterialRules
{
    /// <summary>The world flags that carry texture coordinates (textured, textured with two sets).</summary>
    public const uint TexturedFlags = RwWorldFlags.Textured | RwWorldFlags.Textured2;

    /// <summary>Resolves the materials (see the type remarks).</summary>
    /// <param name="geometry">The zone's loaded geometry.</param>
    /// <param name="cancellationToken">Observed per sector.</param>
    /// <returns>One rule per world material, index-aligned.</returns>
    public static IReadOnlyList<OblivionPspWorldMaterialRule> Resolve(OblivionPspWorldGeometry geometry,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        var world = geometry.World;
        var count = world.Materials.Count;
        var unlit = new bool[count];
        var lit = new bool[count];
        var prelitBelow = new bool[count];
        for (var index = 0; index < world.Sectors.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sector = world.Sectors[index];
            var drawnLit = geometry.SectorLighting[index].IsLit;
            var prelit = (world.Flags & RwWorldFlags.Prelit) != 0 ? sector.Prelit : null;
            foreach (var triangle in sector.Triangles)
            {
                if (triangle.IsDegenerate)
                {
                    continue;
                }

                if (drawnLit)
                {
                    lit[triangle.Material] = true;
                }
                else
                {
                    unlit[triangle.Material] = true;
                }

                if (prelit is not null && (prelit[triangle.A * 4 + 3] < byte.MaxValue ||
                                           prelit[triangle.B * 4 + 3] < byte.MaxValue ||
                                           prelit[triangle.C * 4 + 3] < byte.MaxValue))
                {
                    prelitBelow[triangle.Material] = true;
                }
            }
        }

        var textured = (world.Flags & TexturedFlags) != 0;
        var modulate = (world.Flags & RwWorldFlags.ModulateMaterialColor) != 0;
        var rules = new OblivionPspWorldMaterialRule[count];
        for (var index = 0; index < count; index++)
        {
            var material = world.Materials[index];
            var texture = textured && material.Texture is not null ? geometry.Materials[index].Texture : null;
            SceneSampler? sampler = null;
            var defined = true;
            if (texture is not null)
            {
                sampler = OblivionPspWorldSampler.Sampler(texture.FilterAddressing, texture.SampledLevels.Count,
                    out defined);
            }

            // The material alpha enters an unlit draw always and a lit one only when the world modulates.
            var applies = unlit[index] || (lit[index] && modulate);
            var mode = OblivionPspWorldAlpha.Mode(texture?.Alpha ?? OblivionPspTexelAlpha.Opaque, material.Alpha,
                applies, prelitBelow[index]);
            rules[index] = new OblivionPspWorldMaterialRule(index, material, texture, sampler, defined,
                unlit[index] || lit[index], unlit[index], lit[index], prelitBelow[index], applies, mode);
        }

        return rules;
    }
}
