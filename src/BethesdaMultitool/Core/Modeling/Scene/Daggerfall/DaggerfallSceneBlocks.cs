using System.Globalization;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     Resolves a dungeon's block table to parsed RDB blocks (cut-2 SCENE-3D plan, slice S3), the same way for the memory
///     pre-pass and the read: each used slot's name is <see cref="DaggerfallDungeonBlockName.Resolve(DaggerfallDungeonBlock)" />
///     (measured: all 40,263 retail references resolve), each distinct name is asked of the companion resolver once (BMT's
///     shell serves it from BLOCKS.BSA, <see cref="ClassicModelCompanions" />), read under
///     <see cref="DaggerfallRdbSceneFormat.MaximumSourceBytes" /> and parsed; every slot is placed at its own grid cell,
///     carrying its grid entry's start flag (<see cref="DaggerfallScenePlacedBlock.IsStartBlock" />).
/// </summary>
/// <remarks>
///     No answer, several answers (an ambiguity, never an arbitrary pick), a resolver refusal, an oversized or unreadable
///     record and a record that does not parse each leave the name unresolved with its reason, and every slot naming it
///     stays a native row; the rest of the dungeon is still placed.
/// </remarks>
internal static class DaggerfallSceneBlocks
{
    /// <summary>Resolves and places a dungeon's used slots (see the type remarks).</summary>
    /// <param name="owner">The dungeon occurrence whose companions are resolved.</param>
    /// <param name="record">The parsed dungeon record.</param>
    /// <param name="resolver">The companion resolver.</param>
    /// <param name="cancellationToken">Cancels resolution and reads.</param>
    /// <returns>The slots, the distinct resolutions and the placed blocks.</returns>
    public static DaggerfallSceneDungeonBlocks Place(ModelSourceItem owner, DaggerfallDungeonRecord record,
        ModelCompanionResolver resolver, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(resolver);
        var byName = new Dictionary<string, DaggerfallSceneBlockResolution>(StringComparer.OrdinalIgnoreCase);
        var order = new List<DaggerfallSceneBlockResolution>();
        var slots = new List<DaggerfallSceneDungeonSlot>(record.Blocks.Count);
        var placed = new List<DaggerfallScenePlacedBlock>(record.Blocks.Count);
        for (var slot = 0; slot < record.Blocks.Count; slot++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var cell = record.Blocks[slot];
            var name = DaggerfallDungeonBlockName.Resolve(cell);
            DaggerfallSceneBlockResolution? resolution = null;
            if (name is not null)
            {
                if (!byName.TryGetValue(name, out resolution))
                {
                    resolution = Resolve(owner, name, resolver, cancellationToken);
                    byName.Add(name, resolution);
                    order.Add(resolution);
                }

                if (resolution.Block is { } block)
                {
                    placed.Add(new DaggerfallScenePlacedBlock(slot, block, cell.X, cell.Z)
                    {
                        IsStartBlock = cell.IsStartingBlock
                    });
                }
            }

            slots.Add(new DaggerfallSceneDungeonSlot(slot, cell, name, resolution));
        }

        return new DaggerfallSceneDungeonBlocks(slots.AsReadOnly(), order.AsReadOnly(), placed.AsReadOnly());
    }

    /// <summary>Resolves, reads and parses one block name (see the type remarks).</summary>
    /// <param name="owner">The occurrence whose companions are resolved.</param>
    /// <param name="name">The block's entry name.</param>
    /// <param name="resolver">The companion resolver.</param>
    /// <param name="cancellationToken">Cancels resolution and the read.</param>
    /// <returns>The resolution, resolved or with its reason.</returns>
    public static DaggerfallSceneBlockResolution Resolve(ModelSourceItem owner, string name,
        ModelCompanionResolver resolver, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(resolver);
        var culture = CultureInfo.InvariantCulture;
        cancellationToken.ThrowIfCancellationRequested();
        IReadOnlyList<ModelSourceItem> found;
        try
        {
            found = resolver(owner, name, cancellationToken).AsTask().GetAwaiter().GetResult();
        }
        catch (ArgumentException error)
        {
            return new DaggerfallSceneBlockResolution(name, null, null,
                string.Create(culture, $"the companion resolver refused {name}: {error.Message}"));
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (found.Count == 0)
        {
            return new DaggerfallSceneBlockResolution(name, null, null,
                string.Create(culture, $"{name} is in no block source (BLOCKS.BSA or a loose .RDB beside it)"));
        }

        if (found.Count > 1)
        {
            return new DaggerfallSceneBlockResolution(name, null, null, string.Create(culture,
                $"{name} is ambiguous: {found.Count} candidates ({string.Join(", ", found.Take(4).Select(static f => f.Reference.Path))})"));
        }

        var item = found[0];
        if (item.Length > DaggerfallRdbSceneFormat.MaximumSourceBytes)
        {
            return new DaggerfallSceneBlockResolution(name, item, null, string.Create(culture,
                $"{name} declares {item.Length} bytes, more than the {DaggerfallRdbSceneFormat.MaximumSourceBytes}-byte block bound, so it is not read"));
        }

        byte[] bytes;
        try
        {
            using var stream = item.OpenReadAsync(cancellationToken).AsTask().GetAwaiter().GetResult();
            bytes = Bs6SceneModelReader.ReadBounded(stream, DaggerfallRdbSceneFormat.MaximumSourceBytes, cancellationToken);
        }
        catch (NotSupportedException)
        {
            return new DaggerfallSceneBlockResolution(name, item, null, string.Create(culture,
                $"{name} holds more than the {DaggerfallRdbSceneFormat.MaximumSourceBytes}-byte block bound, so it is not read"));
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return new DaggerfallSceneBlockResolution(name, item, null, name + " could not be read: " + error.Message);
        }

        try
        {
            return new DaggerfallSceneBlockResolution(name, item, DaggerfallSceneBlock.Parse(bytes, name), null);
        }
        catch (InvalidDataException error)
        {
            return new DaggerfallSceneBlockResolution(name, item, null,
                name + " does not parse as an RDB block: " + error.Message);
        }
    }
}
