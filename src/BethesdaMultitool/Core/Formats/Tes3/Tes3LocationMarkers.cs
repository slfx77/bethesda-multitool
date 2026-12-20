using BethesdaMultitool.Core.Formats.Esm.Enums;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Tes3;

/// <summary>
///     The map markers BMT synthesizes for Morrowind (TES3), which has no map-marker records: one per distinct named
///     exterior location (a town or landmark, its cells' NAME; an unnamed exterior cell's "[x,y]" id names none), at
///     the mean of the centers of the cells that carry the name, so the world map labels Balmora or Vivec as later
///     games' XMRK markers label their towns.
///     <para>
///         The game marks the cells themselves (<see cref="NamedCells" />): Morrowind.exe 0x4C8540 paints a hollow
///         square, 5 pixels wide and color (202, 165, 96), in the 9-pixel block of every named exterior cell of its
///         512-pixel world map, so a town of several cells has several squares and no marker at its middle.
///     </para>
///     <para>
///         A load order derives them again from the merged cells (<see cref="Merge" />). Each plugin synthesizes its
///         own from its own cells, so Morrowind.esm, Tribunal.esm and Bloodmoon.esm together held 100 markers for 95
///         names (Ald-ruhn, Ebonheart, Khuul, Seyda Neen and "Vivec, Temple" twice;
///         MW-MERGED-CELLS/tools/measure_cells.out.txt, E): such a label was listed once per plugin and, where a plugin
///         holds only some of a town's cells, at another place.
///     </para>
/// </summary>
internal static class Tes3LocationMarkers
{
    private const float MorrowindCellWorldSize = 8192f;

    /// <summary>
    ///     The markers of <paramref name="cells" />, numbered from <paramref name="nextFormId" /> in the order their
    ///     names first appear (the parse of one plugin).
    /// </summary>
    internal static List<PlacedReference> Build(List<CellRecord> cells, ref uint nextFormId)
    {
        var locations = Locations(cells);
        var markers = new List<PlacedReference>(locations.Count);
        foreach (var (name, x, y) in locations)
        {
            markers.Add(new PlacedReference
            {
                FormId = nextFormId++,
                RecordType = "REFR",
                IsMapMarker = true,
                MarkerName = name,
                MarkerType = MapMarkerType.Settlement,
                X = x,
                Y = y,
                Z = 0f
            });
        }

        return markers;
    }

    /// <summary>
    ///     Whether <paramref name="reference" /> is one of these places: a Morrowind map marker with no base record.
    ///     No TES3 record is a map marker, so a place has no record of its own to show.
    /// </summary>
    internal static bool IsPlace(PlacedReference reference, BethesdaGame game)
    {
        return game == BethesdaGame.Morrowind && reference.IsMapMarker && reference.BaseFormId == 0;
    }

    /// <summary>Find an authored exterior door near the place label, or use the nearest named cell's center.</summary>
    internal static (float X, float Y)? FindViewTarget(PlacedReference place, IReadOnlyList<CellRecord> cells)
    {
        if (string.IsNullOrEmpty(place.MarkerName) || !float.IsFinite(place.X) || !float.IsFinite(place.Y))
            return null;

        var namedCells = cells.Where(cell => !cell.IsInterior && cell.GridX.HasValue && cell.GridY.HasValue &&
                                              string.Equals(cell.EditorId, place.MarkerName,
                                                  StringComparison.OrdinalIgnoreCase))
            .OrderBy(cell => DistanceSquared(CellCenter(cell.GridX!.Value),
                CellCenter(cell.GridY!.Value), place.X, place.Y));
        var halfCell = MorrowindCellWorldSize / 2f;
        (float X, float Y)? nearestCenter = null;
        foreach (var cell in namedCells)
        {
            var x = (float)CellCenter(cell.GridX!.Value);
            var y = (float)CellCenter(cell.GridY!.Value);
            nearestCenter ??= (x, y);
            var door = cell.PlacedObjects.Where(reference =>
                    reference is { DestinationCellFormId: > 0, TeleportPosRot: not null, IsInitiallyDisabled: false } &&
                    reference.X >= x - halfCell && reference.X < x + halfCell &&
                    reference.Y >= y - halfCell && reference.Y < y + halfCell)
                .MinBy(reference => DistanceSquared(reference.X, reference.Y, x, y));
            if (door is not null) return (door.X, door.Y);
        }
        return nearestCenter;
    }

    /// <summary>
    ///     The markers of a merged load: one per named location of <paramref name="mergedCells" />, placed over the
    ///     merged cells, keeping the FormID of the marker of that name with the lowest load stamp (the earliest
    ///     file's, as <see cref="Tes3CellMerge" /> keeps the earliest cell's; the base's first where two share a
    ///     stamp). A name no marker of either side carries gets none (there is no FormID to give it); a marker whose
    ///     name the merged cells no longer carry, or that has no name, is dropped, since every marker is derived from
    ///     cells.
    /// </summary>
    internal static List<PlacedReference> Merge(
        List<PlacedReference> baseMarkers, List<PlacedReference> overlayMarkers, List<CellRecord> mergedCells)
    {
        var byName = new Dictionary<string, PlacedReference>(StringComparer.OrdinalIgnoreCase);
        Collect(baseMarkers, byName);
        Collect(overlayMarkers, byName);

        var locations = Locations(mergedCells);
        var merged = new List<PlacedReference>(locations.Count);
        foreach (var (name, x, y) in locations)
        {
            if (byName.TryGetValue(name, out var marker))
            {
                merged.Add(marker with { MarkerName = name, X = x, Y = y, Z = 0f });
            }
        }

        return merged;
    }

    /// <summary>
    ///     Each distinct NAME of an exterior cell (ignoring case; the first spelling kept), with the mean of its
    ///     cells' centers (grid x 8192 + 4096 on each axis), in the order the names first appear.
    /// </summary>
    internal static List<(string Name, float X, float Y)> Locations(List<CellRecord> cells)
    {
        return [.. NamedCells(cells).Select(place => (place.Name,
            (float)place.Cells.Average(cell => CellCenter(cell.X)),
            (float)place.Cells.Average(cell => CellCenter(cell.Y))))];
    }

    /// <summary>
    ///     The grid cells of each distinct NAME of an exterior cell (ignoring case; the first spelling kept), in the
    ///     order the names first appear: the cells the game's own world map marks.
    /// </summary>
    internal static IReadOnlyList<(string Name, IReadOnlyList<(int X, int Y)> Cells)> NamedCells(
        IEnumerable<CellRecord> cells)
    {
        var groups = new Dictionary<string, List<(int X, int Y)>>(StringComparer.OrdinalIgnoreCase);
        var places = new List<(string Name, IReadOnlyList<(int X, int Y)> Cells)>();
        foreach (var c in cells)
        {
            if (c.IsInterior || c.GridX is not { } gx || c.GridY is not { } gy)
            {
                continue;
            }

            // Named exterior cells have a real NAME; unnamed ones get the synthetic "[x,y]" id.
            var name = c.EditorId;
            if (string.IsNullOrEmpty(name) || name.StartsWith('['))
            {
                continue;
            }

            if (!groups.TryGetValue(name, out var named))
            {
                groups.Add(name, named = []);
                places.Add((name, named));
            }

            named.Add((gx, gy));
        }

        return places;
    }

    private static double CellCenter(int grid) => (grid + 0.5) * MorrowindCellWorldSize;

    private static double DistanceSquared(double fromX, double fromY, double toX, double toY)
    {
        var dx = fromX - toX;
        var dy = fromY - toY;
        return dx * dx + dy * dy;
    }

    private static void Collect(List<PlacedReference> markers, Dictionary<string, PlacedReference> byName)
    {
        foreach (var marker in markers)
        {
            if (!marker.IsMapMarker || marker.MarkerName is not { Length: > 0 } name)
            {
                continue;
            }

            if (!byName.TryGetValue(name, out var held) || (marker.FormId >> 24) < (held.FormId >> 24))
            {
                byName[name] = marker;
            }
        }
    }
}
