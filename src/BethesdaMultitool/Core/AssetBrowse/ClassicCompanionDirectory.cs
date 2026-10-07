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
