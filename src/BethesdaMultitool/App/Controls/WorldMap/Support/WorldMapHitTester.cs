using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Export.Map;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;

namespace BethesdaMultitool;

/// <summary>
///     Hit testing logic for the world map: object bounds, placed objects,
///     map markers, and click handling.
/// </summary>
internal static class WorldMapHitTester
{
    /// <summary>
    ///     Bounding area threshold (in square world units) above which an object is considered
    ///     "large" for hit testing purposes. Large objects are deprioritized so smaller objects
    ///     beneath them remain clickable.
    /// </summary>
    private const float LargeBoundsAreaThreshold = 500f * 500f;

    [ThreadStatic] private static List<PlacedReference>? s_refHitScratch;

    /// <summary>
    ///     Tests whether worldPos hits the object's visual bounds (rotated AABB or circle fallback)
    ///     using pre-resolved <paramref name="extents" /> — one bounds lookup per object, shared with
    ///     the area classification. Returns squared distance to the object center if hit,
    ///     float.MaxValue otherwise.
    /// </summary>
    private static float HitTestObjectBoundsSquared(
        Vector2 worldPos, PlacedReference obj, in WorldMapBoundsMath.ClampedExtents extents, float zoom)
    {
        var pos = new Vector2(obj.X, -obj.Y);

        if (extents.HasBounds && (extents.HalfW >= 1f || extents.HalfH >= 1f))
        {
            // Transform test point into object's local (unrotated) space — inverse of the shared
            // draw yaw (PlacedReferenceTransform.MapCanvasYawRadians), so it tracks the fill/outline
            // paths automatically if the convention changes.
            var inverseRotation = Matrix3x2.CreateRotation(
                -PlacedReferenceTransform.MapCanvasYawRadians(obj.RotZ), pos);
            var localPoint = Vector2.Transform(worldPos, inverseRotation);

            // Add small padding for usability (5 screen pixels)
            var pad = 5f / zoom;
            if (localPoint.X >= pos.X - extents.HalfW - pad && localPoint.X <= pos.X + extents.HalfW + pad &&
                localPoint.Y >= pos.Y - extents.HalfH - pad && localPoint.Y <= pos.Y + extents.HalfH + pad)
            {
                return WorldSpatialIndex.DistanceSquared(worldPos, pos);
            }

            return float.MaxValue;
        }

        // No valid OBND -- fallback to circle
        var distSq = WorldSpatialIndex.DistanceSquared(worldPos, pos);
        var radius = 12f / zoom;
        return distSq <= radius * radius ? distSq : float.MaxValue;
    }

    internal static PlacedReference? HitTestPlacedObject(
        Vector2 worldPos, CellRecord? selectedCell, WorldViewData data,
        HashSet<PlacedObjectCategory> hiddenCategories, bool hideDisabledActors, float zoom)
    {
        if (selectedCell == null)
        {
            return null;
        }

        // Two-pass: prefer normal-sized objects over large-bounds objects so that
        // items beneath oversized bounding boxes remain clickable.
        PlacedReference? closestSmall = null;
        var closestSmallDist = float.MaxValue;
        PlacedReference? closestLarge = null;
        var closestLargeDist = float.MaxValue;

        foreach (var obj in selectedCell.PlacedObjects)
        {
            if (hiddenCategories.Contains(WorldMapOverviewRenderer.GetObjectCategory(obj, data)))
            {
                continue;
            }

            if (hideDisabledActors && obj.IsInitiallyDisabled)
            {
                continue;
            }

            // Resolve bounds once, then reuse for both the hit test and the area classification.
            var extents = WorldMapBoundsMath.Resolve(obj, data.BoundsIndex);
            var distSq = HitTestObjectBoundsSquared(worldPos, obj, extents, zoom);
            if (distSq >= float.MaxValue)
            {
                continue;
            }

            var dist = MathF.Sqrt(distSq);
            if (extents.Area > LargeBoundsAreaThreshold)
            {
                if (dist < closestLargeDist)
                {
                    closestLargeDist = dist;
                    closestLarge = obj;
                }
            }
            else
            {
                if (dist < closestSmallDist)
                {
                    closestSmallDist = dist;
                    closestSmall = obj;
                }
            }
        }

        return closestSmall ?? closestLarge;
    }

    internal static PlacedReference? HitTestPlacedObjectInOverview(
        Vector2 worldPos, WorldViewData data,
        List<CellRecord> activeCells,
        IReadOnlyDictionary<(int x, int y), CellRecord>? cellGridLookup,
        HashSet<PlacedObjectCategory> hiddenCategories,
        bool hideDisabledActors, float zoom,
        WorldSpatialIndex? spatialIndex = null)
    {
        if (zoom < 0.02f || activeCells.Count == 0)
        {
            return null;
        }

        var useBounds = zoom > 0.07f;
        var hitRadius = 30f / zoom;
        var queryRadius = useBounds ? Math.Max(hitRadius, WorldMapBoundsMath.MaxHalfExtent + 5f / zoom) : hitRadius;

        // Two-pass: prefer normal-sized objects over large-bounds objects so that
        // items beneath oversized bounding boxes remain clickable.
        PlacedReference? closestSmall = null;
        var closestSmallDist = float.MaxValue;
        PlacedReference? closestLarge = null;
        var closestLargeDist = float.MaxValue;

        if (spatialIndex is not null)
        {
            var candidates = s_refHitScratch ??= new List<PlacedReference>(128);
            spatialIndex.QueryRefsNear(worldPos, queryRadius, candidates);
            foreach (var obj in candidates)
            {
                if (hiddenCategories.Contains(WorldMapOverviewRenderer.GetObjectCategory(obj, data)))
                {
                    continue;
                }

                if (hideDisabledActors && obj.IsInitiallyDisabled)
                {
                    continue;
                }

                // At low zoom, only actors and map markers are rendered
                if (zoom < 0.05f && obj.RecordType is not ("ACHR" or "ACRE") && !obj.IsMapMarker)
                {
                    continue;
                }

                ClassifyHit(worldPos, obj, data, useBounds, hitRadius, zoom,
                    ref closestSmall, ref closestSmallDist,
                    ref closestLarge, ref closestLargeDist);
            }
        }
        else
        {
            // Only check cells near the cursor (3x3 grid around cursor cell)
            var cellWorldSize = data.CellWorldSize;
            var cellX = (int)Math.Floor(worldPos.X / cellWorldSize);
            var cellY = (int)Math.Floor(-worldPos.Y / cellWorldSize);

            for (var dx = -1; dx <= 1; dx++)
            {
                for (var dy = -1; dy <= 1; dy++)
                {
                    if (cellGridLookup?.TryGetValue((cellX + dx, cellY + dy), out var cell) != true)
                    {
                        continue;
                    }

                    foreach (var obj in cell!.PlacedObjects)
                    {
                        if (hiddenCategories.Contains(WorldMapOverviewRenderer.GetObjectCategory(obj, data)))
                        {
                            continue;
                        }

                        if (hideDisabledActors && obj.IsInitiallyDisabled)
                        {
                            continue;
                        }

                        // At low zoom, only actors and map markers are rendered
                        if (zoom < 0.05f && obj.RecordType is not ("ACHR" or "ACRE") && !obj.IsMapMarker)
                        {
                            continue;
                        }

                        ClassifyHit(worldPos, obj, data, useBounds, hitRadius, zoom,
                            ref closestSmall, ref closestSmallDist,
                            ref closestLarge, ref closestLargeDist);
                    }
                }
            }

            // Also check persistent cells
            foreach (var cell in activeCells)
            {
                if (cell.GridX.HasValue && cell.GridY.HasValue && !cell.HasPersistentObjects)
                {
                    continue;
                }

                foreach (var obj in cell.PlacedObjects)
                {
                    if (obj.IsMapMarker ||
                        hiddenCategories.Contains(WorldMapOverviewRenderer.GetObjectCategory(obj, data)))
                    {
                        continue;
                    }

                    if (hideDisabledActors && obj.IsInitiallyDisabled)
                    {
                        continue;
                    }

                    // At low zoom, only actors are rendered via DrawActorDots
                    if (zoom < 0.05f && obj.RecordType is not ("ACHR" or "ACRE"))
                    {
                        continue;
                    }

                    ClassifyHit(worldPos, obj, data, useBounds, hitRadius, zoom,
                        ref closestSmall, ref closestSmallDist,
                        ref closestLarge, ref closestLargeDist);
                }
            }
        }

        return closestSmall ?? closestLarge;
    }

    /// <summary>
    ///     Tests a single object for a hit and classifies it as small or large bounds,
    ///     updating the respective closest candidate.
    /// </summary>
    private static void ClassifyHit(
        Vector2 worldPos, PlacedReference obj, WorldViewData data,
        bool useBounds, float hitRadius, float zoom,
        ref PlacedReference? closestSmall, ref float closestSmallDist,
        ref PlacedReference? closestLarge, ref float closestLargeDist)
    {
        // Resolve bounds once, then reuse for both the hit test and the area classification.
        var extents = WorldMapBoundsMath.Resolve(obj, data.BoundsIndex);

        float dist;
        if (useBounds)
        {
            dist = HitTestObjectBoundsSquared(worldPos, obj, extents, zoom);
        }
        else
        {
            var objPos = new Vector2(obj.X, -obj.Y);
            dist = WorldSpatialIndex.DistanceSquared(worldPos, objPos);
            if (dist >= hitRadius * hitRadius)
            {
                dist = float.MaxValue;
            }
        }

        if (dist >= float.MaxValue)
        {
            return;
        }

        if (extents.Area > LargeBoundsAreaThreshold)
        {
            if (dist < closestLargeDist)
            {
                closestLargeDist = dist;
                closestLarge = obj;
            }
        }
        else
        {
            if (dist < closestSmallDist)
            {
                closestSmallDist = dist;
                closestSmall = obj;
            }
        }
    }

    internal static PlacedReference? HitTestMapMarker(
        Vector2 worldPos, List<PlacedReference> filteredMarkers,
        HashSet<PlacedObjectCategory> hiddenCategories, float zoom,
        GameProfile profile,
        WorldSpatialIndex? spatialIndex = null,
        MorrowindLocationSquares? locations = null, Vector2 panOffset = default)
    {
        if (filteredMarkers.Count == 0 || hiddenCategories.Contains(PlacedObjectCategory.MapMarker))
        {
            return null;
        }

        if (locations is not null)
            return locations.HitTest(filteredMarkers, worldPos * zoom + panOffset, zoom, panOffset);

        PlacedReference? closest = null;
        var closestDistSq = float.MaxValue;
        var metrics = MapMarkerMetrics.Resolve(profile, zoom);
        var usableZoom = float.IsFinite(zoom) && zoom > 0f ? zoom : 0.000001f;
        var hitRadius = metrics.HitRadiusPixels / usableZoom;
        var hitRadiusSq = hitRadius * hitRadius;

        var candidates = filteredMarkers;
        if (spatialIndex is not null)
        {
            candidates = s_refHitScratch ??= new List<PlacedReference>(128);
            spatialIndex.QueryMarkersNear(worldPos, hitRadius, candidates);
        }

        foreach (var marker in candidates)
        {
            var markerPos = new Vector2(marker.X, -marker.Y);
            var distSq = WorldSpatialIndex.DistanceSquared(worldPos, markerPos);

            if (distSq < hitRadiusSq && distSq < closestDistSq)
            {
                closestDistSq = distSq;
                closest = marker;
            }
        }

        return closest;
    }

    /// <summary>
    ///     Handles a click at the given screen position. Returns the action to take.
    /// </summary>
    internal static ClickResult HandleClick(
        Vector2 screenPos,
        WorldMapControl.ViewMode mode,
        WorldViewData? data,
        List<CellRecord> activeCells,
        CellRecord? selectedCell,
        List<PlacedReference> filteredMarkers,
        IReadOnlyDictionary<(int x, int y), CellRecord>? cellGridLookup,
        WorldSpatialIndex? spatialIndex,
        HashSet<PlacedObjectCategory> hiddenCategories,
        bool hideDisabledActors,
        float zoom, Vector2 panOffset)
    {
        if (data == null)
        {
            return ClickResult.None;
        }

        var worldPos = WorldMapViewportHelper.ScreenToWorld(screenPos, zoom, panOffset);

        if (mode == WorldMapControl.ViewMode.WorldOverview)
        {
            // Check map markers first (they're drawn on top)
            var marker = HitTestMapMarker(
                worldPos, filteredMarkers, hiddenCategories, zoom,
                GameProfiles.For(data.Game), spatialIndex, data.MorrowindLocations, panOffset);
            if (marker != null)
            {
                return ClickResult.InspectObject(marker);
            }

            // Check placed objects
            var obj = HitTestPlacedObjectInOverview(worldPos, data, activeCells, cellGridLookup,
                hiddenCategories, hideDisabledActors, zoom, spatialIndex);
            if (obj != null)
            {
                return ClickResult.InspectObject(obj);
            }

            // Find cell at click position
            if (activeCells.Count > 0)
            {
                var cellWorldSize = data?.CellWorldSize ?? WorldGridConstants.CellSize;
                var cellX = (int)Math.Floor(worldPos.X / cellWorldSize);
                var cellY = (int)Math.Floor(-worldPos.Y / cellWorldSize);

                if (cellGridLookup != null &&
                    cellGridLookup.TryGetValue((cellX, cellY), out var cell))
                {
                    return ClickResult.InspectCell(cell);
                }
            }
        }
        else if (mode == WorldMapControl.ViewMode.CellDetail && selectedCell != null)
        {
            var hitObj = HitTestPlacedObject(worldPos, selectedCell, data,
                hiddenCategories, hideDisabledActors, zoom);
            if (hitObj != null)
            {
                return ClickResult.InspectObject(hitObj);
            }

            // Click on empty space: deselect object, show cell info
            return ClickResult.DeselectAndShowCell(selectedCell);
        }

        return ClickResult.None;
    }

    /// <summary>
    ///     Computes hover state for the world overview mode. Returns the hovered object
    ///     (if any) and a status bar text string.
    /// </summary>
    internal static HoverResult ProcessOverviewHover(
        Vector2 worldPos,
        WorldViewData data,
        List<CellRecord> activeCells,
        List<PlacedReference> filteredMarkers,
        IReadOnlyDictionary<(int x, int y), CellRecord>? cellGridLookup,
        WorldSpatialIndex? spatialIndex,
        HashSet<PlacedObjectCategory> hiddenCategories,
        bool hideDisabledActors, float zoom, Vector2 panOffset)
    {
        // Check map markers first
        var marker = HitTestMapMarker(
            worldPos, filteredMarkers, hiddenCategories, zoom,
            GameProfiles.For(data.Game), spatialIndex, data.MorrowindLocations, panOffset);
        if (marker != null)
        {
            var markerName = marker.MarkerName ?? "Unknown";
            // Resolve the type label per game (the raw TNAM value means different things per game), not
            // via the FO3/FNV MapMarkerType enum name.
            var entry = MapMarkerCatalog.Resolve(data.Game, (int?)marker.MarkerType);
            var markerType = entry.DisplayName;
            return new HoverResult($"Marker: {markerName} ({markerType})", marker, true);
        }

        // Check placed objects
        var hitObj = HitTestPlacedObjectInOverview(worldPos, data, activeCells, cellGridLookup,
            hiddenCategories, hideDisabledActors, zoom, spatialIndex);
        if (hitObj != null)
        {
            var name = PlacedObjectCategoryResolver.GetReferenceAwareName(hitObj, data.Resolver);
            return new HoverResult(
                $"{hitObj.RecordType}: {name} at ({hitObj.X:F0}, {hitObj.Y:F0}, {hitObj.Z:F0})",
                hitObj, true);
        }

        // Show cell info
        var cellWorldSize = data.CellWorldSize;
        var cellX = (int)Math.Floor(worldPos.X / cellWorldSize);
        var cellY = (int)Math.Floor(-worldPos.Y / cellWorldSize);
        if (cellGridLookup?.TryGetValue((cellX, cellY), out var cell) == true)
        {
            var cellName = cell.FullName ?? cell.EditorId ?? $"0x{cell.FormId:X8}";
            return new HoverResult(
                $"Cell [{cellX}, {cellY}] {cellName} \u2014 {cell.PlacedObjects.Count} objects",
                null, true);
        }

        return new HoverResult($"Cell [{cellX}, {cellY}]", null, false);
    }

    /// <summary>Result of a hover hit-test: status text, the object under the cursor (if any), and whether it is clickable.</summary>
    internal readonly struct HoverResult(string statusText, PlacedReference? hoveredObject, bool isInteractive)
    {
        internal string StatusText { get; } = statusText;
        internal PlacedReference? HoveredObject { get; } = hoveredObject;
        internal bool IsInteractive { get; } = isInteractive;
    }

    /// <summary>Result of a click hit-test: the action the caller should take plus the object or cell it targets.</summary>
    internal readonly struct ClickResult
    {
        /// <summary>What the world map should do in response to a click.</summary>
        internal enum ClickAction
        {
            Nothing,
            ShowObject,
            ShowCell,
            DeselectAndShowCell
        }

        internal ClickAction Action { get; init; }
        internal PlacedReference? Object { get; init; }
        internal CellRecord? Cell { get; init; }

        internal static ClickResult None => new() { Action = ClickAction.Nothing };

        internal static ClickResult InspectObject(PlacedReference obj) =>
            new() { Action = ClickAction.ShowObject, Object = obj };

        internal static ClickResult InspectCell(CellRecord cell) =>
            new() { Action = ClickAction.ShowCell, Cell = cell };

        internal static ClickResult DeselectAndShowCell(CellRecord cell) =>
            new() { Action = ClickAction.DeselectAndShowCell, Cell = cell };
    }
}
