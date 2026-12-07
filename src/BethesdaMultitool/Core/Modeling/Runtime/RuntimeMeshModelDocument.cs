using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Runtime;

/// <summary>
///     Builds the model document of a runtime mesh recovered from a memory dump, straight from the captured
///     <see cref="ExtractedMesh" />: one scene, one node, one mesh of one primitive, all named after the mesh, holding
///     every captured vertex in captured order, and one untextured material.
/// </summary>
/// <remarks>
///     <para>
///         Coordinates: the captured arrays are in the engine's frame, +Z up, +Y forward and right-handed, and the
///         document keeps them as captured and declares that frame as its source basis (<see cref="Basis" />), as the
///         NIF documents do. Each writer then stands the mesh up in its own frame: the GLB writer under a +Y up
///         coordinate parent, the Blender writer as it is, since Blender is +Z up. A captured mesh states no unit, so
///         the document declares none and nothing is scaled.
///     </para>
///     <para>
///         Orientation: when the mesh has normals, a triangle whose geometric normal points away from the sum of its
///         three captured normals has its second and third corners exchanged. A zero-area triangle and a zero normal
///         sum keep the captured order, as does every triangle of a mesh without normals.
///     </para>
///     <para>
///         Normals: captured normals are normalized. One too short to normalize, or not finite, is (0, 0, 1), up in the
///         engine's frame. A mesh without normals gets none invented: its primitive is <see cref="SceneNormalMode.Flat" />
///         with zero placeholders, as the NIF reader writes a shape without normals.
///     </para>
///     <para>
///         Texture coordinates are the captured ones, unflipped, and (0, 0) when the mesh has none. Captured vertex
///         colors are not applied: their range and color space are not established for a captured array, and the
///         document only takes colors in the unit range.
///     </para>
/// </remarks>
internal static class RuntimeMeshModelDocument
{
    /// <summary>The document's source format.</summary>
    public const string FormatId = "bmt.runtime.mesh";

    /// <summary>The material the primitive uses.</summary>
    public const string UntexturedMaterialName = "untextured";

    /// <summary>The evidence stated for the source basis.</summary>
    public const string BasisEvidence =
        "Captured from a Gamebryo scene in memory: +Z up, +Y forward, right-handed, the frame the NIF documents declare";

    /// <summary>
    ///     The captured frame: +Z up, +Y forward, right-handed, not normalized by the reader, Assumed. Without it a
    ///     writer takes the mesh as already standing in its own frame, and the Blender file shows it lying on its side.
    /// </summary>
    public static SceneSourceBasis Basis { get; } = new(Vector3.UnitZ, Vector3.UnitY, SceneHandedness.RightHanded,
        normalizedByReader: false, SceneValueProvenance.Assumed, BasisEvidence);

    /// <summary>A captured normal at or below this squared length has no direction to keep.</summary>
    private const float MinimumNormalLengthSquared = 0.0001f;

    /// <summary>A geometric normal or a normal sum below this squared length states no side.</summary>
    private const float MinimumFacingLengthSquared = 1e-12f;

    /// <summary>Builds the document (see the type summary and remarks).</summary>
    /// <param name="mesh">The captured mesh. Its arrays are read and never changed.</param>
    /// <param name="name">The name of the document, its node, its mesh and its primitive.</param>
    /// <param name="sourceIdentity">The reference text of the recovered item.</param>
    /// <returns>The document.</returns>
    /// <exception cref="InvalidDataException">
    ///     The mesh has no complete positions or triangles, a triangle names a vertex the mesh does not have, or a
    ///     normal or texture coordinate array is shorter than the vertices.
    /// </exception>
    public static ModelDocument Build(ExtractedMesh mesh, string name, string? sourceIdentity = null)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentException.ThrowIfNullOrEmpty(name);
        var positions = mesh.Vertices;
        var vertexCount = positions.Length / 3;
        if (vertexCount == 0 || positions.Length % 3 != 0)
        {
            throw new InvalidDataException("The captured mesh has no complete vertex positions.");
        }

        var normals = PerVertex(mesh.Normals, 3, vertexCount, "normals");
        var coordinates = PerVertex(mesh.UVs, 2, vertexCount, "texture coordinates");
        var vertices = new SceneVertex[vertexCount];
        for (var vertex = 0; vertex < vertexCount; vertex++)
        {
            var offset = vertex * 2;
            var coordinate = coordinates is null
                ? Vector2.Zero
                : new Vector2(coordinates[offset], coordinates[offset + 1]);
            // Captured colors are not applied (see the remarks): white, as the Brotherhood of Steel mesh readers write.
            vertices[vertex] = new SceneVertex(Read(positions, vertex), Normal(normals, vertex), Vector4.One,
                coordinate);
        }

        var indices = Triangles(mesh.TriangleIndices, positions, normals, vertexCount);
        var primitive = new ScenePrimitive(name, vertices, indices, 0,
            normalMode: normals is null ? SceneNormalMode.Flat : SceneNormalMode.Vertex);
        // A captured mesh names no texture or material: the one white, opaque, double-sided, lit material the
        // Brotherhood of Steel mesh readers use for an untextured mesh.
        var material = new SceneMaterial(UntexturedMaterialName, Vector4.One, null, SceneAlphaMode.Opaque, 0.5f,
            doubleSided: true, unlit: false)
        {
            LightingModel = SceneLightingModel.MetallicRoughness,
            MetallicFactor = 0f,
            RoughnessFactor = 1f
        };
        return new ModelDocument(FormatId, name, [new SceneDefinition(name, [0])],
            [new SceneNode(name, Matrix4x4.Identity, meshIndex: 0)], [new SceneMesh(name, [primitive])], [material],
            sourceIdentity: sourceIdentity, sourceBasis: Basis);
    }

    /// <summary>The document's indices: each captured triangle, oriented by its normals when the mesh has them.</summary>
    private static int[] Triangles(ushort[]? captured, float[] positions, float[]? normals, int vertexCount)
    {
        if (captured is not { Length: >= 3 } || captured.Length % 3 != 0)
        {
            throw new InvalidDataException("The captured mesh has no complete triangle list.");
        }

        // The captured array stays as it is: the document gets its own indices.
        var indices = new int[captured.Length];
        for (var corner = 0; corner < captured.Length; corner += 3)
        {
            var first = captured[corner];
            var second = captured[corner + 1];
            var third = captured[corner + 2];
            if (first >= vertexCount || second >= vertexCount || third >= vertexCount)
            {
                throw new InvalidDataException("A captured triangle names a vertex the mesh does not have.");
            }

            if (normals is not null && Opposes(positions, normals, first, second, third))
            {
                (second, third) = (third, second);
            }

            indices[corner] = first;
            indices[corner + 1] = second;
            indices[corner + 2] = third;
        }

        return indices;
    }

    /// <summary>Whether a triangle's geometric normal points away from the sum of its three captured normals.</summary>
    private static bool Opposes(float[] positions, float[] normals, int first, int second, int third)
    {
        var origin = Read(positions, first);
        var geometric = Vector3.Cross(Read(positions, second) - origin, Read(positions, third) - origin);
        var captured = Read(normals, first) + Read(normals, second) + Read(normals, third);
        return geometric.LengthSquared() >= MinimumFacingLengthSquared &&
               captured.LengthSquared() >= MinimumFacingLengthSquared &&
               Vector3.Dot(geometric, captured) < 0f;
    }

    /// <summary>The document normal of a vertex (see the type remarks).</summary>
    private static Vector3 Normal(float[]? normals, int vertex)
    {
        if (normals is null)
        {
            return Vector3.Zero;
        }

        var captured = Read(normals, vertex);
        var lengthSquared = captured.LengthSquared();
        return float.IsFinite(lengthSquared) && lengthSquared > MinimumNormalLengthSquared
            ? Vector3.Normalize(captured)
            : Vector3.UnitZ;
    }

    /// <summary>The three floats of one vertex.</summary>
    private static Vector3 Read(float[] values, int vertex)
    {
        var offset = vertex * 3;
        return new Vector3(values[offset], values[offset + 1], values[offset + 2]);
    }

    /// <summary>An optional per-vertex array, refused when it is shorter than the vertices.</summary>
    private static float[]? PerVertex(float[]? values, int width, int vertexCount, string what)
    {
        if (values is not null && values.Length < vertexCount * width)
        {
            throw new InvalidDataException("The captured " + what + " are shorter than the captured vertices.");
        }

        return values;
    }
}
