using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Tes3;

namespace BethesdaMultitool.Core.WorldData;

/// <summary>The original Xbox pictures positioned in the 2D viewer's east-right, north-up plane.</summary>
internal sealed class MorrowindXboxBakedMap
{
    private const float CellSize = 8192f;
    // The 2002 and GOTY LAND coastline fits agree on these image coordinates. MAPH stores 9, but no origin.
    private static readonly Vector2 OverviewGridOrigin = new(257, 265);
    private readonly Dictionary<(int X, int Y), MorrowindXboxCellMap> _exteriors = [];
    private readonly Dictionary<string, MorrowindXboxCellMap> _interiors = new(StringComparer.OrdinalIgnoreCase);

    internal MorrowindXboxBakedMap(MorrowindXboxMapFile source)
    {
        World = source.World;
        foreach (var cell in source.Cells)
        {
            if (cell.IsInterior) _interiors.TryAdd(cell.Name, cell);
            else _exteriors.TryAdd((cell.First, cell.Second), cell);
        }
    }

    internal MorrowindXboxWorldMap World { get; }

    internal Matrix3x2? OverviewToMapPlane
    {
        get
        {
            if (World is not { Side: 512, Second: 9 }) return null;
            var scale = CellSize / World.Second;
            return Matrix3x2.CreateScale(scale) * Matrix3x2.CreateTranslation(-OverviewGridOrigin * scale);
        }
    }

    internal IReadOnlyList<BakedMapTile> GetCellTiles(CellRecord cell)
    {
        var scale = Matrix3x2.CreateScale(CellSize / MorrowindXboxMapFile.TileSide);
        if (!cell.IsInterior)
        {
            if (cell.GridX is not int x || cell.GridY is not int y || !_exteriors.TryGetValue((x, y), out var exterior))
                return [];

            var origin = new Vector2(x * CellSize, -(y + 1f) * CellSize);
            return [new BakedMapTile(exterior.Tiles[0], scale * Matrix3x2.CreateTranslation(origin))];
        }

        if (cell.EditorId is not { Length: > 0 } name || !_interiors.TryGetValue(name, out var interior)) return [];
        var marker = cell.PlacedObjects.FirstOrDefault(reference =>
            string.Equals(reference.BaseEditorId, "NorthMarker", StringComparison.OrdinalIgnoreCase));
        var angle = marker?.RotZ ?? 0f;
        if (!float.IsFinite(angle)) return [];

        var rotation = Matrix3x2.CreateRotation(angle);
        var north = Vector2.TransformNormal(new Vector2(0, -CellSize), rotation);
        var pixelAxes = scale * rotation;
        return interior.Tiles.Select(tile => new BakedMapTile(tile,
            pixelAxes * Matrix3x2.CreateTranslation(new Vector2(tile.X, -tile.Y) + north))).ToArray();
    }
}

/// <summary>A north-first image and its pixel-to-map-plane transform.</summary>
internal sealed record BakedMapTile(MorrowindXboxMapTile Picture, Matrix3x2 ToMapPlane);
