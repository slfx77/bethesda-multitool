// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;

namespace BethesdaMultitool.CLI.Rendering.World;

/// <summary>One bounded capture's CELL water, using the same catalogue and spatial admission as the viewer.</summary>
internal sealed class WorldWaterCaptureContext
{
    internal BethesdaGame Game { get; }
    internal WorldspaceRecord World { get; }
    internal WorldWaterCatalog Catalog { get; }
    internal IReadOnlyDictionary<uint, WaterRecord> Waters { get; }
    internal WorldSpatialIndex Index { get; }
    internal Dictionary<(int X, int Y), CellRecord> Cells { get; }

    /// <summary>Filters the texture halo before admission; the renderer's gathering margin cannot add outside water.</summary>
    internal WorldWaterCaptureContext(BethesdaGame game, WorldspaceRecord world,
        IReadOnlyList<WorldspaceRecord> worlds, IReadOnlyDictionary<uint, WaterRecord> waters,
        IReadOnlyDictionary<(int X, int Y), CellRecord> cells, int x, int y, int count, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Game = game;
        World = world;
        Waters = waters;
        Catalog = WorldWaterCatalog.Create(worlds, game);
        Cells = [];
        foreach (var (key, cell) in cells)
        {
            token.ThrowIfCancellationRequested();
            if (key.X >= x && key.Y >= y && (long)key.X < (long)x + count && (long)key.Y < (long)y + count)
            {
                Cells.Add(key, cell);
            }
        }
        var admitted = Cells.Values.ToList();
        var data = new WorldViewData
        {
            Game = game, Worldspaces = worlds.ToList(), WaterCatalog = Catalog, WatersByFormId = waters,
            InteriorCells = [], BoundsIndex = [], CategoryIndex = [], Resolver = FormIdResolver.Empty,
            MapMarkers = [], MarkersByWorldspace = [], AllCells = admitted, CellByFormId = [],
            PlacedRefs = PlacedRefIndex.Empty, UnlinkedExteriorCells = [], UnlinkedMapMarkers = []
        };
        var defaults = Catalog.Get(world.FormId);
        Index = WorldSpatialIndex.BuildFor3D(data, admitted, defaults.Height, defaults.RequiresCellHasWater);
        token.ThrowIfCancellationRequested();
    }

    /// <summary>Includes kept water even when its LAND is wholly hidden; dry and halo cells contribute no bounds.</summary>
    internal void IncludeBounds(ref Vector3 minimum, ref Vector3 maximum, WorldCaptureBounds? framing = null)
    {
        foreach (var water in Index.WaterCells)
        {
            if (!float.IsFinite(water.Height) || !float.IsFinite(water.OriginXY.X) ||
                !float.IsFinite(water.OriginXY.Y) || !float.IsFinite(water.FootprintSize) || water.FootprintSize <= 0)
            {
                throw new InvalidDataException("Admitted CELL water has non-finite capture bounds.");
            }
            minimum = Vector3.Min(minimum, new(water.OriginXY, water.Height));
            maximum = Vector3.Max(maximum, new(water.OriginXY + new Vector2(water.FootprintSize), water.Height));
            // A rotated rectangle has extrema at either diagonal: both world-bound corners alone are insufficient.
            for (var corner = 0; corner < 4; corner++)
            {
                framing?.Include(new Vector3(water.OriginXY.X + ((corner & 1) == 0 ? 0 : water.FootprintSize),
                    water.OriginXY.Y + ((corner & 2) == 0 ? 0 : water.FootprintSize), water.Height));
            }
        }
    }

    /// <summary>Uses the real shading eye while gathering only the already bounded water index.</summary>
    internal VisibilityCylinder CreateCylinder(Vector3 eye)
    {
        var radius = 4096f;
        foreach (var water in Index.WaterCells)
        {
            radius = MathF.Max(radius, MathF.Max(MathF.Abs(eye.X - water.OriginXY.X), MathF.Abs(eye.Y - water.OriginXY.Y)) + water.FootprintSize);
        }
        if (!float.IsFinite(radius)) { throw new InvalidDataException("CELL water capture radius is not finite."); }
        return new(eye, radius);
    }

    /// <summary>Resolves the same camera CELL override, world inheritance and engine default as the native viewer.</summary>
    internal ResolvedWaterAppearanceSelection Select(Vector3 eye)
    {
        Cells.TryGetValue(((int)MathF.Floor(eye.X / 4096f), (int)MathF.Floor(eye.Y / 4096f)), out var cell);
        return WaterAppearanceSelectionResolver.Resolve(cell, World, Waters, Game, false, Catalog);
    }
}
