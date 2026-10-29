using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Modeling.Scene;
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
/// <param name="Parts">The drawable RGM rows and their shared model documents.</param>
internal sealed record RedguardWorldSceneResult(WorldSceneDocument Document, RedguardWorldLevel Level,
    RedguardWorldStart Start, RedguardWorldParts Parts);

/// <summary>
///     Builds the scene document of one Redguard world document: its frame (shared with its map), one instance per drawable
///     RGM row, the start pose, Cyrus's walk and the sky behind it. Each instance reuses the Redguard scene reader's exact
///     placement document and transform (statics, objects, flats and terrain); the content provider resolves its internal
///     part key while the unchanged external document key still resolves the whole-map composition:
///     the terrain is shaded under the document's WORLD.INI world as RG.EXE shades the scape and the flats are full-bright
///     (B6, <see cref="RedguardWorldTerrainLight" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>Frame.</b> <see cref="RedguardWorldFrame" />: the scene reader's document frame (native units under
///         Q = diag(1, -1, -1), +Y up), with the reader's original placement transforms. Units: the reader's own,
///         <c>RedguardSceneUnits.Units</c> (1/20,480 m per native unit, Assumed, RE-3).
///     </para>
///     <para>
///         <b>Start.</b> In order: WORLD.INI's <c>start_marker</c> slot of MPMK on the <c>start_world</c>'s documents (the
///         game's own start; MPMK is the table <c>start_marker</c> indexes); else the lowest used MPMK slot; else the first
///         MPOB world-entry marker naming the document's world; else the first entry or exit; else the center of what the
///         map places (of its terrain when it places nothing), at its lowest position. Only the first rule is the game's;
///         the others pick a place the map itself marks, a presentation choice. The eye stands the walk's eye height
///         (<see cref="RedguardWalkMotion.EyeHeight" />, 116.6875, RG.EXE's camera target) above the start's own height,
///         or above RG.EXE's terrain ground there when the ground is higher (measured: all 49 used ISLAND markers and all 7
///         NECRISLE ones stand above RG.EXE's ground, ISLAND's lowest by 6 units and its median by 22, so a marker's own
///         height is kept and the ground only guards a buried one). MPMK and world entries store no heading the scene can
///         trust, so the camera faces the map's top (native +z), a presentation default.
///     </para>
///     <para>
///         <b>Walk</b> (B6 and B13, 2026-10-10). Cyrus's body and RG.EXE's camera target (<see cref="RedguardWalkMotion" />:
///         the options and the walk body in native units at a unit scale of 256), and, on a map with a terrain, RG.EXE's
///         terrain as the document's ground collision (<see cref="RedguardTerrainCollision" /> over the scene reader's
///         <c>scene.terrain</c> set, <see cref="TerrainLayerSet" />), with no full collision on any map. The shared presenter
///         leaves the terrain out of its geometry collision and composes the two: the floor is the higher of RG.EXE's
///         terrain ground and a mesh floor within the 50-unit step, the terrain at any height; walls and ceilings are the
///         statics' and objects' alone (the flats are billboards, which it leaves out), walked with Cyrus's body. That is
///         RG.EXE's division: it collides Cyrus with the statics and objects and walks the terrain only as a floor, never a
///         wall. The terrain-only collision used before B6 let the walker through every house and wall; the geometry walk
///         of B6 stopped it at terrain steeper than about 64 degrees, which RG.EXE never does. A map without a terrain
///         (an interior) walks its geometry alone.
///     </para>
///     <para>
///         <b>Bounds.</b> Every position the map places something at and the terrain's extent, widened on every side by the
///         largest MPSZ mesh size (positions are origins, not extents): approximate, for framing and the far plane only.
///     </para>
///     <para>
///         <b>Sky.</b> The document's screen background is its WORLD.INI world's sky as RG.EXE paints it before every scene
///         (<see cref="RedguardSkyBackground" />): the band of the world's sky image, adaptively at the view's resolution,
///         or MainLoop's clear for a world without one; a map no world registers, or a world whose inputs are declined,
///         keeps the view's clear color (the Inspection panel says why, <see cref="RedguardWorldSky" />).
///     </para>
///     <para>
///         Not placed in the document: MPSL lights and MPMK markers stay native rows of the model (the reader keeps them
///         until Shared's SceneLight and SceneMarker), and the map's 2D markers have no 3D element of their own.
///     </para>
/// </remarks>
internal static class RedguardWorldSceneBuilder
{
    /// <summary>
    ///     The layer set the document's ground collision covers: the scene reader's terrain set,
    ///     <c>scene.terrain</c> (<see cref="RedguardSceneLayers" />), which holds every node of the terrain placement.
    /// </summary>
    public const string TerrainLayerSet = SceneLayerKinds.LayerIdPrefix + SceneLayerKinds.Terrain;

    /// <summary>Builds the scene of a loaded level.</summary>
    /// <param name="level">The level.</param>
    /// <param name="content">The provider that resolves the instance's model key.</param>
    /// <param name="parts">The reader's resolved placements and their source row identities.</param>
    /// <returns>The scene and its start.</returns>
    public static RedguardWorldSceneResult Build(RedguardWorldLevel level, IWorldSceneContentProvider content,
        RedguardWorldParts parts)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(parts);
        if (!string.Equals(parts.DocumentKey, level.Document.ModelKey, StringComparison.Ordinal))
        {
            throw new ArgumentException("The scene parts belong to another Redguard document.", nameof(parts));
        }
        var start = Start(level);
        var document = new WorldSceneDocument(RedguardWorldFrame.Coordinates(level.Document.Stem),
            RedguardWorldFrame.WorldUp, RedguardSceneUnits.Units, Bounds(level))
        {
            Instances = parts.Instances,
            StartPose = StartPose(start, level.Terrain, RedguardWalkMotion.Options.EyeHeight),
            Content = content,
            MotionOptions = RedguardWalkMotion.Options,
            WalkBody = RedguardWalkMotion.Body,
            GroundCollision = level.Terrain is { } terrain
                ? new WorldSceneGroundCollision(new RedguardTerrainCollision(terrain), TerrainLayerSet)
                : null,
            ScreenBackground = level.Sky is { } sky ? new RedguardSkyBackground(sky) : null
        };
        return new RedguardWorldSceneResult(document, level, start, parts);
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

    /// <summary>The start pose: an eye height above the start, or above RG.EXE's terrain ground there when it is higher.</summary>
    /// <param name="start">The start.</param>
    /// <param name="terrain">The map's terrain, or null.</param>
    /// <param name="eyeHeight">The eye height in document units.</param>
    /// <returns>The pose, facing the map's top.</returns>
    public static CameraPose StartPose(RedguardWorldStart start, RedguardWldFile? terrain, float eyeHeight)
    {
        var feet = start.Height;
        if (terrain is not null &&
            RedguardTerrainCollision.WorldGround(terrain, start.Position.X,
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
