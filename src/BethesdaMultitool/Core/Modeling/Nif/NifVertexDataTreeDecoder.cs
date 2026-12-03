using BethesdaMultitool.Core.Formats.Nif.Decoding;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     Decodes a BSVertexDataSSE or (Fallout 4, Fallout 76) BSVertexData array vertex by vertex from its decoded value
///     tree (cut-2 packages K5 to K7; the rules are <see cref="NifSkyrimSeShapeData" />'s type remarks). It reads an
///     array the walker did not pack (one element, or a run the walker decoded element by element) and is the oracle the
///     packed decoder (<see cref="NifVertexDataPackedDecoder" />) is tested against. Moved unchanged from
///     <see cref="NifSkyrimSeShapeData" />, with the streams allocated and completed by <see cref="NifVertexDataStreams" />.
/// </summary>
internal static class NifVertexDataTreeDecoder
{
    /// <summary>
    ///     Decodes every vertex of the array; at the Fallout 4 key a skinned shape's lanes are kept for its BSSkin skin.
    /// </summary>
    /// <param name="block">The block holding the array (named by the corrupt-input refusals).</param>
    /// <param name="vertexData">The array.</param>
    /// <param name="attributes">The descriptor's attribute bits.</param>
    /// <param name="fallout4">True at the Fallout 4 and Fallout 76 keys.</param>
    /// <param name="cancellationToken">Observed per 4096 vertices.</param>
    /// <exception cref="InvalidDataException">A field the attributes name did not decode as expected.</exception>
    public static NifVertexDataStreams Decode(NifDecodedBlock block, NifArrayValue vertexData, int attributes,
        bool fallout4, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(block);
        ArgumentNullException.ThrowIfNull(vertexData);
        var count = vertexData.Count;
        var streams = NifVertexDataStreams.Allocate(count, attributes, fallout4);
        var positions = streams.Positions;
        var bitangentX = streams.BitangentX;
        var normals = streams.Normals;
        var bitangentYz = streams.BitangentYz;
        var tangents = streams.Tangents;
        var texCoords = streams.TexCoords;
        var colors = streams.Colors;
        var eye = streams.EyeData;
        var skinned = streams.Skinned;
        var laneWeights = streams.LaneWeights;
        var laneBones = streams.LaneBones;
        int weightSumNotOne = 0, nonZeroSlot3 = 0, nonFiniteWeights = 0;
        for (var v = 0; v < count; v++)
        {
            if ((v & 4095) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            if (vertexData.Items[v] is not NifStructValue vertex)
            {
                throw NifVertexDataStreams.Shape(block, "Vertex Data", "BSVertexDataSSE structs", v);
            }

            if (positions is not null)
            {
                Vector3Bits(block, vertex, "Vertex", v, positions);
            }

            if (bitangentX is not null)
            {
                bitangentX[v] = Scalar(block, vertex, "Bitangent X", v);
            }

            if (texCoords is not null)
            {
                var uv = StructField(block, vertex, "UV", v);
                texCoords[v * 2] = Half(block, uv, "u", v);
                texCoords[v * 2 + 1] = Half(block, uv, "v", v);
            }

            if (normals is not null)
            {
                ByteTriple(block, vertex, "Normal", v, normals);
                bitangentYz![v * 2] = BsVertexColumns.Unit(ByteField(block, vertex, "Bitangent Y", v));
            }

            if (tangents is not null)
            {
                ByteTriple(block, vertex, "Tangent", v, tangents);
                bitangentYz![v * 2 + 1] = BsVertexColumns.Unit(ByteField(block, vertex, "Bitangent Z", v));
            }

            if (colors is not null)
            {
                var color = StructField(block, vertex, "Vertex Colors", v);
                colors[v * 4] = ByteField(block, color, "r", v);
                colors[v * 4 + 1] = ByteField(block, color, "g", v);
                colors[v * 4 + 2] = ByteField(block, color, "b", v);
                colors[v * 4 + 3] = ByteField(block, color, "a", v);
            }

            if (skinned)
            {
                var (sum, slot3, finite) = Weights(block, vertex, v, laneWeights, laneBones);
                weightSumNotOne += Math.Abs(sum - 1f) > 1e-3f ? 1 : 0;
                nonZeroSlot3 += slot3 ? 1 : 0;
                nonFiniteWeights += finite ? 0 : 1;
            }

            if (eye is not null)
            {
                eye[v] = FloatField(block, vertex, "Eye Data", v);
            }
        }

        streams.Complete(weightSumNotOne, nonZeroSlot3, nonFiniteWeights);
        return streams;
    }

    private static (float Sum, bool Slot3, bool Finite) Weights(NifDecodedBlock block, NifStructValue vertex, int v,
        float[]? laneWeights, byte[]? laneBones)
    {
        if (!vertex.TryGet("Bone Weights", out var value) || value is not NifArrayValue { Count: 4 } weights)
        {
            throw NifVertexDataStreams.Shape(block, "Vertex Data", "four Bone Weights", v);
        }

        if (!vertex.TryGet("Bone Indices", out var indices) || indices is not NifByteArrayValue { Count: 4 } bones)
        {
            throw NifVertexDataStreams.Shape(block, "Vertex Data", "four Bone Indices", v);
        }

        if (laneBones is not null)
        {
            bones.Bytes.Span.CopyTo(laneBones.AsSpan(v * 4, 4));
        }

        var sum = 0f;
        var finite = true;
        var slot3 = false;
        for (var k = 0; k < 4; k++)
        {
            if (weights.Items[k] is not NifHalfFloatValue half)
            {
                throw NifVertexDataStreams.Shape(block, "Vertex Data", "half-float Bone Weights", v);
            }

            var weight = half.ToSingle();
            if (laneWeights is not null)
            {
                laneWeights[v * 4 + k] = weight;
            }

            finite &= float.IsFinite(weight);
            sum += weight;
            slot3 |= k == 3 && weight != 0f;
        }

        return (sum, slot3, finite);
    }

    /// <summary>
    ///     A position: a Vector3 of floats, or (Fallout 4, Full_Precision clear) a HalfVector3 widened exactly; the decoder
    ///     chose the struct by the descriptor's bits.
    /// </summary>
    private static void Vector3Bits(NifDecodedBlock block, NifStructValue vertex, string field, int v, float[] target)
    {
        var vector = StructField(block, vertex, field, v);
        target[v * 3] = Scalar(block, vector, "x", v);
        target[v * 3 + 1] = Scalar(block, vector, "y", v);
        target[v * 3 + 2] = Scalar(block, vector, "z", v);
    }

    /// <summary>A float, or a half float widened exactly (BSVertexData's half-precision position and bitangent X).</summary>
    private static float Scalar(NifDecodedBlock block, NifStructValue owner, string field, int v)
    {
        return owner.TryGet(field, out var value)
            ? value switch
            {
                NifFloatValue single => single.Value,
                NifHalfFloatValue half => half.ToSingle(),
                _ => throw NifVertexDataStreams.Shape(block, field, "a float or half float", v)
            }
            : throw NifVertexDataStreams.Shape(block, field, "a float or half float", v);
    }

    private static void ByteTriple(NifDecodedBlock block, NifStructValue vertex, string field, int v, float[] target)
    {
        var vector = StructField(block, vertex, field, v);
        target[v * 3] = BsVertexColumns.Unit(ByteField(block, vector, "x", v));
        target[v * 3 + 1] = BsVertexColumns.Unit(ByteField(block, vector, "y", v));
        target[v * 3 + 2] = BsVertexColumns.Unit(ByteField(block, vector, "z", v));
    }

    private static NifStructValue StructField(NifDecodedBlock block, NifStructValue owner, string field, int v)
    {
        return owner.TryGet(field, out var value) && value is NifStructValue result
            ? result
            : throw NifVertexDataStreams.Shape(block, field, "a struct", v);
    }

    private static float FloatField(NifDecodedBlock block, NifStructValue owner, string field, int v)
    {
        return owner.TryGet(field, out var value) && value is NifFloatValue single
            ? single.Value
            : throw NifVertexDataStreams.Shape(block, field, "a float", v);
    }

    private static float Half(NifDecodedBlock block, NifStructValue owner, string field, int v)
    {
        return owner.TryGet(field, out var value) && value is NifHalfFloatValue half
            ? half.ToSingle()
            : throw NifVertexDataStreams.Shape(block, field, "a half float", v);
    }

    private static byte ByteField(NifDecodedBlock block, NifStructValue owner, string field, int v)
    {
        return owner.TryGet(field, out var value) && value is NifIntegerValue { ByteWidth: 1 } integer
            ? (byte)integer.RawBits
            : throw NifVertexDataStreams.Shape(block, field, "a byte", v);
    }
}
