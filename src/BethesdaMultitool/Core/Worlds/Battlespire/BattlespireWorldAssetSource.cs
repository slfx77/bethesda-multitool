using System.Runtime.CompilerServices;
using Slfx77.Multitool.Core.Assets;

namespace BethesdaMultitool.Core.Worlds.Battlespire;

/// <summary>
///     A one-entry, read-only asset source over a level's bytes the world source already holds (a BS6.BSA entry or a loose
///     level), so the Battlespire scene reader sees the level as an ordinary <c>ModelSourceItem</c>. Its companions (3D.BSA,
///     3D.BS6, loose .3D, BSI.BSA) resolve through the classic companion source, never through this one.
/// </summary>
internal sealed class BattlespireWorldAssetSource : IAssetSource
{
    /// <summary>The source identity every occurrence carries.</summary>
    public const string SourceId = "bmt.battlespire.world";

    private readonly byte[] _bytes;

    /// <summary>Wraps one level.</summary>
    /// <param name="path">The occurrence's path: the level's file or entry name (<c>L1.BS6</c>).</param>
    /// <param name="bytes">The level, borrowed.</param>
    /// <param name="provenance">Where the level came from (BS6.BSA entry, loose file).</param>
    public BattlespireWorldAssetSource(string path, byte[] bytes, string? provenance = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(bytes);
        _bytes = bytes;
        Entry = new AssetEntry(new AssetReference(SourceId, path), bytes.Length, Provenance: provenance);
    }

    /// <summary>The one entry.</summary>
    public AssetEntry Entry { get; }

    /// <inheritdoc />
    public string Id => SourceId;

    /// <inheritdoc />
    public string DisplayName => "Battlespire world";

    /// <inheritdoc />
    public StringComparer PathComparer => StringComparer.OrdinalIgnoreCase;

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
            throw new FileNotFoundException("The Battlespire world source holds no such asset.", reference.Path);
        }

        return ValueTask.FromResult<Stream>(new MemoryStream(_bytes, false));
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        return ValueTask.CompletedTask;
    }
}
