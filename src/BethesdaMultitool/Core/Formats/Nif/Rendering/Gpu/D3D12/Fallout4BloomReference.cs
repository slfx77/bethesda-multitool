using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

/// <summary>
///     Pure CPU reference for Fallout 4's bloom chain inside <c>ImageSpaceEffectHDR</c> (FO4-IMGSPACE2, read in the
///     1.10.155 symbol exe and the shipped <c>Shaders011.fxp</c>; rules B1 to B12 of the design): a 1/4 box downsample of
///     the linear scene into RT 0x46, a bright pass with a 15-tap vertical blur into RT 0x44, a 15-tap horizontal blur
///     into RT 0x45, and the composite that ADDS the bilinearly upsampled bloom to the scene with weight 1 before the
///     exposure and the curve (<see cref="Fallout4ImageSpaceReference.ApplyTonemapCinematic" />).
///     <para>
///         Every pass keeps the shader's float32 operation order: each product and each sum is stored in a float
///         local, so C# neither widens nor fuses it. The three targets are R11G11B10_FLOAT (B9), so every pass stores
///         its output through <see cref="StoreR11G11B10" />.
///     </para>
///     <para>
///         Stated assumptions: the R11G11B10 rounding is round to nearest, ties to even (R8: the GPU's rounding mode
///         is a device measurement, not a read); the target UVs are pixel centers (R7: the image-space quad's UVs are
///         not read); a target under 4 pixels takes size 1 (B7, BMT). The images here are LINEAR, as the game's
///         texels are; BMT's renderer decodes its gamma-encoded scene by 2.2 before the box (SA-1), which this
///         reference does not model.
///     </para>
/// </summary>
internal static class Fallout4BloomReference
{
    /// <summary>The blur tap count of the bright pass and the horizontal blur (g82, g65: 15 taps, radius 7).</summary>
    internal const int BlurTapCount = 15;

    /// <summary>The box downsample's per-tap weight, fDownSample1024's payload 0x3E800000 (B1).</summary>
    internal const float DownsampleWeight = 0.25f;

    /// <summary>
    ///     Row 6 of aBlurWeights (B8), bit for bit as the initializer 0x142B4EED0 writes them (emulated:
    ///     weights_bits.out.txt), k = 0 to 14. BMT's New Vegas radius-7 row differs at distance 4 (0x3D7AE64A).
    /// </summary>
    private static readonly float[] Weights =
    [
        Bits(0x3C827C32u), Bits(0x3CDDD244u), Bits(0x3D2DC3F7u), Bits(0x3D7AE64Bu), Bits(0x3DA6F002u),
        Bits(0x3DCCBB66u), Bits(0x3DE7668Bu), Bits(0x3DF10A7Fu), Bits(0x3DE7668Bu), Bits(0x3DCCBB66u),
        Bits(0x3DA6F002u), Bits(0x3D7AE64Bu), Bits(0x3D2DC3F7u), Bits(0x3CDDD244u), Bits(0x3C827C32u)
    ];

    /// <summary>The box downsample's four tap offsets in source texels, in the shader's order (B1).</summary>
    private static readonly Vector2[] Taps =
    [
        new(-1f, -1f), new(1f, -1f), new(1f, 1f), new(-1f, 1f)
    ];

    /// <summary>The 15 blur weights of row 6 (B8), k = 0 to 14.</summary>
    internal static ReadOnlySpan<float> BlurWeights => Weights;

    /// <summary>The box downsample's four tap offsets, in source texels, in the order the shader sums them (B1).</summary>
    internal static ReadOnlySpan<Vector2> DownsampleTaps => Taps;

    /// <summary>RT 0x46's size along one axis: <c>ceil(full / 4)</c> (B2).</summary>
    internal static int DownsampleSize(int fullSize)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(fullSize, 1);
        return 1 + (fullSize - 1) / 4;
    }

    /// <summary>
    ///     RT 0x44's and RT 0x45's size along one axis: <c>floor(full / 4)</c> (B7), at least 1 (BMT: the game's
    ///     floor gives 0 under 4 pixels).
    /// </summary>
    internal static int BlurTargetSize(int fullSize)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(fullSize, 1);
        return Math.Max(1, fullSize / 4);
    }

    /// <summary>
    ///     The 15 tap offsets of one blur axis as UpdateParams computes them on the CPU (B4a):
    ///     <c>(float(k) - 7f) * (1f / size)</c> in float32, with ONE reciprocal. A division per tap differs in the last
    ///     bit at four taps. <paramref name="size" /> is RT 0x44's height (vertical) or width (horizontal).
    /// </summary>
    internal static float[] BlurOffsets(int size)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(size, 1);
        var reciprocal = 1f / size;
        var offsets = new float[BlurTapCount];
        for (var k = 0; k < BlurTapCount; k++)
        {
            var centered = (float)k - 7f;
            offsets[k] = centered * reciprocal;
        }

        return offsets;
    }

    /// <summary>
    ///     The R11G11B10_FLOAT store (B9) as the verifier's model gives it: each positive finite component rounded to
    ///     nearest (ties to even) at 6 mantissa bits for red and green and 5 for blue; negatives, zero and NaN become
    ///     0; positive infinity stays. The format's denormal range (below 2^-14) and its largest finite values are not
    ///     modeled (R8: the GPU's conversion is a device measurement).
    /// </summary>
    internal static Vector3 StoreR11G11B10(Vector3 value)
    {
        return new Vector3(StoreComponent(value.X, 6), StoreComponent(value.Y, 6), StoreComponent(value.Z, 5));
    }

    /// <summary>
    ///     The box downsample of a LINEAR full-size image into RT 0x46 (B1, B2, B3): for each target texel, four
    ///     bilinear taps (clamped texel indices) at <c>(v1 + offset x texel) x size</c> in the order of
    ///     <see cref="DownsampleTaps" />; each tap's non-finite components are zeroed before its weight, so a NaN texel
    ///     zeroes that channel of its whole tap while the other taps sum as usual; <c>sum = tap x 0.25 + sum</c>. The
    ///     result is stored as R11G11B10. Row-major images, <c>index = y x width + x</c>.
    /// </summary>
    internal static Vector3[] Downsample(ReadOnlySpan<Vector3> linear, int width, int height)
    {
        RequireImage(linear, width, height, nameof(linear));
        var targetWidth = DownsampleSize(width);
        var targetHeight = DownsampleSize(height);
        var texelWidth = 1f / width;
        var texelHeight = 1f / height;
        var output = new Vector3[checked(targetWidth * targetHeight)];
        for (var y = 0; y < targetHeight; y++)
        {
            var v = PixelCenter(y, targetHeight);
            for (var x = 0; x < targetWidth; x++)
            {
                var u = PixelCenter(x, targetWidth);
                var sumR = 0f;
                var sumG = 0f;
                var sumB = 0f;
                foreach (var tap in Taps)
                {
                    var stepU = tap.X * texelWidth;
                    var stepV = tap.Y * texelHeight;
                    var tapU = u + stepU;
                    var tapV = v + stepV;
                    var texelX = tapU * width;
                    var texelY = tapV * height;
                    var sample = Bilinear(linear, width, height, texelX, texelY);
                    var weightedR = FiniteOrZero(sample.X) * DownsampleWeight;
                    var weightedG = FiniteOrZero(sample.Y) * DownsampleWeight;
                    var weightedB = FiniteOrZero(sample.Z) * DownsampleWeight;
                    sumR = weightedR + sumR;
                    sumG = weightedG + sumG;
                    sumB = weightedB + sumB;
                }

                output[y * targetWidth + x] = StoreR11G11B10(new Vector3(sumR, sumG, sumB));
            }
        }

        return output;
    }

    /// <summary>
    ///     The bright pass of one texel (g82, B4): per channel <c>max(D - threshold, 0) x scale</c>, on the
    ///     pre-exposure image. A NaN difference gives 0, as the shader's max does.
    /// </summary>
    internal static Vector3 BrightPass(Vector3 texel, float threshold, float scale)
    {
        return new Vector3(
            BrightComponent(texel.X, threshold, scale),
            BrightComponent(texel.Y, threshold, scale),
            BrightComponent(texel.Z, threshold, scale));
    }

    /// <summary>
    ///     The bright pass with the vertical blur, RT 0x46 (point, clamped) into RT 0x44 (B4, B4a, B6, B7, B8): for each
    ///     target texel, 15 point taps at <c>v1 + (0, o_k)</c>, k = 0 to 14, with the offsets of
    ///     <see cref="BlurOffsets" /> over the TARGET height; per tap and channel <c>t = max(D - T, 0) x S</c>, then
    ///     <c>sum = t x w_k + sum</c>. Stored as R11G11B10.
    /// </summary>
    internal static Vector3[] BrightPassVertical(
        ReadOnlySpan<Vector3> quarter,
        int quarterWidth,
        int quarterHeight,
        int targetWidth,
        int targetHeight,
        float threshold,
        float scale)
    {
        RequireImage(quarter, quarterWidth, quarterHeight, nameof(quarter));
        ArgumentOutOfRangeException.ThrowIfLessThan(targetWidth, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(targetHeight, 1);
        var offsets = BlurOffsets(targetHeight);
        var output = new Vector3[checked(targetWidth * targetHeight)];
        for (var y = 0; y < targetHeight; y++)
        {
            var v = PixelCenter(y, targetHeight);
            for (var x = 0; x < targetWidth; x++)
            {
                var u = PixelCenter(x, targetWidth);
                var sumR = 0f;
                var sumG = 0f;
                var sumB = 0f;
                for (var k = 0; k < BlurTapCount; k++)
                {
                    var tapV = v + offsets[k];
                    var tap = BrightPass(Point(quarter, quarterWidth, quarterHeight, u, tapV), threshold, scale);
                    var weight = Weights[k];
                    var weightedR = tap.X * weight;
                    var weightedG = tap.Y * weight;
                    var weightedB = tap.Z * weight;
                    sumR = weightedR + sumR;
                    sumG = weightedG + sumG;
                    sumB = weightedB + sumB;
                }

                output[y * targetWidth + x] = StoreR11G11B10(new Vector3(sumR, sumG, sumB));
            }
        }

        return output;
    }

    /// <summary>
    ///     The horizontal blur, RT 0x44 (point, clamped) into RT 0x45 of the same size (B6, B4a, B8): 15 point taps at
    ///     <c>v1 + (o_k, 0)</c> with the offsets over the width, <c>sum = tap x w_k + sum</c>. Stored as R11G11B10.
    /// </summary>
    internal static Vector3[] BlurHorizontal(ReadOnlySpan<Vector3> source, int width, int height)
    {
        RequireImage(source, width, height, nameof(source));
        var offsets = BlurOffsets(width);
        var output = new Vector3[checked(width * height)];
        for (var y = 0; y < height; y++)
        {
            var v = PixelCenter(y, height);
            for (var x = 0; x < width; x++)
            {
                var u = PixelCenter(x, width);
                var sumR = 0f;
                var sumG = 0f;
                var sumB = 0f;
                for (var k = 0; k < BlurTapCount; k++)
                {
                    var tapU = u + offsets[k];
                    var tap = Point(source, width, height, tapU, v);
                    var weight = Weights[k];
                    var weightedR = tap.X * weight;
                    var weightedG = tap.Y * weight;
                    var weightedB = tap.Z * weight;
                    sumR = weightedR + sumR;
                    sumG = weightedG + sumG;
                    sumB = weightedB + sumB;
                }

                output[y * width + x] = StoreR11G11B10(new Vector3(sumR, sumG, sumB));
            }
        }

        return output;
    }

    /// <summary>
    ///     The composite's bloom fetch (B10, B3): a bilinear sample of RT 0x45 at <paramref name="uv" /> with clamped
    ///     texel indices, <c>p = uv x size - 0.5</c>.
    /// </summary>
    internal static Vector3 SampleBilinear(ReadOnlySpan<Vector3> image, int width, int height, Vector2 uv)
    {
        RequireImage(image, width, height, nameof(image));
        var texelX = uv.X * width;
        var texelY = uv.Y * height;
        return Bilinear(image, width, height, texelX, texelY);
    }

    /// <summary>
    ///     The composite (g44, B10): the bloom is ADDED to the linear scene with weight 1 before the exposure and the
    ///     curve, then the tonemap PS runs as <see cref="Fallout4ImageSpaceReference.ApplyTonemapCinematic" />.
    /// </summary>
    internal static Vector3 Composite(Vector3 linearScene, Vector3 bloom, float adapted, in GpuTonemapSettings settings)
    {
        var sumR = linearScene.X + bloom.X;
        var sumG = linearScene.Y + bloom.Y;
        var sumB = linearScene.Z + bloom.Z;
        return Fallout4ImageSpaceReference.ApplyTonemapCinematic(new Vector3(sumR, sumG, sumB), adapted, settings);
    }

    private static float Bits(uint bits) => BitConverter.UInt32BitsToSingle(bits);

    private static float PixelCenter(int index, int size)
    {
        var center = index + 0.5f;
        return center / size;
    }

    private static float FiniteOrZero(float value) => float.IsFinite(value) ? value : 0f;

    private static float BrightComponent(float value, float threshold, float scale)
    {
        var over = value - threshold;
        var clipped = over > 0f ? over : 0f;
        return clipped * scale;
    }

    private static float StoreComponent(float value, int mantissaBits)
    {
        if (!(value > 0f))
        {
            return 0f;
        }

        if (float.IsPositiveInfinity(value))
        {
            return value;
        }

        double exact = value;
        var quantum = Math.ScaleB(1.0, Math.ILogB(exact) - mantissaBits);
        return (float)(Math.Round(exact / quantum, MidpointRounding.ToEven) * quantum);
    }

    /// <summary>A point sample with clamp addressing: texel <c>floor(uv x size)</c>, clamped to the image.</summary>
    private static Vector3 Point(ReadOnlySpan<Vector3> image, int width, int height, float u, float v)
    {
        var scaledU = u * width;
        var scaledV = v * height;
        var x = ClampIndex(MathF.Floor(scaledU), width);
        var y = ClampIndex(MathF.Floor(scaledV), height);
        return image[y * width + x];
    }

    /// <summary>
    ///     A bilinear sample at texel-space position (<paramref name="texelX" />, <paramref name="texelY" />) with
    ///     clamped texel indices. Each lerp is <c>a + (b - a) x f</c> per channel, so a NaN or infinite texel in the
    ///     2x2 footprint carries through to the result.
    /// </summary>
    private static Vector3 Bilinear(ReadOnlySpan<Vector3> image, int width, int height, float texelX, float texelY)
    {
        var positionX = texelX - 0.5f;
        var positionY = texelY - 0.5f;
        var floorX = MathF.Floor(positionX);
        var floorY = MathF.Floor(positionY);
        var fractionX = positionX - floorX;
        var fractionY = positionY - floorY;
        var x0 = ClampIndex(floorX, width);
        var x1 = ClampIndex(floorX + 1f, width);
        var y0 = ClampIndex(floorY, height);
        var y1 = ClampIndex(floorY + 1f, height);
        var topLeft = image[y0 * width + x0];
        var topRight = image[y0 * width + x1];
        var bottomLeft = image[y1 * width + x0];
        var bottomRight = image[y1 * width + x1];
        return new Vector3(
            Lerp(Lerp(topLeft.X, topRight.X, fractionX), Lerp(bottomLeft.X, bottomRight.X, fractionX), fractionY),
            Lerp(Lerp(topLeft.Y, topRight.Y, fractionX), Lerp(bottomLeft.Y, bottomRight.Y, fractionX), fractionY),
            Lerp(Lerp(topLeft.Z, topRight.Z, fractionX), Lerp(bottomLeft.Z, bottomRight.Z, fractionX), fractionY));
    }

    private static float Lerp(float a, float b, float fraction)
    {
        var difference = b - a;
        var step = difference * fraction;
        return a + step;
    }

    private static int ClampIndex(float index, int size)
    {
        if (!(index > 0f))
        {
            return 0;
        }

        return index >= size - 1 ? size - 1 : (int)index;
    }

    private static void RequireImage(ReadOnlySpan<Vector3> image, int width, int height, string name)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        if (image.Length != (long)width * height)
        {
            throw new ArgumentException(
                $"The image holds {image.Length} texels, not {width} x {height}.", name);
        }
    }
}
