// ORIGINAL CLEAN-ROOM IMPLEMENTATION.
//
// Written from docs/formats/bink2.md, section 14.
// The specification is our own reading of the decoder library the games ship (bink2w64.dll of
// Fallout 76). No FFmpeg, libav or other third-party Bink code was consulted.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace BethesdaMultitool.Core.Formats.Bink2;

/// <summary>
///     Converts a picture to RGBA with 8 bits each and an alpha of 255. Each chroma sample covers 2 x 2
///     pixels. Each color is rounded to the nearest value and then limited to 0..255.
/// </summary>
internal static class Bink2ColorConverter
{
    private const int FractionBits = 20;
    private const int Half = 1 << (FractionBits - 1);
    private const int ChromaZero = 128;
    private const int PixelsPerStep = 16;
    private const int BytesPerPixel = 4;

    private static readonly Weights _fullRange = new(
        Scale(1), 0, Scale(1.402), Scale(-0.71414), Scale(-0.34414), Scale(1.772));

    // BT.601.
    private static readonly Weights _limitedRange = new(
        Scale(1.164124), 16, Scale(1.595795), Scale(-0.813477), Scale(-0.391449), Scale(2.017822));

    /// <summary>Converts the last picture of a decoder, with the matrix its movie's header asks for.</summary>
    /// <param name="decoder">The decoder.</param>
    /// <param name="rgba">Receives the pixels, row by row without gaps.</param>
    internal static void ToRgba(Bink2PictureDecoder decoder, Span<byte> rgba)
    {
        ArgumentNullException.ThrowIfNull(decoder);
        ToRgba(
            decoder.Luma,
            decoder.LumaStride,
            decoder.Cr,
            decoder.Cb,
            decoder.ChromaStride,
            decoder.Width,
            decoder.Height,
            decoder.Format.IsFullRange,
            rgba);
    }

    /// <summary>Converts three planes.</summary>
    /// <param name="luma">The Y samples.</param>
    /// <param name="lumaStride">Distance between two rows of Y.</param>
    /// <param name="cr">The Cr samples.</param>
    /// <param name="cb">The Cb samples.</param>
    /// <param name="chromaStride">Distance between two rows of Cr and of Cb.</param>
    /// <param name="width">Width of the picture in pixels.</param>
    /// <param name="height">Height of the picture in pixels.</param>
    /// <param name="fullRange">True for the full-range matrix, false for the limited-range one.</param>
    /// <param name="rgba">Receives the pixels, row by row without gaps.</param>
    internal static void ToRgba(
        ReadOnlySpan<byte> luma,
        int lumaStride,
        ReadOnlySpan<byte> cr,
        ReadOnlySpan<byte> cb,
        int chromaStride,
        int width,
        int height,
        bool fullRange,
        Span<byte> rgba)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        var rowBytes = width * BytesPerPixel;
        if (rgba.Length < (long)rowBytes * height)
        {
            throw new ArgumentException("The buffer is too small for the picture.", nameof(rgba));
        }

        var weights = fullRange ? _fullRange : _limitedRange;
        var chromaWidth = (width + 1) / 2;
        for (var y = 0; y < height; y++)
        {
            ConvertRow(
                luma.Slice(y * lumaStride, width),
                cr.Slice((y >> 1) * chromaStride, chromaWidth),
                cb.Slice((y >> 1) * chromaStride, chromaWidth),
                weights,
                rgba.Slice(y * rowBytes, rowBytes));
        }
    }

    private static int Scale(double weight) => (int)Math.Round(weight * (1 << FractionBits));

    private static void ConvertRow(
        ReadOnlySpan<byte> luma, ReadOnlySpan<byte> cr, ReadOnlySpan<byte> cb, in Weights weights, Span<byte> rgba)
    {
        var x = 0;
        for (; x + PixelsPerStep <= luma.Length; x += PixelsPerStep)
        {
            ConvertStep(luma[x..], cr[(x / 2)..], cb[(x / 2)..], weights, rgba[(x * BytesPerPixel)..]);
        }

        for (; x < luma.Length; x++)
        {
            var brightness = ((luma[x] - weights.LumaZero) * weights.Luma) + Half;
            var red = cr[x / 2] - ChromaZero;
            var blue = cb[x / 2] - ChromaZero;
            var pixel = rgba.Slice(x * BytesPerPixel, BytesPerPixel);
            pixel[0] = Limit(brightness + (red * weights.RedFromCr));
            pixel[1] = Limit(brightness + (red * weights.GreenFromCr) + (blue * weights.GreenFromCb));
            pixel[2] = Limit(brightness + (blue * weights.BlueFromCb));
            pixel[3] = byte.MaxValue;
        }
    }

    private static byte Limit(int value) => (byte)Math.Clamp(value >> FractionBits, 0, 255);

    /// <summary>Converts 16 pixels of a row, which share 8 samples of each chroma plane.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ConvertStep(
        ReadOnlySpan<byte> luma, ReadOnlySpan<byte> cr, ReadOnlySpan<byte> cb, in Weights weights, Span<byte> rgba)
    {
        var red = LoadChroma(cr);
        var blue = LoadChroma(cb);
        var samples = Bink2Simd.Load16(luma);
        Vector128<byte> r;
        Vector128<byte> g;
        Vector128<byte> b;
        if (weights.Luma == 1 << FractionBits)
        {
            // With a luma weight of 1 only the chroma part has to be rounded, once for two pixels.
            var half = Vector256.Create(Half);
            r = AddToPairs(samples, ((red * weights.RedFromCr) + half) >> FractionBits);
            g = AddToPairs(
                samples, ((red * weights.GreenFromCr) + (blue * weights.GreenFromCb) + half) >> FractionBits);
            b = AddToPairs(samples, ((blue * weights.BlueFromCb) + half) >> FractionBits);
        }
        else
        {
            var offset = Vector256.Create(Half - (weights.LumaZero * weights.Luma));
            var low = (Vector256.WidenLower(samples) * weights.Luma) + offset;
            var high = (Vector256.WidenUpper(samples) * weights.Luma) + offset;
            r = RoundPairs(low, high, red * weights.RedFromCr);
            g = RoundPairs(low, high, (red * weights.GreenFromCr) + (blue * weights.GreenFromCb));
            b = RoundPairs(low, high, blue * weights.BlueFromCb);
        }

        var redGreenLow = Bink2Simd.ZipLow(r, g).AsInt16();
        var redGreenHigh = Bink2Simd.ZipHigh(r, g).AsInt16();
        var blueAlphaLow = Bink2Simd.ZipLow(b, Vector128<byte>.AllBitsSet).AsInt16();
        var blueAlphaHigh = Bink2Simd.ZipHigh(b, Vector128<byte>.AllBitsSet).AsInt16();
        Bink2Simd.ZipLow(redGreenLow, blueAlphaLow).AsByte().CopyTo(rgba);
        Bink2Simd.ZipHigh(redGreenLow, blueAlphaLow).AsByte().CopyTo(rgba[16..]);
        Bink2Simd.ZipLow(redGreenHigh, blueAlphaHigh).AsByte().CopyTo(rgba[32..]);
        Bink2Simd.ZipHigh(redGreenHigh, blueAlphaHigh).AsByte().CopyTo(rgba[48..]);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<int> LoadChroma(ReadOnlySpan<byte> samples)
    {
        var values = Bink2Simd.Load8(samples) - Vector128.Create((short)ChromaZero);
        return Vector256.WidenLower(values.ToVector256Unsafe());
    }

    /// <summary>Adds each of 8 offsets to two pixels.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> AddToPairs(Vector256<short> samples, Vector256<int> offsets)
    {
        var narrow = Vector128.Narrow(offsets.GetLower(), offsets.GetUpper());
        return Bink2Simd.Pack(
            samples.GetLower() + Bink2Simd.ZipLow(narrow, narrow),
            samples.GetUpper() + Bink2Simd.ZipHigh(narrow, narrow));
    }

    /// <summary>Adds each of 8 offsets to two scaled pixels and rounds the sums.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<byte> RoundPairs(Vector256<int> low, Vector256<int> high, Vector256<int> offsets)
    {
        var first = (low + Vector256.Shuffle(offsets, Vector256.Create(0, 0, 1, 1, 2, 2, 3, 3))) >> FractionBits;
        var second = (high + Vector256.Shuffle(offsets, Vector256.Create(4, 4, 5, 5, 6, 6, 7, 7))) >> FractionBits;
        return Bink2Simd.Pack(
            Vector128.Narrow(first.GetLower(), first.GetUpper()),
            Vector128.Narrow(second.GetLower(), second.GetUpper()));
    }

    private readonly record struct Weights(
        int Luma, int LumaZero, int RedFromCr, int GreenFromCr, int GreenFromCb, int BlueFromCb);
}
