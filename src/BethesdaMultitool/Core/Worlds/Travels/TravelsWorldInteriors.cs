using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>
///     Every map's generated interior of one Stormhold or Dawnstar install, in id order: the hub's fixed pattern
///     (<see cref="TravelsHubPattern" />) and the 36 dungeons the wall generator builds
///     (<see cref="TravelsWallGenerator" />) from the install's own <c>geomin.dat</c> rows.
/// </summary>
/// <remarks>
///     <para>
///         <b>What is generated.</b> A dungeon's grid is the one right after the engine's wall generator: rock, open
///         floor and its one special cell; the hub's grid is the pattern its map constructor builds in a new session,
///         with the people's cells marked. Monsters, chests, items and any cell the game writes later while it runs
///         are not generated. The hub never goes through the wall generator, as in the game. The door codes come from
///         BMT's own parse of <c>geomin.dat</c> (column 4, then column 5).
///     </para>
///     <para>
///         <b>Refusals.</b> A map the wall generator refuses keeps its place in the list with no grid and the reason
///         (<see cref="TravelsInteriorProvenance.Refusal" />); the other maps are still generated, each from its own
///         Random. The constructor refuses a list that is not one interior per map in id order, or a grid whose size
///         is not its map's footprint.
///     </para>
///     <para>
///         <b>Cost.</b> No file is opened: the build reads only the parsed rows. <see cref="TravelsWorldSource" />
///         builds one set per source at its first map, scene or model load and keeps it for the source's life.
///     </para>
/// </remarks>
internal sealed class TravelsWorldInteriors
{
    /// <summary>Takes one interior per map, checked.</summary>
    /// <param name="game">The game the interiors belong to.</param>
    /// <param name="maps">One interior per map, in id order, the hub first.</param>
    /// <exception cref="ArgumentNullException">An argument or an entry is null.</exception>
    /// <exception cref="ArgumentException">
    ///     The list does not hold one interior per map in id order, or a grid is not its map's footprint size.
    /// </exception>
    public TravelsWorldInteriors(TravelsWorldGame game, IReadOnlyList<TravelsInterior> maps)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(maps);
        var culture = CultureInfo.InvariantCulture;
        if (maps.Count != TravelsGeometryTable.RowCount)
        {
            throw new ArgumentException(string.Create(culture,
                $"A Travels world has {TravelsGeometryTable.RowCount} maps; {maps.Count} interiors were given."),
                nameof(maps));
        }

        var generated = 0;
        for (var index = 0; index < maps.Count; index++)
        {
            var map = maps[index];
            ArgumentNullException.ThrowIfNull(map, nameof(maps));
            if (map.MapId != index + 1)
            {
                throw new ArgumentException(string.Create(culture,
                    $"Interior {index} is map {map.MapId}; map {index + 1} belongs there."), nameof(maps));
            }

            if (map.Grid is not { } grid)
            {
                continue;
            }

            var expected = map.MapId == TravelsDungeonLayout.HubId
                ? TravelsDungeonLayout.HubSize
                : TravelsDungeonLayout.DungeonSize;
            if (grid.Size != expected)
            {
                throw new ArgumentException(string.Create(culture,
                    $"Map {map.MapId}'s interior is {grid.Size} x {grid.Size} cells; its footprint is {expected} x " +
                    $"{expected}."), nameof(maps));
            }

            generated++;
        }

        Game = game;
        Maps = maps.ToList().AsReadOnly();
        GeneratedCount = generated;
    }

    /// <summary>The game.</summary>
    public TravelsWorldGame Game { get; }

    /// <summary>Every map's interior in id order, the hub first.</summary>
    public IReadOnlyList<TravelsInterior> Maps { get; }

    /// <summary>The maps that have a grid (the maps the generator did not refuse).</summary>
    public int GeneratedCount { get; }

    /// <summary>
    ///     Generates every map of a graph: the hub's fixed pattern for map 1, the wall generator with the row's exit
    ///     and return codes for every other map.
    /// </summary>
    /// <param name="game">Stormhold or Dawnstar.</param>
    /// <param name="graph">The install's parsed <c>geomin.dat</c>.</param>
    /// <param name="cancellationToken">Checked before each map.</param>
    /// <returns>The interiors.</returns>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public static TravelsWorldInteriors Build(TravelsWorldGame game, TravelsGeometryTable graph,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(graph);
        var maps = new List<TravelsInterior>(graph.Dungeons.Length);
        foreach (var row in graph.Dungeons)
        {
            cancellationToken.ThrowIfCancellationRequested();
            maps.Add(row.Id == TravelsDungeonLayout.HubId
                ? TravelsHubPattern.For(game.Game)
                : TravelsWallGenerator.Generate(game.Generator, row.Id, row.ExitDirection, row.ReturnDirection));
        }

        return new TravelsWorldInteriors(game, maps);
    }

    /// <summary>A map's interior.</summary>
    /// <param name="id">The 1-based map id.</param>
    /// <returns>The interior, refused or not.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not a map of the world.</exception>
    public TravelsInterior Map(int id)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(id, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(id, Maps.Count);
        return Maps[id - 1];
    }
}
