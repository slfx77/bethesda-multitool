using BethesdaMultitool.Core.Formats.Bsa.Index;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Arena.Generation;
using BethesdaMultitool.Core.Rendering.Level2D;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena.Generation;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the city and wilderness generator on the retail
///     install, against oracles outside it:
///     <list type="bullet">
///         <item>
///             the checked-in vectors (<see cref="ArenaGenerationVectors" />): every stage of all 257
///             locations, each verified there against ACD.EXE v1.07 run in emulation;
///         </item>
///         <item>the four WILD00n.RMD files the real game wrote for Thorkan Park under DOSBox;</item>
///         <item>the sixteen numeric main-quest .MIF files the game ships;</item>
///         <item>the save game made inside Thorkan Park's mages guild;</item>
///         <item>A.EXE v1.06 (and the v1.04 floppy A.EXE), whose tables must produce the same records.</item>
///     </list>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ArenaCityGeneratorRetailTests
{
    private const string ThorkanPark = "Thorkan Park";

    private static string RequireArenaRoot()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Arena();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Elder Scrolls: Arena"));
        return root;
    }

    /// <summary>Skips unless GLOBAL.BSA and CITYDATA.00 are the files the vectors were measured on.</summary>
    private static void RequireMeasuredInstall(string root)
    {
        foreach (var name in new[] { "GLOBAL.BSA", "CITYDATA.00" })
        {
            var path = RequireFile(root, name);
            Assert.SkipWhen(Sha256(File.ReadAllBytes(path)) != ArenaGenerationVectors.InputSha256(name),
                $"{name} is not the file the generation vectors were measured on.");
        }
    }

    private static ArenaWorldGenerator OpenAcdExe(string root)
    {
        var path = Path.Combine(root, ArenaWorldGenerator.CdExecutableName);
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage(ArenaWorldGenerator.CdExecutableName));
        return ArenaWorldGenerator.Open(ArchiveReader.Opener, root, path);
    }

    private static string Sha256(byte[] bytes)
    {
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    private static string PlaneSha256(ushort[] plane)
    {
        return Sha256(ArenaMemoryPlanes.ToBytes(plane));
    }

    private static bool SameRecords(IReadOnlyList<ArenaBuildingRecord> actual, int[][] expected)
    {
        return actual.Count == expected.Length
               && actual.Select((r, i) => r.Column == expected[i][0] && r.Row == expected[i][1]
                                          && r.First == expected[i][2] && r.Second == expected[i][3]).All(ok => ok);
    }

    /// <summary>
    ///     Without the generator every stage fails; with any one rule wrong (seed, template, threshold
    ///     comparison, draw order, floor addend, post pass, header-shifted climate, building redraw,
    ///     encoder) the stage named in the message fails for the locations it touches.
    /// </summary>
    [Fact]
    public void EveryLocation_MatchesTheEmulatorVerifiedVectorsAtEveryStage()
    {
        var root = RequireArenaRoot();
        RequireMeasuredInstall(root);
        using var world = OpenAcdExe(root);
        var vectors = ArenaGenerationVectors.Locations();
        Assert.Equal(257, vectors.Count);

        var failures = new List<string>();
        foreach (var v in vectors)
        {
            var city = world.Cities.Generate(v.Province, v.Local);
            var template = city.Template;
            var record = city.Record;

            Check("record", Sha256(record.ToArray()) == v.RecordSha256);
            Check("global position", v.GlobalX is null || (record.GlobalX, record.GlobalY) == (v.GlobalX, v.GlobalY));
            Check("climate", record.Climate == v.Climate);
            Check("city .INF", city.CityInfName == world.Tables.CityInfNames[v.CityInfIndex]);
            Check("seed", record.CitySeed.ToString("X8", CultureInfo.InvariantCulture) == v.Seed);
            Check("template", (int)template.Type == v.TemplateKind && template.Imperial == v.Imperial
                              && (v.Imperial || (template.Coastal == v.Coastal && template.TemplateIndex == v.TemplateIndex
                                                 && template.StartColumn == v.StartColumn && template.StartRow == v.StartRow)));
            Check("plan", v.Plan is null
                ? city.Plan is null
                : city.Plan is not null && city.Plan.Cells.Select(c => (int)c).SequenceEqual(v.Plan));
            var blockNames = string.Join(",", city.Plan?.Blocks.Select(b => b?.Name ?? string.Empty) ?? []);
            Check("block names", Sha256(Encoding.ASCII.GetBytes(blockNames)) == v.BlockNamesSha256);
            Check("draws", city.RandomCalls == v.RandomCalls);
            Check("FLOR", PlaneSha256(city.Planes.Floor) == v.FloorSha256);
            Check("MAP1", PlaneSha256(city.Planes.Map1) == v.Map1Sha256);
            Check("MAP2", PlaneSha256(city.Planes.Map2) == v.Map2Sha256);
            var counts = city.Buildings.Counts;
            Check("building counts", (counts.Taverns, counts.EquipmentStores, counts.Temples) == v.BuildingCounts);
            if (v.Imperial)
            {
                continue;
            }

            Check("wilderness seed", Sha256(record.ToArray()[..4]) == v.WildernessSeedSha256);
            Check("city quarters", city.QuarterFiles.Select(Sha256).SequenceEqual(v.QuarterSha256!));
            Check("wilderness grid", Sha256(city.WildernessGrid!) == v.WildernessGridSha256);
            Check("taverns", SameRecords(city.Buildings.Taverns, v.Taverns!));
            Check("temples", SameRecords(city.Buildings.Temples, v.Temples!));
            Check("equipment stores", SameRecords(city.Buildings.EquipmentStores, v.Equipment!));
            var names = string.Join("\n", city.TavernNames.Concat(city.TempleNames).Concat(city.EquipmentTemplates));
            Check("building names", Sha256(Encoding.Latin1.GetBytes(names)) == v.BuildingNamesSha256);
            Check("mages guild", city.Buildings.MagesGuildCell == v.MagesGuildCell);
            Check("palace", city.Buildings.PalaceCell == v.PalaceCell);

            void Check(string stage, bool ok)
            {
                if (!ok)
                {
                    failures.Add($"{v.Province}:{v.Local} {stage}");
                }
            }
        }

        Assert.True(failures.Count == 0, $"{failures.Count} stage mismatch(es): {string.Join("; ", failures.Take(40))}");
    }

    /// <summary>
    ///     The loose WILD001..WILD004.RMD in the data directory were written by the real game on
    ///     leaving Thorkan Park (DOSBox, 2026-09-09). A wrong quarter rule or encoder fails here.
    /// </summary>
    [Fact]
    public void ThorkanPark_QuartersAreByteIdenticalToTheFilesTheGameWrote()
    {
        var root = RequireArenaRoot();
        RequireMeasuredInstall(root);
        using var world = OpenAcdExe(root);
        var location = world.FindLocation(ThorkanPark);
        Assert.NotNull(location);
        Assert.Equal((0, 24), (location.Province, location.Local));
        var vector = ArenaGenerationVectors.Locations().Single(v => v.Province == 0 && v.Local == 24);

        var city = world.GenerateCity(location);

        for (var i = 1; i <= ArenaGenerationTables.QuarterCount; i++)
        {
            var path = Path.Combine(root, world.Tables.WildernessChunkName(i).ToUpperInvariant());
            Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage(Path.GetFileName(path)));
            var written = File.ReadAllBytes(path);
            Assert.SkipWhen(Sha256(written) != vector.QuarterSha256![i - 1],
                $"{Path.GetFileName(path)} is no longer the Thorkan Park quarter (the game rewrites it on leaving any city).");
            Assert.Equal(written, city.QuarterFiles[i - 1]);
        }
    }

    /// <summary>
    ///     The two dungeon slots of each province name the sixteen numeric .MIF files the game ships,
    ///     and nothing else does: a seed with the province carried into the high bytes, or without
    ///     the province, names 0 or 5 of them.
    /// </summary>
    [Fact]
    public void MainQuestDungeons_NameTheSixteenNumericMifFiles()
    {
        var root = RequireArenaRoot();
        using var world = OpenAcdExe(root);

        var generated = new List<string>();
        for (var province = 0; province < 8; province++)
        {
            for (var local = ArenaDungeonSeed.FirstDungeonLocal; local <= ArenaDungeonSeed.FirstDungeonLocal + 1; local++)
            {
                var slot = world.Cities.CityData.Provinces[province].Locations[local];
                generated.Add(world.DungeonMifName(new ArenaWorldLocation(province, local, slot.Name, slot.Kind)).ToUpperInvariant());
            }
        }

        var shipped = Directory.EnumerateFiles(root, "*.MIF")
            .Select(p => Path.GetFileName(p).ToUpperInvariant())
            .Where(n => n.Length == 12 && n[..8].All(char.IsAsciiDigit))
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(16, shipped.Length);
        Assert.Equal(shipped, generated.Order(StringComparer.Ordinal).ToArray());
    }

    /// <summary>
    ///     Every sampled door (200, five locations) leads to the interior the emulated door dispatch
    ///     named; Thorkan Park's mages guild leads to the interior the retail saves were made in.
    /// </summary>
    [Fact]
    public void SampledDoors_LeadToTheInteriorsTheEmulatedGameNamed()
    {
        var root = RequireArenaRoot();
        RequireMeasuredInstall(root);
        using var world = OpenAcdExe(root);
        var checkedDoors = 0;
        foreach (var (province, local, doors) in ArenaGenerationVectors.Doors())
        {
            var city = world.Cities.Generate(province, local);
            var byCell = city.Doors.ToDictionary(d => (d.Column, d.Row));
            foreach (var expected in doors)
            {
                var door = byCell[(expected.Column, expected.Row)];
                var name = ArenaGenerationTables.FormatNumber(
                    world.Tables.InteriorNameFormat.Replace("%s", world.Tables.InteriorPrefixes[expected.PrefixIndex], StringComparison.Ordinal),
                    expected.Number);
                Assert.Equal(expected.Menu, door.MenuIndex);
                Assert.Equal(name, door.InteriorName);
                checkedDoors++;
            }
        }

        Assert.Equal(200, checkedDoors);

        var save = Path.Combine(root, "SAVEGAME.02");
        Assert.SkipWhen(!File.Exists(save), RealAssetPaths.SkipMessage("SAVEGAME.02"));
        var savedIn = ArenaSaveGame.Parse(File.ReadAllBytes(save), "SAVEGAME.02").MifName;
        var thorkan = world.GenerateCity(world.FindLocation(ThorkanPark)!);
        Assert.Contains(thorkan.Doors, d => d.MenuIndex == 2 && string.Equals(d.InteriorName, savedIn, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Eight 2x2 windows: their chunk numbers and planes, emulator-verified in the vectors.</summary>
    [Fact]
    public void WildernessWindows_MatchTheEmulatedPlanes()
    {
        var root = RequireArenaRoot();
        RequireMeasuredInstall(root);
        using var world = OpenAcdExe(root);
        var windows = ArenaGenerationVectors.Windows();
        Assert.Equal(8, windows.Count);

        foreach (var window in windows)
        {
            var city = world.Cities.Generate(window.Province, window.Local);
            Assert.Equal(window.Chunks, ArenaWildernessWindow.Chunks(city.WildernessGrid!, window.X, window.Y));

            var planes = world.Cities.WildernessWindow(city, window.X, window.Y);
            Assert.Equal(window.FloorSha256, PlaneSha256(planes.Floor));
            Assert.Equal(window.Map1Sha256, PlaneSha256(planes.Map1));
            Assert.Equal(window.Map2Sha256, PlaneSha256(planes.Map2));
        }
    }

    /// <summary>
    ///     A v1.06 or v1.04 executable whose tables were read at the wrong offsets, or a reader that
    ///     compiled one build's values in, would build different records; all 257 must be identical
    ///     to v1.07's and to the emulated v1.07 records.
    /// </summary>
    [Fact]
    public void AExeV106_BuildsTheSameLocationRecordsAsAcdExeV107()
    {
        var root = RequireArenaRoot();
        var packed = File.ReadAllBytes(RequireFile(root, ArenaWorldGenerator.ExecutableName));
        Assert.SkipWhen(packed.Length != 174_021, "A.EXE is not the 174,021-byte v1.06 build.");
        var v106 = ArenaGenerationTables.Read(ArenaExeUnpacker.UnpackExecutable(packed, ArenaWorldGenerator.ExecutableName));
        Assert.Same(ArenaGenerationBuild.AExeV106, v106.Build);

        AssertSameRecords(root, v106);
    }

    /// <summary>The same comparison for the v1.04 floppy A.EXE.</summary>
    [Fact]
    public void AExeV104Floppy_BuildsTheSameLocationRecordsAsAcdExeV107()
    {
        var root = RequireArenaRoot();
        var disks = RealAssetPaths.Classics.ArenaFloppyDisks();
        Assert.SkipWhen(disks is null, RealAssetPaths.SkipMessage("the Arena v1.04 floppy disks"));
        var path = Directory.EnumerateFiles(disks, ArenaWorldGenerator.ExecutableName, SearchOption.AllDirectories)
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage("the v1.04 A.EXE"));
        var v104 = ArenaGenerationTables.Read(ArenaExeUnpacker.UnpackExecutable(File.ReadAllBytes(path), ArenaWorldGenerator.ExecutableName));
        Assert.Same(ArenaGenerationBuild.AExeV104, v104.Build);

        AssertSameRecords(root, v104);
    }

    /// <summary>
    ///     A generated city and a wilderness window reach the existing consumers exactly as a parsed
    ///     level does: the scene assembler builds walls and floors from them and the 2D source draws
    ///     their three layers.
    /// </summary>
    [Fact]
    public void GeneratedLevels_FeedTheSceneAssemblerAndThe2DSource()
    {
        var root = RequireArenaRoot();
        using var world = OpenAcdExe(root);
        var city = world.GenerateCity(world.FindLocation(ThorkanPark)!);

        var level = city.ToLevel();
        Assert.Equal(ArenaMapKind.City, level.Kind);
        Assert.Equal(city.Planes.Width * city.Planes.Depth, level.Planes.Map1.Length);
        var textures = level.ResolveTextures(world.Library);
        Assert.NotNull(textures);
        var assembly = ArenaSceneAssembler.Assemble(level.Planes, textures, level.Kind, level.Name);
        Assert.Single(assembly.Instances);
        Assert.True(assembly.Census.Walls > 0);
        Assert.True(assembly.Census.FloorQuads > 0);

        var source = ArenaMapLevel2DSource.ForPlanes(level.Planes, level.Name);
        Assert.Equal(3, source.Layers.Count);
        Assert.Equal(level.Planes.Width, source.Render(Level2DLayer.Walls)?.Width);

        var wilderness = world.WildernessLevel(city);
        Assert.Equal(ArenaMapKind.Wilderness, wilderness.Kind);
        var wildTextures = wilderness.ResolveTextures(world.Library);
        Assert.NotNull(wildTextures);
        Assert.Single(ArenaSceneAssembler.Assemble(wilderness.Planes, wildTextures, wilderness.Kind, wilderness.Name).Instances);
    }

    private static void AssertSameRecords(string root, ArenaGenerationTables other)
    {
        RequireMeasuredInstall(root);
        using var world = OpenAcdExe(root);
        var terrain = world.Library.ReadFile(ArenaWorldGenerator.TerrainName, out _);
        Assert.NotNull(terrain);
        var vectors = ArenaGenerationVectors.Locations();
        var differing = new List<string>();
        foreach (var v in vectors)
        {
            var reference = world.Cities.Record(v.Province, v.Local).ToArray();
            var built = ArenaLocationRecord.Build(other, world.Cities.CityData, terrain, v.Province, v.Local).ToArray();
            if (!reference.SequenceEqual(built) || Sha256(built) != v.RecordSha256)
            {
                differing.Add($"{v.Province}:{v.Local}");
            }
        }

        Assert.Equal(257, vectors.Count);
        Assert.True(differing.Count == 0, $"{differing.Count} record(s) differ: {string.Join(", ", differing.Take(20))}");
    }

    private static string RequireFile(string root, string name)
    {
        var path = Path.Combine(root, name);
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage(name));
        return path;
    }
}
