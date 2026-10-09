using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Xngine;

/// <summary>
///     The materials of an XnGine document (cut-1c plan section 5, slice 7): one per primitive, in primitive order
///     (material i serves primitive i), from the primitive key's texture resolution (<see cref="XnGineModelTextures" />).
/// </summary>
/// <remarks>
///     <para>
///         Every material is opaque, double-sided and lit with the metallic-roughness model at metallic 0 and roughness 1,
///         exactly the material the legacy export writes (cull mode and the lighting row remain open questions, plan section
///         11). What differs is the surface: a resolved image binds its document image through the one sampler with a white
///         base color factor; a solid color (Daggerfall and Redguard sets 000 and 001, Battlespire solid keys, and a
///         Battlespire stem no BSI.BSA entry matches, white) is the base color factor itself, with no image; a key that
///         resolves to nothing, or a <c>.3DC</c> key left untextured (plan decision D3), keeps the white placeholder slice 5
///         wrote.
///     </para>
///     <para>
///         Names follow the legacy export: <c>TEXTURE.aaa#r</c> for Daggerfall and Redguard, and for Battlespire the key's
///         BSI stem (a resolved image, or a stem no entry matches) or <c>color_xxxx</c> (the 15-bit color) of a solid key,
///         else <c>TEXTURE.aaa#r</c>. A stem that a longer entry answers names the material, and the entry names the image
///         (the material <c>strut0</c> binds the image <c>strut01</c>). The primitive keeps its <c>TEXTURE.aaa#r</c> name
///         either way.
///     </para>
/// </remarks>
internal static class XnGineModelMaterials
{
    /// <summary>The materials, one per resolution, in primitive order (see the type remarks).</summary>
    public static IReadOnlyList<SceneMaterial> Build(IReadOnlyList<XnGineTextureResolution> resolutions)
    {
        ArgumentNullException.ThrowIfNull(resolutions);
        var materials = new SceneMaterial[resolutions.Count];
        for (var i = 0; i < materials.Length; i++)
        {
            var resolution = resolutions[i];
            var texture = resolution.ImageIndex is { } image ? new SceneTextureBinding(image, 0) : (SceneTextureBinding?)null;
            materials[i] = new SceneMaterial(resolution.MaterialName, resolution.BaseColor, texture,
                alphaMode: SceneAlphaMode.Opaque, alphaCutoff: 0.5f, doubleSided: true, unlit: false)
            {
                LightingModel = SceneLightingModel.MetallicRoughness,
                MetallicFactor = 0f,
                RoughnessFactor = 1f
            };
        }

        return materials;
    }
}
