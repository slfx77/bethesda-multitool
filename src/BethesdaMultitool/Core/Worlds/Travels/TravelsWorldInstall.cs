using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>An install's map tables as the world adapter read them, or why they do not read.</summary>
/// <param name="Game">The game.</param>
/// <param name="Graph">The parsed <c>geomin.dat</c>, or null with a refusal.</param>
/// <param name="Names">The parsed <c>dungnamesin.dat</c>, or null when the install ships none (Dawnstar).</param>
/// <param name="Refusal">Why the install offers no layout, or null.</param>
internal sealed record TravelsWorldData(
    TravelsWorldGame Game,
    TravelsGeometryTable? Graph,
    TravelsDungeonNameTable? Names,
    string? Refusal)
{
    /// <summary>The three tables the object step reads, or why they do not read; null when not read.</summary>
    public TravelsObjectTables? ObjectTables { get; init; }
}

/// <summary>
///     Reads a Stormhold or Dawnstar install's map tables for the world adapter: the MIDlet JAR itself (a J2ME title IS
///     its JAR, which is how Explore opens it, <c>AssetBrowseSession.TryOpenGameArchive</c>) or the directory it was
///     unpacked into (<c>AssetBrowseSession.TryOpenGameRoot</c>).
/// </summary>
/// <remarks>
///     <para>
///         <b>One decode path.</b> The install is mounted as Explore mounts it
///         (<see cref="GameFileSystem.OpenArchive" /> for a JAR, <see cref="GameFileSystem.OpenGameRoot" /> with the
///         game's profile for a directory, which layers Dawnstar's <c>datfiles.lmp</c>), and the tables are read by
///         <see cref="TravelsRecordSynthesizer.ReadDungeonTables(IGameFileSystem, string)" />, the method the game's
///         records are built from: the mounted copy first, then the lump member (a Dawnstar JAR mounts the lump, not
///         its members), parsed by <see cref="TravelsGeometryTable" /> and <see cref="TravelsDungeonNameTable" />.
///         Every multi-byte field is BIG-endian (Java <c>DataInputStream</c>).
///     </para>
///     <para>
///         <b>Once.</b> The tables are 222 and 563 bytes (Dawnstar's lump 11,217), so they are read once, when the
///         catalog loads, and the mount is released at once. The three tables the object step reads (itemsin.dat,
///         droppeditemsin.dat, monstersin.dat) are read with them (<see cref="TravelsObjectTables" />); nothing else
///         of the install is read.
///     </para>
/// </remarks>
internal static class TravelsWorldInstall
{
    /// <summary>Reads an install's map tables.</summary>
    /// <param name="game">The game.</param>
    /// <param name="root">The JAR's full path, or the full path of the directory it was unpacked into.</param>
    /// <returns>The tables, or a refusal naming the table that is missing or does not read.</returns>
    /// <exception cref="FileNotFoundException">Neither a file nor a directory exists at the path.</exception>
    public static TravelsWorldData Read(TravelsWorldGame game, string root)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        using var files = Mount(game, root);
        try
        {
            var (graph, names) = TravelsRecordSynthesizer.ReadDungeonTables(files, game.LumpName);
            if (graph is null)
            {
                var where = game.LumpName is { } lump ? " (neither loose nor in " + lump + ")" : string.Empty;
                return new TravelsWorldData(game, null, null,
                    "the install holds no " + TravelsRecordSynthesizer.DungeonFile + where +
                    ", the map graph the layout is placed from");
            }

            return new TravelsWorldData(game, graph, names, null)
            {
                ObjectTables = TravelsObjectTables.Read(files, game.LumpName)
            };
        }
        catch (InvalidDataException error)
        {
            return new TravelsWorldData(game, null, null, "the map tables do not read: " + error.Message);
        }
    }

    /// <summary>Mounts a JAR or a directory as Explore does.</summary>
    private static IGameFileSystem Mount(TravelsWorldGame game, string root)
    {
        if (File.Exists(root))
        {
            return GameFileSystem.OpenArchive(root);
        }

        if (Directory.Exists(root))
        {
            return GameFileSystem.OpenGameRoot(GameProfiles.For(game.Game), root);
        }

        throw new FileNotFoundException("The " + game.Title + " install (a JAR or the directory it was unpacked " +
                                        "into) does not exist: " + root, root);
    }
}
