using System.Runtime.CompilerServices;
using Slfx77.Multitool.Core.Assets;

namespace BethesdaMultitool.Core.Worlds.Arena;

/// <summary>
///     A one-entry, read-only asset source over bytes the world source already holds (a map or chunk read through the
///     library, or a generated level's planes), so the Arena scene readers see the occurrence they read as an ordinary
///     <c>ModelSourceItem</c>. Its companions resolve through the classic companion source, never through this one.
/// </summary>
internal sealed class ArenaWorldAssetSource : IAssetSource
{
    /// <summary>The source identity every occurrence carries.</summary>
    public const string SourceId = "bmt.arena.world";

    private readonly byte[] _bytes;

    /// <summary>Wraps one payload.</summary>
    /// <param name="path">The occurrence's path: a map or chunk file name, or a generated level's name.</param>
    /// <param name="bytes">The payload, borrowed.</param>
    /// <param name="provenance">Where the payload came from (loose, GLOBAL.BSA, generated).</param>
    public ArenaWorldAssetSource(string path, byte[] bytes, string? provenance = null)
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
    public string DisplayName => "Arena world";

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
            throw new FileNotFoundException("The Arena world source holds no such asset.", reference.Path);
        }

        return ValueTask.FromResult<Stream>(new MemoryStream(_bytes, false));
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        return ValueTask.CompletedTask;
    }
}
