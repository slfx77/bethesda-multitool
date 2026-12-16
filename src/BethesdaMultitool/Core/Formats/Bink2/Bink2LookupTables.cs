// ORIGINAL CLEAN-ROOM IMPLEMENTATION.
//
// Written from docs/formats/bink2.md, sections 8 and 10.
// The specification is our own reading of the decoder library the games ship (bink2w64.dll of
// Fallout 76). No FFmpeg, libav or other third-party Bink code was consulted.

namespace BethesdaMultitool.Core.Formats.Bink2;

/// <summary>
///     Tables built once from <see cref="Bink2Tables" /> for fast reading: code lookups by the next bits,
///     and the coefficient weights of every quantizer in coding order.
/// </summary>
internal static class Bink2LookupTables
{
    /// <summary>Bits that index a run code lookup.</summary>
    internal const int RunCodeBits = 9;

    /// <summary>Bits that index the vector code lookup.</summary>
    internal const int VectorCodeBits = 7;

    /// <summary>Added to a vector difference in its lookup entry, to keep the entry positive.</summary>
    internal const int VectorBias = 7;

    /// <summary>Number of coefficients in a block.</summary>
    internal const int BlockSize = 64;

    /// <summary>Run codes of the first table: the code in bits 4 and up, its length in bits 0 to 3.</summary>
    internal static ushort[] FirstRuns { get; } = BuildLookup(Bink2Tables.FirstRunCodes, RunCodeBits);

    /// <summary>Run codes of the second table, stored like those of the first.</summary>
    internal static ushort[] SecondRuns { get; } = BuildLookup(Bink2Tables.SecondRunCodes, RunCodeBits);

    /// <summary>
    ///     Short vector codes: the difference plus <see cref="VectorBias" /> in bits 4 and up, the length in
    ///     bits 0 to 3. The entry of a long code is 0.
    /// </summary>
    internal static ushort[] VectorDifferences { get; } = BuildLookup(Bink2Tables.VectorCodes, VectorCodeBits);

    /// <summary>Intra luma weights for each quantizer, 64 of them in coding order.</summary>
    internal static int[] IntraLumaWeights { get; } = BuildWeights(Bink2Tables.IntraLumaMatrices);

    /// <summary>Intra chroma weights for each quantizer, 64 of them in coding order.</summary>
    internal static int[] IntraChromaWeights { get; } = BuildWeights(Bink2Tables.IntraChromaMatrices);

    /// <summary>Residue weights for each quantizer, 64 of them in coding order.</summary>
    internal static int[] ResidueWeights { get; } = BuildWeights(Bink2Tables.ResidueMatrices);

    private static ushort[] BuildLookup(IReadOnlyList<string> codes, int indexBits)
    {
        var lookup = new ushort[1 << indexBits];
        for (var code = 0; code < codes.Count; code++)
        {
            var text = codes[code];
            var first = 0;
            for (var i = 0; i < text.Length; i++)
            {
                first |= (text[i] - '0') << i;
            }

            for (var index = first; index < lookup.Length; index += 1 << text.Length)
            {
                lookup[index] = (ushort)((code << 4) | text.Length);
            }
        }

        return lookup;
    }

    private static int[] BuildWeights(ReadOnlySpan<ushort> matrices)
    {
        var weights = new int[(Bink2Tables.LargestQuantizer + 1) * BlockSize];
        for (var i = 0; i < weights.Length; i++)
        {
            var quantizer = i / BlockSize;
            var matrix = matrices.Slice((quantizer & 3) * BlockSize, BlockSize);
            weights[i] = matrix[Bink2Tables.Scan[i % BlockSize]] << (quantizer >> 2);
        }

        return weights;
    }
}
