using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Arena;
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
/// </remarks>
internal static class ArenaSceneGeometry
{
    /// <summary>The winding rule every Arena primitive follows.</summary>
    public const string WindingRule =
        "the voxel assembly's stored corner order, after its Y-only reflection is undone: every face is counter-" +
        "clockwise seen from the side the assembly built it to front (into the room), its flat normal pointing there";

    /// <summary>The texel span of one face (<see cref="ArenaSceneAssembler.TextureSize" />).</summary>
    public const float TexelsPerFace = ArenaSceneAssembler.TextureSize;

    /// <summary>The primitives of one assembled level: one per sub-mesh, in the assembly's order.</summary>
    /// <param name="assembly">The level's assembly.</param>
    /// <param name="label">The level's label, which prefixes each primitive's name.</param>
    /// <param name="materialFor">The material index of an assembly texture record.</param>
    /// <param name="cancellationToken">Cancels between sub-meshes.</param>
    /// <returns>The primitives (none for a level that builds no face).</returns>
    public static IReadOnlyList<ScenePrimitive> Primitives(ArenaSceneAssembly assembly, string label,
        Func<int, int> materialFor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(materialFor);
        var primitives = new List<ScenePrimitive>(assembly.Mesh.SubMeshes.Count);
        foreach (var subMesh in assembly.Mesh.SubMeshes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (subMesh.Vertices.Count == 0 || subMesh.Indices.Count < 3)
            {
                continue;
            }

            var vertices = new SceneVertex[subMesh.Vertices.Count];
            for (var k = 0; k < vertices.Length; k++)
            {
                var stored = subMesh.Vertices[k];
                vertices[k] = new SceneVertex(ArenaSceneUnits.FromAssembly(stored.Position),
                    new Vector3(stored.Normal.X, -stored.Normal.Y, stored.Normal.Z), Vector4.One,
                    stored.TexelUv / TexelsPerFace);
            }

            // The stored order is kept: undoing the assembly's reflection restores the orientation it was built with.
            var indices = subMesh.Indices.ToArray();
            var name = string.Create(CultureInfo.InvariantCulture, $"{label}#{subMesh.TextureRecord}");
            primitives.Add(new ScenePrimitive(name, vertices, indices, materialIndex: materialFor(subMesh.TextureRecord),
                normalMode: SceneNormalMode.Flat)
            {
                NormalProvenance = new SceneNormalProvenance(SceneNormalProvenanceKind.Flat)
            });
        }

        return primitives;
    }
}
