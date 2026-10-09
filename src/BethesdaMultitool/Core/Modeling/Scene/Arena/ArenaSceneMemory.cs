using System.Globalization;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using Slfx77.Multitool.Core.Models.Export;

namespace BethesdaMultitool.Core.Modeling.Scene.Arena;

/// <summary>
///     The memory estimate of one Arena scene (cut-2 SCENE-3D plan, slice S5, "Memory"): a pre-pass reads only the map or
///     chunk, decodes its planes (at most 3 x 2 x width x depth bytes a level) and bounds the faces the voxel assembly can
///     build, so Shared's gate admits the item against what the scene can hold instead of the file's few kilobytes.
/// </summary>
/// <remarks>
///     <para>
///         The estimate (Shared <see cref="ModelMemoryEstimate" /> then requires max(4 GiB, 8 x source + companions +
///         2 GiB) available): source = the file's bytes + the decoded planes; companions =
///         <see cref="SceneCompanionAllowance" /> (the .INF files, images, flat sprites and PAL.COL one scene loads) +
///         <see cref="TextureWorkingAllowance" /> (the pixel budget the texture set enforces) +
///         <see cref="FlatWorkingAllowance" /> (the pixel budget the flat sprites enforce) + the face bound x
///         <see cref="BytesPerQuad" /> + the <see cref="BethesdaModelWorkflow.WriterWorkspaceBytes" /> writer workspace.
///     </para>
///     <para>
///         The face bound (<see cref="QuadBound" />) is an upper bound of what <see cref="ArenaSceneAssembler" /> emits per
///         voxel: 6 for the floor or chasm surface, its four pit walls and the ceiling; 5 for a solid wall, 6 for a raised
///         platform, 4 for a transparent wall, 2 for an edge wall, a door or a diagonal; and 4 a storey plus a top for MAP2;
///         and, since slice B11, 2 for each flat a MAP1 type-8 word or a FLOR low byte declares (its billboard node and
///         quad, charged as two quads).
///         Measured over the 726 retail levels before the flats were counted, the largest bound of one level is 179,366 quads. The charge per quad is
///         Assumed: the assembly's four vertices and six indices in growing lists, the document's four vertices and six
///         indices, and the copies Shared's collections make.
///     </para>
/// </remarks>
internal static class ArenaSceneMemory
{
    /// <summary>
    ///     The companion allowance of one scene: .INF files, images, the chasm surfaces and PAL.COL (Assumed; retail texture
    ///     maximum 24,576 bytes, WATERANI.RCI and LAVAANI.RCI 160,000 each).
    /// </summary>
    public const long SceneCompanionAllowance = 32L * 1024 * 1024;

    /// <summary>The scene-wide pixel preparation budget (459 retail voxel textures of 64 x 64 at 16 bytes a pixel is 30 MB).</summary>
    public const long TextureWorkingAllowance = 256L * 1024 * 1024;

    /// <summary>
    ///     The scene-wide pixel preparation budget of the flat sprites (slice B11): (16 + frames) bytes a texel and 4 KiB
    ///     each (Assumed; measured 2026-10-09, all 278 retail flat images at once need 24,966,311 bytes, the largest
    ///     SMITH.DFA, 115 x 116 x 9 frames, 337,596; their files total 1,345,728 bytes of the companion allowance).
    /// </summary>
    public const long FlatWorkingAllowance = 64L * 1024 * 1024;

    /// <summary>The bytes charged per quad of the face bound (Assumed).</summary>
    public const long BytesPerQuad = 1024;

    /// <summary>The upper bound of the quads the assembly builds for one level (see the type remarks).</summary>
    /// <param name="planes">The level's planes.</param>
    /// <returns>The bound.</returns>
    public static long QuadBound(ArenaLevelPlanes planes)
    {
        ArgumentNullException.ThrowIfNull(planes);
        long quads = 0;
        for (var row = 0; row < planes.Depth; row++)
        {
            for (var column = 0; column < planes.Width; column++)
            {
                quads += 6;
                quads += ArenaSceneAssembler.Classify(
                        ArenaLevelPlanes.At(planes.Map1, planes.Width, planes.Depth, column, row)) switch
                    {
                        ArenaVoxelKind.Wall => 5,
                        ArenaVoxelKind.RaisedPlatform => 6,
                        ArenaVoxelKind.TransparentWall => 4,
                        ArenaVoxelKind.Edge or ArenaVoxelKind.Door or ArenaVoxelKind.Diagonal => 2,
                        ArenaVoxelKind.Flat => 2,
                        _ => 0
                    };
                if ((ArenaLevelPlanes.At(planes.Floor, planes.Width, planes.Depth, column, row) & 0xFF) != 0)
                {
                    quads += 2;
                }

                var map2 = ArenaLevelPlanes.At(planes.Map2, planes.Width, planes.Depth, column, row);
                if (map2 != 0)
                {
                    quads += ArenaSceneAssembler.Map2Height(map2) * 4L + 1;
                }
            }
        }

        return quads;
    }

    /// <summary>The estimate of a source and the face bound of its levels.</summary>
    /// <param name="sourceBytes">The file's length.</param>
    /// <param name="planeBytes">The decoded planes' bytes.</param>
    /// <param name="quads">The face bound over every level.</param>
    /// <param name="levels">The levels.</param>
    /// <returns>The estimate the gate admits against.</returns>
    public static ModelMemoryEstimate Estimate(long sourceBytes, long planeBytes, long quads, int levels)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sourceBytes);
        ArgumentOutOfRangeException.ThrowIfNegative(planeBytes);
        ArgumentOutOfRangeException.ThrowIfNegative(quads);
        var companions = checked(SceneCompanionAllowance + TextureWorkingAllowance + FlatWorkingAllowance +
                                 quads * BytesPerQuad + BethesdaModelWorkflow.WriterWorkspaceBytes);
        return new ModelMemoryEstimate(checked(sourceBytes + planeBytes), companions, string.Create(
            CultureInfo.InvariantCulture,
            $"Arena scene pre-pass: {sourceBytes} source bytes + {planeBytes} decoded plane bytes over {levels} level(s); " +
            $"companions {SceneCompanionAllowance} .INF, image and palette bytes + {TextureWorkingAllowance} pixel " +
            $"budget + {FlatWorkingAllowance} flat pixel budget + {quads} quads (an upper bound of the voxel faces) x " +
            $"{BytesPerQuad} + " +
            $"{BethesdaModelWorkflow.WriterWorkspaceBytes} writer workspace; the read enforces the companion and pixel " +
            $"bounds"));
    }

    /// <summary>
    ///     Runs the pre-pass on an item when it is an Arena map (an MHDR header whose chunks tile it) or a chunk named
    ///     <c>*.RMD</c> that meets the RMD arithmetic; anything else answers false, and the caller's generic estimate applies
    ///     (the read then fails or declines on its own).
    /// </summary>
    /// <param name="item">The planned item.</param>
    /// <param name="estimate">The estimate, or null.</param>
    /// <param name="cancellationToken">Cancels before opening and between bounded reads.</param>
    /// <returns>True for a readable map or chunk.</returns>
    public static bool TryEstimate(ModelInputItem item, out ModelMemoryEstimate? estimate,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        cancellationToken.ThrowIfCancellationRequested();
        estimate = null;
        if (item.Source.Length is > ArenaSceneFormat.MaximumSourceBytes)
        {
            return false;
        }

        var name = Path.GetFileName(item.Source.Reference.Path);
        try
        {
            byte[] bytes;
            using (var stream = item.Source.OpenReadAsync(cancellationToken).AsTask().GetAwaiter().GetResult())
            {
                bytes = Bs6SceneModelReader.ReadBounded(stream, ArenaSceneFormat.MaximumSourceBytes, cancellationToken);
            }

            if (ArenaMifSceneSource.Walk(bytes) is { } walk && ArenaMifSceneSource.Refusal(walk) is null)
            {
                var map = ArenaMifSceneSource.Read(bytes, name, cancellationToken).Map;
                long quads = 0;
                foreach (var level in map.Levels)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    quads += QuadBound(ArenaLevelPlanes.FromMifLevel(level));
                }

                estimate = Estimate(bytes.Length, map.Levels.Count * 6L * map.Width * map.Depth, quads, map.Levels.Count);
                return true;
            }

            if (ArenaRmdSceneModelProbe.HasRmdName(name) &&
                ArenaRmdSceneSource.Measure(bytes, bytes.Length, out _) is not null)
            {
                var chunk = ArenaRmdSceneSource.Read(bytes, name, cancellationToken).Chunk;
                estimate = Estimate(bytes.Length, 3L * ArenaRmdFile.BytesPerLayer,
                    QuadBound(ArenaLevelPlanes.FromRmd(chunk)), 1);
                return true;
            }
        }
        catch (Exception error) when (error is IOException or NotSupportedException or UnauthorizedAccessException or
                                          InvalidDataException or ArgumentException)
        {
            return false;
        }

        return false;
    }
}
