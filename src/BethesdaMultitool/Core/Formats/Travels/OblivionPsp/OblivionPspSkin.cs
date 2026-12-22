using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.RenderWare;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     The skin of an Oblivion PSP geometry: RenderWare's skin plugin <c>0x116</c>, four weights a vertex. Little-endian.
/// </summary>
/// <remarks>
///     Layout: u8 bone count, u8 used bone count, u8 most weights, u8 pad; the used bones' bytes; four u8 bone indices a
///     vertex; four f32 weights a vertex; one 4 x 4 f32 matrix a bone, taking a vertex to the bone's own space (row
///     vectors); a 12-byte tail that is not read. The matrices' fourth column is stored as words that are no part of the
///     matrix, so it is set to 0, 0, 0, 1. Measured over the six builds' 467 skins
///     (TestOutput/mobile-20261111/PSP-ACTORS/stage2/pose_check.py and edge.py): a bone's matrix times its frame's
///     matrix is the identity within 0.001, each vertex's weights sum to 1 within 0.000001, and no vertex names a bone twice.
/// </remarks>
/// <param name="InverseBinds">One matrix a bone, in hierarchy order.</param>
/// <param name="Bones">Four bone indices a vertex; 0 where the weight is 0.</param>
/// <param name="Weights">Four weights a vertex.</param>
internal sealed record OblivionPspSkin(
    IReadOnlyList<Matrix4x4> InverseBinds,
    IReadOnlyList<int> Bones,
    IReadOnlyList<float> Weights)
{
    /// <summary>The weights stored for a vertex.</summary>
    public const int WeightsPerVertex = 4;

    private const int HeadLength = 4;
    private const int MatrixLength = 16 * sizeof(float);
    private const int TailLength = 12;
    private const float WeightTolerance = 0.0001f;

    /// <summary>Reads a geometry's skin.</summary>
    /// <param name="geometry">The geometry.</param>
    /// <param name="error">Why there is none, or null.</param>
    /// <returns>The skin, or null.</returns>
    public static OblivionPspSkin? TryRead(RwClumpGeometry geometry, out string? error)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        var plugin = geometry.Extensions.FirstOrDefault(static candidate => candidate.Type == RwChunk.SkinPlugin);
        if (plugin is null)
        {
            error = "The geometry holds no skin.";
            return null;
        }

        var body = plugin.Payload.Span;
        var vertices = geometry.Geometry.Positions.Length;
        var bones = body.Length < HeadLength ? 0 : body[0];
        var indicesAt = body.Length < HeadLength ? 0 : HeadLength + body[1];
        var weightsAt = indicesAt + (long)vertices * WeightsPerVertex;
        var matricesAt = weightsAt + (long)vertices * WeightsPerVertex * sizeof(float);
        if (bones == 0 || matricesAt + (long)bones * MatrixLength + TailLength != body.Length)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"The skin's {body.Length} bytes do not hold {bones} bones and {vertices} vertices.");
            return null;
        }

        var indices = new int[vertices * WeightsPerVertex];
        var weights = new float[indices.Length];
        for (var vertex = 0; vertex < vertices; vertex++)
        {
            var sum = 0f;
            for (var slot = vertex * WeightsPerVertex; slot < (vertex + 1) * WeightsPerVertex; slot++)
            {
                var weight = F32(body, (int)weightsAt + slot * sizeof(float));
                var bone = body[indicesAt + slot];
                if (!float.IsFinite(weight) || weight < 0 || (weight > 0 && bone >= bones))
                {
                    error = string.Create(CultureInfo.InvariantCulture,
                        $"Vertex {vertex} has the weight {weight} on bone {bone} of {bones}.");
                    return null;
                }

                weights[slot] = weight;
                indices[slot] = weight > 0 ? bone : 0;
                sum += weight;
            }

            if (MathF.Abs(sum - 1) > WeightTolerance)
            {
                error = string.Create(CultureInfo.InvariantCulture, $"The weights of vertex {vertex} sum to {sum}.");
                return null;
            }
        }

        var matrices = new Matrix4x4[bones];
        for (var bone = 0; bone < bones; bone++)
        {
            var at = (int)matricesAt + bone * MatrixLength;
            var matrix = new Matrix4x4(
                F32(body, at), F32(body, at + 4), F32(body, at + 8), 0,
                F32(body, at + 16), F32(body, at + 20), F32(body, at + 24), 0,
                F32(body, at + 32), F32(body, at + 36), F32(body, at + 40), 0,
                F32(body, at + 48), F32(body, at + 52), F32(body, at + 56), 1);
            if (!float.IsFinite(matrix.GetDeterminant()) || !float.IsFinite(matrix.Translation.LengthSquared()))
            {
                error = string.Create(CultureInfo.InvariantCulture, $"The matrix of bone {bone} is not finite.");
                return null;
            }

            matrices[bone] = matrix;
        }

        error = null;
        return new OblivionPspSkin(Array.AsReadOnly(matrices), Array.AsReadOnly(indices), Array.AsReadOnly(weights));
    }

    private static float F32(ReadOnlySpan<byte> body, int offset) =>
        BinaryPrimitives.ReadSingleLittleEndian(body[offset..]);
}
