using System.Collections.Immutable;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>
///     Every map's objects of one Stormhold or Dawnstar install, in id order: the hub's people, and each dungeon's
///     monsters and chests as the game's object step places them (<see cref="TravelsObjectGenerator" />), with
///     Dawnstar's champions.
/// </summary>
/// <remarks>
///     <para>
///         <b>Order and counters.</b> Read from both games' classes with <c>javap</c> as a behavior oracle and written
///         down as a specification (TRAVELS-3D S3-objects-dawnstar 1.2, 3.4 and S3-objects-stormhold 1.4, 3.2, 3.3,
///         3.8); clean room: nothing is transliterated. Dawnstar makes every dungeon's objects at load, maps 2 to 37 in
///         id order, the two serial counters carried from 0; they are shown as a new game places them. Stormhold makes
///         a population group's objects when the group opens: group 0 (maps 2, 3, 4, 11, 12, 13, 20, 21, 22, 29, 30,
///         31) at a new game, in that order, the counters carried from 0; groups 1 to 8 in play, so their cells, types,
///         lock bytes and contents are shown and their serials are not (they depend on play).
///     </para>
///     <para>
///         <b>The walls again.</b> The object step continues each map's Random after its walls, and
///         <see cref="JavaRandom" /> has no copy, so each placed map's walls are generated once more through the
///         wall generator's draw seam with a Random of its own, which then goes on into the objects. The regenerated
///         grid must equal the interior's (a digest check): it throws when a caller hands in interiors built from
///         scripted draws. A map whose walls were refused is skipped before the check; a test that substitutes a
///         generated interior builds its objects with <see cref="TravelsObjectGenerator.Place" /> directly.
///     </para>
///     <para>
///         <b>Refusals.</b> A map whose walls were refused gets no objects and says so. Tables that do not read refuse
///         every dungeon's monsters and chests with the tables' reason (the people stay). Where the game itself would
///         stop on a table value (<see cref="TravelsObjectGenerator.GameStopPrefix" />): Dawnstar's load stops, so
///         every dungeon is refused naming the first such map; Stormhold's population of the group stops, so that map
///         and every later map of its group in the group's order are refused, and the other groups are not affected
///         (Inferred from S3-objects-stormhold 3.2; what catches the throw in the game is not settled).
///     </para>
/// </remarks>
internal sealed class TravelsWorldObjects
{
    /// <summary>The reason of a map whose walls were refused.</summary>
    public const string WallsRefused = "the walls were refused, so the game has no such map";

    /// <summary>The reason when no tables were handed in.</summary>
    public const string TablesNotRead = "the object tables were not read";

    private TravelsWorldObjects(TravelsWorldGame game, IReadOnlyList<TravelsMapObjects> maps)
    {
        Game = game;
        Maps = maps;
        MarkerCount = maps.Sum(static map => map.Monsters.Length + map.Chests.Length + map.People.Length);
    }

    /// <summary>The game.</summary>
    public TravelsWorldGame Game { get; }

    /// <summary>Every map's objects in id order, the hub first, one per map.</summary>
    public IReadOnlyList<TravelsMapObjects> Maps { get; }

    /// <summary>The monsters, chests and people of every map together.</summary>
    public int MarkerCount { get; }

    /// <summary>A map's objects.</summary>
    /// <param name="id">The 1-based map id.</param>
    /// <returns>The objects, placed or refused.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not a map of the world.</exception>
    public TravelsMapObjects Map(int id)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(id, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(id, Maps.Count);
        return Maps[id - 1];
    }

    /// <summary>Places every map's objects of a world.</summary>
    /// <param name="game">Stormhold or Dawnstar.</param>
    /// <param name="graph">The install's parsed <c>geomin.dat</c> (row i is map i + 1).</param>
    /// <param name="interiors">The world's interiors, built from the same graph by the wall generator.</param>
    /// <param name="tables">The three object tables, or null when they were not read.</param>
    /// <param name="cancellationToken">Checked before each map.</param>
    /// <returns>The objects.</returns>
    /// <exception cref="ArgumentNullException">The game, the graph or the interiors are null.</exception>
    /// <exception cref="ArgumentException">The graph and the interiors do not hold the same number of maps.</exception>
    /// <exception cref="InvalidOperationException">
    ///     A map's walls generated again differ from its interior (interiors not built by the wall generator).
    /// </exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public static TravelsWorldObjects Build(TravelsWorldGame game, TravelsGeometryTable graph,
        TravelsWorldInteriors interiors, TravelsObjectTables? tables, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(interiors);
        var culture = CultureInfo.InvariantCulture;
        if (graph.Dungeons.Length != interiors.Maps.Count)
        {
            throw new ArgumentException(string.Create(culture,
                $"The graph has {graph.Dungeons.Length} maps and the interiors {interiors.Maps.Count}."),
                nameof(interiors));
        }

        var rules = TravelsObjectRules.For(game.Game);
        var read = tables ?? TravelsObjectTables.Refused(TablesNotRead);
        var maps = new TravelsMapObjects[interiors.Maps.Count];
        maps[0] = Hub(rules, interiors.Map(TravelsDungeonLayout.HubId));
        for (var group = 0; group < rules.Groups.Length; group++)
        {
            var counters = group == 0 ? new TravelsObjectCounters(0, 0) : null;
            var state = group == 0 ? TravelsObjectState.NewGame : TravelsObjectState.OnOpening;
            int? stoppedAt = null;
            foreach (var id in rules.Groups[group])
            {
                cancellationToken.ThrowIfCancellationRequested();
                var interior = interiors.Map(id);
                if (interior.Grid is not { } grid)
                {
                    maps[id - 1] = Refused(rules, interior, state, null, [], WallsRefused);
                    continue;
                }

                var people = TravelsObjectGenerator.PeopleOf(rules, interior);
                if (!read.IsRead)
                {
                    maps[id - 1] = Refused(rules, interior, state, grid, people, read.Refusal!);
                    continue;
                }

                if (stoppedAt is { } stopper)
                {
                    maps[id - 1] = Refused(rules, interior, state, grid, people, string.Create(culture,
                        $"map {stopper}, earlier in this group, stops the game's population of the group"));
                    continue;
                }

                var row = graph.Dungeons[id - 1];
                var random = new JavaRandom(game.Generator.Seed(id));
                var walls = TravelsWallGenerator.Generate(game.Generator, id, row.ExitDirection, row.ReturnDirection,
                    random.NextInt, TravelsWallGenerator.AttemptCap);
                if (walls.Grid is null || !string.Equals(walls.Grid.Sha256, grid.Sha256, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(string.Create(culture,
                        $"Map {id}'s walls differ between two runs of the same generator."));
                }

                var placed = TravelsObjectGenerator.Place(rules, walls, random.NextInt, read, counters, state);
                maps[id - 1] = placed;
                if (game.Game == BethesdaGame.Stormhold && TravelsObjectGenerator.TryGameStop(placed, out _))
                {
                    // S3-objects-stormhold 3.2: the population method walks the group; a throw leaves it.
                    stoppedAt = id;
                }
            }
        }

        if (game.Game == BethesdaGame.Dawnstar)
        {
            StopTheLoad(interiors, maps);
        }

        return new TravelsWorldObjects(game, Array.AsReadOnly(maps));
    }

    /// <summary>The hub: its people, no monsters or chests, its pattern's grid.</summary>
    private static TravelsMapObjects Hub(TravelsObjectRules rules, TravelsInterior hub)
    {
        var people = ImmutableArray.CreateBuilder<TravelsPersonRecord>(rules.HubPeople.Length);
        foreach (var person in rules.HubPeople)
        {
            people.Add(new TravelsPersonRecord(hub.MapId, person.Row, person.Name, person.SlotName, person.X,
                person.Y));
        }

        return new TravelsMapObjects(hub.MapId, TravelsObjectState.NewGame, [], [], people.MoveToImmutable(),
            hub.Grid, new TravelsObjectProvenance(hub.Provenance.RuleId, 0, 0, null));
    }

    /// <summary>A dungeon with no monsters and chests, for a reason.</summary>
    private static TravelsMapObjects Refused(TravelsObjectRules rules, TravelsInterior interior,
        TravelsObjectState state, TravelsInteriorGrid? grid, ImmutableArray<TravelsPersonRecord> people, string reason)
    {
        return new TravelsMapObjects(interior.MapId, state, [], [], people, grid,
            new TravelsObjectProvenance(rules.RuleId, 0, 0, reason));
    }

    /// <summary>
    ///     Dawnstar's load stops at the first map, in id order, where the game would throw (S3-objects-dawnstar 1.2
    ///     item 5): every dungeon that has walls then gets no monsters and chests, naming that map.
    /// </summary>
    private static void StopTheLoad(TravelsWorldInteriors interiors, TravelsMapObjects[] maps)
    {
        var stop = -1;
        string? detail = null;
        for (var id = TravelsWallGenerator.FirstMapId; id <= maps.Length; id++)
        {
            if (TravelsObjectGenerator.TryGameStop(maps[id - 1], out var found))
            {
                stop = id;
                detail = found;
                break;
            }
        }

        if (detail is null)
        {
            return;
        }

        var reason = string.Create(CultureInfo.InvariantCulture, $"the game's load stops at map {stop}: {detail}");
        for (var id = TravelsWallGenerator.FirstMapId; id <= maps.Length; id++)
        {
            if (interiors.Map(id).Grid is not { } grid)
            {
                continue;
            }

            var map = maps[id - 1];
            maps[id - 1] = map with
            {
                Monsters = [],
                Chests = [],
                Grid = grid,
                Provenance = map.Provenance with { Refusal = reason }
            };
        }
    }
}
