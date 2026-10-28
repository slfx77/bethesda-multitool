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

    /// <summary>
    ///     What GAME.EXE draws beyond the geometry for the scene's line (the sky sheet, the water plane where no geometry
    ///     covers the view, the under-water state) when the line turns a sky or water on and its files read: the document's
    ///     screen background then. Null for a line with neither element, a level no line names, or a line whose files do
    ///     not read (<see cref="EnvironmentReason" />).
    /// </summary>
    public BattlespireEnvironmentBackground? Environment { get; init; }

    /// <summary>Why a line that turns on a sky sheet or a water plane draws only its solid clear, or null.</summary>
    public string? EnvironmentReason { get; init; }

    /// <summary>
    ///     For a level no LEVELS.TXT line reaches (a sub-level), the door zone records of the levels LEVELS.TXT reaches that
    ///     name it (<see cref="BattlespireZoneReference" />): what GAME.EXE applies there after their doors. Empty for a
    ///     level a line reaches and for a level no reached record names. The scene shows the level as loaded alone, on its
    ///     own frame clear (owner call O-6: the zone state is a follow-up).
    /// </summary>
    public IReadOnlyList<BattlespireZoneReference> ZoneReferences { get; init; } = [];
}

/// <summary>
///     A door zone record (<see cref="Bs6ZoneRecord" />) of a level LEVELS.TXT reaches, naming another level as the
///     sub-level behind its door (Z-1 in docs/formats/battlespire-game-exe-sky-water-20261027.md): the state GAME.EXE's
///     <c>sub_1109a</c> applies after that door.
/// </summary>
/// <param name="Line">The first LEVELS.TXT line that reaches the record's level.</param>
/// <param name="Code">That line's code, such as <c>Lv5</c>.</param>
/// <param name="LevelStem">The record's level, its upper-case stem, such as <c>L5</c>.</param>
/// <param name="Record">The record.</param>
internal sealed record BattlespireZoneReference(int Line, string Code, string LevelStem, Bs6ZoneRecord Record);

/// <summary>
///     Builds the scene document of one Battlespire level: its frame (shared with its map), one instance of the level's
///     composed geometry, the start pose, GAME.EXE's walk and its frame clear. The geometry is the <c>ModelDocument</c> the
///     Battlespire scene reader composes (<c>bmt.battlespire.bs6</c>, owner ruling D2: the placed meshes and the drawn
///     flats, the markers kept as native rows), which the content provider loads by the instance's model key (the level's
///     identity, or the identity of the LEVELS.TXT line whose light it is drawn with) when a view first needs it.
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
///     <para>
///         <b>Background</b> (2026-10-22, docs/formats/classic-frame-clears-20261022.md section 1; 2026-10-27,
///         docs/formats/battlespire-game-exe-sky-water-20261027.md). GAME.EXE's frame clear (<see cref="FrameClear" />) is a
///         solid x555 word that the span set-up sub_6ee1c makes the farthest record of every frame and sub_6f8a4 fills into
///         every span no polygon covers (emulated: 307,200 of 307,200 pixels of an empty 640 x 480 view). The level load
///         writes it from the LEVELS.TXT line the key draws (the light's line): 0x3DEF when the haze is 444
///         (0x26385..0x26390), else 0x0421 (0x2639C), widened by bit replication as every Battlespire x555 color is
///         (Assumed): (123, 123, 123) or (8, 8, 8). A level no line reaches (none names it, or it is a later level of a
///         taken name) takes 0x0421 (Assumed: GAME.EXE loads a level only through a line; 0x0421 is the level-load word of
///         every haze but 444 and the zone word of every retail zone). A line that turns on a sky sheet or a water plane
///         (retail lines 2 to 7) declares <see cref="BattlespireEnvironmentBackground" /> instead: the same clear with the
///         sky sheet, the water plane where no geometry covers the view and the under-water state (the clear 0x109A,
///         (33, 33, 214), with HAZE.666) as GAME.EXE draws them; when its files do not read the line keeps the solid clear
///         and the result's <see cref="BattlespireWorldSceneResult.EnvironmentReason" /> says why. A line with neither
///         element keeps the solid clear below y 10,000 too, where GAME.EXE would clear under water (owner call O-5 (a); no
///         retail level reaches it).
///     </para>
///     <para>
///         <b>Zones are a door state</b> (re-22, superseding the 2026-10-22 reading of a zone as the inside of a zone
///         object): the player's sub-level [0x16C1AC] is set by passing a door (<c>sub_4d153</c>), at load from the start
///         marker's parent when it is a type-6 object, and by a saved game; in a zone <c>sub_1109a</c> clears to (8, 8, 8)
///         on every retail record (<see cref="Bs6ZoneRecord" />). The view shows the main area's state, the state a level's
///         own entry opens in (owner call O-6: sub-level environments are a follow-up). The world source gives a sub-level's
///         result the reached levels' records that name it (<see cref="BattlespireWorldSceneResult.ZoneReferences" />), for
///         the Inspection panel.
///     </para>
/// </remarks>
internal static class BattlespireWorldSceneBuilder
{
    /// <summary>
    ///     The haze table whose levels clear to gray: GAME.EXE's level load compares the haze with 444 (0x1BC) at 0x26385.
    /// </summary>
    public const int GrayHaze = 444;

    /// <summary>The x555 clear of a level whose haze is 444 (0x26390): (123, 123, 123) by bit replication.</summary>
    public const ushort GrayClearWord = 0x3DEF;

    /// <summary>
    ///     The x555 clear of every other level (0x2639C) and of every retail zone (sub_1109a, 0x111B9): (8, 8, 8) by bit
    ///     replication.
    /// </summary>
    public const ushort DarkClearWord = 0x0421;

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
    /// <param name="frameClear">The level's frame clear (<see cref="FrameClear" /> of the key's LEVELS.TXT line).</param>
    /// <param name="environment">
    ///     The line's sky sheet and water plane (<see cref="BattlespireWorldEnvironment" />), the document's screen background
    ///     in place of the solid clear; null for a line with neither element or whose files do not read.
    /// </param>
    /// <param name="environmentReason">Why a line with a sky or water keeps the solid clear, or null.</param>
    /// <returns>The scene and its start.</returns>
    public static BattlespireWorldSceneResult Build(BattlespireWorldLevel level, IWorldSceneContentProvider content,
        string modelKey, BattlespireLevelLight? light, BattlespireStartDropResult? drop,
        ClassicSolidScreenBackground frameClear, BattlespireEnvironmentBackground? environment = null,
        string? environmentReason = null)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentException.ThrowIfNullOrWhiteSpace(modelKey);
        ArgumentNullException.ThrowIfNull(frameClear);
        var start = Start(level, drop);
        var geometry = new WorldSceneInstance(BattlespireWorldLegend.GeometryElement, modelKey, Matrix4x4.Identity);
        var document = new WorldSceneDocument(BattlespireWorldFrame.Coordinates(level.DocumentId),
            BattlespireWorldFrame.WorldUp, Bs6SceneUnits.Units, Bounds(level))
        {
            Instances = [geometry],
            StartPose = StartPose(start),
            Content = content,
            MotionOptions = BattlespireWalkMotion.Options,
            WalkBody = BattlespireWalkMotion.Body,
            ScreenBackground = (IScreenBackgroundSource?)environment ?? frameClear
        };
        return new BattlespireWorldSceneResult(document, level, start)
        {
            Light = light,
            Environment = environment,
            EnvironmentReason = environmentReason
        };
    }

    /// <summary>
    ///     The x555 word GAME.EXE's level load clears the 3D view to for a LEVELS.TXT line: <see cref="GrayClearWord" />
    ///     when its haze is <see cref="GrayHaze" />, else <see cref="DarkClearWord" />, which a level no line names also
    ///     takes (see the type remarks).
    /// </summary>
    /// <param name="row">The line the level is drawn with, or null when no line names it.</param>
    /// <returns>The word.</returns>
    public static ushort ClearWord(BattlespireLevelRow? row)
    {
        return row?.Haze == GrayHaze ? GrayClearWord : DarkClearWord;
    }

    /// <summary>
    ///     The level's frame clear as the document's screen background: <see cref="ClearWord" /> widened by bit replication
    ///     (<see cref="BsiDisplayPalette.ExpandX555" />), with an Inspection summary naming the line, its haze and what is
    ///     not shown (see the type remarks). A line that turns on a sky sheet or a water plane draws
    ///     <see cref="BattlespireEnvironmentBackground" /> over this clear instead, when its files read.
    /// </summary>
    /// <param name="row">The line the level is drawn with, or null when no line reaches it.</param>
    /// <param name="laterOfTakenName">
    ///     Whether the level is a later level of a name a line already names, which LEVELS.TXT does not reach (no retail
    ///     install has one); only the summary's wording depends on it.
    /// </param>
    /// <returns>The background.</returns>
    public static ClassicSolidScreenBackground FrameClear(BattlespireLevelRow? row, bool laterOfTakenName = false)
    {
        var culture = CultureInfo.InvariantCulture;
        var word = ClearWord(row);
        var (red, green, blue) = BsiDisplayPalette.ExpandX555(word);
        var store = word == GrayClearWord ? "0x26390" : "0x2639C";
        var unreached = laterOfTakenName
            ? "LEVELS.TXT does not reach this level (a later level of a name a line already names)"
            : "no LEVELS.TXT line names this level";
        var rule = row is null
            ? unreached + string.Create(culture,
                $", so it takes 0x{word:X4}, the word every haze but 444 gives at level load (0x2639C) (Assumed: " +
                $"GAME.EXE loads a level only through a line)")
            : string.Create(culture,
                $"LEVELS.TXT line {row.Line} ({row.Code}) has haze {row.Haze}, so the level load writes 0x{word:X4} " +
                $"({store}; it compares the haze with 444 at 0x26385)");
        return new ClassicSolidScreenBackground(red, green, blue, string.Create(culture,
            $"({red}, {green}, {blue}), GAME.EXE's frame clear, the x555 word its span set-up fills into every span no " +
            $"polygon covers (sub_6ee1c, sub_6f8a4): {rule}; widened by bit replication (Assumed). Not shown: the door " +
            $"zones (a door state, sub_1109a: after a door GAME.EXE clears to (8, 8, 8) on every retail zone record) and " +
            $"the under-water clear (33, 33, 214) GAME.EXE gives when the eye is below the water level (10,000 on a line " +
            $"without water, which no retail level reaches)"));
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
