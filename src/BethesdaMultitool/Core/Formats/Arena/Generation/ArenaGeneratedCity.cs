namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>
///     Everything the game derives when the player enters a city location: the location record,
///     the block plan, the three planes as it holds them, the chosen .INF files and their tables,
///     the building records, the doors, the four city quarters it writes on leaving, and the
///     wilderness grid. Produced by <see cref="ArenaCityGenerator.Generate" />.
/// </summary>
internal sealed class ArenaGeneratedCity
{
    /// <summary>Assembles a result; see <see cref="ArenaCityGenerator.Generate" />.</summary>
    public ArenaGeneratedCity(
        ArenaLocationRecord record,
        ArenaCityBlockPlan? plan,
        ArenaMemoryPlanes planes,
        int randomCalls,
        byte infWeatherByte,
        string cityInfName,
        string wildernessInfName,
        ArenaInfMenuTables infTables,
        ArenaCityBuildings buildings,
        IReadOnlyList<ArenaCityDoor> doors,
        IReadOnlyList<ushort[]> quarters,
        IReadOnlyList<byte[]> quarterFiles,
        byte[]? wildernessGrid,
        ArenaBuildingNamePools namePools,
        string cityTypeWord)
    {
        Record = record;
        Plan = plan;
        Planes = planes;
        RandomCalls = randomCalls;
        InfWeatherByte = infWeatherByte;
        CityInfName = cityInfName;
        WildernessInfName = wildernessInfName;
        InfTables = infTables;
        Buildings = buildings;
        Doors = doors;
        Quarters = quarters;
        QuarterFiles = quarterFiles;
        WildernessGrid = wildernessGrid;
        NamePools = namePools;
        CityTypeWord = cityTypeWord;
    }

    /// <summary>The location record (1194:3B84).</summary>
    public ArenaLocationRecord Record { get; }

    /// <summary>The skeleton selection.</summary>
    public ArenaCityTemplate Template => Record.Template;

    /// <summary>The location name.</summary>
    public string Name => Record.Name;

    /// <summary>The block plan, or null for the Imperial City (1194:02C2 returns after the skeleton).</summary>
    public ArenaCityBlockPlan? Plan { get; }

    /// <summary>The planes, memory convention.</summary>
    public ArenaMemoryPlanes Planes { get; }

    /// <summary>Generator draws the city build took (plan and block names).</summary>
    public int RandomCalls { get; }

    /// <summary>The weather byte DGROUP:BB09 the generation used.</summary>
    public byte InfWeatherByte { get; }

    /// <summary>The city .INF (as the executable names it).</summary>
    public string CityInfName { get; }

    /// <summary>The wilderness .INF for the same climate and weather.</summary>
    public string WildernessInfName { get; }

    /// <summary>The MENU and ITEM tables of the city .INF.</summary>
    public ArenaInfMenuTables InfTables { get; }

    /// <summary>The building tables (1194:3EC3).</summary>
    public ArenaCityBuildings Buildings { get; }

    /// <summary>Every door of MAP1 and where it leads.</summary>
    public IReadOnlyList<ArenaCityDoor> Doors { get; }

    /// <summary>The four city quarters as words (empty for the Imperial City).</summary>
    public IReadOnlyList<ushort[]> Quarters { get; }

    /// <summary>The four city quarters as the game writes WILD001..WILD004.RMD (empty for the Imperial City).</summary>
    public IReadOnlyList<byte[]> QuarterFiles { get; }

    /// <summary>The 64x64 wilderness grid, or null for the Imperial City.</summary>
    public byte[]? WildernessGrid { get; }

    /// <summary>The executable's building name pools.</summary>
    public ArenaBuildingNamePools NamePools { get; }

    /// <summary>
    ///     The location's <c>%ct</c> word, the city-type word as stored (lower case: "The %ct ..." in a city-state reads
    ///     "The city-state ..."; v1.07 DGROUP:8A1B indexed by the city type DGROUP:0A47, 2DA2:03C3).
    /// </summary>
    public string CityTypeWord { get; }

    /// <summary>Whether tavern names take the coastal suffixes (coastal and not Imperial, 1194:E56B).</summary>
    public bool CoastalTavernNames => Template.Coastal && !Template.Imperial;

    /// <summary>The name of every tavern record, in record order.</summary>
    public IReadOnlyList<string> TavernNames =>
        [.. Buildings.Taverns.Select(r => ArenaCityBuildings.TavernName(r, NamePools, CoastalTavernNames))];

    /// <summary>The name of every temple record.</summary>
    public IReadOnlyList<string> TempleNames => [.. Buildings.Temples.Select(r => ArenaCityBuildings.TempleName(r, NamePools))];

    /// <summary>The name template of every equipment-store record (tokens unexpanded).</summary>
    public IReadOnlyList<string> EquipmentTemplates =>
        [.. Buildings.EquipmentStores.Select(r => ArenaCityBuildings.EquipmentTemplate(r, NamePools))];

    /// <summary>
    ///     The name of every equipment-store record, its tokens filled (<see cref="ArenaBuildingNames.EquipmentName" />):
    ///     the race is the location's province (8 for the Imperial City) and the names are male, as 1194:E626 passes them.
    /// </summary>
    /// <param name="names">The name generator (<see cref="ArenaCityGenerator.NameGenerator" />).</param>
    public IReadOnlyList<string> EquipmentNames(ArenaNameGenerator names)
    {
        ArgumentNullException.ThrowIfNull(names);
        return
        [
            .. Buildings.EquipmentStores.Select(r =>
                ArenaBuildingNames.EquipmentName(r, NamePools, names, Template.Province, CityTypeWord))
        ];
    }

    /// <summary>The city as a level the existing consumers take (cropped to the skeleton's size).</summary>
    public ArenaGeneratedLevel ToLevel()
    {
        return new ArenaGeneratedLevel(Name, ArenaMapKind.City, Planes.ToLevelPlanes(), CityInfName.ToUpperInvariant());
    }
}
