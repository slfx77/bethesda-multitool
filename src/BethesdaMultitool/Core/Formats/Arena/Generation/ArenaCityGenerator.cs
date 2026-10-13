namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>
///     Runs the game's whole city path for one location, in the game's order, over the executable's
///     tables and the install's files:
///     <list type="number">
///         <item>the location record and skeleton (1194:3B84, 1194:3D05, 1194:3D91);</item>
///         <item>
///             the city build (1194:0292): skeleton (0000:E87C), post pass (1194:05A9), plan
///             (1194:02DA..1194:0368) and blocks (1194:03A2), seeded with <c>(x &lt;&lt; 16) | y</c>;
///         </item>
///         <item>the .INF of the climate and weather (0000:0F05, 0000:0896) and its MENU/ITEM tables (0000:EC03);</item>
///         <item>the building tables (1194:3EC3) and the doors (0000:43B1);</item>
///         <item>the four city quarters (217B:027A) and the wilderness grid (217B:0084).</item>
///     </list>
///     Files are read through delegates (an <see cref="ArenaLevelLibrary" /> supplies them in
///     <see cref="ArenaWorldGenerator" />: loose first, then GLOBAL.BSA, .INF decrypted by residency).
///     Parsed block and chunk files are cached across locations.
///     <para>
///         The name generator (<see cref="NameGenerator" />) reads the syllable file the executable names
///         (NAMECHNK.DAT) through the same delegate, the plain file first as 0000:6B22 does, on first use
///         only: a city generates without it, and only its expanded equipment store names need it.
///     </para>
/// </summary>
internal sealed class ArenaCityGenerator
{
    private readonly Dictionary<string, byte[]> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ArenaMifFile> _mifs = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ArenaInfMenuTables> _infs = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, ArenaRmdFile> _chunks = [];
    private readonly Func<string, byte[]?> _readFile;
    private readonly Func<string, ArenaInfFile?> _readInf;
    private readonly byte[] _terrain;
    private readonly Lazy<(ArenaNameGenerator? Generator, string? Reason)> _names;

    /// <summary>Creates a generator.</summary>
    /// <param name="tables">The executable's tables.</param>
    /// <param name="cityData">CITYDATA.00.</param>
    /// <param name="terrainFile">TERRAIN.IMG, whole.</param>
    /// <param name="readFile">Reads a data file by name; null when the install lacks it.</param>
    /// <param name="readInf">Reads and decrypts an .INF by name; null when the install lacks it.</param>
    public ArenaCityGenerator(
        ArenaGenerationTables tables,
        ArenaCityDataFile cityData,
        byte[] terrainFile,
        Func<string, byte[]?> readFile,
        Func<string, ArenaInfFile?> readInf)
    {
        ArgumentNullException.ThrowIfNull(tables);
        ArgumentNullException.ThrowIfNull(cityData);
        ArgumentNullException.ThrowIfNull(terrainFile);
        ArgumentNullException.ThrowIfNull(readFile);
        ArgumentNullException.ThrowIfNull(readInf);
        Tables = tables;
        CityData = cityData;
        _terrain = terrainFile;
        _readFile = readFile;
        _readInf = readInf;
        _names = new Lazy<(ArenaNameGenerator? Generator, string? Reason)>(LoadNameGenerator);
    }

    /// <summary>The executable's tables.</summary>
    public ArenaGenerationTables Tables { get; }

    /// <summary>CITYDATA.</summary>
    public ArenaCityDataFile CityData { get; }

    /// <summary>
    ///     The name generator over the install's NAMECHNK.DAT (<see cref="ArenaGenerationTables.NameGenerator" />), read on
    ///     first use; null when the install lacks the file or it fails validation
    ///     (<see cref="NameGeneratorUnavailableReason" />).
    /// </summary>
    public ArenaNameGenerator? NameGenerator => _names.Value.Generator;

    /// <summary>Why <see cref="NameGenerator" /> is null, or null when it is available.</summary>
    public string? NameGeneratorUnavailableReason => _names.Value.Reason;

    /// <summary>The location record of a city location, alone.</summary>
    public ArenaLocationRecord Record(int province, int local)
    {
        return ArenaLocationRecord.Build(Tables, CityData, _terrain, province, local);
    }

    /// <summary>Generates a city location (province 0-7 with local 0-31, or the Imperial City, province 8 local 0).</summary>
    public ArenaGeneratedCity Generate(int province, int local, ArenaCityGenerationOptions? options = null)
    {
        options ??= ArenaCityGenerationOptions.Default;
        var record = Record(province, local);
        var template = record.Template;

        // 1194:0292: seed (x << 16) | y; skeleton; post pass; then, outside the Imperial Province,
        // the plan and the blocks. The Imperial City returns after the post pass (1194:02C2..02D4).
        var random = new ArenaRandom(record.CitySeed);
        var weather = ArenaWeather.InfWeatherByte(options.RegionWeather, record.Climate);
        var planes = ArenaMemoryPlanes.LoadSkeleton(Mif(template.SkeletonName), options.FrameSegment);
        planes.ApplySkeletonPostPass(weather, options.SnowRemovableFlats.ToArray());

        ArenaCityBlockPlan? plan = null;
        if (!template.Imperial)
        {
            plan = ArenaCityPlanner.Plan(template, template.ReservedCells, Tables, random);
            foreach (var block in plan.Blocks)
            {
                if (block is not null)
                {
                    planes.StitchBlock(BlockLevel(block.Name), block.Row, block.Column);
                }
            }
        }

        var cityInf = Tables.CityInfNames[ArenaWeather.CityInfIndex(record.Climate, weather)];
        var wildernessInf = Tables.WildernessInfNames[ArenaWeather.WildernessInfIndex(record.Climate, weather)];
        var infTables = InfTables(cityInf);
        var buildings = ArenaCityBuildings.Build(template, record.CitySeed, Tables, planes.Map1, infTables.Menu,
            HeaderCounts, options.ImperialPlanCells);
        var doors = ArenaCityDoors.Find(planes.Map1, infTables.Menu, template.Type, record.PalaceWord, Tables,
            template.Province);

        IReadOnlyList<ushort[]> quarters = [];
        IReadOnlyList<byte[]> quarterFiles = [];
        byte[]? grid = null;
        if (!template.Imperial)
        {
            var built = ArenaCityQuarters.Build(planes, Tables.QuarterOffsets);
            quarters = built;
            quarterFiles = ArenaCityQuarters.Encode(built);
            grid = ArenaWildernessGrid.Generate(record.WildernessSeed, Tables.WildernessLists);
        }

        return new ArenaGeneratedCity(record, plan, planes, random.Calls, weather, cityInf, wildernessInf, infTables,
            buildings, doors, quarters, quarterFiles, grid, Tables.NamePools, Tables.CityTypeWords[(int)template.Type]);
    }

    /// <summary>
    ///     The 2x2 wilderness window whose top-left chunk is grid cell (x, y), memory convention.
    ///     Chunks 1-4 are the city's own quarters (decoded from the bytes the game would have written);
    ///     every other chunk is read from the install.
    /// </summary>
    public ArenaMemoryPlanes WildernessWindow(ArenaGeneratedCity city, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(city);
        if (city.WildernessGrid is null)
        {
            throw new InvalidOperationException($"{city.Name} has no wilderness grid.");
        }

        return ArenaWildernessWindow.Assemble(city.WildernessGrid, x, y, n => Chunk(city, n), Tables.QuarterOffsets,
            city.Planes.FrameSegment);
    }

    /// <summary>The wilderness window as a level the existing consumers take.</summary>
    public ArenaGeneratedLevel WildernessLevel(ArenaGeneratedCity city, int x, int y)
    {
        var planes = WildernessWindow(city, x, y);
        return new ArenaGeneratedLevel($"{city.Name} wilderness {x},{y}", ArenaMapKind.Wilderness, planes.ToLevelPlanes(),
            city.WildernessInfName.ToUpperInvariant());
    }

    /// <summary>
    ///     Reads and validates the syllable file (1194:080B opens it by the executable's name through 0000:6B22). A
    ///     missing, unreadable or invalid file leaves the generator unavailable with the reason, never failing a city.
    /// </summary>
    private (ArenaNameGenerator? Generator, string? Reason) LoadNameGenerator()
    {
        var name = Tables.NameGenerator.FileName;
        try
        {
            var bytes = _readFile(name);
            return bytes is null
                ? (null, $"The install has no {name.ToUpperInvariant()}.")
                : (new ArenaNameGenerator(ArenaNameChunks.Parse(bytes, name.ToUpperInvariant()), Tables.NameGenerator), null);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return (null, error.Message);
        }
    }

    private ArenaRmdFile Chunk(ArenaGeneratedCity city, int number)
    {
        if (number is >= 1 and <= ArenaGenerationTables.QuarterCount)
        {
            return ArenaRmdFile.Parse(city.QuarterFiles[number - 1], Tables.WildernessChunkName(number));
        }

        if (!_chunks.TryGetValue(number, out var chunk))
        {
            var name = Tables.WildernessChunkName(number);
            chunk = ArenaRmdFile.Parse(ReadData(name), name);
            _chunks[number] = chunk;
        }

        return chunk;
    }

    private ArenaMifLevel BlockLevel(string name)
    {
        var mif = Mif(name);
        if (mif.Levels.Count == 0)
        {
            throw new InvalidDataException($"Block {name} holds no level.");
        }

        // 1194:0420..1194:0480 walk the chunks after the first LEVL in file order.
        return mif.Levels[0];
    }

    private ArenaBuildingCounts HeaderCounts(string name)
    {
        return ArenaCityBuildings.ReadHeaderCounts(ReadData(name));
    }

    private ArenaMifFile Mif(string name)
    {
        if (!_mifs.TryGetValue(name, out var mif))
        {
            mif = ArenaMifFile.Parse(ReadData(name), name);
            _mifs[name] = mif;
        }

        return mif;
    }

    private ArenaInfMenuTables InfTables(string name)
    {
        if (!_infs.TryGetValue(name, out var tables))
        {
            var inf = _readInf(name) ?? throw new FileNotFoundException($"The install has no {name}.", name);
            tables = ArenaInfMenuTables.FromInf(inf);
            _infs[name] = tables;
        }

        return tables;
    }

    private byte[] ReadData(string name)
    {
        if (!_files.TryGetValue(name, out var bytes))
        {
            bytes = _readFile(name) ?? throw new FileNotFoundException($"The install has no {name}.", name);
            _files[name] = bytes;
        }

        return bytes;
    }
}
