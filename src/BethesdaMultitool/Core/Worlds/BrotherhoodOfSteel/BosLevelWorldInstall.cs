using System.Globalization;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;

/// <summary>
///     A Brotherhood of Steel install as the world adapter reads it: a loose tree (the PS2 build folder, which holds
///     <c>SYSTEM.CNF</c> and <c>DATA/</c>, or the Xbox disc's <c>extracted</c> folder, which holds <c>default.xbe</c> and
///     <c>resx/</c>) or a disc image (the PS2 <c>.iso</c> or <c>.chd</c>, the Xbox <c>.iso</c>, <c>.xiso</c> or <c>.chd</c>,
///     <see cref="SceneDiscImage" />), with its level directories found by the S1 locator (<see cref="BosLevelLocator" />).
/// </summary>
/// <remarks>
///     <para>
///         Reads, each bounded: a level file within <see cref="MaximumDataFileBytes" /> and a string database within
///         <see cref="MaximumStringDatabaseBytes" />; a clump of a loose tree opens as a seekable file stream read by header,
///         table and section only, while a disc entry is read whole within <see cref="MaximumClumpBytes" /> (the image's file
///         system serves bytes, not streams), exactly as the <c>scene</c> command and the Assets preview read a disc.
///     </para>
///     <para>
///         The scene reader reads a level through <see cref="CreateLevelItem" />: the level file as an item of a folder
///         source over the tree (its provenance the file's full path) or of the <c>scene</c> command's disc-image source
///         (<see cref="SceneArchiveSource" />), so the reader's clump companions (<see cref="BosLevelSceneCompanionSource" />)
///         resolve exactly as they do for the <c>scene</c> command: beside the level and above it, on disk or in the image.
///     </para>
///     <para>
///         Not thread-safe; the world source uses it one load at a time. Disposing it closes the disc image.
///     </para>
/// </remarks>
internal sealed class BosLevelWorldInstall : IAsyncDisposable
{
    /// <summary>The level file's bound (<see cref="BosLevelSceneFormat.MaximumSourceBytes" />: 1 MiB).</summary>
    public const int MaximumDataFileBytes = BosLevelSceneFormat.MaximumSourceBytes;

    /// <summary>A string database's bound: 1 MiB (the largest retail level database is 16,384 bytes, LAB_2A).</summary>
    public const int MaximumStringDatabaseBytes = 1024 * 1024;

    /// <summary>One clump's bound when it is read whole (<see cref="BosLevelSceneFormat.MaximumClumpBytes" />: 64 MiB).</summary>
    public const int MaximumClumpBytes = BosLevelSceneFormat.MaximumClumpBytes;

    private readonly SceneArchiveSource? _disc;
    private readonly FolderAssetSource? _folder;
    private readonly BosLevelLocator _locator;
    private readonly BosDirectoryTree? _loose;

    private BosLevelWorldInstall(string root, FolderAssetSource? folder, BosDirectoryTree? loose,
        SceneArchiveSource? disc, BosLevelLocator locator)
    {
        Root = root;
        _folder = folder;
        _loose = loose;
        _disc = disc;
        _locator = locator;
    }

    /// <summary>The install root: the tree's directory or the disc image's file.</summary>
    public string Root { get; }

    /// <summary>Whether the install is a disc image, whose clumps are read whole.</summary>
    public bool IsDiscImage => _disc is not null;

    /// <summary>Every level directory the locator found, ordered by data root, chapter and code.</summary>
    public IReadOnlyList<BosLevelDirectory> Levels => _locator.Levels;

    /// <summary>Opens a tree or a disc image and lists its files (a disc image is mounted here).</summary>
    /// <param name="root">The install root.</param>
    /// <returns>The install, which the caller disposes.</returns>
    /// <exception cref="DirectoryNotFoundException">The root is neither a directory nor a file.</exception>
    /// <exception cref="InvalidDataException">The root is a file that is no disc image the scene reader opens.</exception>
    public static BosLevelWorldInstall Open(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        var full = Path.GetFullPath(root);
        if (Directory.Exists(full))
        {
            var loose = new BosDirectoryTree(full);
            return new BosLevelWorldInstall(full, new FolderAssetSource(full), loose, null, new BosLevelLocator(loose));
        }

        if (!File.Exists(full))
        {
            throw new DirectoryNotFoundException("The Brotherhood of Steel install does not exist: " + root);
        }

        if (!SceneDiscImage.IsDiscImage(full))
        {
            throw new InvalidDataException("The Brotherhood of Steel install " + root + " is neither a directory nor " +
                                           SceneDiscImage.Kinds + ".");
        }

        var disc = new SceneArchiveSource(full, BosLevelSceneFormat.MaximumSourceBytes);
        try
        {
            return new BosLevelWorldInstall(full, null, null, disc,
                new BosLevelLocator(new DiscTree(disc.FileSystem, full)));
        }
        catch
        {
            disc.DisposeAsync().AsTask().GetAwaiter().GetResult();
            throw;
        }
    }

    /// <summary>The tree's own spelling of a path, matched without regard to case, or null when it holds none.</summary>
    /// <param name="path">A <c>/</c>- or <c>\</c>-separated tree path.</param>
    /// <returns>The tree path, or null.</returns>
    public string? Resolve(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return _locator.Resolve(path);
    }

    /// <summary>The tree path of a file beside a level's file, matched without regard to case, or null.</summary>
    /// <param name="level">The level directory.</param>
    /// <param name="fileName">The file name.</param>
    /// <returns>The tree path, or null.</returns>
    public string? Sibling(BosLevelDirectory level, string fileName)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        return Resolve(string.Join('/', level.DirectoryPath, fileName));
    }

    /// <summary>Reads a file whole within a bound, or says why it does not read.</summary>
    /// <param name="path">A tree path the install listed.</param>
    /// <param name="maximumBytes">The bound.</param>
    /// <param name="reason">Why the file does not read, or empty.</param>
    /// <returns>The bytes, or null.</returns>
    public byte[]? ReadBounded(string path, int maximumBytes, out string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumBytes);
        var refusal = string.Create(CultureInfo.InvariantCulture,
            $"{path} is absent, unreadable or larger than the {maximumBytes}-byte bound");
        reason = string.Empty;
        try
        {
            if (_disc is { } disc)
            {
                var read = disc.FileSystem.TryReadAllBytesBounded(path, maximumBytes);
                if (read is not null && read.Data.Length <= maximumBytes)
                {
                    return read.Data;
                }

                reason = refusal;
                return null;
            }

            using var stream = _loose!.OpenRead(path);
            if (stream is null || stream.Length > maximumBytes)
            {
                reason = refusal;
                return null;
            }

            var bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
            return bytes;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            reason = path + ": " + error.Message;
            return null;
        }
    }

    /// <summary>
    ///     A loose tree's file as a seekable stream the caller disposes, or null for a disc image (whose entries are read
    ///     whole) and for a file that does not open.
    /// </summary>
    /// <param name="path">A tree path the install listed.</param>
    /// <returns>The stream, or null.</returns>
    public Stream? TryOpenSeekable(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (_loose is null)
        {
            return null;
        }

        try
        {
            return _loose.OpenRead(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    ///     How a clump is opened for one level load: a loose tree's file reopened as a seekable stream for every read, a disc
    ///     entry read whole once (within <see cref="MaximumClumpBytes" />) and served from those bytes; null with the reason
    ///     when it does not read.
    /// </summary>
    /// <param name="path">A tree path the install listed.</param>
    /// <param name="reason">Why the clump does not open, or empty.</param>
    /// <returns>A factory of fresh seekable streams the caller disposes, or null.</returns>
    public Func<Stream>? ClumpOpener(string path, out string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (_loose is { } loose)
        {
            using (var probe = TryOpenSeekable(path))
            {
                if (probe is null)
                {
                    reason = path + " does not open";
                    return null;
                }
            }

            reason = string.Empty;
            return () => loose.OpenRead(path) ??
                         throw new FileNotFoundException("The install no longer holds " + path + ".");
        }

        var bytes = ReadBounded(path, MaximumClumpBytes, out reason);
        if (bytes is null)
        {
            return null;
        }

        return () => new MemoryStream(bytes, false);
    }

    /// <summary>
    ///     The level file as the scene reader's item (see the type remarks): its path is the tree path, so the reader takes
    ///     the chapter from it as the <c>scene</c> command and the Assets preview do.
    /// </summary>
    /// <param name="level">The level directory.</param>
    /// <param name="length">The level file's length.</param>
    /// <returns>The item, borrowing the install's source.</returns>
    public ModelSourceItem CreateLevelItem(BosLevelDirectory level, long length)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        if (_disc is { } disc)
        {
            return new ModelSourceItem(disc,
                new AssetEntry(new AssetReference(disc.Id, level.DataFilePath), length, Provenance: Root));
        }

        var folder = _folder!;
        var full = Path.GetFullPath(Path.Combine(Root, level.DataFilePath.Replace('/', Path.DirectorySeparatorChar)));
        return new ModelSourceItem(folder,
            new AssetEntry(new AssetReference(folder.Id, level.DataFilePath), length, Provenance: full));
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_disc is not null)
        {
            await _disc.DisposeAsync().ConfigureAwait(false);
        }

        if (_folder is not null)
        {
            await _folder.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    ///     A disc image's files as the S1 locator lists them: every entry with <c>/</c> separators; a read is a bounded whole
    ///     read within <see cref="MaximumClumpBytes" />.
    /// </summary>
    /// <param name="fileSystem">The mounted image's file system, borrowed.</param>
    /// <param name="label">The image's path.</param>
    private sealed class DiscTree(IGameFileSystem fileSystem, string label) : IBosFileTree
    {
        /// <inheritdoc />
        public string Label => label;

        /// <inheritdoc />
        public IEnumerable<string> EnumerateFiles()
        {
            return fileSystem.EnumerateFiles().Select(static entry => entry.Path.Replace('\\', '/'));
        }

        /// <inheritdoc />
        public Stream? OpenRead(string path)
        {
            ArgumentNullException.ThrowIfNull(path);
            var read = fileSystem.TryReadAllBytesBounded(path, MaximumClumpBytes);
            return read is null ? null : new MemoryStream(read.Data, false);
        }
    }
}
