using BethesdaMultitool.Core.Formats.VanBuren;
using BethesdaMultitool.Core.Rendering.Level2D;
using BethesdaMultitool.Core.Rendering.TopDown;
using Slfx77.Multitool.Core.Inspection;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.Worlds.VanBuren;

/// <summary>The streamed pictures of one map.</summary>
/// <param name="Lifted">The top view with the roofs off.</param>
/// <param name="Roofs">The top view with the roofs on.</param>
/// <param name="Height">The heights of <paramref name="Lifted" />.</param>
internal sealed record VanBurenWorldMapTiles(
    TopDownTileSource Lifted,
    TopDownTileSource Roofs,
    TopDownTileSource Height)
{
    /// <summary>All of them.</summary>
    public IReadOnlyList<TopDownTileSource> All => [Lifted, Roofs, Height];
}

/// <summary>A level's map.</summary>
/// <param name="Document">The map.</param>
/// <param name="Level">The level it shows.</param>
internal sealed record VanBurenWorldMapResult(MapDocument Document, VanBurenWorldLevel Level);

/// <summary>
///     Lays a level's pictures and placements out as a map: one of up to five pictures at a time (the top view with the
///     roofs off or on, the heights, the developers' area map, the walk grid), and a marker layer for each kind of
///     placement.
/// </summary>
internal static class VanBurenWorldMapBuilder
{
    /// <summary>The top view with the roofs off.</summary>
    public const string LiftedLayerId = "van-buren.top.lifted";

    /// <summary>The top view with the roofs on.</summary>
    public const string RoofsLayerId = "van-buren.top.roofs";

    /// <summary>The heights.</summary>
    public const string HeightLayerId = "van-buren.height";

    /// <summary>The area map.</summary>
    public const string AreaMapLayerId = "van-buren.area-map";

    /// <summary>The walk grid.</summary>
    public const string WalkGridLayerId = "van-buren.walk-grid";

    /// <summary>The group the five pictures take turns in.</summary>
    public const string PictureGroupId = "van-buren.picture";

    /// <summary>The inspection granularity.</summary>
    public const string MarkerGranularity = "van-buren.marker";

    /// <summary>Builds the map.</summary>
    /// <param name="level">The level.</param>
    /// <param name="sourceIdentity">The source the map's elements belong to.</param>
    /// <param name="generation">The source generation.</param>
    /// <param name="tiles">The streamed pictures, or null for a level without a scene.</param>
    /// <param name="cancellationToken">Cancels the build.</param>
    /// <returns>The map.</returns>
    public static VanBurenWorldMapResult Build(VanBurenWorldLevel level, object sourceIdentity, long generation,
        VanBurenWorldMapTiles? tiles, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(sourceIdentity);
        var layers = new List<MapLayer>(13);
        if (tiles is not null)
        {
            AddTiles(layers, LiftedLayerId, "Top view, roofs off", tiles.Lifted);
            AddTiles(layers, RoofsLayerId, "Top view, roofs on as the level loads", tiles.Roofs);
            AddTiles(layers, HeightLayerId, "Height, highest drawn surface with the roofs off (low to high)",
                tiles.Height);
        }

        if (level.GridBounds is { } bounds)
        {
            if (level.AreaMap is { } area)
            {
                AddPicture(layers, AreaMapLayerId, "Area map, as the developers drew it", area, bounds);
            }

            AddPicture(layers, WalkGridLayerId, "Walk grid (a color for each stored value, blocked cells dark)",
                WalkGrid(level.WalkGrid!), bounds);
        }

        cancellationToken.ThrowIfCancellationRequested();
        layers.AddRange(VanBurenWorldMarkers.Layers(level));
        var domain = new InspectionDomain(sourceIdentity, generation, level.EntryId, typeof(VanBurenWorldMapBuilder),
            MarkerGranularity, MaterializedMarkerTargets.Count(layers));
        return new VanBurenWorldMapResult(new MapDocument(domain, VanBurenWorldFrame.Coordinates(level.EntryId),
            Bounds(level, layers), layers, VanBurenWorldLegend.Legend), level);
    }

    /// <summary>The walk grid as a picture, its rows turned so that the first stored one lies at the bottom.</summary>
    /// <param name="grid">The grid.</param>
    /// <returns>The picture, a pixel a cell.</returns>
    public static DecodedImage WalkGrid(VanBurenWalkGrid grid)
    {
        ArgumentNullException.ThrowIfNull(grid);
        var pixels = new byte[grid.Width * grid.Height * 4];
        for (var row = 0; row < grid.Height; row++)
        {
            for (var column = 0; column < grid.Width; column++)
            {
                var (red, green, blue) = VanBurenMapLevel2DSource.ColourFor(grid.At(column, grid.Height - 1 - row));
                var at = (row * grid.Width + column) * 4;
                pixels[at] = red;
                pixels[at + 1] = green;
                pixels[at + 2] = blue;
                pixels[at + 3] = byte.MaxValue;
            }
        }

        return new DecodedImage(grid.Width, grid.Height, pixels);
    }

    private static void AddTiles(List<MapLayer> layers, string id, string label, TopDownTileSource tiles)
    {
        layers.Add(new MapLayer(id, label, [], [], visible: layers.Count == 0)
        {
            TileSource = tiles,
            ExclusiveGroupId = PictureGroupId
        });
    }

    private static void AddPicture(List<MapLayer> layers, string id, string label, DecodedImage picture,
        MapRectangle bounds)
    {
        layers.Add(new MapLayer(id, label, [new MapRaster(picture, bounds)], [], visible: layers.Count == 0)
        {
            ExclusiveGroupId = PictureGroupId
        });
    }

    private static MapRectangle Bounds(VanBurenWorldLevel level, List<MapLayer> layers)
    {
        double left = level.Bounds.X, top = level.Bounds.Y, right = level.Bounds.Right, bottom = level.Bounds.Bottom;
        foreach (var point in layers.SelectMany(static layer => layer.Markers)
                     .Select(static marker => marker.Position)
                     .Concat(layers.SelectMany(static layer => layer.Shapes).SelectMany(static shape => shape.Points)))
        {
            left = Math.Min(left, point.X);
            top = Math.Min(top, point.Y);
            right = Math.Max(right, point.X);
            bottom = Math.Max(bottom, point.Y);
        }

        return new MapRectangle(left, top, right - left, bottom - top);
    }
}
