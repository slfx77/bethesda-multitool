using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Arena;

/// <summary>
///     The adapter from <see cref="ArenaSceneAssembler" />'s output to document primitives: the one voxel mesher BMT has,
///     re-stated in the document frame, never re-meshed (owner ruling 2026-10-07: one decode path).
/// </summary>
/// <remarks>
///     <para>
///         The assembly builds every face in its glTF Y-up voxel frame (+X east, +Y up, +Z south), counter-clockwise seen
///         from the side it fronts (a wall's outside, a floor's top, a ceiling's underside, a chasm wall's pit side), and
///         stores it in the XnGine Y-down space by negating Y alone, F = diag(1, -1, 1), with the corner order kept. The
///         adapter applies F again, which returns the build frame exactly, and keeps the stored corner order, so each
///         triangle fronts the side the assembly built it for, into the room, and the scale to native units
///         (<see cref="ArenaSceneUnits.FromAssembly" />) is exact. Normals are Flat (each quad's own plane, which is what the
///         assembly writes per vertex) and the stored normal is kept, Y negated, for provenance.
///     </para>
///     <para>
///         The legacy GLB export (<c>XnGineGlbFrame.ArenaYFlip</c>) maps the positions the same way and then exchanges each
///         triangle's second and third corner, as the reflection rule for an XnGine native mesh requires; for the Arena
///         assembly, whose stored order is already the reflected order, that exchange turns every front inward. Its
///         double-sided materials hide it. This adapter does not exchange (<see cref="WindingRule" />).
///     </para>
///     <para>
///         UVs: the assembly writes texel coordinates on a 64-texel face (<see cref="ArenaSceneAssembler.TextureSize" />);
///         dividing by 64 spans each slot's image once across a face, v down from the image's top row, as the legacy
///         export divides by the (64 x 64) image's size.
///     </para>
///     <para>
///         Ceilings (2026-10-09): the interior ceiling's quads (<see cref="ArenaSceneAssembly.CeilingQuads" />) leave the
///         level's face primitives for primitives of their own, which the scene reader places in a ceiling node listed by
///         the default-on <c>scene.ceilings</c> layer set. Every other quad keeps its sub-mesh, its order and its vertices,
///         and a sub-mesh without a ceiling quad is converted exactly as before.
///     </para>
///     <para>
///         Lit levels (palette light adoption 7.2, <see cref="LitPrimitives" />): the world view draws ACD.EXE's light
///         through one program per light function, so a lit level's quads also split by the function each takes
///         (<see cref="ArenaSceneAssembly.QuadLights" />, grouped by <see cref="ArenaScenePaletteLight.GroupOf" />), each
///         group a primitive of its own in the sub-mesh's quad order, and a wall or pit wall primitive carries the Int32
///         Vertex stream <see cref="ArenaScenePaletteLight.InnerSideStream" />. Every quad keeps its four vertices of its
///         own, so the split adds no vertex.
///     </para>
/// </remarks>
internal static class ArenaSceneGeometry
{
    /// <summary>The winding rule every Arena primitive follows.</summary>
    public const string WindingRule =
        "the voxel assembly's stored corner order, after its Y-only reflection is undone: every face is counter-" +
        "clockwise seen from the side the assembly built it to front (into the room), its flat normal pointing there";

    /// <summary>The vertices of one quad of the assembly.</summary>
    private const int VerticesPerQuad = 4;

    /// <summary>The indices of one quad of the assembly: two triangles.</summary>
    private const int IndicesPerQuad = 6;

    /// <summary>The name of a level's ceiling mesh and node: the level's label and " ceiling".</summary>
    /// <param name="label">The level's label.</param>
    /// <returns>The name.</returns>
    public static string CeilingName(string label)
    {
        ArgumentNullException.ThrowIfNull(label);
        return label + " ceiling";
    }

    /// <summary>
    ///     The primitives of one assembled level, one per sub-mesh in the assembly's order, split between its voxel faces and
    ///     its interior ceiling (see the type remarks): a sub-mesh without a ceiling quad is one face primitive, as before;
    ///     one with ceiling quads is a face primitive of its other quads (none when every quad is the ceiling's) and a
    ///     ceiling primitive of those, each keeping the assembly's quad order. A sub-mesh's material is asked for once, in
    ///     sub-mesh order, so the materials keep the order they had before the split.
    /// </summary>
    /// <param name="assembly">The level's assembly.</param>
    /// <param name="label">The level's label, which prefixes each primitive's name.</param>
    /// <param name="materialFor">The material index of an assembly texture record.</param>
    /// <param name="cancellationToken">Cancels between sub-meshes.</param>
    /// <returns>The face and the ceiling primitives (both empty for a level that builds no face).</returns>
    /// <exception cref="InvalidDataException">A sub-mesh with ceiling quads is not whole quads.</exception>
    public static (IReadOnlyList<ScenePrimitive> Faces, IReadOnlyList<ScenePrimitive> Ceiling) Primitives(
        ArenaSceneAssembly assembly, string label, Func<int, int> materialFor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(materialFor);
        var faces = new List<ScenePrimitive>(assembly.Mesh.SubMeshes.Count);
        var ceiling = new List<ScenePrimitive>();
        for (var subMeshIndex = 0; subMeshIndex < assembly.Mesh.SubMeshes.Count; subMeshIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var subMesh = assembly.Mesh.SubMeshes[subMeshIndex];
            if (subMesh.Vertices.Count == 0 || subMesh.Indices.Count < 3)
            {
                continue;
            }

            var material = materialFor(subMesh.TextureRecord);
            var name = string.Create(CultureInfo.InvariantCulture, $"{label}#{subMesh.TextureRecord}");
            var (texelsU, texelsV) = ArenaChasmSurfaces.TexelSize(subMesh.TextureRecord);
            var texels = new Vector2(texelsU, texelsV);
            var ceilingQuads = subMeshIndex < assembly.CeilingQuads.Count
                ? assembly.CeilingQuads[subMeshIndex]
                : Array.Empty<int>();
            if (ceilingQuads.Count == 0)
            {
                var vertices = new SceneVertex[subMesh.Vertices.Count];
                for (var k = 0; k < vertices.Length; k++)
                {
                    vertices[k] = Vertex(subMesh.Vertices[k], texels);
                }

                // The stored order is kept: undoing the assembly's reflection restores the orientation it was built with.
                faces.Add(Primitive(name, vertices, subMesh.Indices.ToArray(), material));
                continue;
            }

            var (kept, moved) = Split(subMesh, ceilingQuads, texels);
            if (kept.Indices.Length > 0)
            {
                faces.Add(Primitive(name, kept.Vertices, kept.Indices, material));
            }

            ceiling.Add(Primitive(string.Create(CultureInfo.InvariantCulture,
                $"{CeilingName(label)}#{subMesh.TextureRecord}"), moved.Vertices, moved.Indices, material));
        }

        return (faces, ceiling);
    }

    /// <summary>
    ///     The primitives of one lit level (see the type remarks): per sub-mesh, for its faces and then its ceiling quads,
    ///     one primitive per light group in <see cref="ArenaSceneLightGroup" /> order that holds a quad, named
    ///     <c>LABEL#record/group</c> (the ceiling's under <see cref="CeilingName" />), its material asked for per group.
    /// </summary>
    /// <param name="assembly">The level's assembly.</param>
    /// <param name="label">The level's label, which prefixes each primitive's name.</param>
    /// <param name="materialFor">The material index of an assembly texture record drawn by a light group.</param>
    /// <param name="cancellationToken">Cancels between sub-meshes.</param>
    /// <returns>The face and the ceiling primitives.</returns>
    /// <exception cref="InvalidDataException">A sub-mesh is not whole quads or lists another number of quad lights.</exception>
    public static (IReadOnlyList<ScenePrimitive> Faces, IReadOnlyList<ScenePrimitive> Ceiling) LitPrimitives(
        ArenaSceneAssembly assembly, string label, Func<int, ArenaSceneLightGroup, int> materialFor,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(materialFor);
        var faces = new List<ScenePrimitive>(assembly.Mesh.SubMeshes.Count);
        var ceiling = new List<ScenePrimitive>();
        for (var subMeshIndex = 0; subMeshIndex < assembly.Mesh.SubMeshes.Count; subMeshIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var subMesh = assembly.Mesh.SubMeshes[subMeshIndex];
            if (subMesh.Vertices.Count == 0 || subMesh.Indices.Count < 3)
            {
                continue;
            }

            var quads = subMesh.Vertices.Count / VerticesPerQuad;
            var lights = subMeshIndex < assembly.QuadLights.Count
                ? assembly.QuadLights[subMeshIndex]
                : Array.Empty<ArenaQuadLight>();
            if (subMesh.Vertices.Count != quads * VerticesPerQuad || subMesh.Indices.Count != quads * IndicesPerQuad ||
                lights.Count != quads)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"The Arena sub-mesh of record {subMesh.TextureRecord} holds {subMesh.Vertices.Count} vertices, " +
                    $"{subMesh.Indices.Count} indices and {lights.Count} quad light(s), not one light per whole quad."));
            }

            var isCeiling = CeilingMask(subMesh, subMeshIndex < assembly.CeilingQuads.Count
                ? assembly.CeilingQuads[subMeshIndex]
                : Array.Empty<int>(), quads);
            var (texelsU, texelsV) = ArenaChasmSurfaces.TexelSize(subMesh.TextureRecord);
            var texels = new Vector2(texelsU, texelsV);
            foreach (var moved in new[] { false, true })
            {
                foreach (var group in Enum.GetValues<ArenaSceneLightGroup>())
                {
                    var selected = new List<int>();
                    for (var quad = 0; quad < quads; quad++)
                    {
                        if (isCeiling[quad] == moved && ArenaScenePaletteLight.GroupOf(lights[quad].Kind) == group)
                        {
                            selected.Add(quad);
                        }
                    }

                    if (selected.Count == 0)
                    {
                        continue;
                    }

                    var vertices = new SceneVertex[selected.Count * VerticesPerQuad];
                    var indices = new int[selected.Count * IndicesPerQuad];
                    var sides = new int[selected.Count * VerticesPerQuad * 2];
                    for (var k = 0; k < selected.Count; k++)
                    {
                        CopyQuad(subMesh, selected[k], texels, vertices, indices, k);
                        var light = lights[selected[k]];
                        for (var corner = 0; corner < VerticesPerQuad; corner++)
                        {
                            sides[(k * VerticesPerQuad + corner) * 2] = light.Side;
                            sides[(k * VerticesPerQuad + corner) * 2 + 1] = light.Plane;
                        }
                    }

                    var material = materialFor(subMesh.TextureRecord, group);
                    var name = string.Create(CultureInfo.InvariantCulture,
                        $"{(moved ? CeilingName(label) : label)}#{subMesh.TextureRecord}/{ArenaScenePaletteLight.GroupName(group)}");
                    var walled = group is ArenaSceneLightGroup.Wall or ArenaSceneLightGroup.PitWall;
                    var primitive = walled
                        ? new ScenePrimitive(name, vertices, indices, materialIndex: material,
                            normalMode: SceneNormalMode.Flat)
                        {
                            NormalProvenance = new SceneNormalProvenance(SceneNormalProvenanceKind.Flat),
                            Attributes = [ArenaScenePaletteLight.InnerSideStreamOf(sides)]
                        }
                        : Primitive(name, vertices, indices, material);
                    (moved ? ceiling : faces).Add(primitive);
                }
            }
        }

        return (faces, ceiling);
    }

    /// <summary>Which quads of a sub-mesh are ceiling quads, checked as <see cref="Split" /> checks them.</summary>
    private static bool[] CeilingMask(XnGineSubMesh subMesh, IReadOnlyList<int> ceilingQuads, int quads)
    {
        var isCeiling = new bool[quads];
        foreach (var quad in ceilingQuads)
        {
            if ((uint)quad >= (uint)quads)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"The Arena sub-mesh of record {subMesh.TextureRecord} lists ceiling quad {quad} of {quads}."));
            }

            isCeiling[quad] = true;
        }

        return isCeiling;
    }

    /// <summary>One stored vertex in the document frame (see the type remarks).</summary>
    private static SceneVertex Vertex(XnGineVertex stored, Vector2 texels)
    {
        return new SceneVertex(ArenaSceneUnits.FromAssembly(stored.Position),
            new Vector3(stored.Normal.X, -stored.Normal.Y, stored.Normal.Z), Vector4.One, stored.TexelUv / texels);
    }

    /// <summary>A primitive of the assembly's faces: flat normals, its one material.</summary>
    private static ScenePrimitive Primitive(string name, SceneVertex[] vertices, int[] indices, int material)
    {
        return new ScenePrimitive(name, vertices, indices, materialIndex: material, normalMode: SceneNormalMode.Flat)
        {
            NormalProvenance = new SceneNormalProvenance(SceneNormalProvenanceKind.Flat)
        };
    }

    /// <summary>
    ///     Splits a sub-mesh's quads into the ones it keeps and the ceiling's, each in the stored order, every quad's
    ///     corner order and its two triangles unchanged, its indices rebased onto its new place.
    /// </summary>
    private static ((SceneVertex[] Vertices, int[] Indices) Kept, (SceneVertex[] Vertices, int[] Indices) Moved) Split(
        XnGineSubMesh subMesh, IReadOnlyList<int> ceilingQuads, Vector2 texels)
    {
        var quads = subMesh.Vertices.Count / VerticesPerQuad;
        if (subMesh.Vertices.Count != quads * VerticesPerQuad || subMesh.Indices.Count != quads * IndicesPerQuad)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"The Arena sub-mesh of record {subMesh.TextureRecord} holds {subMesh.Vertices.Count} vertices and " +
                $"{subMesh.Indices.Count} indices, not whole quads, so its ceiling quads cannot be told apart."));
        }

        var isCeiling = new bool[quads];
        foreach (var quad in ceilingQuads)
        {
            if ((uint)quad >= (uint)quads)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"The Arena sub-mesh of record {subMesh.TextureRecord} lists ceiling quad {quad} of {quads}."));
            }

            isCeiling[quad] = true;
        }

        var movedCount = isCeiling.Count(static value => value);
        var kept = (Vertices: new SceneVertex[(quads - movedCount) * VerticesPerQuad],
            Indices: new int[(quads - movedCount) * IndicesPerQuad]);
        var moved = (Vertices: new SceneVertex[movedCount * VerticesPerQuad], Indices: new int[movedCount * IndicesPerQuad]);
        var keptNext = 0;
        var movedNext = 0;
        for (var quad = 0; quad < quads; quad++)
        {
            if (isCeiling[quad])
            {
                CopyQuad(subMesh, quad, texels, moved.Vertices, moved.Indices, movedNext++);
            }
            else
            {
                CopyQuad(subMesh, quad, texels, kept.Vertices, kept.Indices, keptNext++);
            }
        }

        return (kept, moved);
    }

    /// <summary>Copies quad <paramref name="quad" /> of a sub-mesh to place <paramref name="target" /> of the arrays.</summary>
    private static void CopyQuad(XnGineSubMesh subMesh, int quad, Vector2 texels, SceneVertex[] vertices, int[] indices,
        int target)
    {
        for (var corner = 0; corner < VerticesPerQuad; corner++)
        {
            vertices[target * VerticesPerQuad + corner] = Vertex(subMesh.Vertices[quad * VerticesPerQuad + corner], texels);
        }

        for (var k = 0; k < IndicesPerQuad; k++)
        {
            var local = subMesh.Indices[quad * IndicesPerQuad + k] - quad * VerticesPerQuad;
            if ((uint)local >= VerticesPerQuad)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"The Arena sub-mesh of record {subMesh.TextureRecord} has a quad {quad} index outside its own corners."));
            }

            indices[target * IndicesPerQuad + k] = target * VerticesPerQuad + local;
        }
    }
}
