// ORIGINAL CLEAN-ROOM IMPLEMENTATION.
//
// Written from docs/formats/bink2.md, sections 3 to 10.
// The specification is our own reading of the decoder library the games ship (bink2w64.dll of
// Fallout 76). No FFmpeg, libav or other third-party Bink code was consulted.

using System.Buffers.Binary;
using System.Numerics;

namespace BethesdaMultitool.Tests.Core.Formats.Bink2;

/// <summary>
///     Writes tiny Bink 2 pictures from the specification: 64 x 64 pixels, so four macroblocks in two rows and, as the
///     picture has fewer than 128 lines, one slice. Every quantizer stays at its first prediction, 16.
///     <para>
///         Why a macroblock comes out flat. At quantizer 16 the scale of a DC difference is 16384 / 1024 = 16, so the
///         number v in the stream changes a dc by 16 v (section 8.1). Only the first block of a plane gets a
///         difference. All others are predicted from neighbors (section 9.1): inside the macroblock these have the
///         new dc, and where a block also looks outside, the outer left and corner values, or the outer upper and
///         corner values, are equal and cancel in <c>left + above - corner</c>. So every block gets the new dc. A block
///         without other coefficients has the value <c>(dc + 4) / 8</c>, rounded down, in all its samples (sections
///         8.3 and 11): a dc of 8 s gives the sample s, and the number v changes a sample by 2 v.
///     </para>
/// </summary>
internal static class Bink2PictureFixture
{
    /// <summary>Width and height of every picture in pixels.</summary>
    internal const int Size = 64;

    /// <summary>The picture flag every known picture has.</summary>
    internal const uint RequiredFlag = 0x2000;

    /// <summary>The picture flags of a picture without any smoothing: the samples stay as they were coded.</summary>
    internal const uint NoSmoothing = RequiredFlag | 0x4000 | 0x8000;

    /// <summary>The picture flag of the second form of the vector limit.</summary>
    internal const uint SignedVectorLimit = 0x2_0000;

    /// <summary>The picture flag of the wide residue, with which an empty luma pattern has no table bit.</summary>
    internal const uint WideResidue = 0x4_0000;

    private const int SliceStart = 8;
    private const int Macroblocks = 4;
    private const int FirstDc = 1024;
    private const int DcStep = 16;

    // The codes of the vector differences -7 to 7, in reading order (section 10, vectorCodes of the tables read from that library).
    private static readonly string[] _vectorCodes =
    [
        "0001011", "0001001", "0001010", "0001000", "00101", "00100", "010", "1", "011", "00110", "00111", "0001100",
        "0001110", "0001101", "0001111"
    ];

    private static readonly string[] _kindCodes = ["1", "01", "000", "001"];

    /// <summary>The one coefficient beyond the dc that the first luma block of a macroblock can have.</summary>
    internal enum Ripple
    {
        /// <summary>No coefficient: the block is flat.</summary>
        None,

        /// <summary>The level 1 at the horizontal frequency 1, position 1 of the coding order.</summary>
        LeftToRight,

        /// <summary>The level 1 at the vertical frequency 1, position 2 of the coding order.</summary>
        TopToBottom
    }

    /// <summary>What a macroblock of a following picture does. The numbers are those of the format.</summary>
    internal enum Kind
    {
        /// <summary>Coded without the previous picture.</summary>
        Intra = 0,

        /// <summary>Copied from the same place.</summary>
        Copy = 1,

        /// <summary>Moved by a vector.</summary>
        Move = 2,

        /// <summary>Moved by a vector, with a residue added.</summary>
        MoveAndAdd = 3
    }

    /// <summary>Writes a key picture of flat macroblocks.</summary>
    /// <param name="flags">The picture flags.</param>
    /// <param name="macroblocks">The four macroblocks, row by row.</param>
    internal static byte[] Key(uint flags, params ReadOnlySpan<Flat> macroblocks)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(macroblocks.Length, Macroblocks);
        var bits = new BitWriter();
        Span<int> luma = stackalloc int[Macroblocks];
        Span<int> cr = stackalloc int[Macroblocks];
        Span<int> cb = stackalloc int[Macroblocks];
        for (var i = 0; i < Macroblocks; i++)
        {
            luma[i] = 8 * macroblocks[i].Y;
            cr[i] = 8 * macroblocks[i].Cr;
            cb[i] = 8 * macroblocks[i].Cb;
            WriteIntra(
                bits, flags, GetDifference(luma, i), GetDifference(cr, i), GetDifference(cb, i), macroblocks[i].Ripple);
        }

        return Finish(flags, bits);
    }

    /// <summary>Writes a picture that refers to the one before it.</summary>
    /// <param name="flags">The picture flags.</param>
    /// <param name="steps">What each of the four macroblocks does, row by row.</param>
    internal static byte[] Follow(uint flags, params ReadOnlySpan<Step> steps)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(steps.Length, Macroblocks);
        var bits = new BitWriter();
        Span<int> x = stackalloc int[Macroblocks];
        Span<int> y = stackalloc int[Macroblocks];
        List<Kind> kinds = [];
        for (var i = 0; i < Macroblocks; i++)
        {
            if (i % 2 == 0)
            {
                // The list of kinds starts new at every row of macroblocks (section 5).
                kinds = [Kind.Move, Kind.MoveAndAdd, Kind.Copy, Kind.Intra];
            }

            var step = steps[i];
            WriteKind(bits, kinds, step.Kind);
            switch (step.Kind)
            {
                case Kind.Intra:
                    // The predicted vectors are kept. They are equal for all four squares in every place but the last.
                    x[i] = PredictVector(x, i);
                    y[i] = PredictVector(y, i);
                    WriteIntra(bits, flags, 8 * step.Change, 0, 0, Ripple.None);
                    break;
                case Kind.Copy:
                    break;
                default:
                    x[i] = step.X;
                    y[i] = step.Y;
                    bits.Write("1");
                    WriteVectorDifference(bits, step.X - PredictVector(x, i));
                    WriteVectorDifference(bits, step.Y - PredictVector(y, i));
                    if (step.Kind == Kind.MoveAndAdd)
                    {
                        WriteResidue(bits, flags, 8 * step.Change);
                    }

                    break;
            }
        }

        return Finish(flags, bits);
    }

    /// <summary>The dc difference the first block of a macroblock needs (section 9.1).</summary>
    private static int GetDifference(ReadOnlySpan<int> dcs, int index)
    {
        var prediction = index switch
        {
            0 => FirstDc,
            1 => dcs[0],
            2 => dcs[0],
            _ => Math.Clamp(
                dcs[2] + dcs[1] - dcs[0],
                Math.Min(Math.Min(dcs[2], dcs[1]), dcs[0]),
                Math.Max(Math.Max(dcs[2], dcs[1]), dcs[0]))
        };
        return dcs[index] - prediction;
    }

    /// <summary>
    ///     The vector a macroblock's first square is predicted with, when all squares of each macroblock before it have
    ///     the same vector: the median of three is then the neighbor, or the middle one of the three neighbors.
    /// </summary>
    private static int PredictVector(ReadOnlySpan<int> vectors, int index)
    {
        if (index == 0)
        {
            return 0;
        }

        if (index < Macroblocks - 1)
        {
            return vectors[0];
        }

        Span<int> neighbors = [vectors[0], vectors[1], vectors[2]];
        neighbors.Sort();
        return neighbors[1];
    }

    private static void WriteKind(BitWriter bits, List<Kind> kinds, Kind kind)
    {
        var entry = kinds.IndexOf(kind);
        bits.Write(_kindCodes[entry]);
        if (entry > 0)
        {
            (kinds[entry], kinds[entry - 1]) = (kinds[entry - 1], kinds[entry]);
        }
    }

    private static void WriteIntra(BitWriter bits, uint flags, int luma, int cr, int cb, Ripple ripple)
    {
        bits.Write("1");
        if (ripple == Ripple.None)
        {
            WriteEmptyLumaPattern(bits, flags);
            WriteDcDifferences(bits, luma, 16);
        }
        else
        {
            WriteRipplePlane(bits, luma, ripple);
        }

        bits.Write("1");
        WriteDcDifferences(bits, cr, 4);
        bits.Write("1");
        WriteDcDifferences(bits, cb, 4);
    }

    private static void WriteResidue(BitWriter bits, uint flags, int luma)
    {
        bits.Write("1");
        WriteEmptyLumaPattern(bits, flags);
        WriteDcDifferences(bits, luma, 16);
        bits.Write("0");
    }

    /// <summary>The pattern 0 after the pattern 0: no difference, and the table bit unless the flags drop it.</summary>
    private static void WriteEmptyLumaPattern(BitWriter bits, uint flags) =>
        bits.Write((flags & WideResidue) != 0 ? "1" : "10");

    /// <summary>
    ///     A luma plane whose first block has one coefficient more than its dc: the pattern 1 after the pattern 0 (a
    ///     difference, the four bits of the first group, and three empty groups), the first run table, and in the
    ///     first block a run of 0 or 1, the level 1 (no 1 bit, then the sign) and the end of the block.
    /// </summary>
    private static void WriteRipplePlane(BitWriter bits, int luma, Ripple ripple)
    {
        bits.Write("0" + "0" + "1000" + "111" + "0");
        WriteDcDifferences(bits, luma, 16);
        bits.Write(ripple == Ripple.LeftToRight ? "1" : "000");
        bits.Write("00" + "01");
    }

    /// <summary>The DC differences of a plane: one for its first block and none for the others.</summary>
    private static void WriteDcDifferences(BitWriter bits, int dcDifference, int blocks)
    {
        if (dcDifference == 0)
        {
            bits.Write("0");
            return;
        }

        if (dcDifference % DcStep != 0)
        {
            throw new ArgumentException(
                "At quantizer 16 a dc changes in steps of 16, so a flat sample in steps of 2.", nameof(dcDifference));
        }

        bits.Write("1");
        var number = Math.Abs(dcDifference) / DcStep;
        if (number <= 3)
        {
            bits.WriteOnes(number);
        }
        else
        {
            // k ones stand for the numbers from 2 + 2^(k - 3) on; k - 3 bits choose among them.
            var extra = BitOperations.Log2((uint)(number - 2));
            bits.WriteOnes(extra + 3);
            bits.Write(number - 2 - (1 << extra), extra);
        }

        bits.Write(dcDifference < 0 ? "1" : "0");
        for (var block = 1; block < blocks; block++)
        {
            bits.Write("0");
        }
    }

    private static void WriteVectorDifference(BitWriter bits, int difference)
    {
        if (Math.Abs(difference) <= 7)
        {
            bits.Write(_vectorCodes[difference + 7]);
            return;
        }

        // Section 10, the codes with four and more zero bits: u - (2^t - 1) in t bits, after t zero bits and a 1.
        var folded = difference < 0 ? (-2 * difference) - 1 : 2 * difference;
        var zeros = BitOperations.Log2((uint)(folded + 1));
        bits.Write(new string('0', zeros) + "1");
        bits.Write(folded + 1 - (1 << zeros), zeros);
    }

    private static byte[] Finish(uint flags, BitWriter bits)
    {
        var slice = bits.ToArray();
        var picture = new byte[SliceStart + slice.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(picture, flags);
        slice.CopyTo(picture, SliceStart);
        return picture;
    }

    /// <summary>A flat intra macroblock by its samples, which are even numbers (see the class).</summary>
    /// <param name="Y">The luma sample.</param>
    /// <param name="Cr">The Cr sample.</param>
    /// <param name="Cb">The Cb sample.</param>
    /// <param name="Ripple">The coefficient beyond the dc of the first luma block.</param>
    internal readonly record struct Flat(int Y, int Cr = 128, int Cb = 128, Ripple Ripple = Ripple.None);

    /// <summary>What a macroblock of a following picture does; made by the methods and <see cref="Copy" />.</summary>
    internal readonly record struct Step
    {
        private Step(Kind kind, int x, int y, int change)
        {
            Kind = kind;
            X = x;
            Y = y;
            Change = change;
        }

        /// <summary>Copies the macroblock of the previous picture at the same place.</summary>
        internal static Step Copy => new(Kind.Copy, 0, 0, 0);

        /// <summary>The kind of the macroblock.</summary>
        internal Kind Kind { get; }

        /// <summary>The x part of the vector, in half luma samples.</summary>
        internal int X { get; }

        /// <summary>The y part of the vector, in half luma samples.</summary>
        internal int Y { get; }

        /// <summary>The number added to the predicted luma samples.</summary>
        internal int Change { get; }

        /// <summary>Moves samples with one vector, in half luma samples.</summary>
        internal static Step Move(int x, int y) => new(Kind.Move, x, y, 0);

        /// <summary>Moves samples and adds an even number to the luma.</summary>
        internal static Step MoveAndAdd(int x, int y, int change) => new(Kind.MoveAndAdd, x, y, change);

        /// <summary>
        ///     Codes a flat macroblock without the previous picture. Its luma is the sample predicted from the
        ///     neighbors plus an even number, its chroma the predicted one.
        /// </summary>
        internal static Step Intra(int change) => new(Kind.Intra, 0, 0, change);
    }

    /// <summary>Writes bits into bytes, the lowest bit of each byte first (section 4).</summary>
    private sealed class BitWriter
    {
        private readonly List<byte> _bytes = [];
        private int _count;

        /// <summary>Writes a code given in reading order.</summary>
        internal void Write(string code)
        {
            foreach (var bit in code)
            {
                WriteBit(bit == '1');
            }
        }

        /// <summary>Writes a number, its lowest bit first.</summary>
        internal void Write(int value, int bits)
        {
            for (var i = 0; i < bits; i++)
            {
                WriteBit(((value >> i) & 1) != 0);
            }
        }

        /// <summary>Writes a count of 1 bits and the 0 bit that ends them.</summary>
        internal void WriteOnes(int count) => Write(new string('1', count) + "0");

        /// <summary>The bytes written, filled up to a multiple of four.</summary>
        internal byte[] ToArray()
        {
            var bytes = new byte[(_bytes.Count + 3) & ~3];
            _bytes.CopyTo(bytes);
            return bytes;
        }

        private void WriteBit(bool bit)
        {
            if (_count % 8 == 0)
            {
                _bytes.Add(0);
            }

            if (bit)
            {
                _bytes[^1] |= (byte)(1 << (_count % 8));
            }

            _count++;
        }
    }
}
