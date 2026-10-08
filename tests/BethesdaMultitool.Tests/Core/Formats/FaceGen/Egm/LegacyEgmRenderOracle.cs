using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Tests.Core.Formats.FaceGen.Egm;

/// <summary>
///     A frozen, test-only copy of the EGM path the product retired in P71: <c>EgmParser.Parse</c>, <c>EgmMorph</c> and the
///     <c>FaceGenMeshMorpher</c> arithmetic (<c>ComputeAccumulatedDeltas</c> and the in-place <c>Apply</c>) exactly as
///     they stood at 3eb36c6b, with only the type names and braces changed. Nothing in the product calls it.
/// </summary>
/// <remarks>
///     It is the bit-pattern oracle for <c>EgmLegacyRenderAdapter</c>. It deliberately keeps the retired parser's
///     permissive reading (no exact-length check, any scale, a zero vertex count), so the failure-reporting controls can
///     show which inputs the strict path now refuses that the retired path accepted. Do not "fix" it.
/// </remarks>
internal static class LegacyEgmRenderOracle
{
    private const string ExpectedMagic = "FREGM002";
    private const int HeaderSize = 64;

    /// <summary>Parses the retired way: null for a short header, a wrong magic or a mode that runs past the end.</summary>
    /// <param name="data">The encoded bytes.</param>
    /// <returns>The permissive parse, or null.</returns>
    internal static Document? Parse(byte[] data)
    {
        if (data.Length < HeaderSize)
        {
            return null;
        }

        var magic = Encoding.ASCII.GetString(data, 0, 8);
        if (magic != ExpectedMagic)
        {
            return null;
        }

        var vertexCount = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(8));
        var symCount = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(12));
        var asymCount = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(16));

        var offset = HeaderSize;
        var symmetricMorphs = new Morph[symCount];
        for (var i = 0; i < symCount; i++)
        {
            var morph = ReadMorph(data, ref offset, vertexCount);
            if (morph == null)
            {
                return null;
            }
            symmetricMorphs[i] = morph;
        }

        var asymmetricMorphs = new Morph[asymCount];
        for (var i = 0; i < asymCount; i++)
        {
            var morph = ReadMorph(data, ref offset, vertexCount);
            if (morph == null)
            {
                return null;
            }
            asymmetricMorphs[i] = morph;
        }

        return new Document(vertexCount, symmetricMorphs, asymmetricMorphs);
    }

    /// <summary>The retired pre-skin evaluator: a zeroed buffer, then null unless a component exceeds 1e-9.</summary>
    /// <param name="egm">A permissive parse.</param>
    /// <param name="symmetricCoeffs">Symmetric coefficients, or null.</param>
    /// <param name="asymmetricCoeffs">Asymmetric coefficients, or null.</param>
    /// <param name="nifVertexCount">The destination vertex count.</param>
    /// <returns>The accumulated displacements, or null.</returns>
    internal static float[]? ComputeAccumulatedDeltas(Document egm, float[]? symmetricCoeffs, float[]? asymmetricCoeffs,
        int nifVertexCount)
    {
        var vertexCount = Math.Min(nifVertexCount, egm.VertexCount);
        if (vertexCount <= 0)
        {
            return null;
        }

        var deltas = new float[vertexCount * 3];
        AccumulateDeltas(deltas, egm, symmetricCoeffs, asymmetricCoeffs, vertexCount);

        for (var i = 0; i < deltas.Length; i++)
        {
            if (MathF.Abs(deltas[i]) > 1e-9f)
            {
                return deltas;
            }
        }

        return null;
    }

    /// <summary>The retired in-place evaluator of <c>FaceGenMeshMorpher.Apply</c>, without the submesh selection.</summary>
    /// <param name="positions">The part's positions, updated in place.</param>
    /// <param name="egm">A permissive parse.</param>
    /// <param name="symmetricCoeffs">Symmetric coefficients, or null.</param>
    /// <param name="asymmetricCoeffs">Asymmetric coefficients, or null.</param>
    /// <param name="destinationVertexCount">The part's vertex count.</param>
    internal static void ApplyInPlace(float[] positions, Document egm, float[]? symmetricCoeffs,
        float[]? asymmetricCoeffs, int destinationVertexCount)
    {
        var vertexCount = Math.Min(destinationVertexCount, egm.VertexCount);
        AccumulateDeltas(positions, egm, symmetricCoeffs, asymmetricCoeffs, vertexCount);
    }

    private static void AccumulateDeltas(float[] target, Document egm, float[]? symmetricCoeffs,
        float[]? asymmetricCoeffs, int vertexCount)
    {
        if (symmetricCoeffs != null)
        {
            var count = Math.Min(symmetricCoeffs.Length, egm.SymmetricMorphs.Length);
            for (var m = 0; m < count; m++)
            {
                var coeff = symmetricCoeffs[m];
                if (MathF.Abs(coeff) < 1e-7f)
                {
                    continue;
                }

                AddScaledDeltas(target, egm.SymmetricMorphs[m], coeff, vertexCount);
            }
        }

        if (asymmetricCoeffs != null)
        {
            var count = Math.Min(asymmetricCoeffs.Length, egm.AsymmetricMorphs.Length);
            for (var m = 0; m < count; m++)
            {
                var coeff = asymmetricCoeffs[m];
                if (MathF.Abs(coeff) < 1e-7f)
                {
                    continue;
                }

                AddScaledDeltas(target, egm.AsymmetricMorphs[m], coeff, vertexCount);
            }
        }
    }

    private static void AddScaledDeltas(float[] target, Morph morph, float coefficient, int vertexCount)
    {
        var scale = morph.Scale * coefficient;
        var deltas = morph.Deltas;

        for (var v = 0; v < vertexCount; v++)
        {
            var pi = v * 3;
            target[pi] += deltas[pi] * scale;
            target[pi + 1] += deltas[pi + 1] * scale;
            target[pi + 2] += deltas[pi + 2] * scale;
        }
    }

    private static Morph? ReadMorph(byte[] data, ref int offset, int vertexCount)
    {
        if (offset + 4 > data.Length)
        {
            return null;
        }
        var scale = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(offset));
        offset += 4;

        var deltaSize = vertexCount * 6;
        if (offset + deltaSize > data.Length)
        {
            return null;
        }

        var deltas = new short[vertexCount * 3];
        for (var v = 0; v < vertexCount; v++)
        {
            var baseIdx = v * 3;
            var baseOff = offset + v * 6;
            deltas[baseIdx] = BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(baseOff));
            deltas[baseIdx + 1] = BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(baseOff + 2));
            deltas[baseIdx + 2] = BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(baseOff + 4));
        }

        offset += deltaSize;
        return new Morph(scale, deltas);
    }

    /// <summary>One retired morph basis: a scale and interleaved int16 XYZ deltas.</summary>
    /// <param name="Scale">The float32 multiplier.</param>
    /// <param name="Deltas">Interleaved int16 deltas, vertex count times three.</param>
    internal sealed record Morph(float Scale, short[] Deltas);

    /// <summary>One retired permissive parse.</summary>
    /// <param name="VertexCount">The header's vertex count, read as a signed int.</param>
    /// <param name="SymmetricMorphs">The symmetric family.</param>
    /// <param name="AsymmetricMorphs">The asymmetric family.</param>
    internal sealed record Document(int VertexCount, Morph[] SymmetricMorphs, Morph[] AsymmetricMorphs);
}
