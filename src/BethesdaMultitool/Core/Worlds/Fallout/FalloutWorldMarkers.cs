using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Fallout;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Fallout;

/// <summary>An exit grid's destination, the 16 bytes after its updated-flags dword.</summary>
/// <param name="Map">The destination map index; -1 and -2 occur and name no map (their meaning is not established).</param>
/// <param name="Hex">The destination hex.</param>
/// <param name="Elevation">The destination elevation.</param>
/// <param name="Rotation">The destination facing.</param>
internal readonly record struct FalloutWorldExit(int Map, int Hex, int Elevation, int Rotation);

/// <summary>The markers of one elevation's map.</summary>
/// <param name="Start">The header's start, when it is on this elevation and on the grid.</param>
/// <param name="Exits">The exit grids.</param>
/// <param name="Objects">Every other placed object the map's pictures do not draw (no frame resolves, or hidden).</param>
/// <param name="Drawn">Every other placed object whose frame the pictures with objects draw.</param>
internal sealed record FalloutWorldMarkerSet(
    IReadOnlyList<MapMarker> Start,
    IReadOnlyList<MapMarker> Exits,
    IReadOnlyList<MapMarker> Objects,
    IReadOnlyList<MapMarker> Drawn);

/// <summary>
///     Turns one elevation's decoded objects (<see cref="FalloutMapObject" />) and the header's start into markers in the
///     map's frame (<see cref="FalloutWorldFrame" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>What is placed.</b> Every object of the elevation's list whose hex is on the 200 x 200 grid
///         (<see cref="FalloutMapObject.IsPlaced" />); carried objects (an inventory's) are not on the map. A hidden object
///         (flag 0x1, which the renderer skips) is kept and marked disabled, so the viewer's disabled filter shows it; retail
///         places none. The marker stands at the object's anchor, the hex point plus (16, 8).
///     </para>
///     <para>
///         <b>Drawn or not.</b> An object other than an exit grid goes to <see cref="FalloutWorldMarkerSet.Drawn" /> when
///         the map's pictures draw its frame (the caller's test,
///         <see cref="BethesdaMultitool.Core.Rendering.Level2D.FalloutMapLevel2DSource.Draws" />), else to <see cref="FalloutWorldMarkerSet.Objects" />, so the map can keep a dot only where no sprite shows the
///         object (owner's note on the Fallout and Fallout 2 CD maps, 2026-11-23: "I would prefer if the sprites rendered
///         instead of having dots"). Exit grids keep their own layer either way: their dot carries the destination.
///     </para>
///     <para>
///         <b>Labels.</b> The prototype's name (<c>PRO_*.MSG</c>), else its <c>.LST</c> file, else its id. An exit grid is
///         labeled by its destination: its <c>Extra</c> is the updated-flags dword and 16 bytes the object reader's note
///         names map, hex, elevation and rotation (<see cref="FalloutMapObject.Extra" />), all big-endian. Measured on
///         retail: every non-negative destination map is an index the game's table holds and its elevation is one that
///         destination stores (Fallout 1 6,409 of 6,409, Fallout 2 2,185 of 2,185), while the next dword read as a map
///         resolves only 22 and 61 times (all zero); the rest name -1 or -2, whose meaning is not established
///         (<c>receipts/map_census_full.json</c>, <c>scripts/exits.py</c>).
///     </para>
///     <para>
///         <b>No headings.</b> A rotation (0 to 5) is shown in the inspection only: which screen direction each value faces
///         is not read here.
///     </para>
/// </remarks>
internal static class FalloutWorldMarkers
{
    /// <summary>The label of the header's start.</summary>
    public const string StartLabel = "Player start";

    /// <summary>Bytes of an exit grid's extra: the updated-flags dword and the four destination dwords.</summary>
    private const int ExitExtraLength = 20;

    /// <summary>Builds an elevation's markers.</summary>
    /// <param name="map">The parsed map.</param>
    /// <param name="elevation">The elevation shown.</param>
    /// <param name="prototypes">Each placed object's prototype, by id.</param>
    /// <param name="table">The game's map table, for exit grid destinations.</param>
    /// <param name="drawn">Whether the map's pictures draw an object's frame (see the type remarks).</param>
    /// <param name="cancellationToken">Cancels between objects.</param>
    /// <returns>The markers.</returns>
    public static FalloutWorldMarkerSet Build(FalloutMapFile map, FalloutMapElevation elevation,
        IReadOnlyDictionary<uint, FalloutWorldPrototype> prototypes, FalloutWorldMapTable table,
        Func<FalloutMapObject, bool> drawn, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(prototypes);
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(drawn);
        var start = new List<MapMarker>(1);
        if (map.PlayerElevation == (uint)elevation.Index && map.PlayerPosition < HexCount)
        {
            start.Add(new MapMarker(FalloutWorldLegend.StartElement(elevation.Index),
                FalloutWorldFrame.HexAnchor((int)map.PlayerPosition), StartLabel, FalloutWorldLegend.Start));
        }

        var exits = new List<MapMarker>();
        var objects = new List<MapMarker>();
        var shown = new List<MapMarker>();
        for (var ordinal = 0; ordinal < elevation.Objects.Count; ordinal++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var item = elevation.Objects[ordinal];
            if (!item.IsPlaced)
            {
                continue;
            }

            var category = FalloutWorldLegend.Category(item);
            var marker = new MapMarker(FalloutWorldLegend.ObjectElement(elevation.Index, ordinal),
                FalloutWorldFrame.HexAnchor(item.Hex), Label(item, prototypes, table), category,
                flags: item.IsHidden ? MapMarkerStates.Disabled : MapMarkerStates.None);
            if (category == FalloutWorldLegend.ExitGrid)
            {
                exits.Add(marker);
            }
            else if (drawn(item))
            {
                shown.Add(marker);
            }
            else
            {
                objects.Add(marker);
            }
        }

        return new FalloutWorldMarkerSet(start, exits, objects, shown);
    }

    /// <summary>A placed object's label (see the type remarks).</summary>
    /// <param name="item">The object.</param>
    /// <param name="prototypes">Prototypes by id.</param>
    /// <param name="table">The game's map table.</param>
    /// <returns>The label.</returns>
    public static string Label(FalloutMapObject item, IReadOnlyDictionary<uint, FalloutWorldPrototype> prototypes,
        FalloutWorldMapTable table)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(prototypes);
        ArgumentNullException.ThrowIfNull(table);
        if (item.IsExitGrid && TryReadExit(item, out var exit))
        {
            return ExitLabel(exit, table);
        }

        var prototype = prototypes.GetValueOrDefault(item.ProtoId);
        if (prototype?.Name is { } name)
        {
            return name;
        }

        return prototype?.FileName ?? string.Create(CultureInfo.InvariantCulture, $"0x{item.ProtoId:X8}");
    }

    /// <summary>An exit grid's destination, or false for an object whose extra is not one.</summary>
    /// <param name="item">The object.</param>
    /// <param name="exit">The destination on success.</param>
    /// <returns>True for an exit grid with a 20-byte extra.</returns>
    public static bool TryReadExit(FalloutMapObject item, out FalloutWorldExit exit)
    {
        ArgumentNullException.ThrowIfNull(item);
        exit = default;
        if (!item.IsExitGrid || item.Extra.Length != ExitExtraLength)
        {
            return false;
        }

        var span = item.Extra.Span;
        exit = new FalloutWorldExit(BinaryPrimitives.ReadInt32BigEndian(span[4..]),
            BinaryPrimitives.ReadInt32BigEndian(span[8..]), BinaryPrimitives.ReadInt32BigEndian(span[12..]),
            BinaryPrimitives.ReadInt32BigEndian(span[16..]));
        return true;
    }

    /// <summary>An exit grid's label: "Exit to STEM, elevation N", or the raw destination map when it names none.</summary>
    /// <param name="exit">The destination.</param>
    /// <param name="table">The game's map table.</param>
    /// <returns>The label.</returns>
    public static string ExitLabel(FalloutWorldExit exit, FalloutWorldMapTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        return table.StemOf(exit.Map) is { } stem
            ? string.Create(CultureInfo.InvariantCulture,
                $"Exit to {stem.ToUpperInvariant()}, elevation {exit.Elevation}")
            : string.Create(CultureInfo.InvariantCulture, $"Exit grid (destination map {exit.Map})");
    }

    /// <summary>Hexes on a grid.</summary>
    private const int HexCount = FalloutMapFile.HexGridWidth * FalloutMapFile.HexGridHeight;
}
