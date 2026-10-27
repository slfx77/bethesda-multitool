using System.Collections.ObjectModel;
using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Imaging;
using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>What one frame of FALL.EXE's exterior sky shows (S7, S8, S19, S20).</summary>
internal enum DaggerfallSkyImageKind
{
    /// <summary>By day: the band from the set's two images, image A's fill below it.</summary>
    Band,

    /// <summary>By day, an anchor of -75 or less: the loaded haze table's byte 0 over the view (HAZE.000's in fog).</summary>
    Steep,

    /// <summary>By day in fog: 0x77 over the view.</summary>
    Fog,

    /// <summary>By night: the band from the night image with its stars, 0x0F below it.</summary>
    NightBand,

    /// <summary>By night, the band shown and weather' above 1: 0xDF over the view.</summary>
    NightOvercast,

    /// <summary>By night, an anchor of -75 or less: 0x0F over the view, whatever the weather.</summary>
    NightSteep
}

/// <summary>
///     One frame's sky image: its size, the viewport it is for, the camera words, what it shows and its content key.
/// </summary>
internal readonly record struct DaggerfallSkyImage
{
    /// <summary>The image width in pixels (1 for a uniform picture).</summary>
    public required int Width { get; init; }

    /// <summary>The image height in pixels (1 for a uniform picture).</summary>
    public required int Height { get; init; }

    /// <summary>The viewport width the image is drawn over.</summary>
    public required int ViewportWidth { get; init; }

    /// <summary>The viewport height the image is drawn over.</summary>
    public required int ViewportHeight { get; init; }

    /// <summary>A, the pitch word, 0 to 2,047.</summary>
    public required int Pitch { get; init; }

    /// <summary>B, the yaw word, 0 to 2,047.</summary>
    public required int Yaw { get; init; }

    /// <summary>h, the band's anchor.</summary>
    public required int Anchor { get; init; }

    /// <summary>What the image shows.</summary>
    public required DaggerfallSkyImageKind Kind { get; init; }

    /// <summary>The palette index of a uniform picture (every kind but the two bands), else 0.</summary>
    public required byte UniformIndex { get; init; }

    /// <summary>A key that changes whenever the pixels do at the same size.</summary>
    public required ulong ContentKey { get; init; }
}

/// <summary>
///     One exterior's sky as FALL.EXE 1.07 draws it, the steady state of one <see cref="DaggerfallSkyState" />
///     (docs/formats/daggerfall-fall-exe-exterior-sky-20261026.md): every exterior frame, before the scene, the sky pass
///     sub_3478D writes every byte of the 3D view, and the scene then renders with gap-fill mode 2, which fills nothing, so
///     the sky is the exterior's frame clear. Immutable, so a live view and a capture may use one instance at once; every
///     file is read before it is built (<see cref="DaggerfallWorldSky" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>The native frame</b> (<see cref="NativeIndex" />, any integer column, rows 0 to H - 1, H 200 in the full view
///         and 154 in the reduced): h = <see cref="DaggerfallSkyRules.Anchor" />, n = h + 75, y' = (B - 705) &amp; 2,047,
///         q = y' &gt;&gt; 9, u0 = y' &amp; 511. By day: n &lt;= 0 shows the haze table's byte 0; row Y &gt;= n image A's byte
///         at (213, 2); otherwise s = u0 + X, j = floor(s / 511), u = s - 511 j, k = q + j, image B when k is the sun's
///         quarter (never wrapped, as FALL.EXE compares q + 1) and image A otherwise, at image row max(0, 139 - h) + Y and
///         column u. In fog: HAZE.000's byte 0 when n &lt;= 0, else 0x77. By night: 0xDF when n &gt; 0 and weather' &gt; 1;
///         0x0F when n &lt;= 0 or Y &gt;= n; otherwise the night image, same rows and columns. Columns 0 to 319 and rows 0 to
///         R - 1 are FALL.EXE's frame (<see cref="NativeFrame" />); BMT continues the rule beyond the game's 320 columns and
///         on the full view's row 199, which FALL.EXE leaves untouched (Assumed, stated).
///     </para>
///     <para>
///         <b>Colors</b> (<see cref="Colors" />): FALL.EXE's DAC state, not ART_PAL.COL: PAL.RAW, entries 1 to 31 from the
///         loaded frame's palette by day (NIGHTSKY.COL's by night, PAL.RAW's own in fog, where nothing loads), each stored
///         byte shifted right 2, and entry 255 from the time table; each 6-bit value promoted by bit replication
///         (<see cref="Palette.PromoteVga6Bit" />, BMT's convention).
///     </para>
///     <para>
///         <b>Adaptive</b> (the Redguard ruling, owner 2026-10-16, applied): the image is the viewport's own size, capped at
///         4,096 a side (<see cref="ScreenBackgroundImageSize" />), screen-anchored as FALL.EXE draws it and evaluated at
///         each image pixel's center with fy = Hi / H and fx = 5 fy / 6 (mode 13h's 320 x 200 shown at 4:3), native column
///         160 at the image center: X(x) = floor(((2x + 1 - W) 6H + 1,600 Hi) / (10 Hi)) and Y(y) = floor((2y + 1) H / (2
///         Hi)) (<see cref="NativeColumn" />, <see cref="NativeRow" />). ⛔ X(x)'s numerator is negative left of native
///         column 0, so it is a floor division, never C#'s truncating <c>/</c>. At fy = 6m and fx = 5m the image is the
///         native frame in 5m x 6m blocks. A uniform picture is one texel.
///     </para>
///     <para>
///         <b>Key.</b> The 16-bit FNV-1a identity of everything but the camera (the state, the colors, the images and the
///         fills) in the top bits; then, for a band, y' and h, the only camera terms its pixels depend on, and the image
///         size; for a uniform picture its index (the Redguard renderer's layout).
///     </para>
/// </remarks>
internal sealed class DaggerfallSkyRenderer
{
    private const int ImageWidth = DaggerfallSkyFile.FrameWidth;

    private readonly uint[] _colors;
    private readonly byte[]? _imageA;
    private readonly byte[]? _imageB;
    private readonly byte _fillIndex;
    private readonly byte _steepIndex;
    private readonly ulong _identity;
    private readonly string _picture;
    private readonly DaggerfallSkyLoad _load;

    private DaggerfallSkyRenderer(DaggerfallSkyState state, DaggerfallSkyLoad load, uint[] colors, byte[]? imageA,
        byte[]? imageB, byte fillIndex, byte steepIndex, string picture)
    {
        State = state;
        _load = load;
        _colors = colors;
        _imageA = imageA;
        _imageB = imageB;
        _fillIndex = fillIndex;
        _steepIndex = steepIndex;
        _picture = picture;
        Colors = Array.AsReadOnly(colors);
        _identity = Identity(state, load, colors, imageA, imageB, fillIndex, steepIndex);
    }

    /// <summary>What a renderer drew its pictures from.</summary>
    private enum DaggerfallSkyLoad
    {
        Day,
        Fog,
        Night
    }

    /// <summary>The state the sky is drawn for.</summary>
    public DaggerfallSkyState State { get; }

    /// <summary>
    ///     The 256 displayed colors, packed as <see cref="ScreenBackgroundPixels.Pack" /> packs them (see the type remarks).
    /// </summary>
    public ReadOnlyCollection<uint> Colors { get; }

    /// <summary>The index of the view below a day band (image A's byte at row 213, column 2), or 0x0F by night.</summary>
    public byte FillIndex => _load == DaggerfallSkyLoad.Night ? DaggerfallSkyRules.NightFillIndex : _fillIndex;

    /// <summary>
    ///     The index of a steep day view: the loaded haze table's byte 0, or HAZE.000's in fog; 0x0F by night.
    /// </summary>
    public byte SteepIndex => _load == DaggerfallSkyLoad.Night ? DaggerfallSkyRules.NightFillIndex : _steepIndex;

    /// <summary>The renderer of a day view in a weather other than fog: the band of the state's set and time step.</summary>
    /// <param name="state">A day state whose weather is not fog.</param>
    /// <param name="frame">The state's set at its time step (<see cref="DaggerfallSkyFile.ReadFrame" />).</param>
    /// <param name="palRaw">PAL.RAW, promoted as <see cref="DaggerfallPalRaw.Parse" /> promotes it.</param>
    /// <returns>The renderer.</returns>
    /// <exception cref="ArgumentException">
    ///     The state is not a day state, or is fog; the frame is not the state's set or time step, or a region's length is
    ///     wrong.
    /// </exception>
    public static DaggerfallSkyRenderer Day(DaggerfallSkyState state, DaggerfallSkyFrame frame, Palette palRaw)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(palRaw);
        if (!state.IsDay || state.IsFog)
        {
            throw new ArgumentException("FALL.EXE draws a set's band by day in a weather other than fog.", nameof(state));
        }

        var expected = DaggerfallSkyRules.SkyFileName(state.SkyFileNumber!.Value);
        if (!string.Equals(frame.Name, expected, StringComparison.OrdinalIgnoreCase) || frame.Step != state.TimeStep)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"The frame is {frame.Name} time step {frame.Step}; the state loads {expected} time step {state.TimeStep}."),
                nameof(frame));
        }

        if (frame.HazeTable.Length != DaggerfallSkyFile.HazeTableLength ||
            frame.ImageA.Length != DaggerfallSkyFile.FrameLength || frame.ImageB.Length != DaggerfallSkyFile.FrameLength)
        {
            throw new ArgumentException("A sky frame holds a 16,384-byte haze table and two 512 x 220 images.",
                nameof(frame));
        }

        var colors = BaseColors(palRaw, state.Minute);
        SetSkyEntries(colors, frame.Palette);
        var picture = string.Create(CultureInfo.InvariantCulture,
            $"{expected} time step {frame.Step} (variant {state.Variant} of day {state.Day:N0}), image B in the sun's " +
            $"quarter {state.SunQuarter} and image A in the other three, image A's byte {frame.FillIndex} below the " +
            $"band, the haze table's byte {frame.SteepIndex} looking down past the steep threshold");
        return new DaggerfallSkyRenderer(state, DaggerfallSkyLoad.Day, colors, frame.ImageA.ToArray(),
            frame.ImageB.ToArray(), frame.FillIndex, frame.SteepIndex, picture);
    }

    /// <summary>The renderer of a day view in fog: 0x77, or HAZE.000's byte 0 when steep (nothing loads in fog, V5).</summary>
    /// <param name="state">A day state whose weather is fog.</param>
    /// <param name="haze000Steep">HAZE.000's byte 0, the haze buffer's byte 0 when nothing has loaded since arrival.</param>
    /// <param name="palRaw">PAL.RAW, promoted.</param>
    /// <returns>The renderer.</returns>
    /// <exception cref="ArgumentException">The state is not a day state in fog.</exception>
    public static DaggerfallSkyRenderer Fog(DaggerfallSkyState state, byte haze000Steep, Palette palRaw)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(palRaw);
        if (!state.IsDay || !state.IsFog)
        {
            throw new ArgumentException("FALL.EXE fills a view with 0x77 by day in fog.", nameof(state));
        }

        var picture = string.Create(CultureInfo.InvariantCulture,
            $"fog: index 0x{DaggerfallSkyRules.FogIndex:X2} over the view, HAZE.000's byte {haze000Steep} looking down " +
            $"past the steep threshold (nothing loads in fog)");
        return new DaggerfallSkyRenderer(state, DaggerfallSkyLoad.Fog, BaseColors(palRaw, state.Minute), null, null,
            DaggerfallSkyRules.FogIndex, haze000Steep, picture);
    }

    /// <summary>
    ///     The renderer of a night view: the zone's night image with FALL.EXE's 300 star tries placed from the state's star
    ///     seed (x = rand_range(0, 511), then y = rand_range(0, 199) x 512; a byte of 16 or more there becomes
    ///     S[rand() &amp; 15]), 0x0F below the band, and 0xDF over the view when weather' is above 1 (S19).
    /// </summary>
    /// <param name="state">A night state.</param>
    /// <param name="nightImage">The zone's NITEnnI0.IMG, 112,128 bytes (512 x 219).</param>
    /// <param name="nightSky">NIGHTSKY.COL as stored.</param>
    /// <param name="palRaw">PAL.RAW, promoted.</param>
    /// <returns>The renderer.</returns>
    /// <exception cref="ArgumentException">The state is a day state, or the night image is not 112,128 bytes.</exception>
    public static DaggerfallSkyRenderer Night(DaggerfallSkyState state, ReadOnlySpan<byte> nightImage, Palette nightSky,
        Palette palRaw)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(nightSky);
        ArgumentNullException.ThrowIfNull(palRaw);
        if (state.IsDay)
        {
            throw new ArgumentException("FALL.EXE draws its night sky only outside 06:01 to 17:59.", nameof(state));
        }

        if (nightImage.Length != DaggerfallSkyRules.NightImageLength)
        {
            throw new ArgumentException("A night image is 112,128 bytes (512 x 219).", nameof(nightImage));
        }

        var image = nightImage.ToArray();
        var random = new DaggerfallRandom(state.StarSeed);
        for (var star = 0; star < DaggerfallSkyRules.StarTries; star++)
        {
            var x = random.Range(0, 511);
            var at = x + (random.Range(0, 199) << 9);
            if (image[at] >= 16)
            {
                image[at] = DaggerfallSkyRules.StarColor(random.Next() & 15);
            }
        }

        var colors = BaseColors(palRaw, state.Minute);
        SetSkyEntries(colors, nightSky);
        var name = DaggerfallSkyRules.NightImageName(state.Zone);
        var weather = state.NightWeather > 1
            ? string.Create(CultureInfo.InvariantCulture,
                $"index 0x{DaggerfallSkyRules.NightOvercastIndex:X2} over the view while the band shows " +
                $"(weather' {state.NightWeather}, above 1)")
            : string.Create(CultureInfo.InvariantCulture,
                $"{name} with {DaggerfallSkyRules.StarTries} star tries from seed {state.StarSeed}, index " +
                $"0x{DaggerfallSkyRules.NightFillIndex:X2} below the band");
        return new DaggerfallSkyRenderer(state, DaggerfallSkyLoad.Night, colors, image, null,
            DaggerfallSkyRules.NightFillIndex, DaggerfallSkyRules.NightFillIndex, "night: " + weather);
    }

    /// <summary>The image size for a viewport (<see cref="ScreenBackgroundImageSize.Of" />).</summary>
    /// <param name="viewportWidth">The viewport width, 1 to 16,384.</param>
    /// <param name="viewportHeight">The viewport height, 1 to 16,384.</param>
    /// <returns>The image size.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A side is outside its range.</exception>
    public static (int Width, int Height) ImageSize(int viewportWidth, int viewportHeight)
    {
        return ScreenBackgroundImageSize.Of(viewportWidth, viewportHeight);
    }

    /// <summary>The native column an image column shows: X(x) = floor(((2x + 1 - W) 6H + 1,600 Hi) / (10 Hi)).</summary>
    /// <param name="column">The image column x.</param>
    /// <param name="imageWidth">W.</param>
    /// <param name="imageHeight">Hi.</param>
    /// <param name="view">The view, which gives H.</param>
    /// <returns>X, any integer (negative left of the game's frame).</returns>
    public static int NativeColumn(int column, int imageWidth, int imageHeight, DaggerfallSkyView view)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(imageHeight);
        var numerator = (2L * column + 1 - imageWidth) * 6 * DaggerfallSkyViews.ViewHeight(view) + 1_600L * imageHeight;
        return (int)FloorDivide(numerator, 10L * imageHeight);
    }

    /// <summary>The native row an image row shows: Y(y) = floor((2y + 1) H / (2 Hi)).</summary>
    /// <param name="row">The image row y, 0 to Hi - 1.</param>
    /// <param name="imageHeight">Hi.</param>
    /// <param name="view">The view, which gives H.</param>
    /// <returns>Y, 0 to H - 1.</returns>
    public static int NativeRow(int row, int imageHeight, DaggerfallSkyView view)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, imageHeight);
        return (int)((2L * row + 1) * DaggerfallSkyViews.ViewHeight(view) / (2L * imageHeight));
    }

    /// <summary>Describes one frame's image for a viewport and the camera's forward direction.</summary>
    /// <param name="viewportWidth">The viewport width.</param>
    /// <param name="viewportHeight">The viewport height.</param>
    /// <param name="forward">The camera's forward direction in document coordinates.</param>
    /// <returns>The image.</returns>
    public DaggerfallSkyImage Describe(int viewportWidth, int viewportHeight, Vector3 forward)
    {
        var (pitch, yaw) = XnGineViewAngles.Angles(forward);
        return Describe(viewportWidth, viewportHeight, pitch, yaw);
    }

    /// <summary>Describes one frame's image for a viewport and FALL.EXE's camera words (allocation-free).</summary>
    /// <param name="viewportWidth">The viewport width.</param>
    /// <param name="viewportHeight">The viewport height.</param>
    /// <param name="pitch">A, raw (its low 11 bits are used).</param>
    /// <param name="yaw">B, raw (its low 11 bits are used).</param>
    /// <returns>The image.</returns>
    public DaggerfallSkyImage Describe(int viewportWidth, int viewportHeight, int pitch, int yaw)
    {
        var (width, height) = ImageSize(viewportWidth, viewportHeight);
        var terms = TermsOf(pitch, yaw);
        if (terms.IsBand)
        {
            var key = (_identity << 48) | (1UL << 47) | ((ulong)terms.YawTerm << 36) |
                      ((ulong)(terms.Anchor + 256) << 27) | ((ulong)(uint)height << 13) | (uint)width;
            return new DaggerfallSkyImage
            {
                Width = width,
                Height = height,
                ViewportWidth = viewportWidth,
                ViewportHeight = viewportHeight,
                Pitch = pitch & 2047,
                Yaw = yaw & 2047,
                Anchor = terms.Anchor,
                Kind = terms.Kind,
                UniformIndex = 0,
                ContentKey = key
            };
        }

        var index = UniformIndex(terms.Kind);
        return new DaggerfallSkyImage
        {
            Width = 1,
            Height = 1,
            ViewportWidth = viewportWidth,
            ViewportHeight = viewportHeight,
            Pitch = pitch & 2047,
            Yaw = yaw & 2047,
            Anchor = terms.Anchor,
            Kind = terms.Kind,
            UniformIndex = index,
            ContentKey = (_identity << 48) | ((ulong)index << 26) | (1UL << 13) | 1UL
        };
    }

    /// <summary>
    ///     Writes every pixel of a described image: one column map for the image, one native-row evaluation per distinct
    ///     native row, copied to every image row that shows it.
    /// </summary>
    /// <param name="image">An image this renderer described.</param>
    /// <param name="pixels">The image's rows.</param>
    /// <exception cref="ArgumentException">The rows are not the image's size.</exception>
    public void Fill(in DaggerfallSkyImage image, ScreenBackgroundPixels pixels)
    {
        if (pixels.Width != image.Width || pixels.Height != image.Height)
        {
            throw new ArgumentException("The rows are not the described image's size.", nameof(pixels));
        }

        if (!IsBandKind(image.Kind))
        {
            var color = _colors[image.UniformIndex];
            for (var y = 0; y < image.Height; y++)
            {
                pixels.Row(y).Fill(color);
            }

            return;
        }

        var terms = TermsOf(image.Pitch, image.Yaw);
        var columns = ColumnPlan.Create(this, terms, image.Width, image.Height);
        var indices = new byte[image.Width];
        var previous = -1;
        for (var y = 0; y < image.Height; y++)
        {
            var nativeRow = NativeRow(y, image.Height, State.View);
            var target = pixels.Row(y);
            if (nativeRow == previous)
            {
                pixels.Row(y - 1).CopyTo(target);
                continue;
            }

            WriteRow(terms, columns, nativeRow, indices);
            for (var x = 0; x < indices.Length; x++)
            {
                target[x] = _colors[indices[x]];
            }

            previous = nativeRow;
        }
    }

    /// <summary>A described image's palette indices, row major: the pixels <see cref="Fill" /> colors.</summary>
    /// <param name="image">An image this renderer described.</param>
    /// <returns>Width x height palette indices.</returns>
    public byte[] Indices(in DaggerfallSkyImage image)
    {
        var indices = new byte[image.Width * image.Height];
        if (!IsBandKind(image.Kind))
        {
            indices.AsSpan().Fill(image.UniformIndex);
            return indices;
        }

        var terms = TermsOf(image.Pitch, image.Yaw);
        var columns = ColumnPlan.Create(this, terms, image.Width, image.Height);
        var previous = -1;
        for (var y = 0; y < image.Height; y++)
        {
            var nativeRow = NativeRow(y, image.Height, State.View);
            var target = indices.AsSpan(y * image.Width, image.Width);
            if (nativeRow == previous)
            {
                indices.AsSpan((y - 1) * image.Width, image.Width).CopyTo(target);
                continue;
            }

            WriteRow(terms, columns, nativeRow, target);
            previous = nativeRow;
        }

        return indices;
    }

    /// <summary>The palette index at one native column and row for FALL.EXE's camera words (see the type remarks).</summary>
    /// <param name="pitch">A, raw.</param>
    /// <param name="yaw">B, raw.</param>
    /// <param name="column">The native column X, any integer (0 to 319 is FALL.EXE's frame).</param>
    /// <param name="row">The native row Y, 0 to H - 1 (199 in the full view is BMT's continuation).</param>
    /// <returns>The index.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The row is outside the view.</exception>
    public byte NativeIndex(int pitch, int yaw, int column, int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, DaggerfallSkyViews.ViewHeight(State.View));
        var terms = TermsOf(pitch, yaw);
        if (!terms.IsBand)
        {
            return UniformIndex(terms.Kind);
        }

        if (row >= terms.BandRows)
        {
            return FillIndex;
        }

        var (image, u) = Source(terms, column);
        return image[(terms.RowOffset + row) * ImageWidth + u];
    }

    /// <summary>
    ///     FALL.EXE's own frame of the 3D view, 320 x R palette indices at the pixel grid, row major (R 199 or 154): the
    ///     proof object, bit for bit what sub_3478D writes into the view for these camera words in the steady state.
    /// </summary>
    /// <param name="pitch">A, raw.</param>
    /// <param name="yaw">B, raw.</param>
    /// <returns>The frame.</returns>
    public byte[] NativeFrame(int pitch, int yaw)
    {
        var rows = DaggerfallSkyViews.Rows(State.View);
        var frame = new byte[rows * 320];
        for (var row = 0; row < rows; row++)
        {
            for (var column = 0; column < 320; column++)
            {
                frame[row * 320 + column] = NativeIndex(pitch, yaw, column, row);
            }
        }

        return frame;
    }

    /// <summary>The Inspection panel's and the receipt's one-line description.</summary>
    /// <returns>What is drawn, from which state, and how.</returns>
    public string Summary()
    {
        var entries = _load switch
        {
            DaggerfallSkyLoad.Day => "entries 1 to 31 from the set's palette record shifted right 2",
            DaggerfallSkyLoad.Night => "entries 1 to 31 from NIGHTSKY.COL shifted right 2",
            _ => "entries 1 to 31 PAL.RAW's own (nothing loads in fog)"
        };
        return "FALL.EXE's exterior sky (sub_3478D, its frame clear), the steady state at " + State.Describe() + ": " +
               _picture + "; " + DaggerfallSkyViews.Describe(State.View) +
               "; screen-anchored as FALL.EXE draws it, evaluated at the viewport's resolution with mode 13h's 4:3 " +
               "pixel (fx = 5 fy / 6); colors from FALL.EXE's DAC state (PAL.RAW, " + entries +
               ", entry 255 by the time; 6-bit values promoted by bit replication); not drawn: the moons, the rain and " +
               "snow overlays, the dawn quirk (V1), and the scene's textures through the sky's DAC entries 1 to 31 and " +
               "255 (V6)";
    }

    private static bool IsBandKind(DaggerfallSkyImageKind kind)
    {
        return kind is DaggerfallSkyImageKind.Band or DaggerfallSkyImageKind.NightBand;
    }

    /// <summary>PAL.RAW's colors with entry 255 from the time table (the DAC before the sky palette's entries).</summary>
    private static uint[] BaseColors(Palette palRaw, int minute)
    {
        var colors = new uint[Palette.EntryCount];
        for (var entry = 0; entry < colors.Length; entry++)
        {
            var (red, green, blue, _) = palRaw.GetEntry(entry);
            colors[entry] = ScreenBackgroundPixels.Pack(red, green, blue);
        }

        var (r6, g6, b6) = DaggerfallSkyRules.Entry255(minute);
        colors[DaggerfallSkyRules.Entry255Index] = Pack6(r6, g6, b6);
        return colors;
    }

    /// <summary>Entries 1 to 31 from a stored palette: each byte shifted right 2 (sub_CD33A), then promoted.</summary>
    private static void SetSkyEntries(uint[] colors, Palette stored)
    {
        for (var entry = DaggerfallSkyRules.FirstSkyEntry; entry <= DaggerfallSkyRules.LastSkyEntry; entry++)
        {
            var (red, green, blue, _) = stored.GetEntry(entry);
            colors[entry] = Pack6((byte)(red >> 2), (byte)(green >> 2), (byte)(blue >> 2));
        }
    }

    private static uint Pack6(byte red, byte green, byte blue)
    {
        return ScreenBackgroundPixels.Pack(Palette.PromoteVga6Bit(red), Palette.PromoteVga6Bit(green),
            Palette.PromoteVga6Bit(blue));
    }

    /// <summary>floor(numerator / denominator) for a positive denominator.</summary>
    private static long FloorDivide(long numerator, long denominator)
    {
        var quotient = numerator / denominator;
        return numerator % denominator < 0 ? quotient - 1 : quotient;
    }

    /// <summary>The camera terms of one frame (see the type remarks).</summary>
    private FrameTerms TermsOf(int pitch, int yaw)
    {
        var anchor = DaggerfallSkyRules.Anchor(pitch, State.View);
        var bandRows = anchor + DaggerfallSkyRules.BandRowsBelowAnchor;
        var yawTerm = ((yaw & 2047) - DaggerfallSkyRules.YawOffset) & 2047;
        return new FrameTerms(anchor, bandRows, Math.Max(0, DaggerfallSkyRules.AnchorImageRow - anchor), yawTerm,
            KindAt(bandRows));
    }

    /// <summary>What a frame with n band rows shows.</summary>
    private DaggerfallSkyImageKind KindAt(int bandRows)
    {
        if (_load == DaggerfallSkyLoad.Day)
        {
            return bandRows <= 0 ? DaggerfallSkyImageKind.Steep : DaggerfallSkyImageKind.Band;
        }

        if (_load == DaggerfallSkyLoad.Fog)
        {
            return bandRows <= 0 ? DaggerfallSkyImageKind.Steep : DaggerfallSkyImageKind.Fog;
        }

        if (bandRows > 0 && State.NightWeather > 1)
        {
            return DaggerfallSkyImageKind.NightOvercast;
        }

        return bandRows <= 0 ? DaggerfallSkyImageKind.NightSteep : DaggerfallSkyImageKind.NightBand;
    }

    private byte UniformIndex(DaggerfallSkyImageKind kind)
    {
        return kind switch
        {
            DaggerfallSkyImageKind.Steep => _steepIndex,
            DaggerfallSkyImageKind.Fog => DaggerfallSkyRules.FogIndex,
            DaggerfallSkyImageKind.NightOvercast => DaggerfallSkyRules.NightOvercastIndex,
            DaggerfallSkyImageKind.NightSteep => DaggerfallSkyRules.NightFillIndex,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "A band is not uniform.")
        };
    }

    /// <summary>The image and image column a band shows at a native column (see the type remarks).</summary>
    private (byte[] Image, int Column) Source(in FrameTerms terms, long column)
    {
        var s = (terms.YawTerm & 511) + column;
        var j = FloorDivide(s, DaggerfallSkyRules.QuarterColumns);
        var u = (int)(s - DaggerfallSkyRules.QuarterColumns * j);
        var quarter = (terms.YawTerm >> 9) + j;
        var image = _load == DaggerfallSkyLoad.Day && quarter == State.SunQuarter ? _imageB : _imageA;
        return (image!, u);
    }

    /// <summary>One native row of a band, at every image column of a plan.</summary>
    private void WriteRow(in FrameTerms terms, ColumnPlan columns, int nativeRow, Span<byte> destination)
    {
        if (nativeRow >= terms.BandRows)
        {
            destination.Fill(FillIndex);
            return;
        }

        var start = (terms.RowOffset + nativeRow) * ImageWidth;
        for (var x = 0; x < destination.Length; x++)
        {
            destination[x] = columns.Images[x][start + columns.ImageColumns[x]];
        }
    }

    /// <summary>A 16-bit FNV-1a digest of everything the pixels depend on besides the camera (the key's top bits).</summary>
    private static ulong Identity(DaggerfallSkyState state, DaggerfallSkyLoad load, uint[] colors, byte[]? imageA,
        byte[]? imageB, byte fillIndex, byte steepIndex)
    {
        unchecked
        {
            var hash = 14695981039346656037UL;
            Mix(ref hash, (uint)load);
            Mix(ref hash, (uint)state.View);
            Mix(ref hash, (uint)state.SunQuarter);
            Mix(ref hash, state.NightWeather);
            Mix(ref hash, fillIndex);
            Mix(ref hash, steepIndex);
            foreach (var color in colors)
            {
                Mix(ref hash, color);
            }

            MixImage(ref hash, imageA);
            MixImage(ref hash, imageB);
            return (hash ^ (hash >> 16) ^ (hash >> 32) ^ (hash >> 48)) & 0xFFFF;
        }
    }

    private static void MixImage(ref ulong hash, byte[]? image)
    {
        if (image is null)
        {
            Mix(ref hash, uint.MaxValue);
            return;
        }

        foreach (var texel in image)
        {
            Mix(ref hash, texel);
        }
    }

    private static void Mix(ref ulong hash, uint value)
    {
        unchecked
        {
            hash = (hash ^ value) * 1099511628211UL;
        }
    }

    /// <summary>One frame's camera terms: h, n, the image row offset, y' and what the frame shows.</summary>
    private readonly record struct FrameTerms(
        int Anchor,
        int BandRows,
        int RowOffset,
        int YawTerm,
        DaggerfallSkyImageKind Kind)
    {
        public bool IsBand => IsBandKind(Kind);
    }

    /// <summary>Per image column: the image and the image column a band shows there.</summary>
    private sealed class ColumnPlan
    {
        private ColumnPlan(byte[][] images, int[] imageColumns)
        {
            Images = images;
            ImageColumns = imageColumns;
        }

        public byte[][] Images { get; }

        public int[] ImageColumns { get; }

        public static ColumnPlan Create(DaggerfallSkyRenderer renderer, in FrameTerms terms, int width, int height)
        {
            var images = new byte[width][];
            var imageColumns = new int[width];
            for (var x = 0; x < width; x++)
            {
                var (image, column) = renderer.Source(terms, NativeColumn(x, width, height, renderer.State.View));
                images[x] = image;
                imageColumns[x] = column;
            }

            return new ColumnPlan(images, imageColumns);
        }
    }
}
