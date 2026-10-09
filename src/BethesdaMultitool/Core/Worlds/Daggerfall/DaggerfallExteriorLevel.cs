using System.Runtime.CompilerServices;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>One slot of a loaded exterior: its layout slot and, when it names a BLOCKS.BSA entry, the block as read.</summary>
/// <param name="Slot">The layout slot (name, grid place, MAPS.BSA bytes).</param>
/// <param name="Resolution">
///     The RMB scene reader's resolution of the slot's entry (<see cref="DaggerfallRmbSceneBlocks.Resolve" />, shared by every
///     slot naming that entry), or null when the slot names no entry.
/// </param>
internal sealed record DaggerfallExteriorBlock(DaggerfallExteriorSlot Slot, DaggerfallRmbSceneBlockResolution? Resolution)
{
    /// <summary>The parsed block, or null.</summary>
    public DaggerfallRmbSceneBlock? Block => Resolution?.Block;

    /// <summary>Whether the slot's block was read and parsed.</summary>
    public bool IsResolved => Block is not null;

    /// <summary>Why the slot places no block, or null.</summary>
    public string? Reason => Slot.Reason ?? Resolution?.Reason;
}

/// <summary>
///     One loaded Daggerfall exterior, the input of both of its views: its location, its layout
///     (<see cref="DaggerfallExteriorLayout" />: FALL.EXE's grid, names and BLOCKS.BSA lookup) and every slot's block read
///     exactly as the RMB scene reader reads a location's blocks (<see cref="DaggerfallRmbSceneBlocks.Resolve" /> through the
///     classic companions, the parse <see cref="DaggerfallRmbSceneBlock" />), so the 2D map draws the blocks and sub-blocks
///     the 3D scene's block documents place.
/// </summary>
/// <param name="Document">The exterior document.</param>
/// <param name="Region">The location's region.</param>
/// <param name="Location">The location.</param>
/// <param name="Layout">The layout.</param>
/// <param name="Blocks">One entry per layout slot, in slot order.</param>
internal sealed record DaggerfallExteriorLevel(
    DaggerfallWorldDocument Document,
    DaggerfallRegion Region,
    DaggerfallLocation Location,
    DaggerfallExteriorLayout Layout,
    IReadOnlyList<DaggerfallExteriorBlock> Blocks)
{
    /// <summary>
    ///     The climate set the blocks' ground and scenery draw from (RE-31: FALL.EXE reads CLIMATE.PAK at the location;
    ///     <see cref="DaggerfallRmbClimate" />), part of every block's model key; the presentation default unless the
    ///     loader sets it.
    /// </summary>
    public DaggerfallRmbClimate Climate { get; init; } = DaggerfallRmbClimate.Default;

    /// <summary>Where <see cref="Climate" /> came from, for the Inspection panel.</summary>
    public string ClimateSource { get; init; } = "the presentation default (no climate was read for the location)";

    /// <summary>The slots whose block was read.</summary>
    public int ResolvedCount => Blocks.Count(static block => block.IsResolved);

    /// <summary>Loads a location's exterior: each distinct entry its layout names is resolved and parsed once.</summary>
    /// <param name="document">The exterior document.</param>
    /// <param name="region">The location's region.</param>
    /// <param name="location">The location.</param>
    /// <param name="layout">The location's layout.</param>
    /// <param name="owner">The occurrence the blocks resolve for (<see cref="DaggerfallExteriorAssetSource" />).</param>
    /// <param name="resolver">The companion resolver (the classic companions over the data directory).</param>
    /// <param name="cancellationToken">Cancels between slots.</param>
    /// <returns>The level.</returns>
    public static DaggerfallExteriorLevel Load(DaggerfallWorldDocument document, DaggerfallRegion region,
        DaggerfallLocation location, DaggerfallExteriorLayout layout, ModelSourceItem owner,
        ModelCompanionResolver resolver, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(region);
        ArgumentNullException.ThrowIfNull(location);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(resolver);
        var byEntry = new Dictionary<string, DaggerfallRmbSceneBlockResolution>(StringComparer.OrdinalIgnoreCase);
        var blocks = new List<DaggerfallExteriorBlock>(layout.Slots.Count);
        foreach (var slot in layout.Slots)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (slot.EntryName is not { } entry)
            {
                blocks.Add(new DaggerfallExteriorBlock(slot, null));
                continue;
            }

            if (!byEntry.TryGetValue(entry, out var resolution))
            {
                resolution = DaggerfallRmbSceneBlocks.Resolve(owner, entry, resolver, cancellationToken);
                byEntry.Add(entry, resolution);
            }

            blocks.Add(new DaggerfallExteriorBlock(slot, resolution));
        }

        return new DaggerfallExteriorLevel(document, region, location, layout, blocks.AsReadOnly());
    }
}

/// <summary>
///     A one-entry, read-only asset source naming the occurrence a Daggerfall exterior's blocks are resolved for: MAPS.BSA,
///     whose location records name them. Its entry holds no bytes and is never read; the blocks themselves, and the meshes
///     and textures they place, resolve through the classic companion source, never through this one.
/// </summary>
internal sealed class DaggerfallExteriorAssetSource : IAssetSource
{
    /// <summary>The source identity every occurrence carries.</summary>
    public const string SourceId = "bmt.daggerfall.world.exterior";

    private DaggerfallExteriorAssetSource()
    {
        Entry = new AssetEntry(new AssetReference(SourceId, DaggerfallWorldInstall.MapsArchiveName), 0,
            Provenance: "the MAPS.BSA location records that name the exterior blocks");
    }

    /// <summary>The one entry.</summary>
    public AssetEntry Entry { get; }

    /// <inheritdoc />
    public string Id => SourceId;

    /// <inheritdoc />
    public string DisplayName => "Daggerfall exteriors";

    /// <inheritdoc />
    public StringComparer PathComparer => StringComparer.OrdinalIgnoreCase;

    /// <summary>A new source's one item, the owner a block resolution names.</summary>
    /// <returns>The item.</returns>
    public static ModelSourceItem Owner()
    {
        var source = new DaggerfallExteriorAssetSource();
        return new ModelSourceItem(source, source.Entry);
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<AssetEntry> EnumerateAsync(string? prefix = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (prefix is null || AssetPath.IsWithin(Entry.Reference.Path, AssetPath.Normalize(prefix), PathComparer))
        {
            yield return Entry;
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException">The reference belongs to another source.</exception>
    /// <exception cref="FileNotFoundException">The path names no entry of this source.</exception>
    public ValueTask<Stream> OpenReadAsync(AssetReference reference, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reference);
        cancellationToken.ThrowIfCancellationRequested();
        if (!string.Equals(reference.SourceId, SourceId, StringComparison.Ordinal))
        {
            throw new ArgumentException("The asset belongs to a different source.", nameof(reference));
        }

        if (reference.OccurrenceId is not null || !PathComparer.Equals(reference.Path, Entry.Reference.Path))
        {
            throw new FileNotFoundException("The Daggerfall exterior source holds no such asset.", reference.Path);
        }

        return ValueTask.FromResult<Stream>(new MemoryStream(Array.Empty<byte>(), false));
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        return ValueTask.CompletedTask;
    }
}
