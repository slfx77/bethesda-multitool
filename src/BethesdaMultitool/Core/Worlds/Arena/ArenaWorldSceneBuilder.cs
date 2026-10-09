using System.Numerics;
using BethesdaMultitool.Core.Modeling.Scene.Arena;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Arena;

/// <summary>
///     Builds the scene document of one Arena level: its frame (shared with its map), one instance of the level's voxel
///     geometry, the start pose and the walk collision. The geometry itself is the <c>ModelDocument</c> the Arena scene
///     readers build (owner ruling D2), which the content provider loads by the instance's model key, the document
///     identity, when a view first needs it.
/// </summary>
/// <remarks>
///     <para>
///         <b>Frame.</b> <see cref="ArenaWorldFrame" />: the scene readers' document frame (native units, +X east, +Y up,
///         +Z south), so the one instance is placed with the identity transform. Units: <see cref="ArenaSceneUnits.Units" />,
///         1/64 m per native unit, Assumed (2 m per voxel; RE-5 pending), the readers' own statement.
///     </para>
///     <para>
///         <b>Start pose.</b> The eye stands <see cref="ArenaVoxelCollision.EyeHeight" /> above the ground under the level's
///         first set MHDR start point (a map's starting level, or a generated city's skeleton map), as the loader puts MHDR
///         start x and z into the player's position (0000:E90B). MHDR stores no heading, so the camera faces north
///         (heading 0x100), the direction the map shows up: a presentation default. A level without a start point opens at the
///         open voxel nearest its center (ties broken by row, then column), also facing north.
///     </para>
///     <para>
///         Flats (slice B11) are part of the geometry: the scene readers draw each as a camera-plane billboard in the
///         level's model document, in the default day, clear state, through the same .INF the voxel faces resolve
///         through (a generated city's or wilderness window's climate and weather .INF). The instance's bounds stay the
///         walk collision's, which a tall flat may rise above (NOAK2.IMG at x4 stands 592 units, 4.6 voxels); the walk collision
///         does not block on F bit 0. Not modeled: lights, the sky, fog and animated chasm surfaces, as the scene readers
///         state.
///     </para>
/// </remarks>
internal static class ArenaWorldSceneBuilder
{
    /// <summary>
    ///     Arena's walk metrics in its own units: the eye 60 native units above the floor (A.EXE stores 0x3C at C3D2 when
    ///     the player stands, 0000:A24A and 0000:A287, v1.07); every other constant is the Shared default unscaled,
    ///     Arena's 128 units per voxel being close to Bethesda's 128 per 6 feet (step, speeds and jump are not traced).
    /// </summary>
    private static readonly CameraMotionOptions WalkMotion =
        new(ArenaWorldFrame.WorldUp, eyeHeight: ArenaVoxelCollision.DefaultEyeHeight);

    /// <summary>Builds the scene of a loaded level.</summary>
    /// <param name="level">The level.</param>
    /// <param name="content">The provider that resolves the instance's model key.</param>
    /// <returns>The scene document.</returns>
    public static WorldSceneDocument Build(ArenaWorldLevel level, IWorldSceneContentProvider content)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(content);
        var collision = Collision(level);
        var bounds = collision.Bounds;
        var geometry = new WorldSceneInstance(ArenaWorldLegend.GeometryElement, level.Document.Id, Matrix4x4.Identity,
            bounds);
        return new WorldSceneDocument(ArenaWorldFrame.Coordinates(level.Document.Id), ArenaWorldFrame.WorldUp,
            ArenaSceneUnits.Units, bounds)
        {
            Instances = [geometry],
            StartPose = StartPose(level, collision),
            Collision = collision,
            Content = content,
            MotionOptions = WalkMotion
        };
    }

    /// <summary>The walk collision of a level, through the .INF the scene readers texture it with.</summary>
    /// <param name="level">The level.</param>
    /// <returns>The collision.</returns>
    public static ArenaVoxelCollision Collision(ArenaWorldLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        return new ArenaVoxelCollision(level.Planes, level.Kind, level.Textures ?? ArenaSceneInf.EmptyTextures());
    }

    /// <summary>The start pose (see the type remarks).</summary>
    /// <param name="level">The level.</param>
    /// <param name="collision">The level's collision.</param>
    /// <returns>The pose.</returns>
    public static CameraPose StartPose(ArenaWorldLevel level, ArenaVoxelCollision collision)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(collision);
        var planes = level.Planes;
        float x, z;
        var start = level.StartPoints.FirstOrDefault(static point => !point.IsUnset);
        if (!start.IsUnset)
        {
            var point = ArenaWorldFrame.FromNative(planes.Width, start.X, start.Y);
            (x, z) = ((float)point.X, (float)point.Y);
        }
        else
        {
            var (column, row) = NearestOpenVoxel(collision, planes.Width, planes.Depth);
            var center = ArenaWorldFrame.VoxelCenter(planes.Width, column, row);
            (x, z) = ((float)center.X, (float)center.Y);
        }

        var ground = collision.Ground(x, z, collision.WallHeight) ?? 0f;
        return new CameraPose(new Vector3(x, ground + collision.EyeHeight, z),
            ArenaWorldFrame.HeadingForward(ArenaWorldFrame.NorthHeading), ArenaWorldFrame.WorldUp);
    }

    /// <summary>The open voxel nearest the level's center, or the center voxel when none is open.</summary>
    private static (int Column, int Row) NearestOpenVoxel(ArenaVoxelCollision collision, int width, int depth)
    {
        var centerColumn = (width - 1) / 2.0;
        var centerRow = (depth - 1) / 2.0;
        var best = (Column: width / 2, Row: depth / 2);
        var bestDistance = double.PositiveInfinity;
        for (var row = 0; row < depth; row++)
        {
            for (var column = 0; column < width; column++)
            {
                if (!collision.IsOpen(column, row))
                {
                    continue;
                }

                var distance = (column - centerColumn) * (column - centerColumn) +
                               (row - centerRow) * (row - centerRow);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = (column, row);
                }
            }
        }

        return best;
    }
}
