using System.Numerics;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>What a dungeon assembly produced, and what it could not resolve.</summary>
internal sealed record DaggerfallDungeonAssembly(
    IReadOnlyList<XnGineMeshInstance> Instances,
    int BlocksPlaced,
    int BlocksMissing,
    int Placed,
    IReadOnlyList<string> MissingBlockNames);

/// <summary>
///     Assembles a WHOLE dungeon — every <c>*.RDB</c> block laid out on its grid — rather than one
///     block at a time. Blocks are named through <see cref="DaggerfallDungeonBlockName" /> and their
///     interiors built by <see cref="DaggerfallRdbSceneAssembler" />.
///     <para>
///         ⚑ Retail carries 4,232 dungeons over 40,263 block references, and every one resolves, so
///         a dungeon always assembles whole. A dungeon is a sparse grid: each block records a signed
///         <c>X</c>/<c>Z</c> index and occupies <see cref="DaggerfallRdbBlock.UnitsPerBlock" /> units
///         on each side.
///     </para>
///     <para>
///         ⚑ <b>The grid offset is FALL.EXE's own: +2,048 X and +2,048 Z, nothing negated</b>
///         (rdb_parse_objects adds the MAPS.BSA slot's signed grid indices shifted left by 11 to an
///         object's X and Z, 0x366BF..0x3670B; RE-26, 2026-10-06). Every block transform here is in
///         that native frame (<see cref="DaggerfallRdbSceneAssembler.TransformFor" /> no longer
///         mirrors), and the GLB exporter maps the whole dungeon once by the proper half turn about X,
///         which is what turns the native <c>+Z * 2048</c> into the document's <c>-Z * 2048</c>.
///     </para>
///     <para>
///         ⛔ Until 2026-10-06 each block was mirrored (<c>z -> 2048 - z</c>) and this offset was
///         negated to match, <c>(2048 X, 0, -2048 Z)</c>: the same dungeon, written in the mirrored
///         frame the former exporter needed. Adding a NEGATED offset to the native blocks now would
///         reflect the grid and lay the dungeon out backwards, every block still internally correct.
///     </para>
/// </summary>
internal static class DaggerfallDungeonSceneAssembler
{
    /// <summary>Units a block occupies along each grid axis.</summary>
    public const int BlockGridUnits = DaggerfallRdbBlock.UnitsPerBlock;

    /// <summary>
    ///     Places every block of a dungeon.
    /// </summary>
    /// <param name="dungeonName">Name used to label the placed instances.</param>
    /// <param name="blocks">The dungeon's block references, from <c>MAPS.BSA</c>.</param>
    /// <param name="resolveBlock">Entry name (e.g. <c>N0000002.RDB</c>) → parsed block, or null.</param>
    /// <param name="resolveMesh">ARCH3D object id → mesh, or null when the archive has no record.</param>
    public static DaggerfallDungeonAssembly Assemble(
        string dungeonName,
        IEnumerable<DaggerfallDungeonBlock> blocks,
        Func<string, DaggerfallRdbBlock?> resolveBlock,
        Func<uint, XnGineTriangleMesh?> resolveMesh)
    {
        ArgumentNullException.ThrowIfNull(dungeonName);
        ArgumentNullException.ThrowIfNull(blocks);
        ArgumentNullException.ThrowIfNull(resolveBlock);
        ArgumentNullException.ThrowIfNull(resolveMesh);

        var instances = new List<XnGineMeshInstance>();
        var missing = new List<string>();
        var placedBlocks = 0;
        var placedObjects = 0;

        foreach (var reference in blocks)
        {
            var name = DaggerfallDungeonBlockName.Resolve(reference);
            var block = name is null ? null : resolveBlock(name);
            if (block is null)
            {
                if (name is not null && !missing.Contains(name))
                {
                    missing.Add(name);
                }

                continue;
            }

            var assembly = DaggerfallRdbSceneAssembler.Assemble(
                block.Name, block.ModelReferences, block.AllObjects, resolveMesh);
            placedBlocks++;
            placedObjects += assembly.Placed;

            var toGrid = GridOffset(reference);
            foreach (var instance in assembly.Instances)
            {
                instances.Add(instance with
                {
                    Transform = instance.Transform * toGrid,
                    Name = $"{dungeonName}_{reference.X}_{reference.Z}_{instance.Name}"
                });
            }
        }

        return new DaggerfallDungeonAssembly(instances, placedBlocks, missing.Count, placedObjects, missing);
    }

    /// <summary>
    ///     One block's offset on the dungeon grid, in the engine's native frame: the block's signed
    ///     X and Z indices times 2,048, neither negated (see the type remarks). It is applied AFTER
    ///     the block's own transform.
    /// </summary>
    public static Matrix4x4 GridOffset(DaggerfallDungeonBlock block)
    {
        return Matrix4x4.CreateTranslation(block.X * BlockGridUnits, 0, block.Z * BlockGridUnits);
    }
}
