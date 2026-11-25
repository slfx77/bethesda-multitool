using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Rendering.Level2D;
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
/// <param name="Objects">
///     Every other placed object the map's pictures do not show: no frame resolves, hidden, or a critter or item drawn
///     but covered or empty (<see cref="FalloutWorldMarkers.PictureShows" />).
/// </param>
/// <param name="Drawn">
///     Every other placed object the pictures with objects draw and stand in for
///     (<see cref="FalloutWorldMarkers.PictureShows" />): walls, scenery and misc objects whatever their pixels, critters
///     and items when at least a quarter of them shows.
/// </param>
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
///         <b>Shown or not.</b> An object other than an exit grid goes to <see cref="FalloutWorldMarkerSet.Drawn" />
///         when the map's pictures show it (<see cref="PictureShows" />), else to
///         <see cref="FalloutWorldMarkerSet.Objects" />, so the map keeps a dot only where no sprite shows the object
///         (owner's note on the Fallout and Fallout 2 CD maps, 2026-11-23: "I would prefer if the sprites rendered
///         instead of having dots"). Shown means drawn: the picture blits its frame (<see cref="FalloutMapCover.TryGet" />).
///         For a critter or an item it also means that at least <see cref="LeastVisibleShare" /> of its own opaque
///         pixels are still on top in "Floor and objects" once the whole elevation is drawn
///         (<see cref="FalloutMapCover" />), so one with an empty frame, which shows nothing, keeps its dot too. A
///         critter behind a wall is drawn first and then covered by the wall, so it keeps its dot. Exit grids keep their
///         own layer either way: their dot carries the destination.
///     </para>
///     <para>
///         <b>Why a quarter.</b> A share is the same at any picture downscale, so an object gets the same answer on
///         every map. On the Fallout 1 CD's HALLDED (67 drawn critters, measured by
///         <c>FalloutMapArtDiagnosticTool.HallDed_ObjectsWithoutAFrame_AndCritterCover</c>) the shares fall into two
///         groups. Eleven critters show 0 to 0.1 %, and only three lie between the
///         groups: 10.5 % (45 of 428 pixels), 18.5 % (130 of 701) and 36.1 % (689 of 1,909). Every other critter shows
///         at least 58.5 %, and a ghoul at 69.6 % reads plainly in look 79's 100 % capture. Below a quarter, what shows
///         is a fragment of the figure. Above it, the 36 % mole rat still shows 689 pixels, more than a whole cave rat
///         (193 to 257), and its dot would only sit on its own sprite. Critter dots kept on HALLDED: 11 at a 10 %
///         threshold, 13 at 25 %, 14 at 50 %. Across the CDs, 101 of 1,095 drawn critters (Fallout 1) and 233 of 2,451
///         (Fallout 2) show less than 10 %. The CD-wide counts at 25 % and 50 % are not measured yet; the diagnostic
///         now writes them.
///     </para>
///     <para>
///         <b>Why critters and items only.</b> They are the map's contents: what a viewer looks for, small, and lost
///         entirely when covered, with nothing else drawn where they stand to say so. Walls and scenery are the map's
///         architecture. They are what covers a critter, and a covered wall or rock lies behind more of the same
///         structure, so nothing is lost from view. The rule does not reach them even when their frame is empty: the
///         empty frames are the maps' invisible blockers, misc 39,049, scenery 14,793 and walls 12,962 on the Fallout 1
///         CD (Fallout 2: 69,489, 46,741 and 21,496; <c>FalloutMapArtDiagnosticTool</c>'s sweep), and a dot on each
///         would bury the map. Hidden objects and objects without a frame keep their dots, whatever their family.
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

    /// <summary>
    ///     The least share of a drawn critter's or item's opaque pixels that must stay on top in "Floor and objects" for its
    ///     sprite to stand in for its dot: a quarter (see the type remarks for the rationale and counts).
    /// </summary>
    public const double LeastVisibleShare = 0.25;

    /// <summary>Bytes of an exit grid's extra: the updated-flags dword and the four destination dwords.</summary>
    private const int ExitExtraLength = 20;

    /// <summary>Builds an elevation's markers.</summary>
    /// <param name="map">The parsed map.</param>
    /// <param name="elevation">The elevation shown.</param>
    /// <param name="prototypes">Each placed object's prototype, by id.</param>
    /// <param name="table">The game's map table, for exit grid destinations.</param>
    /// <param name="pictured">
    ///     What the pictures with objects draw and how much of each shows
    ///     (<see cref="FalloutMapLevel2DSource.MeasureCover" /> of the same elevation; see the type remarks).
    /// </param>
    /// <param name="cancellationToken">Cancels between objects.</param>
    /// <returns>The markers.</returns>
    public static FalloutWorldMarkerSet Build(FalloutMapFile map, FalloutMapElevation elevation,
        IReadOnlyDictionary<uint, FalloutWorldPrototype> prototypes, FalloutWorldMapTable table,
        FalloutMapCover pictured, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(prototypes);
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(pictured);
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
            else if (PictureShows(item, pictured))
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

    /// <summary>
    ///     Whether the pictures with objects show an object well enough to stand in for its dot (see the type remarks):
    ///     they draw it, and for a critter or an item at least <see cref="LeastVisibleShare" /> of its opaque pixels are
    ///     still on top (so an empty critter or item frame does not stand in for its dot).
    /// </summary>
    /// <param name="item">An object.</param>
    /// <param name="pictured">The cover of the elevation the object is on.</param>
    /// <returns>True when the picture stands in for the dot; false for an object it does not draw.</returns>
    public static bool PictureShows(FalloutMapObject item, FalloutMapCover pictured)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(pictured);
        if (!pictured.TryGet(item, out var cover))
        {
            return false;
        }

        // Walls, scenery and misc stand in for their dots whatever their pixels (empty frames are invisible blockers);
        // a critter or item must show a quarter, which an empty frame never does.
        return !FollowsCoverRule(item.Type) || cover.ShowsAtLeast(LeastVisibleShare);
    }

    /// <summary>Whether a family's dot depends on how much of it shows: critters and items (see the type remarks).</summary>
    /// <param name="type">The prototype family.</param>
    /// <returns>True for critters and items.</returns>
    public static bool FollowsCoverRule(FalloutProType type)
    {
        return type is FalloutProType.Critter or FalloutProType.Item;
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
