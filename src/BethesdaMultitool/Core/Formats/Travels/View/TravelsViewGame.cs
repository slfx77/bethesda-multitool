using System.Collections.Immutable;
using System.Globalization;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Travels.View;

/// <summary>One picture the view of a game draws from, with the size the game's code fits.</summary>
/// <param name="Name">The file name, matched exactly (ordinal).</param>
/// <param name="Width">The width in pixels.</param>
/// <param name="Height">The height in pixels.</param>
/// <param name="HasTransparency">Whether the picture has a transparent palette entry (the sheets and the gate).</param>
internal sealed record TravelsPictureSpec(string Name, int Width, int Height, bool HasTransparency);

/// <summary>Where a piece's 18 columns start in its picture, and whether they are read right to left.</summary>
/// <param name="Start">The picture column the piece's first screen column shows.</param>
/// <param name="Mirrored">Whether the following screen columns read the picture columns to the left.</param>
internal readonly record struct TravelsPieceSource(int Start, bool Mirrored);

/// <summary>
///     What the first-person view of Stormhold or of Dawnstar draws from: its pictures, which of them a map takes, where
///     each wall piece sits in the wall sheet, and the rules in which the two games differ.
/// </summary>
/// <remarks>
///     <para>
///         <b>Pictures.</b> Dawnstar draws from <c>floor3.png</c> (36 x 210), <c>floorIce.png</c> (36 x 180),
///         <c>wallsr.png</c> and <c>wallsi.png</c> (231 x 176) and <c>gate.png</c> (90 x 138); Stormhold from its own
///         <c>floor3.png</c> (36 x 210) and <c>newwallsnok.png</c> (144 x 176). The two <c>floor3.png</c> are different
///         files of the same name and size. The transparent palette entry is 0 in Dawnstar's sheets and gate and 7 in
///         Stormhold's sheet; the floors have none. The decoded pictures carry it as alpha 0
///         (<see cref="TravelsViewPictures" />).
///     </para>
///     <para>
///         <b>The viewer's map picks the art.</b> Dawnstar draws every wall in brick (<c>wallsr.png</c>) over
///         <c>floor3.png</c> when the viewer stands in map 1, the town, and in ice (<c>wallsi.png</c>) over
///         <c>floorIce.png</c> in any other map, a wall of another map seen past an edge included. Stormhold always draws
///         <c>newwallsnok.png</c> over its <c>floor3.png</c>.
///     </para>
///     <para>
///         <b>Pieces.</b> Dawnstar's sheet holds pieces 0 to 2 as 36-pixel tiles whose two halves alternate, and pieces 3
///         to 11 as single 18-pixel strips. Stormhold's sheet holds pieces 0 to 7 as strips 0 to 7, and draws pieces 8 to
///         11 as strips 7 to 4 mirrored. Only Dawnstar draws gates. Written from the clean-room specification of the
///         games' view code (TRAVELS-3D S6 2, 6, 7 and 8), itself read from the games' classes with <c>javap</c> as a
///         behavior oracle; nothing is transliterated.
///     </para>
/// </remarks>
internal sealed class TravelsViewGame
{
    private const int LastPiece = 11;
    private const int LastTilePiece = 2;
    private const int FirstMirroredPiece = 8;

    // S6 7.2: Stormhold's last sheet column, the sheet's width 144 less 1, where piece 8 starts drawn mirrored.
    // Retained record: docs/formats/reference/travels-mobile.md, "Stormhold and Dawnstar: the game's screen"
    private const int StormholdLastSheetColumn = 143;

    // S6 6.2: Dawnstar's sheet x of pieces 0 to 11 (index = piece).
    // Retained record: docs/formats/reference/travels-mobile.md, "Stormhold and Dawnstar: the game's screen"
    private static readonly ImmutableArray<int> DawnstarSheetX = [0, 0, 36, 72, 90, 108, 126, 144, 158, 176, 194, 212];

    private readonly string _townFloor;
    private readonly string _dungeonFloor;
    private readonly string _townWall;
    private readonly string _dungeonWall;

    private TravelsViewGame(BethesdaGame game, string title, ImmutableArray<TravelsPictureSpec> pictures,
        bool drawsGates, bool splitsFrontTiles, string statusFourName, string? gatePicture, string townFloor,
        string dungeonFloor, string townWall, string dungeonWall)
    {
        Game = game;
        Title = title;
        Pictures = pictures;
        DrawsGates = drawsGates;
        SplitsFrontTiles = splitsFrontTiles;
        StatusFourName = statusFourName;
        GatePicture = gatePicture;
        _townFloor = townFloor;
        _dungeonFloor = dungeonFloor;
        _townWall = townWall;
        _dungeonWall = dungeonWall;
    }

    // S6 2.1, 2.3, differences 6, 8 and 15.
    // Retained record: docs/formats/reference/travels-mobile.md, "Stormhold and Dawnstar: the game's screen"
    /// <summary>Dawnstar (2004): five pictures, gates, split front tiles.</summary>
    public static TravelsViewGame Dawnstar { get; } = new(BethesdaGame.Dawnstar, "Dawnstar",
        [
            new TravelsPictureSpec("floor3.png", 36, 210, false),
            new TravelsPictureSpec("floorIce.png", 36, 180, false),
            new TravelsPictureSpec("wallsr.png", 231, 176, true),
            new TravelsPictureSpec("wallsi.png", 231, 176, true),
            new TravelsPictureSpec("gate.png", 90, 138, true)
        ],
        true, true, "Troll Thirst", "gate.png", "floor3.png", "floorIce.png", "wallsr.png", "wallsi.png");

    // S6 2.1, 2.3, differences 6, 8 and 15.
    // Retained record: docs/formats/reference/travels-mobile.md, "Stormhold and Dawnstar: the game's screen"
    /// <summary>Stormhold (2003): two pictures, no gates, single strips.</summary>
    public static TravelsViewGame Stormhold { get; } = new(BethesdaGame.Stormhold, "Stormhold",
        [
            new TravelsPictureSpec("floor3.png", 36, 210, false),
            new TravelsPictureSpec("newwallsnok.png", 144, 176, true)
        ],
        false, false, "Vampirism", null, "floor3.png", "floor3.png", "newwallsnok.png", "newwallsnok.png");

    /// <summary>The game.</summary>
    public BethesdaGame Game { get; }

    /// <summary>The game's short title, for messages and reports.</summary>
    public string Title { get; }

    /// <summary>Every picture the view draws from, in the order of the game's picture table.</summary>
    public ImmutableArray<TravelsPictureSpec> Pictures { get; }

    /// <summary>Whether the view draws a gate where the cell read makes one up (Dawnstar only).</summary>
    public bool DrawsGates { get; }

    /// <summary>Whether pieces 0 to 2 are 36-pixel tiles whose halves alternate (Dawnstar only).</summary>
    public bool SplitsFrontTiles { get; }

    /// <summary>The name of the player's status 4: Troll Thirst in Dawnstar, Vampirism in Stormhold.</summary>
    public string StatusFourName { get; }

    /// <summary>The gate picture, or null when the game draws no gates.</summary>
    public string? GatePicture { get; }

    /// <summary>The descriptor of a game.</summary>
    /// <param name="game">Stormhold or Dawnstar.</param>
    /// <returns>The descriptor.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Another game.</exception>
    public static TravelsViewGame For(BethesdaGame game)
    {
        return game switch
        {
            BethesdaGame.Stormhold => Stormhold,
            BethesdaGame.Dawnstar => Dawnstar,
            _ => throw new ArgumentOutOfRangeException(nameof(game), game,
                "Only Stormhold and Dawnstar share this engine.")
        };
    }

    /// <summary>The background picture the view draws, picked by the viewer's map.</summary>
    /// <param name="viewerMapId">The 1-based id of the map the player stands in.</param>
    /// <returns>The picture's name.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is below 1.</exception>
    public string FloorPicture(int viewerMapId)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(viewerMapId, 1);
        if (viewerMapId == TravelsDungeonLayout.HubId)
        {
            return _townFloor;
        }

        return _dungeonFloor;
    }

    /// <summary>The wall sheet the view draws every wall from, picked by the viewer's map.</summary>
    /// <param name="viewerMapId">The 1-based id of the map the player stands in.</param>
    /// <returns>The picture's name.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is below 1.</exception>
    public string WallPicture(int viewerMapId)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(viewerMapId, 1);
        if (viewerMapId == TravelsDungeonLayout.HubId)
        {
            return _townWall;
        }

        return _dungeonWall;
    }

    /// <summary>
    ///     Where a piece's columns start in the wall sheet (and, for Dawnstar, in the gate picture), and whether they are
    ///     drawn mirrored.
    /// </summary>
    /// <param name="piece">The piece, 0 to 11.</param>
    /// <param name="secondHalf">For Dawnstar's pieces 0 to 2, whether the tile's second 18 columns are drawn.</param>
    /// <returns>The first picture column and the direction.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The piece is not 0 to 11.</exception>
    /// <exception cref="ArgumentException">A second half of a piece that has none.</exception>
    public TravelsPieceSource WallSource(int piece, bool secondHalf)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(piece);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(piece, LastPiece);
        if (Game == BethesdaGame.Dawnstar)
        {
            if (secondHalf && piece > LastTilePiece)
            {
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                    $"Piece {piece} is a single 18-pixel strip; only pieces 0 to 2 have a second half."),
                    nameof(secondHalf));
            }

            var start = DawnstarSheetX[piece];
            if (secondHalf)
            {
                start += TravelsViewTable.ColumnWidth;
            }

            return new TravelsPieceSource(start, false);
        }

        if (secondHalf)
        {
            throw new ArgumentException("Stormhold's pieces are single strips; it has no second half.",
                nameof(secondHalf));
        }

        if (piece < FirstMirroredPiece)
        {
            return new TravelsPieceSource(TravelsViewTable.ColumnWidth * piece, false);
        }

        var mirroredStart = StormholdLastSheetColumn - TravelsViewTable.ColumnWidth * (piece - FirstMirroredPiece);
        return new TravelsPieceSource(mirroredStart, true);
    }

    /// <summary>The specification of one of the view's pictures.</summary>
    /// <param name="name">The picture's name, matched exactly (ordinal).</param>
    /// <returns>The specification.</returns>
    /// <exception cref="ArgumentException">The view draws from no picture of that name.</exception>
    public TravelsPictureSpec Spec(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        foreach (var spec in Pictures)
        {
            if (string.Equals(spec.Name, name, StringComparison.Ordinal))
            {
                return spec;
            }
        }

        var names = string.Join(", ", Pictures.Select(static picture => picture.Name));
        throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
            $"{Title}'s view takes {names}; {name} is not one of them."), nameof(name));
    }
}
