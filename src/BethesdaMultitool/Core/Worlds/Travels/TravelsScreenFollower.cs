using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>What an update of the game screen panel brings.</summary>
internal enum TravelsScreenUpdateKind
{
    /// <summary>The same place as the last update: nothing to draw again.</summary>
    Unchanged,

    /// <summary>No map the scene shows has a cell a player could stand in (or the eye is not finite).</summary>
    NoCell,

    /// <summary>A picture.</summary>
    Picture,

    /// <summary>No picture: the reason is the export's own text.</summary>
    Refused
}

/// <summary>What the panel shows next.</summary>
/// <param name="Kind">What the update brings.</param>
/// <param name="Place">The map, cell and facing, or null (no cell, or an install that does not read).</param>
/// <param name="Rgba">The 176 x 156 RGBA pixels of a picture, or null.</param>
/// <param name="Refusal">Why there is no picture, in the export's words, or null.</param>
internal sealed record TravelsScreenUpdate(TravelsScreenUpdateKind Kind, TravelsScreenPlace? Place, byte[]? Rgba,
    string? Refusal);

/// <summary>
///     Follows the 3D eye of a Stormhold or Dawnstar scene with the game's screen: the game position nearest the eye
///     where the game lets a player stand with the objects in place (<see cref="TravelsScreenWorld.Snap" /> with the
///     game's full refusal of rock, a person or a monster, whatever the Object cards show; design d20 D16, D27), then
///     the picture classic screen export draws there (objects drawn), which therefore never refuses the place for what
///     the cell holds, or its refusal. With the Object cards shown, the place is the one Original Art would open at.
///     Opens the install's <see cref="TravelsScreenWorld" /> on the first update. Not thread-safe: one update at a time, off the UI thread.
/// </summary>
/// <remarks>
///     A refusal is the exception's own message, of the kinds classic screen export prints as an error
///     (<see cref="InvalidOperationException" />, <see cref="InvalidDataException" />, <see cref="IOException" />,
///     <see cref="NotSupportedException" />), and also <see cref="UnauthorizedAccessException" />, which the command
///     does not catch. An install that does not open, or whose maps the walker cannot take, is reported once and not
///     tried again by this follower. A picture
///     that fails in any other way than cancellation or running out of memory is shown as a refusal too, with the
///     place, so the panel keeps the last cell's picture for a new place only when memory runs out. Opening reads the
///     install, generates every map and places every map's objects: the first update waits for it.
/// </remarks>
internal sealed class TravelsScreenFollower
{
    private static readonly TravelsScreenUpdate UnchangedUpdate =
        new(TravelsScreenUpdateKind.Unchanged, null, null, null);

    private bool _hasLast;
    private TravelsScreenPlace? _last;
    private string? _openRefusal;
    private bool _openReported;
    private TravelsScreenWorld? _world;

    /// <summary>Follows one install of one source generation; nothing is read until the first update.</summary>
    /// <param name="game">Stormhold or Dawnstar.</param>
    /// <param name="root">The game's JAR, or the folder it was unpacked into.</param>
    /// <param name="generation">The nonnegative generation of the source the scene belongs to.</param>
    /// <exception cref="ArgumentException">The root is blank.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Another game, or a negative generation.</exception>
    public TravelsScreenFollower(BethesdaGame game, string root, long generation)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentOutOfRangeException.ThrowIfNegative(generation);
        if (game is not (BethesdaGame.Stormhold or BethesdaGame.Dawnstar))
        {
            throw new ArgumentOutOfRangeException(nameof(game), game, "Only Stormhold and Dawnstar share this engine.");
        }

        Game = game;
        Root = root;
        Generation = generation;
    }

    /// <summary>The game.</summary>
    public BethesdaGame Game { get; }

    /// <summary>The install.</summary>
    public string Root { get; }

    /// <summary>The source generation.</summary>
    public long Generation { get; }

    /// <summary>
    ///     Whether the panel is offered for an entry: a map entry (<c>travels/dungeon/N</c>, N from 1 to 37) of
    ///     Stormhold or Dawnstar.
    /// </summary>
    /// <param name="game">The source's game.</param>
    /// <param name="entryId">The entry's identity.</param>
    /// <returns>True for a Stormhold or Dawnstar map entry.</returns>
    /// <exception cref="ArgumentNullException">The entry's identity is null.</exception>
    public static bool IsOfferedFor(BethesdaGame game, string entryId)
    {
        ArgumentNullException.ThrowIfNull(entryId);
        return game is (BethesdaGame.Stormhold or BethesdaGame.Dawnstar) &&
               TravelsWorldIds.TryParseMap(entryId, out var mapId) && mapId <= TravelsGeometryTable.RowCount;
    }

    /// <summary>
    ///     The next update for an eye (see the type remarks): unchanged when the place is the last one's, else no cell,
    ///     a picture or a refusal.
    /// </summary>
    /// <param name="sceneMapId">The map whose scene the eye is in.</param>
    /// <param name="eye">The eye's world position.</param>
    /// <param name="forward">The eye's forward direction.</param>
    /// <param name="cancellationToken">Checked first and handed to the opening and the picture.</param>
    /// <returns>The update.</returns>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public TravelsScreenUpdate Next(int sceneMapId, Vector3 eye, Vector3 forward, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_openRefusal is { } refusal)
        {
            if (_openReported)
            {
                return UnchangedUpdate;
            }

            _openReported = true;
            return new TravelsScreenUpdate(TravelsScreenUpdateKind.Refused, null, null, refusal);
        }

        var world = _world;
        if (world is null)
        {
            try
            {
                world = TravelsScreenWorld.Open(Game, Root, cancellationToken);
            }
            catch (Exception failure) when (IsRefusal(failure))
            {
                _openRefusal = failure.Message;
                _openReported = true;
                return new TravelsScreenUpdate(TravelsScreenUpdateKind.Refused, null, null, failure.Message);
            }

            _world = world;
        }

        TravelsScreenPlace? place;
        try
        {
            place = world.Walker is { } walker
                ? world.Snap(sceneMapId, eye, forward,
                    (mapId, x, y) => walker.Blocking(mapId, x, y, true) == TravelsWalkRefusal.None)
                : null;
        }
        catch (ArgumentException failure)
        {
            // A grid of the wrong size: the walker's own text, reported once like an install that does not open.
            _openRefusal = failure.Message;
            _openReported = true;
            return new TravelsScreenUpdate(TravelsScreenUpdateKind.Refused, null, null, failure.Message);
        }

        if (_hasLast && place == _last)
        {
            return UnchangedUpdate;
        }

        _last = place;
        _hasLast = true;
        if (place is not { } at)
        {
            return new TravelsScreenUpdate(TravelsScreenUpdateKind.NoCell, null, null, null);
        }

        try
        {
            var frame = world.Compose(at.MapId, at.X, at.Y, at.Facing, true, cancellationToken);
            return new TravelsScreenUpdate(TravelsScreenUpdateKind.Picture, at, frame.Rgba.ToArray(), null);
        }
        catch (Exception failure) when (failure is not (OperationCanceledException or OutOfMemoryException))
        {
            // The place is already the last one: a failure shown as a refusal hides the previous cell's picture.
            return new TravelsScreenUpdate(TravelsScreenUpdateKind.Refused, at, null, failure.Message);
        }
    }

    /// <summary>
    ///     Whether an exception is a refusal: one of the kinds classic screen export prints as an error, or an access
    ///     refusal (see the type remarks).
    /// </summary>
    /// <param name="failure">The exception.</param>
    /// <returns>True for a refusal.</returns>
    private static bool IsRefusal(Exception failure)
    {
        return failure is InvalidOperationException or InvalidDataException or IOException or NotSupportedException
            or UnauthorizedAccessException;
    }
}
