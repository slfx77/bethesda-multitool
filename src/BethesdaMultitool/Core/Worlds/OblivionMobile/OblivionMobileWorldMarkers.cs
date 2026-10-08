using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.OblivionMobile;

/// <summary>The markers and grid lines of one Oblivion mobile level map, by layer.</summary>
/// <param name="LiveTiles">One marker per non-zero cell of the live object layer.</param>
/// <param name="HalfBlockers">One marker per cell of passability 2 to 5.</param>
/// <param name="GridLines">One line per cell boundary of the diamond grid.</param>
internal sealed record OblivionMobileWorldMarkerSet(
    IReadOnlyList<MapMarker> LiveTiles,
    IReadOnlyList<MapMarker> HalfBlockers,
    IReadOnlyList<MapShape> GridLines);

/// <summary>
///     Turns an Oblivion mobile level's <c>.jtm</c> cells into structured map markers
///     (<see cref="OblivionMobileWorldLegend" />) and its cell grid into lines, in the level's frame
///     (<see cref="OblivionMobileWorldFrame" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>Live object tiles.</b> Every non-zero cell of the last tile layer, the layer the engine repaints every frame
///         with the actors and the scripts change at run time, stands at its cell's center; its label is its tile id, the
///         only name the data gives it. When the paired atlas defines the tile, its footprint is the art's blit rectangle
///         (the diamond box moved by the frame's draw offset, <see cref="OblivionMobileIsometric.TileOrigin(int, int, OblivionMobileFrame)" />),
///         so a wall that rises out of its cell is selected where it is drawn. Markers follow the engine's draw walk (i
///         outer, j inner, <see cref="OblivionMobileIsometric.DrawOrder" />), so where two tiles overlap the later-drawn one
///         is also drawn and ranked later.
///     </para>
///     <para>
///         <b>Half-cell blockers.</b> Every cell of passability 2 to 5, at its center, labeled with its value; which half of
///         the cell each value blocks is not established (the passability raster colors them as blocked).
///     </para>
///     <para>
///         <b>Not placed:</b> anything the scripts position. Their opcodes carry position-shaped operands (cell pairs in
///         <c>TILE</c>, <c>TILECLR</c>, <c>TILERECT</c> and <c>SAYAT</c>, world-unit pairs in <c>SPRPOS</c> and
///         <c>WALKTO</c>), but the script reader proves their widths, not their meaning, and a script's instructions are not
///         tied to a level without following its control flow; so no spawn, actor, door, item or trigger marker is drawn.
///     </para>
///     <para>
///         <b>Grid.</b> One two-point line per cell boundary: i = 0 to W along the j axis and j = 0 to H along the i axis,
///         white at the Shared grid's alpha (40 of 255).
///     </para>
/// </remarks>
internal static class OblivionMobileWorldMarkers
{
    /// <summary>The grid's stroke: white at the Shared grid renderer's alpha, 40 of 255.</summary>
    public static Vector4 GridColor { get; } = new(1, 1, 1, 40 / 255f);

    /// <summary>Builds every marker and grid line of a level (see the type remarks).</summary>
    /// <param name="map">The level's tile map.</param>
    /// <param name="atlas">The paired atlas, or null when the level has no tile art.</param>
    /// <returns>The markers and lines.</returns>
    public static OblivionMobileWorldMarkerSet Build(OblivionMobileTileMap map, OblivionMobileAtlas? atlas)
    {
        ArgumentNullException.ThrowIfNull(map);
        var foreground = map.ForegroundLayer;
        var live = new List<MapMarker>();
        var blockers = new List<MapMarker>();
        foreach (var (i, j) in OblivionMobileIsometric.DrawOrder(map.Width, map.Height))
        {
            var index = j * map.Width + i;
            var center = OblivionMobileWorldFrame.CellCenter(i, j);
            var tile = foreground[index];
            if (tile != 0)
            {
                live.Add(new MapMarker(OblivionMobileWorldLegend.Element(OblivionMobileWorldLegend.LiveTileFamily, index),
                    center, TileLabel(tile), OblivionMobileWorldLegend.LiveTile, footprint: Footprint(atlas, tile)));
            }

            var passability = map.Passability[index];
            if (OblivionMobileWorldLevel.IsHalfBlocker(passability))
            {
                blockers.Add(new MapMarker(
                    OblivionMobileWorldLegend.Element(OblivionMobileWorldLegend.HalfBlockerFamily, index), center,
                    string.Create(CultureInfo.InvariantCulture, $"passability {passability}"),
                    OblivionMobileWorldLegend.HalfBlocker));
            }
        }

        return new OblivionMobileWorldMarkerSet(live, blockers, GridLines(map.Width, map.Height));
    }

    /// <summary>A live tile's label: its tile id.</summary>
    /// <param name="tile">The tile id.</param>
    /// <returns><c>tile N</c>.</returns>
    public static string TileLabel(byte tile)
    {
        return string.Create(CultureInfo.InvariantCulture, $"tile {tile}");
    }

    /// <summary>
    ///     The footprint of a tile's art relative to its cell's center: the frame's rectangle at the diamond box plus the
    ///     draw offset, so (dx - 16, dy - 8) to (dx - 16 + w, dy - 8 + h); null when the atlas does not define the tile or
    ///     its frame is empty.
    /// </summary>
    /// <param name="atlas">The atlas, or null.</param>
    /// <param name="tile">The tile id.</param>
    /// <returns>The footprint, or null.</returns>
    public static MapMarkerFootprint? Footprint(OblivionMobileAtlas? atlas, byte tile)
    {
        if (atlas is null || !atlas.TryGetTile(tile, out var frame, out _) || frame.Width == 0 || frame.Height == 0)
        {
            return null;
        }

        var left = frame.OffsetX - OblivionMobileWorldFrame.HalfCellWidth;
        var top = frame.OffsetY - OblivionMobileWorldFrame.HalfCellHeight;
        return new MapMarkerFootprint(left, top, left + frame.Width, top + frame.Height);
    }

    /// <summary>The grid's lines: W + 1 along the j axis, then H + 1 along the i axis.</summary>
    /// <param name="width">The grid width.</param>
    /// <param name="height">The grid height.</param>
    /// <returns>The lines.</returns>
    public static IReadOnlyList<MapShape> GridLines(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        var lines = new List<MapShape>(width + height + 2);
        for (var i = 0; i <= width; i++)
        {
            lines.Add(new MapShape(MapShapeKind.Polyline,
                [OblivionMobileWorldFrame.FromCell(i, 0), OblivionMobileWorldFrame.FromCell(i, height)], GridColor));
        }

        for (var j = 0; j <= height; j++)
        {
            lines.Add(new MapShape(MapShapeKind.Polyline,
                [OblivionMobileWorldFrame.FromCell(0, j), OblivionMobileWorldFrame.FromCell(width, j)], GridColor));
        }

        return lines;
    }
}
