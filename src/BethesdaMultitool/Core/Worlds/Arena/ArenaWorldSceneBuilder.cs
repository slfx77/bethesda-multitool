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
///         start x and z into the player's position (0000:E90B); a random dungeon level's start point is its arrival south
///         of its up stair (0000:2978). MHDR stores no heading, so the camera faces the compass heading with the longest run
///         of open voxels from the start voxel, north on a tie (then east, south, west): a presentation default that keeps
///         the view off the wall a city gate or a cell puts beside the start point (north alone opened Shornhelm and
///         START.MIF 240 units from a wall, 2026-10-09). A level without a start point opens at the open voxel nearest its
///         center (ties broken by row, then column), facing the same way. The ground there is the one an eye 60 above the
///         base floor stands on, as the game enters a level (a platform whose bottom is at or below that eye, else the
///         floor).
///     </para>
///     <para>
///         <b>Never in water</b> (owner ruling 2026-10-14). An open voxel (<see cref="ArenaVoxelCollision.IsOpen" />) is
///         never a chasm, so the fallback above never opens in water, lava or a dry pit; and a start point whose voxel is a
///         chasm opens instead at the open voxel nearest that voxel (ties broken by row, then column), facing the same way.
///         That is a presentation rule, not the game's (0000:E90B copies the start point with no floor test), and it moves
///         no retail start: measured 2026-10-14 (<c>TestOutput/small-calls-20261014/receipts</c>), the first set start point
///         of each of the 119 retail maps that carry one, the position ACD.EXE v1.07 holds after building each of the 257
///         cities (emulated; MHDR start point 0 of its skeleton, the point used here), and the arrival cell of all 32
///         <c>RANDOM1.MIF</c> chunks, loose and archived, stand on a floor.
///     </para>
///     <para>
///         <b>Walk</b> (B7b, 2026-10-10; walk masks, 2026-10-13; walker state, plan F1): where the walker goes is ACD.EXE's
///         rule (<see cref="ArenaVoxelCollision" />: the body grid with each kind's mask, so a transparent wall blocks only
///         without bit 0x100, an edge plate only with it, a diagonal as its band and a collider flat as its diamond; the
///         48-unit step with the ceiling test, 108 in the wilderness, walking under a platform whose bottom is above the eye;
///         FLOR below an eye of 60, so a swimmer stays in its pool, swims under walls and climbs out facing an edge; the eye
///         target, the climb's rise and the hover kept per walker in <see cref="ArenaWalkerState" />, which the Shared camera
///         carries), with the approximations it states (doors passable; the rim at the floor), and how fast it moves, jumps
///         and falls are stated choices (<see cref="ArenaWalkMotion" />).
///     </para>
///     <para>
///         Flats (slice B11) are part of the geometry: the scene readers draw each as a camera-plane billboard in the
///         level's model document, in the default day, clear state, through the same .INF the voxel faces resolve
///         through (a generated city's or wilderness window's climate and weather .INF). The instance's bounds stay the
///         walk collision's, which a tall flat may rise above (NOAK2.IMG at x4 stands 592 units, 4.6 voxels); the walk collision
///         blocks a MAP1 flat with F bit 0 as the game's diamond, through the same .INF. Not modeled: lights, fog and
///         the chasm surfaces' animation (the scene readers draw frame 0), as the scene readers state.
///     </para>
///     <para>
///         <b>Background.</b> A generated city's or wilderness window's scene declares ACD.EXE's exterior background as its
///         screen background (<see cref="ArenaSkyBackground" />, docs/formats/arena-acd-exe-exterior-sky-20261026.md): the
///         water below the horizon and the sky above it, the exterior's frame clear, drawn behind every voxel. Every other
///         level keeps the viewer's clear color, and <see cref="ArenaWorldSceneResult.SkyReason" /> says why.
///     </para>
/// </remarks>
internal static class ArenaWorldSceneBuilder
{
    /// <summary>How far a start heading's open run is counted, in voxels; a street or a hall that long is open enough.</summary>
    private const int HeadingRunLimit = 32;

    /// <summary>Builds the scene of a loaded level.</summary>
    /// <param name="level">The level.</param>
    /// <param name="content">The provider that resolves the instance's model key.</param>
    /// <param name="sky">The level's exterior background, or null to keep the viewer's clear color.</param>
    /// <returns>The scene document.</returns>
    public static WorldSceneDocument Build(ArenaWorldLevel level, IWorldSceneContentProvider content,
        ArenaSkyRenderer? sky = null)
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
            MotionOptions = ArenaWalkMotion.Options,
            ScreenBackground = sky is null ? null : new ArenaSkyBackground(sky)
        };
    }

    /// <summary>
    ///     The walk collision of a level, through the .INF the scene readers texture it with: its heights, and its @FLATS and
    ///     ITEM table for the flats that collide (a map level's MAP2 chunk decides the day lamp swap, as for the drawn flats).
    /// </summary>
    /// <param name="level">The level.</param>
    /// <returns>The collision.</returns>
    public static ArenaVoxelCollision Collision(ArenaWorldLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        return new ArenaVoxelCollision(level.Planes, level.Kind, level.Textures ?? ArenaSceneInf.EmptyTextures(),
            waterLines: level.WaterLines, inf: level.Inf, map2Chunk: level.MifLevel is { Map2.Length: > 0 });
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
            if (ArenaWorldFrame.TryGetVoxel(planes.Width, planes.Depth, x, z, out var column, out var row) &&
                collision.FloorAt(column, row) is < 0f)
            {
                // Never open in water (owner ruling 2026-10-14): a start point in a chasm, which no retail start is,
                // opens at the open voxel nearest it instead.
                (x, z) = VoxelCenter(planes.Width,
                    NearestOpenVoxel(collision, planes.Width, planes.Depth, column, row, (column, row)));
            }
        }
        else
        {
            (x, z) = VoxelCenter(planes.Width, NearestOpenVoxel(collision, planes.Width, planes.Depth,
                (planes.Width - 1) / 2.0, (planes.Depth - 1) / 2.0, (planes.Width / 2, planes.Depth / 2)));
        }

        // The game enters a level with the eye 60 above the base floor (0000:A24A) and takes its target from there
        // (0000:F9C4): a platform there whose bottom is at or below that eye is stood on, one above it walked under.
        var ground = collision.Ground(x, z, ArenaVoxelCollision.EyeHeight) ?? 0f;
        var heading = ArenaWorldFrame.TryGetVoxel(planes.Width, planes.Depth, x, z, out var startColumn, out var startRow)
            ? OpenestHeading(collision, startColumn, startRow)
            : ArenaWorldFrame.NorthHeading;
        return new CameraPose(new Vector3(x, ground + ArenaVoxelCollision.EyeHeight, z),
            ArenaWorldFrame.HeadingForward(heading), ArenaWorldFrame.WorldUp);
    }

    /// <summary>
    ///     The compass heading with the longest run of open voxels from a voxel, counted up to
    ///     <see cref="HeadingRunLimit" />; north on a tie, then east, south and west.
    /// </summary>
    /// <param name="collision">The level's collision.</param>
    /// <param name="column">The start voxel's column (column 0 is the east edge).</param>
    /// <param name="row">The start voxel's row (row 0 is the north edge).</param>
    /// <returns>The heading, in the game's 512 steps per turn (<see cref="ArenaWorldFrame" />).</returns>
    private static int OpenestHeading(ArenaVoxelCollision collision, int column, int row)
    {
        // (heading, column step, row step): north 0x100 is row - 1, east 0x180 column - 1, south 0 row + 1, west 0x80
        // column + 1, as ArenaWorldFrame maps headings and voxels.
        ReadOnlySpan<(int Heading, int Column, int Row)> directions =
        [
            (ArenaWorldFrame.NorthHeading, 0, -1), (0x180, -1, 0), (0, 0, 1), (0x80, 1, 0)
        ];
        var best = ArenaWorldFrame.NorthHeading;
        var bestRun = -1;
        foreach (var (heading, columnStep, rowStep) in directions)
        {
            var run = 0;
            while (run < HeadingRunLimit &&
                   collision.IsOpen(column + columnStep * (run + 1), row + rowStep * (run + 1)))
            {
                run++;
            }

            if (run > bestRun)
            {
                (best, bestRun) = (heading, run);
            }
        }

        return best;
    }

    /// <summary>The document (X, Z) of a voxel's center.</summary>
    private static (float X, float Z) VoxelCenter(int width, (int Column, int Row) voxel)
    {
        var center = ArenaWorldFrame.VoxelCenter(width, voxel.Column, voxel.Row);
        return ((float)center.X, (float)center.Y);
    }

    /// <summary>
    ///     The open voxel (<see cref="ArenaVoxelCollision.IsOpen" />, never a chasm) nearest a voxel position, ties broken by
    ///     row, then column; <paramref name="fallback" /> when no voxel is open.
    /// </summary>
    private static (int Column, int Row) NearestOpenVoxel(ArenaVoxelCollision collision, int width, int depth,
        double targetColumn, double targetRow, (int Column, int Row) fallback)
    {
        var best = fallback;
        var bestDistance = double.PositiveInfinity;
        for (var row = 0; row < depth; row++)
        {
            for (var column = 0; column < width; column++)
            {
                if (!collision.IsOpen(column, row))
                {
                    continue;
                }

                var distance = (column - targetColumn) * (column - targetColumn) +
                               (row - targetRow) * (row - targetRow);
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

/// <summary>An Arena scene and its background: the sky the document declares, or why it declares none.</summary>
/// <param name="Document">The scene document.</param>
/// <param name="Sky">The exterior background the document's screen background draws, or null.</param>
/// <param name="SkyReason">Why there is no background, or null.</param>
internal sealed record ArenaWorldSceneResult(WorldSceneDocument Document, ArenaSkyRenderer? Sky, string? SkyReason)
{
    /// <summary>
    ///     Says what the scene's lighting is when asked: from the model the source read for it
    ///     (<see cref="ArenaPaletteLightEnvironment.Describe(Slfx77.Multitool.Core.Models.ModelDocument)" />), else what is
    ///     expected before the read; null when the source does not say.
    /// </summary>
    public Func<string>? LightingSource { get; init; }

    /// <summary>What the scene's lighting is now (<see cref="LightingSource" />), or null when the source did not say.</summary>
    public string? Lighting => LightingSource?.Invoke();
}
