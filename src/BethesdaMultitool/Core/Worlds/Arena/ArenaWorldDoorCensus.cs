namespace BethesdaMultitool.Core.Worlds.Arena;

/// <summary>
///     The wilderness dungeon doors around one city as the catalog found them (<c>ArenaWildernessDungeonFinder</c>): how
///     many, how many are edge doors, and how many the catalog lists.
/// </summary>
/// <param name="Province">The city's province.</param>
/// <param name="Local">The city's local slot.</param>
/// <param name="Doors">The doors in the city's wilderness grid (0 when they could not be found).</param>
/// <param name="EdgeDoors">The doors entered with a window corner of -1, on the grid's west or north edge.</param>
/// <param name="Listed">
///     The doors whose dungeons the catalog lists: the <see cref="ArenaWorldCatalogBuilder.ListedWildernessDungeons" />
///     nearest the city and every door a listed wilderness window shows (<c>ArenaWildernessWindowPlanner.ListedDungeonDoors</c>).
/// </param>
/// <param name="Reason">Why the doors could not be found, or null.</param>
internal sealed record ArenaWorldDoorCensus(int Province, int Local, int Doors, int EdgeDoors, int Listed, string? Reason);
