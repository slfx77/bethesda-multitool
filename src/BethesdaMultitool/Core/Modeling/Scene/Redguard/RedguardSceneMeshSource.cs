using System.Globalization;
using System.Runtime.CompilerServices;
using Slfx77.Multitool.Core.Assets;

namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>
///     The in-memory source the Redguard scene reader serves its placed mesh records from (cut-2 SCENE-3D plan, slice
///     S2): every selected ROB segment's owned payload, and every loose <c>.3DC</c> an empty segment stands for, each with
///     the ROB container facts of its segment (<see cref="ClassicContainerFacts.ForRobSegment" />), so the cut-1c XnGine
///     and <c>.3DC</c> readers see exactly what they see for an entry of the opened ROB: the RedguardRob container (the
///     game's evidence and the map palette rule, WORLD.INI's palette for the ROB's stem) and the segment's header.
/// </summary>
/// <remarks>
///     Paths: <c>rob/&lt;segment&gt;.3D</c> for an inline segment and <c>loose/&lt;file&gt;</c> for a placeholder's loose
///     file, so the two never collide. The source owns no handle: its payloads are the scene read's owned copies, and the
///     reader retires it when the read ends. References from another source, or to a path this source did not add, are
///     refused rather than resolved by name.
/// </remarks>
internal sealed class RedguardSceneMeshSource : IAssetSource, IClassicContainerFactsSource
{
    private readonly Dictionary<string, (byte[] Bytes, ClassicContainerFacts Facts)> _entries =
        new(StringComparer.Ordinal);

    private bool _disposed;

    /// <summary>Creates an empty source for one scene read.</summary>
    /// <param name="displayName">The map's ROB name, for messages.</param>
    public RedguardSceneMeshSource(string displayName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        DisplayName = displayName;
        Id = "bmt-redguard-scene-meshes-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture);
    }

    /// <inheritdoc />
    public string Id { get; }

    /// <inheritdoc />
    public string DisplayName { get; }

    /// <inheritdoc />
    public StringComparer PathComparer => StringComparer.Ordinal;

    /// <summary>Adds one owned record under a new path and returns its entry.</summary>
    /// <param name="path">The virtual path (<c>rob/NAME.3D</c> or <c>loose/NAME.3DC</c>).</param>
    /// <param name="bytes">The owned record bytes.</param>
    /// <param name="facts">The ROB segment facts the record is read under.</param>
    /// <param name="provenance">Where the bytes came from, for the entry's provenance.</param>
    /// <returns>The entry.</returns>
    /// <exception cref="InvalidOperationException">The path was added before.</exception>
    public AssetEntry Add(string path, byte[] bytes, ClassicContainerFacts facts, string provenance)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentException.ThrowIfNullOrWhiteSpace(provenance);
        ObjectDisposedException.ThrowIf(_disposed, this);
        var reference = new AssetReference(Id, path);
        if (!_entries.TryAdd(reference.Path, (bytes, facts)))
        {
            throw new InvalidOperationException("The scene mesh source already holds " + reference.Path + ".");
        }

        return new AssetEntry(reference, bytes.LongLength, Provenance: provenance);
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<AssetEntry> EnumerateAsync(string? prefix = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        ObjectDisposedException.ThrowIf(_disposed, this);
        foreach (var (path, entry) in _entries.ToArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (prefix is null || path.StartsWith(prefix, StringComparison.Ordinal))
            {
                yield return new AssetEntry(new AssetReference(Id, path), entry.Bytes.LongLength);
            }
        }
    }

    /// <inheritdoc />
    public ValueTask<Stream> OpenReadAsync(AssetReference reference, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var entry = Find(reference);
        return ValueTask.FromResult<Stream>(new MemoryStream(entry.Bytes, false));
    }

    /// <inheritdoc />
    public ClassicContainerFacts? TryGetContainerFacts(AssetReference reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!string.Equals(reference.SourceId, Id, StringComparison.Ordinal))
        {
            throw new ArgumentException("The reference was not issued by this scene mesh source.", nameof(reference));
        }

        return _entries.TryGetValue(reference.Path, out var entry) ? entry.Facts : null;
    }

    /// <summary>Forgets every record; later opens are refused.</summary>
    /// <returns>A completed task.</returns>
    public ValueTask DisposeAsync()
    {
        _disposed = true;
        _entries.Clear();
        return ValueTask.CompletedTask;
    }

    private (byte[] Bytes, ClassicContainerFacts Facts) Find(AssetReference reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!string.Equals(reference.SourceId, Id, StringComparison.Ordinal))
        {
            throw new ArgumentException("The reference was not issued by this scene mesh source.", nameof(reference));
        }

        return _entries.TryGetValue(reference.Path, out var entry)
            ? entry
            : throw new FileNotFoundException("The scene mesh source holds no such record.", reference.Path);
    }
}
