using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Modeling.Scene;
using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>
///     Stormhold's and Dawnstar's own background as Shared's screen-space background (<see cref="IScreenBackgroundSource" />):
///     the view the game draws before its walls, the same in every frame unless the background holds a game spot (see
///     the remarks), so the floor and ceiling look as the game draws them. Shown under the game's depth scale
///     (<see cref="TravelsGameLens" />) in place of the floor and ceiling meshes, which then start switched off.
/// </summary>
/// <remarks>
///     <para>
///         <b>Image.</b> The game's own compositor draws the view of a cell with every cell open
///         (<see cref="TravelsViewCompositor.Compose" />): black, then the background picture (its columns 0 to 35 five
///         times across), then no wall. That 176 x 156 frame is the image, texel for texel; Shared stretches it over the
///         viewport unfiltered, so a viewport in the game's 176 x 156 shape shows it as the game does. Its content key is
///         the first eight bytes of the frame's SHA-256.
///     </para>
///     <para>
///         <b>Motion.</b> None for <see cref="For(TravelsViewPictures, int)" />: the game steps a whole cell at a
///         time and draws the same background at every cell, so the image never moves; walking between cells in the 3D
///         view shows it still, as the game would at each cell. With a game spot (<c>For(pictures, mapId, spot)</c>,
///         design d20 D7) the image turns with the camera and darkens with the lens's fade, as below.
///     </para>
///     <para>
///         <b>With a spot.</b> Each frame reads the spot (<see cref="TravelsGameSpot.Read" />) at the request's
///         camera and keeps three whole numbers of it: the yaw and the pitch in steps of <see cref="AngleQuantum" />
///         radians and the lens fade in 1 / <see cref="FadeSteps" /> steps, each rounded half to even. No spot, or a
///         whole fade, is one black texel under <see cref="BlackKey" />, so a turn there never refills. Three zero steps
///         are the frame and key above, exactly. Anything else is the warp: the frame as a camera turned by those angles
///         sees it, at <see cref="WarpScale" /> times the game's size, under a key that carries the three steps and
///         never equals the frame's own. The fill reads the steps back from the key, never from the camera, so two
///         requests with one size and one key fill the same pixels: a texel's ray through the game view's own pinhole
///         (its middle, focal length <see cref="TravelsSceneCamera.FocalPixels" />) is turned by the pitch about the
///         camera's right, then by the yaw about up, into the facing's frame and projected back onto the frame, which is
///         read with the picture's 36-column period across and clamped down; each channel is then darkened in whole
///         numbers by the fade.
///     </para>
///     <para><b>Clock.</b> None: zero frames a second; immutable, so a live view and a capture may share one instance.</para>
/// </remarks>
internal sealed class TravelsGameBackground : IScreenBackgroundSource
{
    /// <summary>
    ///     One step of the yaw and the pitch a warp's key carries, in radians: 0.027 game pixels at the lens.
    /// </summary>
    public const double AngleQuantum = 1e-4;

    /// <summary>The steps of the lens fade a warp's key carries: 1,024 steps are a fade of 1.</summary>
    public const int FadeSteps = 1024;

    /// <summary>The largest multiple of the game's view size a warp is drawn at: 704 x 624 texels.</summary>
    public const int MaximumWarpScale = 4;

    /// <summary>The key of the one black texel shown without a spot or at a whole fade.</summary>
    public const ulong BlackKey = 0;

    /// <summary>What Fill says when an image or rows are not what Describe gave.</summary>
    private const string NotDescribed = "The image was not described for this request and these rows.";

    /// <summary>The one black texel: <c>ScreenBackgroundPixels.Pack(0, 0, 0)</c>.</summary>
    private const uint BlackTexel = 0xFF000000u;

    /// <summary>What a warp's key adds to the yaw's or the pitch's steps, so that the field is never negative.</summary>
    private const int AngleBias = 32768;

    /// <summary>The first bit of the yaw's field in a warp's key.</summary>
    private const int PsiShift = 27;

    /// <summary>The first bit of the pitch's field in a warp's key.</summary>
    private const int PhiShift = 11;

    /// <summary>The width of the yaw's and the pitch's fields: 16 bits.</summary>
    private const ulong AngleMask = 0xFFFF;

    /// <summary>The fade's field, bits 0 to 10.</summary>
    private const ulong FadeMask = 0x7FF;

    /// <summary>The bit every warp's key term sets, so that it is never zero: bit 63.</summary>
    private const ulong WarpFlag = 1UL << 63;

    /// <summary>The bits no warp's key term sets: 43 to 62.</summary>
    private const ulong UnusedBits = 0x7FFF_F800_0000_0000;

    private readonly uint[] _pixels;

    private TravelsGameBackground(string picture, uint[] pixels, ulong contentKey, TravelsGameSpot? spot)
    {
        Picture = picture;
        _pixels = pixels;
        ContentKey = contentKey;
        Spot = spot;
    }

    /// <summary>The background picture's name.</summary>
    public string Picture { get; }

    /// <summary>The image's content key.</summary>
    public ulong ContentKey { get; }

    /// <summary>
    ///     The scene's game spot the image turns and darkens by (design d20 D7), or null for the background that never
    ///     moves (<see cref="For(TravelsViewPictures, int)" />).
    /// </summary>
    public TravelsGameSpot? Spot { get; }

    /// <inheritdoc />
    public double FramesPerSecond => 0;

    /// <inheritdoc />
    public long FirstFrame => ClassicSolidScreenBackground.FirstFrameNumber;

    /// <summary>
    ///     The layer sets the background takes the place of, the floor and the ceiling meshes: turned off wherever a
    ///     scene draws under the game's depth scale, in Explore &gt; Maps and in <c>render classic-world --game-lens</c>
    ///     alike (<c>ClassicWorldSource.HiddenLayerSets</c>), since Shared's lowering draws a set that is not in an
    ///     exclusive group unless the viewer turns it off, whatever the set's DefaultOn says.
    /// </summary>
    public static IReadOnlyList<string> ReplacedLayerSets { get; } =
        [SceneLayerKinds.LayerId(SceneLayerKinds.Terrain), SceneLayerKinds.LayerId(SceneLayerKinds.Ceilings)];

    /// <summary>A list of layer sets with <see cref="ReplacedLayerSets" /> after it, each set once, in order.</summary>
    /// <param name="sets">The sets turned off without the depth scale.</param>
    /// <returns>The sets turned off under the depth scale.</returns>
    /// <exception cref="ArgumentNullException">The sets are null.</exception>
    public static IReadOnlyList<string> WithReplacedSets(IReadOnlyList<string> sets)
    {
        ArgumentNullException.ThrowIfNull(sets);
        var all = new List<string>(sets.Count + ReplacedLayerSets.Count);
        foreach (var id in sets.Concat(ReplacedLayerSets))
        {
            if (!all.Contains(id, StringComparer.Ordinal))
            {
                all.Add(id);
            }
        }

        return all.AsReadOnly();
    }

    /// <summary>The background of a map's view, drawn by the game's compositor from the install's pictures.</summary>
    /// <param name="pictures">The install's view pictures.</param>
    /// <param name="mapId">The map (its background picture).</param>
    /// <returns>The background.</returns>
    /// <exception cref="ArgumentNullException">The pictures are null.</exception>
    public static TravelsGameBackground For(TravelsViewPictures pictures, int mapId)
    {
        ArgumentNullException.ThrowIfNull(pictures);
        var frame = TravelsViewCompositor.Compose(pictures, static (_, _) => TravelsCellBits.Open, mapId, 0, 0, 1);
        var rgba = frame.Rgba.Span;
        var pixels = new uint[TravelsViewTable.Width * TravelsViewTable.Height];
        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] = ScreenBackgroundPixels.Pack(rgba[4 * i], rgba[4 * i + 1], rgba[4 * i + 2]);
        }

        var key = BinaryPrimitives.ReadUInt64LittleEndian(SHA256.HashData(rgba));
        return new TravelsGameBackground(frame.FloorPicture, pixels, key, null);
    }

    /// <summary>
    ///     The background of a map's view that turns with the camera and darkens with the lens's fade (design d20 D7,
    ///     see the type remarks): the frame and key of <see cref="For(TravelsViewPictures, int)" />, read through the
    ///     scene's game spot.
    /// </summary>
    /// <param name="pictures">The install's view pictures.</param>
    /// <param name="mapId">The map (its background picture): the spot's shown map.</param>
    /// <param name="spot">The scene's game spot.</param>
    /// <returns>The background.</returns>
    /// <exception cref="ArgumentNullException">The pictures or the spot are null.</exception>
    /// <exception cref="ArgumentException">The spot is another map's.</exception>
    public static TravelsGameBackground For(TravelsViewPictures pictures, int mapId, TravelsGameSpot spot)
    {
        ArgumentNullException.ThrowIfNull(pictures);
        ArgumentNullException.ThrowIfNull(spot);
        if (spot.MapId != mapId)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"The spot is map {spot.MapId}'s; the background was asked for map {mapId}."), nameof(spot));
        }

        var still = For(pictures, mapId);
        return new TravelsGameBackground(still.Picture, still._pixels, still.ContentKey, spot);
    }

    /// <inheritdoc />
    public ScreenBackgroundImage Describe(in ScreenBackgroundRequest request)
    {
        if (Spot is not { } spot)
        {
            return new ScreenBackgroundImage(TravelsViewTable.Width, TravelsViewTable.Height, ContentKey);
        }

        // Only the projection's kind is read (D8: an orthographic eye has no spot); its field of view and extent
        // never are, since Shared stretches the image over the viewport as it does the frame.
        var camera = request.Camera;
        if (spot.Read(camera.Pose.Position, camera.Pose.Forward, camera.Lens.IsPerspective) is not { } reading)
        {
            return new ScreenBackgroundImage(1, 1, BlackKey);
        }

        var qFade = FadeStep(reading.State.Fade);
        if (qFade == FadeSteps)
        {
            return new ScreenBackgroundImage(1, 1, BlackKey);
        }

        var qPsi = AngleStep(reading.Yaw);
        var qPhi = AngleStep(reading.Pitch);
        if (qPsi == 0 && qPhi == 0 && qFade == 0)
        {
            return new ScreenBackgroundImage(TravelsViewTable.Width, TravelsViewTable.Height, ContentKey);
        }

        var scale = WarpScale(request.ViewportWidth);
        return new ScreenBackgroundImage(TravelsViewTable.Width * scale, TravelsViewTable.Height * scale,
            WarpKey(ContentKey, qPsi, qPhi, qFade));
    }

    /// <inheritdoc />
    public void Fill(in ScreenBackgroundRequest request, in ScreenBackgroundImage image, ScreenBackgroundPixels pixels)
    {
        if (Spot is null)
        {
            if (image.ContentKey != ContentKey || pixels.Width != TravelsViewTable.Width ||
                pixels.Height != TravelsViewTable.Height)
            {
                throw new ArgumentException(NotDescribed, nameof(image));
            }

            CopyFrame(pixels);
            return;
        }

        // With a spot the image is decoded from its size and key alone, never from the request's camera (D7).
        if (pixels.Width != image.Width || pixels.Height != image.Height)
        {
            throw new ArgumentException(NotDescribed, nameof(image));
        }

        if (image.Width == 1 && image.Height == 1 && image.ContentKey == BlackKey)
        {
            pixels.Row(0)[0] = BlackTexel;
            return;
        }

        if (image.Width == TravelsViewTable.Width && image.Height == TravelsViewTable.Height &&
            image.ContentKey == ContentKey)
        {
            CopyFrame(pixels);
            return;
        }

        if (!TryReadWarp(image, out var scale, out var qPsi, out var qPhi, out var qFade))
        {
            throw new ArgumentException(NotDescribed, nameof(image));
        }

        FillWarp(pixels, scale, qPsi, qPhi, qFade);
    }

    /// <summary>
    ///     The multiple of the game's view size a warp is drawn at for a viewport: its width over 176, at least 1 and at
    ///     most <see cref="MaximumWarpScale" />.
    /// </summary>
    /// <param name="viewportWidth">The viewport's width in pixels.</param>
    /// <returns>The multiple, 1 to <see cref="MaximumWarpScale" />.</returns>
    internal static int WarpScale(int viewportWidth)
    {
        return Math.Min(MaximumWarpScale, Math.Max(1, viewportWidth / TravelsViewTable.Width));
    }

    /// <summary>An angle in whole steps of <see cref="AngleQuantum" />, rounded half to even.</summary>
    /// <param name="radians">The angle in radians.</param>
    /// <returns>The steps.</returns>
    internal static int AngleStep(double radians)
    {
        return (int)Math.Round(radians / AngleQuantum, MidpointRounding.ToEven);
    }

    /// <summary>
    ///     A lens fade in whole 1 / <see cref="FadeSteps" /> steps, rounded half to even and kept to 0 to
    ///     <see cref="FadeSteps" />; a NaN fade is a whole one.
    /// </summary>
    /// <param name="fade">The fade, 0 to 1.</param>
    /// <returns>The steps, 0 to <see cref="FadeSteps" />.</returns>
    internal static int FadeStep(float fade)
    {
        if (float.IsNaN(fade))
        {
            return FadeSteps;
        }

        return (int)Math.Round(Math.Clamp((double)fade, 0, 1) * FadeSteps, MidpointRounding.ToEven);
    }

    /// <summary>
    ///     A warp's key: the frame's key XOR a term that sets bit 63 and carries the yaw's steps plus 32,768 in bits 27
    ///     to 42, the pitch's steps plus 32,768 in bits 11 to 26 and the fade's steps in bits 0 to 10, so it never
    ///     equals the frame's key.
    /// </summary>
    /// <param name="contentKey">The frame's key.</param>
    /// <param name="qPsi">The yaw's steps, -32,768 to 32,767.</param>
    /// <param name="qPhi">The pitch's steps, -32,768 to 32,767.</param>
    /// <param name="qFade">The fade's steps, 0 to 1,023.</param>
    /// <returns>The key.</returns>
    internal static ulong WarpKey(ulong contentKey, int qPsi, int qPhi, int qFade)
    {
        return contentKey ^ (WarpFlag | ((ulong)(uint)(qPsi + AngleBias) << PsiShift) |
                             ((ulong)(uint)(qPhi + AngleBias) << PhiShift) | (uint)qFade);
    }

    /// <summary>
    ///     A texel darkened by a fade's steps: each channel c becomes (c (1,024 - steps) + 512) / 1,024 rounded down,
    ///     the alpha 255; at 0 steps every channel is unchanged.
    /// </summary>
    /// <param name="pixel">The texel, red in bits 0 to 7.</param>
    /// <param name="qFade">The fade's steps, 0 to <see cref="FadeSteps" />.</param>
    /// <returns>The darkened texel.</returns>
    internal static uint Darken(uint pixel, int qFade)
    {
        var keep = (uint)(FadeSteps - qFade);
        var red = ((pixel & 0xFFu) * keep + 512u) >> 10;
        var green = (((pixel >> 8) & 0xFFu) * keep + 512u) >> 10;
        var blue = (((pixel >> 16) & 0xFFu) * keep + 512u) >> 10;
        return red | (green << 8) | (blue << 16) | 0xFF000000u;
    }

    /// <summary>
    ///     The picture column a frame column shows: the frame repeats the picture's columns 0 to 35 across, so frame
    ///     column c (rounded down) is picture column c mod 36, never negative.
    /// </summary>
    /// <param name="column">The frame column, any finite value.</param>
    /// <returns>The picture column, 0 to 35.</returns>
    internal static int PictureColumn(double column)
    {
        const int Period = TravelsViewTable.FloorCopyWidth;
        var whole = Math.Floor(column);
        if (whole >= int.MinValue && whole <= int.MaxValue)
        {
            var remainder = (int)whole % Period;
            return remainder < 0 ? remainder + Period : remainder;
        }

        return (int)((whole % Period + Period) % Period);
    }

    /// <summary>Copies the frame into rows of its own 176 x 156 size.</summary>
    private void CopyFrame(ScreenBackgroundPixels pixels)
    {
        for (var y = 0; y < TravelsViewTable.Height; y++)
        {
            _pixels.AsSpan(TravelsViewTable.Width * y, TravelsViewTable.Width).CopyTo(pixels.Row(y));
        }
    }

    /// <summary>
    ///     Reads a warp's size and key back: the multiple of the game's size, the yaw's, the pitch's and the fade's
    ///     steps. False when the image is not one <see cref="WarpKey" /> and <see cref="WarpScale" /> describe.
    /// </summary>
    private bool TryReadWarp(in ScreenBackgroundImage image, out int scale, out int qPsi, out int qPhi, out int qFade)
    {
        var term = image.ContentKey ^ ContentKey;
        scale = image.Width / TravelsViewTable.Width;
        qPsi = (int)((term >> PsiShift) & AngleMask) - AngleBias;
        qPhi = (int)((term >> PhiShift) & AngleMask) - AngleBias;
        qFade = (int)(term & FadeMask);
        return (term & WarpFlag) != 0 && (term & UnusedBits) == 0 && qFade < FadeSteps && scale >= 1 &&
               scale <= MaximumWarpScale && image.Width == TravelsViewTable.Width * scale &&
               image.Height == TravelsViewTable.Height * scale;
    }

    /// <summary>
    ///     Draws the warp (see the type remarks) into rows of 176 x 156 times a multiple, every texel through its row.
    /// </summary>
    private void FillWarp(ScreenBackgroundPixels pixels, int scale, int qPsi, int qPhi, int qFade)
    {
        const double CenterColumn = TravelsViewTable.Width / 2;
        const double CenterRow = TravelsSceneCamera.ViewCenterRow;
        var focal = TravelsSceneCamera.FocalPixels;
        var psi = qPsi * AngleQuantum;
        var phi = qPhi * AngleQuantum;
        var cosPsi = Math.Cos(psi);
        var sinPsi = Math.Sin(psi);
        var cosPhi = Math.Cos(phi);
        var sinPhi = Math.Sin(phi);

        // A texel column's part of the yaw, worked out once a column: u cos(psi) and u sin(psi), with u the texel's
        // game column less the middle. TryReadWarp keeps the width to at most MaximumWarpScale times the game's.
        Span<double> acrossCos = stackalloc double[MaximumWarpScale * TravelsViewTable.Width];
        Span<double> acrossSin = stackalloc double[MaximumWarpScale * TravelsViewTable.Width];
        for (var i = 0; i < pixels.Width; i++)
        {
            var u = (i + 0.5) / scale - CenterColumn;
            acrossCos[i] = u * cosPsi;
            acrossSin[i] = u * sinPsi;
        }

        for (var j = 0; j < pixels.Height; j++)
        {
            // The ray (u, v, F) turned by the pitch about the camera's right, then by the yaw about up, into the
            // facing's frame (X, Y, Z): Y and the pitched depth hold for the whole row.
            var v = CenterRow - (j + 0.5) / scale;
            var up = v * cosPhi + focal * sinPhi;
            var depth = -v * sinPhi + focal * cosPhi;
            var focalUp = focal * up;
            var depthSin = depth * sinPsi;
            var depthCos = depth * cosPsi;
            var row = pixels.Row(j);
            for (var i = 0; i < row.Length; i++)
            {
                var x = acrossCos[i] + depthSin;
                var z = depthCos - acrossSin[i];
                if (!(z > 0))
                {
                    row[i] = BlackTexel;
                    continue;
                }

                var column = CenterColumn + focal * x / z;
                var down = CenterRow - focalUp / z;
                if (!double.IsFinite(column) || !double.IsFinite(down))
                {
                    row[i] = BlackTexel;
                    continue;
                }

                var sourceRow = (int)Math.Clamp(Math.Floor(down), 0, TravelsViewTable.Height - 1);
                row[i] = Darken(_pixels[TravelsViewTable.Width * sourceRow + PictureColumn(column)], qFade);
            }
        }
    }
}
