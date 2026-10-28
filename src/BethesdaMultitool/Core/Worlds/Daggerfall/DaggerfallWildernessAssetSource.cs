using System.Runtime.CompilerServices;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>
///     A one-entry, read-only asset source naming the occurrence a Daggerfall wilderness's ground and scenery documents are
///     read for: WOODS.WLD, whose records the terrain is built from (the form of <see cref="DaggerfallExteriorAssetSource" />).
///     Its entry holds no bytes and is never read; the ground set's and the nature set's TEXTURE files and ART_PAL.COL
///     resolve through the classic companion source over the data directory, never through this one.
/// </summary>
internal sealed class DaggerfallWildernessAssetSource : IAssetSource
{
    /// <summary>The source identity every occurrence carries.</summary>
    public const string SourceId = "bmt.daggerfall.world.wilderness";

    private DaggerfallWildernessAssetSource()
    {
        Entry = new AssetEntry(new AssetReference(SourceId, DaggerfallWorldInstall.WoodsFileName), 0,
            Provenance: "the WOODS.WLD records the wilderness terrain is built from");
    }

    /// <summary>The one entry.</summary>
    public AssetEntry Entry { get; }

    /// <inheritdoc />
    public string Id => SourceId;

    /// <inheritdoc />
    public string DisplayName => "Daggerfall wildernesses";

    /// <inheritdoc />
    public StringComparer PathComparer => StringComparer.OrdinalIgnoreCase;

    /// <summary>A new source's one item, the owner the wilderness documents are read for.</summary>
    /// <returns>The item.</returns>
    public static ModelSourceItem Owner()
    {
        var source = new DaggerfallWildernessAssetSource();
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
            throw new FileNotFoundException("The Daggerfall wilderness source holds no such asset.", reference.Path);
        }

        return ValueTask.FromResult<Stream>(new MemoryStream(Array.Empty<byte>(), false));
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        return ValueTask.CompletedTask;
    }
}
