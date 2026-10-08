using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Battlespire;

/// <summary>Which rule chose a level's start (<see cref="BattlespireWorldSceneBuilder.Start" />).</summary>
internal enum BattlespireWorldStartKind
{
    /// <summary>The first <c>start</c> marker: the one GAME.EXE's loader keeps at [0x3C338C].</summary>
    Start,

    /// <summary>The first <c>restart</c> marker (the level has no start marker).</summary>
    Restart,

    /// <summary>The first <c>rstart</c> marker (the level has no start or restart marker).</summary>
    Rstart,

    /// <summary>The first <c>bstart</c> marker (the level has no other start-like marker).</summary>
    Bstart,

    /// <summary>No start-like marker: no start pose, so the presenter frames the whole level.</summary>
    Overview
}

/// <summary>Where a level's scene opens: the rule, the FLAD it took, the map point and the height.</summary>
/// <param name="Kind">The rule that chose it.</param>
/// <param name="FlatOrdinal">The FLAD's ordinal in FLAS, or -1 for the overview.</param>
/// <param name="Position">The FLAD's map point (the origin for the overview).</param>
/// <param name="Height">The FLAD's height in world units, positive up (0 for the overview).</param>
internal readonly record struct BattlespireWorldStart(
    BattlespireWorldStartKind Kind,
    int FlatOrdinal,
    MapPoint Position,
    double Height)
{
    /// <summary>A short description for the Inspection panel.</summary>
    /// <returns>The description.</returns>
    public string Describe()
    {
        return Kind switch
        {
            BattlespireWorldStartKind.Start => string.Create(CultureInfo.InvariantCulture,
                $"FLAD {FlatOrdinal}, the first start marker (GAME.EXE's loader keeps the first at [0x3C338C])"),
            BattlespireWorldStartKind.Restart => string.Create(CultureInfo.InvariantCulture,
                $"FLAD {FlatOrdinal}, the first restart marker (the level has no start marker)"),
            BattlespireWorldStartKind.Rstart => string.Create(CultureInfo.InvariantCulture,
                $"FLAD {FlatOrdinal}, the first rstart marker (the level has no start or restart marker)"),
            BattlespireWorldStartKind.Bstart => string.Create(CultureInfo.InvariantCulture,
                $"FLAD {FlatOrdinal}, the first bstart marker (the level has no other start-like marker)"),
            _ => "an overview of the whole level (it has no start, restart, rstart or bstart marker)"
        };
    }
}

/// <summary>A Battlespire level's scene, the level it was built from and where it opens.</summary>
/// <param name="Document">The scene document.</param>
/// <param name="Level">The loaded level.</param>
/// <param name="Start">The start the pose was taken from.</param>
internal sealed record BattlespireWorldSceneResult(
    WorldSceneDocument Document,
    BattlespireWorldLevel Level,
    BattlespireWorldStart Start);

/// <summary>
///     Builds the scene document of one Battlespire level: its frame (shared with its map), one instance of the level's
///     composed geometry and the start pose. The geometry is the <c>ModelDocument</c> the Battlespire scene reader composes
///     (<c>bmt.battlespire.bs6</c>, owner ruling D2: the placed meshes and the drawn flats, the markers kept as native rows),
///     which the content provider loads by the instance's model key, the level's identity, when a view first needs it.
/// </summary>
/// <remarks>
///     <para>
///         <b>Frame.</b> <see cref="BattlespireWorldFrame" />: the scene reader's document frame (native units under
///         Q = diag(1, -1, -1), +Y up), so the one instance is placed with the identity transform. Units: the reader's own,
///         <see cref="Bs6SceneUnits.Units" /> (2^-14 m per native unit, Assumed, RE-4).
///     </para>
///     <para>
///         <b>Start.</b> In order: the first <c>start</c> marker (GAME.EXE's loader keeps the first FLAD that matches its
///         start test at [0x3C338C]; that the player spawns there is inferred, the global's reader was not traced), else the
///         first <c>restart</c>, <c>rstart</c> or <c>bstart</c> marker, in that order (the loader lists those kinds at
///         0x405304, 0x407904 and 0x407924; their order here is a presentation choice), else no start pose, so the shared
///         presenter opens on a view of the whole level. The eye stands at the marker's POSI itself, not an eye height
///         above it: measured on retail 2026-10-08 (start_ground.json), the chosen marker of 44 levels stands 33 to 128
///         world units above the first surface under it (median 68), and on all 38 where a surface above was found too it
///         lies between floor and ceiling, while the default 1.6 m eye (102.4 world units at the Assumed unit) added on
///         top would put the eye above the ceiling on CATCOM (75) and DMZR (92). FLADs carry no heading (no ANGS), so the
///         camera faces the map's top (native +z, the engine's forward at zero camera angles), a presentation default.
///     </para>
///     <para>
///         <b>Walk.</b> No document collision: Battlespire's walk rule is not read, so the shared presenter walks on the
///         shown geometry. No walk metric of GAME.EXE has been read either (the player light hangs 60 world units above the
///         player's position, lighting doc section 8, which is not an eye height), so <c>MotionOptions</c> stays null and
///         the shared defaults apply at the reader's unit scale (the World tab's 112-unit eye, 1.6 m: about 26,218 native
///         units, 102.4 world units).
///     </para>
///     <para>
///         <b>Bounds.</b> Every OBJD, LITD and FLAD position, widened on every side by the catalog's margin
///         (<see cref="BattlespireWorldExtent.Margin" />): positions are origins, not extents, so the bounds are approximate,
///         for framing and the far plane only.
///     </para>
///     <para>
///         Not placed in the document: the LITD lights and the markers stay native rows of the model (the reader keeps them
///         until Shared's SceneLight and SceneMarker), and the map's markers have no 3D element of their own (gap G2 of the
///         Redguard package).
///     </para>
/// </remarks>
internal static class BattlespireWorldSceneBuilder
{
    /// <summary>The start rules after the first, in order: the marker kind and the rule it stands for.</summary>
    private static readonly (string Kind, BattlespireWorldStartKind Start)[] StartRules =
    [
        (BattlespireWorldMarkers.StartKind, BattlespireWorldStartKind.Start),
        ("restart", BattlespireWorldStartKind.Restart),
        ("rstart", BattlespireWorldStartKind.Rstart),
        ("bstart", BattlespireWorldStartKind.Bstart)
    ];

    /// <summary>Builds the scene of a loaded level.</summary>
    /// <param name="level">The level.</param>
    /// <param name="content">The provider that resolves the instance's model key.</param>
    /// <returns>The scene and its start.</returns>
    public static BattlespireWorldSceneResult Build(BattlespireWorldLevel level, IWorldSceneContentProvider content)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(content);
        var start = Start(level);
        var geometry = new WorldSceneInstance(BattlespireWorldLegend.GeometryElement, level.DocumentId,
            Matrix4x4.Identity);
        var document = new WorldSceneDocument(BattlespireWorldFrame.Coordinates(level.DocumentId),
            BattlespireWorldFrame.WorldUp, Bs6SceneUnits.Units, Bounds(level))
        {
            Instances = [geometry],
            StartPose = StartPose(start),
            Content = content
        };
        return new BattlespireWorldSceneResult(document, level, start);
    }

    /// <summary>Where a level's scene opens (see the type remarks).</summary>
    /// <param name="level">The level.</param>
    /// <returns>The start.</returns>
    public static BattlespireWorldStart Start(BattlespireWorldLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        foreach (var (kind, rule) in StartRules)
        {
            var ordinal = level.FirstMarker(kind);
            if (ordinal >= 0)
            {
                var position = level.File.Flats[ordinal].Position;
                return new BattlespireWorldStart(rule, ordinal, BattlespireWorldFrame.FromPosition(position),
                    BattlespireWorldFrame.Height(position));
            }
        }

        return new BattlespireWorldStart(BattlespireWorldStartKind.Overview, -1, new MapPoint(0, 0), 0);
    }

    /// <summary>The start pose: the eye at the marker's POSI, facing the map's top; none for the overview.</summary>
    /// <param name="start">The start.</param>
    /// <returns>The pose, or null.</returns>
    public static CameraPose? StartPose(BattlespireWorldStart start)
    {
        return start.Kind == BattlespireWorldStartKind.Overview
            ? null
            : new CameraPose(BattlespireWorldFrame.ToDocument(start.Position, start.Height), BattlespireWorldFrame.MapUp,
                BattlespireWorldFrame.WorldUp);
    }

    /// <summary>The scene's bounds (see the type remarks), in document units.</summary>
    /// <param name="level">The level.</param>
    /// <returns>The bounds.</returns>
    public static Bounds3 Bounds(BattlespireWorldLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        var minimum = new Vector3(float.PositiveInfinity);
        var maximum = new Vector3(float.NegativeInfinity);
        foreach (var position in BattlespireWorldExtent.Positions(level.File))
        {
            var point = BattlespireWorldFrame.ToDocument(position.Point, position.Height);
            minimum = Vector3.Min(minimum, point);
            maximum = Vector3.Max(maximum, point);
        }

        if (!float.IsFinite(minimum.X))
        {
            minimum = Vector3.Zero;
            maximum = Vector3.Zero;
        }

        var extent = (maximum - minimum) / BattlespireWorldFrame.NativeUnitsPerWorldUnit;
        var margin = new Vector3((float)(BattlespireWorldExtent.Margin(extent.X, extent.Z) *
                                         BattlespireWorldFrame.NativeUnitsPerWorldUnit));
        return new Bounds3(minimum - margin, maximum + margin);
    }
}
