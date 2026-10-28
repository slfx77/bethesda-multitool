using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Battlespire;
using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.Worlds.Battlespire;

/// <summary>A sky sheet image as GAME.EXE draws it: 256 x 256 texels and the HTBL row 31 they read.</summary>
/// <param name="EntryName">The BSI.BSA entry the image came from (<c>SKY1.BSI</c>).</param>
/// <param name="Width">The width: 256.</param>
/// <param name="Height">The height: 256.</param>
/// <param name="Frames">Each frame's row-major texels, 65,536 each.</param>
/// <param name="Period">BHDR +0x10, the frame period in milliseconds (71 on the retail skies).</param>
/// <param name="Row31">HTBL row 31, 128 x555 words: texel t draws word t / 2.</param>
internal sealed record BattlespireSkyTexture(
    string EntryName,
    int Width,
    int Height,
    IReadOnlyList<byte[]> Frames,
    int Period,
    IReadOnlyList<ushort> Row31)
{
    /// <summary>
    ///     The sky texture of a BSI file, or why GAME.EXE's sky draw cannot take it: the file's LAST image (the texture cache
    ///     binds the entry's last), 256 x 256 at a 256-byte pitch, an 8,192-byte HTBL (whose row 31 the sheet draws at
    ///     L = 0x3F00), a frame period above 0 when it has more than one frame, and every texel even. ⚠ The even-texel rule is
    ///     BMT's (Assumed): GAME.EXE reads the u16 at byte t of the row, which an odd texel straddles (t = 255 reads past the
    ///     row); no retail sky holds an odd texel. An HTBL-less image would take the previous texture's ramp in the game
    ///     (lighting doc section 11), which BMT cannot know, so it is declined too.
    /// </summary>
    /// <param name="file">The parsed BSI file.</param>
    /// <param name="entryName">The entry's name, for the reason and the summary.</param>
    /// <returns>The texture, or null and the reason.</returns>
    public static (BattlespireSkyTexture? Texture, string? Reason) From(BsiFile file, string entryName)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentException.ThrowIfNullOrWhiteSpace(entryName);
        if (file.Images.Count == 0)
        {
            return (null, entryName + " holds no image");
        }

        var image = file.Images[^1];
        if (image.Width != BattlespireSkySheet.ImageSize || image.Height != BattlespireSkySheet.ImageSize)
        {
            return (null, string.Create(CultureInfo.InvariantCulture,
                $"{entryName} is {image.Width} x {image.Height}; GAME.EXE's sky draw reads a 256 x 256 image at a 256-byte pitch"));
        }

        if (image.FrameCount > 1 && image.FramePeriod <= 0)
        {
            return (null, string.Create(CultureInfo.InvariantCulture,
                $"{entryName} holds {image.FrameCount} frames and a frame period of {image.FramePeriod} (BHDR +0x10)"));
        }

        if (image.ReadLightRamp() is not { } ramp)
        {
            return (null, entryName + " carries no 8,192-byte HTBL, whose row 31 GAME.EXE draws the sheet with");
        }

        var frames = image.Frames.Select(static frame => frame.Indices).ToArray();
        if (frames.Any(static texels => texels.Any(static texel => (texel & 1) != 0)))
        {
            return (null, entryName + " holds an odd texel, which GAME.EXE's HTBL read would straddle (declined, Assumed)");
        }

        return (new BattlespireSkyTexture(entryName, image.Width, image.Height, frames, image.FramePeriod,
            ramp.Row(BattlespireSkySheet.LightRow).ToArray()), null);
    }
}

/// <summary>The water plane's image as GAME.EXE draws it: 128 x 128 texels a frame.</summary>
/// <param name="EntryName">The BSI.BSA entry the image came from (<c>WATER2.BSI</c>).</param>
/// <param name="Frames">Each frame's row-major texels, 16,384 each.</param>
/// <param name="Period">BHDR +0x10, the frame period in milliseconds (142 on WATER2.BSI).</param>
/// <param name="TintIndex">BHDR +0x12, the tint slot (1, WATER.001).</param>
internal sealed record BattlespireWaterTexture(
    string EntryName,
    IReadOnlyList<byte[]> Frames,
    int Period,
    int TintIndex)
{
    /// <summary>
    ///     The water texture of a BSI file, or why GAME.EXE's water draw cannot take it: the file's last image, 128 x 128, a
    ///     frame period above 0, tint slot 1 (WATER.001, the one table whose slot is known), and every texel even and below
    ///     64 (<see cref="BattlespireWaterPlane" />: GAME.EXE reads the tint row at byte t &lt;&lt; 6; Assumed decline).
    /// </summary>
    /// <param name="file">The parsed BSI file.</param>
    /// <param name="entryName">The entry's name.</param>
    /// <returns>The texture, or null and the reason.</returns>
    public static (BattlespireWaterTexture? Texture, string? Reason) From(BsiFile file, string entryName)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentException.ThrowIfNullOrWhiteSpace(entryName);
        if (file.Images.Count == 0)
        {
            return (null, entryName + " holds no image");
        }

        var image = file.Images[^1];
        if (image.Width != BattlespireWaterPlane.ImageSize || image.Height != BattlespireWaterPlane.ImageSize)
        {
            return (null, string.Create(CultureInfo.InvariantCulture,
                $"{entryName} is {image.Width} x {image.Height}; GAME.EXE's water draw reads a 128 x 128 image"));
        }

        if (image.FramePeriod <= 0)
        {
            return (null, string.Create(CultureInfo.InvariantCulture,
                $"{entryName} has a frame period of {image.FramePeriod} (BHDR +0x10)"));
        }

        if (image.TintIndex != BattlespireWaterPlane.TintSlotWaterTable)
        {
            return (null, string.Create(CultureInfo.InvariantCulture,
                $"{entryName} names tint slot {image.TintIndex} (BHDR +0x12); only slot 1, WATER.001, is known"));
        }

        var frames = image.Frames.Select(static frame => frame.Indices).ToArray();
        if (frames.Any(static texels =>
                texels.Any(static texel => (texel & 1) != 0 || texel > BattlespireWaterPlane.MaximumTexel)))
        {
            return (null, entryName + " holds an odd texel or one above 63, whose tint row GAME.EXE's read would not " +
                          "find in WATER.001 (declined, Assumed)");
        }

        return (new BattlespireWaterTexture(entryName, frames, image.FramePeriod, image.TintIndex), null);
    }
}

/// <summary>Image rows a plane covers: <see cref="First" /> to <see cref="Last" /> inclusive, or none.</summary>
/// <param name="First">The first covered row.</param>
/// <param name="Last">The last covered row, below <paramref name="First" /> for none.</param>
internal readonly record struct BattlespireRowSpan(int First, int Last)
{
    /// <summary>No rows.</summary>
    public static BattlespireRowSpan None => new(0, -1);

    /// <summary>Whether no row is covered.</summary>
    public bool IsEmpty => Last < First;

    /// <summary>Whether a row is covered.</summary>
    /// <param name="row">The row.</param>
    /// <returns>True when First &lt;= row &lt;= Last.</returns>
    public bool Contains(int row)
    {
        return row >= First && row <= Last;
    }
}

/// <summary>Which evaluation a caller asks <see cref="BattlespireEnvironmentRenderer.Words" /> for.</summary>
internal enum BattlespireEnvironmentPath
{
    /// <summary>The row path when the camera's right vector is level, else the pixel path (what <c>Fill</c> uses).</summary>
    Automatic,

    /// <summary>One depth and one haze level a row; requires a level right vector.</summary>
    PerRow,

    /// <summary>The depth and the haze level of every pixel.</summary>
    PerPixel
}

/// <summary>One frame's environment image: its size, the camera, the clock terms and the rows each plane covers.</summary>
internal readonly record struct BattlespireEnvironmentImage
{
    /// <summary>The image width in texels.</summary>
    public required int Width { get; init; }

    /// <summary>The image height in texels.</summary>
    public required int Height { get; init; }

    /// <summary>The viewport width the image is drawn over.</summary>
    public required int ViewportWidth { get; init; }

    /// <summary>The viewport height the image is drawn over.</summary>
    public required int ViewportHeight { get; init; }

    /// <summary>The camera frame the image is for.</summary>
    public required CameraFrame Camera { get; init; }

    /// <summary>The render clock the frame stands for, in milliseconds.</summary>
    public required int RenderClock { get; init; }

    /// <summary>Whether the eye is under water (U-1: the water level below the eye's y, strictly).</summary>
    public required bool UnderWater { get; init; }

    /// <summary>The rows the sky sheet covers.</summary>
    public required BattlespireRowSpan SkyRows { get; init; }

    /// <summary>The rows the water plane covers.</summary>
    public required BattlespireRowSpan WaterRows { get; init; }

    /// <summary>The sky's scroll step s.</summary>
    public required int SkyStep { get; init; }

    /// <summary>The sky image's frame.</summary>
    public required int SkyFrame { get; init; }

    /// <summary>The water image's frame.</summary>
    public required int WaterFrame { get; init; }

    /// <summary>A key that changes whenever the pixels do at the same size.</summary>
    public required ulong ContentKey { get; init; }
}

/// <summary>
///     What GAME.EXE draws beyond a Battlespire level's geometry, as one screen background
///     (docs/formats/battlespire-game-exe-sky-water-20261027.md section 7): the line's frame clear, the sky sheet and the
///     water plane where no geometry covers the view, in the state above or below water, evaluated per pixel at the view's
///     resolution. Immutable, so a live view and a capture may use one instance at once; every file is read before it is
///     built (<see cref="BattlespireWorldEnvironment" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>Per pixel</b> (section 7.2), for the image texel center (x + 0.5, y + 0.5): x' = (2 (x + 0.5) / W - 1) / M11
///         and y' = (1 - 2 (y + 0.5) / H) / M22, d = F + x' R + y' U in the game frame (x, -y, -z of the document's), whose
///         forward component is 1, so a plane hit at t lies t world units deep. The color starts as the state's clear. In a
///         row the sky's clipped quad covers, t = (H_sky - eye y) / d.y and Q = t d give the texel at (v, u)
///         (<see cref="BattlespireSkySheet.Texel" />), which draws HTBL row 31's word t / 2 hazed at depth t. In a row the
///         water's clipped quad covers, the water draws over the background always and over the sky only where the sky lies
///         farther than the surface (W-6): the WATER2 texel w at the water's own Q tints the color through WATER.001 at level
///         w / 2, then the result is hazed at the water's depth. The output is the x555 color widened by bit replication
///         (<see cref="BsiDisplayPalette.ExpandX555" />, Assumed as for every Battlespire color).
///     </para>
///     <para>
///         <b>Rows</b> (S-4, W-2): each quad (+-S about the world origin) is clipped in double precision against the near
///         plane 10, the far plane 10 S and the four sides of BMT's frustum from M11 and M22; the covered rows run from
///         floor(min) to floor(max) of the clipped polygon's projected y, clamped to the image, and every pixel of a covered
///         row draws the plane, as GAME.EXE's full-width spans do. A camera whose right vector is level (every Shared walk,
///         fly and orbit camera) has one depth and one haze level a row, so the row path hoists them (the same arithmetic in
///         the same order as the pixel path, so both give the same image); a rolled camera takes the pixel path, which draws
///         the exact plane where GAME.EXE keeps one depth per row and draws no plane (S-12, stated).
///     </para>
///     <para>
///         <b>States</b> (U-1): under water when the water level is below the eye's y, strictly (300 against 300.001); the
///         clear 0x109A, HAZE.666, far 1024 and start 8 replace the line's. Without HAZE.666 the under-water state shows its
///         clear alone and the summary says why.
///     </para>
///     <para>
///         <b>Key</b>: a 64-bit FNV-1a of the renderer's identity (settings, textures, tables) and what the pixels read: the
///         image and viewport sizes, the eye's y (Q is eye-relative, so the eye's x and z change the image only through the
///         covered rows, which the key holds), the camera's forward, right and up, M11 and M22, both row spans, the state,
///         and the sky step and frame and the water frame of a plane some row shows. A still camera refills only when a shown
///         sky steps (10 times a second at the divisor 100) or a shown water's frame turns (7 times a second).
///     </para>
///     <para>
///         <b>Stated approximations</b> (section 6.1): per pixel at the view's resolution, no pixel pairs or 32-pixel
///         blocks, the exact plane depth instead of the float32 row depths (V-4, V-5; the water's is a native-raster texture
///         phase shift visible near the horizon, not hidden by haze), no row 480 over row 0 (V-1), BMT's lens, the view
///         weights of view size 7 at full resolution, a standing eye, no roll, the main area's state, double arithmetic with
///         truncation where GAME.EXE runs the x87 at 24-bit precision toward zero, the v origin's possible 1/256-texel offset
///         not reproduced, pixel centers.
///     </para>
/// </remarks>
internal sealed class BattlespireEnvironmentRenderer
{
    private const int HazeIndices = BattlespireColorTables.Levels + 1;
    private const int NoHazeIndex = BattlespireColorTables.Levels;
    private const int SkySlots = BsiLightRamp.RowWords;
    private const int TintLevels = BattlespireColorTables.Levels;
    private const int SkyFrameTexels = BattlespireSkySheet.ImageSize * BattlespireSkySheet.ImageSize;
    private const int WaterFrameTexels = BattlespireWaterPlane.ImageSize * BattlespireWaterPlane.ImageSize;
    private const int MaximumClipVertices = 16;

    /// <summary>
    ///     The smallest sky quad drawn: S of 2 (a far of 1 gives 50). GAME.EXE's step divides by trunc(S), so a far of 0
    ///     would divide by zero there; no retail line comes near (the smallest far is 1024).
    /// </summary>
    private const double MinimumSkySize = 2;

    /// <summary>
    ///     The largest sky quad drawn: S of 33,554,430, so -S/2 + s stays an integer below 2^24, which float32 holds
    ///     exactly whatever the rounding (<see cref="BattlespireSkySheet.OriginBits" />), and trunc(S) fits an int. Every
    ///     retail S is at most 175,000; a larger far comes only from an edited LEVELS.TXT.
    /// </summary>
    private const double MaximumSkySize = 33_554_430;

    private const ulong FnvOffset = 14695981039346656037UL;
    private const ulong FnvPrime = 1099511628211UL;

    private static readonly uint[] PackedColors = BuildPackedColors();

    private readonly byte[][] _skyFrames;
    private readonly byte[][] _waterFrames;
    private readonly StateTables _above;
    private readonly StateTables? _under;
    private readonly ulong _identity;
    private readonly int _skyTruncatedSize;
    private readonly int _waterOrigin;

    private BattlespireEnvironmentRenderer(BattlespireEnvironmentSettings settings, BattlespireSkyTexture? sky,
        BattlespireWaterTexture? water, BattlespireColorTables? lineHaze, BattlespireColorTables? underWaterHaze,
        BattlespireColorTables? tint, IReadOnlyList<string> reasons)
    {
        Settings = settings;
        Sky = sky;
        Water = water;
        LineHaze = lineHaze;
        UnderWaterHaze = underWaterHaze;
        Tint = tint;
        Reasons = reasons;
        _skyFrames = sky is null ? Array.Empty<byte[]>() : sky.Frames.ToArray();
        _waterFrames = water is null ? Array.Empty<byte[]>() : water.Frames.ToArray();
        _skyTruncatedSize = settings.Sky is { } sheet && sky is not null ? (int)Math.Truncate(sheet.Size) : 0;
        _waterOrigin = settings.Water is { } plane ? BattlespireSkySheet.Origin(plane.Size, 0) : 0;
        _above = new StateTables(settings.ClearWord, settings.Haze, lineHaze, sky?.Row31, tint);
        _under = underWaterHaze is null
            ? null
            : new StateTables(BattlespireEnvironmentSettings.UnderWaterClearWord, BattlespireHaze.UnderWater,
                underWaterHaze, sky?.Row31, tint);
        _identity = Identity(settings, sky, water, lineHaze, underWaterHaze, tint);
    }

    /// <summary>The line's settings.</summary>
    public BattlespireEnvironmentSettings Settings { get; }

    /// <summary>The sky image the renderer draws, or null when it draws no sky.</summary>
    public BattlespireSkyTexture? Sky { get; }

    /// <summary>The water image the renderer draws, or null when it draws no water.</summary>
    public BattlespireWaterTexture? Water { get; }

    /// <summary>The line's haze table, or null when it did not read.</summary>
    public BattlespireColorTables? LineHaze { get; }

    /// <summary>HAZE.666, or null when it did not read.</summary>
    public BattlespireColorTables? UnderWaterHaze { get; }

    /// <summary>WATER.001, or null when it did not read or the line has no water.</summary>
    public BattlespireColorTables? Tint { get; }

    /// <summary>Why an element or the under-water state is not drawn, in the order found.</summary>
    public IReadOnlyList<string> Reasons { get; }

    /// <summary>Whether the sky sheet is drawn.</summary>
    public bool DrawsSky => Sky is not null;

    /// <summary>Whether the water plane is drawn.</summary>
    public bool DrawsWater => Water is not null;

    /// <summary>Whether the under-water state draws its sky and water (HAZE.666 read).</summary>
    public bool ModelsUnderWater => _under is not null;

    /// <summary>Whether the clock moves the image: the sky drifts and the water's frames turn.</summary>
    public bool IsAnimated => DrawsSky || DrawsWater;

    /// <summary>The line's clear above water, widened by bit replication.</summary>
    public (byte Red, byte Green, byte Blue) ClearColor => BsiDisplayPalette.ExpandX555(Settings.ClearWord);

    /// <summary>
    ///     Builds a renderer from every input the loader read: an element is drawn only when every input GAME.EXE reads for
    ///     it is present (the sky its image and the line's haze table; the water its image, WATER.001 and the line's haze
    ///     table); a missing one declines that element only, and <see cref="Summary" /> names it.
    /// </summary>
    /// <param name="settings">The line's settings.</param>
    /// <param name="sky">The sky image, or null.</param>
    /// <param name="water">The water image, or null.</param>
    /// <param name="lineHaze">The line's haze table, or null.</param>
    /// <param name="underWaterHaze">HAZE.666, or null.</param>
    /// <param name="tint">WATER.001, or null.</param>
    /// <param name="reasons">Why inputs did not read, in the order found.</param>
    /// <returns>The renderer.</returns>
    /// <exception cref="ArgumentException">A texture's frames are not the sizes GAME.EXE reads.</exception>
    public static BattlespireEnvironmentRenderer Create(BattlespireEnvironmentSettings settings,
        BattlespireSkyTexture? sky, BattlespireWaterTexture? water, BattlespireColorTables? lineHaze,
        BattlespireColorTables? underWaterHaze, BattlespireColorTables? tint, IReadOnlyList<string> reasons)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(reasons);
        Require(sky);
        Require(water);
        var notes = new List<string>(reasons);
        var sizeInRange = settings.Sky is { Size: >= MinimumSkySize and <= MaximumSkySize };
        var drawsSky = sizeInRange && sky is not null && lineHaze is not null;
        var drawsWater = settings.Water is not null && water is not null && lineHaze is not null && tint is not null;
        if (settings.Sky is { } sheet && !drawsSky)
        {
            notes.Add(sizeInRange
                ? "the sky sheet " + sheet.Name + " is not drawn: its image or the line's " + settings.Haze.FileName +
                  " did not read"
                : string.Create(CultureInfo.InvariantCulture,
                    $"the sky sheet {sheet.Name} is not drawn: its quad's half extent S = 50 x far {settings.Far} lies " +
                    $"outside 2 to 33,554,430, where GAME.EXE's step and float origin hold exactly"));
        }

        if (settings.Water is not null && !drawsWater)
        {
            notes.Add("the water plane is not drawn: " + BattlespireWaterPlane.ImageName + ", " +
                      BattlespireWaterPlane.TintTableName + " or the line's " + settings.Haze.FileName + " did not read");
        }

        return new BattlespireEnvironmentRenderer(settings, drawsSky ? sky : null, drawsWater ? water : null, lineHaze,
            underWaterHaze, drawsWater ? tint : null, notes.AsReadOnly());
    }

    /// <summary>The image size for a viewport (<see cref="ScreenBackgroundImageSize.Of" />).</summary>
    /// <param name="viewportWidth">The viewport width, 1 to 16,384.</param>
    /// <param name="viewportHeight">The viewport height, 1 to 16,384.</param>
    /// <returns>The image size.</returns>
    public static (int Width, int Height) ImageSize(int viewportWidth, int viewportHeight)
    {
        return ScreenBackgroundImageSize.Of(viewportWidth, viewportHeight);
    }

    /// <summary>Describes one frame's image (allocation-free; see the type remarks for the key).</summary>
    /// <param name="viewportWidth">The viewport width.</param>
    /// <param name="viewportHeight">The viewport height.</param>
    /// <param name="camera">The frame's camera, in document coordinates.</param>
    /// <param name="frame">The host's background frame counter.</param>
    /// <returns>The image.</returns>
    public BattlespireEnvironmentImage Describe(int viewportWidth, int viewportHeight, CameraFrame camera, long frame)
    {
        ArgumentNullException.ThrowIfNull(camera);
        var (width, height) = ImageSize(viewportWidth, viewportHeight);
        var clock = BattlespireEnvironmentClock.RenderClock(frame);
        var view = new ViewBasis(camera);
        var underWater = IsUnderWater(view.EyeY);
        var drawn = view.Perspective && (!underWater || _under is not null);
        var skyRows = drawn && DrawsSky
            ? CoveredRows(SkyPlaneY(view.EyeY), Settings.Sky!.Size, view, height)
            : BattlespireRowSpan.None;
        var waterRows = drawn && DrawsWater
            ? CoveredRows(Settings.WaterLevel, Settings.Water!.Size, view, height)
            : BattlespireRowSpan.None;
        var image = new BattlespireEnvironmentImage
        {
            Width = width,
            Height = height,
            ViewportWidth = viewportWidth,
            ViewportHeight = viewportHeight,
            Camera = camera,
            RenderClock = clock,
            UnderWater = underWater,
            SkyRows = skyRows,
            WaterRows = waterRows,
            SkyStep = DrawsSky ? BattlespireSkySheet.Step(clock, Settings.Sky!.Divisor, _skyTruncatedSize) : 0,
            SkyFrame = DrawsSky ? FrameOf(clock, Sky!.Period, _skyFrames.Length) : 0,
            WaterFrame = DrawsWater ? FrameOf(clock, Water!.Period, _waterFrames.Length) : 0,
            ContentKey = 0
        };
        return image with { ContentKey = KeyOf(image, view) };
    }

    /// <summary>Whether a request's eye is under water (U-1): the line's water level below the eye's y, strictly.</summary>
    /// <param name="eyeY">The eye's world y, y down.</param>
    /// <returns>True when under water.</returns>
    public bool IsUnderWater(double eyeY)
    {
        return Settings.WaterLevel < eyeY;
    }

    /// <summary>Whether an image is evaluated by the row path: the camera's right vector has no vertical component.</summary>
    /// <param name="image">An image this renderer described.</param>
    /// <returns>True for the row path.</returns>
    public static bool UsesRowPath(in BattlespireEnvironmentImage image)
    {
        return (BitConverter.SingleToUInt32Bits(image.Camera.Pose.Right.Y) & 0x7FFF_FFFFu) == 0;
    }

    /// <summary>Writes every pixel of a described image (see the type remarks).</summary>
    /// <param name="image">An image this renderer described.</param>
    /// <param name="pixels">The image's rows.</param>
    /// <exception cref="ArgumentException">The rows are not the image's size.</exception>
    public void Fill(in BattlespireEnvironmentImage image, ScreenBackgroundPixels pixels)
    {
        if (pixels.Width != image.Width || pixels.Height != image.Height)
        {
            throw new ArgumentException("The rows are not the described image's size.", nameof(pixels));
        }

        var pass = new ImagePass(this, image);
        var rowPath = UsesRowPath(image);
        var words = new ushort[image.Width];
        for (var y = 0; y < image.Height; y++)
        {
            pass.Row(y, words, rowPath);
            var row = pixels.Row(y);
            for (var x = 0; x < words.Length; x++)
            {
                row[x] = PackedColors[words[x] & 0x7FFF];
            }
        }
    }

    /// <summary>A described image's x555 colors, row major, by a chosen path (the tests compare the paths).</summary>
    /// <param name="image">An image this renderer described.</param>
    /// <param name="path">The evaluation.</param>
    /// <returns>Width x height x555 words.</returns>
    /// <exception cref="InvalidOperationException">The row path is asked of a rolled camera.</exception>
    public ushort[] Words(in BattlespireEnvironmentImage image, BattlespireEnvironmentPath path)
    {
        if (path == BattlespireEnvironmentPath.PerRow && !UsesRowPath(image))
        {
            throw new InvalidOperationException("The row path needs a camera whose right vector is level.");
        }

        var rowPath = path switch
        {
            BattlespireEnvironmentPath.PerRow => true,
            BattlespireEnvironmentPath.PerPixel => false,
            _ => UsesRowPath(image)
        };
        var pass = new ImagePass(this, image);
        var words = new ushort[image.Width * image.Height];
        for (var y = 0; y < image.Height; y++)
        {
            pass.Row(y, words.AsSpan(y * image.Width, image.Width), rowPath);
        }

        return words;
    }

    /// <summary>One pixel's x555 color by the pixel path: the exact rule of the type remarks.</summary>
    /// <param name="image">An image this renderer described.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The color <see cref="Fill" /> widens.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The pixel is outside the image.</exception>
    public ushort Pixel(in BattlespireEnvironmentImage image, int x, int y)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(x);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(x, image.Width);
        ArgumentOutOfRangeException.ThrowIfNegative(y);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(y, image.Height);
        return new ImagePass(this, image).Pixel(x, y);
    }

    /// <summary>The Inspection panel's Background line and the capture receipt's description.</summary>
    /// <returns>What is drawn, from which inputs, and what is not.</returns>
    public string Summary()
    {
        var culture = CultureInfo.InvariantCulture;
        var (red, green, blue) = ClearColor;
        var builder = new StringBuilder();
        builder.Append(culture,
            $"({red}, {green}, {blue}), GAME.EXE's frame clear 0x{Settings.ClearWord:X4} of LEVELS.TXT line {Settings.Line} ");
        builder.Append(culture, $"({Settings.Code}, haze {Settings.Haze.Table}), with what it draws beyond the level's ");
        builder.Append("geometry (docs/formats/battlespire-game-exe-sky-water-20261027.md)");
        if (Sky is { } sky && Settings.Sky is { } sheet)
        {
            builder.Append(culture,
                $"; the sky sheet {sky.EntryName} (the first BSI.BSA entry GAME.EXE's findfirst {BattlespireBsiLookup.PatternFor(sheet.Stem)} ");
            builder.Append(culture,
                $"matches; {sky.Width} x {sky.Height}, full bright at HTBL row 31) {BattlespireSkySheet.DescribeHeight(sheet.PlaneOffset)}, ");
            builder.Append(culture,
                $"drawn in full screen rows over its clipped quad of +-{sheet.Size:N0} world units about the world origin, its ");
            builder.Append("texture anchored to the eye, one texel each 2.83 world units along the world diagonals, drifting ");
            builder.Append(culture,
                $"toward native +z (the map's top) {BattlespireSkySheet.DriftPerSecond(sheet.Size, sheet.Divisor):0.#} world units ");
            builder.Append(culture, $"a second, hazed one level a row by {Settings.Haze.Describe()}; the state after the ");
            builder.Append("full-screen interface last closed above water in the main area (Assumed): a step each 100 ms and ");
            builder.Append("the quad from the line's far (after a load GAME.EXE steps each 150 ms, from the far in effect ");
            builder.Append("before the load)");
        }

        if (Water is { } water && Settings.Water is { } plane)
        {
            builder.Append(culture,
                $"; the water plane {water.EntryName} at y {plane.Level} ({water.Frames.Count} frames of {water.Period} ms, ");
            builder.Append(culture,
                $"+-{plane.Size:N0} world units), tinting what lies behind it through {BattlespireWaterPlane.TintTableName} ");
            builder.Append("and hazed at its own depth, drawn where no geometry covers the view (the geometry behind the ");
            builder.Append("surface is not tinted)");
        }

        if (Settings.WaterNote is { } note)
        {
            builder.Append("; ").Append(note);
        }

        AppendUnderWater(builder);
        builder.Append(culture,
            $"; evaluated per pixel at the view's resolution, the clock sampled {BattlespireEnvironmentClock.FramesPerSecond:0} ");
        builder.Append("times a second (Assumed), with the view weights of view size 7 at full resolution (Assumed, whatever ");
        builder.Append("SCREEN.DAT holds). Not shown: haze on the geometry, the under-water ambient 6144 and the player ");
        builder.Append("light, pixel pairs and 32-pixel blocks, state transitions, the door zones (a door state: after a door ");
        builder.Append("GAME.EXE clears to (8, 8, 8))");
        if (Reasons.Count > 0)
        {
            builder.Append(". Not drawn: ").Append(string.Join("; ", Reasons));
        }

        return builder.ToString();
    }

    private void AppendUnderWater(StringBuilder builder)
    {
        var culture = CultureInfo.InvariantCulture;
        var (red, green, blue) = BsiDisplayPalette.ExpandX555(BattlespireEnvironmentSettings.UnderWaterClearWord);
        var below = Settings.WaterLevel == BattlespireWaterPlane.NoWater
            ? "below y 10,000, which no retail level reaches"
            : string.Create(culture, $"below y {Settings.WaterLevel}");
        builder.Append(culture, $"; under water (the eye {below}): the clear 0x109A, ({red}, {green}, {blue}), ");
        builder.Append(ModelsUnderWater
            ? "and " + BattlespireHaze.UnderWater.Describe()
            : "alone, since " + BattlespireHaze.UnderWater.FileName + " did not read");
    }

    /// <summary>The sky plane's world y for an eye.</summary>
    private double SkyPlaneY(double eyeY)
    {
        return BattlespireSkySheet.PlaneY(Settings.Sky!.PlaneOffset, eyeY);
    }

    private static int FrameOf(int clock, int period, int frames)
    {
        return frames <= 1 ? 0 : BattlespireWaterPlane.Frame(clock, period, frames);
    }

    private static void Require(BattlespireSkyTexture? sky)
    {
        if (sky is null)
        {
            return;
        }

        if (sky.Frames.Count == 0 || sky.Frames.Any(static frame => frame.Length != SkyFrameTexels) ||
            sky.Row31.Count != SkySlots || (sky.Frames.Count > 1 && sky.Period <= 0))
        {
            throw new ArgumentException("A sky texture holds 256 x 256 frames, a 128-word row 31 and a period for its " +
                                        "frames.", nameof(sky));
        }
    }

    private static void Require(BattlespireWaterTexture? water)
    {
        if (water is null)
        {
            return;
        }

        if (water.Frames.Count == 0 || water.Frames.Any(static frame => frame.Length != WaterFrameTexels) ||
            water.Period <= 0)
        {
            throw new ArgumentException("A water texture holds 128 x 128 frames and a positive period.", nameof(water));
        }
    }

    /// <summary>
    ///     The image rows a horizontal quad (+-size, planeY, +-size) covers: the quad clipped in camera space against the near
    ///     plane, the far plane 10 S and the frustum's four sides, its projected rows from floor(min) to floor(max).
    /// </summary>
    private static BattlespireRowSpan CoveredRows(double planeY, double size, in ViewBasis view, int height)
    {
        Span<double> first = stackalloc double[MaximumClipVertices * 3];
        Span<double> second = stackalloc double[MaximumClipVertices * 3];
        view.ToCamera(-size, planeY, -size, first, 0);
        view.ToCamera(size, planeY, -size, first, 1);
        view.ToCamera(size, planeY, size, first, 2);
        view.ToCamera(-size, planeY, size, first, 3);
        var count = 4;
        var far = BattlespireSkySheet.FarFactor * size;
        for (var plane = 0; plane < 6 && count > 0; plane++)
        {
            count = (plane & 1) == 0
                ? Clip(first, count, second, plane, far, view)
                : Clip(second, count, first, plane, far, view);
        }

        if (count == 0)
        {
            return BattlespireRowSpan.None;
        }

        // Six planes alternate the buffers, so the clipped polygon ends in the first one.
        var minimum = double.PositiveInfinity;
        var maximum = double.NegativeInfinity;
        for (var i = 0; i < count; i++)
        {
            var row = (1 - first[3 * i + 1] * view.M22 / first[3 * i + 2]) / 2 * height;
            minimum = Math.Min(minimum, row);
            maximum = Math.Max(maximum, row);
        }

        var top = Math.Max(0, Math.Floor(minimum));
        var bottom = Math.Min(height - 1, Math.Floor(maximum));
        return top <= bottom ? new BattlespireRowSpan((int)top, (int)bottom) : BattlespireRowSpan.None;
    }

    /// <summary>One Sutherland-Hodgman pass of a camera-space polygon against one plane.</summary>
    private static int Clip(ReadOnlySpan<double> input, int count, Span<double> output, int plane, double far,
        in ViewBasis view)
    {
        var written = 0;
        for (var i = 0; i < count; i++)
        {
            var j = i + 1 == count ? 0 : i + 1;
            var from = Distance(input, i, plane, far, view);
            var to = Distance(input, j, plane, far, view);
            if (from >= 0 && written < MaximumClipVertices)
            {
                input.Slice(3 * i, 3).CopyTo(output[(3 * written)..]);
                written++;
            }

            if ((from >= 0) != (to >= 0) && written < MaximumClipVertices)
            {
                var s = from / (from - to);
                for (var axis = 0; axis < 3; axis++)
                {
                    output[3 * written + axis] = input[3 * i + axis] + (input[3 * j + axis] - input[3 * i + axis]) * s;
                }

                written++;
            }
        }

        return written;
    }

    /// <summary>A camera-space vertex's signed distance inside one clip plane (nonnegative inside).</summary>
    private static double Distance(ReadOnlySpan<double> vertices, int index, int plane, double far, in ViewBasis view)
    {
        var x = vertices[3 * index];
        var y = vertices[3 * index + 1];
        var z = vertices[3 * index + 2];
        return plane switch
        {
            0 => z - BattlespireSkySheet.NearPlane,
            1 => far - z,
            2 => z - x * view.M11,
            3 => z + x * view.M11,
            4 => z - y * view.M22,
            _ => z + y * view.M22
        };
    }

    private ulong KeyOf(in BattlespireEnvironmentImage image, in ViewBasis view)
    {
        var pose = image.Camera.Pose;
        var hash = _identity;
        Mix(ref hash, Pair(image.Width, image.Height));
        Mix(ref hash, Pair(image.ViewportWidth, image.ViewportHeight));
        Mix(ref hash, BitConverter.SingleToUInt32Bits(pose.Position.Y));
        Mix(ref hash, Bits(pose.Forward.X, pose.Forward.Y));
        Mix(ref hash, Bits(pose.Forward.Z, pose.Right.X));
        Mix(ref hash, Bits(pose.Right.Y, pose.Right.Z));
        Mix(ref hash, Bits(pose.Up.X, pose.Up.Y));
        Mix(ref hash, Bits(pose.Up.Z, image.Camera.Projection.M11));
        Mix(ref hash, Bits(image.Camera.Projection.M22, view.Perspective ? 1f : 0f));
        Mix(ref hash, Pair(image.SkyRows.First, image.SkyRows.Last));
        Mix(ref hash, Pair(image.WaterRows.First, image.WaterRows.Last));

        // A plane no row shows reads no clock, so its step and frame stay out of the key (no refill for them).
        Mix(ref hash, image.SkyRows.IsEmpty ? ulong.MaxValue : Pair(image.SkyStep, image.SkyFrame));
        Mix(ref hash, Pair(image.WaterRows.IsEmpty ? -1 : image.WaterFrame, image.UnderWater ? 1 : 0));
        return hash;
    }

    /// <summary>Two 32-bit values in one 64-bit word, the first in the high half.</summary>
    private static ulong Pair(int high, int low)
    {
        return unchecked(((ulong)(uint)high << 32) | (uint)low);
    }

    private static ulong Bits(float first, float second)
    {
        return ((ulong)BitConverter.SingleToUInt32Bits(first) << 32) | BitConverter.SingleToUInt32Bits(second);
    }

    /// <summary>A 64-bit FNV-1a digest of everything the pixels depend on besides the frame's camera and clock.</summary>
    private static ulong Identity(BattlespireEnvironmentSettings settings, BattlespireSkyTexture? sky,
        BattlespireWaterTexture? water, BattlespireColorTables? lineHaze, BattlespireColorTables? underWaterHaze,
        BattlespireColorTables? tint)
    {
        var hash = FnvOffset;
        Mix(ref hash, Pair(settings.Line, settings.ClearWord));
        Mix(ref hash, Pair(settings.Haze.Table, settings.Haze.Far));
        Mix(ref hash, Pair(settings.Haze.Start, settings.WaterLevel));
        MixText(ref hash, settings.Sky?.Stem);
        Mix(ref hash, Pair(settings.Sky?.PlaneOffset ?? int.MinValue, settings.Sky?.Divisor ?? 0));
        Mix(ref hash, BitConverter.DoubleToUInt64Bits(settings.Sky?.Size ?? 0));
        Mix(ref hash, BitConverter.DoubleToUInt64Bits(settings.Water?.Size ?? 0));
        MixText(ref hash, sky?.EntryName);
        if (sky is not null)
        {
            Mix(ref hash, (ulong)(uint)sky.Period);
            foreach (var word in sky.Row31)
            {
                Mix(ref hash, word);
            }

            foreach (var frame in sky.Frames)
            {
                MixBytes(ref hash, frame);
            }
        }

        MixText(ref hash, water?.EntryName);
        if (water is not null)
        {
            Mix(ref hash, (ulong)(uint)water.Period);
            foreach (var frame in water.Frames)
            {
                MixBytes(ref hash, frame);
            }
        }

        MixText(ref hash, lineHaze?.Sha256);
        MixText(ref hash, underWaterHaze?.Sha256);
        MixText(ref hash, tint?.Sha256);
        return hash;
    }

    private static void MixText(ref ulong hash, string? text)
    {
        if (text is null)
        {
            Mix(ref hash, ulong.MaxValue);
            return;
        }

        foreach (var character in text)
        {
            Mix(ref hash, character);
        }

        Mix(ref hash, (ulong)text.Length);
    }

    private static void MixBytes(ref ulong hash, byte[] bytes)
    {
        unchecked
        {
            foreach (var value in bytes)
            {
                hash = (hash ^ value) * FnvPrime;
            }
        }
    }

    private static void Mix(ref ulong hash, ulong value)
    {
        unchecked
        {
            for (var shift = 0; shift < 64; shift += 8)
            {
                hash = (hash ^ ((value >> shift) & 0xFF)) * FnvPrime;
            }
        }
    }

    private static uint[] BuildPackedColors()
    {
        var colors = new uint[0x8000];
        for (var color = 0; color < colors.Length; color++)
        {
            var (red, green, blue) = BsiDisplayPalette.ExpandX555(color);
            colors[color] = ScreenBackgroundPixels.Pack(red, green, blue);
        }

        return colors;
    }

    /// <summary>The camera in the game frame (x, -y, -z of the document, world units) and the projection's scales.</summary>
    private readonly struct ViewBasis
    {
        public ViewBasis(CameraFrame camera)
        {
            const double scale = BattlespireWorldFrame.NativeUnitsPerWorldUnit;
            var pose = camera.Pose;
            EyeX = pose.Position.X / scale;
            EyeY = -pose.Position.Y / scale;
            EyeZ = -pose.Position.Z / scale;
            Fx = pose.Forward.X;
            Fy = -(double)pose.Forward.Y;
            Fz = -(double)pose.Forward.Z;
            Rx = pose.Right.X;
            Ry = -(double)pose.Right.Y;
            Rz = -(double)pose.Right.Z;
            Ux = pose.Up.X;
            Uy = -(double)pose.Up.Y;
            Uz = -(double)pose.Up.Z;
            M11 = camera.Projection.M11;
            M22 = camera.Projection.M22;
            Perspective = camera.Lens.IsPerspective;
        }

        public double EyeX { get; }

        public double EyeY { get; }

        public double EyeZ { get; }

        public double Fx { get; }

        public double Fy { get; }

        public double Fz { get; }

        public double Rx { get; }

        public double Ry { get; }

        public double Rz { get; }

        public double Ux { get; }

        public double Uy { get; }

        public double Uz { get; }

        public double M11 { get; }

        public double M22 { get; }

        public bool Perspective { get; }

        /// <summary>Writes a game-frame point's camera-space (right, up, forward) coordinates at a vertex slot.</summary>
        public void ToCamera(double x, double y, double z, Span<double> vertices, int index)
        {
            var dx = x - EyeX;
            var dy = y - EyeY;
            var dz = z - EyeZ;
            vertices[3 * index] = dx * Rx + dy * Ry + dz * Rz;
            vertices[3 * index + 1] = dx * Ux + dy * Uy + dz * Uz;
            vertices[3 * index + 2] = dx * Fx + dy * Fy + dz * Fz;
        }
    }

    /// <summary>One state's colors: its clear, its haze, and the hazed sky and tinted clear by level.</summary>
    private sealed class StateTables
    {
        public StateTables(ushort clearWord, BattlespireHazeInputs haze, BattlespireColorTables? table,
            IReadOnlyList<ushort>? row31, BattlespireColorTables? tint)
        {
            ClearWord = clearWord;
            Haze = haze;
            Table = table;
            SkyWords = table is null || row31 is null ? [] : SkyColors(table, row31);
            WaterOverClear = table is null || tint is null ? [] : TintedClears(clearWord, table, tint);
        }

        public ushort ClearWord { get; }

        public BattlespireHazeInputs Haze { get; }

        public BattlespireColorTables? Table { get; }

        /// <summary>Row 31's word for slot k hazed at level l, at l x 128 + k (level 32: unhazed).</summary>
        public ushort[] SkyWords { get; }

        /// <summary>The clear tinted at level m and hazed at level l, at l x 32 + m (level 32: unhazed).</summary>
        public ushort[] WaterOverClear { get; }

        /// <summary>The haze index of a depth: the level, or 32 for no haze.</summary>
        public int HazeIndex(double depth)
        {
            return BattlespireHaze.Level(depth, Haze) ?? NoHazeIndex;
        }

        /// <summary>A color hazed at an index (32: unhazed).</summary>
        public ushort Hazed(ushort color, int index)
        {
            return index == NoHazeIndex ? color : Table!.Lookup(index, color);
        }

        private static ushort[] SkyColors(BattlespireColorTables table, IReadOnlyList<ushort> row31)
        {
            var words = new ushort[HazeIndices * SkySlots];
            for (var level = 0; level < HazeIndices; level++)
            {
                for (var slot = 0; slot < SkySlots; slot++)
                {
                    words[level * SkySlots + slot] = level == NoHazeIndex ? row31[slot] : table.Lookup(level, row31[slot]);
                }
            }

            return words;
        }

        private static ushort[] TintedClears(ushort clearWord, BattlespireColorTables table, BattlespireColorTables tint)
        {
            var words = new ushort[HazeIndices * TintLevels];
            for (var level = 0; level < HazeIndices; level++)
            {
                for (var tintLevel = 0; tintLevel < TintLevels; tintLevel++)
                {
                    var tinted = tint.Lookup(tintLevel, clearWord);
                    words[level * TintLevels + tintLevel] = level == NoHazeIndex ? tinted : table.Lookup(level, tinted);
                }
            }

            return words;
        }
    }

    /// <summary>One image's evaluation: the state, the frames, the origins and the column terms.</summary>
    private sealed class ImagePass
    {
        private readonly BattlespireEnvironmentRenderer _renderer;
        private readonly BattlespireEnvironmentImage _image;
        private readonly ViewBasis _view;
        private readonly StateTables? _state;
        private readonly double[] _columns;
        private readonly byte[]? _skyFrame;
        private readonly int _skyOrigin;
        private readonly double _skyRise;
        private readonly byte[]? _waterFrame;
        private readonly double _waterRise;

        public ImagePass(BattlespireEnvironmentRenderer renderer, in BattlespireEnvironmentImage image)
        {
            _renderer = renderer;
            _image = image;
            _view = new ViewBasis(image.Camera);
            _state = image.UnderWater ? renderer._under : renderer._above;
            _columns = new double[image.Width];
            for (var x = 0; x < _columns.Length; x++)
            {
                _columns[x] = (2.0 * (x + 0.5) / image.Width - 1) / _view.M11;
            }

            if (renderer.Settings.Sky is { } sheet && renderer.DrawsSky)
            {
                _skyFrame = renderer._skyFrames[image.SkyFrame];
                _skyOrigin = BattlespireSkySheet.Origin(sheet.Size, image.SkyStep);
                _skyRise = BattlespireSkySheet.Rise(sheet.PlaneOffset, _view.EyeY);
            }

            if (renderer.DrawsWater)
            {
                _waterFrame = renderer._waterFrames[image.WaterFrame];
                _waterRise = renderer.Settings.WaterLevel - _view.EyeY;
            }
        }

        /// <summary>Writes one row's colors by the row path or the pixel path.</summary>
        public void Row(int y, Span<ushort> words, bool rowPath)
        {
            if (_state is null)
            {
                words.Fill(BattlespireEnvironmentSettings.UnderWaterClearWord);
                return;
            }

            var sky = _skyFrame is not null && _image.SkyRows.Contains(y);
            var water = _waterFrame is not null && _image.WaterRows.Contains(y);
            if (!sky && !water)
            {
                words.Fill(_state.ClearWord);
                return;
            }

            var yPrime = (1 - 2.0 * (y + 0.5) / _image.Height) / _view.M22;
            var bx = _view.Fx + yPrime * _view.Ux;
            var by = _view.Fy + yPrime * _view.Uy;
            var bz = _view.Fz + yPrime * _view.Uz;
            if (rowPath)
            {
                var hits = HitsAt(by, sky, water);
                for (var x = 0; x < words.Length; x++)
                {
                    var xPrime = _columns[x];
                    words[x] = Shade(bx + xPrime * _view.Rx, bz + xPrime * _view.Rz, hits);
                }

                return;
            }

            for (var x = 0; x < words.Length; x++)
            {
                var xPrime = _columns[x];
                var hits = HitsAt(by + xPrime * _view.Ry, sky, water);
                words[x] = Shade(bx + xPrime * _view.Rx, bz + xPrime * _view.Rz, hits);
            }
        }

        /// <summary>One pixel by the pixel path.</summary>
        public ushort Pixel(int x, int y)
        {
            if (_state is null)
            {
                return BattlespireEnvironmentSettings.UnderWaterClearWord;
            }

            var sky = _skyFrame is not null && _image.SkyRows.Contains(y);
            var water = _waterFrame is not null && _image.WaterRows.Contains(y);
            if (!sky && !water)
            {
                return _state.ClearWord;
            }

            var yPrime = (1 - 2.0 * (y + 0.5) / _image.Height) / _view.M22;
            var xPrime = _columns[x];
            var hits = HitsAt(_view.Fy + yPrime * _view.Uy + xPrime * _view.Ry, sky, water);
            return Shade(_view.Fx + yPrime * _view.Ux + xPrime * _view.Rx,
                _view.Fz + yPrime * _view.Uz + xPrime * _view.Rz, hits);
        }

        /// <summary>The planes' depths and haze indices for a ray's vertical component (NaN: no hit).</summary>
        private Hits HitsAt(double dy, bool sky, bool water)
        {
            var skyDepth = sky ? Depth(_skyRise, dy) : double.NaN;
            var waterDepth = water ? Depth(_waterRise, dy) : double.NaN;
            var state = _state!;
            return new Hits(skyDepth, state.HazeIndex(skyDepth), waterDepth, state.HazeIndex(waterDepth));
        }

        private ushort Shade(double dx, double dz, in Hits hits)
        {
            var state = _state!;
            var color = state.ClearWord;
            var skyHit = !double.IsNaN(hits.SkyDepth);
            if (skyHit)
            {
                var qx = hits.SkyDepth * dx;
                var qz = hits.SkyDepth * dz;
                var u = BattlespireSkySheet.Texel(qx + qz, _skyOrigin, BattlespireSkySheet.TexelMask);
                var v = BattlespireSkySheet.Texel(qz - qx, _skyOrigin, BattlespireSkySheet.TexelMask);
                var texel = _skyFrame![(v << 8) | u];
                color = state.SkyWords[hits.SkyLevel * SkySlots + (texel >> 1)];
            }

            if (!double.IsNaN(hits.WaterDepth) && (!skyHit || hits.SkyDepth > hits.WaterDepth))
            {
                var qx = hits.WaterDepth * dx;
                var qz = hits.WaterDepth * dz;
                var u = BattlespireSkySheet.Texel(qx + qz, _renderer._waterOrigin, BattlespireWaterPlane.TexelMask);
                var v = BattlespireSkySheet.Texel(qz - qx, _renderer._waterOrigin, BattlespireWaterPlane.TexelMask);
                var tintLevel = BattlespireWaterPlane.TintLevel(_waterFrame![(v << 7) | u]);
                color = skyHit
                    ? state.Hazed(_renderer.Tint!.Lookup(tintLevel, color), hits.WaterLevel)
                    : state.WaterOverClear[hits.WaterLevel * TintLevels + tintLevel];
            }

            return color;
        }

        /// <summary>A plane's view depth along a ray: rise / dy when positive and finite, else NaN.</summary>
        private static double Depth(double rise, double dy)
        {
            var depth = rise / dy;
            return depth > 0 && double.IsFinite(depth) ? depth : double.NaN;
        }
    }

    /// <summary>A ray's plane depths (NaN for none) and their haze indices.</summary>
    private readonly record struct Hits(double SkyDepth, int SkyLevel, double WaterDepth, int WaterLevel);
}
