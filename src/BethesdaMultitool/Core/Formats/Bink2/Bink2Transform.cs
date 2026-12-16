// ORIGINAL CLEAN-ROOM IMPLEMENTATION.
//
// Written from docs/formats/bink2.md, sections 8.3 and 11.
// The specification is our own reading of the decoder library the games ship (bink2w64.dll of
// Fallout 76). No FFmpeg, libav or other third-party Bink code was consulted.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace BethesdaMultitool.Core.Formats.Bink2;

/// <summary>Turns the coefficients of a block into samples or residue values.</summary>
internal static class Bink2Transform
{
    /// <summary>The coefficient at index 0 for a block's dc.</summary>
    internal static short GetDcCoefficient(int dc) => (short)((dc + 4) * 8);

    /// <summary>The value every sample of a block has when the block has no coefficient but its dc.</summary>
    internal static int GetFlatValue(int dc) => (dc + 4) >> 3;

    /// <summary>
    ///     Transforms a block in place. Before, index <c>8 h + v</c> holds the coefficient of horizontal
    ///     frequency h and vertical frequency v; after, index <c>8 y + x</c> holds the value at row y and
    ///     column x. All steps wrap around at 16 bits, as the library's do.
    /// </summary>
    internal static void Invert(Span<short> block)
    {
        var rows = MemoryMarshal.Cast<short, Vector128<short>>(block[..64]);
        var r0 = rows[0];
        var r1 = rows[1];
        var r2 = rows[2];
        var r3 = rows[3];
        var r4 = rows[4];
        var r5 = rows[5];
        var r6 = rows[6];
        var r7 = rows[7];

        Pass(ref r0, ref r1, ref r2, ref r3, ref r4, ref r5, ref r6, ref r7);
        Transpose(ref r0, ref r1, ref r2, ref r3, ref r4, ref r5, ref r6, ref r7);
        Pass(ref r0, ref r1, ref r2, ref r3, ref r4, ref r5, ref r6, ref r7);

        rows[0] = r0 >> 6;
        rows[1] = r1 >> 6;
        rows[2] = r2 >> 6;
        rows[3] = r3 >> 6;
        rows[4] = r4 >> 6;
        rows[5] = r5 >> 6;
        rows[6] = r6 >> 6;
        rows[7] = r7 >> 6;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Pass(
        ref Vector128<short> r0,
        ref Vector128<short> r1,
        ref Vector128<short> r2,
        ref Vector128<short> r3,
        ref Vector128<short> r4,
        ref Vector128<short> r5,
        ref Vector128<short> r6,
        ref Vector128<short> r7)
    {
        var sum = r3 + r5;
        var difference = r3 - r5;
        var a = r7 + difference;
        var b = difference - r7;
        var c = sum + r1;
        var d = r1 - sum;

        var e0 = r0 + r4;
        var e1 = r0 - r4;
        var f0 = r2 + (r2 >> 2) + (r6 >> 1);
        var f1 = (r2 >> 1) - (r6 + (r6 >> 2));
        var g0 = e0 + f0;
        var g3 = e0 - f0;
        var g1 = e1 + f1;
        var g2 = e1 - f1;

        var h0 = c + (c >> 2) - (c >> 4) + (a >> 2);
        var h3 = (c >> 2) - (a + (a >> 2) - (a >> 4));
        var h1 = b - (b >> 2) - (b >> 4) + d;
        var h2 = d - (d >> 2) - (d >> 4) - b;

        r0 = g0 + h0;
        r1 = g1 + h1;
        r2 = g2 + h2;
        r3 = g3 + h3;
        r4 = g3 - h3;
        r5 = g2 - h2;
        r6 = g1 - h1;
        r7 = g0 - h0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Transpose(
        ref Vector128<short> r0,
        ref Vector128<short> r1,
        ref Vector128<short> r2,
        ref Vector128<short> r3,
        ref Vector128<short> r4,
        ref Vector128<short> r5,
        ref Vector128<short> r6,
        ref Vector128<short> r7)
    {
        var a0 = Bink2Simd.ZipLow(r0, r4);
        var a1 = Bink2Simd.ZipHigh(r0, r4);
        var a2 = Bink2Simd.ZipLow(r1, r5);
        var a3 = Bink2Simd.ZipHigh(r1, r5);
        var a4 = Bink2Simd.ZipLow(r2, r6);
        var a5 = Bink2Simd.ZipHigh(r2, r6);
        var a6 = Bink2Simd.ZipLow(r3, r7);
        var a7 = Bink2Simd.ZipHigh(r3, r7);

        var b0 = Bink2Simd.ZipLow(a0, a4);
        var b1 = Bink2Simd.ZipHigh(a0, a4);
        var b2 = Bink2Simd.ZipLow(a1, a5);
        var b3 = Bink2Simd.ZipHigh(a1, a5);
        var b4 = Bink2Simd.ZipLow(a2, a6);
        var b5 = Bink2Simd.ZipHigh(a2, a6);
        var b6 = Bink2Simd.ZipLow(a3, a7);
        var b7 = Bink2Simd.ZipHigh(a3, a7);

        r0 = Bink2Simd.ZipLow(b0, b4);
        r1 = Bink2Simd.ZipHigh(b0, b4);
        r2 = Bink2Simd.ZipLow(b1, b5);
        r3 = Bink2Simd.ZipHigh(b1, b5);
        r4 = Bink2Simd.ZipLow(b2, b6);
        r5 = Bink2Simd.ZipHigh(b2, b6);
        r6 = Bink2Simd.ZipLow(b3, b7);
        r7 = Bink2Simd.ZipHigh(b3, b7);
    }
}
