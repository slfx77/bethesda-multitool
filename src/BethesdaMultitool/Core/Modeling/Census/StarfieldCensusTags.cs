using System.Buffers.Binary;
using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling.Starfield;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>
///     The Starfield <c>.mesh</c> tagger (plan section 5.3): the gate-2 cover vocabulary of
///     <c>tools/scripts/gate2/starfield_mesh_probe.py</c> (<c>bucket_key</c> and <c>secondary_tags</c>), from the
///     reader's header and quantization rows, the typed normals and tangents (unnormalized Dec4 channels, the zero
///     sentinel kept), the typed color, bone and weight streams and the probe result. The cover cell's six dimensions are
///     tags <c>cell:version=</c>, <c>cell:weights=</c>, <c>cell:lods=</c>, <c>cell:colors=</c>, <c>cell:uv1=</c> and
///     <c>cell:meshlets=</c>, whose values joined with <c>|</c> in that order are the script's cell string.
/// </summary>
internal static class StarfieldCensusTags
{
    /// <summary>The header row kind.</summary>
    public const string HeaderKind = StarfieldMeshModelNativeState.HeaderKind;

    /// <summary>The quantization row kind.</summary>
    public const string QuantizationKind = StarfieldMeshModelNativeState.QuantizationKind;

    /// <summary>The script's near-zero bound on a decoded normal or tangent length.</summary>
    public const double NearZeroLength = 0.01;

    /// <summary>The cell dimensions in the script's order.</summary>
    public static readonly IReadOnlyList<string> CellDimensions = ["version", "weights", "lods", "colors", "uv1", "meshlets"];

    private const string ColorAttribute = StarfieldMeshModelGeometry.ColorAttribute;
    private const string BonePrefix = StarfieldMeshModelGeometry.BoneAttributePrefix;
    private const string WeightPrefix = StarfieldMeshModelGeometry.WeightAttributePrefix;

    /// <summary>Tags one read.</summary>
    /// <param name="document">The read's document.</param>
    /// <param name="probe">The probe result the read was selected with.</param>
    /// <returns>The tags and undecidable families.</returns>
    public static MeshCensusTagSet Tag(ModelDocument document, ModelProbeResult probe)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(probe);
        var tags = new MeshCensusTagSet();
        var header = MeshCensusJson.FirstRow(document, HeaderKind);
        if (header is null)
        {
            tags.MarkUndecidable([.. CellDimensions.Select(static d => MeshCensusTagFamily.CellPrefix + d)]);
            return tags;
        }

        var sections = SectionCounts(header);
        long Count(string name) => sections.GetValueOrDefault(name);
        var version = MeshCensusJson.Int64(header, "version") ?? 0;
        var weightsPerVertex = MeshCensusJson.Int64(header, "weightsPerVertex") ?? 0;
        var lods = header["lodIndexCounts"] is JsonArray lodCounts ? lodCounts.Count : 0;
        var tail = MeshCensusJson.Boolean(header, "meshletTail") ?? false;
        var vertexCount = MeshCensusJson.Int64(header, "vertexCount") ?? 0;
        Cell(tags, "version", "v" + version.ToString(CultureInfo.InvariantCulture));
        Cell(tags, "weights", "w" + weightsPerVertex.ToString(CultureInfo.InvariantCulture));
        Cell(tags, "lods", "lod" + lods.ToString(CultureInfo.InvariantCulture));
        Cell(tags, "colors", Count("colors") > 0 ? "col" : "nocol");
        Cell(tags, "uv1", Count("uv1") > 0 ? "uv1" : "nouv1");
        Cell(tags, "meshlets", "m" + (tail ? MeshletBucket(Count("meshlets")) : "absent"));

        foreach (var name in new[] { "uv0", "normals", "tangents" })
        {
            if (Count(name) == 0)
            {
                tags.Add(name + ":absent");
            }
        }

        WCodes(tags, header, "normalW", Count("normals"));
        WCodes(tags, header, "tangentW", Count("tangents"));
        if ((MeshCensusJson.Int64(header, "unusedVertices") ?? 0) > 0)
        {
            tags.Add("unusedVertices");
        }

        if ((MeshCensusJson.Int64(header, "uv0NonFinite") ?? 0) > 0)
        {
            tags.Add("uv0NonFinite");
        }

        if ((MeshCensusJson.Int64(header, "uv1NonFinite") ?? 0) > 0)
        {
            tags.Add("uv1NonFinite");
        }

        if (MeshCensusJson.Int64(MeshCensusJson.FirstRow(document, QuantizationKind), "quantizedMaxAbs") == 32767)
        {
            tags.Add("qMaxAbs=32767");
        }

        if (header.TryGetPropertyValue("scale", out var scaleNode) && MeshCensusJson.TryGetSingle(scaleNode, out var scale))
        {
            if (!IsPowerOfTwo(scale))
            {
                tags.Add("scaleNotPowerOfTwo");
            }
        }
        else
        {
            tags.MarkUndecidable("scaleNotPowerOfTwo");
        }

        if (probe.Confidence == ModelProbeConfidence.Tentative && probe.Evidence is { } evidence)
        {
            tags.Add("probe:Tentative:" + (ReachedVertexCount(evidence.Description)
                ? "afterVertexCount"
                : "beforeVertexCount"));
        }

        var primitive = MainPrimitive(document);
        NearZeroTags(tags, primitive, Count("normals"), Count("tangents"));
        StreamTags(tags, primitive, Count("colors"), Count("weights"), weightsPerVertex, vertexCount);
        return tags;
    }

    /// <summary>The script's <c>meshlet_bucket</c>.</summary>
    /// <param name="count">The meshlet count.</param>
    /// <returns>The bucket name.</returns>
    public static string MeshletBucket(long count)
    {
        return count switch
        {
            0 => "0",
            1 => "1",
            <= 4 => "2-4",
            <= 16 => "5-16",
            <= 64 => "17-64",
            <= 256 => "65-256",
            _ => "257+"
        };
    }

    /// <summary>
    ///     The script's power-of-two test: a positive scale equal to 2 raised to its rounded base-2 logarithm (Python's
    ///     <c>round</c> rounds half to even, as <see cref="Math.Round(double)" /> does).
    /// </summary>
    /// <param name="scale">The stored scale.</param>
    /// <returns>Whether it is a power of two.</returns>
    public static bool IsPowerOfTwo(float scale)
    {
        double value = scale;
        if (!(value > 0) || !double.IsFinite(value))
        {
            return false;
        }

        return Math.Pow(2, Math.Round(Math.Log2(value))) == value;
    }

    /// <summary>
    ///     Whether a Tentative probe's walk validated the vertex count: the evidence names the vertex count exactly then
    ///     (<c>Starfield .mesh v2, 1234 vertices, ...</c>), the script's <c>afterVertexCount</c> stage.
    /// </summary>
    /// <param name="evidence">The probe's evidence description.</param>
    /// <returns>Whether the stage is after the vertex count.</returns>
    public static bool ReachedVertexCount(string evidence)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        var parts = evidence.Split(", ");
        return parts.Length > 1 && parts[1].EndsWith(" vertices", StringComparison.Ordinal) &&
               long.TryParse(parts[1].AsSpan(0, parts[1].Length - " vertices".Length), NumberStyles.None,
                   CultureInfo.InvariantCulture, out _);
    }

    /// <summary>Adds one cell dimension tag.</summary>
    private static void Cell(MeshCensusTagSet tags, string dimension, string value)
    {
        tags.Add(MeshCensusTagFamily.CellPrefix + dimension + "=" + value);
    }

    /// <summary>The header row's section counts by name (a missing section counts 0).</summary>
    private static Dictionary<string, long> SectionCounts(JsonObject header)
    {
        var counts = new Dictionary<string, long>(StringComparer.Ordinal);
        if (header["sections"] is JsonArray sections)
        {
            foreach (var section in sections)
            {
                if (MeshCensusJson.String(section, "name") is { } name &&
                    MeshCensusJson.Int64(section, "count") is { } count)
                {
                    counts[name] = count;
                }
            }
        }

        return counts;
    }

    /// <summary><c>normalW:&lt;codes&gt;</c> or <c>tangentW:&lt;codes&gt;</c>: the 2-bit W codes the stream carries, ascending.</summary>
    private static void WCodes(MeshCensusTagSet tags, JsonObject header, string name, long streamCount)
    {
        if (streamCount == 0)
        {
            return;
        }

        if (header[name] is not JsonArray counts || counts.Count != 4)
        {
            tags.MarkUndecidable(name);
            return;
        }

        var codes = string.Empty;
        for (var code = 0; code < 4; code++)
        {
            if ((MeshCensusJson.TryGetInt64(counts[code], out var count) ? count : 0) > 0)
            {
                codes += code.ToString(CultureInfo.InvariantCulture);
            }
        }

        tags.Add(name + ":" + codes);
    }

    /// <summary>
    ///     <c>normalSentinel</c> and <c>tangentSentinel</c>, the script's <c>normalNearZero</c> and <c>tangentNearZero</c>:
    ///     a decoded normal or tangent direction shorter than <see cref="NearZeroLength" />. The script decodes in binary64
    ///     and the reader in binary32; the Dec4 lattice has no length within 1e-4 of the bound, so the two agree. The
    ///     reader's own <c>dec4-sentinels</c> row counts only the exact zero code (511, 511, 511), a strict subset, and is
    ///     not what decides.
    /// </summary>
    private static void NearZeroTags(MeshCensusTagSet tags, ScenePrimitive? primitive, long normals, long tangents)
    {
        if (normals > 0)
        {
            if (primitive is null)
            {
                tags.MarkUndecidable("normalSentinel");
            }
            else if (primitive.Vertices.Any(static vertex => IsNearZero(vertex.Normal.X, vertex.Normal.Y,
                         vertex.Normal.Z)))
            {
                tags.Add("normalSentinel");
            }
        }

        if (tangents > 0)
        {
            if (primitive?.Tangents is not { } values)
            {
                tags.MarkUndecidable("tangentSentinel");
            }
            else if (values.Values.Any(static tangent => IsNearZero(tangent.X, tangent.Y, tangent.Z)))
            {
                tags.Add("tangentSentinel");
            }
        }
    }

    /// <summary>The script's near-zero test: the Euclidean length in binary64 below <see cref="NearZeroLength" />.</summary>
    /// <param name="x">The first channel.</param>
    /// <param name="y">The second channel.</param>
    /// <param name="z">The third channel.</param>
    /// <returns>Whether the direction is near zero.</returns>
    public static bool IsNearZero(double x, double y, double z)
    {
        return Math.Sqrt(x * x + y * y + z * z) < NearZeroLength;
    }

    /// <summary>The main primitive (the first primitive of the first mesh), or null when the document has none.</summary>
    private static ScenePrimitive? MainPrimitive(ModelDocument document)
    {
        return document.Meshes.Count > 0 && document.Meshes[0].Primitives.Count > 0
            ? document.Meshes[0].Primitives[0]
            : null;
    }

    /// <summary>
    ///     The typed-stream tags: <c>colorAlpha&lt;255</c> and <c>colorNotAllSaturated</c> from <c>starfield.color</c> (the
    ///     script's saturated fraction rounded to four decimals below 1), <c>weightSum!=65535</c> and
    ///     <c>duplicateNonzeroBone</c> from the <c>starfield.bone.k</c> and <c>starfield.weight.k</c> streams.
    /// </summary>
    private static void StreamTags(MeshCensusTagSet tags, ScenePrimitive? primitive, long colors, long weights,
        long weightsPerVertex, long vertexCount)
    {
        if (colors > 0)
        {
            ColorTags(tags, primitive?.Attributes.FirstOrDefault(static a =>
                string.Equals(a.Name, ColorAttribute, StringComparison.Ordinal)));
        }

        if (weights > 0 && weightsPerVertex > 0)
        {
            WeightTags(tags, primitive, (int)weightsPerVertex, vertexCount);
        }
    }

    /// <summary>The color tags (see <see cref="StreamTags" />).</summary>
    private static void ColorTags(MeshCensusTagSet tags, SceneAttributeStream? attribute)
    {
        if (attribute is null || attribute.Components != 4 || attribute.ComponentByteSize != 1)
        {
            tags.MarkUndecidable("colorAlpha<255", "colorNotAllSaturated");
            return;
        }

        var content = attribute.CopyContent();
        long saturated = 0;
        var vertices = content.Length / 4;
        var alphaBelow255 = false;
        for (var vertex = 0; vertex < vertices; vertex++)
        {
            var color = content.AsSpan(vertex * 4, 4);
            if (color[3] != 255)
            {
                alphaBelow255 = true;
            }

            if (IsSaturated(color[0]) && IsSaturated(color[1]) && IsSaturated(color[2]))
            {
                saturated++;
            }
        }

        if (alphaBelow255)
        {
            tags.Add("colorAlpha<255");
        }

        if (vertices > 0 && RoundsBelowOne(saturated, vertices))
        {
            tags.Add("colorNotAllSaturated");
        }
    }

    /// <summary>
    ///     Whether <c>round(saturated / vertices, 4) &lt; 1</c> in Python: the fraction lies below 0.99995. The exact tie
    ///     (20,000 x saturated = 19,999 x vertices) rounds up, because the double nearest 0.99995 lies above it
    ///     (0.99995000000000000551...).
    /// </summary>
    /// <param name="saturated">The vertices whose three color channels are each 0 or 255.</param>
    /// <param name="vertices">The vertex count (positive).</param>
    /// <returns>Whether the script tags the file.</returns>
    public static bool RoundsBelowOne(long saturated, long vertices)
    {
        return 20000 * saturated < 19999 * vertices;
    }

    /// <summary>A color channel at either end of its range.</summary>
    private static bool IsSaturated(byte channel)
    {
        return channel is 0 or 255;
    }

    /// <summary>The weight tags (see <see cref="StreamTags" />).</summary>
    private static void WeightTags(MeshCensusTagSet tags, ScenePrimitive? primitive, int slots, long vertexCount)
    {
        var bones = new byte[slots][];
        var weights = new byte[slots][];
        for (var slot = 0; slot < slots; slot++)
        {
            var bone = Attribute(primitive, BonePrefix + slot.ToString(CultureInfo.InvariantCulture));
            var weight = Attribute(primitive, WeightPrefix + slot.ToString(CultureInfo.InvariantCulture));
            if (bone is null || weight is null || bone.Length != weight.Length || bone.Length != 2 * vertexCount)
            {
                tags.MarkUndecidable("weightSum!", "duplicateNonzeroBone");
                return;
            }

            bones[slot] = bone;
            weights[slot] = weight;
        }

        long exact = 0;
        var duplicate = false;
        for (var vertex = 0; vertex < vertexCount; vertex++)
        {
            long sum = 0;
            for (var a = 0; a < slots; a++)
            {
                var weightA = BinaryPrimitives.ReadUInt16LittleEndian(weights[a].AsSpan(vertex * 2));
                sum += weightA;
                if (weightA == 0)
                {
                    continue;
                }

                var boneA = BinaryPrimitives.ReadUInt16LittleEndian(bones[a].AsSpan(vertex * 2));
                for (var b = a + 1; b < slots; b++)
                {
                    if (BinaryPrimitives.ReadUInt16LittleEndian(weights[b].AsSpan(vertex * 2)) != 0 &&
                        BinaryPrimitives.ReadUInt16LittleEndian(bones[b].AsSpan(vertex * 2)) == boneA)
                    {
                        duplicate = true;
                    }
                }
            }

            if (sum == 65535)
            {
                exact++;
            }
        }

        if (exact != vertexCount)
        {
            tags.Add("weightSum!=65535");
        }

        if (duplicate)
        {
            tags.Add("duplicateNonzeroBone");
        }
    }

    /// <summary>The bytes of a named primitive attribute, or null.</summary>
    private static byte[]? Attribute(ScenePrimitive? primitive, string name)
    {
        return primitive?.Attributes.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.Ordinal))
            ?.CopyContent();
    }
}
