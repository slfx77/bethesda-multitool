using System.Diagnostics;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Walk;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     Finds the surface of each decal that has no box of its own. The game sends a ray from the reference along its Y, up
///     to 1000 units far, and puts the decal where it meets something. Here the objects of the cells around it and the
///     ground are tested against their collision, a few decals in each frame.
/// </summary>
/// <param name="resolve">Gives the collision of a model, and asks for it to be read when it is not there yet.</param>
internal sealed class PlacedDecalSurfaces12(Func<string, PlacedObjectCategory, CollisionMeshResolution> resolve)
{
    private const float ReachInUnits = 1000f;

    // Object bounds are drawn a little too tight around some models.
    private const float BoundsMargin = 1.1f;

    private const int MostAtOnce = 64;
    private static readonly TimeSpan TimePerFrame = TimeSpan.FromMilliseconds(1.5);

    private readonly Dictionary<PlacedDecal, Vector3?> _found = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<PlacedDecal, PlacedDecalSearch12> _searches = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<CellRecord, PlacedDecalObstacle12[]> _obstacles = new(ReferenceEqualityComparer.Instance);
    private readonly List<PlacedDecal> _finished = [];
    private long _frameStarted;

    /// <summary>How many decals still look for their surface.</summary>
    internal int Searching => _searches.Count;

    /// <summary>How many decals have no surface in front of them.</summary>
    internal int WithoutSurface { get; private set; }

    /// <summary>Forgets everything of the last world.</summary>
    internal void Clear()
    {
        _found.Clear();
        WithoutSurface = 0;
        _searches.Clear();
        _obstacles.Clear();
    }

    /// <summary>Goes on with the searches under way. Call it once in a frame, before <see cref="TryGet" />.</summary>
    internal void BeginFrame()
    {
        _frameStarted = Stopwatch.GetTimestamp();
        foreach (var (decal, search) in _searches)
        {
            if (OutOfTime)
            {
                break;
            }

            if (search.Advance(resolve))
            {
                Keep(decal, search.Found);
                _finished.Add(decal);
            }
        }

        foreach (var decal in _finished)
        {
            _searches.Remove(decal);
        }

        _finished.Clear();
        if (_searches.Count == 0)
        {
            // The objects of a cell are only needed while a decal near it searches.
            _obstacles.Clear();
        }
    }

    /// <summary>Gives a decal's surface point, or starts looking for it.</summary>
    /// <param name="decal">A decal that needs a surface.</param>
    /// <param name="cell">The cell that places it.</param>
    /// <param name="cells">The cells of an exterior, by their place, or null.</param>
    /// <param name="cache">The world.</param>
    /// <param name="surface">The point; null when nothing lies in front of it, and the game then leaves the decal out.</param>
    /// <returns>Whether the answer is known.</returns>
    internal bool TryGet(
        PlacedDecal decal,
        CellRecord cell,
        Dictionary<(int gx, int gy), CellRecord>? cells,
        WorldRenderCache cache,
        out Vector3? surface)
    {
        if (_found.TryGetValue(decal, out surface))
        {
            return true;
        }

        if (_searches.Count >= MostAtOnce || OutOfTime || _searches.ContainsKey(decal))
        {
            return false;
        }

        var search = Start(decal, cell, cells, cache);
        if (!search.Advance(resolve))
        {
            _searches.Add(decal, search);
            return false;
        }

        surface = search.Found;
        Keep(decal, surface);
        return true;
    }

    private void Keep(PlacedDecal decal, Vector3? surface)
    {
        _found[decal] = surface;
        if (surface is null)
        {
            WithoutSurface++;
        }
    }

    private bool OutOfTime => Stopwatch.GetElapsedTime(_frameStarted) > TimePerFrame;

    private PlacedDecalSearch12 Start(
        PlacedDecal decal, CellRecord cell, Dictionary<(int gx, int gy), CellRecord>? cells, WorldRenderCache cache)
    {
        var reach = ReachInUnits * GameProfiles.CellWorldSizeOrDefault(cache.Game) / WorldGridConstants.CellSize;
        var search = new PlacedDecalSearch12(decal.Center, decal.Direction, reach);
        if (cells is null || cell.GridX is not { } gridX || cell.GridY is not { } gridY)
        {
            search.AddObstacles(Obstacles(cell, cache));
            return search;
        }

        for (var x = gridX - 1; x <= gridX + 1; x++)
        {
            for (var y = gridY - 1; y <= gridY + 1; y++)
            {
                if (!cells.TryGetValue((x, y), out var near))
                {
                    continue;
                }

                search.AddObstacles(Obstacles(near, cache));
                if (TerrainRaycaster.RaycastNearest(near, decal.Center, decal.Direction, out var ground, cache, reach))
                {
                    search.AddGround(ground);
                }
            }
        }

        return search;
    }

    private PlacedDecalObstacle12[] Obstacles(CellRecord cell, WorldRenderCache cache)
    {
        if (_obstacles.TryGetValue(cell, out var known))
        {
            return known;
        }

        var built = new List<PlacedDecalObstacle12>(cell.PlacedObjects.Count);
        foreach (var (placement, group) in PackInCatalog.Pieces(cell, cache.PackIns, cache.XespDisabledRefs))
        {
            if (placement.RecordType is "ACHR" or "ACRE")
            {
                continue;
            }

            var category = cache.CategoryIndex?.GetValueOrDefault(placement.BaseFormId) ?? PlacedObjectCategory.Unknown;
            if (RenderableReference.TryBuild(placement, category, null,
                    cache.XespDisabledRefs?.Contains(placement.FormId) == true, cache.Game)?.In(group) is
                { IsInitiallyDisabled: false, IsMarker: false, IsImposter: false } reference)
            {
                built.Add(new PlacedDecalObstacle12(reference.ModelPath, category, reference.WorldMatrix,
                    reference.BoundsCenter, reference.BoundsRadius * BoundsMargin));
            }
        }

        return _obstacles[cell] = [.. built];
    }
}
