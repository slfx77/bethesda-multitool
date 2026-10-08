using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Worlds.OblivionMobile;

/// <summary>
///     The files of an Oblivion mobile install as the world adapter reads them: the MIDlet JAR itself (a J2ME title IS its
///     JAR, which is how Explore opens it, <c>AssetBrowseSession.TryOpenGameArchive</c>) or the directory it was unpacked
///     into (<c>AssetBrowseSession.TryOpenGameRoot</c>), mounted once and indexed by bare file name.
/// </summary>
/// <remarks>
///     <para>
///         <b>Mounts.</b> A file is mounted through <see cref="GameFileSystem.OpenArchive" /> (the archive probe chain, whose
///         plain PKZIP reader claims a JAR); a directory through <see cref="GameFileSystem.OpenGameRoot" /> with the Oblivion
///         mobile profile, a loose tree. The two mounts expose the same files (retail: the 124 entries of the JAR and the
///         124 files unpacked from it are byte-identical, measured 2026-10-08).
///     </para>
///     <para>
///         <b>Names.</b> The JAR keeps its data flat at the root (only the MIDlet classes and the manifest sit in folders),
///         and the scripts write resource paths as <c>/name.ext</c>, so the bare file name is the identity both mounts and
///         the game agree on, as the record source and the classic 2D pane key them. Names match without regard to case;
///         two entries with one bare name keep the first in path order.
///     </para>
///     <para>
///         <b>Budget.</b> Every read is bounded to <see cref="MaximumFileBytes" />: the engine reads each level resource
///         into one 6,144-byte buffer and the largest retail file of any family the adapter reads is a 6,633-byte PNG sheet
///         (<c>ts5.png</c>), so the bound only refuses a file the game could never have loaded.
///     </para>
///     <para>Multi-byte data in every file read through here is BIG-endian (Java <c>DataInputStream</c>).</para>
/// </remarks>
internal sealed class OblivionMobileWorldInstall : IDisposable
{
    /// <summary>The largest file the adapter reads, in bytes.</summary>
    public const long MaximumFileBytes = 1 << 20;

    private readonly IGameFileSystem _files;
    private readonly Dictionary<string, string> _paths;

    private OblivionMobileWorldInstall(IGameFileSystem files, Dictionary<string, string> paths)
    {
        _files = files;
        _paths = paths;
    }

    /// <summary>Mounts an install and indexes its files.</summary>
    /// <param name="root">The JAR's path, or the directory the JAR was unpacked into.</param>
    /// <returns>The install, which the caller disposes.</returns>
    /// <exception cref="FileNotFoundException">Neither a file nor a directory exists at the path.</exception>
    public static OblivionMobileWorldInstall Open(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        IGameFileSystem files;
        if (File.Exists(root))
        {
            files = GameFileSystem.OpenArchive(root);
        }
        else if (Directory.Exists(root))
        {
            files = GameFileSystem.OpenGameRoot(GameProfiles.For(BethesdaGame.OblivionMobile), root);
        }
        else
        {
            throw new FileNotFoundException("The Oblivion mobile install (a JAR or the directory it was unpacked into) " +
                                            "does not exist: " + root, root);
        }

        try
        {
            var paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in files.EnumerateFiles().OrderBy(static entry => entry.Path, StringComparer.OrdinalIgnoreCase))
            {
                paths.TryAdd(OblivionMobileAtlasPairing.FileNameOf(entry.Path), entry.Path);
            }

            return new OblivionMobileWorldInstall(files, paths);
        }
        catch
        {
            files.Dispose();
            throw;
        }
    }

    /// <summary>The bare names of the install's files with an extension, in ordinal order ignoring case.</summary>
    /// <param name="extension">The extension, with its dot.</param>
    /// <returns>The names.</returns>
    public IReadOnlyList<string> Names(string extension)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(extension);
        return _paths.Keys.Where(name => name.Length > extension.Length &&
                                         name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    /// <summary>Whether the install holds a file.</summary>
    /// <param name="name">The file's bare name, or a resource path whose last segment is one.</param>
    /// <returns>True when it does.</returns>
    public bool Contains(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _paths.ContainsKey(OblivionMobileAtlasPairing.FileNameOf(name));
    }

    /// <summary>
    ///     Reads a file, or returns null when the install does not hold it, cannot extract it, or it is larger than
    ///     <see cref="MaximumFileBytes" />.
    /// </summary>
    /// <param name="name">The file's bare name, or a resource path (<c>/ts_lvl1.png</c>) whose last segment is one.</param>
    /// <returns>The bytes, or null.</returns>
    public byte[]? Read(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _paths.TryGetValue(OblivionMobileAtlasPairing.FileNameOf(name), out var path)
            ? _files.TryReadAllBytesBounded(path, MaximumFileBytes)?.Data
            : null;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _files.Dispose();
    }
}
