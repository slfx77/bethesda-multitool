// SPDX-License-Identifier: 0BSD

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>Seven independently declared BC6H mode-11 blocks; no encoder, codec library or production decoder is called.</summary>
/// <remarks>
///     Microsoft mode 11 is Khronos mode 3: the five-bit mode value 00011, explicit ten-bit endpoints, one subset and
///     no endpoint delta transform. Endpoint fields are R0/G0/B0/R1/G1/B1 from bit 5; from bit 65 follow one three-bit
///     anchor index and fifteen four-bit indices in raster order. The arithmetic below restates the published
///     unquantize, interpolate and finish steps for this one mode only; it is not a general decoder.
/// </remarks>
internal static class Bc6hMode11Vectors
{
    /// <summary>The number of declared fixtures, indexed from zero.</summary>
    internal const int Count = 7;

    /// <summary>The published interpolation weights for four-bit indices.</summary>
    private static readonly int[] Weights = [0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64];

    /// <summary>Gets one fresh fixture declaration, with manually packed bytes separate from its expected values.</summary>
    /// <param name="index">A fixture index from zero through <see cref="Count" /> minus one.</param>
    /// <returns>A new declaration that shares no array with any other call.</returns>
    /// <remarks>
    ///     Fixture 6 selects weight 9 on every texel. Its red channel interpolates to -1, the one value where the two
    ///     primary texts differ: the Microsoft BC6H page scales the magnitude before taking the sign (+0, half 0x0000),
    ///     while the Khronos BPTC text sets the sign bit from the unscaled value (-0, half 0x8000). Direct3D requires
    ///     results identical to the Microsoft decoder, so this oracle follows it. Its green channel interpolates to -2
    ///     only under an arithmetic (flooring) shift; truncation toward zero gives -1 and therefore a zero. Its blue
    ///     channel spans the signed endpoint limits.
    /// </remarks>
    internal static Bc6hMode11Vector Get(int index) => index switch
    {
        0 => new("uf-hdr", false, "030000ff0700c0ff0100000000000000",
            [0, 512, 1023], [0, 512, 1023], Uniform(0), [0x0000, 0x3e0f, 0x7bff]),
        1 => new("uf-small", false, "03200802000882000000000000000000",
            [256, 16, 1], [256, 16, 1], Uniform(0), [0x1f0f, 0x01ff, 0x002e]),
        2 => new("sf-signed", true, "03604000041810000100000000000000",
            [-256, 128, -512], [-256, 128, -512], Uniform(0), [0xbe1f, 0x1f1f, 0xfbff]),
        3 => new("sf-limits", true, "e3bf00ffff2fc0ff0100000000000000",
            [511, -511, -1], [511, -511, -1], Uniform(0), [0x7bff, 0xfbff, 0x805d]),
        4 => new("uf-ramp", false, "030000ffff1f00001132547698badcfe",
            [0, 512, 1023], [1023, 0, 512], Ramp(), null),
        5 => new("sf-ramp", true, "03604000fc2fc0ff1132547698badcfe",
            [-256, 128, -512], [511, -511, -1], Ramp(), null),
        6 => new("sf-finish-sign", true, "637ffd030ce184ff2422222222222222",
            [-5, -6, -511], [33, 39, 511], Uniform(2), [0x0000, 0x8001, 0xd91f]),
        _ => throw new ArgumentOutOfRangeException(nameof(index))
    };

    /// <summary>Computes the declared endpoint/index arithmetic for one texel channel and returns its half bits.</summary>
    /// <param name="vector">The mathematical declaration; its packed bytes are never read here.</param>
    /// <param name="pixel">Raster texel index, zero through fifteen.</param>
    /// <param name="channel">Zero for red, one for green, two for blue.</param>
    /// <returns>The exact half-precision bit pattern the specification assigns to this texel channel.</returns>
    internal static ushort ExpectedHalf(Bc6hMode11Vector vector, int pixel, int channel)
    {
        var weight = Weights[vector.Indices[pixel]];
        var weighted = Expand(vector.A[channel], vector.Signed) * (64 - weight)
                       + Expand(vector.B[channel], vector.Signed) * weight + 32;
        var interpolated = weighted >> 6; // Arithmetic shift: rounds toward negative infinity.
        if (!vector.Signed)
        {
            return checked((ushort)((interpolated * 31) >> 6)); // Scale the magnitude by 31/64.
        }

        // Microsoft finish_unquantize: scale the magnitude by 31/32 first, then take the sign from the scaled value,
        // so -1 finishes as +0. (The Khronos text sets the sign from the unscaled value and would give -0 here.)
        var scaled = interpolated < 0 ? -((-interpolated * 31) >> 5) : (interpolated * 31) >> 5;
        return checked((ushort)(scaled < 0 ? 0x8000 | -scaled : scaled));
    }

    /// <summary>Produces exact Float32 channel bits from the separately declared mathematical source.</summary>
    /// <param name="vector">The mathematical declaration.</param>
    /// <returns>Sixteen RGBA texels in raster order; alpha is the typed load's 1.0.</returns>
    internal static uint[] ExpectedBits(Bc6hMode11Vector vector)
    {
        var result = new uint[64];
        for (var pixel = 0; pixel < 16; pixel++)
        {
            for (var channel = 0; channel < 3; channel++)
            {
                result[pixel * 4 + channel] = BitConverter.SingleToUInt32Bits(
                    (float)BitConverter.UInt16BitsToHalf(ExpectedHalf(vector, pixel, channel)));
            }

            result[pixel * 4 + 3] = 0x3f800000; // BC6H stores no alpha; the typed load returns 1.0.
        }

        return result;
    }

    /// <summary>Independently rebuilds the hand-packed literal's fields without decoding any output texel.</summary>
    /// <param name="vector">The declaration whose endpoints and indices are packed.</param>
    /// <returns>The 16-byte block the declaration describes.</returns>
    /// <exception cref="InvalidOperationException">A declared field is outside its format range or bit width.</exception>
    internal static byte[] PackDeclaration(Bc6hMode11Vector vector)
    {
        var block = new byte[16];
        var cursor = 0;
        var (minimum, maximum) = vector.Signed ? (-512, 511) : (0, 1023);
        Put(3, 5);
        foreach (var endpoint in vector.A.Concat(vector.B))
        {
            if (endpoint < minimum || endpoint > maximum)
            {
                throw new InvalidOperationException("A declared endpoint is outside the ten-bit range of its format.");
            }

            Put(endpoint & 1023, 10);
        }

        for (var pixel = 0; pixel < 16; pixel++)
        {
            Put(vector.Indices[pixel], pixel == 0 ? 3 : 4);
        }

        if (cursor != 128)
        {
            throw new InvalidOperationException("A mode-11 fixture must occupy exactly 128 bits.");
        }

        return block;

        void Put(int value, int count)
        {
            if (value < 0 || value >= 1 << count)
            {
                throw new InvalidOperationException("A fixture field exceeds its bit width.");
            }

            for (var bit = 0; bit < count; bit++, cursor++)
            {
                block[cursor / 8] |= (byte)(((value >> bit) & 1) << (cursor % 8));
            }
        }
    }

    /// <summary>Concatenates independently expected block results in top-down texel order, not block-major order.</summary>
    /// <param name="vectors">Blocks from left to right along one block row.</param>
    /// <returns>RGBA texels for a surface four texels high and four texels wide per block.</returns>
    internal static uint[] JoinExpected(params Bc6hMode11Vector[] vectors)
    {
        var result = new uint[vectors.Length * 64];
        for (var block = 0; block < vectors.Length; block++)
        {
            var pixels = ExpectedBits(vectors[block]);
            for (var row = 0; row < 4; row++)
            {
                pixels.AsSpan(row * 16, 16).CopyTo(result.AsSpan((row * vectors.Length + block) * 16, 16));
            }
        }

        return result;
    }

    /// <summary>Restates the published ten-bit endpoint unquantization, independently of the packed bytes.</summary>
    /// <param name="endpoint">A declared endpoint: 0 through 1023 unsigned, or -512 through 511 signed.</param>
    /// <param name="signed">Whether the SF16 rules apply.</param>
    /// <returns>The unquantized endpoint used by interpolation.</returns>
    private static int Expand(int endpoint, bool signed)
    {
        if (signed)
        {
            var magnitude = Math.Abs(endpoint);
            var expanded = magnitude switch { 0 => 0, >= 511 => 32767, _ => 64 * magnitude + 32 };
            return endpoint < 0 ? -expanded : expanded;
        }

        return endpoint switch { 0 => 0, 1023 => 65535, _ => 64 * endpoint + 32 };
    }

    /// <summary>Declares the same index on every texel.</summary>
    /// <param name="index">A three-bit-representable index shared by the anchor and every other texel.</param>
    /// <returns>Sixteen copies of the index.</returns>
    private static int[] Uniform(int index) => Enumerable.Repeat(index, 16).ToArray();

    /// <summary>Declares indices 0 through 15 in raster order.</summary>
    /// <returns>The sixteen-entry ramp.</returns>
    private static int[] Ramp() => Enumerable.Range(0, 16).ToArray();
}
