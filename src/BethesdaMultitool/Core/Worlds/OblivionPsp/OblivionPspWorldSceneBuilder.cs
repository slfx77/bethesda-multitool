using System.Globalization;
using System.Numerics;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>Which rule chose a zone's start (<see cref="OblivionPspWorldSceneBuilder.Start" />).</summary>
internal enum OblivionPspWorldStartKind
{
    /// <summary>The <c>CPlayerSpawner</c> named <c>initial</c> (the June 2006 build's two zones).</summary>
    Initial,

    /// <summary>The <c>CPlayerSpawner</c> named <c>1</c>, the entrance tag most triggers name.</summary>
    FirstEntrance,

    /// <summary>The first <c>CPlayerSpawner</c> with a placement.</summary>
    FirstSpawner,

    /// <summary>No spawner with a placement: the view frames the whole world.</summary>
    Overview
}

/// <summary>Where a zone's scene opens.</summary>
/// <param name="Kind">The rule that chose it.</param>
/// <param name="EntityOrdinal">The spawner's entity ordinal, or -1 for the overview.</param>
/// <param name="Name">The spawner's name, or null.</param>
/// <param name="Feet">The spawner's position, where the feet stand.</param>
/// <param name="Forward">The ground-plane direction it faces.</param>
/// <param name="EyeHeight">The eye's height above the feet.</param>
/// <param name="EyeFromCamera">Whether the eye height is the zone's <c>CFirstPersonCamera</c> command 0.</param>
internal readonly record struct OblivionPspWorldStart(
    OblivionPspWorldStartKind Kind,
    int EntityOrdinal,
    string? Name,
    Vector3 Feet,
    Vector3 Forward,
    float EyeHeight,
    bool EyeFromCamera)
{
    /// <summary>The eye position.</summary>
    public Vector3 Eye => Feet + OblivionPspWorldFrame.WorldUp * EyeHeight;

    /// <summary>A short description for the Inspection panel.</summary>
    /// <returns>The description.</returns>
    public string Describe()
    {
        var culture = CultureInfo.InvariantCulture;
        var eye = EyeFromCamera
            ? string.Create(culture,
                $"the eye {EyeHeight:0.###} above it (the zone's CFirstPersonCamera command 0, taken as the eye height: Assumed)")
            : string.Create(culture,
                $"the eye {EyeHeight:0.###} above it (Assumed: the zone has no CFirstPersonCamera height)");
        var where = string.Create(culture, $"({Feet.X:0.###}, {Feet.Y:0.###}, {Feet.Z:0.###})");
        return Kind switch
        {
            OblivionPspWorldStartKind.Initial => string.Create(culture,
                $"the CPlayerSpawner named 'initial' (entity {EntityOrdinal}) at {where}, facing its matrix's at row; ") + eye,
            OblivionPspWorldStartKind.FirstEntrance => string.Create(culture,
                $"the CPlayerSpawner named '1' (entity {EntityOrdinal}) at {where}, facing its matrix's at row; ") + eye,
            OblivionPspWorldStartKind.FirstSpawner => string.Create(culture,
                $"the first CPlayerSpawner (entity {EntityOrdinal}) at {where}, facing its matrix's at row; ") + eye,
            _ => "an overview of the whole zone (it has no CPlayerSpawner with a placement)"
        };
    }
}

/// <summary>An Oblivion PSP zone's scene, the zone it was built from and where it opens.</summary>
/// <param name="Document">The scene document.</param>
/// <param name="Zone">The zone.</param>
/// <param name="Start">The start the pose was taken from.</param>
internal sealed record OblivionPspWorldSceneResult(WorldSceneDocument Document, OblivionPspWorldZone Zone,
    OblivionPspWorldStart Start);

/// <summary>
///     Builds the scene document of one Oblivion PSP zone: its frame (shared with its map), one instance of the render
///     world's model (<see cref="OblivionPspWorldModelBuilder" />, loaded by the content provider when a view first needs
///     it), the start pose and the walk metrics.
/// </summary>
/// <remarks>
///     <para>
///         <b>Frame.</b> <see cref="OblivionPspWorldFrame" />: the world as stored, +Y up, so the one instance is placed with
///         the identity transform (the <c>CZone</c> entity's matrix is the identity on 281 of 281 zones).
///     </para>
///     <para>
///         <b>Start.</b> No file says where the player enters a zone without a previous one, so the scene opens at a stated
///         rule (Assumed): the <c>CPlayerSpawner</c> named <c>initial</c> (the June 2006 build's two zones), else the one
///         named <c>1</c> (the tag 278 retail spawners carry), else the first spawner with a placement, else an overview.
///         The feet stand at the spawner's position (146 of 151 spawners stand on a triangle between 1.5 below and 0.1
///         above, verifier section 4), the eye the zone's <c>CFirstPersonCamera</c> command 0 above them (1.5 on every 2007
///         zone, 1.75 and 1.6 in June 2006; taken as the eye height, not traced: Assumed), else
///         <see cref="DefaultEyeHeight" />, facing the spawner matrix's at row in the ground plane.
///     </para>
///     <para>
///         <b>Walk.</b> No document collision: the shared presenter walks on the shown render world. The zone's
///         <c>CZoneCollision</c> world (separate on 175 zones) is not walked yet. The motion options are the Shared defaults
///         at the document's unit scale (one meter a unit, Assumed) with the eye height above.
///     </para>
///     <para>
///         <b>Bounds.</b> The world's header bounds and the start's eye, widened by <see cref="BoundsMargin" />.
///     </para>
/// </remarks>
internal static class OblivionPspWorldSceneBuilder
{
    /// <summary>The eye height used when a zone has no camera height (the 2007 zones' value).</summary>
    public const float DefaultEyeHeight = 1.5f;

    /// <summary>The margin the bounds keep, in units (framing only).</summary>
    public const float BoundsMargin = 1f;

    /// <summary>The name of the spawner the June 2006 zones start at.</summary>
    public const string InitialSpawner = "initial";

    /// <summary>The name of the entrance most triggers name.</summary>
    public const string FirstEntrance = "1";

    /// <summary>Builds the scene of a zone.</summary>
    /// <param name="zone">The zone, which offers a view.</param>
    /// <param name="content">The provider that resolves the instance's model key.</param>
    /// <returns>The scene and its start.</returns>
    /// <exception cref="ArgumentException">The zone offers no view.</exception>
    public static OblivionPspWorldSceneResult Build(OblivionPspWorldZone zone, IWorldSceneContentProvider content)
    {
        ArgumentNullException.ThrowIfNull(zone);
        ArgumentNullException.ThrowIfNull(content);
        if (!zone.HasView || zone.World is not { } world)
        {
            throw new ArgumentException("The zone offers no scene: " + zone.Refusal, nameof(zone));
        }

        var id = OblivionPspWorldIds.Zone(zone.EntryName);
        var start = Start(zone);
        var geometry = new WorldSceneInstance(OblivionPspWorldLegend.GeometryElement, id, Matrix4x4.Identity);
        var document = new WorldSceneDocument(OblivionPspWorldFrame.Coordinates(id), OblivionPspWorldFrame.WorldUp,
            OblivionPspWorldFrame.DocumentUnits, Bounds(world, start))
        {
            Instances = [geometry],
            StartPose = start.Kind == OblivionPspWorldStartKind.Overview
                ? null
                : new CameraPose(start.Eye, start.Forward, OblivionPspWorldFrame.WorldUp),
            Content = content,
            MotionOptions = WalkOptions(start.EyeHeight)
        };
        return new OblivionPspWorldSceneResult(document, zone, start);
    }

    /// <summary>Where a zone's scene opens (see the type remarks).</summary>
    /// <param name="zone">The zone.</param>
    /// <returns>The start.</returns>
    public static OblivionPspWorldStart Start(OblivionPspWorldZone zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var camera = zone.CameraHeight;
        var eye = camera ?? DefaultEyeHeight;
        var spawners = zone.Entities.Where(static entity =>
            entity.ClassName == OblivionPspWorldZone.SpawnerClass && entity.Matrix is { IsFinite: true }).ToArray();
        foreach (var (kind, name) in new[]
                 {
                     (OblivionPspWorldStartKind.Initial, InitialSpawner),
                     (OblivionPspWorldStartKind.FirstEntrance, FirstEntrance)
                 })
        {
            var match = spawners.FirstOrDefault(spawner => string.Equals(spawner.Name, name, StringComparison.Ordinal));
            if (match?.Matrix is { } matrix)
            {
                return new OblivionPspWorldStart(kind, match.Ordinal, match.Name, matrix.Position,
                    OblivionPspWorldFrame.Facing(matrix.At), eye, camera is not null);
            }
        }

        if (spawners.FirstOrDefault() is { Matrix: { } first } spawner)
        {
            return new OblivionPspWorldStart(OblivionPspWorldStartKind.FirstSpawner, spawner.Ordinal, spawner.Name,
                first.Position, OblivionPspWorldFrame.Facing(first.At), eye, camera is not null);
        }

        var center = zone.World is { } world ? (world.Inf + world.Sup) * 0.5f : Vector3.Zero;
        return new OblivionPspWorldStart(OblivionPspWorldStartKind.Overview, -1, null, center,
            OblivionPspWorldFrame.MapUp, eye, camera is not null);
    }

    /// <summary>
    ///     The motion options of a zone: the Shared defaults at one meter a unit with the given eye height.
    /// </summary>
    /// <param name="eyeHeight">The eye height, in units.</param>
    /// <returns>The options.</returns>
    public static CameraMotionOptions WalkOptions(float eyeHeight)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(eyeHeight);
        // Shared's own rule: unit scale = units per meter / its reference units per meter (WorldSceneCameraPlan).
        var unitScale = (float)(1 / (OblivionPspWorldFrame.DocumentUnits.MetersPerUnit *
                                     WorldSceneCameraPlan.ReferenceUnitsPerMeter));
        return new CameraMotionOptions(OblivionPspWorldFrame.WorldUp, unitScale, eyeHeight: eyeHeight / unitScale);
    }

    /// <summary>The scene's bounds (see the type remarks).</summary>
    /// <param name="world">The world's facts.</param>
    /// <param name="start">The start.</param>
    /// <returns>The bounds.</returns>
    public static Bounds3 Bounds(OblivionPspWorldSummary world, OblivionPspWorldStart start)
    {
        ArgumentNullException.ThrowIfNull(world);
        var minimum = Vector3.Min(world.Inf, world.Sup);
        var maximum = Vector3.Max(world.Inf, world.Sup);
        if (start.Kind != OblivionPspWorldStartKind.Overview)
        {
            minimum = Vector3.Min(minimum, Vector3.Min(start.Feet, start.Eye));
            maximum = Vector3.Max(maximum, Vector3.Max(start.Feet, start.Eye));
        }

        if (!float.IsFinite(minimum.X + minimum.Y + minimum.Z + maximum.X + maximum.Y + maximum.Z))
        {
            minimum = Vector3.Zero;
            maximum = Vector3.Zero;
        }

        var margin = new Vector3(BoundsMargin);
        return new Bounds3(minimum - margin, maximum + margin);
    }
}
