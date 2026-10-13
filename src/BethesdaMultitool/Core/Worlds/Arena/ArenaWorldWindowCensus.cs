namespace BethesdaMultitool.Core.Worlds.Arena;

/// <summary>
///     The wilderness windows the catalog lists for one city (<c>ArenaWildernessWindowPlanner</c>), with the taverns and
///     temples of its grid they were chosen from.
/// </summary>
/// <param name="Province">The city's province.</param>
/// <param name="Local">The city's local slot.</param>
/// <param name="Taverns">The taverns in the city's wilderness grid (0 when they could not be found).</param>
/// <param name="Temples">The temples in the grid.</param>
/// <param name="Windows">The window entries listed.</param>
/// <param name="EdgeWindows">Of those, the edge windows (<c>ArenaWildernessWindow.IsEdge</c>).</param>
/// <param name="UndefinedWindows">Of those, the windows listed with no view because the game reads them outside the grid.</param>
/// <param name="Reason">Why the taverns and temples could not be found, or null.</param>
internal sealed record ArenaWorldWindowCensus(
    int Province,
    int Local,
    int Taverns,
    int Temples,
    int Windows,
    int EdgeWindows,
    int UndefinedWindows,
    string? Reason);
