// ORIGINAL CLEAN-ROOM IMPLEMENTATION.
//
// Written from docs/formats/bink2.md, section 12.
// The specification is our own reading of the decoder library the games ship (bink2w64.dll of
// Fallout 76). No FFmpeg, libav or other third-party Bink code was consulted.

using System.Runtime.Intrinsics;

namespace BethesdaMultitool.Core.Formats.Bink2;

/// <summary>Decodes the residue planes of macroblocks and adds them to the predicted samples.</summary>
internal sealed class Bink2ResidueDecoder
{
    private const int BlockSize = Bink2Plane.BlockSize;
    private const int NarrowDcLimit = 1023;
    private const int WideDcLimit = 2047;

    private readonly Bink2DcPredictor _predictor = new();
    private readonly int[] _differences = new int[16];
    private readonly short[] _block = new short[Bink2LookupTables.BlockSize];
    private readonly Bink2ResidueSmoother _smoother = new();

    /// <summary>Forgets what a damaged picture may have left in the block.</summary>
    internal void Start() => _block.AsSpan().Clear();

    /// <summary>Decodes one plane of residue, after its pattern, and adds it.</summary>
    /// <param name="bits">The slice's bits.</param>
    /// <param name="header">The header of the picture.</param>
    /// <param name="plane">The plane that holds the predicted samples.</param>
    /// <param name="blockRow">Row of the macroblock's first block.</param>
    /// <param name="blockColumn">Column of the macroblock's first block.</param>
    /// <param name="blocks">Blocks on each side of the macroblock: 4 for luma, 2 for chroma.</param>
    /// <param name="pattern">The pattern of the plane.</param>
    /// <param name="quantizer">The macroblock's residue quantizer.</param>
    internal void DecodePlane(
        ref Bink2BitReader bits,
        Bink2PictureHeader header,
        Bink2Plane plane,
        int blockRow,
        int blockColumn,
        int blocks,
        Bink2BlockPattern pattern,
        int quantizer)
    {
        var differences = _differences.AsSpan(0, blocks * blocks);
        if (!Bink2CoefficientReader.ReadDcDifferences(ref bits, quantizer, differences) && pattern.Blocks == 0)
        {
            return;
        }

        _predictor.StartResidue(header.HasWideResidue ? WideDcLimit : NarrowDcLimit);
        var weights = Bink2LookupTables.ResidueWeights.AsSpan(
            quantizer * Bink2LookupTables.BlockSize, Bink2LookupTables.BlockSize);
        var runs = pattern.UsesSecondRuns ? Bink2LookupTables.SecondRuns : Bink2LookupTables.FirstRuns;
        var target = plane.From(blockRow * BlockSize, blockColumn * BlockSize);
        var smooth = !header.HasWideResidue && (header.SmoothsColumnEdges || header.SmoothsRowEdges);
        for (var i = 0; i < differences.Length; i++)
        {
            var row = Bink2BlockOrder.GetRow(i);
            var column = Bink2BlockOrder.GetColumn(i);
            var dc = _predictor.Decode(row, column, differences[i]);
            var count = ((pattern.Blocks >> i) & 1) != 0
                ? Bink2CoefficientReader.ReadBlock(ref bits, runs, weights, _block)
                : 0;
            MakeBlock(dc, count);
            if (smooth)
            {
                _smoother.SetBlock(row, column, _block, dc, Bink2PictureState.Classify(count));
            }
            else
            {
                AddBlock(target[(((row * plane.Stride) + column) * BlockSize)..], plane.Stride);
            }

            _block.AsSpan().Clear();
        }

        if (smooth)
        {
            _smoother.Smooth(blocks, header.SmoothsColumnEdges, header.SmoothsRowEdges);
            _smoother.AddTo(blocks, target, plane.Stride);
        }
    }

    private void MakeBlock(int dc, int count)
    {
        if (count == 0)
        {
            _block.AsSpan().Fill((short)Bink2Transform.GetFlatValue(dc));
            return;
        }

        _block[0] = Bink2Transform.GetDcCoefficient(dc);
        Bink2Transform.Invert(_block);
    }

    private void AddBlock(Span<byte> target, int stride)
    {
        ReadOnlySpan<short> block = _block;
        for (var y = 0; y < BlockSize; y++)
        {
            var line = target[(y * stride)..];
            Bink2Simd.Store8(Bink2Simd.Load8(line) + Vector128.Create(block[(y * BlockSize)..]), line);
        }
    }
}
