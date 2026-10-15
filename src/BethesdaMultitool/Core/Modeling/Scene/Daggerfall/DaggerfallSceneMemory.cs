using System.Globalization;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using Slfx77.Multitool.Core.Models.Composition;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The memory estimate of one Daggerfall scene, a block or a whole dungeon (cut-2 SCENE-3D plan, slice S3, "Memory"): a
///     pre-pass reads only the block records and counts what the read can load (<see cref="DaggerfallScenePrePass" />), so
///     Shared's gate admits the item against the scene's real size instead of the record's few hundred bytes, and it fails
///     closed: a scene above any enforced count is refused before a companion is read, and the read enforces the same
///     counts and per-record bounds.
/// </summary>
/// <remarks>
///     <para>
///         The estimate (Shared <see cref="ModelMemoryEstimate" /> then requires max(4 GiB, 8 x source + companions +
///         2 GiB) available): source = the item's bytes + its blocks' bytes (a dungeon reads them like its record) +
///         distinct meshes x <see cref="MeshRecordBound" />; companions = distinct meshes x (<see cref="MeshCompanionAllowance" />
///         + <see cref="TextureWorkingAllowance" />) + distinct flat TEXTURE files x <see cref="TextureFileBound" /> + the
///         palette + distinct flat sprites x <see cref="TextureWorkingAllowance" /> + placements x
///         <see cref="Bs6SceneMemory.PlacementRowBytes" /> + the writer workspace. A dungeon's blocks are read through the
///         companion resolver when the shell supplies it; without one the estimate assumes every enforced maximum.
///     </para>
///     <para>
///         Bounds, measured on the retail install (receipts <c>census_retail.json</c>, <c>bounds_retail.json</c> and the
///         oracle's dungeon census, 2026-10-05, version 3 2026-10-07, version 4 2026-10-09): the largest RDB record is
///         52,514 bytes; the largest ARCH3D record an RDB places is 41,098 bytes (81,394 in the whole archive); one placed
///         mesh loads at most 150,908 companion bytes and charges at most 868,864 pixel bytes; one flat sprite charges at
///         most 1,201,216 and its TEXTURE file is at most 372,794 bytes (983,853 for any TEXTURE file); a dungeon has at
///         most 22 blocks, 2,497 placed models and flats (2,503 before the grid deletion, version 3), 312 distinct meshes
///         and 116 distinct flat sprites.
///     </para>
///     <para>
///         Since 2026-10-14 the count includes the editor layer (<see cref="DaggerfallSceneBlock.EditorLayerSet" />): a model
///         FALL.EXE does not keep (<see cref="DaggerfallScenePlacedBlock.IsEditorModel" />) whose slot names a numbered id is
///         resolved and placed there, so it is charged as a placement and its id as a distinct mesh. Measured from the
///         version-4 oracle's rows: the 187 blocks read alone add their 78 never-loaded models (five blocks gain a distinct
///         mesh), and the four oracle dungeons add Privateer's Hold 0, Scourg Barrow 4, Wayrest 13 (2,510 placements) and
///         Tower Kingsley 16, no distinct mesh among them; the other dungeons were not re-measured.
///     </para>
/// </remarks>
internal static class DaggerfallSceneMemory
{
    /// <summary>The most bytes one ARCH3D record may hold in a scene read (the archive's maximum is 81,394).</summary>
    public const long MeshRecordBound = 128L * 1024;

    /// <summary>The companion allowance of one mesh read: its TEXTURE files and palette (retail maximum 150,908).</summary>
    public const long MeshCompanionAllowance = 2L * 1024 * 1024;

    /// <summary>The most bytes one TEXTURE.nnn file may hold for a flat (retail maximum 983,853 for any TEXTURE file).</summary>
    public const long TextureFileBound = 1024L * 1024;

    /// <summary>The allowance of the flats' palette, ART_PAL.COL (776 bytes).</summary>
    public const long PaletteAllowance = 4L * 1024;

    /// <summary>Per distinct mesh or flat sprite pixel preparation budget (retail maxima 868,864 and 1,201,216).</summary>
    public const long TextureWorkingAllowance = 4L * 1024 * 1024;

    /// <summary>The most distinct meshes one scene may place (retail maximum 312, in one dungeon).</summary>
    public const int MaximumDistinctMeshes = 1024;

    /// <summary>The most distinct flat sprites one scene may place (retail maximum 116, in one dungeon).</summary>
    public const int MaximumDistinctFlatRecords = 512;

    /// <summary>The most distinct flat TEXTURE files one scene may read (every distinct sprite could name its own).</summary>
    public const int MaximumDistinctFlatArchives = MaximumDistinctFlatRecords;

    /// <summary>Counts what the placed blocks will load (see <see cref="DaggerfallScenePrePass" />).</summary>
    /// <param name="placed">Every placed block (a dungeon's slots, or the one block read alone).</param>
    /// <param name="blocksAreTheSource">True when the one block is the item itself, so its bytes are not counted twice.</param>
    /// <param name="cancellationToken">Cancels counting.</param>
    /// <returns>The pre-pass counts.</returns>
    /// <exception cref="NotSupportedException">The scene exceeds the composer's placements or an enforced count.</exception>
    public static DaggerfallScenePrePass Measure(IReadOnlyList<DaggerfallScenePlacedBlock> placed, bool blocksAreTheSource,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(placed);
        cancellationToken.ThrowIfCancellationRequested();
        var blocks = new HashSet<DaggerfallSceneBlock>(ReferenceEqualityComparer.Instance);
        var meshes = new HashSet<uint>();
        var archives = new HashSet<int>();
        var records = new HashSet<(int Archive, int Record)>();
        long placements = 0;
        foreach (var slot in placed)
        {
            cancellationToken.ThrowIfCancellationRequested();
            blocks.Add(slot.Block);
            foreach (var entry in slot.Block.Objects)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!slot.IsKept(entry))
                {
                    // An object in a list FALL.EXE never loads, or a model it deletes off the dungeon's grid origin, is
                    // not drawn by default; a model among them is resolved and placed in the default-off editor layer
                    // set (DaggerfallSceneBlock.EditorLayerSet), so it is charged like a kept one, and a flat or light
                    // loads nothing.
                    if (entry.Object.Model is { } unkept && slot.Block.ModelId(unkept, out _) is { } editorId)
                    {
                        meshes.Add(editorId);
                        placements++;
                    }

                    continue;
                }

                if (entry.Object.Model is { } model && slot.Block.ModelId(model, out _) is { } id)
                {
                    meshes.Add(id);
                    placements++;
                }
                else if (entry.Object.Flat is { } flat)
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
                $"The scene places {placements} models and flats, more than the composer's {ModelSceneComposer.MaximumPlacements}; it is refused before companion loading."));
        }

        if (meshes.Count > MaximumDistinctMeshes || records.Count > MaximumDistinctFlatRecords)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"The scene names {meshes.Count} distinct meshes and {records.Count} distinct flat sprites, above the " +
                $"enforced {MaximumDistinctMeshes} and {MaximumDistinctFlatRecords}; it is refused before companion loading."));
        }

        var blockBytes = blocksAreTheSource ? 0L : blocks.Sum(static block => (long)block.Bytes.Length);
        return new DaggerfallScenePrePass(blocks.Count, blockBytes, meshes.Count, archives.Count, records.Count,
            (int)placements);
    }

    /// <summary>The estimate of a scene item of <paramref name="sourceBytes" /> bytes and its pre-pass (see the type remarks).</summary>
    /// <param name="sourceBytes">The item's length.</param>
    /// <param name="prePass">The pre-pass counts.</param>
    /// <returns>The estimate the gate admits against.</returns>
    public static ModelMemoryEstimate Estimate(long sourceBytes, DaggerfallScenePrePass prePass)
    {
        ArgumentNullException.ThrowIfNull(prePass);
        ArgumentOutOfRangeException.ThrowIfNegative(sourceBytes);
        var source = checked(sourceBytes + prePass.BlockBytes + prePass.DistinctMeshes * MeshRecordBound);
        var companions = checked(prePass.DistinctMeshes * (MeshCompanionAllowance + TextureWorkingAllowance) +
                                 prePass.DistinctFlatArchives * TextureFileBound + PaletteAllowance +
                                 prePass.DistinctFlatRecords * TextureWorkingAllowance +
                                 prePass.Placements * Bs6SceneMemory.PlacementRowBytes +
                                 BethesdaModelWorkflow.WriterWorkspaceBytes);
        return new ModelMemoryEstimate(source, companions, string.Create(CultureInfo.InvariantCulture,
            $"Daggerfall scene pre-pass: {sourceBytes} item bytes + {prePass.Blocks} block record(s) of " +
            $"{prePass.BlockBytes} bytes + {prePass.DistinctMeshes} distinct meshes x {MeshRecordBound} record bytes; " +
            $"companions {prePass.DistinctMeshes} meshes x ({MeshCompanionAllowance} companion + " +
            $"{TextureWorkingAllowance} pixel bytes) + {prePass.DistinctFlatArchives} flat TEXTURE files x " +
            $"{TextureFileBound} + {PaletteAllowance} palette + {prePass.DistinctFlatRecords} flat sprites x " +
            $"{TextureWorkingAllowance} pixel bytes + {prePass.Placements} placements x {Bs6SceneMemory.PlacementRowBytes} + " +
            $"{BethesdaModelWorkflow.WriterWorkspaceBytes} writer workspace; the read enforces record, companion and pixel " +
            $"bounds"));
    }

    /// <summary>The estimate when a dungeon's blocks cannot be read before admission: every enforced maximum.</summary>
    /// <param name="sourceBytes">The record's length.</param>
    /// <param name="blocks">The record's distinct block names.</param>
    /// <returns>The worst-case estimate.</returns>
    public static ModelMemoryEstimate WorstCase(long sourceBytes, int blocks)
    {
        return Estimate(sourceBytes, new DaggerfallScenePrePass(blocks,
            (long)blocks * DaggerfallRdbSceneFormat.MaximumSourceBytes, MaximumDistinctMeshes,
            MaximumDistinctFlatArchives, MaximumDistinctFlatRecords, ModelSceneComposer.MaximumPlacements));
    }

    /// <summary>
    ///     Runs the pre-pass on an item when it is a Daggerfall RDB block, RMB block (since slice S4,
    ///     <see cref="DaggerfallRmbSceneMemory" />) or dungeon record: reads at most
    ///     <see cref="DaggerfallRdbSceneFormat.MaximumSourceBytes" /> bytes (the RMB bound is the same 256 KiB), parses, and
    ///     for a dungeon reads its blocks through <paramref name="resolver" /> (the worst case without one). Anything else
    ///     answers false, and the caller's generic estimate applies (the read then fails or declines on its own).
    /// </summary>
    /// <param name="item">The planned item.</param>
    /// <param name="estimate">The estimate, or null.</param>
    /// <param name="resolver">The companion resolver a dungeon's blocks resolve through, or null.</param>
    /// <param name="cancellationToken">Cancels before opening and between bounded reads.</param>
    /// <returns>True for a parseable RDB or RMB block or dungeon record.</returns>
    /// <exception cref="NotSupportedException">The scene exceeds an enforced count (it fails closed).</exception>
    public static bool TryEstimate(ModelInputItem item, out ModelMemoryEstimate? estimate,
        ModelCompanionResolver? resolver, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        cancellationToken.ThrowIfCancellationRequested();
        estimate = null;
        if (item.Source.Length is > DaggerfallRdbSceneFormat.MaximumSourceBytes)
        {
            return false;
        }

        byte[] bytes;
        try
        {
            using var stream = item.Source.OpenReadAsync(cancellationToken).AsTask().GetAwaiter().GetResult();
            bytes = Bs6SceneModelReader.ReadBounded(stream, DaggerfallRdbSceneFormat.MaximumSourceBytes, cancellationToken);
        }
        catch (Exception error) when (error is IOException or NotSupportedException or UnauthorizedAccessException or
                                          InvalidDataException or ArgumentException)
        {
            return false;
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (DaggerfallRdbSceneModelProbe.Matches(bytes, out _) && DaggerfallRdbBlock.IsRdb(bytes))
        {
            DaggerfallSceneBlock block;
            try
            {
                block = DaggerfallSceneBlock.Parse(bytes, Path.GetFileName(item.RelativePath));
            }
            catch (InvalidDataException)
            {
                return false;
            }

            estimate = Estimate(bytes.Length,
                Measure([new DaggerfallScenePlacedBlock(null, block, 0, 0)], true, cancellationToken));
            return true;
        }

        if (DaggerfallRmbSceneModelProbe.Matches(bytes, bytes.Length))
        {
            if (!DaggerfallRmbSceneBlock.TryParse(bytes, Path.GetFileName(item.RelativePath), out var rmb))
            {
                return false;
            }

            estimate = Estimate(bytes.Length,
                DaggerfallRmbSceneMemory.Measure([new DaggerfallRmbScenePlacedBlock(null, rmb, 0, 0)], true,
                    cancellationToken));
            return true;
        }

        if (bytes.Length > DaggerfallDungeonSceneFormat.MaximumSourceBytes ||
            !DaggerfallDungeonRecord.TryParse(bytes, out var record, out _))
        {
            return false;
        }

        var names = record.Blocks.Select(static block => DaggerfallDungeonBlockName.Resolve(block)).OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (resolver is null)
        {
            estimate = WorstCase(bytes.Length, names.Count);
            return true;
        }

        var placed = DaggerfallSceneBlocks.Place(item.Source, record, resolver, cancellationToken).Placed;
        estimate = Estimate(bytes.Length, Measure(placed, false, cancellationToken));
        return true;
    }
}
