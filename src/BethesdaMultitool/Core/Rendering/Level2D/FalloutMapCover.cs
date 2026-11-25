using System.Globalization;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.Rendering.Level2D;

/// <summary>One object a Fallout map picture draws: its frame's bitmap and where the bitmap goes in the shared frame.</summary>
/// <param name="Item">The placed object.</param>
/// <param name="Bitmap">Its frame's bitmap, as <see cref="FalloutMapLevel2DSource" /> blits it.</param>
/// <param name="Left">The bitmap's left edge in the shared frame (<see cref="FalloutMapLevel2DSource.ObjectPosition" />).</param>
/// <param name="Top">The bitmap's top edge in the shared frame.</param>
internal readonly record struct FalloutMapSpritePlacement(FalloutMapObject Item, IndexedBitmap Bitmap, int Left, int Top);

/// <summary>How much of one drawn object the finished picture shows.</summary>
/// <param name="Opaque">Its bitmap's opaque pixels: those whose palette alpha is not 0, the pixels the blit writes.</param>
/// <param name="Visible">Those still on top once every object of the elevation is drawn.</param>
internal readonly record struct FalloutMapSpriteCover(int Opaque, int Visible)
{
    /// <summary>The opaque pixels that objects drawn after it overwrite.</summary>
    public int Covered => Opaque - Visible;

    /// <summary>
    ///     Whether at least <paramref name="share" /> of its opaque pixels show. An object with no opaque pixel shows
    ///     nothing, so the answer is false for it at any share.
    /// </summary>
    /// <param name="share">The share, 0 to 1.</param>
    /// <returns>True when <see cref="Visible" /> is at least <paramref name="share" /> times <see cref="Opaque" />.</returns>
    public bool ShowsAtLeast(double share)
    {
        return Opaque > 0 && Visible >= share * Opaque;
    }
}

/// <summary>
///     The cover of every object one elevation's "Floor and objects" picture draws: for each object, how many of its own
///     opaque pixels are still on top after the whole elevation is drawn
///     (<see cref="FalloutMapLevel2DSource.MeasureCover" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>The measure.</b> The objects are taken in draw order (<see cref="FalloutMapLevel2DSource.Placements" />:
///         flat objects first, then the rest, each in hex order). An object's opaque pixel shows unless an object drawn
///         after it has an opaque pixel on the same spot. Floors lie under every object and roofs are not in this
///         picture, so neither counts; "Everything" also draws the roofs over the objects, which this measure does not
///         count. A pixel covered by several later objects counts once. This is the measure
///         <c>FalloutMapArtDiagnosticTool</c> reported (a pairwise overlap with each covered pixel marked once), moved
///         here so the map and the diagnostic share one implementation. Both count the same pixels: a pixel is covered
///         exactly when some later opaque pixel lands on it, which is when its final owner is not the object itself.
///     </para>
///     <para>
///         <b>How.</b> An owner buffer. Back to front, each object writes its draw index into every spot where it has an
///         opaque pixel, the way the blit writes colors. Then each object counts its opaque pixels and those that still
///         carry its index. The buffer spans the drawn objects' union one band of at most <see cref="BandRows" /> rows
///         at a time: in each band, every object that crosses it is painted in draw order and then counted. The bands
///         split each bitmap's rows without overlap, so the sums are exact and do not depend on the band height.
///     </para>
///     <para>
///         <b>Bounds.</b> Every frame must lie within <see cref="LatticeMargin" /> pixels of the 100 x 100 floor
///         lattice: x from -16 to 7,984 and y from -1,190 to 2,410, an 8,000 x 3,600 span
///         (<see cref="FalloutMapLevel2DSource.SquarePosition" /> of the corner tiles plus a tile's size). Hex points lie
///         inside that lattice. A frame reaches at most its width's half sideways and its height upward from its anchor,
///         plus its direction shift. Measured over the placed-object art of both CDs (items, scenery, walls and misc,
///         every frame; critters, the first frame), the largest reach is 482 pixels (Fallout 2 <c>ENCDOC01.FRM</c>). The
///         objects' own offsets on the CDs reach 75 pixels at most (a heuristic scan of every map's object records). So a
///         retail frame stays within about 600 pixels of the lattice, and 1,024 leaves room to spare. A frame further out
///         has a malformed offset or frame, and <see cref="Measure" /> refuses it with
///         <see cref="InvalidDataException" />, naming the object. That bound is what keeps the buffer bounded.
///     </para>
///     <para>
///         <b>Cost.</b> Memory: the buffer is the union's width times <see cref="BandRows" /> 32-bit indices, so at
///         most (8,000 + 2 x 1,024) x 128 x 4 B, about 4.9 MiB. Each drawn object adds about 80 bytes (its placement,
///         two counts, its cover and an index entry): about 0.4 MiB on the largest retail elevation, 4,876 placed objects
///         (Fallout 2 GSTFARM 0). For comparison, <see cref="FalloutMapLevel2DSource.Render" /> allocates the whole crop
///         at 4 bytes a pixel for each picture, over 100 MiB for a full lattice. Time: two passes over each drawn
///         bitmap's pixels (paint, then count), about as much work as drawing the objects twice, plus a bounds test per
///         object per band.
///     </para>
/// </remarks>
internal sealed class FalloutMapCover
{
    /// <summary>
    ///     The owner buffer's band height in rows. 128 keeps the buffer under 5 MiB on the widest allowed span and
    ///     leaves a wall or critter frame (tens to a few hundred rows) in a handful of bands. The value changes memory
    ///     and speed only, never the counts.
    /// </summary>
    public const int BandRows = 128;

    /// <summary>
    ///     How far past the 100 x 100 floor lattice, in pixels, a drawn frame may reach before it is refused as malformed
    ///     (see the type remarks: retail frames stay within about 600).
    /// </summary>
    public const int LatticeMargin = 1024;

    /// <summary>The lattice's extent in the shared frame, widened by <see cref="LatticeMargin" /> (see the type remarks).</summary>
    private static readonly (int Left, int Top, int Right, int Bottom) Allowed = AllowedExtent();

    private readonly FalloutMapSpriteCover[] _covers;
    private readonly Dictionary<FalloutMapObject, int> _indices;
    private readonly FalloutMapSpritePlacement[] _placements;

    private FalloutMapCover(FalloutMapSpritePlacement[] placements, FalloutMapSpriteCover[] covers)
    {
        _placements = placements;
        _covers = covers;
        _indices = new Dictionary<FalloutMapObject, int>(placements.Length, ReferenceEqualityComparer.Instance);
        for (var i = 0; i < placements.Length; i++)
        {
            _indices.TryAdd(placements[i].Item, i);
        }
    }

    /// <summary>The drawn objects in draw order, as measured.</summary>
    public IReadOnlyList<FalloutMapSpritePlacement> Placements => _placements;

    /// <summary>How many objects were measured.</summary>
    public int Count => _covers.Length;

    /// <summary>The cover of the object at a draw position.</summary>
    /// <param name="index">The position in <see cref="Placements" />.</param>
    /// <returns>Its cover.</returns>
    public FalloutMapSpriteCover this[int index] => _covers[index];

    /// <summary>
    ///     The draw position of an object, by reference, or -1 for an object the picture does not draw (hidden, without a
    ///     frame, or of another elevation or map).
    /// </summary>
    /// <param name="item">An object.</param>
    /// <returns>Its position in <see cref="Placements" />, or -1.</returns>
    public int IndexOf(FalloutMapObject item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return _indices.TryGetValue(item, out var index) ? index : -1;
    }

    /// <summary>The cover of an object, by reference, or false for an object the picture does not draw.</summary>
    /// <param name="item">An object.</param>
    /// <param name="cover">Its cover when it is drawn.</param>
    /// <returns>True when the picture draws it.</returns>
    public bool TryGet(FalloutMapObject item, out FalloutMapSpriteCover cover)
    {
        var index = IndexOf(item);
        cover = index < 0 ? default : _covers[index];
        return index >= 0;
    }

    /// <summary>Measures how much of each placed bitmap stays on top once all are drawn in order (see the type remarks).</summary>
    /// <param name="placements">The drawn objects, back to front.</param>
    /// <param name="palette">The palette the bitmaps index; an entry whose alpha is 0 is transparent.</param>
    /// <param name="cancellationToken">Cancels between bands.</param>
    /// <returns>The cover of each placement, in the same order.</returns>
    /// <exception cref="ArgumentException">A placement carries no object or no bitmap.</exception>
    /// <exception cref="InvalidDataException">
    ///     A frame reaches more than <see cref="LatticeMargin" /> pixels past the floor lattice; the message names the
    ///     object.
    /// </exception>
    public static FalloutMapCover Measure(IReadOnlyList<FalloutMapSpritePlacement> placements, Palette palette,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(placements);
        ArgumentNullException.ThrowIfNull(palette);
        var copy = placements.ToArray();
        var opaque = OpaqueIndices(palette);
        var opaqueCounts = new int[copy.Length];
        var visible = new int[copy.Length];
        int left = int.MaxValue, top = int.MaxValue, right = int.MinValue, bottom = int.MinValue;
        for (var i = 0; i < copy.Length; i++)
        {
            var placed = copy[i];
            if (placed.Item is null || placed.Bitmap is null)
            {
                throw new ArgumentException("A placement carries no object or no bitmap.", nameof(placements));
            }

            if (IsEmpty(placed.Bitmap))
            {
                continue;
            }

            RequireNearTheLattice(placed);
            left = Math.Min(left, placed.Left);
            top = Math.Min(top, placed.Top);
            right = Math.Max(right, placed.Left + placed.Bitmap.Width);
            bottom = Math.Max(bottom, placed.Top + placed.Bitmap.Height);
        }

        if (left < right)
        {
            var owner = new int[(right - left) * Math.Min(BandRows, bottom - top)];
            for (var bandTop = top; bandTop < bottom; bandTop += BandRows)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var band = new Band(left, right - left, bandTop, Math.Min(bandTop + BandRows, bottom));
                owner.AsSpan(0, (band.Bottom - band.Top) * band.Width).Fill(-1);
                for (var i = 0; i < copy.Length; i++)
                {
                    Paint(copy[i], i, opaque, owner, band);
                }

                for (var i = 0; i < copy.Length; i++)
                {
                    var (opaqueInBand, ownedInBand) = CountPixels(copy[i], i, opaque, owner, band);
                    opaqueCounts[i] += opaqueInBand;
                    visible[i] += ownedInBand;
                }
            }
        }

        var covers = new FalloutMapSpriteCover[copy.Length];
        for (var i = 0; i < copy.Length; i++)
        {
            covers[i] = new FalloutMapSpriteCover(opaqueCounts[i], visible[i]);
        }

        return new FalloutMapCover(copy, covers);
    }

    /// <summary>The corner tiles' squares (<c>square_coord</c>) widened by <see cref="LatticeMargin" />.</summary>
    private static (int Left, int Top, int Right, int Bottom) AllowedExtent()
    {
        var last = FalloutMapFile.GridWidth - 1;
        var (left, _) = FalloutMapLevel2DSource.SquarePosition(last, 0);
        var (_, top) = FalloutMapLevel2DSource.SquarePosition(0, 0);
        var (right, _) = FalloutMapLevel2DSource.SquarePosition(0, FalloutMapFile.GridHeight - 1);
        var (_, bottom) = FalloutMapLevel2DSource.SquarePosition(last, FalloutMapFile.GridHeight - 1);
        return (left - LatticeMargin, top - LatticeMargin, right + FalloutMapLevel2DSource.TileWidth + LatticeMargin,
            bottom + FalloutMapLevel2DSource.TileHeight + LatticeMargin);
    }

    /// <summary>Refuses a frame that reaches more than <see cref="LatticeMargin" /> past the lattice, naming its object.</summary>
    private static void RequireNearTheLattice(FalloutMapSpritePlacement placed)
    {
        long left = placed.Left, top = placed.Top;
        var right = left + placed.Bitmap.Width;
        var bottom = top + placed.Bitmap.Height;
        if (left >= Allowed.Left && top >= Allowed.Top && right <= Allowed.Right && bottom <= Allowed.Bottom)
        {
            return;
        }

        var item = placed.Item;
        var what = string.Create(CultureInfo.InvariantCulture,
            $"The object on hex {item.Hex} (prototype 0x{item.ProtoId:X8}, art 0x{item.FrameId:X8}, ") + string.Create(
            CultureInfo.InvariantCulture, $"offset {item.OffsetX}, {item.OffsetY})");
        var where = string.Create(CultureInfo.InvariantCulture,
            $" is drawn from ({left}, {top}) to ({right}, {bottom}), more than {LatticeMargin} pixels past the map's ") +
            "floor lattice: its offset or frame is malformed.";
        throw new InvalidDataException(what + where);
    }

    private static bool IsEmpty(IndexedBitmap bitmap)
    {
        return bitmap.Width == 0 || bitmap.Height == 0;
    }

    /// <summary>Which palette indices are opaque: alpha not 0, the test the map's blit applies.</summary>
    private static bool[] OpaqueIndices(Palette palette)
    {
        var rgba = palette.Rgba;
        var opaque = new bool[Palette.EntryCount];
        for (var i = 0; i < opaque.Length && i * 4 + 3 < rgba.Length; i++)
        {
            opaque[i] = rgba[i * 4 + 3] != 0;
        }

        return opaque;
    }

    /// <summary>Writes a placement's draw index into the band wherever it has an opaque pixel.</summary>
    private static void Paint(FalloutMapSpritePlacement placed, int index, bool[] opaque, int[] owner, Band band)
    {
        var bitmap = placed.Bitmap;
        if (IsEmpty(bitmap))
        {
            return;
        }

        var first = Math.Max(band.Top, placed.Top);
        var end = Math.Min(band.Bottom, placed.Top + bitmap.Height);
        var indices = bitmap.Indices;
        for (var y = first; y < end; y++)
        {
            var source = (y - placed.Top) * bitmap.Width;
            var target = (y - band.Top) * band.Width + (placed.Left - band.Left);
            for (var x = 0; x < bitmap.Width; x++)
            {
                if (opaque[indices[source + x]])
                {
                    owner[target + x] = index;
                }
            }
        }
    }

    /// <summary>A placement's opaque pixels in the band, and those of them that still carry its draw index.</summary>
    private static (int Opaque, int Owned) CountPixels(FalloutMapSpritePlacement placed, int index, bool[] opaque,
        int[] owner, Band band)
    {
        var bitmap = placed.Bitmap;
        if (IsEmpty(bitmap))
        {
            return (0, 0);
        }

        var first = Math.Max(band.Top, placed.Top);
        var end = Math.Min(band.Bottom, placed.Top + bitmap.Height);
        var indices = bitmap.Indices;
        var opaqueCount = 0;
        var owned = 0;
        for (var y = first; y < end; y++)
        {
            var source = (y - placed.Top) * bitmap.Width;
            var target = (y - band.Top) * band.Width + (placed.Left - band.Left);
            for (var x = 0; x < bitmap.Width; x++)
            {
                if (!opaque[indices[source + x]])
                {
                    continue;
                }

                opaqueCount++;
                if (owner[target + x] == index)
                {
                    owned++;
                }
            }
        }

        return (opaqueCount, owned);
    }

    /// <summary>The owner buffer's frame: the union's left edge and width, and the rows the current band covers.</summary>
    private readonly record struct Band(int Left, int Width, int Top, int Bottom);
}
