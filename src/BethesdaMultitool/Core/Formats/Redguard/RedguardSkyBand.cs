namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>
///     One image row of the sky band in the exact integer form (the 2026-10-19 verdict, item 5): the band test, the texture
///     row, the HAZE row, and the column walk's start and step.
/// </summary>
/// <remarks>
///     With y = <see cref="Yn" /> / <see cref="Yd" /> the engine's step count at the row's center:
///     V = V0 + floor((2 Yd Yn dv0 + ddv Yn (Yn - Yd)) / (2 Yd^2)), the texture row (V &gt;&gt; 8) &amp; m;
///     acc = floor((2 Ny 16128 - ((2k + 1) Dy - Ny) step) / (2 Ny)), the HAZE row 0 below 0 else min(63, acc &gt;&gt; 8);
///     dn = du0 Yd + Yn ddu, and image column x samples u = Uc + floor((((1 - Vw) Dx + Nx) dn + 2 x Dx dn) / (2 Nx Yd)).
/// </remarks>
internal readonly record struct RedguardSkyRow
{
    /// <summary>The image row, k.</summary>
    public required int Index { get; init; }

    /// <summary>Whether the row lies in the band; a row below it is the background index.</summary>
    public required bool IsBand { get; init; }

    /// <summary>V, the row's texture position in 1/256 rows.</summary>
    public long V { get; init; }

    /// <summary>The texture row, (V &gt;&gt; 8) &amp; m.</summary>
    public int TextureRow { get; init; }

    /// <summary>acc, the HAZE accumulator at the row (negative past the fog).</summary>
    public long Accumulator { get; init; }

    /// <summary>The HAZE row: 0 for a negative accumulator, else min(63, acc &gt;&gt; 8).</summary>
    public int HazeRow { get; init; }

    /// <summary>Yn = (2k + 1) Dy + Ny.</summary>
    public long Yn { get; init; }

    /// <summary>Yd = 2 Ny.</summary>
    public long Yd { get; init; }

    /// <summary>dn = du0 Yd + Yn ddu: the row's column step times Yd.</summary>
    public long Dn { get; init; }

    /// <summary>D = 2 Nx Yd, the column walk's denominator.</summary>
    public long Denominator { get; init; }

    /// <summary>q at column 0: floor(((1 - Vw) Dx + Nx) dn / D).</summary>
    public long Start { get; init; }

    /// <summary>r at column 0, 0 to D - 1.</summary>
    public long StartRemainder { get; init; }

    /// <summary>iq, the walk's whole step per column: floor(2 Dx dn / D).</summary>
    public long Increment { get; init; }

    /// <summary>ir, the walk's remainder step per column, 0 to D - 1.</summary>
    public long IncrementRemainder { get; init; }
}

/// <summary>
///     The exact walk across one band row: u = Uc + q, stepped by inc / D per column with the remainder kept, so every
///     column's u is the floor of the rational one (the 2026-10-19 verdict, item 5).
/// </summary>
internal ref struct RedguardSkySpan
{
    private readonly long _uc;
    private readonly long _increment;
    private readonly long _incrementRemainder;
    private readonly long _denominator;
    private long _quotient;
    private long _remainder;

    /// <summary>Starts the walk at column 0 of a band row.</summary>
    /// <param name="row">The band row.</param>
    /// <param name="uc">Uc, the view center's texture column in 1/256 columns.</param>
    public RedguardSkySpan(in RedguardSkyRow row, int uc)
    {
        _uc = uc;
        _increment = row.Increment;
        _incrementRemainder = row.IncrementRemainder;
        _denominator = row.Denominator;
        _quotient = row.Start;
        _remainder = row.StartRemainder;
    }

    /// <summary>u at the current column, in 1/256 texture columns.</summary>
    public readonly long U => _uc + _quotient;

    /// <summary>The current column's texture column, (u &gt;&gt; 8) &amp; <paramref name="mask" />.</summary>
    /// <param name="mask">The texel mask.</param>
    /// <returns>The texture column.</returns>
    public readonly int Column(int mask)
    {
        return (int)(((_uc + _quotient) >> 8) & mask);
    }

    /// <summary>Moves to the next column.</summary>
    public void Advance()
    {
        _remainder += _incrementRemainder;
        _quotient += _increment;
        if (_remainder >= _denominator)
        {
            _remainder -= _denominator;
            _quotient++;
        }
    }
}

/// <summary>What one band pixel becomes: a palette index (the proof sink) or a color (the image sink).</summary>
/// <typeparam name="TPixel">The pixel type.</typeparam>
internal interface IRedguardSkyLookup<out TPixel>
{
    /// <summary>The pixel of a row below the band: the background index or its color.</summary>
    TPixel Background { get; }

    /// <summary>The pixel of a band texel at a HAZE row.</summary>
    /// <param name="hazeRow">The HAZE row, 0 to 63.</param>
    /// <param name="texel">The texel's palette index.</param>
    /// <returns>The pixel.</returns>
    TPixel Band(int hazeRow, byte texel);
}

/// <summary>The index sink: HAZE[s][texel], the palette index RG.EXE writes into its frame buffer.</summary>
/// <param name="Tables">The sky's tables.</param>
/// <param name="BackgroundIndex">The background palette index.</param>
internal readonly record struct RedguardSkyIndexLookup(RedguardSkyTables Tables, byte BackgroundIndex)
    : IRedguardSkyLookup<byte>
{
    /// <inheritdoc />
    public byte Background => BackgroundIndex;

    /// <inheritdoc />
    public byte Band(int hazeRow, byte texel)
    {
        return Tables.Haze(hazeRow, texel);
    }
}

/// <summary>The color sink: the world palette's color of HAZE[s][texel], one table load a pixel.</summary>
/// <param name="Tables">The sky's tables.</param>
/// <param name="BackgroundIndex">The background palette index.</param>
internal readonly record struct RedguardSkyColorLookup(RedguardSkyTables Tables, byte BackgroundIndex)
    : IRedguardSkyLookup<uint>
{
    /// <inheritdoc />
    public uint Background => Tables.Color(BackgroundIndex);

    /// <inheritdoc />
    public uint Band(int hazeRow, byte texel)
    {
        return Tables.HazeColor(hazeRow, texel);
    }
}

/// <summary>
///     RG.EXE's sky band evaluated at any image size (the 2026-10-19 verdict, items 5 and 6;
///     docs/formats/redguard-rg-exe-sky-20261015.md section 5): the native mode's band as a function of screen position,
///     sampled at each image pixel's center, in exact 64-bit integers. At the pixel grid
///     (<see cref="RedguardSkyPresentation.PixelGrid" />) with the image the size of the 3D view it is RG.EXE's
///     frame bit for bit.
/// </summary>
/// <remarks>
///     <para>
///         One loop serves both sinks (<see cref="RedguardSkyIndexLookup" /> for the proof frame and receipts,
///         <see cref="RedguardSkyColorLookup" /> for the image), so the index proof carries to the colors.
///     </para>
///     <para>
///         Every division is a floor division. Within the proved domain (images up to 16,384 a side, rotates of magnitude
///         127 or less, screen_scale 128 to 256, the adaptive presentation or the pixel grid) every intermediate stays below
///         2^57 (the verdict, C2); the row setup runs checked, so an input outside that domain throws instead of wrapping.
///     </para>
/// </remarks>
internal static class RedguardSkyBand
{
    /// <summary>The largest image side the integer form is proved for.</summary>
    public const int MaximumImageDimension = 16_384;

    /// <summary>The HAZE row at the band's top and the cap of every row.</summary>
    public const int TopHazeRow = 63;

    /// <summary>One image row's state (see <see cref="RedguardSkyRow" />).</summary>
    /// <param name="constants">The frame's constants.</param>
    /// <param name="presentation">The image's magnification.</param>
    /// <param name="width">The image's width, Vw.</param>
    /// <param name="row">The image row, k.</param>
    /// <returns>The row.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The width or row is outside its range.</exception>
    /// <exception cref="ArgumentException">The presentation is not valid.</exception>
    public static RedguardSkyRow Row(in RedguardSkyConstants constants, in RedguardSkyPresentation presentation,
        int width, int row)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(width, MaximumImageDimension);
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, MaximumImageDimension);
        if (!presentation.IsValid)
        {
            throw new ArgumentException("The presentation has a term that is not positive.", nameof(presentation));
        }

        checked
        {
            long nx = presentation.Nx, dx = presentation.Dx, ny = presentation.Ny, dy = presentation.Dy;
            var lead = (2L * row + 1) * dy;
            if (lead >= 2 * ny * constants.Rows)
            {
                return new RedguardSkyRow { Index = row, IsBand = false };
            }

            var yn = lead + ny;
            var yd = 2 * ny;
            var v = constants.V0 + FloorDivide(2 * yd * yn * constants.Dv0 + constants.Ddv * yn * (yn - yd), 2 * yd * yd);
            var accumulator = FloorDivide(2 * ny * RedguardSkyConstants.TopAccumulator - (lead - ny) * constants.Step,
                2 * ny);
            var hazeRow = accumulator < 0 ? 0 : (int)Math.Min(TopHazeRow, accumulator >> 8);
            var dn = constants.Du0 * yd + yn * constants.Ddu;
            var denominator = 2 * nx * yd;
            var (start, startRemainder) = FloorDivideWithRemainder(((1L - width) * dx + nx) * dn, denominator);
            var (increment, incrementRemainder) = FloorDivideWithRemainder(2 * dx * dn, denominator);
            return new RedguardSkyRow
            {
                Index = row,
                IsBand = true,
                V = v,
                TextureRow = (int)((v >> 8) & constants.Mask),
                Accumulator = accumulator,
                HazeRow = hazeRow,
                Yn = yn,
                Yd = yd,
                Dn = dn,
                Denominator = denominator,
                Start = start,
                StartRemainder = startRemainder,
                Increment = increment,
                IncrementRemainder = incrementRemainder
            };
        }
    }

    /// <summary>Draws one image row through a sink.</summary>
    /// <typeparam name="TPixel">The pixel type.</typeparam>
    /// <typeparam name="TLookup">The sink.</typeparam>
    /// <param name="constants">The frame's constants.</param>
    /// <param name="presentation">The image's magnification.</param>
    /// <param name="tables">The sky's tables, whose size matches the constants' mask.</param>
    /// <param name="width">The image's width.</param>
    /// <param name="row">The image row.</param>
    /// <param name="destination">At least <paramref name="width" /> pixels; the first <paramref name="width" /> are written.</param>
    /// <param name="lookup">The sink.</param>
    /// <exception cref="ArgumentException">The tables do not match the constants, or the destination is too short.</exception>
    public static void RenderRow<TPixel, TLookup>(in RedguardSkyConstants constants,
        in RedguardSkyPresentation presentation, RedguardSkyTables tables, int width, int row,
        Span<TPixel> destination, TLookup lookup)
        where TLookup : struct, IRedguardSkyLookup<TPixel>
    {
        ArgumentNullException.ThrowIfNull(tables);
        if (tables.Mask != constants.Mask)
        {
            throw new ArgumentException("The sky's size does not match the band's mask.", nameof(tables));
        }

        if (destination.Length < width)
        {
            throw new ArgumentException("The row is shorter than the image.", nameof(destination));
        }

        var state = Row(constants, presentation, width, row);
        var pixels = destination[..width];
        if (!state.IsBand)
        {
            pixels.Fill(lookup.Background);
            return;
        }

        var texels = tables.TextureRow(state.TextureRow);
        var span = new RedguardSkySpan(state, constants.Uc);
        var mask = constants.Mask;
        var hazeRow = state.HazeRow;
        for (var x = 0; x < pixels.Length; x++)
        {
            pixels[x] = lookup.Band(hazeRow, texels[span.Column(mask)]);
            span.Advance();
        }
    }

    /// <summary>The palette indices of a whole image, row major (the proof frame at the pixel grid).</summary>
    /// <param name="constants">The frame's constants.</param>
    /// <param name="presentation">The image's magnification.</param>
    /// <param name="tables">The sky's tables.</param>
    /// <param name="background">The background palette index.</param>
    /// <param name="width">The image's width.</param>
    /// <param name="height">The image's height.</param>
    /// <returns>width x height indices.</returns>
    public static byte[] RenderIndices(in RedguardSkyConstants constants, in RedguardSkyPresentation presentation,
        RedguardSkyTables tables, byte background, int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(height, MaximumImageDimension);
        var lookup = new RedguardSkyIndexLookup(tables, background);
        var image = new byte[width * height];
        for (var y = 0; y < height; y++)
        {
            RenderRow(constants, presentation, tables, width, y, image.AsSpan(y * width, width), lookup);
        }

        return image;
    }

    /// <summary>Floor division by a positive divisor.</summary>
    internal static long FloorDivide(long value, long divisor)
    {
        var quotient = value / divisor;
        return value % divisor < 0 ? quotient - 1 : quotient;
    }

    /// <summary>Floor division by a positive divisor and its remainder, 0 to divisor - 1.</summary>
    internal static (long Quotient, long Remainder) FloorDivideWithRemainder(long value, long divisor)
    {
        var quotient = FloorDivide(value, divisor);
        return (quotient, value - quotient * divisor);
    }
}

/// <summary>
///     MainLoop's clear of a world without a sky (no <c>world_sky</c>, or <c>sky_disable</c> 1): 0x3433F9 fills the whole
///     frame buffer with the background index, writing color 0 to every byte but a non-zero color only to bytes 0 to 5,
///     8, 9, 12 and 13 of every 16-byte block and 0 to the other six (emulated, [V] 35 and C5). Every shipped screen is a
///     multiple of 16 wide, so the stripes are columns and every row is equal. Retail: all 22 worlds without a sky have
///     background 0, which is palette entry 0, black.
/// </summary>
internal static class RedguardSkyClear
{
    /// <summary>Bits 0 to 5, 8, 9, 12 and 13: the bytes of a 16-byte block a non-zero color reaches.</summary>
    public const int StripeMask = 0x333F;

    /// <summary>Whether a screen column shows the background index (else palette index 0).</summary>
    /// <param name="screenColumn">The screen column; a column left of the screen repeats the pattern.</param>
    /// <returns>True for the background.</returns>
    public static bool ShowsBackground(int screenColumn)
    {
        return ((StripeMask >> (screenColumn & 15)) & 1) != 0;
    }

    /// <summary>
    ///     The screen column an image column samples: the 3D view's column floor((x + 1/2 - Vw/2) / fx + W/2) (the
    ///     2026-10-19 verdict, open question 4, a stated presentation choice), offset by the view's left edge (Ws - W) / 2.
    /// </summary>
    /// <param name="constants">The frame's constants.</param>
    /// <param name="presentation">The image's magnification.</param>
    /// <param name="width">The image's width.</param>
    /// <param name="column">The image column.</param>
    /// <returns>The screen column, which may lie outside the screen in a widened image.</returns>
    public static int ScreenColumn(in RedguardSkyConstants constants, in RedguardSkyPresentation presentation,
        int width, int column)
    {
        var viewColumn = RedguardSkyBand.FloorDivide(
            (2L * column + 1 - width) * presentation.Dx + (long)constants.Width * presentation.Nx, 2 * presentation.Nx);
        return (constants.ScreenWidth - constants.Width) / 2 + (int)viewColumn;
    }
}
