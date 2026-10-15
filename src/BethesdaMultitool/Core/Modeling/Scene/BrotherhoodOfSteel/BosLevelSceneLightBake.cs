using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>How an element's vertex color reaches its drawn surface (slice S11, <see cref="BosLevelSceneLightBake" />).</summary>
internal enum BosLevelSceneLightBakeKind
{
    /// <summary>No bake: a water element, or a refused one.</summary>
    None,

    /// <summary>Every pool vertex has one color: each palette entry is modulated by it, then lowered by its alpha class. Exact.</summary>
    Palette,

    /// <summary>The colors vary: a truecolor image baked at texel centers from the interpolated vertex colors.</summary>
    Texels,

    /// <summary>An untextured element: the colors as a white texel modulated by them, carried as vertex colors.</summary>
    VertexColors
}

/// <summary>One corner of a lit triangle: its texel-space UV and its vertex color.</summary>
/// <param name="U">u x width (texel units; texel x covers [x, x + 1)).</param>
/// <param name="V">v x height.</param>
/// <param name="Color">The pool vertex's Cf.</param>
internal readonly record struct BosLevelSceneLitCorner(double U, double V, BosWorldVertexColor Color);

/// <summary>One kept triangle of a lit element in texture space.</summary>
/// <param name="A">The first corner.</param>
/// <param name="B">The second corner.</param>
/// <param name="C">The third corner.</param>
internal readonly record struct BosLevelSceneLitTriangle(BosLevelSceneLitCorner A, BosLevelSceneLitCorner B,
    BosLevelSceneLitCorner C);

/// <summary>The decoded texture a bake reads: its indices and the logical palette the console draws.</summary>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
/// <param name="Indices">Row-major palette indices.</param>
/// <param name="Palette">
///     The logical palette as the console draws it before the vertex color, packed R | G &lt;&lt; 8 | B &lt;&lt; 16 |
///     A &lt;&lt; 24: on the Xbox every entry through the loader's saturation boost.
/// </param>
/// <param name="Platform">The console it was stored for.</param>
internal sealed record BosLevelSceneBakeSource(int Width, int Height, byte[] Indices, uint[] Palette, BosPlatform Platform)
{
    /// <summary>
    ///     A decoded world texture as a bake source, its palette the one the console draws
    ///     (<see cref="BosLevelSceneTextures.DrawnPalette" />: on the Xbox every logical entry boosted, before the vertex
    ///     color and the alpha rule reach it).
    /// </summary>
    /// <param name="image">The decoded texture.</param>
    /// <returns>The source.</returns>
    public static BosLevelSceneBakeSource Of(BosWorldTextureImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        return new BosLevelSceneBakeSource(image.Width, image.Height, image.Indices,
            BosLevelSceneTextures.DrawnPalette(image.Palette, image.Platform), image.Platform);
    }
}

/// <summary>A truecolor bake (<see cref="BosLevelSceneLightBake.Texels" />) and how each texel got its color.</summary>
internal sealed class BosLevelSceneBakedImage
{
    /// <summary>The width.</summary>
    public required int Width { get; init; }

    /// <summary>The height.</summary>
    public required int Height { get; init; }

    /// <summary>Row-major RGB triples, or RGBA quadruples when <see cref="HasAlpha" />.</summary>
    public required byte[] Pixels { get; init; }

    /// <summary>True for a cutout: the fourth byte is its coverage, 0 or 255.</summary>
    public required bool HasAlpha { get; init; }

    /// <summary>Texels whose center lies inside a kept triangle: interpolated there.</summary>
    public required long Inside { get; init; }

    /// <summary>Texels within one texel of a triangle but inside none: the nearest triangle's colors, clamped.</summary>
    public required long Extended { get; init; }

    /// <summary>Texels no triangle reaches (never sampled): the element's unlit color.</summary>
    public required long Unreached { get; init; }

    /// <summary>Inside texels that two or more triangles cover with different colors (the first triangle's kept).</summary>
    public required long Conflicting { get; init; }

    /// <summary>Kept triangles of zero area in texture space (they cover no texel).</summary>
    public required int DegenerateTriangles { get; init; }
}

/// <summary>
///     The lowering of the world vertex color into an element's image (slice S11; the V-LIGHT verifier's recommended
///     lowering): the GS draws Cs = min(255, (Ct x Cf) &gt;&gt; 7) per channel (TFX MODULATE, 0x80 = 1.0, up to 255 / 128)
///     and then the element's alpha rule with As = (At x Af) &gt;&gt; 7 (<see cref="BosWorldAlpha" />).
/// </summary>
/// <remarks>
///     <para>
///         ⚑ Exact when an element's pool vertices share one color (70,972 of the 80,213 PS2 elements, S11 census_s11.py):
///         each palette entry is modulated and lowered, as S10 lowered the stored entry, so the indexed PNG holds the drawn
///         colors byte for byte (<see cref="Palette" />). On the Xbox the entry is the one the loader's saturation boost
///         made (<see cref="BosLevelSceneBakeSource.Of" />), which the console creates before any draw. COLOR_0 could not
///         carry it: glTF multiplies a linear color capped at 1.0, the GS sRGB-encoded bytes by up to 1.99 (18.24% of the
///         pool vertices exceed 0x80 on a channel).
///     </para>
///     <para>
///         ⚠ Approximated when the colors vary (9,241 elements): every texture descriptor belongs to one element (spec 4.2),
///         so the element's image is baked as truecolor at texel centers (<see cref="Texels" />): each texel takes the
///         vertex colors of the kept triangle its center lies in, interpolated linearly in texture space and rounded to
///         nearest (the GS's Gouraud interpolates in screen space and its rounding is not traced), then is modulated and
///         lowered with its own Af (a cutout's coverage and a plain texel's darkening decided per texel). Lost: the color
///         variation inside one texel; where UVs reuse a texel for two triangles of different colors, the first triangle in
///         strip order is kept (the verifier: 0.27% of the covered texels of an 8-level sample disagree). A texel within
///         one texel of a triangle takes that triangle's colors with its barycentric coordinates clamped (the sampled edge
///         ring); a texel no triangle reaches keeps the element's unlit color.
///     </para>
/// </remarks>
internal static class BosLevelSceneLightBake
{
    /// <summary>The largest byte value.</summary>
    private const int ByteMax = 255;

    /// <summary>
    ///     A palette lowered for one vertex color: every entry modulated by <paramref name="color" />, then by the alpha
    ///     class (plain: darkened; cutout: a coverage tRNS; flag 0x10 and unclassified: as modulated).
    /// </summary>
    /// <param name="palette">
    ///     The logical palette the console draws (<see cref="BosLevelSceneBakeSource.Palette" />: on the Xbox already through
    ///     the loader's saturation boost), packed R | G &lt;&lt; 8 | B &lt;&lt; 16 | A &lt;&lt; 24.
    /// </param>
    /// <param name="platform">The console it was stored for (its alpha read back by <see cref="BosWorldAlpha.Ps2Alpha" />).</param>
    /// <param name="alphaClass">The image's class (Plain for a darkening image).</param>
    /// <param name="color">The element's one vertex color.</param>
    /// <returns>The PLTE bytes and the tRNS bytes (empty unless a cutout).</returns>
    public static (byte[] Rgb, byte[] Transparency) Palette(uint[] palette, BosPlatform platform,
        BosWorldAlphaClass alphaClass, BosWorldVertexColor color)
    {
        ArgumentNullException.ThrowIfNull(palette);
        var rgb = new byte[palette.Length * 3];
        var cutout = alphaClass == BosWorldAlphaClass.Cutout;
        var transparency = cutout ? new byte[palette.Length] : [];
        for (var i = 0; i < palette.Length; i++)
        {
            var (red, green, blue, coverage) = Texel(palette[i], platform, alphaClass, color);
            rgb[3 * i] = red;
            rgb[3 * i + 1] = green;
            rgb[3 * i + 2] = blue;
            if (cutout)
            {
                transparency[i] = coverage;
            }
        }

        return (rgb, transparency);
    }

    /// <summary>One texel as drawn: its palette entry modulated by <paramref name="color" />, then its alpha rule.</summary>
    /// <param name="entry">The palette entry, packed.</param>
    /// <param name="platform">The console the palette was stored for.</param>
    /// <param name="alphaClass">The image's class.</param>
    /// <param name="color">The texel's vertex color.</param>
    /// <returns>R, G, B and the coverage (255 unless a cutout discards the texel).</returns>
    public static (byte Red, byte Green, byte Blue, byte Coverage) Texel(uint entry, BosPlatform platform,
        BosWorldAlphaClass alphaClass, BosWorldVertexColor color)
    {
        var red = BosWorldLighting.Modulate((int)(entry & 0xFF), color.Red);
        var green = BosWorldLighting.Modulate((int)((entry >> 8) & 0xFF), color.Green);
        var blue = BosWorldLighting.Modulate((int)((entry >> 16) & 0xFF), color.Blue);
        var alpha = BosWorldAlpha.Ps2Alpha(platform, (int)(entry >> 24));
        switch (alphaClass)
        {
            case BosWorldAlphaClass.Plain:
                return ((byte)BosWorldAlpha.Darken(red, alpha, color.Alpha),
                    (byte)BosWorldAlpha.Darken(green, alpha, color.Alpha),
                    (byte)BosWorldAlpha.Darken(blue, alpha, color.Alpha), ByteMax);
            case BosWorldAlphaClass.Cutout:
                return ((byte)red, (byte)green, (byte)blue,
                    BosWorldAlpha.CutoutKeeps(alpha, color.Alpha) ? (byte)ByteMax : (byte)0);
            default:
                return ((byte)red, (byte)green, (byte)blue, ByteMax);
        }
    }

    /// <summary>The truecolor bake of a lit element's image (see the type remarks).</summary>
    /// <param name="image">The decoded texture.</param>
    /// <param name="alphaClass">The image's class (Plain for a darkening image).</param>
    /// <param name="triangles">The kept triangles that bind the image, in strip order, in texel space.</param>
    /// <param name="unlit">The element's unlit color, for texels no triangle reaches.</param>
    /// <returns>The pixels and their counts.</returns>
    public static BosLevelSceneBakedImage Texels(BosLevelSceneBakeSource image, BosWorldAlphaClass alphaClass,
        IReadOnlyList<BosLevelSceneLitTriangle> triangles, BosWorldVertexColor unlit)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(triangles);
        var raster = new Raster(image.Width, image.Height);
        var degenerate = 0;
        foreach (var triangle in triangles)
        {
            if (!raster.Add(triangle))
            {
                degenerate++;
            }
        }

        var cutout = alphaClass == BosWorldAlphaClass.Cutout;
        var stride = cutout ? 4 : 3;
        var pixels = new byte[image.Width * image.Height * stride];
        for (var i = 0; i < image.Width * image.Height; i++)
        {
            var color = raster.Colors[i] ?? unlit;
            var (red, green, blue, coverage) = Texel(image.Palette[image.Indices[i]], image.Platform, alphaClass, color);
            pixels[stride * i] = red;
            pixels[stride * i + 1] = green;
            pixels[stride * i + 2] = blue;
            if (cutout)
            {
                pixels[stride * i + 3] = coverage;
            }
        }

        return new BosLevelSceneBakedImage
        {
            Width = image.Width,
            Height = image.Height,
            Pixels = pixels,
            HasAlpha = cutout,
            Inside = raster.Inside,
            Extended = raster.Extended,
            Unreached = image.Width * (long)image.Height - raster.Inside - raster.Extended,
            Conflicting = raster.Conflicting,
            DegenerateTriangles = degenerate
        };
    }

    /// <summary>
    ///     The color at barycentric coordinates (l0, l1, l2) of a triangle: each channel l0 c0 + l1 c1 + l2 c2 rounded to
    ///     nearest (halves up) and clamped to 0..255.
    /// </summary>
    internal static BosWorldVertexColor Interpolate(BosLevelSceneLitTriangle triangle, double l0, double l1, double l2)
    {
        var (a, b, c) = (triangle.A.Color, triangle.B.Color, triangle.C.Color);
        return new BosWorldVertexColor(Channel(a.Red, b.Red, c.Red, l0, l1, l2),
            Channel(a.Green, b.Green, c.Green, l0, l1, l2), Channel(a.Blue, b.Blue, c.Blue, l0, l1, l2),
            Channel(a.Alpha, b.Alpha, c.Alpha, l0, l1, l2));
    }

    private static byte Channel(byte a, byte b, byte c, double l0, double l1, double l2)
    {
        var value = Math.Floor(l0 * a + l1 * b + l2 * c + 0.5);
        return (byte)Math.Clamp(value, 0d, ByteMax);
    }

    /// <summary>Which triangle colors each texel (see the type remarks).</summary>
    private sealed class Raster(int width, int height)
    {
        private readonly bool[] _conflict = new bool[width * height];
        private readonly bool[] _inside = new bool[width * height];
        private readonly double[] _score = Enumerable.Repeat(double.NegativeInfinity, width * height).ToArray();

        public BosWorldVertexColor?[] Colors { get; } = new BosWorldVertexColor?[width * height];

        public long Inside { get; private set; }

        public long Extended { get; private set; }

        public long Conflicting { get; private set; }

        /// <summary>Visits the texels within one texel of the triangle; false for a triangle of zero area.</summary>
        public bool Add(BosLevelSceneLitTriangle triangle)
        {
            var (a, b, c) = (triangle.A, triangle.B, triangle.C);
            var area = (b.U - a.U) * (c.V - a.V) - (c.U - a.U) * (b.V - a.V);
            if (area.CompareTo(0d) == 0 || !double.IsFinite(area))
            {
                return false;
            }

            var x0 = Math.Max(0, (int)Math.Floor(Math.Min(a.U, Math.Min(b.U, c.U))) - 1);
            var x1 = Math.Min(width - 1, (int)Math.Floor(Math.Max(a.U, Math.Max(b.U, c.U))) + 1);
            var y0 = Math.Max(0, (int)Math.Floor(Math.Min(a.V, Math.Min(b.V, c.V))) - 1);
            var y1 = Math.Min(height - 1, (int)Math.Floor(Math.Max(a.V, Math.Max(b.V, c.V))) + 1);
            for (var y = y0; y <= y1; y++)
            {
                for (var x = x0; x <= x1; x++)
                {
                    Visit(triangle, area, x, y);
                }
            }

            return true;
        }

        private void Visit(BosLevelSceneLitTriangle triangle, double area, int x, int y)
        {
            var (a, b, c) = (triangle.A, triangle.B, triangle.C);
            double u = x + 0.5, v = y + 0.5;
            var l1 = ((u - a.U) * (c.V - a.V) - (c.U - a.U) * (v - a.V)) / area;
            var l2 = ((b.U - a.U) * (v - a.V) - (u - a.U) * (b.V - a.V)) / area;
            var l0 = 1d - l1 - l2;
            var score = Math.Min(l0, Math.Min(l1, l2));
            var at = y * width + x;
            if (score >= 0d)
            {
                var color = Interpolate(triangle, l0, l1, l2);
                if (!_inside[at])
                {
                    if (Colors[at] is not null)
                    {
                        Extended--;
                    }

                    _inside[at] = true;
                    Colors[at] = color;
                    Inside++;
                }
                else if (!_conflict[at] && Colors[at] != color)
                {
                    _conflict[at] = true;
                    Conflicting++;
                }

                return;
            }

            if (_inside[at] || score <= _score[at])
            {
                return;
            }

            if (Colors[at] is null)
            {
                Extended++;
            }

            _score[at] = score;
            l0 = Math.Max(0d, l0);
            l1 = Math.Max(0d, l1);
            l2 = Math.Max(0d, l2);
            var sum = l0 + l1 + l2;
            Colors[at] = Interpolate(triangle, l0 / sum, l1 / sum, l2 / sum);
        }
    }
}
