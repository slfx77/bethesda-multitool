using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Worlds.Tactics;

/// <summary>One copy of a mission in one layer of the install's mount.</summary>
/// <param name="Path">The virtual path as the layer spells it (backslash-separated, relative to <c>core</c>).</param>
/// <param name="LayerIndex">The layer holding the copy, in the mount's precedence order (0 is the loose tree).</param>
/// <param name="ArchiveName">The <c>.bos</c> file name, or null for a loose copy.</param>
/// <param name="Source">Where the copy lives, for display: <c>mis-core_A.bos: campaigns/...</c> or <c>core/campaigns/...</c>.</param>
/// <param name="Size">The file's size in bytes as its layer lists it.</param>
internal sealed record TacticsWorldMissionFile(string Path, int LayerIndex, string? ArchiveName, string Source, long Size)
{
    /// <summary>The name of the layer holding the copy: the archive's file name, or <c>loose</c>.</summary>
    public string LayerKey => ArchiveName ?? TacticsWorldInstall.LooseLayerKey;
}

/// <summary>An archive of the mount that does not open, so any mission in it cannot be listed.</summary>
/// <param name="ArchiveName">The archive's file name.</param>
/// <param name="Reason">Why it is listed.</param>
internal sealed record TacticsWorldUnreadableArchive(string ArchiveName, string Reason);

/// <summary>The mission copies of a mount and the archives it could not open.</summary>
/// <param name="Missions">Every mission copy, layer by layer in precedence order.</param>
/// <param name="UnreadableArchives">Every archive layer that does not open.</param>
internal sealed record TacticsWorldListing(
    IReadOnlyList<TacticsWorldMissionFile> Missions,
    IReadOnlyList<TacticsWorldUnreadableArchive> UnreadableArchives);

/// <summary>
///     A Fallout Tactics install as the world adapter reads it: the install's own mount
///     (<see cref="GameFileSystem.OpenGameRoot" /> with the Fallout Tactics profile, the loose <c>core</c> tree over every
///     <c>core\*.bos</c> archive in file-name order, exactly what Explore and the record source mount), which serves both the
///     missions and the <c>tiles/...</c> paths a mission names.
/// </summary>
/// <remarks>
///     <para>
///         <b>The population is the mount's layers, each walked once.</b> Every <c>.mis</c> in every layer is one copy: the
///         loose tree's (25 on retail: 12 campaign missions, the editor's example and 12 multiplayer maps) and each archive's
///         (103 on retail, in <c>Mis-Main_0.bos</c> and the six <c>mis-*.bos</c>), 128 in all. The archives are the profile's
///         one glob, so no archive is listed twice whatever the case of its name (a <c>mis*.bos</c> plus <c>Mis*.bos</c>
///         enumeration lists each mission archive twice on Windows). The extension is checked in managed code, not by a
///         file pattern.
///     </para>
///     <para>
///         <b>Which copy the game loads</b> is the mount's precedence, read off the layer order rather than restated: the
///         lowest layer holding a path wins, so a loose file shadows an archived one (the 1.27 patch's 12 overrides).
///     </para>
/// </remarks>
internal sealed class TacticsWorldInstall : IDisposable
{
    /// <summary>The mission extension.</summary>
    public const string MissionExtension = ".mis";

    /// <summary>The layer key of the loose tree.</summary>
    public const string LooseLayerKey = "loose";

    /// <summary>Why an archive that does not open is listed.</summary>
    public const string UnreadableReason =
        "the archive does not open, so the mount treats it as empty and any mission in it is missing here";

    /// <summary>Virtual paths use backslashes; a path from elsewhere may use slashes.</summary>
    private static readonly char[] PathSeparators = ['\\', '/'];

    private readonly LayeredGameFileSystem _files;
    private bool _disposed;

    private TacticsWorldInstall(string root, LayeredGameFileSystem files)
    {
        Root = root;
        _files = files;
    }

    /// <summary>The install root (the directory holding <c>BOS.exe</c> and <c>core</c>).</summary>
    public string Root { get; }

    /// <summary>Mounts an install.</summary>
    /// <param name="root">The install root's full path.</param>
    /// <returns>The install, which the caller disposes.</returns>
    /// <exception cref="DirectoryNotFoundException">The install has no <c>core</c> directory.</exception>
    public static TacticsWorldInstall Open(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        var profile = GameProfiles.For(BethesdaGame.FalloutTactics);
        var core = HostPath.ResolveDirectory(root, profile.ClassicLooseRoot);
        if (!Directory.Exists(core) && !TacticsDiscFileSystem.IsDiscRoot(root))
        {
            throw new DirectoryNotFoundException("The Fallout Tactics install has no core directory: " + core);
        }

        return new TacticsWorldInstall(root, GameFileSystem.OpenGameRoot(profile, root));
    }

    /// <summary>Whether a virtual path names a mission (by its extension, compared in managed code).</summary>
    /// <param name="path">The path.</param>
    /// <returns>True for a <c>.mis</c> with a name before the extension.</returns>
    public static bool IsMissionPath(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var name = path[(path.LastIndexOfAny(PathSeparators) + 1)..];
        return name.Length > MissionExtension.Length &&
               name.EndsWith(MissionExtension, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Every mission copy of the mount, layer by layer, and the archives that do not open.</summary>
    /// <param name="cancellationToken">Cancels between layers.</param>
    /// <returns>The listing.</returns>
    public TacticsWorldListing List(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var missions = new List<TacticsWorldMissionFile>();
        var unreadable = new List<TacticsWorldUnreadableArchive>();
        for (var index = 0; index < _files.Layers.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var layer = _files.Layers[index];
            string? archive = null;
            if (layer is ArchiveFileSystem archiveLayer && !TacticsDiscFileSystem.IsCabinetLooseLayer(layer))
            {
                archive = Path.GetFileName(archiveLayer.Label);
                if (!Opens(archiveLayer))
                {
                    unreadable.Add(new TacticsWorldUnreadableArchive(archive, UnreadableReason));
                    continue;
                }
            }

            var looseRoot = archive is null ? LooseDisplayRoot(layer) : null;
            foreach (var entry in layer.EnumerateFiles().Where(static entry => IsMissionPath(entry.Path)))
            {
                var display = entry.Path.Replace('\\', '/');
                var source = archive is null ? looseRoot + display : archive + ": " + display;
                missions.Add(new TacticsWorldMissionFile(entry.Path, index, archive, source, entry.Size));
            }
        }

        return new TacticsWorldListing(missions, unreadable);
    }

    /// <summary>Reads one copy from its own layer (a shadowed copy is read from its archive, not from the winner's).</summary>
    /// <param name="file">The copy.</param>
    /// <returns>The bytes, or null when the layer cannot supply them.</returns>
    public byte[]? Read(TacticsWorldMissionFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _files.Layers[file.LayerIndex].TryReadAllBytes(file.Path);
    }

    /// <summary>Reads a file a mission names (a <c>tiles/...</c> path) through the whole mount, as the game resolves it.</summary>
    /// <param name="path">The virtual path.</param>
    /// <returns>The bytes, or null.</returns>
    public byte[]? ReadMounted(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _files.TryReadAllBytes(path);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _files.Dispose();
    }

    /// <summary>
    ///     Whether an archive layer opens. A lazy layer that fails to open with one of the failures it tolerates behaves as
    ///     empty in the mount and its <see cref="ArchiveFileSystem.Reader" /> throws <see cref="InvalidOperationException" />;
    ///     any other open failure propagates from the reader, and is listed the same way here rather than failing the catalog.
    /// </summary>
    private static bool Opens(ArchiveFileSystem layer)
    {
        try
        {
            _ = layer.Reader;
            return true;
        }
        catch (Exception error) when (error is InvalidOperationException or IOException or InvalidDataException
                                          or NotSupportedException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>The loose layer's root relative to the install root, with a trailing slash (<c>core/</c>).</summary>
    private string LooseDisplayRoot(IGameFileSystem layer)
    {
        if (TacticsDiscFileSystem.IsCabinetLooseLayer(layer))
        {
            return "data1.hdr: core/";
        }

        var relative = Path.GetRelativePath(Root, layer.Label).Replace('\\', '/');
        if (relative.StartsWith("../", StringComparison.Ordinal) && Path.GetDirectoryName(Root) is { } parent)
        {
            relative = Path.GetRelativePath(parent, layer.Label).Replace('\\', '/');
        }

        return relative is "." or "" ? string.Empty : relative.TrimEnd('/') + "/";
    }
}
