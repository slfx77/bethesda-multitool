using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Formats.Mpeg2;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Finds the sound of a PlayStation 2 Brotherhood of Steel movie (<see cref="BosMovieSound" />): beside the movie
///     in its own source, where MOVIES.CLP holds six of the fourteen, then in the SFX.CLP that lies beside that clump
///     on the disc and holds the other eight.
/// </summary>
internal static class BosMovieSoundSource
{
    private const string ClumpExtension = ".clp";
    private const string SoundClump = "SFX.CLP";

    /// <summary>Reads a movie's sound.</summary>
    /// <param name="files">The source that holds the movie.</param>
    /// <param name="virtualPath">The movie's path in it.</param>
    /// <param name="cancellationToken">Observed while reading and decoding.</param>
    /// <returns>The sound or why it cannot play, or null for a movie without one.</returns>
    internal static Mpeg2MovieSound? TryLoad(IGameFileSystem files, string virtualPath,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(virtualPath);
        var folder = EnginePath.DirectoryName(virtualPath);
        return BosMovieSound.TryLoad(EnginePath.FileName(virtualPath), Read, cancellationToken);

        byte[]? Read(string name)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var beside = folder.Length == 0 ? name : folder + '\\' + name;
            return files.TryReadAllBytes(beside) ?? ReadFromSoundClump(files.TryStat(virtualPath)?.Source, name);
        }
    }

    /// <summary>A section of the sound clump beside a movie clump on disk, or null.</summary>
    private static byte[]? ReadFromSoundClump(string? movieClump, string name)
    {
        if (movieClump is null ||
            !Path.GetExtension(movieClump).Equals(ClumpExtension, StringComparison.OrdinalIgnoreCase) ||
            Path.GetDirectoryName(Path.GetFullPath(movieClump)) is not { } folder ||
            HostPath.TryResolveExisting(folder, SoundClump) is not { } path || !BosClumpBackend.TryProbe(path))
        {
            return null;
        }

        using var clump = BosClumpBackend.Open(path);
        var entry = clump.ListFiles()
            .FirstOrDefault(entry => entry.FullPath.Equals(name, StringComparison.OrdinalIgnoreCase));
        return entry is null ? null : clump.Extract(entry);
    }
}
