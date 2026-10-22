using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;

/// <summary>Which rule chose a level's start (<see cref="BosLevelWorldSceneBuilder.Start" />).</summary>
internal enum BosLevelWorldStartKind
{
    /// <summary>The <c>Player1</c> placement with a <c>default</c> property: the game's start with no previous level.</summary>
    DefaultPlayer,

    /// <summary>The first <c>Player1</c> placement (the level has none with a <c>default</c> property; Assumed).</summary>
    FirstPlayer,

    /// <summary>The center of the world elements' extent, on the ground there (the level has no <c>Player1</c>; Assumed).</summary>
    Center,

    /// <summary>No start: the level has no <c>Player1</c> and no ground at its center, so the view frames the whole level.</summary>
    Overview
}

/// <summary>Where a level's scene opens.</summary>
/// <param name="Kind">The rule that chose it.</param>
/// <param name="Placement">The placement's index in the list, or -1 for the center and the overview.</param>
/// <param name="Position">The start's world point: the placement's x and y and its stored z, or the extent's center.</param>
/// <param name="Feet">Where the feet stand, world z.</param>
/// <param name="GroundAnswered">Whether the engine's floor search found ground at the start (the feet stand on it), else the stored z.</param>
/// <param name="Angle">The placement's stored binary angle, or null for a start without one.</param>
internal readonly record struct BosLevelWorldStart(
    BosLevelWorldStartKind Kind,
    int Placement,
    Vector3 Position,
    float Feet,
    bool GroundAnswered,
    short? Angle)
{
    /// <summary>The ground-plane direction the start faces: the placement's heading, else the compass North (+Y).</summary>
    public Vector3 Forward => Angle is { } angle ? BosLevelWorldFrame.Heading(angle) : BosLevelWorldFrame.MapUp;

    /// <summary>A short description for the Inspection panel.</summary>
    /// <returns>The description.</returns>
    public string Describe()
    {
        var culture = CultureInfo.InvariantCulture;
        var feet = GroundAnswered
            ? string.Create(culture,
                $"the feet on the engine's floor search at radius 22.68 (0x001A98A0, as the spawn re-snap 0x00143EE4), z {Feet:0.###} (stored z {Position.Z:0.###})")
            : string.Create(culture,
                $"the feet at the stored z {Feet:0.###} (Assumed: the floor search finds no walkable sample within 22.68 there)");
        var facing = Angle is { } angle
            ? string.Create(culture,
                $"facing the placement's heading, angle {angle} ({angle * 360.0 / BosLevelWorldFrame.AngleUnitsPerTurn:0.##} degrees from +x toward +y)")
            : "facing the compass North (+y)";
        return Kind switch
        {
            BosLevelWorldStartKind.DefaultPlayer => string.Create(culture,
                $"placement {Placement}, the Player1 entry with a default property (spec 14.4: the game's start when no previous level names the entry's from property); ") +
                feet + "; " + facing,
            BosLevelWorldStartKind.FirstPlayer => string.Create(culture,
                $"placement {Placement}, the first Player1 entry (Assumed: the level has none with a default property); ") +
                feet + "; " + facing,
            BosLevelWorldStartKind.Center =>
                "the center of the world elements' extent (Assumed: the level has no Player1 entry); " + feet + "; " +
                facing,
            _ => "an overview of the whole level (it has no Player1 entry and no ground at its center)"
        };
    }
}

/// <summary>A Brotherhood of Steel level's scene, the level it was built from and where it opens.</summary>
/// <param name="Document">The scene document.</param>
/// <param name="Level">The loaded level.</param>
/// <param name="Start">The start the pose was taken from.</param>
internal sealed record BosLevelWorldSceneResult(WorldSceneDocument Document, BosLevelWorldLevel Level,
    BosLevelWorldStart Start);

/// <summary>
///     Builds the scene document of one Brotherhood of Steel level: its frame, one instance of the level's composed geometry,
///     the start pose, the walk, the engine's own floor search and wall sweep as the document's collision, and the
///     consoles' black frame clear as its screen background. The geometry is the <c>ModelDocument</c> the scene reader
///     composes (<c>bmt.bos.level</c>, one decode path: the world, the placed objects and actors and the collision layer's
///     terraces), which the content provider loads by the instance's model key, the level's identity, when a view first
///     needs it.
/// </summary>
/// <remarks>
///     <para>
///         <b>Frame.</b> <see cref="BosLevelWorldFrame" />: the scene reader's document frame (world units, +Z up), so the one
///         instance is placed with the identity transform. Units: the reader's own, <see cref="BosLevelSceneUnits.Units" />
///         (one inch, Assumed, 2026-10-14). The document carries its own motion options
///         (<see cref="BosLevelWorldWalkMotion" />, the walk's metrics in world units at unit scale 1), so Shared's defaults,
///         which it would derive from those units (a unit scale of about 0.5625 at the inch), do not apply.
///     </para>
///     <para>
///         <b>Start</b> (spec 14.4). The game starts the player at the <c>Player1</c> placement whose <c>from</c> property
///         names the previous level's long name, else at one with a <c>default</c> property [C]; a viewer has no previous
///         level, so the scene opens at the first <c>Player1</c> placement with a property whose key is <c>default</c>
///         (measured 2026-10-13: exactly one on each of the 54 PS2 levels, <c>default=1</c>, among 1 to 6 <c>Player1</c>
///         placements; the lists are byte-identical on the Xbox, spec 14.5). Else, Assumed, the first <c>Player1</c>
///         placement; else the center of the world elements' extent; else, with no ground there, no start pose, and the
///         presenter frames the whole level. The feet stand where the engine stands the player: the player constructor's
///         re-snap (0x00143EE4, run by 0x0018F298 from the level start 0x001719A8) sets them to the radius floor search at
///         22.68 at the start's x and y (<see cref="BosLevelWorldCollision.Ground" />), never to the stored z or the point
///         query; the 24-unit search at 0x00171B1C runs after it and writes only the start point's z (DAT_002E2448), which
///         never reaches the player on this path (the walk verifier corrected the order). Measured on the 54 PS2 default
///         starts (the verifier, against the shipped code): ground at all 54, higher than the point query at 21 and never
///         lower (RINS_1 25 against 18, RESD_B 13 against 0), and BAR and VTWR_1, where the point query matches nothing,
///         stand on 0. Where the search finds nothing (no retail default start; the engine would store its -1,000,000) the
///         feet keep the stored z (Assumed). The eye stands <see cref="BosLevelWorldWalkMotion.EyeHeight" /> above the
///         feet, facing the placement's heading (the direction the engine's actors face, spec 14.2), level.
///     </para>
///     <para>
///         <b>Ground and walk.</b> The document's full collision (<c>WorldSceneDocument.Collision</c>) is the engine's own
///         (<see cref="BosLevelWorldCollision" />): the radius floor search as the ground and the swept circle as the
///         walls, both over the world's ground tables, so the world view collides with no drawn geometry, as no movement
///         routine of the engine does; the walk is <see cref="BosLevelWorldWalkMotion" />'s (Nadia's metrics), with no
///         <c>SceneWalkBody</c>, which the view does not consult under a full collision. The scene reader's collision set,
///         <c>scene.collision</c> (<see cref="CollisionLayerSet" />: the terraced ground those tables hold, one node per
///         drawn ground record), stays a drawn layer only. The world view draws default-off layer sets, so the adapter names
///         it as a set its scenes open with turned off (<see cref="BosLevelWorldDocumentSource.HiddenLayerSets" />): drawn,
///         the terraces would z-fight every floor and paint the obstruction samples red.
///     </para>
///     <para>
///         <b>Background</b> (2026-10-21). The document's screen background is the frame clear
///         (<see cref="BosLevelClearBackground" />): both consoles clear the 3D view to black every frame before the
///         world draws, on every level (PS2 0x0018C3D0, whose gray and tint inputs no retail code writes; Xbox
///         0x00090070 through the device Clear 0x000A9EA0, with a color nothing writes), so the void past a level's edge
///         shows black, not the view's clear color (the presenter's linear 0.04 gray, which BMT drew before). The source
///         has no clock; shown in a Maps pane before any Redguard world, it seeds the pane's background counter at 0
///         (see its remarks).
///     </para>
///     <para>
///         <b>Bounds.</b> The union of the world elements' boxes, every position placement and the start's eye, widened by
///         <see cref="BoundsMargin" /> on every side (placed objects reach past their positions): approximate, for framing
///         and the far plane only.
///     </para>
/// </remarks>
internal static class BosLevelWorldSceneBuilder
{
    /// <summary>The scene reader's collision set: the ground tables' terraces, drawn but turned off by default.</summary>
    public const string CollisionLayerSet = SceneLayerKinds.LayerIdPrefix + SceneLayerKinds.Collision;

    /// <summary>The margin the bounds keep around what they hold, in world units (Assumed, framing only).</summary>
    public const float BoundsMargin = 256f;

    /// <summary>The special name of the player's start placements (spec 14.3).</summary>
    public const string PlayerName = "Player1";

    /// <summary>The property key that marks a level's default start (spec 14.4).</summary>
    public const string DefaultKey = "default";

    /// <summary>Builds the scene of a loaded level.</summary>
    /// <param name="level">The level.</param>
    /// <param name="content">The provider that resolves the instance's model key.</param>
    /// <returns>The scene and its start.</returns>
    public static BosLevelWorldSceneResult Build(BosLevelWorldLevel level, IWorldSceneContentProvider content)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(content);
        var start = Start(level.World, level.Placements);
        var geometry = new WorldSceneInstance(BosLevelWorldIds.GeometryElement, level.Summary.Id, Matrix4x4.Identity);
        var document = new WorldSceneDocument(BosLevelWorldFrame.Coordinates(level.Summary.Id),
            BosLevelWorldFrame.WorldUp, BosLevelSceneUnits.Units, Bounds(level.World, level.Placements, start))
        {
            Instances = [geometry],
            StartPose = StartPose(start, BosLevelWorldWalkMotion.Options.EyeHeight),
            Content = content,
            MotionOptions = BosLevelWorldWalkMotion.Options,
            Collision = new BosLevelWorldCollision(level.World),
            ScreenBackground = BosLevelClearBackground.Instance
        };
        return new BosLevelWorldSceneResult(document, level, start);
    }

    /// <summary>Where a level's scene opens (see the type remarks).</summary>
    /// <param name="world">The level's world.</param>
    /// <param name="placements">The level's placement list, or null when it does not read.</param>
    /// <returns>The start.</returns>
    public static BosLevelWorldStart Start(BosWorldFile world, BosPlacementList? placements)
    {
        ArgumentNullException.ThrowIfNull(world);
        BosPlacement? first = null;
        foreach (var placement in placements?.Entries ?? [])
        {
            if (placement.Kind != BosPlacementKind.Special ||
                !string.Equals(placement.Name, PlayerName, StringComparison.Ordinal))
            {
                continue;
            }

            if (placement.Properties.Any(IsDefault))
            {
                return FromPlacement(BosLevelWorldStartKind.DefaultPlayer, placement, world);
            }

            first ??= placement;
        }

        if (first is not null)
        {
            return FromPlacement(BosLevelWorldStartKind.FirstPlayer, first, world);
        }

        var (minimum, maximum) = Extent(world);
        var center = (minimum + maximum) * 0.5f;
        return BosLevelWorldCollision.Ground(world, center.X, center.Y) is { } ground
            ? new BosLevelWorldStart(BosLevelWorldStartKind.Center, -1, center, ground, true, null)
            : new BosLevelWorldStart(BosLevelWorldStartKind.Overview, -1, center, center.Z, false, null);
    }

    /// <summary>The start pose: the eye an eye height above the feet, facing the start's heading; none for an overview.</summary>
    /// <param name="start">The start.</param>
    /// <param name="eyeHeight">The eye height in document units.</param>
    /// <returns>The pose, or null for <see cref="BosLevelWorldStartKind.Overview" />.</returns>
    public static CameraPose? StartPose(BosLevelWorldStart start, float eyeHeight)
    {
        if (start.Kind == BosLevelWorldStartKind.Overview)
        {
            return null;
        }

        var eye = new Vector3(start.Position.X, start.Position.Y, start.Feet + eyeHeight);
        return new CameraPose(eye, start.Forward, BosLevelWorldFrame.WorldUp);
    }

    /// <summary>The scene's bounds (see the type remarks), in world units.</summary>
    /// <param name="world">The level's world.</param>
    /// <param name="placements">The level's placement list, or null.</param>
    /// <param name="start">The start.</param>
    /// <returns>The bounds.</returns>
    public static Bounds3 Bounds(BosWorldFile world, BosPlacementList? placements, BosLevelWorldStart start)
    {
        ArgumentNullException.ThrowIfNull(world);
        var (minimum, maximum) = world.Elements.Count == 0
            ? (new Vector3(float.PositiveInfinity), new Vector3(float.NegativeInfinity))
            : Extent(world);
        foreach (var placement in placements?.Entries ?? [])
        {
            if (placement.IsPosition && float.IsFinite(placement.X) && float.IsFinite(placement.Y) &&
                float.IsFinite(placement.Z))
            {
                var point = new Vector3(placement.X, placement.Y, placement.Z);
                minimum = Vector3.Min(minimum, point);
                maximum = Vector3.Max(maximum, point);
            }
        }

        if (start.Kind != BosLevelWorldStartKind.Overview)
        {
            var eye = new Vector3(start.Position.X, start.Position.Y,
                start.Feet + BosLevelWorldWalkMotion.Options.EyeHeight);
            minimum = Vector3.Min(minimum, eye);
            maximum = Vector3.Max(maximum, eye);
        }

        if (!float.IsFinite(minimum.X))
        {
            minimum = Vector3.Zero;
            maximum = Vector3.Zero;
        }

        var margin = new Vector3(BoundsMargin);
        return new Bounds3(minimum - margin, maximum + margin);
    }

    /// <summary>The union of the world elements' stored boxes; the origin for a world with no element.</summary>
    /// <param name="world">The world.</param>
    /// <returns>The minimum and maximum corners.</returns>
    public static (Vector3 Minimum, Vector3 Maximum) Extent(BosWorldFile world)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (world.Elements.Count == 0)
        {
            return (Vector3.Zero, Vector3.Zero);
        }

        var minimum = new Vector3(float.PositiveInfinity);
        var maximum = new Vector3(float.NegativeInfinity);
        foreach (var element in world.Elements)
        {
            minimum = Vector3.Min(minimum, Vector3.Min(element.BoundsMin, element.BoundsMax));
            maximum = Vector3.Max(maximum, Vector3.Max(element.BoundsMin, element.BoundsMax));
        }

        return (minimum, maximum);
    }

    /// <summary>Whether a placement property's key (the text before its first <c>=</c>) is <c>default</c>.</summary>
    private static bool IsDefault(string property)
    {
        var equals = property.IndexOf('=', StringComparison.Ordinal);
        var key = equals < 0 ? property : property[..equals];
        return string.Equals(key, DefaultKey, StringComparison.Ordinal);
    }

    /// <summary>A start at a placement: its x and y, its feet on the floor search there, else its stored z.</summary>
    private static BosLevelWorldStart FromPlacement(BosLevelWorldStartKind kind, BosPlacement placement,
        BosWorldFile world)
    {
        var position = new Vector3(placement.X, placement.Y, placement.Z);
        return BosLevelWorldCollision.Ground(world, placement.X, placement.Y) is { } ground
            ? new BosLevelWorldStart(kind, placement.Index, position, ground, true, placement.Angle)
            : new BosLevelWorldStart(kind, placement.Index, position, placement.Z, false, placement.Angle);
    }
}
