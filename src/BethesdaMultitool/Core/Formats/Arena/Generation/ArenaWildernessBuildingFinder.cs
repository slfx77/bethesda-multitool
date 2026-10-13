namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>Every wilderness tavern and temple around one city, as <see cref="ArenaWildernessBuildingFinder.Find" /> finds them.</summary>
/// <param name="Record">The city's location record (1194:3B84), whose name seeds the grid.</param>
/// <param name="InfName">The wilderness .INF of the city's climate in clear weather, whose MENU table names the doors.</param>
/// <param name="TavernWord">The MAP1 word of a tavern door, <c>(m &lt;&lt; 8) | m</c> with m = MENU[3].</param>
/// <param name="TempleWord">The MAP1 word of a temple door, m = MENU[4].</param>
/// <param name="Grid">The city's wilderness grid (217B:0084, <see cref="ArenaWildernessGrid" />), 4,096 block numbers.</param>
/// <param name="Sites">Every tavern and temple, in grid order (row-major), then in voxel order within its chunk.</param>
internal sealed record ArenaWildernessBuildingSites(
    ArenaLocationRecord Record,
    string InfName,
    ushort TavernWord,
    ushort TempleWord,
    IReadOnlyList<byte> Grid,
    IReadOnlyList<ArenaWildernessSite> Sites);

/// <summary>
///     Finds the wilderness taverns and temples around a city without generating anything the player would see: the city's
///     wilderness grid (217B:0084, seeded by the city record), and in every chunk of it the MAP1 voxels holding the tavern
///     or temple door word of the city's wilderness .INF (<see cref="ArenaWildernessBuildingDoors" />: MENU[3] and MENU[4],
///     11 and 12 in every retail wilderness .INF, so 0x0B0B and 0x0C0C). The city is not generated and no window is
///     assembled: only the WILD blocks the grid names are read, each once, and the doors found in them are cached across
///     cities, as <see cref="ArenaWildernessDungeonFinder" /> caches the dungeon doors.
///     <para>
///         Retail (the 256 grids of provinces 0 to 7; TestOutput/arena-wilderness-windows-20261012, scratch/reference.py
///         over the RE verifiers' per-block door table): 297,678 taverns and 255,358 temples, from the 36 doors of 23 of
///         the 66 WILD blocks. The .INF is the city's in clear weather, the state
///         <see cref="ArenaCityGenerationOptions.Default" /> generates the city in, and the four city quarters (grid blocks
///         1 to 4) are not searched: the game writes them from the city, and 217B:027A rewrites every equal-byte wall
///         there, so they hold no tavern or temple (verifier, TestOutput/arena-building-names-re-verify-20261012).
///     </para>
/// </summary>
internal sealed class ArenaWildernessBuildingFinder
{
    private readonly ArenaCityGenerator _cities;
    private readonly Dictionary<(int Block, ushort Tavern, ushort Temple), (ArenaWildernessSiteKind Kind, int X, int Y)[]>
        _byBlock = [];

    private readonly Dictionary<string, (ushort Tavern, ushort Temple)> _words = new(StringComparer.OrdinalIgnoreCase);
    private readonly Func<string, byte[]?> _readFile;
    private readonly Func<string, ArenaInfFile?> _readInf;

    /// <summary>Creates a finder over the city generator's tables and the install's files.</summary>
    /// <param name="cities">The city generator (location records, tables).</param>
    /// <param name="readFile">Reads a data file by name; null when the install lacks it.</param>
    /// <param name="readInf">Reads and decrypts an .INF by name; null when the install lacks it.</param>
    public ArenaWildernessBuildingFinder(ArenaCityGenerator cities, Func<string, byte[]?> readFile,
        Func<string, ArenaInfFile?> readInf)
    {
        ArgumentNullException.ThrowIfNull(cities);
        ArgumentNullException.ThrowIfNull(readFile);
        ArgumentNullException.ThrowIfNull(readInf);
        _cities = cities;
        _readFile = readFile;
        _readInf = readInf;
    }

    /// <summary>Every tavern and temple around a city (provinces 0 to 7, locals 0 to 31; the Imperial City has no grid here).</summary>
    /// <param name="province">The city's province.</param>
    /// <param name="local">The city's local slot.</param>
    /// <returns>The sites, with the grid they were found in.</returns>
    /// <exception cref="ArgumentException">The location is the Imperial City.</exception>
    /// <exception cref="FileNotFoundException">The install lacks the .INF or a WILD block.</exception>
    /// <exception cref="InvalidDataException">A block does not parse.</exception>
    public ArenaWildernessBuildingSites Find(int province, int local)
    {
        var record = _cities.Record(province, local);
        if (record.Template.Imperial)
        {
            throw new ArgumentException("The Imperial City's generation builds no wilderness grid.", nameof(province));
        }

        var tables = _cities.Tables;
        var grid = ArenaWildernessGrid.Generate(record.WildernessSeed, tables.WildernessLists);
        var weather = ArenaWeather.InfWeatherByte(ArenaWeather.Clear, record.Climate);
        var infName = tables.WildernessInfNames[ArenaWeather.WildernessInfIndex(record.Climate, weather)];
        var (tavern, temple) = Words(infName);
        var sites = new List<ArenaWildernessSite>();
        const int size = ArenaWildernessGrid.Size;
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var block = grid[y * size + x];
                if (block <= ArenaGenerationTables.QuarterCount)
                {
                    continue;
                }

                foreach (var (kind, localX, localY) in SitesIn(block, tavern, temple))
                {
                    sites.Add(new ArenaWildernessSite(kind, x, y, localX, localY, block));
                }
            }
        }

        return new ArenaWildernessBuildingSites(record, infName, tavern, temple, grid, sites);
    }

    /// <summary>The tavern and temple door words of a wilderness .INF (MENU[3] and MENU[4]), cached by name.</summary>
    private (ushort Tavern, ushort Temple) Words(string infName)
    {
        if (!_words.TryGetValue(infName, out var words))
        {
            var inf = _readInf(infName) ?? throw new FileNotFoundException($"The install has no {infName}.", infName);
            var menu = ArenaInfMenuTables.FromInf(inf).Menu;
            words = (DoorWord(menu[ArenaWildernessBuildingDoors.TavernMenuIndex]),
                DoorWord(menu[ArenaWildernessBuildingDoors.TempleMenuIndex]));
            _words[infName] = words;
        }

        return words;
    }

    /// <summary>
    ///     The tavern and temple doors of a WILD block, row-major, cached by block and words. A word with bit 15 set (an
    ///     unset MENU entry gives 0xFFFF) names nothing, as <see cref="ArenaWildernessBuildingDoors.Find" /> reads a window.
    /// </summary>
    private (ArenaWildernessSiteKind Kind, int X, int Y)[] SitesIn(int block, ushort tavern, ushort temple)
    {
        if (!_byBlock.TryGetValue((block, tavern, temple), out var found))
        {
            var name = _cities.Tables.WildernessChunkName(block);
            var bytes = _readFile(name) ?? throw new FileNotFoundException($"The install has no {name}.", name);
            var map1 = ArenaRmdFile.Parse(bytes, name).Map1;
            var hits = new List<(ArenaWildernessSiteKind Kind, int X, int Y)>();
            for (var index = 0; index < map1.Length; index++)
            {
                var word = map1[index];
                if ((word & ArenaRandomDungeonGenerator.FlatWordBit) != 0)
                {
                    continue;
                }

                if (word == tavern)
                {
                    hits.Add((ArenaWildernessSiteKind.Tavern, index % ArenaRmdFile.Width, index / ArenaRmdFile.Width));
                }
                else if (word == temple)
                {
                    hits.Add((ArenaWildernessSiteKind.Temple, index % ArenaRmdFile.Width, index / ArenaRmdFile.Width));
                }
            }

            found = [.. hits];
            _byBlock[(block, tavern, temple)] = found;
        }

        return found;
    }

    /// <summary>The door word of a MENU entry, <c>(m &lt;&lt; 8) | m</c>.</summary>
    private static ushort DoorWord(byte menuValue)
    {
        return (ushort)((menuValue << 8) | menuValue);
    }
}
