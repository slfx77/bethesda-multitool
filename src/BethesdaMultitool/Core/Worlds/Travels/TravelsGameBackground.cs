using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Modeling.Scene;
using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>
///     Stormhold's and Dawnstar's own background as Shared's screen-space background (<see cref="IScreenBackgroundSource" />):
///     the view the game draws before its walls, the same in every frame, so the floor and ceiling look as the game
///     draws them. Shown under the game's depth scale (<see cref="TravelsGameLens" />) in place of the floor and ceiling
///     meshes, which then start switched off.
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
///         <b>Motion.</b> None: the game steps a whole cell at a time and draws the same background at every cell, so the
///         image never moves; walking between cells in the 3D view shows it still, as the game would at each cell.
///     </para>
///     <para><b>Clock.</b> None: zero frames a second; immutable, so a live view and a capture may share one instance.</para>
/// </remarks>
internal sealed class TravelsGameBackground : IScreenBackgroundSource
{
    private readonly uint[] _pixels;

    private TravelsGameBackground(string picture, uint[] pixels, ulong contentKey)
    {
        Picture = picture;
        _pixels = pixels;
        ContentKey = contentKey;
    }

    /// <summary>The background picture's name.</summary>
    public string Picture { get; }

    /// <summary>The image's content key.</summary>
    public ulong ContentKey { get; }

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
        return new TravelsGameBackground(frame.FloorPicture, pixels, key);
    }

    /// <inheritdoc />
    public ScreenBackgroundImage Describe(in ScreenBackgroundRequest request)
    {
        return new ScreenBackgroundImage(TravelsViewTable.Width, TravelsViewTable.Height, ContentKey);
    }

    /// <inheritdoc />
    public void Fill(in ScreenBackgroundRequest request, in ScreenBackgroundImage image, ScreenBackgroundPixels pixels)
    {
        if (image.ContentKey != ContentKey || pixels.Width != TravelsViewTable.Width ||
            pixels.Height != TravelsViewTable.Height)
        {
            throw new ArgumentException("The image was not described for this request and these rows.", nameof(image));
        }

        for (var y = 0; y < TravelsViewTable.Height; y++)
        {
            _pixels.AsSpan(TravelsViewTable.Width * y, TravelsViewTable.Width).CopyTo(pixels.Row(y));
        }
    }
}
