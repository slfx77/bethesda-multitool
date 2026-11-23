using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds.Travels;
using Slfx77.Multitool.Core.Models.Catalog;

namespace BethesdaMultitool.Core.Modeling.Scene.Travels;

/// <summary>One map's cells record as parsed (<see cref="TravelsDungeonSceneFormat.TryParse" />).</summary>
/// <param name="Game">The game the record names.</param>
/// <param name="MapId">The 1-based map id.</param>
/// <param name="Size">The cells along each side: 35 a dungeon, 19 the hub, 0 a map the generator refused.</param>
/// <param name="LineLength">The bytes of the line, its LF included: the offset of the first cell.</param>
/// <param name="Cells">A copy of the <c>size * size</c> cell bytes, byte <c>size * x + y</c> being cell (x, y).</param>
/// <param name="Sha256">The SHA-256 of the cell bytes, 64 lower-case hex characters.</param>
internal sealed record TravelsDungeonCells(BethesdaGame Game, int MapId, int Size, int LineLength, byte[] Cells,
    string Sha256);

/// <summary>
///     The static description of the Stormhold and Dawnstar map scene reader, <c>bmt.travels.generated</c>
///     (travels-export): its format id (the map document's own), its input forms, its format metadata, the entry record
///     <see cref="TravelsDungeonSource" /> serves for a map, and the game option check.
/// </summary>
/// <remarks>
///     <para>
///         <b>The record</b> (<see cref="CellsMagic" />; this reader's own, since no file of either game holds a map):
///         the ASCII line <c>bmt.travels.cells/1 &lt;game&gt; &lt;map&gt; &lt;size&gt;</c> and one LF, then the
///         <c>size * size</c> cell bytes in the engine's order (x outer, y inner, as
///         <see cref="TravelsInteriorGrid" /> stores them). The game is <c>stormhold</c> or <c>dawnstar</c>, the map the
///         decimal id without a leading zero, the size 35 for a dungeon, 19 for the hub and 0 for a map the generator
///         refused (no cells follow). Map 2 of a Stormhold install is 35 bytes of line and 1,225 cells, 1,260 bytes.
///     </para>
///     <para>
///         <b>Endianness.</b> Every multi-byte field of these games is BIG-endian (Java <c>DataInputStream</c>), but
///         nothing here reads one: the record is ASCII and single bytes.
///     </para>
/// </remarks>
internal static class TravelsDungeonSceneFormat
{
    /// <summary>The reader's format id: the map document's (<see cref="TravelsSceneDocuments.FormatId" />).</summary>
    public const string FormatId = TravelsSceneDocuments.FormatId;

    /// <summary>The reader's display name.</summary>
    public const string DisplayName = "Stormhold or Dawnstar map";

    /// <summary>The first token of an entry's line: the record's name and version.</summary>
    public const string CellsMagic = "bmt.travels.cells/1";

    /// <summary>The bytes the line, its LF included, may take: the LF lies within the first 64 bytes.</summary>
    public const int MaximumLineBytes = 64;

    /// <summary>The two inputs a map is read from, for refusals.</summary>
    public const string InputForms = "a Stormhold or Dawnstar MIDlet JAR or the folder it was unpacked into";

    /// <summary>The supported-variant description.</summary>
    public const string Variant =
        "a map of a Stormhold or Dawnstar install (the hub and the 36 dungeons of geomin.dat), served by " +
        "TravelsDungeonSource as its generated cells and read as the 3D view's model of that map: walls and " +
        "Dawnstar's gate taken from the install's own view pictures (where a sheet's wall is flattened, its side " +
        "wall, derived), floor, ceiling and closing faces derived";

    /// <summary>The unit policy.</summary>
    public const string UnitPolicy =
        "144 units a cell (DERIVED from the games' column table) and 2 m a cell (ASSUMED), so 1/72 m a unit; " +
        "+X east, +Y up, +Z south, right-handed, as TravelsSceneUnits declares them; the document is the 3D view's, " +
        "so its units and basis are the view's";

    /// <summary>The document rule: the reader returns the 3D view's document unchanged.</summary>
    public static ModelStaticAdmissionRule DocumentRule { get; } = new("bmt.travels.generated.document",
        "a map of the install's catalog whose view pictures read, read through TravelsDungeonSource",
        "the document Explore > Maps draws for the map (TravelsWorldSource.LoadModelAsync over " +
        "TravelsSceneDocuments.Build), unchanged: walls, closing faces and gates in one mesh, the floor in the " +
        "default-off scene.terrain set, the ceiling in the default-on scene.ceilings set, the objects whose " +
        "pictures the install holds as upright cards in the default-off scene.markers set, one native row and three " +
        "diagnostics (a fourth, the object cards, when the install's object tables read or a card stands; on a " +
        "sheet whose wall is flattened one more, the flattened wall's, last); a map " +
        "read outside its install is refused, since it is generated from the whole install");

    /// <summary>The derivation rule: what of the model is derived or assumed.</summary>
    public static ModelStaticAdmissionRule DerivedRule { get; } = new("bmt.travels.generated.derived", "every map",
        "the mesh is not evidence that the game's art was polygonal: the cell size, the wall and eye heights, the " +
        "floor and ceiling tiles (unprojected from the background picture, bmt.travels.background-unprojected/1) " +
        "and the closing faces are derived, 2 m a cell is assumed, the wall picture (per wall sheet the side wall " +
        "flattened by this app, by its brick lines or, on Dawnstar's ice, by its own edges, or a cut of the game's " +
        "front pieces; bmt.travels.wall-face/2) and its repeats a face (bmt.travels.wall-repeat/2) are derived and " +
        "approximate, the object cards' size, " +
        "place and facing are derived, and bags and items are not modeled");

    /// <summary>The format metadata the catalog and <c>scene info</c> read.</summary>
    public static ModelSourceFormatMetadata Metadata { get; } = new(DisplayName, [Variant], TravelsSceneUnits.Units,
        UnitPolicy, [SceneDimension.ThreeDWithTwoDRule, DocumentRule, DerivedRule]);

    /// <summary>The record's token of a game.</summary>
    /// <param name="game">Stormhold or Dawnstar.</param>
    /// <returns><c>stormhold</c> or <c>dawnstar</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Another game.</exception>
    public static string GameToken(BethesdaGame game)
    {
        return game switch
        {
            BethesdaGame.Stormhold => "stormhold",
            BethesdaGame.Dawnstar => "dawnstar",
            _ => throw new ArgumentOutOfRangeException(nameof(game), game,
                "Only Stormhold and Dawnstar share this engine.")
        };
    }

    /// <summary>Writes a map's record (see the type remarks).</summary>
    /// <param name="game">Stormhold or Dawnstar.</param>
    /// <param name="mapId">The 1-based map id.</param>
    /// <param name="grid">The map's cells, or null for a map the generator refused (size 0, no cells).</param>
    /// <returns>The record's bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The map id is below 1, or the game is another.</exception>
    public static byte[] Cells(BethesdaGame game, int mapId, TravelsInteriorGrid? grid)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(mapId, 1);
        var size = grid?.Size ?? 0;
        var line = Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture,
            $"{CellsMagic} {GameToken(game)} {mapId} {size}\n"));
        if (grid is null)
        {
            return line;
        }

        var bytes = new byte[line.Length + grid.Cells.Length];
        line.CopyTo(bytes, 0);
        grid.Cells.CopyTo(bytes.AsSpan(line.Length));
        return bytes;
    }

    /// <summary>
    ///     Parses a record strictly, false at the first rule it breaks: an LF within the first
    ///     <see cref="MaximumLineBytes" /> bytes after at least one byte; printable ASCII before it, split by single
    ///     spaces into exactly four tokens; the magic; <c>stormhold</c> or <c>dawnstar</c>; a canonical map id from 1 to
    ///     37; a size of <c>0</c> or exactly the map's footprint (19 the hub, 35 a dungeon); exactly <c>size * size</c>
    ///     bytes after the line; every cell 0, 1, 8 or 32 (the only values the port writes).
    /// </summary>
    /// <param name="bytes">The entry's bytes.</param>
    /// <param name="cells">The record, when it parses.</param>
    /// <returns>Whether the bytes are a record.</returns>
    public static bool TryParse(ReadOnlySpan<byte> bytes, [NotNullWhen(true)] out TravelsDungeonCells? cells)
    {
        cells = null;
        var window = bytes[..Math.Min(bytes.Length, MaximumLineBytes)];
        var lineEnd = window.IndexOf((byte)'\n');
        if (lineEnd <= 0)
        {
            return false;
        }

        foreach (var value in bytes[..lineEnd])
        {
            if (value is < 0x20 or > 0x7E)
            {
                return false;
            }
        }

        var tokens = Encoding.ASCII.GetString(bytes[..lineEnd]).Split(' ');
        if (tokens.Length != 4 || !string.Equals(tokens[0], CellsMagic, StringComparison.Ordinal) ||
            !TryGame(tokens[1], out var game) || !TryCanonical(tokens[2], out var mapId) ||
            mapId > TravelsGeometryTable.RowCount)
        {
            return false;
        }

        var footprint = mapId == TravelsDungeonLayout.HubId
            ? TravelsDungeonLayout.HubSize
            : TravelsDungeonLayout.DungeonSize;
        var size = 0;
        if (!string.Equals(tokens[3], "0", StringComparison.Ordinal) &&
            (!TryCanonical(tokens[3], out size) || size != footprint))
        {
            return false;
        }

        var lineLength = lineEnd + 1;
        if (bytes.Length != lineLength + size * size)
        {
            return false;
        }

        var cellBytes = bytes[lineLength..];
        foreach (var value in cellBytes)
        {
            if ((TravelsCellBits)value is not (TravelsCellBits.Open or TravelsCellBits.Rock or TravelsCellBits.Warp
                or TravelsCellBits.Person))
            {
                return false;
            }
        }

        var copy = cellBytes.ToArray();
        cells = new TravelsDungeonCells(game, mapId, size, lineLength, copy,
            Convert.ToHexStringLower(SHA256.HashData(copy)));
        return true;
    }

    /// <summary>
    ///     Resolves the game option: absent, <c>auto</c> or the install's own game (any case) keeps the map; anything
    ///     else throws. The classic-install option the folder's detection sets is not read.
    /// </summary>
    /// <param name="appOptions">The read's app options.</param>
    /// <param name="game">The install's game.</param>
    /// <exception cref="ArgumentException">The game option names another game.</exception>
    public static void RequireGame(IReadOnlyDictionary<string, string> appOptions, TravelsWorldGame game)
    {
        ArgumentNullException.ThrowIfNull(appOptions);
        ArgumentNullException.ThrowIfNull(game);
        if (!appOptions.TryGetValue(BethesdaModelRegistration.GameOption, out var value) ||
            string.Equals(value.Trim(), "auto", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(value.Trim(), GameToken(game.Game), StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"The {BethesdaModelRegistration.GameOption} option '{value}' names a game other than {game.Title}, " +
                $"but a {game.Title} map belongs only to {game.Title} (use {GameToken(game.Game)} or auto)."),
            nameof(appOptions));
    }

    /// <summary>The game of a record token (ordinal).</summary>
    private static bool TryGame(string token, out BethesdaGame game)
    {
        switch (token)
        {
            case "stormhold":
                game = BethesdaGame.Stormhold;
                return true;
            case "dawnstar":
                game = BethesdaGame.Dawnstar;
                return true;
            default:
                game = default;
                return false;
        }
    }

    /// <summary>A canonical decimal of one or two ASCII digits, the first not <c>0</c>.</summary>
    private static bool TryCanonical(string token, out int value)
    {
        value = 0;
        if (token.Length is < 1 or > 2 || token[0] == '0')
        {
            return false;
        }

        foreach (var digit in token)
        {
            if (!char.IsAsciiDigit(digit))
            {
                return false;
            }

            value = 10 * value + (digit - '0');
        }

        return true;
    }
}
