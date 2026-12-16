// ORIGINAL CLEAN-ROOM IMPLEMENTATION.
//
// Written from docs/formats/bink2.md, sections 8 and 9.
// The specification is our own reading of the decoder library the games ship (bink2w64.dll of
// Fallout 76). No FFmpeg, libav or other third-party Bink code was consulted.

using System.Buffers.Binary;
using System.Runtime.Intrinsics;

namespace BethesdaMultitool.Core.Formats.Bink2;

/// <summary>Decodes the planes of intra macroblocks.</summary>
internal sealed class Bink2IntraDecoder
{
    private const int BlockSize = Bink2Plane.BlockSize;

    private readonly Bink2DcPredictor _predictor = new();
    private readonly int[] _differences = new int[16];
    private readonly short[] _block = new short[Bink2LookupTables.BlockSize];

    /// <summary>Forgets what a damaged picture may have left in the block.</summary>
    internal void Start() => _block.AsSpan().Clear();

    /// <summary>Decodes one plane of an intra macroblock, after its pattern.</summary>
    /// <param name="bits">The slice's bits.</param>
    /// <param name="plane">The plane to write to.</param>
    /// <param name="states">The plane's block states.</param>
    /// <param name="blockRow">Row of the macroblock's first block.</param>
    /// <param name="blockColumn">Column of the macroblock's first block.</param>
    /// <param name="blocks">Blocks on each side of the macroblock: 4 for luma, 2 for chroma.</param>
    /// <param name="hasAbove">True when the slice has a macroblock above.</param>
    /// <param name="pattern">The pattern of the plane.</param>
    /// <param name="quantizer">The macroblock's intra quantizer.</param>
    internal void DecodePlane(
        ref Bink2BitReader bits,
        Bink2Plane plane,
        Span<ushort> states,
        int blockRow,
        int blockColumn,
        int blocks,
        bool hasAbove,
        Bink2BlockPattern pattern,
        int quantizer)
    {
        var differences = _differences.AsSpan(0, blocks * blocks);
        Bink2CoefficientReader.ReadDcDifferences(ref bits, quantizer, differences);
        _predictor.StartIntra(plane, states, blockRow, blockColumn, blocks, hasAbove);

        var tables = blocks == 4 ? Bink2LookupTables.IntraLumaWeights : Bink2LookupTables.IntraChromaWeights;
        var weights = tables.AsSpan(quantizer * Bink2LookupTables.BlockSize, Bink2LookupTables.BlockSize);
        var runs = pattern.UsesSecondRuns ? Bink2LookupTables.SecondRuns : Bink2LookupTables.FirstRuns;
        var stateStride = plane.Stride / BlockSize;
        for (var i = 0; i < differences.Length; i++)
        {
            var row = Bink2BlockOrder.GetRow(i);
            var column = Bink2BlockOrder.GetColumn(i);
            var dc = _predictor.Decode(row, column, differences[i]);
            var count = ((pattern.Blocks >> i) & 1) != 0
                ? Bink2CoefficientReader.ReadBlock(ref bits, runs, weights, _block)
                : 0;
            states[((blockRow + row) * stateStride) + blockColumn + column] = Bink2PictureState.MakeIntra(dc, count);
            var target = plane.From((blockRow + row) * BlockSize, (blockColumn + column) * BlockSize);
            if (count == 0)
            {
                Fill(target, plane.Stride, Bink2Transform.GetFlatValue(dc));
            }
            else
            {
                WriteBlock(target, plane.Stride, dc);
            }
        }
    }

    private static void Fill(Span<byte> target, int stride, int value)
    {
        var samples = (ulong)Math.Min(value, 255) * 0x0101_0101_0101_0101ul;
        for (var y = 0; y < BlockSize; y++)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(target[(y * stride)..], samples);
        }
    }

    private void WriteBlock(Span<byte> target, int stride, int dc)
    {
        Span<short> block = _block;
        block[0] = Bink2Transform.GetDcCoefficient(dc);
        Bink2Transform.Invert(block);
        for (var y = 0; y < BlockSize; y++)
        {
            var values = Vector128.Create<short>(block[(y * BlockSize)..]);
            Bink2Simd.Store8(values, target[(y * stride)..]);
        }

        block.Clear();
    }
}
