using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Games;
using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>What one update of the Faithful walk brings.</summary>
/// <param name="State">Where the walk stands, or null when the walk could not begin.</param>
/// <param name="Rgba">The 176 x 156 RGBA picture, or null when it is refused.</param>
/// <param name="Refusal">Why there is no picture or no walk (the export's or the reader's own text), or null.</param>
/// <param name="Step">The last move's outcome, or null for an update that moved nothing.</param>
/// <param name="StartedAtSceneStart">
///     Whether a carried 3D eye gave no place a player can stand (no usable cell in any map the scene shows, or an eye
///     that is not finite), so the walk began where the scene starts.
/// </param>
/// <param name="ObjectsShown">Whether monsters, chests and people were drawn, and monsters and people blocked.</param>
/// <param name="Pose">
///     The walk's matched 3D pose in the scene asked about, or null when that scene does not show the walk's map.
/// </param>
internal sealed record TravelsFaithfulUpdate(
    TravelsWalkState? State,
    byte[]? Rgba,
    string? Refusal,
    TravelsWalkStep? Step,
    bool StartedAtSceneStart,
    bool ObjectsShown,
    CameraPose? Pose)
{
    /// <summary>
    ///     Whether a carried 3D eye stood where a player cannot stand (rock, outside every map, or a person or monster
    ///     while they block), so the walk began at the nearest place a player can stand (<see cref="TravelsGameSnap" />).
    /// </summary>
    public bool StartedAtNearest { get; init; }

    /// <summary>
    ///     Opens the walk's map when its scene cannot represent the pose, or when a movement actually crosses a map
    ///     boundary. A pose in the visible part of a neighboring map can still use the current scene at startup.
    /// </summary>
    internal int? MapToOpen(int? sceneMapId, TravelsWalkState? previousState)
    {
        if (State is not { } state || state.MapId == sceneMapId)
        {
            return null;
        }

        var crossed = Step is not null && previousState is { } previous && previous.MapId != state.MapId;
        return crossed || Pose is null ? state.MapId : null;
    }
}

/// <summary>
///     The Faithful walk of one Stormhold or Dawnstar install: the walk's state, moved by <see cref="TravelsWalker" />,
///     and the game's screen for it, drawn by <see cref="TravelsScreenWorld.ComposeWalked" />. Opens the install's world
///     on the first update. Not thread-safe: one update at a time, off the UI thread.
/// </summary>
/// <remarks>
///     A refusal is the exception's own message, of the kinds <see cref="TravelsScreenFollower" /> takes
///     (<see cref="InvalidOperationException" />, <see cref="InvalidDataException" />, <see cref="IOException" />,
///     <see cref="NotSupportedException" />, <see cref="UnauthorizedAccessException" />). An install that does not
///     open is reported on every update with its text and not opened again. The picture is the export's for the walk's
///     map, cell and facing, its stand test reading the grid it draws from; a picture that fails in another way than
///     cancellation or running out of memory is a refusal with the state kept. A move the walker refuses keeps the
///     last picture (no compose) and still carries the pose of the state, so a refused move never reads as a walk out
///     of the scene's maps.
/// </remarks>
internal sealed class TravelsFaithfulWalk
{
    private bool _lastObjects;
    private byte[]? _lastRgba;
    private bool _objectsShown;
    private string? _openRefusal;
    private string? _refusal;
    private TravelsWalkState? _state;
    private TravelsWalker? _walker;
    private TravelsScreenWorld? _world;

    /// <summary>A walk of one install of one source generation; nothing is read until the first update.</summary>
    /// <param name="game">Stormhold or Dawnstar.</param>
    /// <param name="root">The game's JAR, or the folder it was unpacked into.</param>
    /// <param name="generation">The nonnegative generation of the source the scene belongs to.</param>
    /// <param name="gameLens">
    ///     Whether that source draws the game's depth scale, which is fixed for a source generation: the walk's poses
    ///     then look level along the facing, unturned (<see cref="TravelsScreenWorld.ScenePose" />), since a pose turned
    ///     or tilted by the real lens's rule shows the scale's side art on every wall ahead.
    /// </param>
    /// <exception cref="ArgumentException">The root is blank.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Another game, or a negative generation.</exception>
    public TravelsFaithfulWalk(BethesdaGame game, string root, long generation, bool gameLens = false)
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
        GameLens = gameLens;
    }

    /// <summary>The game.</summary>
    public BethesdaGame Game { get; }

    /// <summary>The install.</summary>
    public string Root { get; }

    /// <summary>The source generation.</summary>
    public long Generation { get; }

    /// <summary>Whether the source draws the game's depth scale (the poses' rule; see the constructor).</summary>
    public bool GameLens { get; }

    /// <summary>
    ///     Whether the walk is offered for an entry: the game screen panel's offer
    ///     (<see cref="TravelsScreenFollower.IsOfferedFor" />), a Stormhold or Dawnstar map entry.
    /// </summary>
    /// <param name="game">The source's game.</param>
    /// <param name="entryId">The entry's identity.</param>
    /// <returns>True for a Stormhold or Dawnstar map entry.</returns>
    /// <exception cref="ArgumentNullException">The entry's identity is null.</exception>
    public static bool IsOfferedFor(BethesdaGame game, string entryId)
    {
        return TravelsScreenFollower.IsOfferedFor(game, entryId);
    }

    /// <summary>
    ///     Begins the walk in a map's scene: at the snap of the 3D eye (<see cref="TravelsScreenWorld.Snap" />: the cell,
    ///     among those that refuse no step under the objects state, whose canonical eye for the eye's nearest facing is
    ///     nearest the eye; design d20 D16), which says so when the eye's own cell refused; with no such cell in any map
    ///     the scene shows, or no eye, where the scene starts (<see cref="TravelsScreenWorld.Start" />, or the nearest
    ///     cell to it that refuses no step); then the picture.
    /// </summary>
    /// <param name="sceneMapId">The map whose scene is shown.</param>
    /// <param name="eye">The 3D eye's position, or null when no camera was read.</param>
    /// <param name="forward">The 3D eye's forward direction.</param>
    /// <param name="objectsShown">Whether the objects are shown (and block).</param>
    /// <param name="cancellationToken">Checked first and handed to the opening and the picture.</param>
    /// <returns>The update; without a state when the install or the walk does not open.</returns>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public TravelsFaithfulUpdate Begin(int sceneMapId, Vector3? eye, Vector3 forward, bool objectsShown,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _objectsShown = objectsShown;
        _state = null;
        _lastRgba = null;
        _refusal = null;
        if (Open(cancellationToken) is not { } world)
        {
            return Refused(_openRefusal ?? string.Empty);
        }

        TravelsWalker? walker;
        try
        {
            walker = world.Walker;
        }
        catch (ArgumentException failure)
        {
            // A grid of the wrong size: the walker's own text.
            return Refused(failure.Message);
        }

        if (walker is null)
        {
            return Refused(string.Create(CultureInfo.InvariantCulture,
                $"The {TravelsWorldGame.For(Game).Title} install's maps do not place on one plane, so the walk " +
                $"cannot cross an edge."));
        }

        _walker = walker;
        TravelsWalker standing = walker;
        Func<int, int, int, bool> usable = (mapId, x, y) =>
            standing.Blocking(mapId, x, y, objectsShown) == TravelsWalkRefusal.None;
        var fellBack = false;
        var nearest = false;
        TravelsWalkState? carried = null;
        if (eye is { } at)
        {
            if (world.Snap(sceneMapId, at, forward, usable) is { } place)
            {
                carried = TravelsWalkState.At(Game, place);
                nearest = !(world.Locate(sceneMapId, at, forward) is { } own && usable(own.MapId, own.X, own.Y));
            }
            else
            {
                fellBack = true;
            }
        }

        if (carried is { } state)
        {
            _state = state;
        }
        else
        {
            try
            {
                _state = SceneStart(world, walker, sceneMapId, objectsShown);
            }
            catch (Exception failure) when (IsRefusal(failure))
            {
                return Refused(failure.Message);
            }
        }

        return Draw(world, sceneMapId, null, fellBack, cancellationToken) with { StartedAtNearest = nearest };
    }

    /// <summary>One move (<see cref="TravelsWalker.Step" />), then the picture of the new state.</summary>
    /// <param name="action">The move.</param>
    /// <param name="sceneMapId">The map whose scene is shown (for the pose).</param>
    /// <param name="cancellationToken">Checked first and handed to the picture.</param>
    /// <returns>The update; a refused move keeps the last picture.</returns>
    /// <exception cref="InvalidOperationException">The walk has no state: begin it first.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public TravelsFaithfulUpdate Step(TravelsWalkAction action, int sceneMapId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_world is not { } world || _walker is not { } walker || _state is not { } state)
        {
            throw new InvalidOperationException("Begin the walk first.");
        }

        var step = walker.Step(state, action, _objectsShown);
        if (step.State == state && _lastRgba is { } last && _lastObjects == _objectsShown)
        {
            return new TravelsFaithfulUpdate(state, last, null, step, false, _objectsShown,
                PoseOf(world, sceneMapId, state));
        }

        _state = step.State;
        return Draw(world, sceneMapId, step, false, cancellationToken);
    }

    /// <summary>Shows or hides the objects: the picture of the same state drawn again.</summary>
    /// <param name="shown">Whether the objects are shown (and block).</param>
    /// <param name="sceneMapId">The map whose scene is shown (for the pose).</param>
    /// <param name="cancellationToken">Checked first and handed to the picture.</param>
    /// <returns>The update; the walk's refusal again when it has no state.</returns>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public TravelsFaithfulUpdate ShowObjects(bool shown, int sceneMapId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _objectsShown = shown;
        if (_world is not { } world || _state is null)
        {
            return Refused(_refusal ?? string.Empty);
        }

        return Draw(world, sceneMapId, null, false, cancellationToken);
    }

    /// <summary>The same state for another scene: the last picture when there is one, and the pose in that scene.</summary>
    /// <param name="sceneMapId">The map whose scene is now shown.</param>
    /// <param name="cancellationToken">Checked first and handed to the picture.</param>
    /// <returns>The update; the walk's refusal again when it has no state.</returns>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public TravelsFaithfulUpdate Rescene(int sceneMapId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_world is not { } world || _state is not { } state)
        {
            return Refused(_refusal ?? string.Empty);
        }

        if (_lastRgba is { } last && _lastObjects == _objectsShown)
        {
            return new TravelsFaithfulUpdate(state, last, null, null, false, _objectsShown,
                PoseOf(world, sceneMapId, state));
        }

        return Draw(world, sceneMapId, null, false, cancellationToken);
    }

    /// <summary>
    ///     The 3D camera that stands at a pose: the current camera's lens, limits and eye-to-pivot distance (clamped to
    ///     the limits), looking along the pose.
    /// </summary>
    /// <param name="pose">The walk's matched pose (<see cref="TravelsScreenWorld.ScenePose" />).</param>
    /// <param name="current">The 3D view's current camera.</param>
    /// <returns>The camera.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     The camera measures the distance again in double precision from its Float32 end points and refuses one that
    ///     rounds past a limit.
    /// </exception>
    public static CameraNavigationState Camera(CameraPose pose, CameraNavigationState current)
    {
        ArgumentNullException.ThrowIfNull(pose);
        ArgumentNullException.ThrowIfNull(current);
        var distance = Math.Clamp(current.Distance, current.Limits.MinimumDistance, current.Limits.MaximumDistance);
        return new CameraNavigationState(pose.Position, pose.Position + pose.Forward * (float)distance,
            TravelsWorldFrame.WorldUp, current.Lens, current.Limits);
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

    /// <summary>
    ///     The pose of a state in a scene (<see cref="TravelsScreenWorld.ScenePose" />, by the lens rule of
    ///     <see cref="GameLens" />), or null when it fails.
    /// </summary>
    /// <param name="world">The world.</param>
    /// <param name="sceneMapId">The map whose scene is shown.</param>
    /// <param name="state">The state.</param>
    /// <returns>The pose, or null.</returns>
    private CameraPose? PoseOf(TravelsScreenWorld world, int sceneMapId, TravelsWalkState state)
    {
        try
        {
            return world.ScenePose(sceneMapId, state.Place, GameLens);
        }
        catch (Exception failure) when (failure is not (OperationCanceledException or OutOfMemoryException))
        {
            // A pose that cannot be built (art that does not cut) leaves the 3D camera where it is.
            return null;
        }
    }

    /// <summary>
    ///     Where the scene starts (<see cref="TravelsScreenWorld.Start" />), or, when that cell refuses a step under the
    ///     objects state, the nearest cell that does not (<see cref="TravelsWalker.Nearest" />).
    /// </summary>
    /// <param name="world">The world.</param>
    /// <param name="walker">The walker.</param>
    /// <param name="sceneMapId">The map whose scene is shown.</param>
    /// <param name="objectsShown">Whether the objects are shown (and block).</param>
    /// <returns>The state.</returns>
    private TravelsWalkState SceneStart(TravelsScreenWorld world, TravelsWalker walker, int sceneMapId,
        bool objectsShown)
    {
        var start = world.Start(sceneMapId);
        var state = new TravelsWalkState(Game, sceneMapId, start.X, start.Y, start.Facing);
        if (walker.Blocking(state.MapId, state.X, state.Y, objectsShown) != TravelsWalkRefusal.None)
        {
            state = walker.Nearest(state, objectsShown);
        }

        return state;
    }

    /// <summary>Opens the install's world once; a refusal is kept and the world never opened again.</summary>
    /// <param name="cancellationToken">Handed to the opening.</param>
    /// <returns>The world, or null with the refusal kept.</returns>
    private TravelsScreenWorld? Open(CancellationToken cancellationToken)
    {
        if (_world is { } world)
        {
            return world;
        }

        if (_openRefusal is not null)
        {
            return null;
        }

        try
        {
            _world = TravelsScreenWorld.Open(Game, Root, cancellationToken);
        }
        catch (Exception failure) when (IsRefusal(failure))
        {
            _openRefusal = failure.Message;
            return null;
        }

        return _world;
    }

    /// <summary>An update without a state: the walk could not begin.</summary>
    /// <param name="refusal">The reason.</param>
    /// <returns>The update.</returns>
    private TravelsFaithfulUpdate Refused(string refusal)
    {
        _refusal = refusal;
        return new TravelsFaithfulUpdate(null, null, refusal, null, false, _objectsShown, null);
    }

    /// <summary>
    ///     The picture of the walk's state (<see cref="TravelsScreenWorld.ComposeWalked" />), or its refusal, with the
    ///     pose of the state in the scene.
    /// </summary>
    /// <param name="world">The world.</param>
    /// <param name="sceneMapId">The map whose scene is shown.</param>
    /// <param name="step">The move that led here, or null.</param>
    /// <param name="fellBack">
    ///     Whether a carried eye gave no place a player can stand, so the walk began at the scene start.
    /// </param>
    /// <param name="cancellationToken">Handed to the picture.</param>
    /// <returns>The update.</returns>
    private TravelsFaithfulUpdate Draw(TravelsScreenWorld world, int sceneMapId, TravelsWalkStep? step, bool fellBack,
        CancellationToken cancellationToken)
    {
        var state = _state!.Value;
        byte[]? rgba = null;
        string? refusal = null;
        try
        {
            var frame = world.ComposeWalked(state.MapId, state.X, state.Y, state.Facing, _objectsShown,
                cancellationToken);
            rgba = frame.Rgba.ToArray();
        }
        catch (Exception failure) when (failure is not (OperationCanceledException or OutOfMemoryException))
        {
            // The export's refusal (a cell no player stands on, a missing picture) is shown in the picture's place.
            refusal = failure.Message;
        }

        _lastRgba = rgba;
        _lastObjects = _objectsShown;
        return new TravelsFaithfulUpdate(state, rgba, refusal, step, fellBack, _objectsShown,
            PoseOf(world, sceneMapId, state));
    }
}
