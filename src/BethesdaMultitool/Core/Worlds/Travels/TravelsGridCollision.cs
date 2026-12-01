using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>
///     The walk collision of one Stormhold or Dawnstar map's scene, from its cells: a body may stand in any cell of the
///     grid that is not rock (walls block, people never do; the grid's own edge still blocks, see the remarks), the
///     floor is at the map's floor and the ceiling at its wall height.
/// </summary>
/// <remarks>
///     <para>
///         <b>Which cells.</b> The owner's rule for the free 3D walk (2026-11-30): "wall (but not door) collision in walk
///         mode": only rock (bit 1) blocks the body (<see cref="IsWalkable" />). People (32) and monsters (2) never do
///         here, although the game refuses a step into them (S5 2.1; bit 2 never occurs in a generated grid, S2 3.3);
///         that refusal stays with the game screen's walk (Original Art, <c>TravelsWalker</c>, which refuses people
///         and monsters while the Object cards are shown) and the scene's start, which
///         stands only where the game lets the player stand (<see cref="IsGameStandable" />), so every start pose is
///         unchanged. The special cell (8) is walkable; the game warps the player there (S4 1.6; S7 3.3: Dawnstar to the
///         town at (13, 6) facing west, Stormhold to the camp at (12, 14) facing north), the scene does not.
///     </para>
///     <para>
///         <b>Frame.</b> Every query is in WORLD coordinates: the map's scene instance stands at its layout offset
///         (<see cref="Origin" />), so a point's cell is <c>floor((x - Origin.X) / 144)</c>,
///         <c>floor((z - Origin.Z) / 144)</c>, x east and y south, 144 units a cell
///         (<see cref="TravelsSceneUnits.CellUnits" />).
///     </para>
///     <para>
///         <b>Not the game's walk.</b> The game steps one whole cell per key and turns by a quarter (S5 2.3 item 1);
///         here the camera walks freely with a body of <see cref="BodyRadius" /> units and slides along walls (Arena's
///         axis-separated slide). The game's step across a map edge enters the neighbor map (S5 2.1); this grid's edge
///         blocks, and a dungeon's scene joins the grids of the maps beyond its passages
///         (<see cref="TravelsJoinedCollision" />), so its walk crosses where the step does. Written from the
///         clean-room specification of the games' movement
///         (TRAVELS-3D S5), itself read from the games' classes with <c>javap</c> as a behavior oracle; nothing is
///         transliterated.
///     </para>
/// </remarks>
internal sealed class TravelsGridCollision : ICameraCollisionProvider
{
    /// <summary>
    ///     The body's half width in units: a sixth of a cell, Shared's 24-unit base radius kept unscaled (Shared's
    ///     derived body would be about 24.7 at this unit scale; a stated choice: the game has no body, it steps whole
    ///     cells).
    /// </summary>
    public const float BodyRadius = 24f;

    // The free 3D walk: only rock blocks (the owner's rule, see the type remarks).
    private const TravelsCellBits WalkBlocking = TravelsCellBits.Rock;

    /// <summary>
    ///     The cells the game refuses a step into (S5 2.1): rock (1), a person (32) and a monster (2); also the cells
    ///     the Game lens never lands on (<see cref="TravelsLensCarryRules" />).
    /// </summary>
    internal const TravelsCellBits GameRefusing =
        TravelsCellBits.Rock | TravelsCellBits.Person | TravelsCellBits.Monster;

    private readonly TravelsInteriorGrid _grid;

    /// <summary>Takes a map's cells and where its scene instance stands.</summary>
    /// <param name="grid">The map's cells.</param>
    /// <param name="origin">The world position of the map's cell (0, 0) north-west floor corner.</param>
    /// <param name="wallHeight">The wall height in units (the ceiling's height above the floor).</param>
    /// <exception cref="ArgumentNullException">The grid is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     The wall height is not positive and finite, or the origin is not finite.
    /// </exception>
    public TravelsGridCollision(TravelsInteriorGrid grid, Vector3 origin, float wallHeight)
    {
        ArgumentNullException.ThrowIfNull(grid);
        if (!float.IsFinite(wallHeight) || wallHeight <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(wallHeight), wallHeight,
                "The wall height is positive and finite.");
        }

        var span = (float)TravelsSceneUnits.CellUnits * grid.Size;
        Bounds = new Bounds3(origin, origin + new Vector3(span, wallHeight, span));
        _grid = grid;
        Origin = origin;
        WallHeight = wallHeight;
    }

    /// <summary>The world bounds of the map: its cells from the floor to the ceiling.</summary>
    public Bounds3 Bounds { get; }

    /// <summary>The world position of the map's north-west floor corner.</summary>
    public Vector3 Origin { get; }

    /// <summary>The wall height in units.</summary>
    public float WallHeight { get; }

    /// <inheritdoc />
    public bool CanSampleGround => true;

    /// <inheritdoc />
    public bool CanSampleCeiling => true;

    /// <inheritdoc />
    public bool CanResolveHorizontal => true;

    /// <summary>Whether the free 3D walk's body may stand in a cell: inside the grid and not rock (the type remarks).</summary>
    /// <param name="x">The column, 0 the west; any value.</param>
    /// <param name="y">The row, 0 the north; any value.</param>
    /// <returns>True for a cell inside the grid without the rock bit.</returns>
    public bool IsWalkable(int x, int y)
    {
        return Inside(x, y) && (_grid[x, y] & WalkBlocking) == 0;
    }

    /// <summary>
    ///     Whether the game lets the player step into a cell: inside the grid, without the rock, person or monster bit
    ///     (S5 2.1). The scene's start stands only on such a cell; the free walk does not ask (<see cref="IsWalkable" />).
    /// </summary>
    /// <param name="x">The column, 0 the west; any value.</param>
    /// <param name="y">The row, 0 the north; any value.</param>
    /// <returns>True for a cell the game lets the player stand on.</returns>
    public bool IsGameStandable(int x, int y)
    {
        return Inside(x, y) && (_grid[x, y] & GameRefusing) == 0;
    }

    /// <summary>Whether a body centered at a world point stands in walkable cells only.</summary>
    /// <param name="x">The world X.</param>
    /// <param name="z">The world Z.</param>
    /// <returns>True when the four corners of the body's square lie in walkable cells.</returns>
    public bool IsClear(float x, float z)
    {
        return IsWalkable(Column(x - BodyRadius), Row(z - BodyRadius)) &&
               IsWalkable(Column(x + BodyRadius), Row(z - BodyRadius)) &&
               IsWalkable(Column(x - BodyRadius), Row(z + BodyRadius)) &&
               IsWalkable(Column(x + BodyRadius), Row(z + BodyRadius));
    }

    /// <inheritdoc />
    public float? SampleGround(Vector3 eye, Vector3 worldUp, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return IsOpen(eye) ? Origin.Y : null;
    }

    /// <inheritdoc />
    public float? SampleCeiling(Vector3 eye, Vector3 worldUp, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsOpen(eye))
        {
            return null;
        }

        // The nearest ceiling above the eye, as Arena's provider answers: none for an eye at or above it.
        var ceiling = Origin.Y + WallHeight;
        if (ceiling > Vector3.Dot(eye, worldUp))
        {
            return ceiling;
        }

        return null;
    }

    /// <inheritdoc />
    public Vector3 ResolveHorizontal(Vector3 eye, Vector3 requestedDisplacement, Vector3 worldUp,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var move = new Vector3(requestedDisplacement.X, 0f, requestedDisplacement.Z);
        if (IsClear(eye.X + move.X, eye.Z + move.Z))
        {
            return move;
        }

        if (IsClear(eye.X + move.X, eye.Z))
        {
            return new Vector3(move.X, 0f, 0f);
        }

        if (IsClear(eye.X, eye.Z + move.Z))
        {
            return new Vector3(0f, 0f, move.Z);
        }

        return Vector3.Zero;
    }

    /// <summary>Whether the cell under a world point lies inside the grid without the rock bit.</summary>
    private bool IsOpen(Vector3 point)
    {
        var x = Column(point.X);
        var y = Row(point.Z);
        return Inside(x, y) && !_grid.IsRock(x, y);
    }

    /// <summary>Whether a cell lies inside the grid.</summary>
    private bool Inside(int x, int y)
    {
        return x >= 0 && y >= 0 && x < _grid.Size && y < _grid.Size;
    }

    /// <summary>The column of a world X.</summary>
    private int Column(float x)
    {
        return (int)MathF.Floor((x - Origin.X) / TravelsSceneUnits.CellUnits);
    }

    /// <summary>The row of a world Z.</summary>
    private int Row(float z)
    {
        return (int)MathF.Floor((z - Origin.Z) / TravelsSceneUnits.CellUnits);
    }
}
