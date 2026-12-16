// ORIGINAL CLEAN-ROOM IMPLEMENTATION.
//
// Written from docs/formats/bink2.md, sections 12 and 13.2.
// The specification is our own reading of the decoder library the games ship (bink2w64.dll of
// Fallout 76). No FFmpeg, libav or other third-party Bink code was consulted.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace BethesdaMultitool.Core.Formats.Bink2;

/// <summary>The filter across an edge between two blocks, on eight lines at once.</summary>
internal static class Bink2EdgeFilter
{
    /// <summary>
    ///     Moves the samples next to an edge toward each other. How many samples change on a side depends on
    ///     the class of its block: none for class 0, one for class 1, two for classes 2 and 3.
    /// </summary>
    /// <param name="p1">The second samples before the edge.</param>
    /// <param name="p0">The last samples before the edge.</param>
    /// <param name="q0">The first samples after the edge.</param>
    /// <param name="q1">The second samples after the edge.</param>
    /// <param name="before">Class of the block before the edge.</param>
    /// <param name="after">Class of the block after the edge.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Apply(
        ref Vector128<short> p1,
        ref Vector128<short> p0,
        ref Vector128<short> q0,
        ref Vector128<short> q1,
        int before,
        int after)
    {
        var difference = q0 - p0;
        var outer = (difference + Vector128.Create((short)4)) >> 3;
        var inner = (difference + Vector128.Create((short)2)) >> 2;
        if (before >= 1)
        {
            p0 += inner;
            if (before >= 2)
            {
                p1 += outer;
            }
        }

        if (after >= 1)
        {
            q0 -= inner;
            if (after >= 2)
            {
                q1 -= outer;
            }
        }
    }

    /// <summary>Filters a vertical edge of a plane.</summary>
    /// <param name="samples">The samples from the second one before the edge on.</param>
    /// <param name="stride">Distance between two lines.</param>
    /// <param name="before">Class of the block at the left.</param>
    /// <param name="after">Class of the block at the right.</param>
    internal static void FilterColumnEdge(Span<byte> samples, int stride, int before, int after)
    {
        // Each vector starts as four lines of four samples and becomes four columns of four.
        var upper = LoadColumns(samples, stride).AsUInt32();
        var lower = LoadColumns(samples[(4 * stride)..], stride).AsUInt32();
        var p = Bink2Simd.ZipLow(upper, lower).AsByte();
        var q = Bink2Simd.ZipHigh(upper, lower).AsByte();
        var p1 = Vector128.WidenLower(p).AsInt16();
        var p0 = Vector128.WidenUpper(p).AsInt16();
        var q0 = Vector128.WidenLower(q).AsInt16();
        var q1 = Vector128.WidenUpper(q).AsInt16();

        Apply(ref p1, ref p0, ref q0, ref q1, before, after);

        // Pairs of two samples from columns 1 and 2, and from columns 3 and 4, joined to lines of four.
        var pairs = Bink2Simd.Pack(p1, q0);
        var others = Bink2Simd.Pack(p0, q1);
        var zippedLow = Bink2Simd.ZipLow(pairs, others).AsInt16();
        var zippedHigh = Bink2Simd.ZipHigh(pairs, others).AsInt16();
        StoreLines(Bink2Simd.ZipLow(zippedLow, zippedHigh).AsUInt32(), samples, stride);
        StoreLines(Bink2Simd.ZipHigh(zippedLow, zippedHigh).AsUInt32(), samples[(4 * stride)..], stride);
    }

    /// <summary>Filters a horizontal edge of a plane.</summary>
    /// <param name="samples">The samples from the second line before the edge on.</param>
    /// <param name="stride">Distance between two lines.</param>
    /// <param name="before">Class of the block above.</param>
    /// <param name="after">Class of the block below.</param>
    internal static void FilterRowEdge(Span<byte> samples, int stride, int before, int after)
    {
        var line1 = samples[stride..];
        var line2 = samples[(2 * stride)..];
        var line3 = samples[(3 * stride)..];
        var p1 = Bink2Simd.Load8(samples);
        var p0 = Bink2Simd.Load8(line1);
        var q0 = Bink2Simd.Load8(line2);
        var q1 = Bink2Simd.Load8(line3);

        Apply(ref p1, ref p0, ref q0, ref q1, before, after);

        Bink2Simd.Store8(p1, samples);
        Bink2Simd.Store8(p0, line1);
        Bink2Simd.Store8(q0, line2);
        Bink2Simd.Store8(q1, line3);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> LoadColumns(ReadOnlySpan<byte> samples, int stride)
    {
        var lines = Vector128.Create(
            BinaryPrimitives.ReadUInt32LittleEndian(samples),
            BinaryPrimitives.ReadUInt32LittleEndian(samples[stride..]),
            BinaryPrimitives.ReadUInt32LittleEndian(samples[(2 * stride)..]),
            BinaryPrimitives.ReadUInt32LittleEndian(samples[(3 * stride)..]));
        return Vector128.Shuffle(
            lines.AsByte(), Vector128.Create((byte)0, 4, 8, 12, 1, 5, 9, 13, 2, 6, 10, 14, 3, 7, 11, 15));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void StoreLines(Vector128<uint> lines, Span<byte> samples, int stride)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(samples, lines.GetElement(0));
        BinaryPrimitives.WriteUInt32LittleEndian(samples[stride..], lines.GetElement(1));
        BinaryPrimitives.WriteUInt32LittleEndian(samples[(2 * stride)..], lines.GetElement(2));
        BinaryPrimitives.WriteUInt32LittleEndian(samples[(3 * stride)..], lines.GetElement(3));
    }
}
