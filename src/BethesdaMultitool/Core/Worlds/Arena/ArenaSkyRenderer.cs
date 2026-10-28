using System.Collections.ObjectModel;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Arena.Generation;
using BethesdaMultitool.Core.Imaging;
using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.Worlds.Arena;

/// <summary>
///     One Arena exterior's background as ACD.EXE v1.07 draws it, the steady state of one <see cref="ArenaSkyState" />
///     (docs/formats/arena-acd-exe-exterior-sky-20261026.md): every exterior frame, before the floor and the scene,
///     0000:D4B4 copies a WATERANI.RCI frame below the horizon and paints the sky above it, so the background is the
///     exterior's frame clear. Immutable, so a live view and a capture may use one instance at once; every file is read
///     before it is built (<see cref="ArenaSkyAssets" />, <see cref="ArenaWorldSky" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>The native frame</b> (<see cref="NativeFrame" />; the rule as the design's check D3 compared it with ACD.EXE's
///         own frame, 57 of 57 states, every pixel of rows 0 to 145): rows 73 and below show water frame 0, row 73 + r its
///         row r, through the light row's NORMAL.LGT remap at dawn, dusk and night; rows 0 to 72 the fill, DITHER(2).IMG's
///         row 27 + y at column x &amp; 7 (in fog by day, index 0x64 and nothing else); then, in clear weather only, the 40
///         stars, each drawn only where strip entry k + p is dark (p the index already on screen under it, so a star over an
///         earlier star's pixel tests k + that color; an entry past 263 counts as not dark, BMT's stated rule, review R-5:
///         the game reads heap memory past its 264-entry strip there, Open), the sun and moon 1 (never moon 2: ACD.EXE
///         decodes its frame to the pointer's address); then the hook: the volcano, the clouds and the horizon images,
///         turned by the heading alone. Row 146, which the game's floor covers, continues the water with frame row 73.
///     </para>
///     <para>
///         <b>Beyond the play view</b> (Assumed, stated): the view rectangle widens to the image's native window (the stars'
///         strict bounds, the sun and moon's rectangle test and every clip use it; the moon's x &gt;= 0 test stays
///         absolute); the fill's table row is max(0, 27 + Y) and its column X &amp; 7 for any X; the water continues with its
///         frame rows 73 to 99 and mirrors past them and past columns 0 to 319 (period 200 rows and 640 columns). The
///         background shows wherever BMT's geometry ends: past a city map's edge and past the 2 x 2 chunk wilderness window,
///         where the game, which keeps its window centred on the player, shows more wilderness (review R-10; what its floor
///         caster draws beyond its range was not examined).
///     </para>
///     <para>
///         <b>Adaptive</b> (the Redguard ruling, owner 2026-10-16, applied): the image is the viewport's own size, capped at
///         4,096 a side (<see cref="ScreenBackgroundImageSize" />), screen-anchored as ACD.EXE draws its 320 x 147 view and
///         evaluated at each image pixel's centre with fy = Hi / 147 and fx = 5 fy / 6 (mode 13h's 320 x 200 shown at 4:3),
///         native column 160.0 and row 73.5 at the image centre: X(x) = floor(((2x + 1 - W) 882 + 1,600 Hi) / (10 Hi)) and
///         Y(y) = floor((2 (y - S) + 1) 147 / (2 Hi)) (<see cref="NativeColumn" />, <see cref="NativeRow" />). ⛔ Both
///         numerators can be negative, so both are floor divisions, never C#'s truncating <c>/</c>. At 1,600 x 882 the image
///         is the native frame in 5 x 6 blocks. The game projects straight ahead onto column 159 (pixel centre 159.5), so a
///         sky object straight ahead lands half a native column left of BMT's lens axis (review R-16, stated).
///     </para>
///     <para>
///         <b>Colors</b> (<see cref="Colors" />): PAL.COL as stored (BMT draws every Arena .COL as stored), entries 1 to 8
///         the strip's stored entries (k + i - 1) &amp; 255, and entry 0x71 the schedule's 6-bit window color promoted by
///         bit replication (<see cref="Palette.PromoteVga6Bit" />); the dark test reads the strip's stored bytes shifted
///         right 2, as the game's buffer holds them.
///     </para>
///     <para>
///         <b>Key.</b> A 16-bit FNV-1a fold of everything but the camera (the state, the colors, the tables' results and
///         every decoded image) in bits 48 to 63, then the heading (0 in fog by day, whose picture does not depend on it)
///         in 39 to 47, the shift + 2,048 in 27 to 38, the image height in 14 to 26 and its width in 0 to 13.
///     </para>
/// </remarks>
internal sealed class ArenaSkyRenderer
{
    private const int CenterColumn = ArenaSkyTrig.CenterColumn;
    private const int HorizonRow = ArenaSkyRules.Horizon;

    private readonly ArenaSkyTrig _trig;
    private readonly uint[] _colors;
    private readonly byte[] _strip6;
    private readonly byte[] _dither;
    private readonly byte[] _water;
    private readonly IReadOnlyList<ArenaSkyStar> _stars;
    private readonly IndexedBitmap[] _starImages;
    private readonly IndexedBitmap? _sun;
    private readonly IndexedBitmap? _moon;
    private readonly Placed? _volcano;
    private readonly Placed[] _clouds;
    private readonly Placed[] _horizon;
    private readonly ulong _identity;
    private readonly string _picture;
    private readonly string _buildNote;

    /// <summary>Prepares one validated state's colors, remapped image data, placements and camera-independent key.</summary>
    /// <param name="state">The fixed sky state accepted by <see cref="Create" />.</param>
    /// <param name="tables">The measured executable's validated sky tables.</param>
    /// <param name="assets">The source images already read for this state; no file is read during rendering.</param>
    private ArenaSkyRenderer(ArenaSkyState state, ArenaSkyTables tables, ArenaSkyAssets assets)
    {
        State = state;
        _trig = new ArenaSkyTrig(tables);
        LightRow = ArenaSkyRules.LightRow(state.Ccfe, tables);
        _colors = BuildColors(state, tables, assets);
        Colors = Array.AsReadOnly(_colors);
        _strip6 = new byte[ArenaSkyRules.StripEntries * 3];
        for (var entry = 0; entry < ArenaSkyRules.StripEntries; entry++)
        {
            var (red, green, blue, _) = assets.Strip.GetEntry(entry & 0xFF);
            _strip6[3 * entry] = (byte)(red >> 2);
            _strip6[3 * entry + 1] = (byte)(green >> 2);
            _strip6[3 * entry + 2] = (byte)(blue >> 2);
        }

        _dither = [.. assets.Dither];
        _water = [.. assets.WaterFrame];
        if (LightRow is { } lightRow)
        {
            // 0000:02F2 reloads the frames and remaps them through the row from the file's bytes, not cumulatively.
            var level = assets.NormalLight!.Level(lightRow);
            for (var index = 0; index < _water.Length; index++)
            {
                _water[index] = level[_water[index]];
            }
        }

        _stars = state.IsClear ? ArenaSkyStars.Build(tables.StarSeed) : [];
        _starImages = [.. assets.Stars];
        _sun = assets.Sun;
        _moon = assets.Moon1;
        _volcano = assets.Volcano is { } volcano
            ? new Placed(volcano.Object, volcano.Image,
                string.Equals(volcano.Object.FileName, ArenaSkyRules.Volcano2FileName, StringComparison.Ordinal),
                (assets.VolcanoFlags & 0x800) == 0)
            : null;
        _clouds = [.. assets.Clouds.Select(placed => Lit(placed, assets.NormalLight, LightRow))];
        _horizon = [.. assets.Horizon.Select(placed => Lit(placed, assets.NormalLight, LightRow))];
        Volcano = _volcano?.Object;
        Horizon = Array.AsReadOnly(_horizon.Select(static placed => placed.Object).ToArray());
        Clouds = Array.AsReadOnly(_clouds.Select(static placed => placed.Object).ToArray());
        BuildName = tables.Build.Name;
        _buildNote = tables.Build == ArenaGenerationBuild.AcdExeV107
            ? string.Empty
            : "; tables from " + tables.Build.Name + ": ACD.EXE v1.07's rule over that build's tables (its sky " +
              "routines matched by signature, not emulated; review R-25)";
        _picture = Picture(state, assets, LightRow);
        _identity = Identity();
    }

    /// <summary>The state the sky is drawn for.</summary>
    public ArenaSkyState State { get; }

    /// <summary>The executable build the tables came from.</summary>
    public string BuildName { get; }

    /// <summary>The 256 displayed colors, packed as <see cref="ScreenBackgroundPixels.Pack" /> packs them.</summary>
    public ReadOnlyCollection<uint> Colors { get; }

    /// <summary>The light row the horizon images, clouds and water are remapped through, or null by full day.</summary>
    public int? LightRow { get; }

    /// <summary>The volcano the loader placed (Morrowind), or null.</summary>
    public ArenaSkyObject? Volcano { get; }

    /// <summary>The horizon images in list order.</summary>
    public IReadOnlyList<ArenaSkyObject> Horizon { get; }

    /// <summary>The clouds in list order (clear weather only).</summary>
    public IReadOnlyList<ArenaSkyObject> Clouds { get; }

    /// <summary>The renderer of a state over its decoded files.</summary>
    /// <param name="state">The state.</param>
    /// <param name="tables">The executable's sky tables.</param>
    /// <param name="assets">The state's files (<see cref="ArenaSkyAssets.Read" /> for this state).</param>
    /// <returns>The renderer.</returns>
    /// <exception cref="ArgumentException">The assets were read for another state or lack an image the state draws.</exception>
    public static ArenaSkyRenderer Create(ArenaSkyState state, ArenaSkyTables tables, ArenaSkyAssets assets)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(tables);
        ArgumentNullException.ThrowIfNull(assets);
        if (assets.State != state)
        {
            throw new ArgumentException("The assets were read for another sky state.", nameof(assets));
        }

        if (state.IsClear && (assets.Sun is null || assets.Moon1 is null || assets.Stars.Count != ArenaSkyStars.Images))
        {
            throw new ArgumentException("Clear weather draws SUN.IMG, the eight STARn.IMG and MOON01.DFA.", nameof(assets));
        }

        if (ArenaSkyRules.LightRow(state.Ccfe, tables) is not null && assets.NormalLight is null)
        {
            throw new ArgumentException("A light row remaps through NORMAL.LGT.", nameof(assets));
        }

        if (assets.Dither.Length != ArenaSkyRules.DitherWidth * ArenaSkyRules.DitherRows ||
            assets.WaterFrame.Length != ArenaSkyRules.WaterFrameLength)
        {
            throw new ArgumentException("The dither table is 8 x 100 bytes and a water frame 320 x 100.", nameof(assets));
        }

        return new ArenaSkyRenderer(state, tables, assets);
    }

    /// <summary>The image size for a viewport (<see cref="ScreenBackgroundImageSize.Of" />).</summary>
    /// <param name="viewportWidth">The viewport width, 1 to 16,384.</param>
    /// <param name="viewportHeight">The viewport height, 1 to 16,384.</param>
    /// <returns>The image size.</returns>
    public static (int Width, int Height) ImageSize(int viewportWidth, int viewportHeight)
    {
        return ScreenBackgroundImageSize.Of(viewportWidth, viewportHeight);
    }

    /// <summary>The native column an image column shows: X(x) = floor(((2x + 1 - W) 882 + 1,600 Hi) / (10 Hi)).</summary>
    /// <param name="column">The image column x.</param>
    /// <param name="imageWidth">W.</param>
    /// <param name="imageHeight">Hi.</param>
    /// <returns>X, any integer (negative left of the game's view).</returns>
    public static int NativeColumn(int column, int imageWidth, int imageHeight)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(imageHeight);
        return (int)FloorDivide((2L * column + 1 - imageWidth) * 882 + 1_600L * imageHeight, 10L * imageHeight);
    }

    /// <summary>The native row an image row shows: Y(y) = floor((2 (y - S) + 1) 147 / (2 Hi)).</summary>
    /// <param name="row">The image row y.</param>
    /// <param name="imageHeight">Hi.</param>
    /// <param name="shift">S, the band's shift in image rows.</param>
    /// <returns>Y, any integer (negative above the game's view when S &gt; 0).</returns>
    public static int NativeRow(int row, int imageHeight, int shift)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(imageHeight);
        return (int)FloorDivide((2L * (row - (long)shift) + 1) * ArenaSkyRules.ViewRows, 2L * imageHeight);
    }

    /// <summary>Describes one frame's image for a viewport and the camera the view draws with.</summary>
    /// <param name="viewportWidth">The viewport width.</param>
    /// <param name="viewportHeight">The viewport height.</param>
    /// <param name="camera">The camera frame.</param>
    /// <returns>The image.</returns>
    public ArenaSkyImage Describe(int viewportWidth, int viewportHeight, CameraFrame camera)
    {
        ArgumentNullException.ThrowIfNull(camera);
        var (_, height) = ImageSize(viewportWidth, viewportHeight);
        return Describe(viewportWidth, viewportHeight, ArenaSkyCamera.Heading(camera.Pose.Forward),
            ArenaSkyCamera.Shift(camera, height));
    }

    /// <summary>Describes one frame's image for a viewport, the game's heading word and a shift (allocation-free).</summary>
    /// <param name="viewportWidth">The viewport width.</param>
    /// <param name="viewportHeight">The viewport height.</param>
    /// <param name="heading">The heading (its low nine bits are used).</param>
    /// <param name="shift">The shift in image rows, -2,048 to 2,047 (0 keeps the horizon at the image centre).</param>
    /// <returns>The image.</returns>
    public ArenaSkyImage Describe(int viewportWidth, int viewportHeight, int heading, int shift)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(shift, ArenaSkyCamera.MinimumShift);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(shift, ArenaSkyCamera.MaximumShift);
        var (width, height) = ImageSize(viewportWidth, viewportHeight);
        heading &= 0x1FF;
        var keyHeading = State.IsFogBand ? 0 : heading;
        return new ArenaSkyImage
        {
            Width = width,
            Height = height,
            ViewportWidth = viewportWidth,
            ViewportHeight = viewportHeight,
            Heading = heading,
            Shift = shift,
            // All packed values are nonnegative: heading 0..511, shifted offset 0..4095, dimensions 1..4096.
            ContentKey = (_identity << 48) | ((ulong)(uint)keyHeading << 39) |
                         ((ulong)(uint)(shift - ArenaSkyCamera.MinimumShift) << 27) |
                         ((ulong)(uint)height << 14) | (uint)width
        };
    }

    /// <summary>
    ///     Writes every pixel of a described image: the native window composed once over the image's distinct native
    ///     columns and rows, then one column map per row, each row copied to the next that shows the same native row.
    /// </summary>
    /// <param name="image">An image this renderer described.</param>
    /// <param name="pixels">The image's rows.</param>
    /// <exception cref="ArgumentException">The rows are not the image's size.</exception>
    public void Fill(in ArenaSkyImage image, ScreenBackgroundPixels pixels)
    {
        if (pixels.Width != image.Width || pixels.Height != image.Height)
        {
            throw new ArgumentException("The rows are not the described image's size.", nameof(pixels));
        }

        var (columns, rows) = Axes(image);
        var grid = Compose(image.Heading, columns, rows);
        for (var y = 0; y < image.Height; y++)
        {
            var target = pixels.Row(y);
            var slot = rows.Slot(y);
            if (y > 0 && slot == rows.Slot(y - 1))
            {
                pixels.Row(y - 1).CopyTo(target);
                continue;
            }

            var start = slot * columns.Count;
            for (var x = 0; x < target.Length; x++)
            {
                target[x] = _colors[grid[start + columns.Slot(x)]];
            }
        }
    }

    /// <summary>A described image's palette indices, row major: the pixels <see cref="Fill" /> colors.</summary>
    /// <param name="image">An image this renderer described.</param>
    /// <returns>Width x height palette indices.</returns>
    public byte[] Indices(in ArenaSkyImage image)
    {
        var (columns, rows) = Axes(image);
        var grid = Compose(image.Heading, columns, rows);
        var indices = new byte[image.Width * image.Height];
        for (var y = 0; y < image.Height; y++)
        {
            var start = rows.Slot(y) * columns.Count;
            for (var x = 0; x < image.Width; x++)
            {
                indices[y * image.Width + x] = grid[start + columns.Slot(x)];
            }
        }

        return indices;
    }

    /// <summary>
    ///     ACD.EXE's own frame of the play view, 320 x 147 palette indices at the pixel grid, row major: the proof object.
    ///     Rows 0 to 145 are what 0000:D4B4 writes in the steady state for this heading; row 146, which the game's floor
    ///     covers, is BMT's continuation of the water (frame row 73).
    /// </summary>
    /// <param name="heading">The heading (its low nine bits are used).</param>
    /// <returns>The frame.</returns>
    public byte[] NativeFrame(int heading)
    {
        return Compose(heading & 0x1FF, SampleAxis.Range(0, ArenaSkyRules.ViewWidth),
            SampleAxis.Range(0, ArenaSkyRules.ViewRows));
    }

    /// <summary>The Inspection panel's and the receipt's one-line description.</summary>
    /// <returns>What is drawn, from which state, and how.</returns>
    public string Summary()
    {
        return "ACD.EXE's exterior background (0000:D4B4, the exterior's frame clear: water frame 0 of WATERANI.RCI below " +
               "the horizon, the sky fill, then in clear weather the stars, the sun and moon 1, then the hook), the steady " +
               "state at " + State.Describe() + ": " + _picture + "; screen-anchored as ACD.EXE draws its 320 x 147 view, " +
               "evaluated at the viewport's resolution with mode 13h's 4:3 pixel (fx = 5 fy / 6), the horizon kept on " +
               "the lens's horizon line when pitched, in the game's 512 heading steps; colors PAL.COL and the strip as " +
               "stored, the window color 0x71 promoted from 6 bits; a still picture (water and volcano frame 0); not " +
               "drawn: rain, snow, lightning, the thick-fog pass, the scene's lighting and its textures' palette entries 1 " +
               "to 8 and 0x71 (BMT keeps PAL.COL's)" + _buildNote;
    }

    /// <summary>floor(numerator / denominator) for a positive denominator.</summary>
    private static long FloorDivide(long numerator, long denominator)
    {
        var quotient = numerator / denominator;
        return numerator % denominator < 0 ? quotient - 1 : quotient;
    }

    /// <summary>A non-negative mirrored repeat of n over 0 to size - 1 (period 2 size).</summary>
    private static int Mirror(int value, int size)
    {
        var period = 2 * size;
        var m = (value % period + period) % period;
        return m < size ? m : period - 1 - m;
    }

    /// <summary>Builds the 256 output colors from PAL.COL, the state's sky window and the executable's window ramp.</summary>
    /// <param name="state">The fixed schedule and weather state.</param>
    /// <param name="tables">The validated window-color ramp.</param>
    /// <param name="assets">The original PAL.COL and selected sky-strip palettes.</param>
    /// <returns>Opaque packed RGBA colors, with only the documented sky and window entries replaced.</returns>
    private static uint[] BuildColors(ArenaSkyState state, ArenaSkyTables tables, ArenaSkyAssets assets)
    {
        var colors = new uint[Palette.EntryCount];
        for (var entry = 0; entry < colors.Length; entry++)
        {
            var (red, green, blue, _) = assets.PalCol.GetEntry(entry);
            colors[entry] = ScreenBackgroundPixels.Pack(red, green, blue);
        }

        for (var i = 0; i < ArenaSkyRules.SkyEntries; i++)
        {
            var (red, green, blue, _) = assets.Strip.GetEntry((state.Window + i) & 0xFF);
            colors[ArenaSkyRules.FirstSkyEntry + i] = ScreenBackgroundPixels.Pack(red, green, blue);
        }

        var (r6, g6, b6) = ArenaSkyRules.WindowColor(state.Ccfe, state.Fog, tables);
        colors[ArenaSkyRules.WindowColorIndex] = ScreenBackgroundPixels.Pack(Palette.PromoteVga6Bit(r6),
            Palette.PromoteVga6Bit(g6), Palette.PromoteVga6Bit(b6));
        return colors;
    }

    /// <summary>A horizon image or cloud remapped through the light row (0000:027A), or as stored by full day.</summary>
    private static Placed Lit(ArenaSkyPlacedImage placed, ArenaLightTable? light, int? row)
    {
        var image = row is { } level ? light!.Apply(placed.Image, level) : placed.Image;
        return new Placed(placed.Object, image, false, false);
    }

    /// <summary>Describes the selected sky layers and fixed frames without claiming unmodeled weather or motion.</summary>
    /// <param name="state">The fixed sky state.</param>
    /// <param name="assets">The source filenames and accepted placement lists.</param>
    /// <param name="lightRow">The applied NORMAL.LGT row, or null at full daylight.</param>
    /// <returns>The invariant description embedded in the renderer's summary.</returns>
    private static string Picture(ArenaSkyState state, ArenaSkyAssets assets, int? lightRow)
    {
        var culture = CultureInfo.InvariantCulture;
        if (state.IsFogBand)
        {
            return string.Create(culture,
                $"fog by day: the hook fills the sky band with palette index 0x{ArenaSkyRules.FogIndex:X2} (no fill, " +
                $"stars, sun, moon or sky objects), water frame 0 below the horizon");
        }

        var family = ArenaSkyRules.HorizonFamily(state.Climate).Pattern switch
        {
            ArenaSkyRules.MountainPattern => "MOUNT0nn",
            ArenaSkyRules.DesertPattern => "DESERTn",
            _ => "TEMPnn"
        };
        var text = string.Create(culture, $"{assets.StripName} window {state.Window}, {assets.DitherName}");
        if (state.IsClear)
        {
            text += string.Create(culture,
                $", the {ArenaSkyRules.StarCount} stars where the sky is dark, {(state.IsSunUp ? "the sun, " : "")}moon 1 " +
                $"frame {state.Date} (moon 2 is never drawn: ACD.EXE decodes its frame to the wrong address)");
        }

        if (assets.Volcano is { } volcano)
        {
            text += ", " + volcano.Object.FileName + " (Morrowind)";
        }

        text += string.Create(culture, $", {assets.Horizon.Count} horizon images ({family}) and ") +
                (state.IsClear
                    ? string.Create(culture, $"{assets.Clouds.Count} clouds")
                    : "no clouds (clear weather only)") +
                string.Create(culture, $" from seed 0x{state.Seed:X8}");
        if (lightRow is { } row)
        {
            text += string.Create(culture, $", the horizon images, clouds and water through NORMAL.LGT row {row}");
        }

        return text;
    }

    /// <summary>Maps each image axis to its distinct native coordinates and output-to-native slot indices.</summary>
    /// <param name="image">The validated size and shift of a described image.</param>
    /// <returns>Monotonic column and row maps used by composition and output expansion.</returns>
    private static (SampleAxis Columns, SampleAxis Rows) Axes(in ArenaSkyImage image)
    {
        var (width, height, shift) = (image.Width, image.Height, image.Shift);
        return (SampleAxis.Of(width, x => NativeColumn(x, width, height)),
            SampleAxis.Of(height, y => NativeRow(y, height, shift)));
    }

    /// <summary>The background's palette index at a native pixel before any sky object: the water or the fill.</summary>
    private byte BaseIndex(int x, int y)
    {
        if (y >= HorizonRow)
        {
            return _water[Mirror(y - HorizonRow, ArenaSkyRules.WaterRows) * ArenaSkyRules.WaterWidth +
                          Mirror(x, ArenaSkyRules.WaterWidth)];
        }

        if (State.IsFogBand)
        {
            return ArenaSkyRules.FogIndex;
        }

        return _dither[Math.Max(0, ArenaSkyRules.FillRowOffset + y) * ArenaSkyRules.DitherWidth + (x & 7)];
    }

    /// <summary>The background over the sampled native pixels, in the order 0000:D4B4 draws it (see the type remarks).</summary>
    /// <param name="heading">The normalized game heading, zero through 511.</param>
    /// <param name="columns">The distinct native columns sampled by the target image.</param>
    /// <param name="rows">The distinct native rows sampled by the target image.</param>
    /// <returns>A newly allocated row-major grid of palette indices for the sampled coordinates.</returns>
    private byte[] Compose(int heading, SampleAxis columns, SampleAxis rows)
    {
        var grid = new byte[rows.Count * columns.Count];
        for (var row = 0; row < rows.Count; row++)
        {
            var y = rows.Value(row);
            var start = row * columns.Count;
            for (var column = 0; column < columns.Count; column++)
            {
                grid[start + column] = BaseIndex(columns.Value(column), y);
            }
        }

        if (State.IsFogBand)
        {
            return grid;
        }

        var canvas = new Canvas(grid, columns, rows);
        if (State.IsClear)
        {
            DrawStars(canvas, heading);
            DrawSunAndMoon(canvas, heading);
        }

        DrawVolcano(canvas, heading);
        DrawList(canvas, _clouds, true, heading);
        DrawList(canvas, _horizon, false, heading);
        return grid;
    }

    /// <summary>The star pass (0000:E6E9): each entry through 0000:E51B, its carry ignored, then the dark test.</summary>
    private void DrawStars(Canvas canvas, int heading)
    {
        var written = new Dictionary<(int X, int Y), byte>();
        var k = State.Window;
        foreach (var star in _stars)
        {
            var (sx, sy, _) = _trig.SkyPoint(star.X, star.Y, star.Z, State.Ccfe, State.SkyWord, ArenaSkyRules.SunTilt,
                heading);
            var x = ArenaSkyTrig.W16(sx + CenterColumn);
            var y = ArenaSkyTrig.W16(sy + HorizonRow);
            if (star.IsCluster)
            {
                foreach (var (dx, dy, color) in star.Cluster)
                {
                    var px = ArenaSkyTrig.W16(x + dx);
                    var py = ArenaSkyTrig.W16(y + dy);
                    if (InStarBounds(canvas, px, py) && IsDark(k + Current(px, py)))
                    {
                        written[(px, py)] = color;
                        canvas.Put(px, py, color);
                    }
                }
            }
            else if (InStarBounds(canvas, x, y) && IsDark(k + Current(x, y)))
            {
                canvas.Blit(x, y, _starImages[star.Image], canvas.Left, canvas.Right, canvas.Top, HorizonRow, false,
                    written);
            }
        }

        // The index on screen at a native pixel when a star tests it: an earlier star's, else the fill's.
        byte Current(int px, int py)
        {
            return written.TryGetValue((px, py), out var index) ? index : BaseIndex(px, py);
        }
    }

    /// <summary>0000:E75E's strict bounds over the widened view: left &lt; x &lt; right and top &lt; y &lt; 73.</summary>
    private static bool InStarBounds(Canvas canvas, int x, int y)
    {
        return canvas.Left < x && x < canvas.Right && canvas.Top < y && y < HorizonRow;
    }

    /// <summary>2294:03A1 / 03D7: strip entry k + p below 16 in all three 6-bit channels (past 263: not dark, stated).</summary>
    private bool IsDark(int entry)
    {
        return entry <= ArenaSkyRules.LastStripEntry && _strip6[3 * entry] < 16 && _strip6[3 * entry + 1] < 16 &&
               _strip6[3 * entry + 2] < 16;
    }

    /// <summary>The sun (by day) and moon 1 (at any hour, top-left x not negative), through 0000:E4D2's rectangle test.</summary>
    private void DrawSunAndMoon(Canvas canvas, int heading)
    {
        if (State.IsSunUp)
        {
            var (sx, sy, hidden) = _trig.SkyPoint(0, ArenaSkyRules.SunY, 0, State.Ccfe, State.SkyWord,
                ArenaSkyRules.SunTilt, heading);
            if (!hidden)
            {
                Rectangle(canvas, ArenaSkyTrig.W16(CenterColumn + sx), ArenaSkyTrig.W16(HorizonRow + sy), _sun!);
            }
        }

        var (y1, z1, _) = _trig.RotateYz(ArenaSkyRules.Moon1Y, 0, (State.Date & 31) << 4);
        var (mx, my, moonHidden) = _trig.SkyPoint(0, y1, z1, State.Ccfe, State.SkyWord, ArenaSkyRules.Moon1Tilt,
            heading);
        if (moonHidden)
        {
            return;
        }

        var x = ArenaSkyTrig.W16(CenterColumn + mx);
        if (x >= 0)
        {
            Rectangle(canvas, x, ArenaSkyTrig.W16(HorizonRow + my), _moon!);
        }
    }

    /// <summary>0000:E4D2: drawn when the image's rectangle meets the view above the horizon, clipped at row 73.</summary>
    private static void Rectangle(Canvas canvas, int x, int y, IndexedBitmap image)
    {
        if (x < canvas.Right && x + image.Width > canvas.Left && y + image.Height > canvas.Top && y < HorizonRow)
        {
            canvas.Blit(x, y, image, canvas.Left, canvas.Right, canvas.Top, HorizonRow, false, null);
        }
    }

    /// <summary>
    ///     The volcano (292B:0201, first in the hook, with the full view clip): VOLCANO2's frame 0 with its bottom on row 73
    ///     when it overlaps the view, VOLCANO3 one row lower through 0000:5828 with its header's flags as stored.
    /// </summary>
    private void DrawVolcano(Canvas canvas, int heading)
    {
        if (_volcano is not { } volcano)
        {
            return;
        }

        var (screen, visible) = _trig.ProjectRing(volcano.Object.Dx, volcano.Object.Dz, heading);
        if (!visible)
        {
            return;
        }

        var image = volcano.Image;
        var x = ArenaSkyTrig.W16(screen) - (image.Width >> 1);
        if (volcano.IsAnimation)
        {
            if (x < canvas.Right && x + image.Width > canvas.Left)
            {
                canvas.Blit(x, HorizonRow - image.Height + 1, image, canvas.Left, canvas.Right, canvas.Top,
                    canvas.Bottom, false, null);
            }

            return;
        }

        canvas.Blit(x, HorizonRow - image.Height + 2, image, canvas.Left, canvas.Right, canvas.Top, canvas.Bottom,
            volcano.Opaque, null);
    }

    /// <summary>
    ///     A cloud or horizon list (2294:0A5D): each turned by the heading, drawn when in front, x = w16(159 + trunc(160 x'
    ///     / z') - (w &gt;&gt; 1)); a cloud at its header row, a horizon image with its bottom row on the horizon; clip row 72.
    /// </summary>
    private void DrawList(Canvas canvas, Placed[] list, bool clouds, int heading)
    {
        foreach (var placed in list)
        {
            var (screen, visible) = _trig.ProjectRing(placed.Object.Dx, placed.Object.Dz, heading);
            if (!visible)
            {
                continue;
            }

            var image = placed.Image;
            var x = ArenaSkyTrig.W16(screen - (image.Width >> 1));
            var y = clouds ? placed.Object.Row!.Value : HorizonRow - image.Height + 1;
            canvas.Blit(x, y, image, canvas.Left, canvas.Right, canvas.Top, HorizonRow - 1, false, null);
        }
    }

    /// <summary>A 16-bit FNV-1a digest of everything the pixels depend on besides the camera (the key's top bits).</summary>
    /// <returns>The folded redraw discriminator; this compact value is not a cryptographic source identity.</returns>
    private ulong Identity()
    {
        unchecked
        {
            var hash = 14695981039346656037UL;
            Mix(ref hash, State.Minutes);
            Mix(ref hash, State.Weather);
            Mix(ref hash, State.Fog ? 1u : 0u);
            Mix(ref hash, (uint)State.SkyWord);
            Mix(ref hash, (uint)State.Climate);
            Mix(ref hash, (uint)State.Province);
            Mix(ref hash, (uint)State.LocalX);
            Mix(ref hash, (uint)State.LocalY);
            Mix(ref hash, State.Seed);
            foreach (var color in _colors)
            {
                Mix(ref hash, color);
            }

            MixBytes(ref hash, _strip6);
            MixBytes(ref hash, _dither);
            MixBytes(ref hash, _water);
            foreach (var star in _stars)
            {
                Mix(ref hash, (uint)star.X);
                Mix(ref hash, (uint)star.Y);
                Mix(ref hash, (uint)star.Z);
                Mix(ref hash, (uint)star.Image);
                foreach (var (dx, dy, color) in star.Cluster)
                {
                    Mix(ref hash, (uint)dx);
                    Mix(ref hash, (uint)dy);
                    Mix(ref hash, color);
                }
            }

            foreach (var image in _starImages)
            {
                MixImage(ref hash, image);
            }

            MixImage(ref hash, _sun);
            MixImage(ref hash, _moon);
            if (_volcano is { } volcano)
            {
                Mix(ref hash, (uint)volcano.Object.Dx);
                Mix(ref hash, (uint)volcano.Object.Dz);
                Mix(ref hash, volcano.IsAnimation ? 1u : 0u);
                Mix(ref hash, volcano.Opaque ? 1u : 0u);
                MixImage(ref hash, volcano.Image);
            }

            foreach (var placed in _clouds.Concat(_horizon))
            {
                Mix(ref hash, (uint)placed.Object.Dx);
                Mix(ref hash, (uint)placed.Object.Dz);
                Mix(ref hash, (uint)(placed.Object.Row ?? -1));
                MixImage(ref hash, placed.Image);
            }

            return (hash ^ (hash >> 16) ^ (hash >> 32) ^ (hash >> 48)) & 0xFFFF;
        }
    }

    /// <summary>Mixes a decoded image's dimensions and palette indices, or an explicit absent-image marker.</summary>
    /// <param name="hash">The running FNV-1a state.</param>
    /// <param name="image">The rendered indexed image, or null.</param>
    private static void MixImage(ref ulong hash, IndexedBitmap? image)
    {
        if (image is null)
        {
            Mix(ref hash, uint.MaxValue);
            return;
        }

        Mix(ref hash, (uint)image.Width);
        Mix(ref hash, (uint)image.Height);
        MixBytes(ref hash, image.Indices);
    }

    /// <summary>Mixes each byte in source order into the renderer's fixed identity state.</summary>
    /// <param name="hash">The running FNV-1a state.</param>
    /// <param name="bytes">The original or remapped bytes whose values affect the image.</param>
    private static void MixBytes(ref ulong hash, byte[] bytes)
    {
        foreach (var value in bytes)
        {
            Mix(ref hash, value);
        }
    }

    /// <summary>Folds one value with the existing unchecked 64-bit FNV-1a multiplication.</summary>
    /// <param name="hash">The running state, updated in place.</param>
    /// <param name="value">The next value; signed source values are converted explicitly by their callers.</param>
    private static void Mix(ref ulong hash, uint value)
    {
        unchecked
        {
            hash = (hash ^ value) * 1099511628211UL;
        }
    }

    /// <summary>A placed sky object with the image the renderer draws for it.</summary>
    private sealed record Placed(ArenaSkyObject Object, IndexedBitmap Image, bool IsAnimation, bool Opaque);

    /// <summary>The distinct native coordinates one image axis samples, and each image index's slot among them.</summary>
    private sealed class SampleAxis
    {
        private readonly int[] _slots;
        private readonly int[] _values;
        private readonly bool _contiguous;

        /// <summary>Retains owned axis arrays and identifies whether native lookup can use a direct offset.</summary>
        /// <param name="values">Nonempty, strictly increasing distinct native coordinates.</param>
        /// <param name="slots">Each output coordinate's index into <paramref name="values" />.</param>
        private SampleAxis(int[] values, int[] slots)
        {
            _values = values;
            _slots = slots;
            _contiguous = values[^1] - values[0] + 1 == values.Length;
        }

        /// <summary>The number of distinct native coordinates in this axis.</summary>
        public int Count => _values.Length;

        /// <summary>The smallest sampled native coordinate.</summary>
        public int First => _values[0];

        /// <summary>The largest sampled native coordinate.</summary>
        public int Last => _values[^1];

        /// <summary>Every coordinate of a range, each its own slot.</summary>
        public static SampleAxis Range(int first, int count)
        {
            var values = new int[count];
            var slots = new int[count];
            for (var index = 0; index < count; index++)
            {
                values[index] = first + index;
                slots[index] = index;
            }

            return new SampleAxis(values, slots);
        }

        /// <summary>The axis of a non-decreasing map from image index to native coordinate.</summary>
        public static SampleAxis Of(int count, Func<int, int> native)
        {
            var values = new List<int>(Math.Min(count, 4_096));
            var slots = new int[count];
            for (var index = 0; index < count; index++)
            {
                var value = native(index);
                if (values.Count == 0 || values[^1] != value)
                {
                    values.Add(value);
                }

                slots[index] = values.Count - 1;
            }

            return new SampleAxis([.. values], slots);
        }

        /// <summary>Returns the native coordinate at a valid distinct-coordinate slot.</summary>
        /// <param name="slot">An index from zero through <see cref="Count" /> minus one.</param>
        /// <returns>The native coordinate.</returns>
        public int Value(int slot)
        {
            return _values[slot];
        }

        /// <summary>Returns the distinct-coordinate slot sampled by one output pixel on this axis.</summary>
        /// <param name="index">A valid output-axis index used to construct this map.</param>
        /// <returns>The index into the distinct native coordinates.</returns>
        public int Slot(int index)
        {
            return _slots[index];
        }

        /// <summary>The slot of a native coordinate, or -1 when the axis does not sample it.</summary>
        /// <param name="value">The native coordinate to locate.</param>
        /// <returns>The distinct-coordinate slot, or -1.</returns>
        /// <remarks>Uses a constant-time range check for contiguous coordinates, otherwise allocation-free binary search.</remarks>
        public int IndexOf(int value)
        {
            if (_contiguous)
            {
                var offset = value - _values[0];
                return (uint)offset < (uint)_values.Length ? offset : -1;
            }

            var found = Array.BinarySearch(_values, value);
            return found >= 0 ? found : -1;
        }
    }

    /// <summary>
    ///     The sampled grid with the widened view rectangle (left = min(first column, 0), right = max(last column, 319),
    ///     top = min(first row, 0), bottom = max(last row, 146)): every write lands only where a sampled column and row meet.
    /// </summary>
    private sealed class Canvas
    {
        private readonly byte[] _grid;
        private readonly SampleAxis _columns;
        private readonly SampleAxis _rows;

        /// <summary>Wraps the caller-owned sampled grid and widens the clip rectangle to include Arena's native view.</summary>
        /// <param name="grid">The mutable row-major grid, sized to distinct rows times distinct columns.</param>
        /// <param name="columns">The sampled native columns.</param>
        /// <param name="rows">The sampled native rows.</param>
        public Canvas(byte[] grid, SampleAxis columns, SampleAxis rows)
        {
            _grid = grid;
            _columns = columns;
            _rows = rows;
            Left = Math.Min(columns.First, 0);
            Right = Math.Max(columns.Last, ArenaSkyRules.ViewRight);
            Top = Math.Min(rows.First, 0);
            Bottom = Math.Max(rows.Last, ArenaSkyRules.ViewBottom);
        }

        /// <summary>The inclusive left edge of the widened native view.</summary>
        public int Left { get; }

        /// <summary>The inclusive right edge of the widened native view.</summary>
        public int Right { get; }

        /// <summary>The inclusive top edge of the widened native view.</summary>
        public int Top { get; }

        /// <summary>The inclusive bottom edge of the widened native view.</summary>
        public int Bottom { get; }

        /// <summary>Writes a palette index only when both native coordinates are sampled by the target image.</summary>
        /// <param name="x">The native column.</param>
        /// <param name="y">The native row.</param>
        /// <param name="index">The palette index to write.</param>
        public void Put(int x, int y, byte index)
        {
            var row = _rows.IndexOf(y);
            if (row < 0)
            {
                return;
            }

            var column = _columns.IndexOf(x);
            if (column >= 0)
            {
                _grid[row * _columns.Count + column] = index;
            }
        }

        /// <summary>
        ///     An image with its top-left at (x, y), clipped to the rectangle (inclusive); index 0 transparent unless
        ///     opaque; every written pixel also recorded in the sink when one is given (the star pass's dark test).
        /// </summary>
        /// <param name="x">The source image's native left column.</param>
        /// <param name="y">The source image's native top row.</param>
        /// <param name="image">The indexed source image, retained unchanged.</param>
        /// <param name="clipLeft">The inclusive minimum native column.</param>
        /// <param name="clipRight">The inclusive maximum native column.</param>
        /// <param name="clipTop">The inclusive minimum native row.</param>
        /// <param name="clipBottom">The inclusive maximum native row.</param>
        /// <param name="opaque">Whether palette index zero is written rather than treated as transparent.</param>
        /// <param name="sink">Optional star-write history, including written coordinates not sampled by the target.</param>
        public void Blit(int x, int y, IndexedBitmap image, int clipLeft, int clipRight, int clipTop, int clipBottom,
            bool opaque, Dictionary<(int X, int Y), byte>? sink)
        {
            var pixels = image.Indices;
            for (var j = 0; j < image.Height; j++)
            {
                var yy = y + j;
                if (yy < clipTop || yy > clipBottom)
                {
                    continue;
                }

                var row = _rows.IndexOf(yy);
                if (row < 0 && sink is null)
                {
                    continue;
                }

                for (var i = 0; i < image.Width; i++)
                {
                    var xx = x + i;
                    var index = pixels[j * image.Width + i];
                    if (xx < clipLeft || xx > clipRight || (index == 0 && !opaque))
                    {
                        continue;
                    }

                    if (sink is not null)
                    {
                        sink[(xx, yy)] = index;
                    }

                    if (row < 0)
                    {
                        continue;
                    }

                    var column = _columns.IndexOf(xx);
                    if (column >= 0)
                    {
                        _grid[row * _columns.Count + column] = index;
                    }
                }
            }
        }
    }
}
