using System.Numerics;
using BethesdaMultitool.Core.Formats.VanBuren;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.VanBuren;

/// <summary>A placed object that the 3D view draws.</summary>
/// <param name="Entity">Its place in the map's list of entities.</param>
/// <param name="Model">Its template's model.</param>
/// <param name="Key">What names it in the install (<see cref="VanBurenWorldPlacedModel.Key" />).</param>
/// <param name="Bounds">Its box, in the 3D view's axes.</param>
internal readonly record struct VanBurenWorldObject(int Entity, string Model, string Key, Bounds3 Bounds);

/// <summary>A level's 3D scene.</summary>
/// <param name="Document">The scene as the viewer takes it.</param>
/// <param name="Level">The level.</param>
/// <param name="Objects">The placed objects it draws.</param>
internal sealed record VanBurenWorldSceneResult(
    WorldSceneDocument Document,
    VanBurenWorldLevel Level,
    IReadOnlyList<VanBurenWorldObject> Objects);

/// <summary>Builds a level's 3D scene: its geometry, its placed objects and where the view opens.</summary>
/// <remarks>
///     <para>
///         <b>Objects.</b> An entity's template names its model. Its stored rotation is yaw about Y, pitch about X and
///         roll about Z, in radians, as <c>F3.exe</c> builds it (<c>0x47272B</c>, the matrix of
///         <c>D3DXMatrixRotationYawPitchRoll</c>); the position follows and nothing is scaled. People and creatures
///         are dressed and armed and stand as at the first frame of their idle animation
///         (<see cref="VanBurenFigureBuilder" />); the view does not move them.
///     </para>
///     <para>
///         <b>Opening view.</b> The game's camera as a map resets it (<c>0x586830</c>): north up the screen, looking
///         38.5 degrees down at the first entry point, within the rectangle the map allows its target. The game stands
///         350 units away behind a lens of 10.5 degrees; this view is free to fly and walk, so it keeps the viewer's
///         own lens and stands where that lens shows the same height of ground, 64 units.
///     </para>
///     <para>
///         <b>Around the level</b> the game clears the picture to 0xFF000100 (<c>0x4C01C8</c>), and no map of the build
///         has fog.
///     </para>
/// </remarks>
internal static class VanBurenWorldSceneBuilder
{
    /// <summary>How far the game's camera looks down when a map opens, in degrees.</summary>
    public const float CameraElevationDegrees = 38.5f;

    /// <summary>How far the game's camera stands from its target, in world units.</summary>
    public const float CameraDistance = 350;

    /// <summary>The game's lens from top to bottom when a map opens, in degrees.</summary>
    public const float CameraFieldOfViewDegrees = 10.5f;

    /// <summary>The eye height of somebody who walks the level: a little under the human model's 6.05 units.</summary>
    public const float EyeHeight = 5.5f;

    /// <summary>What the picture is cleared to.</summary>
    public static ClassicSolidScreenBackground Background { get; } = new(0, 1, 0,
        "(0, 1, 0), the game's clear color (F3.exe, 0x4C01C8)");

    /// <summary>Builds the scene of a level.</summary>
    /// <param name="level">The level, which has a scene.</param>
    /// <param name="objects">Its placed objects that have a model.</param>
    /// <param name="content">What resolves the scene's model keys.</param>
    /// <returns>The scene.</returns>
    /// <exception cref="ArgumentException">The level has no scene.</exception>
    public static VanBurenWorldSceneResult Build(VanBurenWorldLevel level, IReadOnlyList<VanBurenWorldObject> objects,
        IWorldSceneContentProvider content)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(content);
        if (level.Scene is not { } scene)
        {
            throw new ArgumentException(level.File.Stem + " has no scene to draw.", nameof(level));
        }

        var instances = new List<WorldSceneInstance>(objects.Count + 1)
        {
            new(VanBurenWorldLegend.SceneElement, level.EntryId, Matrix4x4.Identity)
        };
        foreach (var placed in objects)
        {
            var entity = level.Map!.Entities[placed.Entity];
            instances.Add(new WorldSceneInstance(
                VanBurenWorldLegend.Element(VanBurenWorldLegend.EntityFamily, placed.Entity),
                VanBurenWorldIds.Object(level.File.Stem, placed.Key,
                    level.LightsOn(placed.Entity).Count > 0 ? placed.Entity : null),
                Transform(entity.Position, entity.Rotation), placed.Bounds));
        }

        var bounds = new Bounds3(VanBurenWorldFrame.ToScene(scene.Minimum), VanBurenWorldFrame.ToScene(scene.Maximum));
        var unitScale = (float)(1 / (VanBurenWorldFrame.MetersPerUnit * WorldSceneCameraPlan.ReferenceUnitsPerMeter));
        var document = new WorldSceneDocument(VanBurenWorldFrame.Coordinates(level.EntryId), VanBurenWorldFrame.WorldUp,
            VanBurenWorldFrame.DocumentUnits, bounds)
        {
            Instances = instances,
            StartPose = StartPose(Target(level.Map, bounds)),
            Content = content,
            MotionOptions = new CameraMotionOptions(VanBurenWorldFrame.WorldUp, unitScale,
                eyeHeight: EyeHeight / unitScale),
            ScreenBackground = Background
        };
        return new VanBurenWorldSceneResult(document, level, objects);
    }

    /// <summary>Where an entity's model stands in the 3D view.</summary>
    /// <param name="position">The stored position.</param>
    /// <param name="rotation">The stored turns about Y, X and Z, in radians.</param>
    /// <returns>The transform of the model's points in the 3D view's axes.</returns>
    public static Matrix4x4 Transform(VanBurenVector3 position, VanBurenVector3 rotation)
    {
        // Exchanging Y and Z is its own inverse: back to the stored axes, the game's turns, and over again.
        var exchange = new Matrix4x4(1, 0, 0, 0, 0, 0, 1, 0, 0, 1, 0, 0, 0, 0, 0, 1);
        return exchange * Place(position, rotation) * exchange;
    }

    /// <summary>Where an entity's model stands in the stored frame.</summary>
    /// <param name="position">The stored position.</param>
    /// <param name="rotation">The stored turns about Y, X and Z, in radians.</param>
    /// <returns>The transform of the model's stored points.</returns>
    public static Matrix4x4 Place(VanBurenVector3 position, VanBurenVector3 rotation)
    {
        var turned = Matrix4x4.CreateFromYawPitchRoll(rotation.X, rotation.Y, rotation.Z);
        turned.Translation = new Vector3(position.X, position.Y, position.Z);
        return turned;
    }

    /// <summary>The box of a model's triangles, in the 3D view's axes.</summary>
    /// <param name="meshes">Its meshes, which hold a triangle.</param>
    /// <returns>The box.</returns>
    public static Bounds3 Bounds(IReadOnlyList<VanBurenB3DMesh> meshes)
    {
        ArgumentNullException.ThrowIfNull(meshes);
        var minimum = new Vector3(float.MaxValue);
        var maximum = new Vector3(float.MinValue);
        foreach (var mesh in meshes)
        {
            foreach (var index in mesh.Groups.SelectMany(static group => group.Indices))
            {
                var point = VanBurenWorldFrame.ToScene(mesh.Vertices[index].Position);
                minimum = Vector3.Min(minimum, point);
                maximum = Vector3.Max(maximum, point);
            }
        }

        return new Bounds3(minimum, maximum);
    }

    /// <summary>What the opening view looks at, in the 3D view's axes.</summary>
    /// <param name="map">The level's map, or null.</param>
    /// <param name="bounds">The scene's box.</param>
    /// <returns>The first entry point that is set, else the middle of the floor, within the map's limits.</returns>
    public static Vector3 Target(VanBurenMapFile? map, Bounds3 bounds)
    {
        var entry = map?.EntryPoints.FirstOrDefault(static point => point.Position != default).Position ?? default;
        var target = entry == default
            ? new Vector3(bounds.Center.X, bounds.Center.Y, bounds.Minimum.Z)
            : VanBurenWorldFrame.ToScene(new Vector3(entry.X, entry.Y, entry.Z));
        if (map?.CameraConstraints is [var left, var top, var right, var bottom] && left <= right && bottom <= top)
        {
            target.X = Math.Clamp(target.X, left, right);
            target.Y = Math.Clamp(target.Y, bottom, top);
        }

        return target;
    }

    /// <summary>The game's opening view of a target, as near as the viewer's wider lens needs to be.</summary>
    /// <param name="target">The target.</param>
    /// <returns>The pose.</returns>
    public static CameraPose StartPose(Vector3 target)
    {
        var (sine, cosine) = MathF.SinCos(float.DegreesToRadians(CameraElevationDegrees));
        var distance = CameraDistance * MathF.Tan(float.DegreesToRadians(CameraFieldOfViewDegrees) / 2) /
                       MathF.Tan(WorldSceneCameraPlan.FieldOfViewRadians / 2);
        var forward = new Vector3(0, cosine, -sine);
        return new CameraPose(target - forward * distance, forward, VanBurenWorldFrame.WorldUp);
    }
}
