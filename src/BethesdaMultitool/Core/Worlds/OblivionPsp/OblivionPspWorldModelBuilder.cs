using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using BethesdaMultitool.Core.Formats.RenderWare;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     Builds the <c>ModelDocument</c> a zone's scene draws: the render world's triangles in stored coordinates, one
///     primitive per material, with the material's texture, color and vertex colors as the census reads them.
/// </summary>
/// <remarks>
///     <para>
///         <b>Geometry.</b> Every atomic sector's triangle list (a, b, c, material), the BINMESH strips having been checked
///         against it when the world was read; the 39 retail list triangles with a repeated corner are left out (they cover
///         nothing). Positions, winding (counter-clockwise front) and texture coordinates (set 0; v = 0 the raster's top row)
///         as stored: no mirror, no axis swap (<see cref="OblivionPspWorldFrame" />). One node at the identity, one mesh, one
///         primitive per material that has a triangle, vertices split per sector as the world stores them.
///     </para>
///     <para>
///         <b>Color.</b> A prelit world (flag 0x08) carries each vertex's prelit RGBA as its vertex color (sRGB bytes
///         converted to linear) and is drawn unlit: the census's textured worlds are all prelit, so they show their baked
///         light without runtime lights. A world without prelight is lit by the viewer's light when it has the light flag
///         (0x20), with its stored normals (divided by 127, normalized) when it has them (flag 0x10) and flat normals
///         otherwise; without the light flag it is unlit. When the world modulates by material color (0x40) a material's
///         color multiplies its texture and vertex colors, so a greybox world (no textured material) is drawn in its
///         material colors.
///     </para>
///     <para>
///         <b>Textures</b> come from <see cref="OblivionPspWorldTextures" />: exact name in the zone's own dictionaries, the
///         base level unswizzled by <see cref="RwPspTexture" />. A texture that is missing, ambiguous or undecodable leaves
///         its material untextured in its own color, and the document carries one
///         <see cref="TextureUnresolvedCode" /> diagnostic per problem.
///     </para>
///     <para>
///         <b>Stated assumptions</b> (the census's open question P2; nothing of the engine's draw state has been read):
///         single-sided (back faces culled; inferred from the back-to-back sign panels the authors built), a texture with any
///         texel alpha below 255 is a cutout at 0.5 (<see cref="AlphaCutoff" />; 165 retail world rasters are binary and 54
///         carry intermediate alpha, the soft edges of foliage), vertex alpha is ignored for the alpha mode, the sampler's
///         filter and addressing follow the public RenderWare reading of the material's texture word, and only the base
///         level is sampled.
///     </para>
/// </remarks>
internal static class OblivionPspWorldModelBuilder
{
    /// <summary>The document's source format.</summary>
    public const string FormatId = "bmt.oblivionpsp.world";

    /// <summary>The code of a texture the material names but the zone cannot draw.</summary>
    public const string TextureUnresolvedCode = "bmt.oblivionpsp.world.texture-unresolved";

    /// <summary>The alpha cutoff of a texture with transparent texels (Assumed).</summary>
    public const float AlphaCutoff = 0.5f;

    /// <summary>The name of the one node.</summary>
    public const string NodeName = "world";

    /// <summary>Builds the document.</summary>
    /// <param name="geometry">The zone's loaded geometry.</param>
    /// <param name="sourceIdentity">The document's source identity (the pack path and entry).</param>
    /// <param name="cancellationToken">Observed per sector and per texture.</param>
    /// <returns>The document.</returns>
    public static ModelDocument Build(OblivionPspWorldGeometry geometry, string sourceIdentity,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceIdentity);
        var world = geometry.World;
        var images = new List<SceneImage>();
        var imageIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        var samplers = new List<SceneSampler>();
        var materials = new List<SceneMaterial>(world.Materials.Count);
        var unlit = IsUnlit(world.Flags);
        var modulate = (world.Flags & RwWorldFlags.ModulateMaterialColor) != 0;
        for (var index = 0; index < world.Materials.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var material = world.Materials[index];
            var texture = geometry.Materials[index].Texture;
            SceneTextureBinding? binding = null;
            if (texture is not null && material.Texture is { } reference)
            {
                if (!imageIndex.TryGetValue(texture.Name, out var image))
                {
                    image = images.Count;
                    images.Add(new SceneImage(texture.Name,
                        PngWriter.EncodeRgba(texture.Rgba, texture.Width, texture.Height)));
                    imageIndex.Add(texture.Name, image);
                }

                binding = new SceneTextureBinding(image, SamplerIndex(samplers, Sampler(reference)));
            }

            var name = material.Texture?.Name ??
                       string.Create(CultureInfo.InvariantCulture, $"material {index}");
            var cutout = texture?.HasTransparency == true;
            materials.Add(new SceneMaterial(name, modulate ? Linear(material) : Vector4.One, binding,
                cutout ? SceneAlphaMode.Mask : SceneAlphaMode.Opaque, AlphaCutoff, doubleSided: false, unlit: unlit));
        }

        var primitives = Primitives(world, unlit, cancellationToken);
        SceneMesh[] meshes = primitives.Count == 0 ? [] : [new SceneMesh(geometry.Zone.EntryName, primitives)];
        var node = new SceneNode(NodeName, Matrix4x4.Identity, meshIndex: meshes.Length == 0 ? null : 0);
        var diagnostics = geometry.GetTextureProblems()
            .Select(static problem => new SceneDiagnostic(TextureUnresolvedCode, DocumentText.Raw(problem)))
            .Take(ModelDocument.MaximumDiagnostics);
        return new ModelDocument(FormatId, geometry.Zone.EntryName, [new SceneDefinition(geometry.Zone.EntryName, [0])],
            [node], meshes, materials, images, samplers, sourceIdentity: sourceIdentity, diagnostics: diagnostics,
            units: OblivionPspWorldFrame.DocumentUnits, sourceBasis: OblivionPspWorldFrame.DocumentBasis);
    }

    /// <summary>Whether a world's materials are drawn unlit: prelit, or without the light flag.</summary>
    /// <param name="flags">The world flags.</param>
    /// <returns>True for unlit.</returns>
    public static bool IsUnlit(uint flags)
    {
        return (flags & RwWorldFlags.Prelit) != 0 || (flags & RwWorldFlags.Light) == 0;
    }

    /// <summary>The sampler a material's texture word reads as (see the type remarks).</summary>
    /// <param name="texture">The texture reference.</param>
    /// <returns>The sampler.</returns>
    public static SceneSampler Sampler(RwWorldTexture texture)
    {
        ArgumentNullException.ThrowIfNull(texture);

        // RenderWare filter modes: 1 nearest, 2 linear, 3 nearest mip, 4 linear mip, 5 nearest with mip blend,
        // 6 trilinear. Only the base level is drawn, so the in-level filter is what remains.
        var filter = texture.FilterMode is 2 or 4 or 6 ? SceneTextureFilter.Linear : SceneTextureFilter.Nearest;
        return new SceneSampler(Wrap(texture.AddressU), Wrap(texture.AddressV), filter, filter);
    }

    /// <summary>The linear RGBA of a material's sRGB color bytes (alpha linear already).</summary>
    /// <param name="material">The material.</param>
    /// <returns>The color.</returns>
    public static Vector4 Linear(RwWorldMaterial material)
    {
        ArgumentNullException.ThrowIfNull(material);
        return new Vector4(SrgbToLinear(material.Red), SrgbToLinear(material.Green), SrgbToLinear(material.Blue),
            material.Alpha / 255f);
    }

    /// <summary>The linear value of an 8-bit sRGB component.</summary>
    /// <param name="value">The component.</param>
    /// <returns>The linear value in [0, 1].</returns>
    public static float SrgbToLinear(byte value)
    {
        var c = value / 255.0;
        return (float)(c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4));
    }

    private static SceneTextureWrap Wrap(int mode)
    {
        return mode switch
        {
            2 => SceneTextureWrap.MirroredRepeat,
            3 or 4 => SceneTextureWrap.ClampToEdge,
            _ => SceneTextureWrap.Repeat
        };
    }

    private static int SamplerIndex(List<SceneSampler> samplers, SceneSampler sampler)
    {
        var index = samplers.IndexOf(sampler);
        if (index >= 0)
        {
            return index;
        }

        samplers.Add(sampler);
        return samplers.Count - 1;
    }

    /// <summary>One primitive per material with a triangle, vertices split per sector (see the type remarks).</summary>
    private static List<ScenePrimitive> Primitives(RwWorld world, bool unlit, CancellationToken cancellationToken)
    {
        var builders = new PrimitiveBuilder?[world.Materials.Count];
        var remap = new int[ushort.MaxValue + 1];
        var stamp = new int[ushort.MaxValue + 1];
        var generation = 0;
        var useNormals = !unlit && (world.Flags & RwWorldFlags.Normals) != 0;
        var byMaterial = new List<RwWorldTriangle>();
        foreach (var sector in world.Sectors)
        {
            cancellationToken.ThrowIfCancellationRequested();
            byMaterial.Clear();

            // Grouped by material, stored order kept within a material (OrderBy is stable).
            byMaterial.AddRange(sector.Triangles.Where(static triangle => !triangle.IsDegenerate)
                .OrderBy(static triangle => triangle.Material));
            var current = -1;
            PrimitiveBuilder? builder = null;
            foreach (var triangle in byMaterial)
            {
                if (triangle.Material != current)
                {
                    current = triangle.Material;
                    builder = builders[current] ??= new PrimitiveBuilder(current);
                    generation++;
                }

                foreach (var corner in (ReadOnlySpan<ushort>)[triangle.A, triangle.B, triangle.C])
                {
                    if (stamp[corner] != generation)
                    {
                        stamp[corner] = generation;
                        remap[corner] = builder!.Add(Vertex(sector, corner, useNormals));
                    }

                    builder!.Indices.Add(remap[corner]);
                }
            }
        }

        var primitives = new List<ScenePrimitive>();
        foreach (var builder in builders)
        {
            if (builder is not null)
            {
                primitives.Add(builder.ToPrimitive(world, unlit, useNormals));
            }
        }

        return primitives;
    }

    private static SceneVertex Vertex(RwWorldSector sector, int index, bool useNormals)
    {
        var normal = useNormals && sector.Normals is { } normals ? Normalize(normals[index]) : Vector3.Zero;
        var color = Vector4.One;
        if (sector.Prelit is { } prelit)
        {
            var offset = index * 4;
            color = new Vector4(SrgbToLinear(prelit[offset]), SrgbToLinear(prelit[offset + 1]),
                SrgbToLinear(prelit[offset + 2]), prelit[offset + 3] / 255f);
        }

        var uv = sector.TexCoords.Count > 0 ? sector.TexCoords[0][index] : Vector2.Zero;
        return new SceneVertex(sector.Positions[index], normal, color, uv);
    }

    private static Vector3 Normalize(Vector3 value)
    {
        var length = value.Length();
        return length > 1e-6f && float.IsFinite(length) ? value / length : Vector3.Zero;
    }

    /// <summary>Gathers one material's vertices and indices across sectors.</summary>
    private sealed class PrimitiveBuilder(int material)
    {
        private readonly List<SceneVertex> _vertices = [];

        public List<int> Indices { get; } = [];

        public int Add(SceneVertex vertex)
        {
            _vertices.Add(vertex);
            return _vertices.Count - 1;
        }

        public ScenePrimitive ToPrimitive(RwWorld world, bool unlit, bool useNormals)
        {
            // Vertex normals only where every one has a direction; a zero normal cannot be shaded, so such a primitive,
            // like every unlit or normal-less one, takes flat normals from its triangles.
            var vertexNormals = !unlit && useNormals && _vertices.All(static vertex => vertex.Normal != Vector3.Zero);
            var name = world.Materials[material].Texture?.Name ??
                       string.Create(CultureInfo.InvariantCulture, $"material {material}");
            return new ScenePrimitive(name, _vertices, Indices, material,
                normalMode: vertexNormals ? SceneNormalMode.Vertex : SceneNormalMode.Flat);
        }
    }
}
