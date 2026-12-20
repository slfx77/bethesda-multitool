using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Export.Map;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.WorldData;

/// <summary>The squares on the TES3 world map, indexed by the app's one place marker per name.</summary>
internal sealed class MorrowindLocationSquares(IReadOnlyList<CellRecord> exteriorCells, float cellSize)
{
    internal const uint ColorArgb = 0xFFCAA560;

    private readonly Dictionary<string, Vector2[]> _centers = Tes3LocationMarkers.NamedCells(exteriorCells)
        .ToDictionary(place => place.Name, place => place.Cells.Select(cell =>
            new Vector2((cell.X + 0.5f) * cellSize, -(cell.Y + 0.5f) * cellSize)).ToArray(),
            StringComparer.OrdinalIgnoreCase);

    internal IReadOnlyList<Vector2> Centers(PlacedReference place) =>
        place.MarkerName is { } name && _centers.TryGetValue(name, out var centers) ? centers : [];

    internal float SidePixels(float zoom) => MathF.Max(5f, MathF.Round(cellSize * zoom * (5f / 9f)));
    internal float StrokePixels(float zoom) => MathF.Max(1f, MathF.Round(cellSize * zoom / 9f));

    internal MapMarkerScreenBounds Bounds(Vector2 center, float zoom, Vector2 panOffset)
    {
        var side = SidePixels(zoom);
        var topLeft = center * zoom + panOffset - new Vector2(side / 2f);
        return new MapMarkerScreenBounds(MathF.Round(topLeft.X), MathF.Round(topLeft.Y), side, side);
    }

    internal static MapMarkerScreenBounds? Clip(MapMarkerScreenBounds square, float width, float height)
    {
        var x = MathF.Max(square.X, 0f);
        var y = MathF.Max(square.Y, 0f);
        var right = MathF.Min(square.X + square.Width, width);
        var bottom = MathF.Min(square.Y + square.Height, height);
        return x < right && y < bottom ? new MapMarkerScreenBounds(x, y, right - x, bottom - y) : null;
    }

    internal Vector2? LabelCenter(PlacedReference place, float zoom, Vector2 panOffset, float width, float height,
        WorldMapExportWorldBounds? exportBounds = null)
    {
        var label = new Vector2(place.X, -place.Y);
        var nearest = float.PositiveInfinity;
        Vector2? result = null;
        foreach (var center in Centers(place))
        {
            var distance = Vector2.DistanceSquared(center, label);
            if (distance >= nearest) continue;
            var visible = exportBounds is { } bounds
                ? ContainsCenter(bounds, center)
                : Clip(Bounds(center, zoom, panOffset), width, height) is not null;
            if (!visible) continue;

            nearest = distance;
            result = center;
        }
        return result;
    }

    internal List<MapMarkerInput> ExportInputs(IReadOnlyList<PlacedReference> places, float zoom,
        Vector2 panOffset, float width, float height, WorldMapExportWorldBounds tileBounds,
        WorldMapExportWorldBounds exportBounds)
    {
        var inputs = new List<MapMarkerInput>();
        foreach (var place in places)
        {
            // Choose the label once across the requested crop. Only its cell's tile owns the label,
            // even when a square extends into another tile at low resolution.
            var labelCenter = LabelCenter(place, zoom, panOffset, width, height, exportBounds);
            foreach (var center in Centers(place))
            {
                if (Clip(Bounds(center, zoom, panOffset), width, height) is not null)
                    inputs.Add(new MapMarkerInput(center.X, -center.Y, place.MarkerType,
                        center == labelCenter && ContainsCenter(tileBounds, center) ? place.MarkerName : null));
            }
        }
        return inputs;
    }

    private static bool ContainsCenter(WorldMapExportWorldBounds bounds, Vector2 center) =>
        center.X >= bounds.MinX && center.X < bounds.MaxX && -center.Y >= bounds.MinY && -center.Y < bounds.MaxY;

    internal PlacedReference? HitTest(IReadOnlyList<PlacedReference> places, Vector2 screenPoint, float zoom,
        Vector2 panOffset)
    {
        var nearest = float.PositiveInfinity;
        PlacedReference? result = null;
        foreach (var place in places)
        foreach (var center in Centers(place))
        {
            var square = Bounds(center, zoom, panOffset);
            if (screenPoint.X < square.X || screenPoint.X >= square.X + square.Width ||
                screenPoint.Y < square.Y || screenPoint.Y >= square.Y + square.Height) continue;

            var distance = Vector2.DistanceSquared(screenPoint, center * zoom + panOffset);
            if (distance >= nearest) continue;
            nearest = distance;
            result = place;
        }
        return result;
    }
}
