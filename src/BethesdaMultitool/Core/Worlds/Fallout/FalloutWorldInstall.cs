using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.Worlds.Fallout;

/// <summary>One map file the install resolves: its virtual path, its stem and the layer the winning copy comes from.</summary>
/// <param name="Path">The virtual path (<c>MAPS\HALLDED.MAP</c>), as the winning layer spells it.</param>
/// <param name="Stem">The file stem as that layer spells it.</param>
/// <param name="Source">The layer, for details: an archive's file name, or <c>loose DATA</c>.</param>
internal sealed record FalloutWorldMapFile(string Path, string Stem, string Source);

/// <summary>
///     A Fallout 1 or Fallout 2 install as the world adapter reads it: the layered mount the game's profile declares
///     (<see cref="GameFileSystem.OpenGameRoot" />), so a loose file shadows <c>patch*.dat</c> shadows <c>critter.dat</c>
///     shadows <c>master.dat</c> exactly as the game resolves it, and every read goes through it.
/// </summary>
/// <remarks>
///     <para>
///         <b>Maps.</b> The files directly under <c>MAPS\</c> with the <c>.MAP</c> extension, each once, the winning copy's
///         (retail Fallout 1: 72 from MASTER.DAT; Fallout 2: 155, 140 from master.dat and 15 from patch000.dat). The Steam
///         Fallout 1 install's loose <c>DATA\MAPS</c> holds only the high-resolution patch's <c>.edg</c> files, which are not
///         maps; saves' <c>.SAV</c> sidecars live under <c>SAVEGAME\</c> and are not listed.
///     </para>
///     <para>
///         <b>Lifetime.</b> The source opens the install once and disposes it, which releases the archive handles. Reads are
///         safe from any thread (the mount's contract); the source still runs one load at a time.
///     </para>
/// </remarks>
internal sealed class FalloutWorldInstall : IDisposable
{
    /// <summary>The directory maps live in.</summary>
    public const string MapDirectory = "MAPS";

    /// <summary>The map extension.</summary>
    public const string MapExtension = ".MAP";

    private FalloutWorldInstall(BethesdaGame game, string root, LayeredGameFileSystem files)
    {
        Game = game;
        Root = root;
        Files = files;
    }

    /// <summary>The game: Fallout 1 or Fallout 2.</summary>
    public BethesdaGame Game { get; }

    /// <summary>The install root the classic locator detected.</summary>
    public string Root { get; }

    /// <summary>The layered mount.</summary>
    public LayeredGameFileSystem Files { get; }

    /// <summary>Mounts an install.</summary>
    /// <param name="game">Fallout 1 or Fallout 2.</param>
    /// <param name="root">The install root (the directory holding MASTER.DAT and the loose data directory).</param>
    /// <returns>The install, which the caller disposes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The game is neither Fallout 1 nor Fallout 2.</exception>
    /// <exception cref="DirectoryNotFoundException">The root does not exist.</exception>
    public static FalloutWorldInstall Open(BethesdaGame game, string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        if (game is not (BethesdaGame.Fallout1 or BethesdaGame.Fallout2))
        {
            throw new ArgumentOutOfRangeException(nameof(game), game, "The Fallout world adapter serves Fallout 1 and 2.");
        }

        var full = System.IO.Path.GetFullPath(root);
        if (!Directory.Exists(full))
        {
            throw new DirectoryNotFoundException("The " + game + " install does not exist: " + root);
        }

        return new FalloutWorldInstall(game, full, GameFileSystem.OpenGameRoot(GameProfiles.For(game), full));
    }

    /// <summary>Reads a data-root-relative path through the mount.</summary>
    /// <param name="path">The path, with either separator (<c>ART/TILES/TILES.LST</c>).</param>
    /// <returns>The bytes, or null when no layer holds a readable copy.</returns>
    public byte[]? Read(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return Files.TryReadAllBytes(path);
    }

    /// <summary>The maps the install resolves (see the type remarks), in natural stem order.</summary>
    /// <param name="cancellationToken">Cancels the listing.</param>
    /// <returns>The map files.</returns>
    public IReadOnlyList<FalloutWorldMapFile> ListMaps(CancellationToken cancellationToken = default)
    {
        var maps = new List<FalloutWorldMapFile>();
        foreach (var entry in Files.EnumerateFiles(MapDirectory + "\\"))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!string.Equals(EnginePath.DirectoryName(entry.Path), MapDirectory, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(System.IO.Path.GetExtension(entry.Path), MapExtension, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var name = EnginePath.FileName(entry.Path);
            var stem = name[..^MapExtension.Length];
            if (stem.Length > 0)
            {
                maps.Add(new FalloutWorldMapFile(entry.Path, stem, SourceLabel(entry.Source)));
            }
        }

        return maps.OrderBy(static map => map.Stem, NaturalStringComparer.OrdinalIgnoreCase)
            .ThenBy(static map => map.Path, StringComparer.Ordinal).ToList();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Files.Dispose();
    }

    /// <summary>A layer's label for details: an archive's file name, or <c>loose</c> and the directory's name.</summary>
    private static string SourceLabel(string source)
    {
        var trimmed = source.TrimEnd('\\', '/');
        var leaf = System.IO.Path.GetFileName(trimmed);
        return Directory.Exists(trimmed) ? "loose " + leaf : leaf;
    }
}
