using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;

namespace BethesdaMultitool.Core.Rendering.Level2D;

/// <summary>
///     Composites an Oblivion Mobile <c>.jtm</c> level into a picture — the 2D view for a game that
///     only ever had one.
///     <para>
///         The projection, the draw order and the per-frame offsets all come from
///         <see cref="OblivionMobileIsometric" />, which was written during the format work and has
///         never had a caller. This is that caller. Nothing about the geometry is decided here:
///         cells are 2:1 diamonds 32x16, tiles blit at the cell origin plus the atlas frame's own
///         (dx, dy), and inside one layer the walk is i-outer/j-inner ascending.
///     </para>
///     <para>
///         ⚠ That walk is NOT a depth sort and must not be replaced by one. The engine paints every
///         layer's cells in the same single order and lets tall tiles overlap as a consequence; sorting by
///         depth instead reorders exactly the wall tiles whose negative <c>dy</c> lifts them out of
///         their own cell, and they then occlude the wrong neighbours. Reproduce the walk.
///     </para>
///     <para>
///         Several layers are drawn ONE WHOLE LAYER AFTER ANOTHER, as the engine pre-renders its
///         background (<c>Composite</c>): every cell of a layer, in the walk, before any cell of the
///         next layer. Looping the layers inside each cell instead lets a later cell's low wall cover
///         an earlier cell's roof, torch or floor diamond on a higher layer.
///     </para>
///     <para>
///         Tile art is PNG, decoded through <see cref="PngImageDecoder" />, the same decoder the sprite
///         pipeline and the asset browser use, and through the tile's atlas entry's palette pairs
///         (<see cref="OblivionMobileAtlasSheet.ApplyPalettePairs" />, China 2007-9-10 only): a sheet
///         listed without pairs looks here as it does in its thumbnail, and a paired entry shows the
///         game's recolored sheet, which no file holds.
///     </para>
/// </summary>
internal sealed class OblivionMobileLevel2DSource : ILevel2DSource
{
    /// <summary>Layers in presentation order; only those with content are offered.</summary>
    private static readonly Level2DLayer[] LayerOrder =
        [Level2DLayer.Floor, Level2DLayer.Overlay, Level2DLayer.Walls];

    private readonly OblivionMobileAtlas _atlas;

    private readonly OblivionMobileTileMap _map;
    private readonly Func<string, byte[]?> _sheetLoader;
    private readonly Dictionary<string, DecodedTexture?> _sheets = new(StringComparer.OrdinalIgnoreCase);

    private OblivionMobileLevel2DSource(
        string displayName,
        OblivionMobileTileMap map,
        OblivionMobileAtlas atlas,
        Func<string, byte[]?> sheetLoader)
    {
        DisplayName = displayName;
        _map = map;
        _atlas = atlas;
        _sheetLoader = sheetLoader;
    }

    /// <inheritdoc />
    public string DisplayName { get; }

    /// <inheritdoc />
    public IReadOnlyList<Level2DLayer> Layers => LayerOrder;

    /// <inheritdoc />
    public Level2DRender? Render(Level2DLayer layer)
    {
        return RenderPlaced(layer)?.Render;
    }

    /// <summary>
    ///     Renders one layer exactly as <see cref="Render" /> does, together with where the picture's top-left pixel lies
    ///     in the engine's screen space (<see cref="OblivionMobileIsometric.CellOrigin" />'s frame: cell (i, j)'s diamond
    ///     box starts at <c>((i - j) * 16 - 16, (i + j) * 8)</c>). Each layer is sized from what it draws, so the floor,
    ///     the live object layer and the passability diamonds start at different screen points; placing every picture at
    ///     its own origin is what lines them up (the world viewer's map, <c>OblivionMobileWorldMapBuilder</c>).
    /// </summary>
    /// <param name="layer">The layer.</param>
    /// <returns>The picture and its screen origin, or null when this level cannot produce the layer.</returns>
    public OblivionMobilePlacedRender? RenderPlaced(Level2DLayer layer)
    {
        if (layer == Level2DLayer.Walls)
        {
            return RenderPassability();
        }

        var layers = layer switch
        {
            Level2DLayer.Floor => Enumerable.Range(0, Math.Max(0, _map.TileLayers.Count - 1)).ToArray(),
            Level2DLayer.Overlay => _map.TileLayers.Count > 0 ? [_map.TileLayers.Count - 1] : [],
            _ => []
        };

        return layers.Length == 0 ? null : Composite(layers);
    }

    /// <summary>
    ///     Wraps one level. <paramref name="sheetLoader" /> resolves an atlas sheet PATH to its PNG
    ///     bytes — from the JAR, a directory, or anywhere else — and returns null when the sheet is
    ///     missing, which draws that tile as nothing rather than failing the level. The tile's atlas
    ///     entry applies its palette pairs to the loaded bytes, so the loader returns the file as stored.
    /// </summary>
    public static OblivionMobileLevel2DSource ForMap(
        OblivionMobileTileMap map,
        OblivionMobileAtlas atlas,
        Func<string, byte[]?> sheetLoader,
        string? displayName = null)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(atlas);
        ArgumentNullException.ThrowIfNull(sheetLoader);

        return new OblivionMobileLevel2DSource(
            displayName ?? map.Name, map, atlas, sheetLoader);
    }

    /// <summary>
    ///     Composites the given tile layers onto one canvas as the engine pre-renders its background:
    ///     one whole layer after another, in the order given (ascending), each layer's cells in the
    ///     engine's walk. The canvas is sized from the placed tiles rather than from the grid, because
    ///     wall tiles carry a negative dy and rise above row 0.
    ///     <para>
    ///         Layer OUTER, cell inner. The game's background loop takes the layer outermost, then the
    ///         first cell coordinate, then the second (javap: English b.b(Graphics) offsets 57 to 334,
    ///         China 2007-9-20 e.l() and 2007-9-10 d.k() offsets 56 to 332); the live layer is drawn after
    ///         it by paint. Looping the layers inside each cell drew a later cell's layer 1 wall over an
    ///         earlier cell's layer 2 roof.
    ///     </para>
    /// </summary>
    private OblivionMobilePlacedRender? Composite(int[] layers)
    {
        var bounds = MeasureBounds(layers);
        if (bounds is not var (minX, minY, maxX, maxY) || maxX <= minX || maxY <= minY)
        {
            return null;
        }

        var width = maxX - minX;
        var height = maxY - minY;
        var rgba = new byte[width * height * 4];

        foreach (var layerIndex in layers)
        {
            foreach (var (i, j) in OblivionMobileIsometric.DrawOrder(_map.Width, _map.Height))
            {
                if (!TryResolve(layerIndex, i, j, out var frame, out var sheet))
                {
                    continue;
                }

                var (x, y) = OblivionMobileIsometric.TileOrigin(i, j, frame);
                Blit(rgba, width, height, sheet, frame, x - minX, y - minY);
            }
        }

        return new OblivionMobilePlacedRender(new Level2DRender(width, height, rgba), minX, minY);
    }

    /// <summary>
    ///     The union of every placed tile's blit rectangle, or null when the level places none.
    /// </summary>
    private (int MinX, int MinY, int MaxX, int MaxY)? MeasureBounds(int[] layers)
    {
        var minX = int.MaxValue;
        var minY = int.MaxValue;
        var maxX = int.MinValue;
        var maxY = int.MinValue;
        var any = false;

        foreach (var (i, j) in OblivionMobileIsometric.DrawOrder(_map.Width, _map.Height))
        {
            foreach (var layerIndex in layers)
            {
                if (!TryResolve(layerIndex, i, j, out var frame, out _))
                {
                    continue;
                }

                var (x, y) = OblivionMobileIsometric.TileOrigin(i, j, frame);
                minX = Math.Min(minX, x);
                minY = Math.Min(minY, y);
                maxX = Math.Max(maxX, x + frame.Width);
                maxY = Math.Max(maxY, y + frame.Height);
                any = true;
            }
        }

        return any ? (minX, minY, maxX, maxY) : null;
    }

    /// <summary>
    ///     Resolves a cell's tile to an atlas frame and a decoded sheet. A cell with no tile, an id
    ///     the atlas does not carry, or a sheet that will not load all resolve to "draw nothing" —
    ///     a missing tileset must leave a hole, not fail the level.
    /// </summary>
    private bool TryResolve(int layerIndex, int i, int j, out OblivionMobileFrame frame, out DecodedTexture? sheet)
    {
        frame = default;
        sheet = null;

        var id = TileAt(layerIndex, i, j);
        if (id == 0 || !_atlas.TryGetTileEntry(id, out frame, out var entry) ||
            frame.Width == 0 || frame.Height == 0)
        {
            return false;
        }

        sheet = LoadSheet(entry);
        return sheet is not null;
    }

    /// <summary>
    ///     Reads a cell of TILE layer <paramref name="tileLayer" />.
    ///     ⚠ <see cref="OblivionMobileTileMap.Cell" /> numbers layer 0 as PASSABILITY and the tile
    ///     layers from 1, while <see cref="OblivionMobileTileMap.TileLayers" /> is 0-based over the
    ///     tile layers alone. Passing one index to the other reads the passability plane as tile
    ///     ids, which renders a full, plausible-looking level built entirely from the wrong tile.
    /// </summary>
    private byte TileAt(int tileLayer, int i, int j)
    {
        return _map.Cell(tileLayer + 1, i, j);
    }

    /// <summary>
    ///     Decodes an entry's sheet once, through the entry's palette pairs, and remembers the outcome, including a
    ///     failure, under the entry's <see cref="OblivionMobileAtlasSheet.ImageKey" />: never by path alone, since one
    ///     atlas lists a sheet with and without pairs.
    /// </summary>
    private DecodedTexture? LoadSheet(OblivionMobileAtlasSheet entry)
    {
        var key = entry.ImageKey;
        if (_sheets.TryGetValue(key, out var cached))
        {
            return cached;
        }

        DecodedTexture? decoded = null;
        var bytes = _sheetLoader(entry.Path);
        if (bytes is not null && PngImageDecoder.HasPngSignature(bytes))
        {
            decoded = PngImageDecoder.Decode(entry.ApplyPalettePairs(bytes));
        }

        _sheets[key] = decoded;
        return decoded;
    }

    /// <summary>
    ///     Blits one atlas frame, honouring its mirror flag and compositing over what is already
    ///     there — tiles overlap by design, so a straight copy would punch transparent holes in the
    ///     tile underneath.
    /// </summary>
    private static void Blit(
        byte[] canvas, int canvasWidth, int canvasHeight, DecodedTexture? sheet,
        OblivionMobileFrame frame, int destX, int destY)
    {
        if (sheet is null)
        {
            return;
        }

        var pixels = sheet.Pixels;
        for (var row = 0; row < frame.Height; row++)
        {
            var sourceY = frame.SourceY + row;
            var y = destY + row;
            if (y < 0 || y >= canvasHeight || sourceY < 0 || sourceY >= sheet.Height)
            {
                continue;
            }

            for (var column = 0; column < frame.Width; column++)
            {
                var sourceX = frame.SourceX + (frame.Mirror ? frame.Width - 1 - column : column);
                var x = destX + column;
                if (x < 0 || x >= canvasWidth || sourceX < 0 || sourceX >= sheet.Width)
                {
                    continue;
                }

                var source = (sourceY * sheet.Width + sourceX) * 4;
                var alpha = pixels[source + 3];
                if (alpha == 0)
                {
                    continue;
                }

                var target = (y * canvasWidth + x) * 4;
                if (alpha == 255)
                {
                    canvas[target] = pixels[source];
                    canvas[target + 1] = pixels[source + 1];
                    canvas[target + 2] = pixels[source + 2];
                    canvas[target + 3] = 255;
                    continue;
                }

                canvas[target] = Over(pixels[source], canvas[target], alpha);
                canvas[target + 1] = Over(pixels[source + 1], canvas[target + 1], alpha);
                canvas[target + 2] = Over(pixels[source + 2], canvas[target + 2], alpha);
                canvas[target + 3] = (byte)Math.Min(255, canvas[target + 3] + alpha);
            }
        }
    }

    private static byte Over(byte source, byte destination, byte alpha)
    {
        return (byte)(((source * alpha) + (destination * (255 - alpha))) / 255);
    }

    /// <summary>
    ///     The passability grid as diamonds — the one layer that is not art. Drawn in the same
    ///     projection so it lines up with the composited level rather than being a separate
    ///     square-grid picture the reader has to mentally rotate.
    ///     <para>
    ///         The picture spans the grid's diamonds exactly: their boxes run from screen x
    ///         <c>-16 * H</c> (the box of cell (0, H - 1)) to <c>16 * W</c> (the box of cell (W - 1, 0)),
    ///         so screen x maps to picture x by adding <c>16 * H</c>. The offset was once <c>16 * (H - 1)</c>,
    ///         which cut the left half off cell (0, H - 1) and left a 16-pixel empty strip at the right.
    ///     </para>
    /// </summary>
    private OblivionMobilePlacedRender RenderPassability()
    {
        var width = (_map.Width + _map.Height) * OblivionMobileIsometric.HalfTileWidth;
        var height = (_map.Width + _map.Height) * OblivionMobileIsometric.HalfTileHeight;
        var rgba = new byte[Math.Max(1, width) * Math.Max(1, height) * 4];
        var originX = _map.Height * OblivionMobileIsometric.HalfTileWidth;

        foreach (var (i, j) in OblivionMobileIsometric.DrawOrder(_map.Width, _map.Height))
        {
            var value = _map.Passability[j * _map.Width + i];
            var (cellX, cellY) = OblivionMobileIsometric.CellOrigin(i, j);
            FillDiamond(rgba, width, height, cellX + originX, cellY, value);
        }

        return new OblivionMobilePlacedRender(new Level2DRender(width, height, rgba), -originX, 0);
    }

    /// <summary>Fills one 2:1 diamond whose bounding box starts at (x, y).</summary>
    private static void FillDiamond(
        byte[] canvas, int canvasWidth, int canvasHeight, int x, int y, byte passability)
    {
        for (var row = 0; row < OblivionMobileIsometric.TileHeight; row++)
        {
            // Half-width of the diamond at this row: widest at the middle, a point at each end.
            var fromMiddle = Math.Abs(row - OblivionMobileIsometric.TileHeight / 2) * 2;
            var half = OblivionMobileIsometric.TileWidth / 2 - fromMiddle;
            var py = y + row;
            if (half <= 0 || py < 0 || py >= canvasHeight)
            {
                continue;
            }

            for (var column = -half; column < half; column++)
            {
                var px = x + OblivionMobileIsometric.TileWidth / 2 + column;
                if (px < 0 || px >= canvasWidth)
                {
                    continue;
                }

                var offset = (py * canvasWidth + px) * 4;
                // Screen x is proportional to local world x minus local world y.
                // The game's two diagonal comparisons both include the center column.
                var blocked = passability switch
                {
                    0 => false,
                    2 or 3 => column <= 0,
                    4 or 5 => column >= 0,
                    _ => true
                };
                canvas[offset] = blocked ? (byte)96 : (byte)44;
                canvas[offset + 1] = blocked ? (byte)176 : (byte)46;
                canvas[offset + 2] = blocked ? (byte)120 : (byte)56;
                canvas[offset + 3] = 255;
            }
        }
    }
}

/// <summary>
///     One rendered Oblivion mobile layer with the engine-screen position of its top-left pixel
///     (<see cref="OblivionMobileLevel2DSource.RenderPlaced" />): picture pixel (x, y) shows screen point
///     (<see cref="ScreenX" /> + x, <see cref="ScreenY" /> + y), screen x running right and screen y down.
/// </summary>
/// <param name="Render">The picture, row-major RGBA.</param>
/// <param name="ScreenX">The screen x of the picture's left column.</param>
/// <param name="ScreenY">The screen y of the picture's top row.</param>
internal readonly record struct OblivionMobilePlacedRender(Level2DRender Render, int ScreenX, int ScreenY);
