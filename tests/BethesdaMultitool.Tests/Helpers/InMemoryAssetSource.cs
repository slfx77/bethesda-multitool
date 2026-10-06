using System.Runtime.CompilerServices;
using Slfx77.Multitool.Core.Assets;

namespace BethesdaMultitool.Tests.Helpers;

/// <summary>
///     A read-only <see cref="IAssetSource" /> over byte arrays held in memory, for model-reader tests that need a real
///     <c>ModelSourceItem</c> without touching the file system. Paths are normalized by <see cref="AssetReference" />
///     and compared ordinally unless a test models a case-insensitive store; an unknown path or a foreign source id is
///     refused rather than resolved by name.
/// </summary>
internal sealed class InMemoryAssetSource : IAssetSource
{
    private readonly Dictionary<string, byte[]> _files;

    /// <summary>Creates an empty source.</summary>
    /// <param name="id">The source id.</param>
    /// <param name="pathComparer">
    ///     The path comparison; null keeps <see cref="StringComparer.Ordinal" />. A test staging entries of a Bethesda
    ///     archive passes <see cref="StringComparer.OrdinalIgnoreCase" />: the archive stores its names lowercased
    ///     while a NIF may author another case, and the game resolves the two as one entry.
    /// </param>
    public InMemoryAssetSource(string id = "memory", StringComparer? pathComparer = null)
    {
        Id = id;
        PathComparer = pathComparer ?? StringComparer.Ordinal;
        _files = new Dictionary<string, byte[]>(PathComparer);
    }

    /// <inheritdoc />
    public string Id { get; }

    /// <inheritdoc />
    public string DisplayName => Id;

    /// <inheritdoc />
    public StringComparer PathComparer { get; }

    /// <summary>Adds (or replaces) a file and returns its entry.</summary>
    public AssetEntry Add(string path, byte[] bytes)
    {
        var reference = new AssetReference(Id, path);
        _files[reference.Path] = bytes;
        return new AssetEntry(reference, bytes.Length);
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<AssetEntry> EnumerateAsync(string? prefix = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.CompletedTask;
        foreach (var (path, bytes) in _files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (prefix is null || (path.Length >= prefix.Length && PathComparer.Equals(path[..prefix.Length], prefix)))
            {
                yield return new AssetEntry(new AssetReference(Id, path), bytes.Length);
            }
        }
    }

    /// <inheritdoc />
    public ValueTask<Stream> OpenReadAsync(AssetReference reference, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reference);
        cancellationToken.ThrowIfCancellationRequested();
        if (!string.Equals(reference.SourceId, Id, StringComparison.Ordinal) ||
            !_files.TryGetValue(reference.Path, out var bytes))
        {
            throw new FileNotFoundException("The in-memory source has no such asset.", reference.Path);
        }

        return ValueTask.FromResult<Stream>(new MemoryStream(bytes, false));
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        return ValueTask.CompletedTask;
    }
}
