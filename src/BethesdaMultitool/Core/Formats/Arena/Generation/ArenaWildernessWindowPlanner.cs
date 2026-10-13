namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>A site a window is listed for, with its rank among the sites of its kind (1 is the nearest the city).</summary>
/// <param name="Site">The site.</param>
/// <param name="Rank">Its rank, 1 for the nearest.</param>
internal sealed record ArenaWildernessPick(ArenaWildernessSite Site, int Rank);

/// <summary>
///     One wilderness window a city's catalog lists: its corner, the sites it is listed for, every site it shows, and the
///     chunks the game reads for it.
/// </summary>
/// <param name="X">The window's corner column, -1 to 63 (the game's arithmetic, <see cref="ArenaWildernessWindow" />).</param>
/// <param name="Y">The window's corner row, -1 to 63.</param>
/// <param name="Picks">The sites this window is the window of, nearest first.</param>
/// <param name="Contents">Every site of the window's four chunks, in plane order (row, then column).</param>
/// <param name="Chunks">
///     The four chunk numbers the game reads, quarter order (<see cref="ArenaWildernessWindow.GameChunks" />), or null when
///     the window reads outside the grid.
/// </param>
/// <param name="UndefinedReason">Why the window cannot be generated (<see cref="ArenaWildernessWindow.UndefinedReason" />), or null.</param>
internal sealed record ArenaWildernessWindowPick(
    int X,
    int Y,
    IReadOnlyList<ArenaWildernessPick> Picks,
    IReadOnlyList<ArenaWildernessWindowSite> Contents,
    IReadOnlyList<int>? Chunks,
    string? UndefinedReason)
{
    /// <summary>True for an edge window (<see cref="ArenaWildernessWindow.IsEdge" />): its chunks wrap or leave the grid.</summary>
    public bool IsEdge => ArenaWildernessWindow.IsEdge(X, Y);

    /// <summary>
    ///     The squared distance of the nearest site the window is listed for (<see cref="ArenaWildernessSite.CityDistance" />),
    ///     or <see cref="long.MaxValue" /> for a window listed for none.
    /// </summary>
    public long Distance => Picks.Count == 0 ? long.MaxValue : Picks.Min(static pick => pick.Site.CityDistance);
}

/// <summary>
///     Chooses the wilderness windows a city's catalog lists, out of the 64 x 64 grid the player walks: the window that
///     holds each of the city's nearest taverns, temples and dungeon doors, grouped so that a window holding several is
///     listed once.
///     <list type="bullet">
///         <item>
///             Picks: the <see cref="NearestTaverns" /> nearest taverns, the <see cref="NearestTemples" /> nearest temples
///             and the <see cref="NearestDungeonDoors" /> nearest dungeon doors, by <see cref="ArenaWildernessSite.NearestFirst" />
///             (the squared distance from the site's voxel to the center of the city's quarters, ties by chunk row, chunk
///             column, voxel row, voxel column).
///         </item>
///         <item>
///             Window: the one the game holds while the player stands at the pick, <c>(cx - (lx &lt; 32), cy - (ly &lt; 32))</c>
///             (217B:0434 keeps the player in the window's middle quarters; <see cref="ArenaWildernessSite.WindowX" />), the
///             same rule the dungeon behind a door is seeded from. A pick's own chunk is therefore always one of its window's
///             four, at the window cell the game names it by.
///         </item>
///         <item>
///             One entry per distinct window, ordered by its nearest pick's distance, then by corner row and column.
///         </item>
///         <item>
///             Contents: every site of the four chunks the game reads for the window
///             (<see cref="ArenaWildernessWindow.GridOffsets" />, wrapping as the game wraps on an edge window), at its plane
///             voxel, in plane order, so a window's label names every tavern and temple the player would find in it, not only
///             the ones it was picked for. A window that reads outside the grid keeps the sites of its chunks inside the grid
///             and its <see cref="ArenaWildernessWindowPick.UndefinedReason" />.
///         </item>
///     </list>
///     Nothing is generated: the plan reads only the grid and the sites, so a catalog lists every window and generates one
///     only when it is opened.
/// </summary>
internal static class ArenaWildernessWindowPlanner
{
    /// <summary>Taverns per city whose windows are listed.</summary>
    public const int NearestTaverns = 2;

    /// <summary>Temples per city whose windows are listed.</summary>
    public const int NearestTemples = 2;

    /// <summary>Dungeon doors per city whose windows are listed: the four whose dungeons the catalog always lists.</summary>
    public const int NearestDungeonDoors = 4;

    /// <summary>The nearest sites of one kind, nearest first (<see cref="ArenaWildernessSite.NearestFirst" />).</summary>
    /// <param name="sites">The sites, any kinds, any order.</param>
    /// <param name="kind">The kind.</param>
    /// <param name="count">How many.</param>
    /// <returns>Up to <paramref name="count" /> sites.</returns>
    public static List<ArenaWildernessSite> Nearest(IEnumerable<ArenaWildernessSite> sites, ArenaWildernessSiteKind kind,
        int count)
    {
        ArgumentNullException.ThrowIfNull(sites);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        return [.. sites.Where(site => site.Kind == kind).Order(ArenaWildernessSite.NearestFirst).Take(count)];
    }

    /// <summary>The windows a city lists (see the type remarks).</summary>
    /// <param name="grid">The city's wilderness grid, 4,096 block numbers.</param>
    /// <param name="sites">Every tavern, temple and dungeon door of the grid, at their own chunks.</param>
    /// <param name="taverns">Taverns to pick.</param>
    /// <param name="temples">Temples to pick.</param>
    /// <param name="dungeonDoors">Dungeon doors to pick.</param>
    /// <returns>The windows, in listing order.</returns>
    public static List<ArenaWildernessWindowPick> Plan(IReadOnlyList<byte> grid, IReadOnlyList<ArenaWildernessSite> sites,
        int taverns = NearestTaverns, int temples = NearestTemples, int dungeonDoors = NearestDungeonDoors)
    {
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(sites);
        var picks = new List<ArenaWildernessPick>();
        foreach (var (kind, count) in new[]
                 {
                     (ArenaWildernessSiteKind.Tavern, taverns), (ArenaWildernessSiteKind.Temple, temples),
                     (ArenaWildernessSiteKind.DungeonDoor, dungeonDoors)
                 })
        {
            var nearest = Nearest(sites, kind, count);
            for (var index = 0; index < nearest.Count; index++)
            {
                picks.Add(new ArenaWildernessPick(nearest[index], index + 1));
            }
        }

        var byCell = ByCell(sites);
        return
        [
            .. picks.GroupBy(static pick => (pick.Site.WindowX, pick.Site.WindowY))
                .Select(group => Window(grid, byCell, group.Key.WindowX, group.Key.WindowY,
                    [.. group.OrderBy(static pick => pick.Site, ArenaWildernessSite.NearestFirst)]))
                .OrderBy(static window => window.Distance)
                .ThenBy(static window => window.Y)
                .ThenBy(static window => window.X)
        ];
    }

    /// <summary>One window and what it shows, listed for nothing (<see cref="ArenaWildernessWindowPick.Picks" /> empty).</summary>
    /// <param name="grid">The city's wilderness grid.</param>
    /// <param name="sites">Every site of the grid.</param>
    /// <param name="x">The corner column, -1 to 63.</param>
    /// <param name="y">The corner row, -1 to 63.</param>
    /// <returns>The window.</returns>
    public static ArenaWildernessWindowPick Contents(IReadOnlyList<byte> grid, IReadOnlyList<ArenaWildernessSite> sites,
        int x, int y)
    {
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(sites);
        return Window(grid, ByCell(sites), x, y, []);
    }

    /// <summary>
    ///     The dungeon doors whose dungeons a catalog lists for a city: the <see cref="NearestDungeonDoors" /> nearest, and
    ///     every door a listed window shows at its own chunk (an edge window's wrapped chunk excepted, see
    ///     <see cref="ArenaWildernessWindowSite.InPlace" />, and a window that cannot be generated shows nothing), nearest
    ///     first, so that every dungeon door on a listed window's map has its dungeon in the catalog.
    /// </summary>
    /// <param name="sites">Every site of the grid.</param>
    /// <param name="windows">The windows listed (<see cref="Plan" />).</param>
    /// <param name="nearest">The nearest doors always listed.</param>
    /// <returns>The doors, nearest first.</returns>
    public static List<ArenaWildernessSite> ListedDungeonDoors(IReadOnlyList<ArenaWildernessSite> sites,
        IReadOnlyList<ArenaWildernessWindowPick> windows, int nearest = NearestDungeonDoors)
    {
        ArgumentNullException.ThrowIfNull(sites);
        ArgumentNullException.ThrowIfNull(windows);
        var listed = new HashSet<ArenaWildernessSite>(Nearest(sites, ArenaWildernessSiteKind.DungeonDoor, nearest));
        foreach (var window in windows.Where(static window => window.UndefinedReason is null))
        {
            foreach (var shown in window.Contents)
            {
                if (shown.Kind == ArenaWildernessSiteKind.DungeonDoor && shown.InPlace)
                {
                    listed.Add(shown.Site);
                }
            }
        }

        return [.. listed.Order(ArenaWildernessSite.NearestFirst)];
    }

    /// <summary>The sites by the grid cell they lie in.</summary>
    private static Dictionary<(int X, int Y), List<ArenaWildernessSite>> ByCell(IReadOnlyList<ArenaWildernessSite> sites)
    {
        var byCell = new Dictionary<(int X, int Y), List<ArenaWildernessSite>>();
        foreach (var site in sites)
        {
            if (!byCell.TryGetValue((site.ChunkX, site.ChunkY), out var list))
            {
                list = [];
                byCell.Add((site.ChunkX, site.ChunkY), list);
            }

            list.Add(site);
        }

        return byCell;
    }

    /// <summary>A window: its chunks as the game reads them and the sites they hold, at their plane voxels.</summary>
    private static ArenaWildernessWindowPick Window(IReadOnlyList<byte> grid,
        Dictionary<(int X, int Y), List<ArenaWildernessSite>> byCell, int x, int y, List<ArenaWildernessPick> picks)
    {
        var reason = ArenaWildernessWindow.UndefinedReason(x, y);
        var offsets = ArenaWildernessWindow.GridOffsets(x, y);
        var contents = new List<ArenaWildernessWindowSite>();
        for (var quarter = 0; quarter < offsets.Length; quarter++)
        {
            var offset = offsets[quarter];
            if (offset is < 0 or >= ArenaWildernessWindow.GridLength)
            {
                continue;
            }

            var dx = quarter % 2;
            var dy = quarter / 2;
            var cell = (offset % ArenaWildernessGrid.Size, offset / ArenaWildernessGrid.Size);
            if (!byCell.TryGetValue(cell, out var held))
            {
                continue;
            }

            foreach (var site in held)
            {
                contents.Add(new ArenaWildernessWindowSite(site, dx * ArenaRmdFile.Width + site.LocalX,
                    dy * ArenaRmdFile.Depth + site.LocalY, x + dx, y + dy));
            }
        }

        contents.Sort(static (left, right) =>
            left.Row != right.Row ? left.Row.CompareTo(right.Row) : left.Column.CompareTo(right.Column));
        var chunks = reason is null ? ArenaWildernessWindow.GameChunks(grid, x, y) : null;
        return new ArenaWildernessWindowPick(x, y, picks, contents, chunks, reason);
    }
}
