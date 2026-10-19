using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.Worlds.Redguard;

/// <summary>One frame's sky image: its size, the viewport it is for, the frame's engine inputs and its content key.</summary>
internal readonly record struct RedguardSkyImage
{
    /// <summary>The image width in pixels.</summary>
    public required int Width { get; init; }

    /// <summary>The image height in pixels.</summary>
    public required int Height { get; init; }

    /// <summary>The viewport width the image is drawn over.</summary>
    public required int ViewportWidth { get; init; }

    /// <summary>The viewport height the image is drawn over.</summary>
    public required int ViewportHeight { get; init; }

    /// <summary>The image's magnification of the mode's 3D view.</summary>
    public required RedguardSkyPresentation Presentation { get; init; }

    /// <summary>
    ///     The frame's band constants; for the clear, the view's size alone (<see cref="RedguardSkyConstants.OfClear" />).
    /// </summary>
    public required RedguardSkyConstants Constants { get; init; }

    /// <summary>A, the pitch word.</summary>
    public required int Pitch { get; init; }

    /// <summary>B, the yaw word.</summary>
    public required int Yaw { get; init; }

    /// <summary>n, the frame counter.</summary>
    public required uint Counter { get; init; }

    /// <summary>A key that changes whenever the pixels do at the same size.</summary>
    public required ulong ContentKey { get; init; }
}

/// <summary>
///     One WORLD.INI world's sky as RG.EXE draws it, at any viewport size (docs/formats/redguard-rg-exe-sky-20261015.md):
///     the band of its sky image when it opens one, else MainLoop's clear to its background index. Immutable, so a live
///     view and a capture may use one instance at once; every file is read before it is built.
/// </summary>
/// <remarks>
///     <para>
///         <b>Adaptive</b> (owner ruling 2026-10-16; the 2026-10-19 verdict, items 4 and 7): the image is the viewport's
///         own size when both sides are at most <see cref="MaximumImageDimension" /> (Shared's limit), drawn texel for
///         pixel; a larger viewport gets an image whose longer side is that limit and whose other side keeps the viewport's
///         proportion, rounded down (a stated choice), evaluated at that image's own fy and fx and stretched by Shared. The
///         band is evaluated at every image pixel's center (<see cref="RedguardSkyBand" />).
///     </para>
///     <para>
///         <b>The clear</b> is one pixel of palette entry 0 when the background is 0 (every retail world without a sky:
///         black), else one row whose pixels show the background where the screen column under them carries it and palette
///         entry 0 where it does not (<see cref="RedguardSkyClear" />; none in retail). It reads no rotate, camera word or
///         counter (<see cref="RedguardSkyConstants.OfClear" />), so a rotate outside the band's domain never fails it.
///     </para>
///     <para>
///         <b>Key.</b> The image depends on the frame only through the drift-and-pitch row (t + c) &amp; m and the yaw
///         B &amp; 2047, so they, the image size and a 16-bit digest of the instance's other inputs make the content key.
///         The clear's one row of stripes keys the image height it was sampled at instead of its own 1, since its columns
///         follow fx, which that height decides.
///     </para>
/// </remarks>
internal sealed class RedguardSkyRenderer
{
    /// <summary>The largest image side: Shared's screen background limit.</summary>
    public const int MaximumImageDimension = 4_096;

    /// <summary>The largest viewport side (the Direct3D 12 texture limit, Shared's request limit).</summary>
    public const int MaximumViewportDimension = 16_384;

    private readonly RedguardSkyTables? _tables;
    private readonly uint[] _colors;
    private readonly ulong _identity;

    private RedguardSkyRenderer(RedguardSkySettings settings, RedguardSkyTables? tables, uint[] colors)
    {
        Settings = settings;
        _tables = tables;
        _colors = colors;
        _identity = Identity(settings, tables, colors);
    }

    /// <summary>The world's sky inputs.</summary>
    public RedguardSkySettings Settings { get; }

    /// <summary>The band's tables, or null for the clear.</summary>
    public RedguardSkyTables? Tables => _tables;

    /// <summary>Whether RG.EXE draws the world's sky band (else its clear).</summary>
    public bool IsBand => _tables is not null;

    /// <summary>Whether the image changes with the frame counter alone: a band with <c>sky_move</c> 1.</summary>
    public bool IsAnimated => IsBand && Settings.Drifts;

    /// <summary>The renderer of a world whose sky RG.EXE opens.</summary>
    /// <param name="settings">The world's sky inputs, which draw a band.</param>
    /// <param name="tables">The sky's tables, built over the world palette.</param>
    /// <returns>The renderer.</returns>
    /// <exception cref="ArgumentException">The settings draw no band.</exception>
    public static RedguardSkyRenderer Band(RedguardSkySettings settings, RedguardSkyTables tables)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(tables);
        if (!settings.DrawsBand)
        {
            throw new ArgumentException("The world opens no sky; its background is the clear.", nameof(settings));
        }

        var colors = new uint[Palette.EntryCount];
        for (var entry = 0; entry < colors.Length; entry++)
        {
            colors[entry] = tables.Color((byte)entry);
        }

        return new RedguardSkyRenderer(settings, tables, colors);
    }

    /// <summary>The renderer of a world whose frame RG.EXE clears to its background (no sky, or <c>sky_disable</c> 1).</summary>
    /// <param name="settings">The world's sky inputs.</param>
    /// <param name="palette">The world palette as stored.</param>
    /// <returns>The renderer.</returns>
    public static RedguardSkyRenderer Clear(RedguardSkySettings settings, Palette palette)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(palette);
        return new RedguardSkyRenderer(settings, null, RedguardSkyTables.Colors(palette));
    }

    /// <summary>The same world in another screen mode (a capture's override).</summary>
    /// <param name="mode">The mode.</param>
    /// <returns>A renderer whose settings name <paramref name="mode" />.</returns>
    public RedguardSkyRenderer WithScreenMode(RedguardScreenMode mode)
    {
        return new RedguardSkyRenderer(Settings with { ScreenMode = mode }, _tables, _colors);
    }

    /// <summary>The image size for a viewport (see the type remarks).</summary>
    /// <param name="viewportWidth">The viewport width, 1 to <see cref="MaximumViewportDimension" />.</param>
    /// <param name="viewportHeight">The viewport height, 1 to <see cref="MaximumViewportDimension" />.</param>
    /// <returns>The image size.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A side is outside its range.</exception>
    public static (int Width, int Height) ImageSize(int viewportWidth, int viewportHeight)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(viewportWidth, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(viewportWidth, MaximumViewportDimension);
        ArgumentOutOfRangeException.ThrowIfLessThan(viewportHeight, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(viewportHeight, MaximumViewportDimension);
        var longer = Math.Max(viewportWidth, viewportHeight);
        if (longer <= MaximumImageDimension)
        {
            return (viewportWidth, viewportHeight);
        }

        return (Math.Max(1, (int)((long)viewportWidth * MaximumImageDimension / longer)),
            Math.Max(1, (int)((long)viewportHeight * MaximumImageDimension / longer)));
    }

    /// <summary>Describes one frame's image for a viewport and the camera's forward direction.</summary>
    /// <param name="viewportWidth">The viewport width.</param>
    /// <param name="viewportHeight">The viewport height.</param>
    /// <param name="forward">The camera's forward direction in document coordinates.</param>
    /// <param name="counter">n, the frame counter.</param>
    /// <returns>The image.</returns>
    public RedguardSkyImage Describe(int viewportWidth, int viewportHeight, Vector3 forward, uint counter)
    {
        var (pitch, yaw) = RedguardSkyCamera.Angles(forward);
        return Describe(viewportWidth, viewportHeight, pitch, yaw, counter);
    }

    /// <summary>Describes one frame's image for a viewport and RG.EXE's camera words.</summary>
    /// <param name="viewportWidth">The viewport width.</param>
    /// <param name="viewportHeight">The viewport height.</param>
    /// <param name="pitch">A, raw.</param>
    /// <param name="yaw">B, raw.</param>
    /// <param name="counter">n, the frame counter.</param>
    /// <returns>The image.</returns>
    public RedguardSkyImage Describe(int viewportWidth, int viewportHeight, int pitch, int yaw, uint counter)
    {
        var (width, height) = ImageSize(viewportWidth, viewportHeight);
        var constants = Constants(pitch, yaw, counter);
        var presentation = RedguardSkyPresentation.Adaptive(Settings.ScreenMode, constants.Height, height);
        var frameKey = 0UL;
        var keyHeight = height;
        if (IsBand)
        {
            var row = (ulong)((constants.PitchRow + constants.Drift) & constants.Mask);
            frameKey = (1UL << 46) | ((ulong)(yaw & 2047) << 35) | (row << 26);
        }
        else if (Settings.Background == 0)
        {
            width = 1;
            height = 1;
            keyHeight = 1;
        }
        else
        {
            // One row of stripes, sampled at fx, which the full image height decides: the key keeps that height.
            height = 1;
        }

        return new RedguardSkyImage
        {
            Width = width,
            Height = height,
            ViewportWidth = viewportWidth,
            ViewportHeight = viewportHeight,
            Presentation = presentation,
            Constants = constants,
            Pitch = pitch,
            Yaw = yaw,
            Counter = counter,
            ContentKey = (_identity << 48) | frameKey | ((ulong)(uint)keyHeight << 13) | (uint)width
        };
    }

    /// <summary>Writes one row of a described image's colors.</summary>
    /// <param name="image">An image this renderer described.</param>
    /// <param name="row">The row, 0 to the image height - 1.</param>
    /// <param name="destination">At least the image width of pixels, packed as <see cref="RedguardSkyTables.Pack" /> packs them.</param>
    /// <exception cref="ArgumentOutOfRangeException">The row is outside the image.</exception>
    public void Fill(in RedguardSkyImage image, int row, Span<uint> destination)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, image.Height);
        if (_tables is { } tables)
        {
            RedguardSkyBand.RenderRow(image.Constants, image.Presentation, tables, image.Width, row, destination,
                new RedguardSkyColorLookup(tables, Settings.Background));
            return;
        }

        var pixels = destination[..image.Width];
        for (var x = 0; x < pixels.Length; x++)
        {
            pixels[x] = _colors[ClearIndex(image, x)];
        }
    }

    /// <summary>A described image's palette indices, row major: the pixels <see cref="Fill" /> colors.</summary>
    /// <param name="image">An image this renderer described.</param>
    /// <returns>Width x height palette indices.</returns>
    public byte[] Indices(in RedguardSkyImage image)
    {
        if (_tables is { } tables)
        {
            return RedguardSkyBand.RenderIndices(image.Constants, image.Presentation, tables, Settings.Background,
                image.Width, image.Height);
        }

        var indices = new byte[image.Width * image.Height];
        for (var x = 0; x < image.Width; x++)
        {
            indices[x] = ClearIndex(image, x);
        }

        for (var y = 1; y < image.Height; y++)
        {
            indices.AsSpan(0, image.Width).CopyTo(indices.AsSpan(y * image.Width));
        }

        return indices;
    }

    /// <summary>
    ///     RG.EXE's own frame of the 3D view, W x H palette indices at the pixel grid, row major: the proof frame, bit for
    ///     bit what 0xA2237 (or MainLoop's clear) writes into the 3D view for these camera words and counter.
    /// </summary>
    /// <param name="pitch">A, raw.</param>
    /// <param name="yaw">B, raw.</param>
    /// <param name="counter">n.</param>
    /// <returns>The frame.</returns>
    public byte[] NativeFrame(int pitch, int yaw, uint counter)
    {
        var constants = Constants(pitch, yaw, counter);
        return Indices(new RedguardSkyImage
        {
            Width = constants.Width,
            Height = constants.Height,
            ViewportWidth = constants.Width,
            ViewportHeight = constants.Height,
            Presentation = RedguardSkyPresentation.PixelGrid,
            Constants = constants,
            Pitch = pitch,
            Yaw = yaw,
            Counter = counter,
            ContentKey = 0
        });
    }

    /// <summary>The Inspection panel's one-line description.</summary>
    /// <returns>What is drawn, from which inputs, and how.</returns>
    public string Summary()
    {
        var culture = CultureInfo.InvariantCulture;
        if (_tables is not { } tables)
        {
            var color = _colors[Settings.Background];
            var stripes = Settings.Background == 0
                ? string.Empty
                : ", in 0x3433F9's stripes of 10 bytes in 16 beside palette index 0";
            return string.Create(culture,
                $"RG.EXE's clear for a world without a sky: palette index {Settings.Background} ({color & 0xFF}, {(color >> 8) & 0xFF}, {(color >> 16) & 0xFF}){stripes} ({Settings.Describe()})");
        }

        var remap = tables.LoadRemap
            ? string.Create(culture, $"load remap of {tables.RemappedEntries} used entries")
            : "no load remap";
        var drift = Settings.Drifts
            ? string.Create(culture,
                $"drifting with the frame counter at an Assumed {RedguardSkyClock.FramesPerSecond} frames a second")
            : "still (sky_move is not 1)";
        return string.Create(culture,
            $"{Settings.Describe()}; {tables.Size} x {tables.Size} sky, {remap}; {drift}; drawn as RG.EXE draws it, adaptively at the viewport's resolution");
    }

    /// <summary>The palette index of the clear at an image column.</summary>
    private byte ClearIndex(in RedguardSkyImage image, int column)
    {
        var screenColumn = RedguardSkyClear.ScreenColumn(image.Constants, image.Presentation, image.Width, column);
        return RedguardSkyClear.ShowsBackground(screenColumn) ? Settings.Background : (byte)0;
    }

    /// <summary>
    ///     The band's constants for the frame, or the clear's, which read only the mode and the scale: MainLoop's clear
    ///     reads no rotate, so a world without a sky draws whatever its rotates are, even outside the band's domain.
    /// </summary>
    private RedguardSkyConstants Constants(int pitch, int yaw, uint counter)
    {
        if (_tables is not { } tables)
        {
            return RedguardSkyConstants.OfClear(Settings.ScreenMode, Settings.ScreenScale);
        }

        return RedguardSkyConstants.Of(new RedguardSkyFrame
        {
            Mode = Settings.ScreenMode,
            ScreenScale = Settings.ScreenScale,
            Pitch = pitch,
            Yaw = yaw,
            Counter = counter,
            SkyMove = Settings.SkyMove,
            XRotate = Settings.XRotate,
            YRotate = Settings.YRotate,
            TextureSize = tables.Size
        });
    }

    /// <summary>A 16-bit FNV-1a digest of everything the pixels depend on besides the frame (the key's top bits).</summary>
    private static ulong Identity(RedguardSkySettings settings, RedguardSkyTables? tables, uint[] colors)
    {
        unchecked
        {
            var hash = 14695981039346656037UL;
            Mix(ref hash, (uint)settings.ScreenMode);
            Mix(ref hash, (uint)settings.ScreenScale);
            Mix(ref hash, (uint)settings.SkyMove);
            Mix(ref hash, (uint)settings.XRotate);
            Mix(ref hash, (uint)settings.YRotate);
            Mix(ref hash, settings.Background);
            foreach (var color in colors)
            {
                Mix(ref hash, color);
            }

            if (tables is not null)
            {
                Mix(ref hash, (uint)tables.Size);
                for (var row = 0; row < tables.Size; row++)
                {
                    foreach (var texel in tables.TextureRow(row))
                    {
                        Mix(ref hash, texel);
                    }
                }

                for (var hazeRow = 0; hazeRow < RedguardSkyTables.HazeRows; hazeRow++)
                {
                    for (var texel = 0; texel < 256; texel++)
                    {
                        Mix(ref hash, tables.Haze(hazeRow, (byte)texel));
                    }
                }
            }

            return (hash ^ (hash >> 16) ^ (hash >> 32) ^ (hash >> 48)) & 0xFFFF;
        }
    }

    private static void Mix(ref ulong hash, uint value)
    {
        unchecked
        {
            hash = (hash ^ value) * 1099511628211UL;
        }
    }
}
