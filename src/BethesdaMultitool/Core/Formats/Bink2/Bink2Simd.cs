// ORIGINAL CLEAN-ROOM IMPLEMENTATION.
//
// Written from docs/formats/bink2.md, conventions.
// The specification is our own reading of the decoder library the games ship (bink2w64.dll of
// Fallout 76). No FFmpeg, libav or other third-party Bink code was consulted.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;

namespace BethesdaMultitool.Core.Formats.Bink2;

/// <summary>
///     The vector steps the portable operators do not cover in one instruction. Each has a portable path
///     with the same result.
/// </summary>
internal static class Bink2Simd
{
    /// <summary>Loads 8 samples as 16-bit values.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<short> Load8(ReadOnlySpan<byte> samples) =>
        Vector128.WidenLower(Vector128.CreateScalarUnsafe(BinaryPrimitives.ReadUInt64LittleEndian(samples)).AsByte())
            .AsInt16();

    /// <summary>Loads 16 samples as 16-bit values.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector256<short> Load16(ReadOnlySpan<byte> samples) =>
        Vector256.WidenLower(Vector128.Create(samples).ToVector256Unsafe()).AsInt16();

    /// <summary>Stores 8 values, each limited to 0..255.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Store8(Vector128<short> values, Span<byte> samples) =>
        BinaryPrimitives.WriteUInt64LittleEndian(samples, Pack(values, values).AsUInt64().ToScalar());

    /// <summary>Stores 16 values, each limited to 0..255.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Store16(Vector256<short> values, Span<byte> samples) =>
        Pack(values.GetLower(), values.GetUpper()).CopyTo(samples);

    /// <summary>Joins two vectors into one of bytes, each value limited to 0..255.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<byte> Pack(Vector128<short> low, Vector128<short> high)
    {
        if (Sse2.IsSupported)
        {
            return Sse2.PackUnsignedSaturate(low, high);
        }

        if (AdvSimd.IsSupported)
        {
            return AdvSimd.ExtractNarrowingSaturateUnsignedUpper(
                AdvSimd.ExtractNarrowingSaturateUnsignedLower(low), high);
        }

        var limit = Vector128.Create((short)255);
        return Vector128.Narrow(
            Vector128.Clamp(low, Vector128<short>.Zero, limit).AsUInt16(),
            Vector128.Clamp(high, Vector128<short>.Zero, limit).AsUInt16());
    }

    /// <summary>The upper 16 bits of each signed 32-bit product.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<short> MultiplyHigh(Vector128<short> left, Vector128<short> right)
    {
        if (Sse2.IsSupported)
        {
            return Sse2.MultiplyHigh(left, right);
        }

        var low = (Vector128.WidenLower(left) * Vector128.WidenLower(right)) >> 16;
        var high = (Vector128.WidenUpper(left) * Vector128.WidenUpper(right)) >> 16;
        return Vector128.Narrow(low, high);
    }

    /// <summary>The lower halves of two vectors of bytes, value by value in turn.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<byte> ZipLow(Vector128<byte> left, Vector128<byte> right)
    {
        if (Sse2.IsSupported)
        {
            return Sse2.UnpackLow(left, right);
        }

        if (AdvSimd.Arm64.IsSupported)
        {
            return AdvSimd.Arm64.ZipLow(left, right);
        }

        var leftOrder = Vector128.Create((byte)0, 16, 1, 16, 2, 16, 3, 16, 4, 16, 5, 16, 6, 16, 7, 16);
        var rightOrder = Vector128.Create((byte)16, 0, 16, 1, 16, 2, 16, 3, 16, 4, 16, 5, 16, 6, 16, 7);
        return Vector128.Shuffle(left, leftOrder) | Vector128.Shuffle(right, rightOrder);
    }

    /// <summary>The upper halves of two vectors of bytes, value by value in turn.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<byte> ZipHigh(Vector128<byte> left, Vector128<byte> right)
    {
        if (Sse2.IsSupported)
        {
            return Sse2.UnpackHigh(left, right);
        }

        if (AdvSimd.Arm64.IsSupported)
        {
            return AdvSimd.Arm64.ZipHigh(left, right);
        }

        var leftOrder = Vector128.Create((byte)8, 16, 9, 16, 10, 16, 11, 16, 12, 16, 13, 16, 14, 16, 15, 16);
        var rightOrder = Vector128.Create((byte)16, 8, 16, 9, 16, 10, 16, 11, 16, 12, 16, 13, 16, 14, 16, 15);
        return Vector128.Shuffle(left, leftOrder) | Vector128.Shuffle(right, rightOrder);
    }

    /// <summary>The lower halves of two vectors of 16-bit values, value by value in turn.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<short> ZipLow(Vector128<short> left, Vector128<short> right)
    {
        if (Sse2.IsSupported)
        {
            return Sse2.UnpackLow(left, right);
        }

        if (AdvSimd.Arm64.IsSupported)
        {
            return AdvSimd.Arm64.ZipLow(left, right);
        }

        return Vector128.Shuffle(left, Vector128.Create(0, 8, 1, 8, 2, 8, 3, 8))
               | Vector128.Shuffle(right, Vector128.Create(8, 0, 8, 1, 8, 2, 8, 3));
    }

    /// <summary>The upper halves of two vectors of 16-bit values, value by value in turn.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<short> ZipHigh(Vector128<short> left, Vector128<short> right)
    {
        if (Sse2.IsSupported)
        {
            return Sse2.UnpackHigh(left, right);
        }

        if (AdvSimd.Arm64.IsSupported)
        {
            return AdvSimd.Arm64.ZipHigh(left, right);
        }

        return Vector128.Shuffle(left, Vector128.Create(4, 8, 5, 8, 6, 8, 7, 8))
               | Vector128.Shuffle(right, Vector128.Create(8, 4, 8, 5, 8, 6, 8, 7));
    }

    /// <summary>The lower halves of two vectors of 32-bit values, value by value in turn.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<uint> ZipLow(Vector128<uint> left, Vector128<uint> right)
    {
        if (Sse2.IsSupported)
        {
            return Sse2.UnpackLow(left, right);
        }

        if (AdvSimd.Arm64.IsSupported)
        {
            return AdvSimd.Arm64.ZipLow(left, right);
        }

        return Vector128.Shuffle(left, Vector128.Create(0u, 4u, 1u, 4u))
               | Vector128.Shuffle(right, Vector128.Create(4u, 0u, 4u, 1u));
    }

    /// <summary>The upper halves of two vectors of 32-bit values, value by value in turn.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<uint> ZipHigh(Vector128<uint> left, Vector128<uint> right)
    {
        if (Sse2.IsSupported)
        {
            return Sse2.UnpackHigh(left, right);
        }

        if (AdvSimd.Arm64.IsSupported)
        {
            return AdvSimd.Arm64.ZipHigh(left, right);
        }

        return Vector128.Shuffle(left, Vector128.Create(2u, 4u, 3u, 4u))
               | Vector128.Shuffle(right, Vector128.Create(4u, 2u, 4u, 3u));
    }
}
