using System.Globalization;
using Slfx77.Multitool.Core.Models.Composition;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The memory pre-pass of the RMB exterior scene (cut-2 SCENE-3D plan, slice S4): the RDB scene's estimate
///     (<see cref="DaggerfallSceneMemory.Estimate" />, its per-record bounds and its fail-closed maxima) fed from an RMB
///     block's own counts, read from the block records alone before any companion is read.
/// </summary>
/// <remarks>
///     <para>
///         Counted (each an upper bound on what the read loads), under FALL.EXE's flat rules for the scene's climate set
///         (<see cref="DaggerfallRmbSceneFlatPlan" />): the distinct numbered ARCH3D ids the sub-block exterior models and
///         the block's own models name; the distinct TEXTURE files and (file, record) sprites the DRAWN flats name, the
///         block's own flats (after the nature remap) and the scenery flats of the ground grid in one store and the
///         sub-block flats in a second (RE-31: those are drawn by another rule), whose palette is charged as one more
///         TEXTURE file; the ground, when any placed block has a drawable tile, as one more TEXTURE file (the ground set
///         and its palette; a retail ground set is 260,762 bytes), one more sprite (its pixel budget: 56 records of 64 x 64
///         fit the 4 MiB allowance) and one placement; and those placements. A block whose ground the stamp shifts one row
///         south (<see cref="DaggerfallRmbScenePlacedBlock.GroundShifted" />) counts the tiles and scenery of its stamped
///         window, its RMB row 15 dropped. Editor markers and skipped texture words load nothing; a person object (B5) is a
///         drawn block flat of its own texture and counts as one. FLATS.CFG, which the scene reads only when it holds a
///         person, is not counted (Assumed: one small table, 8,738 retail bytes, under its own 64 KiB bound).
///     </para>
///     <para>
///         Measured over the 920 retail blocks under the default climate set (receipt
///         <c>TestOutput/daggerfall-rmb-re31-20261008/receipts/re31_census.json</c>; with the person objects drawn, B12, the
///         15 blocks holding persons rise but no maximum moves): at most 142 placements, 61 distinct
///         meshes, 31 distinct sprites and 10 TEXTURE files in one block, all far below the enforced 4,096, 1,024 and 512;
///         a location of many blocks can exceed the composer's 4,096 placements and is then refused before companion
///         loading.
///     </para>
/// </remarks>
internal static class DaggerfallRmbSceneMemory
{
    /// <summary>Counts what the placed blocks will load under the default climate set (see the type remarks).</summary>
    /// <param name="placed">Every placed block (a location's cells, or the one block read alone).</param>
    /// <param name="blocksAreTheSource">True when the one block is the item itself, so its bytes are not counted twice.</param>
    /// <param name="cancellationToken">Cancels counting.</param>
    /// <returns>The pre-pass counts.</returns>
    /// <exception cref="NotSupportedException">The scene exceeds the composer's placements or an enforced count.</exception>
    public static DaggerfallScenePrePass Measure(IReadOnlyList<DaggerfallRmbScenePlacedBlock> placed,
        bool blocksAreTheSource, CancellationToken cancellationToken = default)
    {
        return Count(placed, blocksAreTheSource, DaggerfallRmbClimate.Default, cancellationToken).Totals;
    }

    /// <summary>Counts what the placed blocks will load under a climate set (see the type remarks).</summary>
    /// <param name="placed">Every placed block (a location's cells, or the one block read alone).</param>
    /// <param name="blocksAreTheSource">True when the one block is the item itself, so its bytes are not counted twice.</param>
    /// <param name="climate">The scene's climate set (the nature remap, the scenery's nature set).</param>
    /// <param name="cancellationToken">Cancels counting.</param>
    /// <returns>The pre-pass counts and the flat stores' TEXTURE files.</returns>
    /// <exception cref="NotSupportedException">The scene exceeds the composer's placements or an enforced count.</exception>
    public static DaggerfallRmbScenePrePass Count(IReadOnlyList<DaggerfallRmbScenePlacedBlock> placed,
        bool blocksAreTheSource, DaggerfallRmbClimate climate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(placed);
        ArgumentNullException.ThrowIfNull(climate);
        cancellationToken.ThrowIfCancellationRequested();
        var blocks = new HashSet<DaggerfallRmbSceneBlock>(ReferenceEqualityComparer.Instance);
        var meshes = new HashSet<uint>();
        var blockArchives = new HashSet<int>();
        var blockRecords = new HashSet<(int Archive, int Record)>();
        var subArchives = new HashSet<int>();
        var subRecords = new HashSet<(int Archive, int Record)>();
        long placements = 0;
        var ground = 0;
        foreach (var cell in placed)
        {
            cancellationToken.ThrowIfCancellationRequested();
            blocks.Add(cell.Block);
            if (ground == 0 && DaggerfallRmbSceneGround.DrawnTileCount(cell.Block.Block, cell.GroundShifted) > 0)
            {
                ground = 1;
            }

            var scenery = cell.Block.Block.GroundScenery;
            for (var index = 0; index < scenery.Count; index++)
            {
                var raw = scenery[index].Raw;
                if (!DaggerfallRmbSceneGround.IsScenery(raw) ||
                    DaggerfallRmbSceneGround.StampedVertex(index, cell.GroundShifted) < 0)
                {
                    continue;
                }

                blockArchives.Add(climate.NatureArchive);
                blockRecords.Add((climate.NatureArchive, DaggerfallRmbSceneGround.SceneryRecord(raw)));
                placements++;
            }

            foreach (var entry in cell.Block.Objects)
            {
                if (entry.Model is { } model)
                {
                    meshes.Add(model.ModelId);
                    placements++;
                    continue;
                }

                if (DaggerfallRmbSceneFlatPlan.Of(entry, climate) is not { IsDrawn: true } plan)
                {
                    continue;
                }

                var sub = entry.Kind == DaggerfallRmbSceneObjectKind.SubBlockFlat;
                (sub ? subArchives : blockArchives).Add(plan.Archive);
                (sub ? subRecords : blockRecords).Add((plan.Archive, plan.Record));
                placements++;
            }
        }

        placements += ground;
        var records = blockRecords.Count + subRecords.Count + ground;
        if (placements > ModelSceneComposer.MaximumPlacements)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"The scene places {placements} models and flats, more than the composer's {ModelSceneComposer.MaximumPlacements}; " +
                $"it is refused before companion loading (place each block's own document instead)."));
        }

        if (meshes.Count > DaggerfallSceneMemory.MaximumDistinctMeshes ||
            records > DaggerfallSceneMemory.MaximumDistinctFlatRecords)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"The scene names {meshes.Count} distinct meshes and {records} distinct flat sprites, above the " +
                $"enforced {DaggerfallSceneMemory.MaximumDistinctMeshes} and {DaggerfallSceneMemory.MaximumDistinctFlatRecords}; " +
                $"it is refused before companion loading."));
        }

        // The sub-block store reads its own palette, charged as one more TEXTURE file; the ground its set and palette.
        var archives = blockArchives.Count + (subArchives.Count > 0 ? subArchives.Count + 1 : 0) + ground;
        var blockBytes = blocksAreTheSource ? 0L : blocks.Sum(static block => (long)block.Bytes.Length);
        var totals = new DaggerfallScenePrePass(blocks.Count, blockBytes, meshes.Count, archives, records,
            (int)placements);
        return new DaggerfallRmbScenePrePass(totals, blockArchives.Count, subArchives.Count, ground == 1);
    }
}
