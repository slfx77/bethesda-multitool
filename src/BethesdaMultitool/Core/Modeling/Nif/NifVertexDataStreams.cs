using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Nif.Decoding;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     The decoded vertex streams of one BSVertexDataSSE or BSVertexData array (cut-2 packages K5 to K7), element-major,
///     in stored vertex order, and the rules both vertex decoders share: which streams the attribute bits allocate
///     (<see cref="Allocate" />), the skin-lane facts and bitangent vectors (<see cref="Complete" />), the dynamic
///     shape's positions, the finite-position refusal, the eye facts and the corrupt-input message. The element-by-element
///     decoder (<see cref="NifVertexDataTreeDecoder" />) and the packed one (<see cref="NifVertexDataPackedDecoder" />)
///     fill the same arrays, so the reader's output does not depend on which one ran.
/// </summary>
internal sealed class NifVertexDataStreams
{
    private NifVertexDataStreams(int count, bool fallout4, bool skinned)
    {
        Count = count;
        Fallout4 = fallout4;
        Skinned = skinned;
    }

    /// <summary>The vertex count.</summary>
    public int Count { get; }

    /// <summary>True at the Fallout 4 and Fallout 76 keys (BSVertexData), false at the Skyrim SE key.</summary>
    public bool Fallout4 { get; }

    /// <summary>True when the attributes carry the Skinned bit.</summary>
    public bool Skinned { get; }

    /// <summary>Three floats a vertex when the Vertex bit is set (a dynamic shape's come from its Vertices).</summary>
    public float[]? Positions { get; set; }

    /// <summary>The bitangent X a vertex when the Vertex and Tangents bits are both set.</summary>
    public float[]? BitangentX { get; private init; }

    /// <summary>Three floats a vertex when the Normals bit is set.</summary>
    public float[]? Normals { get; private init; }

    /// <summary>The bitangent Y and Z a vertex (the fourth bytes of the normal and tangent) for Normals.</summary>
    public float[]? BitangentYz { get; private init; }

    /// <summary>Three floats a vertex when the Normals and Tangents bits are both set.</summary>
    public float[]? Tangents { get; private init; }

    /// <summary>The bitangent vectors (X, then Y and Z) when tangents are stored; set by <see cref="Complete" />.</summary>
    public float[]? BitangentVectors { get; private set; }

    /// <summary>Two floats a vertex when the UVs bit is set.</summary>
    public float[]? TexCoords { get; private init; }

    /// <summary>Four RGBA bytes a vertex when the Vertex_Colors bit is set.</summary>
    public byte[]? Colors { get; private init; }

    /// <summary>The Eye Data float a vertex when the Eye_Data bit is set.</summary>
    public float[]? EyeData { get; private init; }

    /// <summary>Four weights a vertex for a skinned shape at the Fallout 4 key (the skin's lanes), else null.</summary>
    public float[]? LaneWeights { get; private init; }

    /// <summary>Four bone indices a vertex for a skinned shape at the Fallout 4 key, else null.</summary>
    public byte[]? LaneBones { get; private init; }

    /// <summary>The skin-lane facts; set by <see cref="Complete" />.</summary>
    public JsonObject SkinLanes { get; private set; } = new();

    /// <summary>The typed lanes (the Fallout 4 key's skinned shapes); set by <see cref="Complete" />.</summary>
    public NifVertexSkinLanes? Lanes { get; private set; }

    /// <summary>The field the positions came from: "Vertex Data", or "Vertices" for a dynamic shape.</summary>
    public string PositionField { get; set; } = "Vertex Data";

    /// <summary>
    ///     The streams the attribute bits name, allocated for <paramref name="count" /> vertices: positions for Vertex,
    ///     the bitangent X for Vertex and Tangents, normals and the bitangent Y and Z for Normals, tangents for Normals and
    ///     Tangents (nif.xml's 0x18), texture coordinates for UVs, colors for Vertex_Colors, eye data for Eye_Data, and the
    ///     lanes for Skinned at the Fallout 4 key.
    /// </summary>
    public static NifVertexDataStreams Allocate(int count, int attributes, bool fallout4)
    {
        var hasPosition = (attributes & BsVertexAttributes.Vertex) != 0;
        var hasBitangentX = hasPosition &&
                            (attributes & (BsVertexAttributes.Vertex | BsVertexAttributes.Tangents)) ==
                            (BsVertexAttributes.Vertex | BsVertexAttributes.Tangents);
        var hasNormal = (attributes & BsVertexAttributes.Normals) != 0;
        var hasTangent = (attributes & (BsVertexAttributes.Normals | BsVertexAttributes.Tangents)) ==
                         (BsVertexAttributes.Normals | BsVertexAttributes.Tangents);
        var skinned = (attributes & BsVertexAttributes.Skinned) != 0;
        return new NifVertexDataStreams(count, fallout4, skinned)
        {
            Positions = hasPosition ? new float[count * 3] : null,
            BitangentX = hasBitangentX ? new float[count] : null,
            Normals = hasNormal ? new float[count * 3] : null,
            BitangentYz = hasNormal ? new float[count * 2] : null,
            Tangents = hasTangent ? new float[count * 3] : null,
            TexCoords = (attributes & BsVertexAttributes.Uvs) != 0 ? new float[count * 2] : null,
            Colors = (attributes & BsVertexAttributes.VertexColors) != 0 ? new byte[count * 4] : null,
            EyeData = (attributes & BsVertexAttributes.EyeData) != 0 ? new float[count] : null,
            LaneWeights = fallout4 && skinned ? new float[count * 4] : null,
            LaneBones = fallout4 && skinned ? new byte[count * 4] : null
        };
    }

    /// <summary>
    ///     Records the skin-lane facts (the three weight counts the decoder kept) and the typed lanes, and builds the
    ///     bitangent vectors from the X and the Y and Z (a dynamic shape's X comes later, from its Vertices).
    /// </summary>
    public void Complete(int weightSumNotOne, int nonZeroSlot3, int nonFiniteWeights)
    {
        var skinRule = Fallout4
            ? "four half-float Bone Weights and four Bone Indices into the BSSkin::Instance's Bones per " +
              "vertex: the skin's influences when the shape links one (cut-2 package K6)"
            : "four half-float Bone Weights and four Bone Indices into the owning partition's bones " +
              "per vertex: kept as the NiSkinPartition block's native state; the skin is typed from " +
              "NiSkinData or the partitions";
        Lanes = LaneWeights is null ? null : new NifVertexSkinLanes(LaneWeights, LaneBones!);
        SkinLanes = Skinned
            ? new JsonObject
            {
                ["present"] = true,
                ["verticesWithWeightSumNotOne"] = weightSumNotOne,
                ["verticesWithFourthWeight"] = nonZeroSlot3,
                ["verticesWithNonFiniteWeights"] = nonFiniteWeights,
                ["rule"] = skinRule
            }
            : new JsonObject { ["present"] = false };
        if (Tangents is not null && BitangentX is not null)
        {
            BitangentVectors = Bitangents(BitangentX, BitangentYz!, Count);
        }
        else if (Tangents is not null)
        {
            // The Y and Z are kept until a dynamic shape supplies the X (ApplyDynamic).
            BitangentVectors = Bitangents(new float[Count], BitangentYz!, Count);
        }
    }

    /// <summary>
    ///     A BSDynamicTriShape's positions from its Vertices array (Vector4 per vertex; w is the bitangent X when the
    ///     descriptor stores tangents), which must hold one entry per stored vertex.
    /// </summary>
    public static void ApplyDynamic(NifDecodedBlock shape, NifVertexDataStreams streams, int vertexCount,
        JsonObject facts)
    {
        if (!shape.Root.TryGet("Vertices", out var value) ||
            value is not NifFloatArrayValue { ComponentsPerElement: 4 } dynamic)
        {
            throw Shape(shape, "Vertices", "a Vector4 array");
        }

        if (dynamic.Count != vertexCount)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"NIF block {shape.Index} ({shape.Type}) stores {dynamic.Count} dynamic Vertices for {vertexCount} " +
                $"stored vertices."));
        }

        var positions = new float[vertexCount * 3];
        for (var v = 0; v < vertexCount; v++)
        {
            positions[v * 3] = dynamic.Get(v, 0);
            positions[v * 3 + 1] = dynamic.Get(v, 1);
            positions[v * 3 + 2] = dynamic.Get(v, 2);
            if (streams.BitangentVectors is { } bitangents && streams.BitangentX is null)
            {
                bitangents[v * 3] = dynamic.Get(v, 3);
            }
        }

        facts["dynamic"] = new JsonObject
        {
            ["vertices"] = dynamic.Count,
            ["vertexDataStoresPositions"] = streams.Positions is not null,
            ["rule"] = "positions are the Vertices array's x, y and z (the rest shape the engine updates at run time); " +
                       "w is the bitangent X when the descriptor stores tangents (Assumed: nif.xml leaves w unnamed)"
        };
        streams.Positions = positions;
        streams.PositionField = "Vertices";
    }

    /// <summary>Throws for the first non-finite position (the existing corrupt-input rule).</summary>
    public static void RequireFinitePositions(NifDecodedBlock shape, NifDecodedBlock vertexBlock,
        NifVertexDataStreams streams)
    {
        var positions = streams.Positions!;
        for (var i = 0; i < positions.Length; i++)
        {
            if (!float.IsFinite(positions[i]))
            {
                var owner = string.Equals(streams.PositionField, "Vertices", StringComparison.Ordinal)
                    ? shape
                    : vertexBlock;
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"NIF block {owner.Index} ({owner.Type}), field '{streams.PositionField}' element {i / 3} " +
                    $"component {i % 3}: the value 0x{BitConverter.SingleToUInt32Bits(positions[i]):X8} is not " +
                    $"finite."));
            }
        }
    }

    /// <summary>The Eye Data facts: the count, up to 64 distinct finite values and the non-finite count.</summary>
    public static JsonObject EyeFacts(float[] eye)
    {
        var distinct = new SortedSet<float>();
        var nonFinite = 0;
        foreach (var value in eye)
        {
            if (!float.IsFinite(value))
            {
                nonFinite++;
            }
            else if (distinct.Count < NifModelNativeValues.MaximumInlineElements)
            {
                distinct.Add(value);
            }
        }

        return new JsonObject
        {
            ["vertices"] = eye.Length,
            ["distinctValues"] = new JsonArray(distinct.Select(value => (JsonNode?)NifModelNativeValues.Float(value))
                .ToArray()),
            ["nonFinite"] = nonFinite,
            ["rule"] = "the per-vertex Eye Data float (nif.xml VertexAttribute bit 8) has no Shared carrier and stays " +
                       "native state"
        };
    }

    /// <summary>The corrupt-input refusal naming the block, the field and (when known) the vertex.</summary>
    public static InvalidDataException Shape(NifDecodedBlock block, string field, string expected, int vertex = -1)
    {
        var where = vertex < 0
            ? $"'{field}'"
            : string.Create(CultureInfo.InvariantCulture, $"vertex {vertex} '{field}'");
        return new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
            $"NIF block {block.Index} ({block.Type}) did not decode {where} as {expected}."));
    }

    private static float[] Bitangents(float[] x, float[] yz, int count)
    {
        var result = new float[count * 3];
        for (var v = 0; v < count; v++)
        {
            result[v * 3] = x[v];
            result[v * 3 + 1] = yz[v * 2];
            result[v * 3 + 2] = yz[v * 2 + 1];
        }

        return result;
    }
}
