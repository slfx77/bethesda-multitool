using System.Globalization;
using Slfx77.Multitool.Core.Models.Composition;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The memory pre-pass of the RMB exterior scene (cut-2 SCENE-3D plan, slice S4): the RDB scene's estimate
///     (<see cref="DaggerfallSceneMemory.Estimate" />, its per-record bounds and its fail-closed maxima) fed from an RMB
///     block's own counts, read from the block records alone before any companion is read.
/// </summary>
/// <remarks>
///     Counted (each an upper bound on what the read loads): the distinct numbered ARCH3D ids the sub-block exterior models
///     and the block's own models name; the distinct TEXTURE files and (file, record) sprites the block's own flats name;
///     and those placements (a sub-block's exterior flat is never resolved, so it loads nothing). Measured over the 920
///     retail blocks (receipt <c>rmb_census.json</c>): at most 110 placements, 61 distinct meshes, 29 distinct sprites and
///     9 TEXTURE files in one block, all far below the enforced 4,096, 1,024 and 512; a location of many blocks can exceed
///     the composer's 4,096 placements and is then refused before companion loading.
/// </remarks>
internal static class DaggerfallRmbSceneMemory
{
    /// <summary>Counts what the placed blocks will load (see the type remarks).</summary>
    /// <param name="placed">Every placed block (a location's cells, or the one block read alone).</param>
    /// <param name="blocksAreTheSource">True when the one block is the item itself, so its bytes are not counted twice.</param>
    /// <param name="cancellationToken">Cancels counting.</param>
    /// <returns>The pre-pass counts.</returns>
    /// <exception cref="NotSupportedException">The scene exceeds the composer's placements or an enforced count.</exception>
    public static DaggerfallScenePrePass Measure(IReadOnlyList<DaggerfallRmbScenePlacedBlock> placed,
        bool blocksAreTheSource, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(placed);
        cancellationToken.ThrowIfCancellationRequested();
        var blocks = new HashSet<DaggerfallRmbSceneBlock>(ReferenceEqualityComparer.Instance);
        var meshes = new HashSet<uint>();
        var archives = new HashSet<int>();
        var records = new HashSet<(int Archive, int Record)>();
        long placements = 0;
        foreach (var cell in placed)
        {
            cancellationToken.ThrowIfCancellationRequested();
            blocks.Add(cell.Block);
            foreach (var entry in cell.Block.Objects)
            {
                if (entry.Model is { } model)
                {
                    meshes.Add(model.ModelId);
                    placements++;
                }
                else if (entry is { Kind: DaggerfallRmbSceneObjectKind.MiscFlat, Flat: { } flat })
                {
                    archives.Add(flat.TextureArchive);
                    records.Add((flat.TextureArchive, flat.TextureRecord));
                    placements++;
                }
            }
        }

        if (placements > ModelSceneComposer.MaximumPlacements)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"The scene places {placements} models and flats, more than the composer's {ModelSceneComposer.MaximumPlacements}; " +
                $"it is refused before companion loading (place each block's own document instead)."));
        }

        if (meshes.Count > DaggerfallSceneMemory.MaximumDistinctMeshes ||
            records.Count > DaggerfallSceneMemory.MaximumDistinctFlatRecords)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"The scene names {meshes.Count} distinct meshes and {records.Count} distinct flat sprites, above the " +
                $"enforced {DaggerfallSceneMemory.MaximumDistinctMeshes} and {DaggerfallSceneMemory.MaximumDistinctFlatRecords}; " +
                $"it is refused before companion loading."));
        }

        var blockBytes = blocksAreTheSource ? 0L : blocks.Sum(static block => (long)block.Bytes.Length);
        return new DaggerfallScenePrePass(blocks.Count, blockBytes, meshes.Count, archives.Count, records.Count,
            (int)placements);
    }
}
