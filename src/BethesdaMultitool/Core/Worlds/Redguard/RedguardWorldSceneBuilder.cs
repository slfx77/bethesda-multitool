using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Modeling.Scene.Redguard;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Redguard;

/// <summary>Which rule chose a document's start (<see cref="RedguardWorldSceneBuilder.Start" />).</summary>
internal enum RedguardWorldStartKind
{
    /// <summary>WORLD.INI's <c>start_marker</c> slot of MPMK, on the <c>start_world</c>'s documents.</summary>
    RegistryStart,

    /// <summary>The lowest used MPMK slot.</summary>
    Marker,

    /// <summary>The first MPOB world-entry marker (type 6) naming the document's world.</summary>
    WorldEntry,

    /// <summary>The first MPOB entry or exit (<c>ENT*</c>, <c>EXT*</c>).</summary>
    Entrance,

    /// <summary>The center of what the map places, or of its terrain.</summary>
    Center
}

/// <summary>Where a document's scene opens: the rule, the source row's ordinal, the map point and the height.</summary>
/// <param name="Kind">The rule that chose it.</param>
/// <param name="Ordinal">The MPMK slot or MPOB row, or -1 for the center.</param>
/// <param name="Position">The map point.</param>
/// <param name="Height">The row's height in world units, positive up (feet, before the terrain lifts them).</param>
internal readonly record struct RedguardWorldStart(RedguardWorldStartKind Kind, int Ordinal, MapPoint Position,
    double Height)
{
    /// <summary>A short description for the Inspection panel.</summary>
    public string Describe()
    {
        return Kind switch
        {
            RedguardWorldStartKind.RegistryStart => string.Create(CultureInfo.InvariantCulture,
                $"MPMK slot {Ordinal} (WORLD.INI start_marker)"),
            RedguardWorldStartKind.Marker => string.Create(CultureInfo.InvariantCulture,
                $"MPMK slot {Ordinal} (the first used marker)"),
            RedguardWorldStartKind.WorldEntry => string.Create(CultureInfo.InvariantCulture,
                $"MPOB row {Ordinal} (the first world entry of this world)"),
            RedguardWorldStartKind.Entrance => string.Create(CultureInfo.InvariantCulture,
                $"MPOB row {Ordinal} (the first entry or exit)"),
            _ => "the center of the map"
        };
    }
}

/// <summary>A Redguard world document's scene, the level it was built from and where it opens.</summary>
/// <param name="Document">The scene document.</param>
/// <param name="Level">The loaded level.</param>
/// <param name="Start">The start the pose was taken from.</param>
internal sealed record RedguardWorldSceneResult(WorldSceneDocument Document, RedguardWorldLevel Level,
    RedguardWorldStart Start);

/// <summary>
///     Builds the scene document of one Redguard world document: its frame (shared with its map), one instance of the map's
///     composed geometry, the start pose and, over a terrain, the walk collision. The geometry is the <c>ModelDocument</c>
///     the Redguard scene reader composes (<c>bmt.redguard.rgm</c>, owner ruling D2: statics, objects, flats and terrain),
///     which the content provider loads by the instance's model key, the document's identity, when a view first needs it:
///     the terrain is shaded under the document's WORLD.INI world as RG.EXE shades the scape and the flats are full-bright
///     (B6, <see cref="RedguardWorldTerrainLight" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>Frame.</b> <see cref="RedguardWorldFrame" />: the scene reader's document frame (native units under
///         Q = diag(1, -1, -1), +Y up), so the one instance is placed with the identity transform. Units: the reader's own,
///         <c>RedguardSceneUnits.Units</c> (1/20,480 m per native unit, Assumed, RE-3).
///     </para>
///     <para>
///         <b>Start.</b> In order: WORLD.INI's <c>start_marker</c> slot of MPMK on the <c>start_world</c>'s documents (the
///         game's own start; MPMK is the table <c>start_marker</c> indexes); else the lowest used MPMK slot; else the first
///         MPOB world-entry marker naming the document's world; else the first entry or exit; else the center of what the
///         map places (of its terrain when it places nothing), at its lowest position. Only the first rule is the game's;
///         the others pick a place the map itself marks, a presentation choice. The eye stands an eye height above the
///         start's own height, or above the terrain's ground there when the ground is higher (measured: all 49 used ISLAND
///         markers and all 7 NECRISLE ones stand above RG.EXE's ground, ISLAND's lowest by 6 units and its median by 22, so
///         a marker's own height is kept and the ground only guards a buried one). MPMK and
///         world entries store no heading the scene can trust, so the camera faces the map's top (native +z), a
///         presentation default.
///     </para>
///     <para>
///         <b>Walk.</b> Over a terrain, <see cref="RedguardTerrainCollision" /> (RG.EXE's ground, RG-F2); without one, no
///         document collision, so the shared presenter walks on the shown geometry. No walk metric of RG.EXE has been read,
///         so <c>MotionOptions</c> stays null and the shared defaults apply at the document's unit scale (the World tab's
///         112-unit, 1.6 m eye: about 32,772 native units, 128 world units); the start pose uses the same eye height
///         (<see cref="WorldSceneCameraPlan.CreateMotionOptions" />).
///     </para>
///     <para>
///         <b>Bounds.</b> Every position the map places something at and the terrain's extent, widened on every side by the
///         largest MPSZ mesh size (positions are origins, not extents): approximate, for framing and the far plane only.
///     </para>
///     <para>
///         Not placed in the document: MPSL lights and MPMK markers stay native rows of the model (the reader keeps them
///         until Shared's SceneLight and SceneMarker), and the map's 2D markers have no 3D element of their own.
///     </para>
/// </remarks>
internal static class RedguardWorldSceneBuilder
{
    /// <summary>Builds the scene of a loaded level.</summary>
    /// <param name="level">The level.</param>
    /// <param name="content">The provider that resolves the instance's model key.</param>
    /// <returns>The scene and its start.</returns>
    public static RedguardWorldSceneResult Build(RedguardWorldLevel level, IWorldSceneContentProvider content)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(content);
        var coordinates = RedguardWorldFrame.Coordinates(level.Document.Stem);
        var bounds = Bounds(level);
        var up = RedguardWorldFrame.WorldUp;
        var eyeHeight = WorldSceneCameraPlan.CreateMotionOptions(
            new WorldSceneDocument(coordinates, up, RedguardSceneUnits.Units, bounds), up).EyeHeight;
        var collision = level.Terrain is { } terrain ? new RedguardTerrainCollision(terrain) : null;
        var start = Start(level);
        var geometry = new WorldSceneInstance(RedguardWorldLegend.GeometryElement, level.Document.ModelKey,
            Matrix4x4.Identity);
        var document = new WorldSceneDocument(coordinates, up, RedguardSceneUnits.Units, bounds)
        {
            Instances = [geometry],
            StartPose = StartPose(start, collision, eyeHeight),
            Collision = collision,
            Content = content
        };
        return new RedguardWorldSceneResult(document, level, start);
    }

    /// <summary>Where a level's scene opens (see the type remarks).</summary>
    /// <param name="level">The level.</param>
    /// <returns>The start.</returns>
    public static RedguardWorldStart Start(RedguardWorldLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        var map = level.Rgm;
        if (level.StartMarker is { } slot && slot >= 0 && slot < map.Markers.Count && map.Markers[slot].IsUsed)
        {
            return FromMarker(RedguardWorldStartKind.RegistryStart, map.Markers[slot]);
        }

        foreach (var marker in map.Markers)
        {
            if (marker.IsUsed)
            {
                return FromMarker(RedguardWorldStartKind.Marker, marker);
            }
        }

        if (level.World is { } world)
        {
            foreach (var row in map.Placements)
            {
                if (row.Type == 6 && row.WorldIndex == world.Index)
                {
                    return FromObject(RedguardWorldStartKind.WorldEntry, row);
                }
            }
        }

        foreach (var row in map.Placements)
        {
            if (row.IsEntryOrExit)
            {
                return FromObject(RedguardWorldStartKind.Entrance, row);
            }
        }

        var center = (level.Map.Content ?? RedguardWorldFrame.TerrainBounds).Center;
        var lowest = RedguardWorldExtent.Positions(map).Select(static position => position.Height)
            .DefaultIfEmpty(0d).Min();
        return new RedguardWorldStart(RedguardWorldStartKind.Center, -1, center, lowest);
    }

    /// <summary>The start pose: an eye height above the start, or above the terrain there when it is higher.</summary>
    /// <param name="start">The start.</param>
    /// <param name="collision">The terrain collision, or null.</param>
    /// <param name="eyeHeight">The eye height in document units.</param>
    /// <returns>The pose, facing the map's top.</returns>
    public static CameraPose StartPose(RedguardWorldStart start, RedguardTerrainCollision? collision, float eyeHeight)
    {
        var feet = start.Height;
        if (collision is not null &&
            RedguardTerrainCollision.WorldGround(collision.Terrain, start.Position.X,
                RedguardWorldFrame.Extent - start.Position.Y) is { } ground && ground > feet)
        {
            feet = ground;
        }

        var position = RedguardWorldFrame.ToDocument(start.Position, feet) + RedguardWorldFrame.WorldUp * eyeHeight;
        return new CameraPose(position, RedguardWorldFrame.MapUp, RedguardWorldFrame.WorldUp);
    }

    /// <summary>The scene's bounds (see the type remarks), in document units.</summary>
    /// <param name="level">The level.</param>
    /// <returns>The bounds.</returns>
    public static Bounds3 Bounds(RedguardWorldLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        var minimum = new Vector3(float.PositiveInfinity);
        var maximum = new Vector3(float.NegativeInfinity);
        foreach (var position in RedguardWorldExtent.Positions(level.Rgm))
        {
            var point = RedguardWorldFrame.ToDocument(position.Point, position.Height);
            minimum = Vector3.Min(minimum, point);
            maximum = Vector3.Max(maximum, point);
        }

        if (level.Terrain is { } terrain)
        {
            int lowest = int.MaxValue, highest = int.MinValue;
            for (var z = 0; z < RedguardWldFile.MapSize; z++)
            {
                for (var x = 0; x < RedguardWldFile.MapSize; x++)
                {
                    var height = RedguardWldFile.HeightTable[terrain.HeightIndexAt(x, z)];
                    lowest = Math.Min(lowest, height);
                    highest = Math.Max(highest, height);
                }
            }

            var edge = RedguardWldFile.MapSize - 1;
            var near = RedguardWorldFrame.ToDocument(new MapPoint(0, 0), lowest);
            var far = RedguardWorldFrame.ToDocument(
                new MapPoint(edge * RedguardWorldFrame.CellSize, edge * RedguardWorldFrame.CellSize), highest);
            minimum = Vector3.Min(minimum, Vector3.Min(near, far));
            maximum = Vector3.Max(maximum, Vector3.Max(near, far));
        }

        if (!float.IsFinite(minimum.X))
        {
            minimum = Vector3.Zero;
            maximum = Vector3.Zero;
        }

        var margin = new Vector3((float)(RedguardWorldExtent.MeshMargin(level.Rgm) *
                                         RedguardWorldFrame.NativeUnitsPerWorldUnit));
        return new Bounds3(minimum - margin, maximum + margin);
    }

    private static RedguardWorldStart FromMarker(RedguardWorldStartKind kind, RedguardRgmMarker marker)
    {
        return new RedguardWorldStart(kind, marker.Index, RedguardWorldFrame.FromWorld(marker.Position),
            -marker.Position.Y);
    }

    private static RedguardWorldStart FromObject(RedguardWorldStartKind kind, RedguardRgmPlacement row)
    {
        return new RedguardWorldStart(kind, row.Index, RedguardWorldFrame.FromObject(row.Position),
            RedguardWorldFrame.ObjectHeight(row.Position));
    }
}
