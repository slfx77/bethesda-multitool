// ORIGINAL CLEAN-ROOM IMPLEMENTATION.
//
// Written from docs/formats/bink2.md, section 12, step 2.
// The specification is our own reading of the decoder library the games ship (bink2w64.dll of
// Fallout 76). No FFmpeg, libav or other third-party Bink code was consulted.

using System.Runtime.Intrinsics;

namespace BethesdaMultitool.Core.Formats.Bink2;

/// <summary>
///     Holds the residue of one macroblock's plane and smooths the edges between its blocks, before it is
///     added to the predicted samples.
/// </summary>
internal sealed class Bink2ResidueSmoother
{
    private const int BlockSize = Bink2Plane.BlockSize;
    private const int Blocks = 4;
    private const int Stride = Blocks * BlockSize;
    private const int FlatClass = 3;
    private const int FlatDifference = 32;

    private readonly short[] _values = new short[Stride * Stride];
    private readonly int[] _dcs = new int[Blocks * Blocks];
    private readonly int[] _classes = new int[Blocks * Blocks];

    /// <summary>Keeps a block's values, dc and class.</summary>
    internal void SetBlock(int row, int column, ReadOnlySpan<short> values, int dc, int blockClass)
    {
        _dcs[(row * Blocks) + column] = dc;
        _classes[(row * Blocks) + column] = blockClass;
        var target = _values.AsSpan(((row * Stride) + column) * BlockSize);
        for (var y = 0; y < BlockSize; y++)
        {
            values.Slice(y * BlockSize, BlockSize).CopyTo(target[(y * Stride)..]);
        }
    }

    /// <summary>Smooths the inner edges: the vertical ones first, then on that result the horizontal ones.</summary>
    internal void Smooth(int blocks, bool smoothColumnEdges, bool smoothRowEdges)
    {
        if (smoothColumnEdges)
        {
            for (var row = 0; row < blocks; row++)
            {
                for (var column = 1; column < blocks; column++)
                {
                    var index = (row * Blocks) + column;
                    if (NeedsSmoothing(index - 1, index))
                    {
                        SmoothColumnEdge(row * BlockSize, column * BlockSize, _classes[index - 1], _classes[index]);
                    }
                }
            }
        }

        if (smoothRowEdges)
        {
            for (var row = 1; row < blocks; row++)
            {
                for (var column = 0; column < blocks; column++)
                {
                    var index = (row * Blocks) + column;
                    if (NeedsSmoothing(index - Blocks, index))
                    {
                        SmoothRowEdge(
                            row * BlockSize, column * BlockSize, _classes[index - Blocks], _classes[index]);
                    }
                }
            }
        }
    }

    /// <summary>Adds the residue to samples and limits the sums to 0..255.</summary>
    internal void AddTo(int blocks, Span<byte> target, int targetStride)
    {
        ReadOnlySpan<short> values = _values;
        for (var y = 0; y < blocks * BlockSize; y++)
        {
            var line = target[(y * targetStride)..];
            var from = values.Slice(y * Stride, Stride);
            for (var x = 0; x < blocks * BlockSize; x += 2 * BlockSize)
            {
                Bink2Simd.Store16(Bink2Simd.Load16(line[x..]) + Vector256.Create(from[x..]), line[x..]);
            }
        }
    }

    private bool NeedsSmoothing(int first, int second)
    {
        var a = _classes[first];
        var b = _classes[second];
        return (a | b) != 0
               && (a != FlatClass || b != FlatClass || Math.Abs(_dcs[first] - _dcs[second]) > FlatDifference);
    }

    private void SmoothColumnEdge(int row, int column, int a, int b)
    {
        for (var y = 0; y < BlockSize; y++)
        {
            var line = _values.AsSpan(((row + y) * Stride) + column - 2, 4);
            var d = (short)(line[2] - line[1]);
            var outer = (short)(d + 4) >> 3;
            var inner = (short)(d + 2) >> 2;
            line[0] += (short)(a >= 2 ? outer : 0);
            line[1] += (short)(a >= 1 ? inner : 0);
            line[2] -= (short)(b >= 1 ? inner : 0);
            line[3] -= (short)(b >= 2 ? outer : 0);
        }
    }

    private void SmoothRowEdge(int row, int column, int a, int b)
    {
        var values = _values.AsSpan(((row - 2) * Stride) + column, (3 * Stride) + BlockSize);
        var p1 = Vector128.Create<short>(values);
        var p0 = Vector128.Create<short>(values[Stride..]);
        var q0 = Vector128.Create<short>(values[(2 * Stride)..]);
        var q1 = Vector128.Create<short>(values[(3 * Stride)..]);
        Bink2EdgeFilter.Apply(ref p1, ref p0, ref q0, ref q1, a, b);
        p1.CopyTo(values);
        p0.CopyTo(values[Stride..]);
        q0.CopyTo(values[(2 * Stride)..]);
        q1.CopyTo(values[(3 * Stride)..]);
    }
}
