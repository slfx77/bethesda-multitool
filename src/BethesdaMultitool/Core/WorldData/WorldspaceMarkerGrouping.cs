using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.WorldData;

/// <summary>
///     Groups worldspace map markers by their owning worldspace for the 2D world map. Pure computation over
///     Core record models (no UI dependency), so it lives under Core/ and is headless-unit-testable; the
///     WinUI <c>WorldMapOverlayBuilder</c> delegates here.
/// </summary>
internal static class WorldspaceMarkerGrouping
{
    /// <summary>
    ///     PNAM "sParentUseFlags" bit 2 = "Use Map Data" (xEdit <c>wbDefinitionsFNV</c>): the worldspace
    ///     shares its parent's world-map image instead of having its own.
    /// </summary>
    private const ushort UseMapDataParentFlag = 0x0004;

    /// <summary>
    ///     Build a map of worldspace FormID → its map markers (the markers placed in that worldspace's own
    ///     cells), then fold in markers inherited from child worldspaces — via the FO3+ PNAM "Use Map Data"
    ///     flag (<see cref="AppendChildMarkersToParents" />) or, for TES4-era games whose WRLD has no PNAM,
    ///     via the bare WNAM chain (<see cref="AppendTes4ChildMarkersToAncestors" />).
    /// </summary>
    public static Dictionary<uint, List<PlacedReference>> GroupByWorldspace(
        List<WorldspaceRecord> worldspaces, BethesdaGame game)
    {
        var markersByWorldspace = new Dictionary<uint, List<PlacedReference>>();
        foreach (var ws in worldspaces)
        {
            var wsMarkers = new List<PlacedReference>();
            foreach (var cell in ws.Cells)
            {
                wsMarkers.AddRange(cell.PlacedObjects.Where(o => o.IsMapMarker));
            }

            if (wsMarkers.Count > 0)
            {
                markersByWorldspace[ws.FormId] = wsMarkers;
            }
        }

        if (!GameProfiles.For(game).HasWorldspaceDefaultWaterHeight)
        {
            AppendTes4ChildMarkersToAncestors(worldspaces, markersByWorldspace);
        }
        else
        {
            AppendChildMarkersToParents(worldspaces, markersByWorldspace);
        }

        return markersByWorldspace;
    }

    /// <summary>
    ///     <see cref="GroupByWorldspace(List{WorldspaceRecord}, BethesdaGame)" />, plus Morrowind's places
    ///     (<see cref="MorrowindPlaces" />), each once: a place the cell walk already found is not added again. Any
    ///     other game's marker list is not read here.
    /// </summary>
    public static Dictionary<uint, List<PlacedReference>> GroupByWorldspace(
        List<WorldspaceRecord> worldspaces, BethesdaGame game, IReadOnlyList<PlacedReference> mapMarkers)
    {
        var markersByWorldspace = GroupByWorldspace(worldspaces, game);
        var world = worldspaces.Find(ws => ws.FormId == WorldspaceRecord.Tes3SyntheticExteriorFormId);
        if (world is null)
        {
            return markersByWorldspace;
        }

        var places = MorrowindPlaces(world, game, mapMarkers).ToList();
        if (places.Count == 0)
        {
            return markersByWorldspace;
        }

        if (!markersByWorldspace.TryGetValue(world.FormId, out var held))
        {
            held = [];
            markersByWorldspace[world.FormId] = held;
        }

        var present = held.Select(marker => marker.FormId).ToHashSet();
        held.AddRange(places.Where(marker => present.Add(marker.FormId)));
        return markersByWorldspace;
    }

    /// <summary>
    ///     Morrowind's places of <paramref name="worldspace" />. TES3 has no map-marker records: the places BMT names
    ///     from exterior cells (<c>Tes3LocationMarkers</c>) are kept in the collection's map markers, never among a
    ///     cell's placed objects, so a cell walk finds none. They all belong to the one exterior worldspace every TES3
    ///     exterior cell belongs to (<see cref="WorldspaceRecord.Tes3SyntheticExteriorFormId" />); any other
    ///     worldspace, and any other game, takes none from the list.
    /// </summary>
    public static IEnumerable<PlacedReference> MorrowindPlaces(
        WorldspaceRecord worldspace, BethesdaGame game, IReadOnlyList<PlacedReference> mapMarkers)
    {
        if (game != BethesdaGame.Morrowind || worldspace.FormId != WorldspaceRecord.Tes3SyntheticExteriorFormId)
        {
            return [];
        }

        return mapMarkers.Where(marker => marker.IsMapMarker);
    }

    // TES4 WRLD carries no PNAM parent-use flags — the WNAM link IS the whole contract, and child
    // worldspaces share the parent's coordinate space (ICMarketDistrict's cell (7,17) sits at
    // Tamriel grid (7,17) world coordinates), so the engine surfaces city/district markers on the
    // ancestor maps. Fold each worldspace's OWN markers (snapshot — folded copies never re-fold) up
    // the entire WNAM chain, cycle-guarded. TransformMarkerToParentMap degrades to identity when
    // ONAM/bounds are absent, which is always true for TES4.
    private static void AppendTes4ChildMarkersToAncestors(
        List<WorldspaceRecord> worldspaces,
        Dictionary<uint, List<PlacedReference>> markersByWorldspace)
    {
        var worldspacesById = new Dictionary<uint, WorldspaceRecord>(worldspaces.Count);
        foreach (var ws in worldspaces)
        {
            worldspacesById.TryAdd(ws.FormId, ws);
        }

        var ownMarkers = new Dictionary<uint, List<PlacedReference>>(markersByWorldspace.Count);
        foreach (var (formId, markers) in markersByWorldspace)
        {
            ownMarkers[formId] = [.. markers];
        }

        foreach (var child in worldspaces)
        {
            if (!ownMarkers.TryGetValue(child.FormId, out var childMarkers) || childMarkers.Count == 0)
            {
                continue;
            }

            var visited = new HashSet<uint> { child.FormId };
            var parentId = child.ParentWorldspaceFormId ?? 0;
            while (parentId != 0 && visited.Add(parentId) &&
                   worldspacesById.TryGetValue(parentId, out var ancestor))
            {
                if (!markersByWorldspace.TryGetValue(parentId, out var ancestorMarkers))
                {
                    ancestorMarkers = [];
                    markersByWorldspace[parentId] = ancestorMarkers;
                }

                ancestorMarkers.AddRange(childMarkers.Select(m => TransformMarkerToParentMap(child, m)));
                parentId = ancestor.ParentWorldspaceFormId ?? 0;
            }
        }
    }

    // A child worldspace flagged "Use Map Data" (WNAM parent + PNAM bit 2) is drawn on its parent's world
    // map, so the engine shows the child's map markers on the parent's map — e.g. the FNV/FO3 sub-worldspaces
    // that hang off the main wasteland. Fold transformed copies into the parent's list so the 2D map surfaces
    // them when the parent worldspace is selected (WorldMapStateController keys off SelectedWorldspace). The
    // child keeps its original entry, so viewing the child directly is unaffected.
    private static void AppendChildMarkersToParents(
        List<WorldspaceRecord> worldspaces,
        Dictionary<uint, List<PlacedReference>> markersByWorldspace)
    {
        foreach (var child in worldspaces)
        {
            var flags = child.ParentUseFlags ?? 0;
            if (child.ParentWorldspaceFormId is not { } parentId || parentId == 0 ||
                (flags & UseMapDataParentFlag) == 0)
            {
                continue;
            }

            if (!markersByWorldspace.TryGetValue(child.FormId, out var childMarkers) || childMarkers.Count == 0)
            {
                continue;
            }

            if (!markersByWorldspace.TryGetValue(parentId, out var parentMarkers))
            {
                parentMarkers = [];
                markersByWorldspace[parentId] = parentMarkers;
            }

            parentMarkers.AddRange(childMarkers.Select(marker => TransformMarkerToParentMap(child, marker)));
        }
    }

    /// <summary>
    ///     Applies FNV/FO3 <c>TESWorldSpace::AdjustMapMarkerCoord(..., false)</c>: scale about the center of
    ///     the child's NAM0/NAM9 bounds, then add the ONAM X/Y offsets. Scale 0 is a sentinel that skips
    ///     scaling (the same as the engine), while absent ONAM data has the initialized 1/0/0 defaults.
    /// </summary>
    internal static PlacedReference TransformMarkerToParentMap(
        WorldspaceRecord child,
        PlacedReference marker)
    {
        // FNV/FO3 ONAM is { World Map Scale, X Offset, Y Offset }. These model property names predate that
        // recovered layout, but retain the three floats in their on-disk order.
        var scale = child.MapOffsetScaleX ?? 1.0f;
        var offsetX = child.MapOffsetScaleY ?? 0.0f;
        var offsetY = child.MapOffsetZ ?? 0.0f;

        var x = marker.X;
        var y = marker.Y;
        var z = marker.Z;
#pragma warning disable S1244 // Exact sentinel comparison mirrors the engine's own float equality (0 skips scaling, 1 is identity)
        if (scale != 1.0f && scale != 0.0f)
#pragma warning restore S1244
        {
            var centerX = ((child.BoundsMinX ?? 0.0f) + (child.BoundsMaxX ?? 0.0f)) * 0.5f;
            var centerY = ((child.BoundsMinY ?? 0.0f) + (child.BoundsMaxY ?? 0.0f)) * 0.5f;
            x = centerX + (x - centerX) * scale;
            y = centerY + (y - centerY) * scale;
            z *= scale;
        }

        return marker with
        {
            X = x + offsetX,
            Y = y + offsetY,
            Z = z
        };
    }
}
