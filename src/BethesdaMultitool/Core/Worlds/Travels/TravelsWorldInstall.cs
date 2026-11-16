using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>An install's map tables as the world adapter read them, or why they do not read.</summary>
/// <param name="Game">The game.</param>
/// <param name="Graph">The parsed <c>geomin.dat</c>, or null with a refusal.</param>
/// <param name="Names">
///     The map names: the parsed <c>dungnamesin.dat</c> (Stormhold), or Dawnstar's class-file string list
///     (<see cref="TravelsDungeonNameTable.ClassPath" /> set); null when there are none.
/// </param>
/// <param name="Refusal">Why the install offers no layout, or null.</param>
/// <param name="NamesRefusal">Why the class search took no names (Dawnstar), or null.</param>
internal sealed record TravelsWorldData(
    TravelsWorldGame Game,
    TravelsGeometryTable? Graph,
    TravelsDungeonNameTable? Names,
    string? Refusal,
    string? NamesRefusal)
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
///         <see cref="TravelsRecordSynthesizer.ReadDungeonTables(IGameFileSystem, string, TravelsMapNameSource, CancellationToken)" />,
///         the method the game's
///         records are built from: the mounted copy first, then the lump member (a Dawnstar JAR mounts the lump, not
///         its members), parsed by <see cref="TravelsGeometryTable" /> and <see cref="TravelsDungeonNameTable" />.
///         Every multi-byte field is BIG-endian (Java <c>DataInputStream</c>).
///     </para>
///     <para>
///         <b>Once.</b> The tables are 222 and 563 bytes (Dawnstar's lump 11,217), so they are read once, when the
///         catalog loads, and the mount is released at once. The three tables the object step reads (itemsin.dat,
///         droppeditemsin.dat, monstersin.dat) are read with them (<see cref="TravelsObjectTables" />), and so are
///         Dawnstar's 13 class files, searched for its map names (160,144 bytes in all); nothing else of the
///         install is read.
///     </para>
/// </remarks>
internal static class TravelsWorldInstall
{
    /// <summary>Reads an install's map tables.</summary>
    /// <param name="game">The game.</param>
    /// <param name="root">The JAR's full path, or the full path of the directory it was unpacked into.</param>
    /// <param name="cancellationToken">Cancels the search of Dawnstar's class files.</param>
    /// <returns>The tables, or a refusal naming the table that is missing or does not read.</returns>
    /// <exception cref="FileNotFoundException">Neither a file nor a directory exists at the path.</exception>
    /// <exception cref="OperationCanceledException">Canceled.</exception>
    public static TravelsWorldData Read(TravelsWorldGame game, string root, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        using var files = Mount(game, root);
        try
        {
            var (graph, names, namesRefusal) = TravelsRecordSynthesizer.ReadDungeonTables(files, game.LumpName,
                game.MapNameSource, cancellationToken);
            if (graph is null)
            {
                var where = game.LumpName is { } lump ? " (neither loose nor in " + lump + ")" : string.Empty;
                return new TravelsWorldData(game, null, null,
                    "the install holds no " + TravelsRecordSynthesizer.DungeonFile + where +
                    ", the map graph the layout is placed from", null);
            }

            return new TravelsWorldData(game, graph, names, null, namesRefusal)
            {
                ObjectTables = TravelsObjectTables.Read(files, game.LumpName)
            };
        }
        catch (InvalidDataException error)
        {
            return new TravelsWorldData(game, null, null, "the map tables do not read: " + error.Message, null);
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
