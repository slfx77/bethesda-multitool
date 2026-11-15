using System.Collections.Immutable;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Travels.Generation;

/// <summary>
///     The rules by which Stormhold's and Dawnstar's one wall generator differs between the two games, where a
///     difference bears on a cell the generator stores.
/// </summary>
/// <remarks>
///     <para>
///         <b>Modeled.</b> Read from the games' classes with <c>javap</c> as a behavior oracle (clean room: nothing is
///         transliterated). (1) The seed: the map id times 8,000 in Dawnstar and times 5,000 in Stormhold, an int product
///         widened to a long. (2) The special cell's value: 32 in Dawnstar's maps 3, 12, 21 and 30, 8 in every other
///         Dawnstar map and in every Stormhold map. (3) The carve guard: a carve leaves a cell whose value is exactly 8 in
///         both games, and in Dawnstar also one whose value is exactly 32; equalities, not bit tests.
///     </para>
///     <para>
///         <b>Not modeled</b>, because no stored cell depends on them: where each game keeps the generator, who allocates
///         the grid, where the door codes are read, the per-attempt arrays, the room box bounds held as locals or
///         fields, the callers' loops over the maps, Dawnstar's static side effect of a person cell, and what each game
///         draws from the Random after the walls. Two differences are failures of the game's load: Dawnstar keeps
///         generating doorless grids when geomin.dat does not read while Stormhold abandons the load, and an exception
///         in the generator stops the load in both. A caller passes door codes from BMT's own parse of geomin.dat, and
///         <see cref="TravelsWallGenerator" /> refuses a map where the game's generator fails.
///     </para>
///     <para>
///         <b>Rule id.</b> <see cref="RuleId" /> names the rule set; its number rises when a rule of this port changes, so
///         a stored digest names the rules it was made by.
///     </para>
/// </remarks>
/// <param name="Game">The game.</param>
/// <param name="RuleId">The rule set's id.</param>
/// <param name="SeedPerMapId">The constant a map id is multiplied by to seed the map's Random.</param>
/// <param name="PersonMapIds">The maps whose special cell holds 32 instead of 8.</param>
/// <param name="GuardsPersonCells">Whether a carve also leaves a cell whose value is exactly 32.</param>
internal sealed record TravelsGeneratorProfile(
    BethesdaGame Game,
    string RuleId,
    int SeedPerMapId,
    ImmutableArray<int> PersonMapIds,
    bool GuardsPersonCells)
{
    /// <summary>Stormhold (2003): seed id x 5,000; the special cell is 8 in every map; the guard keeps 8 only.</summary>
    public static TravelsGeneratorProfile Stormhold { get; } =
        new(BethesdaGame.Stormhold, "stormhold.walls.1", 5_000, [], false);

    /// <summary>
    ///     Dawnstar (2004): seed id x 8,000; the special cell is 32 in maps 3, 12, 21 and 30, else 8; the guard keeps 8
    ///     and 32.
    /// </summary>
    public static TravelsGeneratorProfile Dawnstar { get; } =
        new(BethesdaGame.Dawnstar, "dawnstar.walls.1", 8_000, [3, 12, 21, 30], true);

    /// <summary>The profile of a game.</summary>
    /// <param name="game">Stormhold or Dawnstar.</param>
    /// <returns>The profile.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Another game.</exception>
    public static TravelsGeneratorProfile For(BethesdaGame game)
    {
        return game switch
        {
            BethesdaGame.Stormhold => Stormhold,
            BethesdaGame.Dawnstar => Dawnstar,
            _ => throw new ArgumentOutOfRangeException(nameof(game), game,
                "Only Stormhold and Dawnstar share this engine.")
        };
    }

    /// <summary>
    ///     The seed of a map's Random: the id times <see cref="SeedPerMapId" /> in 32-bit int arithmetic that wraps,
    ///     then widened to a long.
    /// </summary>
    /// <param name="mapId">The map id.</param>
    /// <returns>The seed.</returns>
    public long Seed(int mapId)
    {
        var product = unchecked(mapId * SeedPerMapId);
        return product;
    }

    /// <summary>The value the special cell of a map takes: 32 for a person map, else 8.</summary>
    /// <param name="mapId">The map id.</param>
    /// <returns><see cref="TravelsCellBits.Person" /> or <see cref="TravelsCellBits.Warp" />.</returns>
    public TravelsCellBits SpecialCellValue(int mapId)
    {
        return PersonMapIds.Contains(mapId) ? TravelsCellBits.Person : TravelsCellBits.Warp;
    }

    /// <summary>
    ///     Whether a carve leaves a cell as it is: exactly 8, or in a game that guards person cells exactly 32.
    /// </summary>
    /// <param name="cell">The cell's current value.</param>
    /// <returns>True when the carve skips the cell.</returns>
    public bool Guards(TravelsCellBits cell)
    {
        return cell == TravelsCellBits.Warp || (GuardsPersonCells && cell == TravelsCellBits.Person);
    }
}
