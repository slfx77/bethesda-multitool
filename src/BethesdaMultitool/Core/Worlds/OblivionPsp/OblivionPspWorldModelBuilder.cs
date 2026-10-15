using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using BethesdaMultitool.Core.Formats.RenderWare;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     Builds the <c>ModelDocument</c> a zone's scene draws: the render world's triangles in stored coordinates, one
///     primitive per material, with the textures, samplers, vertex colors and alpha the PSP GE draws them with.
/// </summary>
/// <remarks>
///     <para>
///         <b>Geometry.</b> Every atomic sector's triangle list (a, b, c, material), the BINMESH strips having been checked
///         against it when the world was read; the 39 retail list triangles with a repeated corner are left out (they cover
///         nothing). Positions, winding (counter-clockwise front) and texture coordinates (set 0; v = 0 the raster's top row)
///         as stored: no mirror, no axis swap (<see cref="OblivionPspWorldFrame" />). One node at the identity, one mesh, one
///         primitive per material that has a triangle, vertices split per sector and material as the world stores them.
///     </para>
///     <para>
///         <b>Color</b> (read from the EBOOT; materials verifier REPORT.md section 3): every material is unlit with base
///         color (1, 1, 1, 1), and each vertex carries the color the GE lighting outputs for its sector and material
///         (<see cref="OblivionPspWorldShading" />): unlit sectors the material color times the prelit color, lit sectors
///         (the zone's own lights, <see cref="OblivionPspWorldLights" />) the prelit color plus the ambient and light terms,
///         sRGB-decoded. The texture modulates it (TFUNC modulate RGBA, no doubling), which an unlit material does.
///     </para>
///     <para>
///         <b>Textures and samplers</b> (<see cref="OblivionPspWorldTextures" />, <see cref="OblivionPspWorldSampler" />):
///         exact name in the zone's own dictionaries (Assumed: the game binds the newest live dictionary holding the name;
///         section 4 item 5), sampled by the BOUND RASTER's word, never the material's; a mip min filter carries the GE's
///         levels as authored mips. A texture that is missing, ambiguous or undecodable leaves its material untextured,
///         with one <see cref="TextureUnresolvedCode" /> diagnostic per problem; a world without texture coordinates
///         (flags 0x84) binds none.
///     </para>
///     <para>
///         <b>Alpha and draw state</b> (<see cref="OblivionPspWorldAlpha" />): Blend, Mask (cutoff
///         <see cref="AlphaCutoff" />) or Opaque per material; single-sided (back faces culled, counter-clockwise fronts:
///         Assumed design intent). The GE's own state (blend and alpha test both on, depth, cull, draw order) and what the
///         document carries only approximately are the native rows of <see cref="OblivionPspWorldNativeState" />.
///     </para>
/// </remarks>
internal static class OblivionPspWorldModelBuilder
{
    /// <summary>The document's source format.</summary>
    public const string FormatId = "bmt.oblivionpsp.world";

    /// <summary>The code of a texture the material names but the zone cannot draw.</summary>
    public const string TextureUnresolvedCode = "bmt.oblivionpsp.world.texture-unresolved";

    /// <summary>The code of a bound raster whose filter byte has no GE filter, drawn with the viewer's filtering.</summary>
    public const string SamplerUndefinedCode = "bmt.oblivionpsp.world.sampler-undefined";

    /// <summary>The code of a light entity that does not read, left out of the lighting.</summary>
    public const string LightUnreadCode = "bmt.oblivionpsp.world.light-unread";

    /// <summary>
    ///     The cutoff of a Mask material: its texels are 0 or 255, so any cutoff in (0, 1] keeps the same texels; only the
    ///     filtered fringe the game blends differs (an approximation the render-state row records).
    /// </summary>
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
        var rules = OblivionPspWorldMaterialRules.Resolve(geometry, cancellationToken);
        var images = new List<SceneImage>();
        var imageIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        var samplers = new List<SceneSampler>();
        var materials = new List<SceneMaterial>(rules.Count);
        var problems = new List<SceneDiagnostic>();
        foreach (var rule in rules)
        {
            cancellationToken.ThrowIfCancellationRequested();
            SceneTextureBinding? binding = null;
            if (rule is { Texture: { } texture, Sampler: { } sampler })
            {
                if (!imageIndex.TryGetValue(texture.Name, out var image))
                {
                    image = images.Count;
                    images.Add(Image(texture));
                    imageIndex.Add(texture.Name, image);
                }

                binding = new SceneTextureBinding(image, SamplerIndex(samplers, sampler));
                if (!rule.SamplerDefined)
                {
                    problems.Add(new SceneDiagnostic(SamplerUndefinedCode, DocumentText.Raw(
                        "texture '" + texture.Name + "' is sampled by the raster word " +
                        OblivionPspWorldSampler.Describe(texture.FilterAddressing) +
                        ", whose filter byte has no GE filter; drawn with the viewer's filtering")));
                }
            }

            var name = rule.Material.Texture?.Name ??
                       string.Create(CultureInfo.InvariantCulture, $"material {rule.Index}");
            materials.Add(new SceneMaterial(name, Vector4.One, binding, rule.AlphaMode, AlphaCutoff, doubleSided: false,
                unlit: true));
        }

        var primitives = Primitives(geometry, cancellationToken);
        SceneMesh[] meshes = primitives.Count == 0 ? [] : [new SceneMesh(geometry.Zone.EntryName, primitives)];
        var node = new SceneNode(NodeName, Matrix4x4.Identity, meshIndex: meshes.Length == 0 ? null : 0);
        var diagnostics = geometry.GetTextureProblems()
            .Select(static problem => new SceneDiagnostic(TextureUnresolvedCode, DocumentText.Raw(problem)))
            .Concat(problems)
            .Concat(geometry.Lights.Problems.Select(static problem =>
                new SceneDiagnostic(LightUnreadCode, DocumentText.Raw(problem))))
            .Take(ModelDocument.MaximumDiagnostics);
        return new ModelDocument(FormatId, geometry.Zone.EntryName, [new SceneDefinition(geometry.Zone.EntryName, [0])],
            [node], meshes, materials, images, samplers, sourceIdentity: sourceIdentity, diagnostics: diagnostics,
            units: OblivionPspWorldFrame.DocumentUnits, sourceBasis: OblivionPspWorldFrame.DocumentBasis,
            nativeStates: OblivionPspWorldNativeState.Rows(geometry, rules));
    }

    /// <summary>A texture's image: its base level, and its lower sampled levels as authored mips.</summary>
    private static SceneImage Image(OblivionPspDecodedTexture texture)
    {
        var levels = texture.SampledLevels.Skip(1)
            .Select(static level => new SceneImageMipLevel(level.Width, level.Height,
                PngWriter.EncodeRgba(level.Pixels, level.Width, level.Height)))
            .ToArray();
        return new SceneImage(texture.Name, PngWriter.EncodeRgba(texture.Rgba, texture.Width, texture.Height),
            mipLevels: levels);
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
    private static List<ScenePrimitive> Primitives(OblivionPspWorldGeometry geometry,
        CancellationToken cancellationToken)
    {
        var world = geometry.World;
        var builders = new PrimitiveBuilder?[world.Materials.Count];
        var remap = new int[ushort.MaxValue + 1];
        var stamp = new int[ushort.MaxValue + 1];
        var generation = 0;
        var byMaterial = new List<RwWorldTriangle>();
        for (var sectorIndex = 0; sectorIndex < world.Sectors.Count; sectorIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sector = world.Sectors[sectorIndex];
            var lighting = geometry.SectorLighting[sectorIndex];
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
                        var color = OblivionPspWorldShading.VertexColor(world.Flags, sector, corner,
                            world.Materials[current], geometry.Lights, lighting);
                        var uv = sector.TexCoords.Count > 0 ? sector.TexCoords[0][corner] : Vector2.Zero;
                        remap[corner] = builder!.Add(new SceneVertex(sector.Positions[corner], Vector3.Zero,
                            OblivionPspWorldShading.Linear(color), uv));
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
                primitives.Add(builder.ToPrimitive(world));
            }
        }

        return primitives;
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

        public ScenePrimitive ToPrimitive(RwWorld world)
        {
            // Every material is unlit (its lighting is baked into the vertex colors), so no normal is shaded: flat.
            var name = world.Materials[material].Texture?.Name ??
                       string.Create(CultureInfo.InvariantCulture, $"material {material}");
            return new ScenePrimitive(name, _vertices, Indices, material, normalMode: SceneNormalMode.Flat);
        }
    }
}
