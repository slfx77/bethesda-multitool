using System.Globalization;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>One block name a location layout's cells use, as the scene resolved it (<see cref="DaggerfallRmbSceneBlocks" />).</summary>
/// <param name="Name">The block's entry name (for example <c>RESIAL07.RMB</c>).</param>
/// <param name="Item">The companion occurrence that answered, or null.</param>
/// <param name="Block">The parsed block, or null.</param>
/// <param name="Reason">Why the block is unresolved, or null.</param>
internal sealed record DaggerfallRmbSceneBlockResolution(
    string Name,
    ModelSourceItem? Item,
    DaggerfallRmbSceneBlock? Block,
    string? Reason)
{
    /// <summary>Whether the name resolved to a parsed block.</summary>
    public bool IsResolved => Block is not null;
}

/// <summary>A location layout as the scene resolved it (<see cref="DaggerfallRmbSceneBlocks.Place" />).</summary>
/// <param name="Cells">Per layout cell, the resolution of its block name (shared by every cell naming it).</param>
/// <param name="Resolutions">Every distinct block name, in first-use order.</param>
/// <param name="Placed">Every cell whose block resolved, placed at its grid cell, in layout order.</param>
internal sealed record DaggerfallRmbSceneLocationBlocks(
    IReadOnlyList<DaggerfallRmbSceneBlockResolution> Cells,
    IReadOnlyList<DaggerfallRmbSceneBlockResolution> Resolutions,
    IReadOnlyList<DaggerfallRmbScenePlacedBlock> Placed);

/// <summary>
///     Resolves a location layout's block names to parsed RMB blocks (cut-2 SCENE-3D plan, slice S4), the way the dungeon
///     scene resolves its RDB blocks (<see cref="DaggerfallSceneBlocks" />): each distinct name is asked of the companion
///     resolver once (BMT's shell serves it from BLOCKS.BSA, <see cref="ClassicModelCompanions" />, which since S4 looks an
///     <c>*.RMB</c> name up there), read under <see cref="DaggerfallRmbSceneFormat.MaximumSourceBytes" /> and parsed
///     (<see cref="DaggerfallRmbSceneBlock" />); every cell is placed at its own grid cell with its own ground shift
///     (<see cref="DaggerfallRmbSceneCell.GroundShifted" />).
/// </summary>
/// <remarks>
///     No answer, several answers (an ambiguity, never an arbitrary pick), a resolver refusal, an oversized or unreadable
///     record and a record that is not an RMB block each leave the name unresolved with its reason, and every cell naming it
///     stays a native row; the rest of the location is still placed.
/// </remarks>
internal static class DaggerfallRmbSceneBlocks
{
    /// <summary>Resolves and places a layout's cells (see the type remarks).</summary>
    /// <param name="owner">The occurrence whose companions are resolved.</param>
    /// <param name="layout">The layout.</param>
    /// <param name="resolver">The companion resolver.</param>
    /// <param name="cancellationToken">Cancels resolution and reads.</param>
    /// <returns>The per-cell resolutions, the distinct resolutions and the placed blocks.</returns>
    public static DaggerfallRmbSceneLocationBlocks Place(ModelSourceItem owner, DaggerfallRmbSceneLayout layout,
        ModelCompanionResolver resolver, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(resolver);
        var byName = new Dictionary<string, DaggerfallRmbSceneBlockResolution>(StringComparer.OrdinalIgnoreCase);
        var order = new List<DaggerfallRmbSceneBlockResolution>();
        var cells = new List<DaggerfallRmbSceneBlockResolution>(layout.Cells.Count);
        var placed = new List<DaggerfallRmbScenePlacedBlock>(layout.Cells.Count);
        for (var index = 0; index < layout.Cells.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var cell = layout.Cells[index];
            if (!byName.TryGetValue(cell.BlockName, out var resolution))
            {
                resolution = Resolve(owner, cell.BlockName, resolver, cancellationToken);
                byName.Add(cell.BlockName, resolution);
                order.Add(resolution);
            }

            if (resolution.Block is { } block)
            {
                placed.Add(new DaggerfallRmbScenePlacedBlock(index, block, cell.Column, cell.Row, cell.GroundShifted));
            }

            cells.Add(resolution);
        }

        return new DaggerfallRmbSceneLocationBlocks(cells.AsReadOnly(), order.AsReadOnly(), placed.AsReadOnly());
    }

    /// <summary>Resolves, reads and parses one block name (see the type remarks).</summary>
    /// <param name="owner">The occurrence whose companions are resolved.</param>
    /// <param name="name">The block's entry name.</param>
    /// <param name="resolver">The companion resolver.</param>
    /// <param name="cancellationToken">Cancels resolution and the read.</param>
    /// <returns>The resolution, resolved or with its reason.</returns>
    public static DaggerfallRmbSceneBlockResolution Resolve(ModelSourceItem owner, string name,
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
            return new DaggerfallRmbSceneBlockResolution(name, null, null,
                string.Create(culture, $"the companion resolver refused {name}: {error.Message}"));
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (found.Count != 1)
        {
            return new DaggerfallRmbSceneBlockResolution(name, null, null, found.Count == 0
                ? name + " is in no block source (BLOCKS.BSA or a loose .RMB beside it)"
                : string.Create(culture,
                    $"{name} is ambiguous: {found.Count} candidates ({string.Join(", ", found.Take(4).Select(static f => f.Reference.Path))})"));
        }

        var item = found[0];
        if (item.Length > DaggerfallRmbSceneFormat.MaximumSourceBytes)
        {
            return new DaggerfallRmbSceneBlockResolution(name, item, null, string.Create(culture,
                $"{name} declares {item.Length} bytes, more than the {DaggerfallRmbSceneFormat.MaximumSourceBytes}-byte block bound, so it is not read"));
        }

        byte[] bytes;
        try
        {
            using var stream = item.OpenReadAsync(cancellationToken).AsTask().GetAwaiter().GetResult();
            bytes = Bs6SceneModelReader.ReadBounded(stream, DaggerfallRmbSceneFormat.MaximumSourceBytes, cancellationToken);
        }
        catch (NotSupportedException)
        {
            return new DaggerfallRmbSceneBlockResolution(name, item, null, string.Create(culture,
                $"{name} holds more than the {DaggerfallRmbSceneFormat.MaximumSourceBytes}-byte block bound, so it is not read"));
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return new DaggerfallRmbSceneBlockResolution(name, item, null, name + " could not be read: " + error.Message);
        }

        try
        {
            return new DaggerfallRmbSceneBlockResolution(name, item, DaggerfallRmbSceneBlock.Parse(bytes, name), null);
        }
        catch (InvalidDataException error)
        {
            return new DaggerfallRmbSceneBlockResolution(name, item, null,
                name + " does not parse as an RMB block: " + error.Message);
        }
    }
}
