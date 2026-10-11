using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Battlespire;

/// <summary>
///     Which drawn planes each primitive of a Battlespire XnGine mesh document holds, and where their vertices are: the
///     layout <see cref="XnGineModelGeometry" /> builds, restated from the record so a lit scene can give every plane its
///     own light row (<see cref="Bs6SceneLighting" />) without changing the reader.
/// </summary>
/// <remarks>
///     <para>
///         The reader's rule: one primitive per texture key that keeps a plane with a triangle, in first-use order over
///         all planes (<see cref="XnGineModelGeometry.PrimitiveKeys" />), material i serving primitive i; per primitive,
///         every plane of its key that the reference triangulation does not omit (<see cref="XnGineTriangulation" />), in
///         plane order, with one vertex per stored corner, so a plane's vertices are one contiguous range. The record is
///         parsed again here exactly as the reader parses it (the Battlespire 10-byte plane header, stored UVs). Each span
///         also carries the plane's bounding sphere and normal as GAME.EXE computes them for its point lights
///         (<see cref="BattlespireFaceSphere" />), and the layout the header radius a placement lists lights by.
///     </para>
///     <para>
///         The restatement is checked against the document before any use (<see cref="Mismatch" />): the primitive count,
///         names and material indices, each primitive's vertex count, every triangle within one plane's range, and every
///         face's corners within one range whose plane is the face's <c>xngine.plane</c> value. A document that fails is
///         drawn as it was read and the scene says why, so a change to the reader's layout can never be lit silently
///         wrong.
///     </para>
/// </remarks>
internal sealed class Bs6ScenePlaneLayout
{
    /// <summary>The scale from the header radius to BS6 units (the converter's dat_d96e5, 1/256).</summary>
    private const double RadiusScale = 0.00390625;

    private Bs6ScenePlaneLayout(IReadOnlyList<XnGineTextureKey> keys,
        IReadOnlyList<IReadOnlyList<Bs6ScenePlaneSpan>> primitives, float meshRadius)
    {
        Keys = keys;
        Primitives = primitives;
        MeshRadius = meshRadius;
        PlaneCount = primitives.Sum(static spans => spans.Count);
    }

    /// <summary>The primitive keys, in primitive order.</summary>
    public IReadOnlyList<XnGineTextureKey> Keys { get; }

    /// <summary>Per primitive, its drawn planes in vertex order.</summary>
    public IReadOnlyList<IReadOnlyList<Bs6ScenePlaneSpan>> Primitives { get; }

    /// <summary>Every drawn plane of the record, over all primitives.</summary>
    public int PlaneCount { get; }

    /// <summary>
    ///     The mesh header's radius in BS6 units, f32(radius x 1/256) as GAME.EXE's .3D converter <c>sub_8767c</c> stores
    ///     it (the header word read signed): the radius a placed mesh lists point lights by.
    /// </summary>
    public float MeshRadius { get; }

    /// <summary>Restates the reader's layout of one Battlespire mesh record (see the type remarks).</summary>
    /// <param name="record">The whole <c>.3D</c> record the reader read.</param>
    /// <returns>The layout.</returns>
    /// <exception cref="InvalidDataException">The record does not parse as a Battlespire mesh.</exception>
    public static Bs6ScenePlaneLayout Read(byte[] record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var mesh = XnGineMesh.Parse(record, 0, XnGineMeshLayout.Battlespire, uvHandling: XnGineUvHandling.Stored);
        var planes = new XnGineTriangulatedPlane[mesh.Planes.Count];
        var spheres = new BattlespireFaceSphere[mesh.Planes.Count];
        for (var k = 0; k < planes.Length; k++)
        {
            var plane = mesh.Planes[k];
            var corners = plane.Points.Select(corner => mesh.Points[corner.PointIndex]).ToList();
            planes[k] = XnGineTriangulation.Triangulate(k, corners, plane.Normal);
            if (corners.Count > 0)
            {
                spheres[k] = BattlespireFaceSphere.FromPlane(corners, plane.Normal);
            }
        }

        var (keys, _) = XnGineModelGeometry.PrimitiveKeys(mesh, planes);
        var primitives = new List<IReadOnlyList<Bs6ScenePlaneSpan>>(keys.Count);
        foreach (var key in keys)
        {
            var spans = new List<Bs6ScenePlaneSpan>();
            var first = 0;
            for (var k = 0; k < planes.Length; k++)
            {
                var plane = mesh.Planes[k];
                if (planes[k].IsOmitted || plane.TextureKey != key.Key)
                {
                    continue;
                }

                spans.Add(new Bs6ScenePlaneSpan(k, plane.Unknown1, first, plane.Points.Count, spheres[k]));
                first += plane.Points.Count;
            }

            primitives.Add(spans);
        }

        return new Bs6ScenePlaneLayout(keys, primitives, (float)(unchecked((int)mesh.Radius) * RadiusScale));
    }

    /// <summary>The span each vertex of a primitive belongs to, by vertex.</summary>
    /// <param name="spans">The primitive's spans.</param>
    /// <param name="vertexCount">The primitive's vertex count.</param>
    /// <returns>Per vertex, its span's index, or -1 for a vertex no span covers.</returns>
    public static int[] VertexOwners(IReadOnlyList<Bs6ScenePlaneSpan> spans, int vertexCount)
    {
        ArgumentNullException.ThrowIfNull(spans);
        var owners = new int[vertexCount];
        Array.Fill(owners, -1);
        for (var s = 0; s < spans.Count; s++)
        {
            for (var v = spans[s].FirstVertex; v < spans[s].FirstVertex + spans[s].VertexCount && v < vertexCount; v++)
            {
                owners[v] = s;
            }
        }

        return owners;
    }

    /// <summary>Why a document's mesh is not laid out as this record says, or null when it is (see the type remarks).</summary>
    /// <param name="document">The mesh document the reader built from the record (its placement shape).</param>
    /// <returns>The first disagreement, or null.</returns>
    public string? Mismatch(ModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var culture = CultureInfo.InvariantCulture;
        if (document.Meshes.Count != 1)
        {
            return string.Create(culture, $"the document holds {document.Meshes.Count} meshes, not the reader's one");
        }

        var primitives = document.Meshes[0].Primitives;
        if (primitives.Count != Keys.Count)
        {
            return string.Create(culture,
                $"the mesh holds {primitives.Count} primitives where the record's planes give {Keys.Count} keys");
        }

        for (var i = 0; i < primitives.Count; i++)
        {
            var reason = PrimitiveMismatch(primitives[i], i);
            if (reason is not null)
            {
                return string.Create(culture, $"primitive {i} ({primitives[i].Name}): {reason}");
            }
        }

        return null;
    }

    private string? PrimitiveMismatch(ScenePrimitive primitive, int index)
    {
        if (!string.Equals(primitive.Name, Keys[index].MaterialName, StringComparison.Ordinal) ||
            primitive.MaterialIndex != index)
        {
            return "its name or material is not the reader's for key " + Keys[index].MaterialName;
        }

        if (primitive.MorphTargets.Count != 0 || primitive.SkinInfluences is not null || primitive.Tangents is not null ||
            primitive.AdditionalTextureCoordinates.Count != 0 || primitive.PrimaryColorAttributeIndex is not null)
        {
            return "it carries morph targets, a skin, tangents, more texture coordinates or a color stream";
        }

        var spans = Primitives[index];
        var vertices = spans.Count == 0 ? 0 : spans[spans.Count - 1].FirstVertex + spans[spans.Count - 1].VertexCount;
        if (vertices != primitive.Vertices.Count)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"it holds {primitive.Vertices.Count} vertices where its planes' corners give {vertices}");
        }

        var owners = VertexOwners(spans, vertices);
        return TriangleMismatch(primitive, owners) ?? FaceMismatch(primitive, spans, owners);
    }

    private static string? TriangleMismatch(ScenePrimitive primitive, int[] owners)
    {
        var indices = primitive.Indices;
        for (var i = 0; i + 2 < indices.Count; i += 3)
        {
            if (!InRange(indices[i], owners) || !InRange(indices[i + 1], owners) || !InRange(indices[i + 2], owners) ||
                owners[indices[i]] != owners[indices[i + 1]] || owners[indices[i]] != owners[indices[i + 2]])
            {
                return string.Create(CultureInfo.InvariantCulture, $"triangle {i / 3} spans more than one plane");
            }
        }

        return null;
    }

    private static string? FaceMismatch(ScenePrimitive primitive, IReadOnlyList<Bs6ScenePlaneSpan> spans, int[] owners)
    {
        var faceStreams = primitive.Attributes.Any(static stream =>
            stream.Domain is SceneAttributeDomain.Face or SceneAttributeDomain.FaceCorner);
        if (primitive.Faces is not { } faces)
        {
            return faceStreams ? "it carries face attributes without a face list" : null;
        }

        var planes = primitive.Attributes.FirstOrDefault(static stream =>
            string.Equals(stream.Name, XnGineModelGeometry.PlaneAttributeName, StringComparison.Ordinal) &&
            stream.Domain == SceneAttributeDomain.Face && stream.ComponentType == SceneAttributeComponentType.Int32 &&
            stream.Components == 1 && stream.Count > 0);
        var offset = 0;
        for (var f = 0; f < faces.FaceCount; f++)
        {
            var size = faces.FaceSizes[f];
            var first = faces.CornerIndices[offset];
            if (!InRange(first, owners))
            {
                return string.Create(CultureInfo.InvariantCulture, $"face {f} names a vertex no plane covers");
            }

            for (var c = offset + 1; c < offset + size; c++)
            {
                if (!InRange(faces.CornerIndices[c], owners) || owners[faces.CornerIndices[c]] != owners[first])
                {
                    return string.Create(CultureInfo.InvariantCulture, $"face {f} spans more than one plane");
                }
            }

            if (planes is not null && f < planes.Count &&
                BinaryPrimitives.ReadInt32LittleEndian(planes.GetTupleBytes(f)) != spans[owners[first]].Plane)
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"face {f} is plane {BinaryPrimitives.ReadInt32LittleEndian(planes.GetTupleBytes(f))} by its " +
                    $"{XnGineModelGeometry.PlaneAttributeName} value but lies in plane {spans[owners[first]].Plane}'s vertices");
            }

            offset += size;
        }

        return null;
    }

    private static bool InRange(int vertex, int[] owners)
    {
        return vertex >= 0 && vertex < owners.Length && owners[vertex] >= 0;
    }
}
