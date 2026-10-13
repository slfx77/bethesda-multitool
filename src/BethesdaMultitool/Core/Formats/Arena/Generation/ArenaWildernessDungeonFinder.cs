namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>
///     Finds the wilderness dungeon doors around a city: its wilderness grid (217B:0084, <see cref="ArenaWildernessGrid" />,
///     seeded by the city record), and in every chunk of it the MAP1 voxels holding the door flat
///     <c>0x8000 | ITEM[15]</c> of the city's wilderness .INF (<see cref="ArenaWildernessDungeonSeed" />). Each door's
///     dungeon is then <see cref="ArenaRandomDungeonGenerator.Generate" /> of its seed, as a wilderness dungeon.
///     <para>
///         The retail census (the RE investigator's and, independently, the verifier's over the game's own grid generator
///         run in emulation): the door word is 0x8025 (*ITEM 15 = flat 37, ndent1.img, sdent1.img in snow), once each in
///         WILD010.RMD at (14, 49), WILD017.RMD at (40, 12) and WILD049.RMD at (29, 26) and nowhere else, so the 256
///         cities' grids hold 56,241 doors, 1,366 of them edge doors (the Imperial City's grid, which BMT does not build,
///         holds 212 more).
///     </para>
///     <para>
///         The .INF is the city's in clear weather, the state <see cref="ArenaCityGenerationOptions.Default" /> generates the
///         city in. The four city quarters (grid blocks 1 to 4) are not searched: the game writes them from the city on
///         leaving it, and neither census looked there (both scanned the archived WILD001..WILD004.RMD, which hold no door).
///         Parsed chunks and the doors found in them are cached across cities.
///     </para>
/// </summary>
internal sealed class ArenaWildernessDungeonFinder
{
    private readonly ArenaCityGenerator _cities;
    private readonly Dictionary<string, byte> _doorItems = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(int Block, ushort Word), (int X, int Y)[]> _doorsByBlock = [];
    private readonly Func<string, byte[]?> _readFile;
    private readonly Func<string, ArenaInfFile?> _readInf;

    /// <summary>Creates a finder over the city generator's tables and the install's files.</summary>
    /// <param name="cities">The city generator (location records, tables).</param>
    /// <param name="readFile">Reads a data file by name; null when the install lacks it.</param>
    /// <param name="readInf">Reads and decrypts an .INF by name; null when the install lacks it.</param>
    public ArenaWildernessDungeonFinder(ArenaCityGenerator cities, Func<string, byte[]?> readFile,
        Func<string, ArenaInfFile?> readInf)
    {
        ArgumentNullException.ThrowIfNull(cities);
        ArgumentNullException.ThrowIfNull(readFile);
        ArgumentNullException.ThrowIfNull(readInf);
        _cities = cities;
        _readFile = readFile;
        _readInf = readInf;
    }

    /// <summary>Every door around a city (provinces 0 to 7, locals 0 to 31; the Imperial City has no grid here).</summary>
    /// <param name="province">The city's province.</param>
    /// <param name="local">The city's local slot.</param>
    /// <returns>The doors.</returns>
    /// <exception cref="ArgumentException">The location is the Imperial City.</exception>
    /// <exception cref="FileNotFoundException">The install lacks the .INF or a WILD block.</exception>
    /// <exception cref="InvalidDataException">The .INF declares no ITEM[15], or a block does not parse.</exception>
    public ArenaWildernessDungeonDoors Find(int province, int local)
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
        var word = ArenaWildernessDungeonSeed.DoorWord(DoorItem(infName));
        var doors = new List<ArenaWildernessDungeonDoor>();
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

                foreach (var (localX, localY) in DoorsIn(block, word))
                {
                    doors.Add(new ArenaWildernessDungeonDoor(x, y, localX, localY, block));
                }
            }
        }

        return new ArenaWildernessDungeonDoors(record, infName, word, doors);
    }

    /// <summary>ITEM[15] of a wilderness .INF, cached by name.</summary>
    private byte DoorItem(string infName)
    {
        if (!_doorItems.TryGetValue(infName, out var item))
        {
            var inf = _readInf(infName) ?? throw new FileNotFoundException($"The install has no {infName}.", infName);
            item = ArenaInfMenuTables.FromInf(inf).Items[ArenaWildernessDungeonSeed.DoorItem];
            if (item == ArenaInfMenuTables.None)
            {
                throw new InvalidDataException($"{infName} declares no *ITEM 15, the wilderness dungeon door.");
            }

            _doorItems[infName] = item;
        }

        return item;
    }

    /// <summary>The voxels of a WILD block holding the door word, row-major, cached by block and word.</summary>
    private (int X, int Y)[] DoorsIn(int block, ushort word)
    {
        if (!_doorsByBlock.TryGetValue((block, word), out var found))
        {
            var name = _cities.Tables.WildernessChunkName(block);
            var bytes = _readFile(name) ?? throw new FileNotFoundException($"The install has no {name}.", name);
            var map1 = ArenaRmdFile.Parse(bytes, name).Map1;
            var hits = new List<(int X, int Y)>();
            for (var index = 0; index < map1.Length; index++)
            {
                if (map1[index] == word)
                {
                    hits.Add((index % ArenaRmdFile.Width, index / ArenaRmdFile.Width));
                }
            }

            found = [.. hits];
            _doorsByBlock[(block, word)] = found;
        }

        return found;
    }
}
