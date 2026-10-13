using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.CompilerServices;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The asset source one Brotherhood of Steel level preview reads through (BoS level plan, slice S6): the level file
///     itself, and the clumps the scene reader asks for by name (<see cref="ResolveAsync" />), found in the opened source's
///     own tree and served through its file system (<see cref="AssetBrowseSession.FileSystem" />).
/// </summary>
/// <remarks>
///     <para>
///         Resolution: a basename ending in <c>.CLP</c>, matched without regard to case in the level's directory, its
///         parent and its grandparent (<c>DATA/C1/BAR</c>, <c>DATA/C1</c>, <c>DATA</c>: spec 1's
///         <c>&lt;root&gt;/&lt;chapter&gt;/&lt;code&gt;/</c>; the Xbox tree <c>resx/c1/BAR</c> alike), the first directory
///         holding it answering, as the <c>scene</c> command's companion source searches a disc. The tree is the session's
///         own and holds one node per name (the builder folds case), so a name never resolves ambiguously.
///     </para>
///     <para>
///         Serving: a clump whose node is a loose file (<see cref="ClassicCompanionDirectory.LooseFilePath" />: the PS2 build
///         folder, the Xbox <c>extracted</c> folder) opens as a seekable <see cref="FileStream" />, which the reader reads by
///         header, table and section only, so a 37 MB <c>_T</c> clump is never read whole; any other (a disc image's
///         entry) is read whole through <see cref="IGameFileSystem.TryReadAllBytesBounded" /> within
///         <see cref="BosLevelPreviewSource.MaximumClumpBytes" />, as the <c>scene</c> command reads a disc. The level clump
///         the content gate already read whole is served from those bytes once. The source borrows the session: the
///         preview holds the browser lease until the read is over.
///     </para>
/// </remarks>
internal sealed class BosLevelPreviewCompanions : IAssetSource
{
    private const string ClumpExtension = ".CLP";

    /// <summary>The level directory and how many directories above it are searched.</summary>
    private const int DirectoryLevels = 3;

    /// <summary>The path separators a basename may not hold.</summary>
    private static readonly char[] Separators = ['/', '\\'];

    private readonly AssetNode _dataFile;
    private readonly byte[] _dataFileBytes;
    private readonly ConcurrentDictionary<string, AssetNode> _issued = new(StringComparer.Ordinal);
    private readonly AssetNode? _preReadNode;
    private readonly AssetBrowseSession _session;
    private long _nextOccurrence;
    private byte[]? _preReadBytes;

    /// <summary>Creates the source for one level read.</summary>
    /// <param name="session">The opened source the level belongs to.</param>
    /// <param name="dataFile">The level file's node.</param>
    /// <param name="dataFileBytes">The level file, already read within its bound.</param>
    /// <param name="levelClump">The level clump's node, when its bytes were already read whole; else null.</param>
    /// <param name="levelClumpBytes">Those bytes, served once; else null.</param>
    internal BosLevelPreviewCompanions(AssetBrowseSession session, AssetNode dataFile, byte[] dataFileBytes,
        AssetNode? levelClump, byte[]? levelClumpBytes)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(dataFile);
        ArgumentNullException.ThrowIfNull(dataFileBytes);
        _session = session;
        _dataFile = dataFile;
        _dataFileBytes = dataFileBytes;
        if (levelClump is not null && levelClumpBytes is not null)
        {
            _preReadNode = levelClump;
            _preReadBytes = levelClumpBytes;
        }

        Id = "bmt-bos-level-preview-" + Guid.NewGuid().ToString("N");
        LevelEntry = new AssetEntry(new AssetReference(Id, ReferencePath(dataFile)), dataFileBytes.LongLength,
            Provenance: dataFile.VirtualPath);
    }

    /// <summary>The level file's entry: its path is the session's virtual path with <c>/</c> separators.</summary>
    internal AssetEntry LevelEntry { get; }

    /// <inheritdoc />
    public string Id { get; }

    /// <inheritdoc />
    public string DisplayName => "Brotherhood of Steel level preview";

    /// <inheritdoc />
    public StringComparer PathComparer => StringComparer.OrdinalIgnoreCase;

    /// <summary>The scene reader's companion resolver (see the type remarks).</summary>
    /// <param name="owner">The occurrence asking: the level file of this source.</param>
    /// <param name="name">The clump's basename.</param>
    /// <param name="cancellationToken">Checked before the search.</param>
    /// <returns>The one occurrence, or none.</returns>
    internal ValueTask<IReadOnlyList<ModelSourceItem>> ResolveAsync(ModelSourceItem owner, string name,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(owner);
        cancellationToken.ThrowIfCancellationRequested();
        if (!ReferenceEquals(owner.Source, this) || string.IsNullOrWhiteSpace(name) ||
            name.IndexOfAny(Separators) >= 0 || !name.EndsWith(ClumpExtension, StringComparison.OrdinalIgnoreCase))
        {
            return ValueTask.FromResult<IReadOnlyList<ModelSourceItem>>([]);
        }

        var directory = _dataFile.Parent;
        for (var level = 0; level < DirectoryLevels && directory is not null; level++)
        {
            var found = directory.Children.FirstOrDefault(child =>
                child.Kind != AssetNodeKind.Folder && child.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (found is not null)
            {
                return ValueTask.FromResult<IReadOnlyList<ModelSourceItem>>([Issue(found)]);
            }

            directory = directory.Parent;
        }

        return ValueTask.FromResult<IReadOnlyList<ModelSourceItem>>([]);
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<AssetEntry> EnumerateAsync(string? prefix = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        var normalized = prefix is null ? null : AssetPath.Normalize(prefix);
        if (normalized is null || AssetPath.IsWithin(LevelEntry.Reference.Path, normalized, PathComparer))
        {
            yield return LevelEntry;
        }

        foreach (var (occurrence, node) in _issued.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = ReferencePath(node);
            if (normalized is null || AssetPath.IsWithin(path, normalized, PathComparer))
            {
                yield return new AssetEntry(new AssetReference(Id, path, occurrence), node.Size,
                    Provenance: node.VirtualPath);
            }
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException">The reference was not issued by this source.</exception>
    /// <exception cref="InvalidDataException">A clump is absent, unreadable or larger than its bound.</exception>
    public ValueTask<Stream> OpenReadAsync(AssetReference reference, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reference);
        cancellationToken.ThrowIfCancellationRequested();
        if (!string.Equals(reference.SourceId, Id, StringComparison.Ordinal))
        {
            throw new ArgumentException("The reference was not issued by this source.", nameof(reference));
        }

        if (reference.OccurrenceId is null && PathComparer.Equals(reference.Path, LevelEntry.Reference.Path))
        {
            return ValueTask.FromResult<Stream>(new MemoryStream(_dataFileBytes, false));
        }

        if (reference.OccurrenceId is not { } occurrence || !_issued.TryGetValue(occurrence, out var node) ||
            !PathComparer.Equals(reference.Path, ReferencePath(node)))
        {
            throw new ArgumentException("The reference was not issued by this source.", nameof(reference));
        }

        if (ReferenceEquals(node, _preReadNode) && Interlocked.Exchange(ref _preReadBytes, null) is { } preRead)
        {
            return ValueTask.FromResult<Stream>(new MemoryStream(preRead, false));
        }

        if (ClassicCompanionDirectory.LooseFilePath(_session, node) is { } loose)
        {
            return ValueTask.FromResult<Stream>(new FileStream(loose, FileMode.Open, FileAccess.Read, FileShare.Read));
        }

        var read = BosLevelPreviewSource.ReadBounded(_session.FileSystem, node.VirtualPath,
            BosLevelPreviewSource.MaximumClumpBytes) ?? throw new InvalidDataException(string.Create(
            CultureInfo.InvariantCulture,
            $"{node.VirtualPath}: absent, unreadable, or larger than the " +
            $"{BosLevelPreviewSource.MaximumClumpBytes}-byte clump bound."));
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult<Stream>(new MemoryStream(read.Data, false));
    }

    /// <summary>Forgets every issued occurrence and the unserved level clump bytes; the session stays its owner's.</summary>
    /// <returns>A completed task.</returns>
    public ValueTask DisposeAsync()
    {
        _issued.Clear();
        _preReadBytes = null;
        return ValueTask.CompletedTask;
    }

    /// <summary>A node's virtual path with <c>/</c> separators, the form the scene reader parses a chapter from.</summary>
    private static string ReferencePath(AssetNode node)
    {
        return node.VirtualPath.Replace('\\', '/');
    }

    /// <summary>Issues one occurrence of a clump node.</summary>
    private ModelSourceItem Issue(AssetNode node)
    {
        var occurrence = Interlocked.Increment(ref _nextOccurrence).ToString(CultureInfo.InvariantCulture);
        _issued[occurrence] = node;
        return new ModelSourceItem(this, new AssetEntry(new AssetReference(Id, ReferencePath(node), occurrence),
            node.Size, Provenance: node.VirtualPath));
    }
}
