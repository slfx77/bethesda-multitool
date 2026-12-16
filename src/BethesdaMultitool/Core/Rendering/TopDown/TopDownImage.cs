using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Png;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Rendering.TopDown;

/// <summary>
///     One image a top view paints from, decoded once, and the pixel arithmetic every top-view level shares: the wrap
///     modes, the mirrored-repeat period image, the 2 x 2 box reduction that defines every coarser level and builds every
///     mip chain, and the color encoding (textured 2D maps design, sections 3.3 and 3.4).
/// </summary>
/// <remarks>
///     <para>
///         <b>Pixels.</b> An image is the straight-alpha RGBA8 its PNG decodes to (<see cref="PngImageDecoder" />, the
///         decoder the texture seam uses), row 0 the image's top row, as glTF addresses it: texture coordinate (u, v) is
///         texel (u x width, v x height). Whether a material reads its alpha is the material's business (an OPAQUE material
///         ignores it, as glTF defines), not the image's.
///     </para>
///     <para>
///         <b>Levels.</b> Every rendered level holds premultiplied RGBA8 whose color channels are sRGB-encoded bytes. A
///         coarser level is DEFINED as the 2 x 2 box reduction of the level below, (a + b + c + d + 2) &gt;&gt; 2 per
///         channel (<see cref="Reduce" />): Direct2D shrinks in the same encoded, premultiplied space, so a level drawn 1:1
///         and the finer level drawn shrunk 2x look alike and switching levels does not pop. Rounding happens once per level,
///         so a level is not the single-pass average of its 4^k finest pixels: block sums 6, 6, 6 and 2 reduce to 2, 2, 2
///         and 1 and then to 2, where the sixteen-texel average 1.25 rounds to 1.
///     </para>
///     <para>
///         <b>Color.</b> Products are taken in linear light, as glTF defines base color, and re-encoded to sRGB in double
///         precision with round half up (<see cref="SrgbToLinear" />, <see cref="LinearToSrgb" />); a value that passes
///         through unscaled keeps its byte exactly.
///     </para>
/// </remarks>
internal sealed class TopDownImage
{
    private static readonly double[] LinearTable = BuildLinearTable();

    private readonly byte[] _rgba;

    /// <summary>Wraps decoded pixels.</summary>
    /// <param name="width">The positive width.</param>
    /// <param name="height">The positive height.</param>
    /// <param name="rgba">Straight RGBA8, row-major, width x height x 4 bytes; owned by the image from here on.</param>
    /// <exception cref="ArgumentException">The pixel count does not match the size.</exception>
    public TopDownImage(int width, int height, byte[] rgba)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentNullException.ThrowIfNull(rgba);
        if ((long)width * height * 4 != rgba.Length)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"A {width} x {height} image needs {(long)width * height * 4} bytes, not {rgba.Length}."), nameof(rgba));
        }

        Width = width;
        Height = height;
        _rgba = rgba;
    }

    /// <summary>The width in texels.</summary>
    public int Width { get; }

    /// <summary>The height in texels.</summary>
    public int Height { get; }

    /// <summary>The straight RGBA8 texels, row-major.</summary>
    public ReadOnlySpan<byte> Rgba => _rgba;

    /// <summary>The bytes the image holds.</summary>
    public long ByteCount => _rgba.Length;

    /// <summary>Decodes a PNG (the legacy PNG a lowered document binds).</summary>
    /// <param name="png">The encoded image.</param>
    /// <returns>The image.</returns>
    /// <exception cref="InvalidDataException">The bytes are not a PNG that decodes.</exception>
    public static TopDownImage Decode(ReadOnlySpan<byte> png)
    {
        var texture = PngImageDecoder.Decode(png);
        return new TopDownImage(texture.Width, texture.Height, texture.Pixels);
    }

    /// <summary>One texel, packed R | G &lt;&lt; 8 | B &lt;&lt; 16 | A &lt;&lt; 24.</summary>
    /// <param name="x">The column, 0 to <see cref="Width" /> - 1.</param>
    /// <param name="y">The row, 0 to <see cref="Height" /> - 1.</param>
    /// <returns>The texel.</returns>
    public uint Texel(int x, int y)
    {
        return BinaryPrimitives.ReadUInt32LittleEndian(_rgba.AsSpan((y * Width + x) * 4, 4));
    }

    /// <summary>
    ///     A light picture's color at a coordinate, filtered between the four nearest texels as a light map is. The
    ///     picture repeats: past an edge the texels of the other side follow. Texel (i, j) lies at
    ///     ((i + 0.5) / <see cref="Width" />, (j + 0.5) / <see cref="Height" />).
    /// </summary>
    /// <param name="corner">The coordinate in X and Y; W passes through.</param>
    /// <returns>The stored color over 255 in X, Y and Z, and <paramref name="corner" />'s W.</returns>
    public Vector4 Lit(Vector4 corner)
    {
        var (left, right, across) = Neighbors(corner.X, Width);
        var (top, bottom, down) = Neighbors(corner.Y, Height);
        var color = Vector3.Lerp(Vector3.Lerp(Rgb(left, top), Rgb(right, top), across),
            Vector3.Lerp(Rgb(left, bottom), Rgb(right, bottom), across), down);
        return new Vector4(color, corner.W);
    }

    /// <summary>
    ///     The texel a whole-texel coordinate reads under a wrap mode: repeat takes it modulo the size, clamp to the edge
    ///     texels, mirrored repeat modulo twice the size, reflected in the second half (glTF's MIRRORED_REPEAT).
    /// </summary>
    /// <param name="texel">The texel coordinate, floor of the texture coordinate times the size.</param>
    /// <param name="size">The image's size along that axis.</param>
    /// <param name="wrap">The sampler's wrap mode along that axis.</param>
    /// <returns>The texel, 0 to <paramref name="size" /> - 1.</returns>
    public static int Wrap(int texel, int size, SceneTextureWrap wrap)
    {
        switch (wrap)
        {
            case SceneTextureWrap.ClampToEdge:
                return Math.Clamp(texel, 0, size - 1);
            case SceneTextureWrap.MirroredRepeat:
            {
                var period = 2 * size;
                var m = ((texel % period) + period) % period;
                return m < size ? m : period - 1 - m;
            }
            default:
                return ((texel % size) + size) % size;
        }
    }

    /// <summary>
    ///     The image's period under a sampler: itself along a repeating axis, itself beside its mirror image along a
    ///     mirrored-repeat axis (so plain repeat over the period image reads texel for texel what mirrored repeat over the
    ///     image reads; a 320 x 37 surface under mirrored repeat is 640 x 74, the layout
    ///     <c>ArenaLevelLibrary.ResolveChasmSurface</c> builds for the legacy paths).
    /// </summary>
    /// <param name="wrapU">The horizontal wrap.</param>
    /// <param name="wrapV">The vertical wrap.</param>
    /// <returns>The period image (this image when neither axis mirrors).</returns>
    public TopDownImage Period(SceneTextureWrap wrapU, SceneTextureWrap wrapV)
    {
        var width = wrapU == SceneTextureWrap.MirroredRepeat ? 2 * Width : Width;
        var height = wrapV == SceneTextureWrap.MirroredRepeat ? 2 * Height : Height;
        if (width == Width && height == Height)
        {
            return this;
        }

        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            var sourceY = Wrap(y, Height, wrapV);
            for (var x = 0; x < width; x++)
            {
                var sourceX = Wrap(x, Width, wrapU);
                _rgba.AsSpan((sourceY * Width + sourceX) * 4, 4).CopyTo(pixels.AsSpan((y * width + x) * 4, 4));
            }
        }

        return new TopDownImage(width, height, pixels);
    }

    /// <summary>
    ///     The 2 x 2 box reduction of premultiplied RGBA8 (see the type remarks): pixel (x, y) of the result is
    ///     (a + b + c + d + 2) &gt;&gt; 2 of pixels (2x, 2y), (2x + 1, 2y), (2x, 2y + 1) and (2x + 1, 2y + 1), per channel.
    /// </summary>
    /// <param name="pixels">The level, row-major.</param>
    /// <param name="width">Its width, even.</param>
    /// <param name="height">Its height, even.</param>
    /// <returns>The reduced level, width / 2 x height / 2.</returns>
    /// <exception cref="ArgumentException">A side is odd or the pixel count does not match.</exception>
    public static byte[] Reduce(ReadOnlySpan<byte> pixels, int width, int height)
    {
        if (width <= 0 || height <= 0 || (width & 1) != 0 || (height & 1) != 0 ||
            (long)width * height * 4 != pixels.Length)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"A 2 x 2 reduction needs even sides and width x height x 4 bytes ({width} x {height}, {pixels.Length})."),
                nameof(pixels));
        }

        var output = new byte[checked(width / 2 * (height / 2) * 4)];
        ReduceInto(pixels, width, height, output);
        return output;
    }

    /// <summary>Writes the same rounded 2 x 2 reduction into an exact, non-overlapping destination.</summary>
    /// <param name="pixels">The source's premultiplied RGBA8 pixels.</param>
    /// <param name="width">The positive even source width.</param>
    /// <param name="height">The positive even source height.</param>
    /// <param name="output">Exactly width / 2 x height / 2 x 4 bytes, separate from the source.</param>
    /// <exception cref="ArgumentException">Dimensions, lengths or buffer separation are invalid.</exception>
    public static void ReduceInto(ReadOnlySpan<byte> pixels, int width, int height, Span<byte> output)
    {
        if (width <= 0 || height <= 0 || (width & 1) != 0 || (height & 1) != 0 ||
            (long)width * height * 4 != pixels.Length)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"A 2 x 2 reduction needs even sides and width x height x 4 bytes ({width} x {height}, {pixels.Length})."),
                nameof(pixels));
        }

        var halfWidth = width / 2;
        var halfHeight = height / 2;
        if ((long)halfWidth * halfHeight * 4 != output.Length || pixels.Overlaps(output))
        {
            throw new ArgumentException("Reduction output must have the exact size and not overlap its input.", nameof(output));
        }

        var row = width * 4;
        for (var y = 0; y < halfHeight; y++)
        {
            var top = 2 * y * row;
            var bottom = top + row;
            var target = y * halfWidth * 4;
            for (var x = 0; x < halfWidth; x++)
            {
                var left = 8 * x;
                for (var channel = 0; channel < 4; channel++)
                {
                    var sum = pixels[top + left + channel] + pixels[top + left + 4 + channel] +
                              pixels[bottom + left + channel] + pixels[bottom + left + 4 + channel];
                    output[target + 4 * x + channel] = (byte)((sum + 2) >> 2);
                }
            }
        }

    }

    /// <summary>
    ///     A square power-of-two level and every reduction of it down to one pixel (<see cref="Reduce" />), level 0 first.
    /// </summary>
    /// <param name="level0">The base level, premultiplied RGBA8, size x size.</param>
    /// <param name="size">Its side, a power of two.</param>
    /// <returns>The chain; entry m is (size &gt;&gt; m) on a side.</returns>
    /// <exception cref="ArgumentException">The side is not a power of two.</exception>
    public static IReadOnlyList<byte[]> MipChain(byte[] level0, int size)
    {
        ArgumentNullException.ThrowIfNull(level0);
        if (size <= 0 || (size & (size - 1)) != 0)
        {
            throw new ArgumentException("A mip chain needs a power-of-two side.", nameof(size));
        }

        var chain = new List<byte[]> { level0 };
        var side = size;
        while (side > 1)
        {
            chain.Add(Reduce(chain[^1], side, side));
            side /= 2;
        }

        return chain;
    }

    /// <summary>The linear value of an sRGB-encoded byte (the sRGB transfer function, in double precision).</summary>
    /// <param name="value">The byte.</param>
    /// <returns>The linear value, 0 to 1.</returns>
    public static double SrgbToLinear(byte value)
    {
        return LinearTable[value];
    }

    /// <summary>A linear value encoded to an sRGB byte in double precision, rounded half up, clamped to 0 to 255.</summary>
    /// <param name="value">The linear value.</param>
    /// <returns>The byte.</returns>
    public static byte LinearToSrgb(double value)
    {
        if (!(value > 0))
        {
            return 0;
        }

        var encoded = value <= 0.0031308 ? 12.92 * value : 1.055 * Math.Pow(value, 1 / 2.4) - 0.055;
        return RoundToByte(encoded * 255);
    }

    /// <summary>A value on the 0 to 255 scale rounded half up and clamped to a byte.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The byte.</returns>
    public static byte RoundToByte(double value)
    {
        if (!(value > 0))
        {
            return 0;
        }

        return value >= 255 ? (byte)255 : (byte)Math.Floor(value + 0.5);
    }

    /// <summary>The texels before and after a coordinate, and the way from the one to the other.</summary>
    private static (int Before, int After, float Way) Neighbors(float coordinate, int count)
    {
        var at = coordinate * count - 0.5f;
        var floor = MathF.Floor(at);
        var before = Wrap((int)floor, count, SceneTextureWrap.Repeat);
        return (before, (before + 1) % count, at - floor);
    }

    private Vector3 Rgb(int x, int y)
    {
        var at = (y * Width + x) * 4;
        return new Vector3(_rgba[at], _rgba[at + 1], _rgba[at + 2]) / 255f;
    }

    private static double[] BuildLinearTable()
    {
        var table = new double[256];
        for (var i = 0; i < table.Length; i++)
        {
            var c = i / 255.0;
            table[i] = c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        return table;
    }
}
