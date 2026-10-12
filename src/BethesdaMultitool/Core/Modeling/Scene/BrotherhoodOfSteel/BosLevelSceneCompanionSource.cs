using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.CompilerServices;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The <c>scene</c> command's companion source for Brotherhood of Steel levels (BoS level plan, slice S4: "Extend
///     ClassicModelCompanions (or a BoS companion source) to serve these from a build directory and from a mounted disc
///     image"): it resolves the clump names the level reader asks for (<c>&lt;code&gt;.CLP</c>, <c>&lt;code&gt;_T.CLP</c>,
///     <c>&lt;code&gt;_S.CLP</c>, <c>GLOBAL.CLP</c>, <c>INVENTRY.CLP</c>, <c>GLOBAL_S.CLP</c>) beside the level file and
///     above it, and serves them within <see cref="BosLevelSceneFormat.MaximumClumpBytes" />. Any other name, and a clump
///     it does not find, falls through to the classic companions (<see cref="Compose" />).
/// </summary>
/// <remarks>
///     <para>
///         Where a name is looked for, without regard to case (the discs are case-insensitive, the PS2 tree upper case):
///         for a level inside a disc image the scene opened (<see cref="SceneArchiveSource.FileSystem" />), the level's
///         directory, its parent and its grandparent inside the image (<c>DATA/C1/BAR</c>, <c>DATA/C1</c>, <c>DATA</c>: the
///         layout <c>&lt;root&gt;/&lt;chapter&gt;/&lt;code&gt;/</c> of spec 1); for a level that is a file on disk (its
///         entry's provenance is a full path: a loose file or a directory batch), the same three directories on disk and
///         then each explicit data root. The first directory that holds the name answers; more than one match there (a
///         case-sensitive file system) is returned as an ambiguity the reader reports.
///     </para>
///     <para>
///         Serving: a file on disk opens as a <see cref="FileStream" />, which the reader reads by header, table and section
///         only (a <c>_T</c> clump reaches 37 MB); a disc entry is read whole within the bound, because the image's file
///         system serves bytes, not streams. The source borrows the disc's file system: the scene workflow keeps the disc
///         open until the operation and every returned handle are finished, as it does for the classic companions.
///     </para>
/// </remarks>
internal sealed class BosLevelSceneCompanionSource : IModelCompanionSource
{
    private const string ClumpExtension = ".CLP";
    private const string DiscPrefix = "disc";
    private const string FilePrefix = "file";

    /// <summary>The level directory and how many directories above it are searched.</summary>
    private const int DirectoryLevels = 3;

    private readonly IReadOnlyList<string> _dataRoots;
    private readonly ConcurrentDictionary<string, (string Path, string Location, long Length, IGameFileSystem? FileSystem)>
        _issued = new(StringComparer.Ordinal);
    private long _nextOccurrence;

    /// <summary>Creates the source.</summary>
    /// <param name="dataRoots">The explicit data roots (<c>--data-root</c>), searched after the level's own directories.</param>
    public BosLevelSceneCompanionSource(IReadOnlyList<string> dataRoots)
    {
        ArgumentNullException.ThrowIfNull(dataRoots);
        _dataRoots = [.. dataRoots.Select(Path.GetFullPath)];
        Id = "bmt-bos-level-companions-" + Guid.NewGuid().ToString("N");
    }

    /// <inheritdoc />
    public string Id { get; }

    /// <inheritdoc />
    public string DisplayName => "Brotherhood of Steel level clumps";

    /// <inheritdoc />
    public StringComparer PathComparer => StringComparer.OrdinalIgnoreCase;

    /// <summary>
    ///     A resolver that asks <paramref name="levels" /> first and <paramref name="fallback" /> when it finds nothing, so
    ///     every name the classic readers ask for resolves exactly as before.
    /// </summary>
    /// <param name="levels">The Brotherhood of Steel source.</param>
    /// <param name="fallback">The classic companions.</param>
    /// <returns>The composed resolver.</returns>
    public static ModelCompanionResolver Compose(BosLevelSceneCompanionSource levels, IModelCompanionSource fallback)
    {
        ArgumentNullException.ThrowIfNull(levels);
        ArgumentNullException.ThrowIfNull(fallback);
        return async (owner, name, cancellationToken) =>
        {
            var found = await levels.ResolveAsync(owner, name, cancellationToken).ConfigureAwait(false);
            return found.Count > 0
                ? found
                : await fallback.ResolveAsync(owner, name, cancellationToken).ConfigureAwait(false);
        };
    }

    /// <inheritdoc />
    public ValueTask<IReadOnlyList<ModelSourceItem>> ResolveAsync(ModelSourceItem owner, string name,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(owner);
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny(['/', '\\']) >= 0 ||
            !name.EndsWith(ClumpExtension, StringComparison.OrdinalIgnoreCase))
        {
            return ValueTask.FromResult<IReadOnlyList<ModelSourceItem>>([]);
        }

        if (owner.Source is SceneArchiveSource disc)
        {
            return ValueTask.FromResult<IReadOnlyList<ModelSourceItem>>(
                FromDisc(disc.FileSystem, owner.Reference.Path, name, cancellationToken));
        }

        var directories = new List<string>();
        if (owner.Entry.Provenance is { } provenance && Path.IsPathFullyQualified(provenance) &&
            File.Exists(provenance))
        {
            var directory = Path.GetDirectoryName(provenance);
            for (var level = 0; level < DirectoryLevels && !string.IsNullOrEmpty(directory); level++)
            {
                directories.Add(directory);
                directory = Path.GetDirectoryName(directory);
            }
        }

        directories.AddRange(_dataRoots);
        foreach (var directory in directories)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var found = FromDirectory(directory, name);
            if (found.Count > 0)
            {
                return ValueTask.FromResult<IReadOnlyList<ModelSourceItem>>(found);
            }
        }

        return ValueTask.FromResult<IReadOnlyList<ModelSourceItem>>([]);
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<AssetEntry> EnumerateAsync(string? prefix = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        var normalized = prefix is null ? null : AssetPath.Normalize(prefix);
        foreach (var (occurrence, issued) in _issued.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (normalized is null || issued.Path.StartsWith(normalized, StringComparison.OrdinalIgnoreCase))
            {
                yield return new AssetEntry(new AssetReference(Id, issued.Path, occurrence), issued.Length,
                    Provenance: issued.Location);
            }
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException">The reference was not issued by this source.</exception>
    /// <exception cref="InvalidDataException">A disc entry is absent, unreadable or larger than the bound.</exception>
    public ValueTask<Stream> OpenReadAsync(AssetReference reference, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reference);
        cancellationToken.ThrowIfCancellationRequested();
        if (!string.Equals(reference.SourceId, Id, StringComparison.Ordinal) || reference.OccurrenceId is not { } occurrence ||
            !_issued.TryGetValue(occurrence, out var issued) || !PathComparer.Equals(issued.Path, reference.Path))
        {
            throw new ArgumentException("The reference was not issued by this source.", nameof(reference));
        }

        if (issued.FileSystem is { } fileSystem)
        {
            var read = fileSystem.TryReadAllBytesBounded(issued.Location, BosLevelSceneFormat.MaximumClumpBytes) ??
                       throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                           $"{issued.Location}: absent, unreadable, or larger than the {BosLevelSceneFormat.MaximumClumpBytes}-byte clump bound."));
            cancellationToken.ThrowIfCancellationRequested();
            return ValueTask.FromResult<Stream>(new MemoryStream(read.Data, writable: false));
        }

        return ValueTask.FromResult<Stream>(new FileStream(issued.Location, FileMode.Open, FileAccess.Read,
            FileShare.Read));
    }

    /// <summary>Forgets every issued occurrence; the borrowed disc file systems stay their owners'.</summary>
    /// <returns>A completed task.</returns>
    public ValueTask DisposeAsync()
    {
        _issued.Clear();
        return ValueTask.CompletedTask;
    }

    /// <summary>The clump <paramref name="name" /> inside the disc, beside the level or above it.</summary>
    private List<ModelSourceItem> FromDisc(IGameFileSystem fileSystem, string levelPath, string name,
        CancellationToken cancellationToken)
    {
        var directory = levelPath.Contains('/', StringComparison.Ordinal)
            ? levelPath[..levelPath.LastIndexOf('/')]
            : string.Empty;
        for (var level = 0; level < DirectoryLevels; level++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var candidate = directory.Length == 0 ? name : string.Join('/', directory, name);
            if (fileSystem.TryStat(candidate) is { } entry)
            {
                return [Issue(DiscPrefix, candidate, name, entry.Size, fileSystem)];
            }

            if (directory.Length == 0)
            {
                break;
            }

            directory = directory.Contains('/', StringComparison.Ordinal)
                ? directory[..directory.LastIndexOf('/')]
                : string.Empty;
        }

        return [];
    }

    /// <summary>Every file of <paramref name="directory" /> named <paramref name="name" /> without regard to case.</summary>
    private List<ModelSourceItem> FromDirectory(string directory, string name)
    {
        var found = new List<ModelSourceItem>();
        if (!Directory.Exists(directory))
        {
            return found;
        }

        try
        {
            foreach (var file in Directory.EnumerateFiles(directory))
            {
                if (string.Equals(Path.GetFileName(file), name, StringComparison.OrdinalIgnoreCase))
                {
                    found.Add(Issue(FilePrefix, file, Path.GetFileName(file), new FileInfo(file).Length, null));
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return [];
        }

        return found;
    }

    /// <summary>Issues one occurrence: a virtual path <c>&lt;prefix&gt;/&lt;n&gt;/&lt;file&gt;</c> bound to its location.</summary>
    private ModelSourceItem Issue(string prefix, string location, string fileName, long length,
        IGameFileSystem? fileSystem)
    {
        var occurrence = Interlocked.Increment(ref _nextOccurrence).ToString(CultureInfo.InvariantCulture);
        var path = string.Join('/', prefix, occurrence, fileName);
        _issued[occurrence] = (path, location, length, fileSystem);
        return new ModelSourceItem(this, new AssetEntry(new AssetReference(Id, path, occurrence), length,
            Provenance: location));
    }
}
