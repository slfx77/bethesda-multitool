using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Where a classic preview looks for the files that sit beside the one it shows: the mesh, texture
///     and sprite archives a level or a mesh resolves against.
///     <para>
///         A browse session reaches the previews in two shapes. The archive route opens ONE file (a
///         <c>BLOCKS.BSA</c> or a <c>BS6.BSA</c>), and its companions sit beside it. Explore (since
///         2026-10-02) opens the whole game at its INSTALL ROOT through
///         <see cref="AssetBrowseSession.TryOpenGameRoot" />, and for Daggerfall and Battlespire the
///         archives are not there: they live one level down, in the directory the profile declares as
///         <see cref="GameProfile.ClassicLooseRoot" /> (<c>ARENA2</c> under <c>DF\DAGGER</c>,
///         <c>GAMEDATA</c> under the Battlespire root). ⛔ Reading them from the root found no
///         <c>ARCH3D.BSA</c> and no <c>3D.BSA</c>, so every Daggerfall block and Battlespire level opened
///         from Explore resolved no geometry, and every Battlespire mesh opened there came out bare.
///     </para>
/// </summary>
internal static class ClassicCompanionDirectory
{
    /// <summary>
    ///     The opened directory itself, or the directory holding an opened file.
    ///     <para>
    ///         ⚠ Never the parent of a DIRECTORY source: for a session opened on a game root that walks
    ///         above the install, so Redguard's <c>3dart</c> and Arena's <c>GLOBAL.BSA</c> are never found.
    ///     </para>
    /// </summary>
    /// <param name="sourcePath">The session's <see cref="AssetBrowseSession.SourcePath" />.</param>
    /// <returns>The directory, or null for a file path with no parent.</returns>
    public static string? SourceDirectory(string sourcePath)
    {
        ArgumentNullException.ThrowIfNull(sourcePath);

        var fullSourcePath = Path.GetFullPath(sourcePath);
        return Directory.Exists(fullSourcePath) ? fullSourcePath : Path.GetDirectoryName(fullSourcePath);
    }

    /// <summary>
    ///     Where <paramref name="node" />'s own file sits on disk, or null when it has none there: a folder, an entry
    ///     read out of an archive, or an entry whose layer and path do not name an existing file.
    ///     <para>
    ///         Redguard walks from here to its <c>WORLD.INI</c>. The opened directory is not always above it: a Steam
    ///         install opened at its wrapper folder keeps the game one level DOWN, in <c>Redguard</c>, and Explore opens
    ///         that wrapper as a plain folder, so only the map's own location reaches the data root.
    ///     </para>
    /// </summary>
    /// <param name="session">The session <paramref name="node" /> belongs to.</param>
    /// <param name="node">The selected node.</param>
    /// <returns>The host path of the copy the session reads, or null.</returns>
    public static string? LooseFilePath(AssetBrowseSession session, AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(node);

        if (node.Kind == AssetNodeKind.Folder || session.FileSystem.TryStat(node.VirtualPath) is not { } entry
            || !Directory.Exists(entry.Source))
        {
            return null;
        }

        // A loose layer labels its entries with its root directory, and that root joined to the entry's path names
        // the file. An archive's label is the archive file, and a prefixed layer's path carries its mount name, so
        // neither joins to a file and both fall out here as null.
        return HostPath.TryResolveExisting(entry.Source, entry.Path) is { } path && File.Exists(path)
            ? Path.GetFullPath(path)
            : null;
    }

    /// <summary>
    ///     The directory a game's archives are read from: for an opened install root whose profile names a
    ///     <see cref="GameProfile.ClassicLooseRoot" /> that exists, that directory; otherwise
    ///     <see cref="SourceDirectory" />. The loose root is resolved the way
    ///     <c>GameFileSystem.OpenGameRoot</c> mounts it (<see cref="HostPath.ResolveDirectory" />), so the
    ///     archives read here are the ones the session's tree lists.
    /// </summary>
    /// <param name="sourcePath">The session's <see cref="AssetBrowseSession.SourcePath" />.</param>
    /// <param name="profile">The session's <see cref="AssetBrowseSession.Profile" />; null for a plain folder or archive.</param>
    /// <returns>The directory, or null for a file path with no parent.</returns>
    public static string? ArchiveDirectory(string sourcePath, GameProfile? profile)
    {
        ArgumentNullException.ThrowIfNull(sourcePath);

        var fullSourcePath = Path.GetFullPath(sourcePath);
        if (!Directory.Exists(fullSourcePath))
        {
            // A file-backed source: an opened BLOCKS.BSA or BS6.BSA keeps the directory it sits in.
            return Path.GetDirectoryName(fullSourcePath);
        }

        if (profile is null || profile.ClassicLooseRoot.Length == 0)
        {
            return fullSourcePath;
        }

        var looseRoot = HostPath.ResolveDirectory(fullSourcePath, profile.ClassicLooseRoot);
        return Directory.Exists(looseRoot) ? looseRoot : fullSourcePath;
    }
}
