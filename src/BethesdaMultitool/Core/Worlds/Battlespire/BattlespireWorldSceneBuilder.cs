using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Battlespire;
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

    /// <summary>
    ///     A FLAD a STRU record of kind 0x65 (value 0 or 666) names: GAME.EXE's loader stores it at [0x3C338C] over the first
    ///     start marker (<see cref="Bs6StartMarker" />; retail L5).
    /// </summary>
    Record,

    /// <summary>The first <c>restart</c> marker (the level has no start marker).</summary>
    Restart,

    /// <summary>The first <c>rstart</c> marker (the level has no start or restart marker).</summary>
    Rstart,

    /// <summary>The first <c>bstart</c> marker (the level has no other start-like marker).</summary>
    Bstart,

    /// <summary>No start-like marker: no start pose, so the presenter frames the whole level.</summary>
    Overview
}

/// <summary>Where a level's scene opens: the rule, the FLAD it took, the map point, the marker's height and the feet's.</summary>
/// <param name="Kind">The rule that chose it.</param>
/// <param name="FlatOrdinal">The FLAD's ordinal in FLAS, or -1 for the overview.</param>
/// <param name="Position">The FLAD's map point (the origin for the overview).</param>
/// <param name="Height">The FLAD's height in world units, positive up (0 for the overview).</param>
/// <param name="FeetHeight">Where the feet stand, in world units, positive up (0 for the overview).</param>
/// <param name="Drop">The start drop that placed the feet, or null when they stand at the marker without one.</param>
/// <param name="RecordValue">The value of the STRU record that named the FLAD (0 or 666), or null.</param>
internal readonly record struct BattlespireWorldStart(
    BattlespireWorldStartKind Kind,
    int FlatOrdinal,
    MapPoint Position,
    double Height,
    double FeetHeight,
    BattlespireStartDropResult? Drop,
    int? RecordValue)
{
    /// <summary>A short description for the Inspection panel.</summary>
    /// <returns>The description.</returns>
    public string Describe()
    {
        var culture = CultureInfo.InvariantCulture;
        return Kind switch
        {
            BattlespireWorldStartKind.Start => string.Create(culture,
                $"FLAD {FlatOrdinal}, the first start marker (GAME.EXE's loader keeps the first at [0x3C338C])") +
                (RecordValue is { } value
                    ? string.Create(culture, $", which a STRU record of kind 0x65 (value {value}) also names")
                    : "") + "; " + DescribeFeet(),
            BattlespireWorldStartKind.Record => string.Create(culture,
                $"FLAD {FlatOrdinal}, named by a STRU record of kind 0x65 (value {RecordValue}), which GAME.EXE's loader " +
                $"stores at [0x3C338C] over the first start marker; ") + DescribeFeet(),
            BattlespireWorldStartKind.Restart => string.Create(culture,
                $"FLAD {FlatOrdinal}, the first restart marker (the level has no start marker); ") + AtMarker,
            BattlespireWorldStartKind.Rstart => string.Create(culture,
                $"FLAD {FlatOrdinal}, the first rstart marker (the level has no start or restart marker); ") + AtMarker,
            BattlespireWorldStartKind.Bstart => string.Create(culture,
                $"FLAD {FlatOrdinal}, the first bstart marker (the level has no other start-like marker); ") + AtMarker,
            _ => "an overview of the whole level (it has no start, restart, rstart or bstart marker)"
        };
    }

    /// <summary>The feet of a multiplayer marker, as GAME.EXE's spawn stands them.</summary>
    private const string AtMarker =
        "the feet at the marker, as GAME.EXE's multiplayer spawn stands them (sub_5dc9b), the eye 72 above";

    /// <summary>Where the start drop stood the feet (see <see cref="BattlespireStartDrop" />).</summary>
    private string DescribeFeet()
    {
        var culture = CultureInfo.InvariantCulture;
        return Drop switch
        {
            { Hit: true } => string.Create(culture,
                $"the feet {Math.Abs(Height - FeetHeight):0.###} {(FeetHeight > Height ? "above" : "below")} it at " +
                $"height {FeetHeight:0.###}, on the topmost placed surface from 64 above to 1,024 below it (GAME.EXE's " +
                $"start drop, sub_2ba21), the eye 72 above"),
            { Hit: false } => "no placed surface from 64 above to 1,024 below it, so the feet stay at the marker " +
                              "(GAME.EXE's start drop, sub_2ba21), the eye 72 above",
            _ => "the feet at the marker (the level's geometry did not read, so it was not dropped), the eye 72 above"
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
    BattlespireWorldStart Start)
{
    /// <summary>
    ///     The light the scene's geometry is drawn with (its LEVELS.TXT line's ambient), or null when no LEVELS.TXT line
    ///     names the level and it is drawn unlit as read.
    /// </summary>
    public BattlespireLevelLight? Light { get; init; }
}

/// <summary>
///     Builds the scene document of one Battlespire level: its frame (shared with its map), one instance of the level's
///     composed geometry, the start pose and GAME.EXE's walk. The geometry is the <c>ModelDocument</c> the Battlespire scene
///     reader composes (<c>bmt.battlespire.bs6</c>, owner ruling D2: the placed meshes and the drawn flats, the markers kept
///     as native rows), which the content provider loads by the instance's model key (the level's identity, or the identity
///     of the LEVELS.TXT line whose light it is drawn with) when a view first needs it.
/// </summary>
/// <remarks>
///     <para>
///         <b>Frame.</b> <see cref="BattlespireWorldFrame" />: the scene reader's document frame (native units under
///         Q = diag(1, -1, -1), +Y up), so the one instance is placed with the identity transform. Units: the reader's own,
///         <see cref="Bs6SceneUnits.Units" /> (2^-14 m per native unit, Assumed, RE-4).
///     </para>
///     <para>
///         <b>Start</b> (B7a, docs/formats/battlespire-game-exe-walk-20261010.md section 1). The marker GAME.EXE's LoadMap
///         copies into the player (<see cref="BattlespireWorldLevel.StartMarker" />: the first <c>start</c> FLAD, unless a
///         STRU record of kind 0x65 holding 0 or 666 names another, as on L5), the feet dropped onto the topmost placed
///         surface from 64 above to 1,024 below it, truncated toward zero, or left at the marker when nothing lies there
///         (<see cref="BattlespireStartDrop" />, over the composed level the 3D view draws), and the eye 72 above the feet.
///         A level with no such marker opens at its first <c>restart</c>, <c>rstart</c> or <c>bstart</c> marker, in that
///         order (the loader lists those kinds at 0x405304, 0x407904 and 0x407924; their order here is a presentation
///         choice), with the feet AT the marker, as GAME.EXE's multiplayer spawn stands them (<c>sub_5dc9b</c>, which also
///         requires a drop to hit within 128; not applied, the first marker is taken); else no start pose, so the shared
///         presenter opens on a view of the whole level. LoadMap writes no heading, so the camera faces the map's top
///         (native +z, the engine's forward at zero camera angles; yaw 0, inferred).
///     </para>
///     <para>
///         <b>Walk.</b> GAME.EXE's eye, body and motion (<see cref="BattlespireWalkMotion" />: the options and the walk body
///         in native units at a unit scale of 256). No document collision: the shared presenter walks the shown geometry
///         with that body (the placed meshes; the drawn flats are billboards, which it leaves out).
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
///     <para>
///         <b>Light</b> (plan slice B10): the instance's model key names the light the model is drawn with, the level's
///         identity for its first LEVELS.TXT line and <see cref="BattlespireWorldIds.RowModel" /> for a line's own entry
///         (<see cref="BattlespireWorldSource.LoadModelAsync" /> resolves either); the result carries that light for the
///         Inspection panel.
///     </para>
/// </remarks>
internal static class BattlespireWorldSceneBuilder
{
    /// <summary>The fallback rules when LoadMap has no marker, in order: the marker kind and the rule it stands for.</summary>
    private static readonly (string Kind, BattlespireWorldStartKind Start)[] FallbackRules =
    [
        ("restart", BattlespireWorldStartKind.Restart),
        ("rstart", BattlespireWorldStartKind.Rstart),
        ("bstart", BattlespireWorldStartKind.Bstart)
    ];

    /// <summary>Builds the scene of a loaded level.</summary>
    /// <param name="level">The level.</param>
    /// <param name="content">The provider that resolves the instance's model key.</param>
    /// <param name="modelKey">
    ///     The geometry's model key: the level's identity, or <see cref="BattlespireWorldIds.RowModel" /> of one of its
    ///     LEVELS.TXT lines.
    /// </param>
    /// <param name="light">The light that key draws the geometry with, or null when it draws it unlit.</param>
    /// <param name="drop">
    ///     The start drop of the level's LoadMap marker (<see cref="BattlespireWorldLevel.StartMarker" />) over its composed
    ///     geometry, or null when the geometry did not read.
    /// </param>
    /// <returns>The scene and its start.</returns>
    public static BattlespireWorldSceneResult Build(BattlespireWorldLevel level, IWorldSceneContentProvider content,
        string modelKey, BattlespireLevelLight? light, BattlespireStartDropResult? drop)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentException.ThrowIfNullOrWhiteSpace(modelKey);
        var start = Start(level, drop);
        var geometry = new WorldSceneInstance(BattlespireWorldLegend.GeometryElement, modelKey, Matrix4x4.Identity);
        var document = new WorldSceneDocument(BattlespireWorldFrame.Coordinates(level.DocumentId),
            BattlespireWorldFrame.WorldUp, Bs6SceneUnits.Units, Bounds(level))
        {
            Instances = [geometry],
            StartPose = StartPose(start),
            Content = content,
            MotionOptions = BattlespireWalkMotion.Options,
            WalkBody = BattlespireWalkMotion.Body
        };
        return new BattlespireWorldSceneResult(document, level, start) { Light = light };
    }

    /// <summary>Where a level's scene opens (see the type remarks).</summary>
    /// <param name="level">The level.</param>
    /// <param name="drop">The start drop of the level's LoadMap marker, or null when the geometry did not read.</param>
    /// <returns>The start.</returns>
    public static BattlespireWorldStart Start(BattlespireWorldLevel level, BattlespireStartDropResult? drop)
    {
        ArgumentNullException.ThrowIfNull(level);
        if (level.StartMarker is { } marker)
        {
            var position = level.File.Flats[marker.FlatOrdinal].Position;
            var feet = drop is { } dropped ? 0d - dropped.Feet : BattlespireWorldFrame.Height(position);
            return new BattlespireWorldStart(
                marker.IsFirstStart ? BattlespireWorldStartKind.Start : BattlespireWorldStartKind.Record,
                marker.FlatOrdinal, BattlespireWorldFrame.FromPosition(position), BattlespireWorldFrame.Height(position),
                feet, drop, marker.RecordValue);
        }

        foreach (var (kind, rule) in FallbackRules)
        {
            var ordinal = level.FirstMarker(kind);
            if (ordinal >= 0)
            {
                var position = level.File.Flats[ordinal].Position;
                var height = BattlespireWorldFrame.Height(position);
                return new BattlespireWorldStart(rule, ordinal, BattlespireWorldFrame.FromPosition(position), height,
                    height, null, null);
            }
        }

        return new BattlespireWorldStart(BattlespireWorldStartKind.Overview, -1, new MapPoint(0, 0), 0, 0, null, null);
    }

    /// <summary>The start pose: the eye 72 above the feet, facing the map's top; none for the overview.</summary>
    /// <param name="start">The start.</param>
    /// <returns>The pose, or null.</returns>
    public static CameraPose? StartPose(BattlespireWorldStart start)
    {
        return start.Kind == BattlespireWorldStartKind.Overview
            ? null
            : new CameraPose(
                BattlespireWorldFrame.ToDocument(start.Position, start.FeetHeight + BattlespireWalkMotion.EyeHeight),
                BattlespireWorldFrame.MapUp, BattlespireWorldFrame.WorldUp);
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
