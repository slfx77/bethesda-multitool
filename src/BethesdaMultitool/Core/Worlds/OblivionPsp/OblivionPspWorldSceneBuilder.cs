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
    /// <summary>The estimated initial eye when the selected source supplies the original placement inputs.</summary>
    public OblivionPspNominalEye? NominalEye { get; init; }

    /// <summary>The eye position.</summary>
    public Vector3 Eye => NominalEye?.Position ?? (Feet + OblivionPspWorldFrame.WorldUp * EyeHeight);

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
        if (NominalEye is { } nominal)
        {
            eye = string.Create(culture,
                $"estimated eye ({Eye.X:0.###}, {Eye.Y:0.###}, {Eye.Z:0.###}) from the default player capsule, ARM_NONE head and {nominal.FloorSource} at Y {nominal.FloorY:0.###}");
        }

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

/// <summary>An Oblivion PSP zone's scene, the zone it was built from, where it opens and its placement instances.</summary>
/// <param name="Document">The scene document.</param>
/// <param name="Zone">The zone.</param>
/// <param name="Start">The start the pose was taken from.</param>
/// <param name="Instances">
///     The placement instances the document places after instance 0 (their records only, never their documents: design
///     review S-7), empty for a framing scene (<see cref="OblivionPspWorldSceneBuilder.BuildFraming" />).
/// </param>
internal sealed record OblivionPspWorldSceneResult(WorldSceneDocument Document, OblivionPspWorldZone Zone,
    OblivionPspWorldStart Start, IReadOnlyList<OblivionPspPlacementInstance> Instances);

/// <summary>
///     Builds the scene document of one Oblivion PSP zone: its frame (shared with its map), the render world and sky domes
///     as instance 0 (<see cref="OblivionPspWorldIds.World" />, element <see cref="OblivionPspWorldLegend.GeometryElement" />),
///     then one instance per drawn placement, whose element identity its 2D marker carries
///     (<see cref="OblivionPspZoneModelParts" />; the models loaded by the content provider when a view first needs them),
///     the start pose, the walk metrics and the zone's frame clear.
/// </summary>
/// <remarks>
///     <para>
///         <b>Frame.</b> <see cref="OblivionPspWorldFrame" />: the world as stored, +Y up, so instance 0 is placed with the
///         identity transform (the <c>CZone</c> entity's matrix is the identity on 281 of 281 zones); each placement's
///         instance carries its E (system command 1 with the fourth column (0, 0, 0, 1)), its document's root at the
///         identity.
///     </para>
///     <para>
///         <b>Framing scene</b> (<see cref="BuildFraming" />): the same document with instance 0 alone, read from the zone
///         with no geometry, so a catalog thumbnail can name its capture before deciding to load anything (design review
///         M-1); its start pose, bounds, walk metrics and background are the full scene's by construction.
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
///     <para>
///         <b>Background</b> (2026-10-22, docs/formats/classic-frame-clears-20261022.md section 4). The document's screen
///         background is the zone's frame clear (<see cref="FrameClear" />). Read in the 2007-1-31 EBOOT: every frame the
///         camera controller [0x2D65B8] calls 0x21162C (0x23B2C..0x23B6C, in 0x23A0C) with the RGBA at its +0x10 and mode
///         6, ORed with the image flag once +0x12E is set; 0x21162C reaches the device's GE CLEAR (standard function 21,
///         0x226954, 0x228E78; calling it RenderWare's camera clear follows the public enum, Inferred); and each zone frame
///         0x626C8 copies zone+0x154 (<see cref="OblivionPspWorldZone.ClearColor" />) to +0x10. That the clear comes before
///         the zone, sky dome and world draws is Inferred; a zone's <c>CSkyDome</c> (22 of 2007-1-31's 72 zones) draws
///         over it first, as Shared's camera-centered sky (<see cref="OblivionPspPlacedObjectModel" />), and covers it where
///         the dome's surfaces are opaque. The alpha byte is ignored; whether the display shows the color through a
///         5650 or an 8888 frame buffer (5650 would quantize it) is Open. In the 2006-11-21, 2007-1-11 and 2007-2-1 EBOOTs
///         only the command 6 handler was located (slot 6 of the CZone reader's jump table), so their clear path is the
///         2007-1-31 reading, Assumed; in 2006-6-9 (whose CZone sections carry 17 commands, 0 to 16, where the later
///         builds carry 18) and 2007-4-27 the reader was not located (Open), and the same reading is Assumed. A zone whose
///         command 6 does not read declares no background.
///     </para>
/// </remarks>
internal static class OblivionPspWorldSceneBuilder
{
    private const double WidescreenAspectRatio = 16.0 / 9.0;

    /// <summary>The eye height used when a zone has no camera height (the 2007 zones' value).</summary>
    public const float DefaultEyeHeight = 1.5f;

    /// <summary>The margin the bounds keep, in units (framing only).</summary>
    public const float BoundsMargin = 1f;

    /// <summary>The name of the spawner the June 2006 zones start at.</summary>
    public const string InitialSpawner = "initial";

    /// <summary>The name of the entrance most triggers name.</summary>
    public const string FirstEntrance = "1";

    /// <summary>Builds the scene of a zone: instance 0, then every placement instance of its parts, in entity order.</summary>
    /// <param name="parts">The zone's parts (<see cref="OblivionPspZoneModelParts.Build" />).</param>
    /// <param name="content">The provider that resolves the instances' model keys.</param>
    /// <returns>The scene, its start and its placement instances.</returns>
    /// <exception cref="ArgumentException">The zone offers no view.</exception>
    public static OblivionPspWorldSceneResult Build(OblivionPspZoneModelParts parts, IWorldSceneContentProvider content)
    {
        ArgumentNullException.ThrowIfNull(parts);
        return Build(parts.Zone, content, parts.Instances);
    }

    /// <summary>
    ///     Builds a zone's framing scene (see the type remarks): instance 0 alone, no geometry read; what a catalog
    ///     thumbnail names its capture by, never what it draws.
    /// </summary>
    /// <param name="zone">The zone, which offers a view.</param>
    /// <param name="content">The provider that resolves instance 0's model key.</param>
    /// <returns>The scene and its start, with no placement instance.</returns>
    /// <exception cref="ArgumentException">The zone offers no view.</exception>
    public static OblivionPspWorldSceneResult BuildFraming(OblivionPspWorldZone zone, IWorldSceneContentProvider content)
    {
        return Build(zone, content, []);
    }

    /// <summary>
    ///     A zone's frame clear as the document's screen background (see the type remarks): its
    ///     <see cref="OblivionPspWorldZone.ClearColor" />, with an Inspection summary naming where the color comes from and
    ///     whether the zone's sky dome covers it in the game; null when the zone's command 6 does not read.
    /// </summary>
    /// <param name="zone">The zone.</param>
    /// <returns>The background, or null.</returns>
    public static ClassicSolidScreenBackground? FrameClear(OblivionPspWorldZone zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        if (zone.ClearColor is not { } color)
        {
            return null;
        }

        var culture = CultureInfo.InvariantCulture;
        var source = zone.ClearColorIsDefault
            ? "the CZone set-up's default 0, 0, 0, 0 (0x87D74): the zone carries no command 6"
            : string.Create(culture,
                $"CZone command {OblivionPspWorldZone.ClearColorCommand}'s red, green and blue, its alpha ignored");
        var dome = zone.Entities.Any(static entity => entity.ClassName == OblivionPspPlacementRules.SkyDomeClass)
            ? "; the zone's CSkyDome draws over it first (the sky path 0x62474, camera-centered)"
            : string.Empty;
        return new ClassicSolidScreenBackground(color.Red, color.Green, color.Blue, string.Create(culture,
            $"({color.Red}, {color.Green}, {color.Blue}), the zone's frame clear, which the camera controller clears the " +
            $"3D view to every frame (0x21162C, the color copied from zone+0x154 by 0x626C8): ") + source +
            "; the clear path read in the 2007-1-31 EBOOT, the command 6 handler also located in 2006-11-21, 2007-1-11 " +
            "and 2007-2-1; Open in 2006-6-9 and 2007-4-27, where the same reading is Assumed" + dome);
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
                    OblivionPspWorldFrame.Facing(matrix.At), eye, camera is not null) { NominalEye = zone.NominalEye };
            }
        }

        if (spawners.FirstOrDefault() is { Matrix: { } first } spawner)
        {
            return new OblivionPspWorldStart(OblivionPspWorldStartKind.FirstSpawner, spawner.Ordinal, spawner.Name,
                first.Position, OblivionPspWorldFrame.Facing(first.At), eye, camera is not null)
                { NominalEye = zone.NominalEye };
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

    private static OblivionPspWorldSceneResult Build(OblivionPspWorldZone zone, IWorldSceneContentProvider content,
        IReadOnlyList<OblivionPspPlacementInstance> placements)
    {
        ArgumentNullException.ThrowIfNull(zone);
        ArgumentNullException.ThrowIfNull(content);
        if (!zone.HasView || zone.World is not { } world)
        {
            throw new ArgumentException("The zone offers no scene: " + zone.Refusal, nameof(zone));
        }

        var id = OblivionPspWorldIds.Zone(zone.EntryName);
        var start = Start(zone);
        var instances = new List<WorldSceneInstance>(placements.Count + 1)
        {
            new(OblivionPspWorldLegend.GeometryElement, OblivionPspWorldIds.World(zone.EntryName), Matrix4x4.Identity)
        };
        instances.AddRange(placements.Select(static placement => new WorldSceneInstance(placement.ElementId,
            placement.ModelKey, placement.Transform, placement.LocalBounds)));
        // The January 31 executable takes the tangent of half the authored horizontal angle, then divides it by
        // the selected aspect ratio. Use its widescreen setting for the PSP view.
        var verticalFieldOfView = zone.CameraHorizontalFieldOfViewDegrees is { } horizontal
            ? (float)(2.0 * Math.Atan(Math.Tan(horizontal * Math.PI / 360.0) / WidescreenAspectRatio))
            : 0;
        var pitch = zone.CameraStartPitchDegrees * (MathF.PI / 180f);
        var look = start.Forward * MathF.Cos(pitch) + OblivionPspWorldFrame.WorldUp * MathF.Sin(pitch);
        var document = new WorldSceneDocument(OblivionPspWorldFrame.Coordinates(id), OblivionPspWorldFrame.WorldUp,
            OblivionPspWorldFrame.DocumentUnits, Bounds(world, start))
        {
            Instances = instances,
            StartPose = start.Kind == OblivionPspWorldStartKind.Overview
                ? null
                : new CameraPose(start.Eye, look, OblivionPspWorldFrame.WorldUp),
            VerticalFieldOfViewRadians = verticalFieldOfView > 0 ? verticalFieldOfView : null,
            Content = content,
            MotionOptions = WalkOptions(start.EyeHeight),
            ScreenBackground = FrameClear(zone)
        };
        return new OblivionPspWorldSceneResult(document, zone, start, placements);
    }
}
