#if WINDOWS_GUI
using System.Diagnostics;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     Gives each Fallout 4 object texture the level the game would give it at the viewer's distance
///     (<see cref="Fallout4TextureDegradePolicy" />). Like the game, it works in rounds over the shapes of the placed
///     objects, and a texture several shapes share takes the level of its nearest user. A pass that must show full
///     detail (the map overlay, an export) asks for level 0 everywhere and is settled only once those textures are back.
/// </summary>
internal sealed class ReferenceTextureLevels12(GpuTextureCache12 textures)
{
    // A live frame checks this many placements. A dense Boston set then takes a fraction of a second, well inside
    // the time between two rounds.
    private const int PlacementsPerFrame = 2_048;

    private readonly List<GpuTextureCache12.Entry> _visited = [];
    private Round? _active;
    private Round? _completed;
    private int _cursor;
    private int _roundNumber;
    private long _roundStarted;
    private Vector3 _previousViewer;
    private long _previousFrame;

    /// <summary>One round's inputs; equal inputs need no second round.</summary>
    private readonly record struct Round(ulong Publication, Vector3 Viewer, bool FullDetail);

    /// <summary>Whether the published objects have had a round at this viewpoint and every texture has its level.</summary>
    internal bool IsSettled { get; private set; } = true;

    /// <summary>Picks the first level of a mesh whose textures are still loading, so a distant one never loads whole.</summary>
    internal void StageLoading(CachedNifMesh12 mesh, in Matrix4x4 world, Vector3 viewer, bool fullDetail)
    {
        var scale = Scale(world);
        foreach (var shape in mesh.Submeshes)
        {
            var level = fullDetail ? 0 : Level(shape, world, scale, viewer);
            foreach (var entry in shape.StreamedTextures)
            {
                textures.StageLevel(entry, level);
            }
        }
    }

    /// <summary>Advances the current round, or starts one when the objects, the viewpoint or the detail changed.</summary>
    internal void Advance(ReferenceBatchSet published, ulong publication, Vector3 viewer, bool fullDetail)
    {
        var now = Stopwatch.GetTimestamp();
        var speed = _previousFrame == 0
            ? 0.0
            : Vector3.Distance(viewer, _previousViewer) /
              Math.Max(Stopwatch.GetElapsedTime(_previousFrame, now).TotalSeconds, 0.001);
        _previousViewer = viewer;
        _previousFrame = now;

        // A new publication retires the placements the cursor was walking.
        if (_active is { } running && (running.Publication != publication || running.FullDetail != fullDetail))
        {
            _active = null;
        }

        var wanted = new Round(publication, viewer, fullDetail);
        if (_active is null && _completed != wanted &&
            (fullDetail || _roundStarted == 0 ||
             Stopwatch.GetElapsedTime(_roundStarted, now).TotalSeconds >= Fallout4TextureDegradePolicy.RoundSeconds))
        {
            _active = wanted;
            _roundStarted = now;
            _roundNumber++;
            _cursor = 0;
            _visited.Clear();
        }

        if (_active is { } round)
        {
            Walk(published.TexturePlacements, round);
            if (_cursor >= published.TexturePlacements.Count) // an eviction may have emptied the list meanwhile
            {
                Complete(round, allowUpgrades: fullDetail || speed < Fallout4TextureDegradePolicy.UpgradeDisabledMinSpeed);
            }
        }

        IsSettled = _completed == wanted && textures.PendingLevelChangeCount == 0;
    }

    private void Walk(List<ReferenceTexturePlacement> placements, Round round)
    {
        var end = round.FullDetail ? placements.Count : Math.Min(placements.Count, _cursor + PlacementsPerFrame);
        for (; _cursor < end; _cursor++)
        {
            var (mesh, world) = placements[_cursor];
            var scale = Scale(world);
            foreach (var shape in mesh.Submeshes)
            {
                var level = round.FullDetail ? 0 : Level(shape, world, scale, round.Viewer);
                if (!shape.LowerRoundLevel(_roundNumber, level))
                {
                    continue; // A nearer placement of this shape was already counted.
                }

                foreach (var entry in shape.StreamedTextures)
                {
                    if (entry.VisitInRound(_roundNumber, level))
                    {
                        _visited.Add(entry);
                    }
                }
            }
        }
    }

    private void Complete(Round round, bool allowUpgrades)
    {
        var refused = false;
        foreach (var entry in _visited)
        {
            refused |= !textures.RequestLevel(entry, entry.RoundLevel, allowUpgrades);
        }

        _visited.Clear();
        _active = null;
        // Detail refused while moving fast is still owed, so the same viewpoint gets another round.
        _completed = refused ? null : round;
    }

    private static float Scale(in Matrix4x4 world) => new Vector3(world.M11, world.M12, world.M13).Length();

    private static int Level(CachedSubmesh12 shape, in Matrix4x4 world, float scale, Vector3 viewer) =>
        Fallout4TextureDegradePolicy.DesiredLevel(
            Vector3.Transform(shape.LocalBoundsCenter, world), shape.LocalBoundsRadius * scale, viewer);
}

/// <summary>One placed mesh whose textures follow the viewer's distance.</summary>
/// <param name="Mesh">Mesh borrowed by the batch set that holds this placement.</param>
/// <param name="World">The placement's absolute world transform.</param>
internal readonly record struct ReferenceTexturePlacement(CachedNifMesh12 Mesh, Matrix4x4 World);
#endif
