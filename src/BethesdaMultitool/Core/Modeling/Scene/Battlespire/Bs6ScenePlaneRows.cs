using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Battlespire;

/// <summary>
///     Splits one XnGine primitive whose planes draw at different light rows into one primitive per row
///     (<see cref="Bs6SceneLighting" />), because a primitive binds one material and a lit material is one texture variant.
/// </summary>
/// <remarks>
///     Each part keeps exactly its planes' vertices, triangles, faces, typed attribute tuples (vertex, face and face-corner
///     domains; a point-domain stream is the mesh-wide point domain and is kept whole) and source point indices, all in the
///     original order, so the parts together are the primitive: nothing is welded, re-triangulated or reordered within a
///     row. The primitive must be laid out as its spans say (<see cref="Bs6ScenePlaneLayout.Mismatch" />). Without point
///     lights retail L1 splits 3 of its 860 mesh primitives (2 meshes); a point light splits every primitive whose planes
///     it raises by different amounts, and a primitive that draws at one row is only rebound.
/// </remarks>
internal static class Bs6ScenePlaneRows
{
    /// <summary>The distinct rows of a primitive's planes, in the order of their first plane.</summary>
    /// <param name="rows">Each span's row.</param>
    /// <returns>The distinct rows.</returns>
    public static IReadOnlyList<int> Distinct(IReadOnlyList<int> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var order = new List<int>();
        foreach (var row in rows)
        {
            if (!order.Contains(row))
            {
                order.Add(row);
            }
        }

        return order;
    }

    /// <summary>The part of a primitive that holds the planes drawn at one row (see the type remarks).</summary>
    /// <param name="primitive">The primitive.</param>
    /// <param name="spans">Its drawn planes.</param>
    /// <param name="rows">Each span's row.</param>
    /// <param name="row">The row whose planes the part holds.</param>
    /// <param name="name">The part's name.</param>
    /// <param name="materialIndex">The part's material.</param>
    /// <returns>The part.</returns>
    public static ScenePrimitive Part(ScenePrimitive primitive, IReadOnlyList<Bs6ScenePlaneSpan> spans,
        IReadOnlyList<int> rows, int row, string name, int materialIndex)
    {
        ArgumentNullException.ThrowIfNull(primitive);
        ArgumentNullException.ThrowIfNull(spans);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(name);
        if (rows.Count != spans.Count)
        {
            throw new ArgumentException("One row per span is required.", nameof(rows));
        }

        var owners = Bs6ScenePlaneLayout.VertexOwners(spans, primitive.Vertices.Count);
        var map = new int[primitive.Vertices.Count];
        Array.Fill(map, -1);
        var vertices = new List<SceneVertex>();
        var keptVertices = new List<int>();
        for (var s = 0; s < spans.Count; s++)
        {
            if (rows[s] != row)
            {
                continue;
            }

            for (var v = spans[s].FirstVertex; v < spans[s].FirstVertex + spans[s].VertexCount; v++)
            {
                map[v] = vertices.Count;
                vertices.Add(primitive.Vertices[v]);
                keptVertices.Add(v);
            }
        }

        var indices = new List<int>();
        var source = primitive.Indices;
        for (var i = 0; i + 2 < source.Count; i += 3)
        {
            if (rows[owners[source[i]]] == row)
            {
                indices.Add(map[source[i]]);
                indices.Add(map[source[i + 1]]);
                indices.Add(map[source[i + 2]]);
            }
        }

        var (faces, keptFaces, keptCorners) = PartFaces(primitive.Faces, owners, rows, row, map);
        var attributes = new List<SceneAttributeStream>(primitive.Attributes.Count);
        foreach (var stream in primitive.Attributes)
        {
            attributes.Add(stream.Domain switch
            {
                SceneAttributeDomain.Vertex => Slice(stream, keptVertices),
                SceneAttributeDomain.Face => Slice(stream, keptFaces),
                SceneAttributeDomain.FaceCorner => Slice(stream, keptCorners),
                _ => stream
            });
        }

        var points = primitive.PointIndices;
        return new ScenePrimitive(name, vertices, indices, materialIndex, primitive.ColorEncoding,
            extrasJson: primitive.ExtrasJson, normalMode: primitive.NormalMode)
        {
            Faces = faces,
            PointIndices = points is null
                ? null
                : new ScenePointIndices(points.PointCount, keptVertices.Select(vertex => points.Values[vertex]),
                    sourceDomainId: points.SourceDomainId),
            Attributes = attributes,
            Purpose = primitive.Purpose,
            NormalProvenance = primitive.NormalProvenance
        };
    }

    /// <summary>The faces of one row's part, and which source faces and corners it keeps.</summary>
    private static (SceneFaceList? Faces, List<int> KeptFaces, List<int> KeptCorners) PartFaces(SceneFaceList? source,
        int[] owners, IReadOnlyList<int> rows, int row, int[] map)
    {
        var keptFaces = new List<int>();
        var keptCorners = new List<int>();
        if (source is null)
        {
            return (null, keptFaces, keptCorners);
        }

        var sizes = new List<int>();
        var corners = new List<int>();
        var offset = 0;
        for (var f = 0; f < source.FaceCount; f++)
        {
            var size = source.FaceSizes[f];
            if (rows[owners[source.CornerIndices[offset]]] == row)
            {
                keptFaces.Add(f);
                sizes.Add(size);
                for (var c = offset; c < offset + size; c++)
                {
                    keptCorners.Add(c);
                    corners.Add(map[source.CornerIndices[c]]);
                }
            }

            offset += size;
        }

        return (new SceneFaceList(sizes, corners), keptFaces, keptCorners);
    }

    /// <summary>The tuples of a stream at the kept element ordinals, in their order, padding included.</summary>
    private static SceneAttributeStream Slice(SceneAttributeStream stream, List<int> kept)
    {
        var content = stream.CopyContent();
        var stride = stream.ByteStride;
        var data = new byte[kept.Count * stride];
        for (var i = 0; i < kept.Count; i++)
        {
            Buffer.BlockCopy(content, kept[i] * stride, data, i * stride, stride);
        }

        return new SceneAttributeStream(stream.Name, stream.Semantic, stream.Domain, stream.ComponentType,
            stream.Components, kept.Count, data, stream.Normalized, stream.ColorSpace, stream.ColorSpaceProvenance,
            stream.ColorSpaceEvidence, stride);
    }
}
