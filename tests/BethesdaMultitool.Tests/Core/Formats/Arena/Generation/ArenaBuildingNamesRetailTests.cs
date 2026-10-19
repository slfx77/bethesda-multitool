using BethesdaMultitool.Core.Formats.Bsa.Index;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Arena.Generation;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena.Generation;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the building names on the retail install, against the game's own output
///     (TestOutput/arena-building-names-re-20261012, investigator; TestOutput/arena-building-names-re-verify-20261012,
///     verifier, binding): the RE's literal vectors with their near misses, every one of the 2,929 store names and every
///     wilderness cell by digest (<see cref="ArenaBuildingNameVectors" />), the 58 tavern and temple doors of 24 retail
///     windows, the Imperial City's palace gates, and the v1.04 record builder's missing temple override.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ArenaBuildingNamesRetailTests
{
    private const string NameChunkFile = "NAMECHNK.DAT";

    /// <summary>The Imperial City's palace gates: plane cell and MENU index (the investigator's palace_doors vector).</summary>
    private static readonly (int Column, int Row, int Menu)[] ImperialGates = [(60, 127, 12), (61, 127, 11)];

    /// <summary>The control cities' palaces (investigator receipts/palace_v107.json, every stage).</summary>
    private static readonly (int Province, int Local, string Interior)[] ControlPalaces =
        [(0, 2, "palace3.mif"), (1, 0, "palace2.mif"), (4, 24, "vilpal2.mif")];

    /// <summary>
    ///     The two overridden temples (verifier out/temple_override.txt): v1.07's forced record and name, and the drawn
    ///     record and name the v1.04 build keeps.
    /// </summary>
    private static readonly (int Province, int Local, ArenaBuildingRecord Forced, string ForcedName, ArenaBuildingRecord Drawn,
        string DrawnName)[] TempleOverrides =
    [
        (0, 2, new ArenaBuildingRecord(97, 53, 1, 7), "Brotherhood of Seth", new ArenaBuildingRecord(97, 53, 1, 8),
            "Brotherhood of Gideon"),
        (7, 0, new ArenaBuildingRecord(67, 35, 2, 8), "Conclave of Baal", new ArenaBuildingRecord(67, 35, 1, 5),
            "Brotherhood of Temperance")
    ];

    private static string RequireArenaRoot()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Arena();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Elder Scrolls: Arena"));
        return root;
    }

    /// <summary>Skips unless GLOBAL.BSA, CITYDATA.00 and NAMECHNK.DAT are the files the vectors were measured on.</summary>
    private static void RequireMeasuredInstall(string root)
    {
        foreach (var name in new[] { "GLOBAL.BSA", "CITYDATA.00", NameChunkFile })
        {
            var path = RequireFile(root, name);
            Assert.SkipWhen(Sha256(File.ReadAllBytes(path)) != ArenaBuildingNameVectors.InputSha256(name),
                $"{name} is not the file the building-name vectors were measured on.");
        }
    }

    private static ArenaWorldGenerator OpenAcdExe(string root)
    {
        var path = Path.Combine(root, ArenaWorldGenerator.CdExecutableName);
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage(ArenaWorldGenerator.CdExecutableName));
        return ArenaWorldGenerator.Open(ArchiveReader.Opener, root, path);
    }

    private static ArenaNameGenerator RequireNames(ArenaWorldGenerator world)
    {
        var names = world.Cities.NameGenerator;
        Assert.NotNull(names);
        return names;
    }

    private static string RequireFile(string root, string name)
    {
        var path = Path.Combine(root, name);
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage(name));
        return path;
    }

    private static string Sha256(byte[] bytes)
    {
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    private static string NamesSha256(IEnumerable<string> names)
    {
        return Sha256(Encoding.Latin1.GetBytes(string.Join("\n", names)));
    }

    /// <summary>
    ///     The loose NAMECHNK.DAT is 58 lists consuming its 3,496 bytes, and the synthetic file the default suite uses has
    ///     exactly its list counts (so the synthetic vectors draw what the retail file draws).
    /// </summary>
    [Fact]
    public void NameChunks_RetailFileIsFiftyEightListsWithTheSyntheticFilesCounts()
    {
        var root = RequireArenaRoot();
        RequireMeasuredInstall(root);
        var bytes = File.ReadAllBytes(RequireFile(root, NameChunkFile));

        var chunks = ArenaNameChunks.Parse(bytes, NameChunkFile);

        Assert.Equal(3_496, bytes.Length);
        Assert.Equal(ArenaNameChunks.ListCount, chunks.Lists.Count);
        Assert.Equal(ArenaSyntheticNames.ListCounts, chunks.Lists.Select(static list => list.Count));
    }

    /// <summary>The verifier's generator vectors (rules_for_bmt_v107.txt), each the game's output.</summary>
    [Theory]
    [InlineData(0, false, 0x00110005u, "Dunistyr Masterston")]
    [InlineData(1, false, 0x00110005u, "Raumum")]
    [InlineData(2, false, 0x00110005u, "Hararne Alariksen")]
    [InlineData(3, false, 0x00110005u, "Shalath Avalul")]
    [InlineData(4, false, 0x00110005u, "Lovilas Grayian")]
    [InlineData(5, false, 0x00110005u, "Aranor Riverthorn")]
    [InlineData(6, false, 0x00110005u, "Mohambar Saoni")]
    [InlineData(7, false, 0x00110005u, "Alexacles Xernes")]
    [InlineData(8, false, 0x00110005u, "Vojidon")]
    [InlineData(0, true, 0x00110005u, "Carolona Masterston")]
    [InlineData(1, true, 0x00110005u, "Raumumti")]
    [InlineData(2, true, 0x00110005u, "Ellina Alariksen")]
    [InlineData(0, false, 0x00000000u, "Theodore Hawkwing")]
    public void Generator_ReproducesTheGamesNames(int race, bool female, uint seed, string expected)
    {
        var root = RequireArenaRoot();
        RequireMeasuredInstall(root);
        using var world = OpenAcdExe(root);

        Assert.Equal(expected, RequireNames(world).Generate(race, female, seed));
    }

    /// <summary>The verifier's store vectors (rules_for_bmt_v107.txt), each the game's composer and expander output.</summary>
    [Theory]
    [InlineData(0, 24, 7, 31, "Theodane's General Accouterments")]
    [InlineData(0, 24, 14, 54, "Peryval Woodston's Gear Store")]
    [InlineData(0, 2, 65, 30, "The city-state Equipment Store")]
    [InlineData(3, 12, 21, 26, "The town Tool Store")]
    [InlineData(3, 20, 73, 38, "Azarseth Rallon's Equipment Store")]
    [InlineData(1, 0, 51, 113, "Lar's Weaponry Store")]
    [InlineData(1, 0, 56, 16, "Stozir's Professional Gear Store")]
    [InlineData(2, 0, 46, 25, "Fenrik's General Merchandise")]
    [InlineData(2, 4, 39, 55, "Torban Ulriksen's Equipment Store")]
    [InlineData(7, 0, 74, 78, "Pilios's Finest Sundries")]
    [InlineData(0, 0, 106, 5, "Alabane Wickwing's Sundries")]
    [InlineData(8, 0, 109, 46, "Triceranus's Quality Merchandise")]
    [InlineData(8, 0, 22, 77, "The city-state Provisions")]
    public void Stores_ReproduceTheGamesNames(int province, int local, int column, int row, string expected)
    {
        Assert.Equal(expected, StoreName(province, local, column, row));
    }

    /// <summary>
    ///     The RE's near misses on those stores (each the name the wrong rule gives): <c>%ef</c> and <c>%n</c> seeds swapped,
    ///     the female branch, <c>%ef</c> not cut, the stale (0, 0) coordinates, race 0 in the Imperial City, the city type
    ///     capitalized. The true rule never gives them.
    /// </summary>
    [Theory]
    [InlineData(0, 24, 7, 31, "Bedyn's General Accouterments")]
    [InlineData(0, 24, 7, 31, "Morgyn's General Accouterments")]
    [InlineData(0, 24, 7, 31, "Theodane Gaerhart's General Accouterments")]
    [InlineData(0, 24, 7, 31, "Theodore's General Accouterments")]
    [InlineData(0, 24, 14, 54, "Rodard Greensmith's Gear Store")]
    [InlineData(0, 2, 65, 30, "The City-state Equipment Store")]
    [InlineData(8, 0, 109, 46, "Bedistair's Quality Merchandise")]
    public void Stores_NeverTakeANearMissName(int province, int local, int column, int row, string nearMiss)
    {
        Assert.NotEqual(nearMiss, StoreName(province, local, column, row));
    }

    /// <summary>
    ///     Every store of the 257 locations against the names the game composed (digest per location), and the control
    ///     that discriminates: the stored templates BMT used to show equal the game's names on exactly the 1,938 stores
    ///     without a token and on none of the 991 with one.
    /// </summary>
    [Fact]
    public void EveryStore_MatchesTheEmulatorVerifiedNames()
    {
        var root = RequireArenaRoot();
        RequireMeasuredInstall(root);
        using var world = OpenAcdExe(root);
        var names = RequireNames(world);
        var vectors = ArenaBuildingNameVectors.Stores();
        Assert.Equal(257, vectors.Count);

        var failures = new List<string>();
        var (stores, tokens, templatesRight) = (0, 0, 0);
        foreach (var v in vectors)
        {
            var city = world.Cities.Generate(v.Province, v.Local);
            var expanded = city.EquipmentNames(names);
            var templates = city.EquipmentTemplates;
            stores += expanded.Count;
            tokens += templates.Count(static t => t.Contains('%', StringComparison.Ordinal));
            for (var i = 0; i < expanded.Count; i++)
            {
                if (string.Equals(templates[i], expanded[i], StringComparison.Ordinal))
                {
                    templatesRight++;
                }
            }

            if (expanded.Count != v.Stores || city.Buildings.Counts.EquipmentStores != v.Stores
                                           || NamesSha256(expanded) != v.NamesSha256)
            {
                failures.Add($"{v.Province}:{v.Local}");
            }
        }

        Assert.True(failures.Count == 0, $"{failures.Count} location(s) differ: {string.Join(", ", failures.Take(20))}");
        Assert.Equal(ArenaBuildingNameVectors.StoreTotals(), (stores, tokens));
        Assert.Equal((2_929, 991), (stores, tokens));
        Assert.Equal(1_938, templatesRight);
    }

    /// <summary>
    ///     The RE's cell vectors and window door vectors on the retail pools (a window door names its chunk's cell), with
    ///     the seed-swapped near miss on (31, 29) and the city's 5/9/10 temple ranges on (32, 29).
    /// </summary>
    [Theory]
    [InlineData(0, 0, 0, 0, "Green Griffin", "Order of the Red Rose")]
    [InlineData(63, 63, 0, 0, "Devil's Huntsman", "Order of the Red Rose")]
    [InlineData(31, 29, 0, 0, "Queen's Dagger", "Brotherhood of Mercy")]
    [InlineData(32, 29, 0, 0, "Haunted Griffin", "Conclave of Mercy")]
    [InlineData(33, 29, 0, 0, "Blue Sword", "Order of the One Prophet")]
    [InlineData(30, 30, 0, 0, "Rusty Griffin", "Order of the Red Rose")]
    [InlineData(17, 40, 0, 0, "Devil's Cup", "Conclave of Charity")]
    [InlineData(31, 31, 10, 10, "Restless Sword", "Brotherhood of Mercy")]
    [InlineData(31, 31, 70, 10, "Crimson Golem", "Conclave of Mercy")]
    [InlineData(31, 31, 10, 70, "Laughing Guard", "Brotherhood of Mercy")]
    [InlineData(31, 31, 100, 100, "Silver Goblin", "Conclave of Mercy")]
    [InlineData(40, 12, 63, 64, "Green Goblin", "Brotherhood of Mercy")]
    public void Wilderness_NamesTheDoorsCell(int windowX, int windowY, int column, int row, string tavern, string temple)
    {
        var root = RequireArenaRoot();
        RequireMeasuredInstall(root);
        using var world = OpenAcdExe(root);
        var pools = world.Tables.NamePools;
        var (cellX, cellY) = ArenaBuildingNames.WildernessCell(windowX, windowY, column, row);

        Assert.Equal(tavern, ArenaBuildingNames.WildernessTavernName(cellX, cellY, pools));
        Assert.Equal(temple, ArenaBuildingNames.WildernessTempleName(cellX, cellY, pools));
        if ((cellX, cellY) == (31, 29))
        {
            Assert.Equal("Red Skull", ArenaBuildingNames.WildernessTavernName(29, 31, pools));
            Assert.Equal("Conclave of Mercy", ArenaBuildingNames.WildernessTempleName(29, 31, pools));
        }

        if ((cellX, cellY) == (32, 29))
        {
            Assert.Equal("Conclave of the One", pools.TemplePrefixes[2] + pools.TempleSuffixes[2][5]);
        }
    }

    /// <summary>Every grid cell's tavern and temple name against the game's own handlers' (digests), and the distinct counts.</summary>
    [Fact]
    public void Wilderness_EveryCellMatchesTheGamesTable()
    {
        var root = RequireArenaRoot();
        RequireMeasuredInstall(root);
        using var world = OpenAcdExe(root);
        var pools = world.Tables.NamePools;
        var taverns = new List<string>(ArenaWildernessGrid.Size * ArenaWildernessGrid.Size);
        var temples = new List<string>(ArenaWildernessGrid.Size * ArenaWildernessGrid.Size);
        for (var y = 0; y < ArenaWildernessGrid.Size; y++)
        {
            for (var x = 0; x < ArenaWildernessGrid.Size; x++)
            {
                taverns.Add(ArenaBuildingNames.WildernessTavernName(x, y, pools));
                temples.Add(ArenaBuildingNames.WildernessTempleName(x, y, pools));
            }
        }

        var expected = ArenaBuildingNameVectors.Wilderness();
        Assert.Equal(expected.Taverns, NamesSha256(taverns));
        Assert.Equal(expected.Temples, NamesSha256(temples));
        Assert.Equal((529, 15), (expected.DistinctTaverns, expected.DistinctTemples));
        Assert.Equal((529, 15),
            (taverns.Distinct(StringComparer.Ordinal).Count(), temples.Distinct(StringComparer.Ordinal).Count()));
    }

    /// <summary>
    ///     The 24 windows of 6 cities the investigator ran through the game's door label: each window's chunks, and exactly
    ///     its tavern and temple doors (58), each named by its chunk's cell with the game's draws and names.
    /// </summary>
    [Fact]
    public void WildernessWindows_NameEveryTavernAndTempleDoorTheGameNamed()
    {
        var root = RequireArenaRoot();
        RequireMeasuredInstall(root);
        using var world = OpenAcdExe(root);
        var windows = ArenaBuildingNameVectors.Windows();
        Assert.Equal(24, windows.Count);

        var names = new List<string>();
        var cities = new Dictionary<(int, int), ArenaGeneratedCity>();
        foreach (var window in windows)
        {
            if (!cities.TryGetValue((window.Province, window.Local), out var city))
            {
                city = world.Cities.Generate(window.Province, window.Local);
                cities[(window.Province, window.Local)] = city;
            }

            Assert.Equal(window.Chunks, ArenaWildernessWindow.Chunks(city.WildernessGrid!, window.X, window.Y));
            var planes = world.Cities.WildernessWindow(city, window.X, window.Y);
            var inf = world.Library.ResolveInf(city.WildernessInfName);
            Assert.NotNull(inf);
            var doors = ArenaWildernessBuildingDoors.Find(planes.Map1, ArenaInfMenuTables.FromInf(inf).Menu, window.X,
                window.Y, world.Tables.NamePools);

            Assert.Equal(
                window.Doors.Select(static d => (d.Column, d.Row, d.Kind, d.CellX, d.CellY, d.First, d.Second)),
                doors.Select(static d => (d.Column, d.Row, d.Kind == ArenaWildernessBuildingKind.Tavern ? "tavern" : "temple",
                    d.CellX, d.CellY, d.First, d.Second)));
            names.AddRange(doors.Select(static d => d.Name));
        }

        Assert.Equal(58, names.Count);
        Assert.Equal(ArenaBuildingNameVectors.DoorNamesSha256(), NamesSha256(names));
    }

    /// <summary>
    ///     The Imperial City's two palace gates (MAP1 0xA535 at (60, 127), MENU 12, and 0xA534 at (61, 127), MENU 11) request
    ///     IMPPAL.MIF, the loose 4-level named dungeon (level 0 "caslev1", IMPPAL1.INF), and no door names a palace%d.mif,
    ///     although the record word 0x5A00 % 3 = 0 is what made BMT label them PALACE1.MIF. The control cities keep their
    ///     ordinary palaces (Camlorn palace3, Sentinel palace2, Rosefield vilpal2), and so does North Point, whose location
    ///     id byte is the Imperial City's (0).
    /// </summary>
    [Fact]
    public void ImperialCity_PalaceGatesRequestImpPalAndNoOtherCityDoes()
    {
        var root = RequireArenaRoot();
        RequireMeasuredInstall(root);
        using var world = OpenAcdExe(root);

        var imperial = world.Cities.Generate(ArenaCityTemplate.ImperialProvince, 0);
        var gates = imperial.Doors.Where(static d => d.Action == ArenaDoorAction.EnterImperialPalace).ToList();
        Assert.Equal(ImperialGates, gates.Select(static d => (d.Column, d.Row, d.MenuIndex)));
        Assert.All(gates, static gate => Assert.Equal("imppal.mif", gate.InteriorName));
        Assert.DoesNotContain(imperial.Doors,
            static d => d.InteriorName?.StartsWith("palace", StringComparison.OrdinalIgnoreCase) == true);
        Assert.Equal((ushort)0x5A00, imperial.Record.PalaceWord);
        Assert.Equal(0, ArenaCityDoors.PalaceIndex(imperial.Record.PalaceWord));

        var bytes = world.Library.ReadFile("IMPPAL.MIF", out var fromArchive);
        Assert.NotNull(bytes);
        Assert.False(fromArchive);
        Assert.Equal(8_639, bytes.Length);
        var palace = ArenaMifFile.Parse(bytes, "IMPPAL.MIF");
        Assert.Equal(4, palace.Levels.Count);
        Assert.Equal("caslev1", palace.Levels[0].LevelName);
        Assert.Equal("imppal1.inf", palace.Levels[0].InfoFile, ignoreCase: true);

        foreach (var (province, local, interior) in ControlPalaces)
        {
            var city = world.Cities.Generate(province, local);
            var palaces = city.Doors.Where(static d => d.MenuType == ArenaCityDoors.PalaceMenuType).ToList();
            Assert.NotEmpty(palaces);
            Assert.All(palaces, d => Assert.Equal(interior, d.InteriorName));
        }

        var northPoint = world.Cities.Generate(0, 0);
        Assert.Equal(0, northPoint.Template.LocationIdByte);
        Assert.DoesNotContain(northPoint.Doors, static d => d.Action == ArenaDoorAction.EnterImperialPalace);
    }

    /// <summary>
    ///     The v1.04 record builder has no first-temple override (verifier, REPORT section 6): built from the floppy A.EXE's
    ///     tables, Camlorn's first temple keeps its drawn (1, 8) "Brotherhood of Gideon" where v1.07 forces (1, 7)
    ///     "Brotherhood of Seth", and Stormhold's keeps (1, 5) "Brotherhood of Temperance" where v1.07 forces (2, 8)
    ///     "Conclave of Baal"; every other temple is the same in both. (The verifier computed the v1.04 pairs from v1.07's
    ///     maps, assuming v1.04 builds the same map; BMT does, its v1.04 tables equal v1.07's by content.)
    /// </summary>
    [Fact]
    public void TempleOverride_IsAbsentFromTheV104Build()
    {
        var root = RequireArenaRoot();
        RequireMeasuredInstall(root);
        var disks = RealAssetPaths.Classics.ArenaFloppyDisks();
        Assert.SkipWhen(disks is null, RealAssetPaths.SkipMessage("the Arena v1.04 floppy disks"));
        var path = Directory.EnumerateFiles(disks, ArenaWorldGenerator.ExecutableName, SearchOption.AllDirectories)
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage("the v1.04 A.EXE"));
        var floppyExe = ArenaExeUnpacker.UnpackExecutable(File.ReadAllBytes(path), ArenaWorldGenerator.ExecutableName);
        var v104 = ArenaGenerationTables.Read(floppyExe);
        Assert.Same(ArenaGenerationBuild.AExeV104, v104.Build);
        using var world = OpenAcdExe(root);
        var terrain = world.Library.ReadFile(ArenaWorldGenerator.TerrainName, out _);
        Assert.NotNull(terrain);
        var library = world.Library;
        var floppy = new ArenaCityGenerator(v104, world.Cities.CityData, terrain, name => library.ReadFile(name, out _),
            library.ResolveInf);

        foreach (var (province, local, forced, forcedName, drawn, drawnName) in TempleOverrides)
        {
            var v107City = world.Cities.Generate(province, local);
            var v104City = floppy.Generate(province, local);

            Assert.Equal(forced, v107City.Buildings.Temples[0]);
            Assert.Equal(drawn, v104City.Buildings.Temples[0]);
            Assert.Equal(forcedName, v107City.TempleNames[0]);
            Assert.Equal(drawnName, v104City.TempleNames[0]);
            Assert.Equal(v107City.Buildings.Temples.Skip(1), v104City.Buildings.Temples.Skip(1));
        }
    }

    /// <summary>
    ///     The world map's labels: Thorkan Park's store at (7, 31) shows its expanded name (and only its template without
    ///     the name generator, as before), and the Imperial City's gates show IMPPAL.MIF and the stage, never PALACE1.MIF.
    /// </summary>
    [Fact]
    public void WorldLabels_ShowExpandedStoresAndTheImperialGate()
    {
        var root = RequireArenaRoot();
        RequireMeasuredInstall(root);
        using var world = OpenAcdExe(root);
        var names = RequireNames(world);

        var thorkan = world.Cities.Generate(0, 24);
        var labels = ArenaWorldDoorLabels.City(thorkan, thorkan.Planes.Width, thorkan.Planes.Depth, names);
        var unexpanded = ArenaWorldDoorLabels.City(thorkan, thorkan.Planes.Width, thorkan.Planes.Depth, null);
        Assert.StartsWith("Equipment store 'Theodane's General Accouterments' (",
            labels.Single(static d => (d.Column, d.Row) == (7, 31)).Label, StringComparison.Ordinal);
        Assert.StartsWith("Equipment store '%ef's General Accouterments' (",
            unexpanded.Single(static d => (d.Column, d.Row) == (7, 31)).Label, StringComparison.Ordinal);

        var imperial = world.Cities.Generate(ArenaCityTemplate.ImperialProvince, 0);
        var gates = ArenaWorldDoorLabels.City(imperial, imperial.Planes.Width, imperial.Planes.Depth, names)
            .Where(static d => d.Action == ArenaDoorAction.EnterImperialPalace).Select(static d => d.Label).ToList();
        Assert.Equal(2, gates.Count);
        Assert.All(gates, static label => Assert.Equal("Imperial Palace gate (IMPPAL.MIF, main-quest stage 8 only)", label));
    }

    private static string StoreName(int province, int local, int column, int row)
    {
        var root = RequireArenaRoot();
        RequireMeasuredInstall(root);
        using var world = OpenAcdExe(root);
        var city = world.Cities.Generate(province, local);
        var index = city.Buildings.EquipmentStores.ToList().FindIndex(r => (r.Column, r.Row) == (column, row));
        Assert.True(index >= 0, $"No equipment store at ({column}, {row}) in {city.Name}.");
        return city.EquipmentNames(RequireNames(world))[index];
    }
}
