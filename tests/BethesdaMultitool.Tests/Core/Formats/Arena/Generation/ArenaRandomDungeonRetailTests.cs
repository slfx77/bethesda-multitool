using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Arena.Generation;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena.Generation;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the random dungeon generator on the retail install, against the RE pair's
///     vectors (<see cref="ArenaRandomDungeonVectors" />), whose every dungeon the game's own code reproduced in emulation:
///     <list type="bullet">
///         <item>the verifier's 16 (named, the same as quest targets, four real wilderness doors, one of them an edge door);</item>
///         <item>all 112 named dungeons, the 3 quest-forced ones and the 17 wilderness ones of the investigator;</item>
///         <item>the control: the RANDOM1.MIF in GLOBAL.BSA, a different revision, reproduces only 8 of the 112;</item>
///         <item>RD1.INF names what the generator writes (ITEM[7] the chest, the stair words its stair textures);</item>
///         <item>the door finder against the verifier's census of every city's wilderness (56,241 doors, 1,366 on an edge).</item>
///     </list>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ArenaRandomDungeonRetailTests
{
    private static string RequireArenaRoot()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Arena();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Elder Scrolls: Arena"));
        return root;
    }

    /// <summary>Skips unless the loose RANDOM1.MIF, GLOBAL.BSA and CITYDATA.00 are the files the vectors were measured on.</summary>
    private static void RequireMeasuredInstall(string root)
    {
        foreach (var name in new[] { ArenaRandomDungeonChunks.FileName, "GLOBAL.BSA", "CITYDATA.00" })
        {
            var path = Path.Combine(root, name);
            Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage(name));
            Assert.SkipWhen(Sha256(File.ReadAllBytes(path)) != ArenaRandomDungeonVectors.InputSha256(name),
                $"{name} is not the file the random dungeon vectors were measured on.");
        }
    }

    /// <summary>RANDOM1.MIF as the game opens it, which on the measured install is the loose file.</summary>
    private static ArenaRandomDungeonChunks LooseChunks(string root)
    {
        using var library = ArenaLevelLibrary.Open(ArchiveReader.Opener, root);
        var chunks = ArenaRandomDungeonChunks.TryRead(library, out var reason);
        Assert.True(chunks is not null, reason);
        Assert.Equal(ArenaDataFileResidency.Loose, chunks.Residency);
        return chunks;
    }

    private static ArenaCityDataFile CityData(string root)
    {
        return ArenaCityDataFile.Parse(File.ReadAllBytes(Path.Combine(root, "CITYDATA.00")), "CITYDATA.00");
    }

    private static ArenaRandomDungeonQuestTarget QuestTarget(string root)
    {
        using var library = ArenaLevelLibrary.Open(ArchiveReader.Opener, root);
        var inf = library.ResolveInf(ArenaRandomDungeonGenerator.InfName);
        Assert.True(inf is not null, "The install has no RD1.INF.");
        return ArenaRandomDungeonQuestTarget.FromInf(ArenaInfMenuTables.FromInf(inf));
    }

    private static ArenaWorldGenerator OpenGenerator(string root)
    {
        try
        {
            return ArenaWorldGenerator.Open(ArchiveReader.Opener, root);
        }
        catch (Exception error) when (error is NotSupportedException or FileNotFoundException)
        {
            Assert.Skip("The Arena city generator is unavailable: " + error.Message);
            throw;
        }
    }

    private static string Sha256(byte[] bytes)
    {
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    private static string Hex(uint value)
    {
        return value.ToString("X8", CultureInfo.InvariantCulture);
    }

    /// <summary>
    ///     The seed a vector's inputs give, checked on the way: a named or quest dungeon's from its CITYDATA position (which
    ///     must be the vector's), a wilderness one's from the city record's +0x34 dword (the vector's, when it records one)
    ///     and the window (the door rule's, when it names a door).
    /// </summary>
    private static uint SeedOf(ArenaRandomDungeonVector vector, ArenaCityDataFile cityData, ArenaWorldGenerator? world,
        List<string> failures)
    {
        if (vector.Kind != "wild")
        {
            var slot = cityData.Provinces[vector.Province].Locations[vector.Local];
            if (vector.Position != (slot.X, slot.Y))
            {
                failures.Add($"{vector.Id}: CITYDATA position ({slot.X}, {slot.Y})");
            }

            return ArenaDungeonSeed.Seed(slot.X, slot.Y, vector.Province);
        }

        Assert.NotNull(world);
        var cityWord = ArenaWildernessDungeonSeed.CityWord(world.Cities.Record(vector.Province, vector.Local));
        if (vector.CityWord is { } expected && Hex(cityWord) != expected)
        {
            failures.Add($"{vector.Id}: city word {Hex(cityWord)}");
        }

        var window = vector.Window!;
        if (vector.DoorChunk is { } chunk && vector.DoorLocal is { } local)
        {
            var door = new ArenaWildernessDungeonDoor(chunk[0], chunk[1], local[0], local[1], 0);
            if ((door.WindowX, door.WindowY) != (window[0], window[1]))
            {
                failures.Add($"{vector.Id}: door window ({door.WindowX}, {door.WindowY})");
            }
        }

        return ArenaWildernessDungeonSeed.Seed(cityWord, window[0], window[1]);
    }

    /// <summary>
    ///     Every mismatch between a generated dungeon and a vector: layout, start, and per level the picks, the live MAP1 and
    ///     FLOR hashes, TARG, TRIG and the stairs. A quest vector has no chest (the chest routine runs outside the generator),
    ///     so on the quest's last level the chest must sit on the vector's last TARG, that TARG must be gone, and MAP1 with
    ///     the chest's replaced word put back must hash to the vector's.
    /// </summary>
    private static void Compare(ArenaRandomDungeon dungeon, ArenaRandomDungeonVector vector, List<string> failures)
    {
        var layout = dungeon.Layout;
        void Check(string what, bool ok)
        {
            if (!ok)
            {
                failures.Add(vector.Id + ": " + what);
            }
        }

        Check("seed", Hex(layout.Seed) == vector.Seed);
        Check("levels", layout.LevelCount == vector.Levels);
        Check("size", (layout.Width, layout.Depth) == (vector.Width, vector.Depth));
        Check("base seed", Hex(layout.BaseSeed) == vector.BaseSeed);
        Check("stairs", layout.Stairs.Select(static b => (int)b).SequenceEqual(vector.Stairs));
        Check("start", (dungeon.Start.X, dungeon.Start.Y) == (vector.Start[0], vector.Start[1]));
        for (var index = 0; index < Math.Min(dungeon.Levels.Count, vector.PerLevel.Count); index++)
        {
            var level = dungeon.Levels[index];
            var expected = vector.PerLevel[index];
            var at = "level " + index.ToString(CultureInfo.InvariantCulture) + " ";
            Check(at + "tileset", level.Picks.Tileset == expected.TilesetRow * 8);
            Check(at + "chunks", level.Picks.Chunks.SequenceEqual(expected.Chunks));
            var map1 = level.Planes.Map1.ToArray();
            var targets = level.Targets.Select(static t => ((t.Y << 8) | t.X).ToString("X4", CultureInfo.InvariantCulture))
                .ToList();
            if (level.QuestChest is { } chest)
            {
                Check(at + "quest chest on the last TARG", targets.Count + 1 == expected.Targets.Length &&
                                                           expected.Targets[^1] == ((chest.Row << 8) | chest.Column)
                                                               .ToString("X4", CultureInfo.InvariantCulture));
                map1[chest.Column + chest.Row * level.Planes.Width] = chest.ReplacedWord;
                targets.Add(expected.Targets[^1]);
            }

            Check(at + "MAP1", Sha256(ArenaMemoryPlanes.ToBytes(map1)) == expected.Map1Sha256);
            Check(at + "FLOR", Sha256(ArenaMemoryPlanes.ToBytes(level.Planes.Floor)) == expected.FloorSha256);
            Check(at + "TARG", targets.SequenceEqual(expected.Targets));
            Check(at + "TRIG", level.Triggers.Select(static t => new[] { t.X, t.Y, (byte)t.TextIndex, (byte)t.SoundIndex })
                .SelectMany(static t => t).SequenceEqual(expected.Triggers.SelectMany(static t => t)));
            if (expected.UpStair is { } up)
            {
                Check(at + "up stair", level.UpStair == (up[0], up[1]));
                Check(at + "down stair", expected.DownStair is { } down
                    ? level.DownStair == (down[0], down[1])
                    : level.DownStair is null);
            }
        }
    }

    /// <summary>
    ///     The verifier's 16 vectors, every field: six named dungeons (province 5 local 43 among them, the no-carry seed),
    ///     the same six as main-quest targets (four levels, and the chest on the last TARG of the last level), and four real
    ///     wilderness doors (a province-0 city whose city word is 0, and an edge door entered with window (-1, 48)).
    /// </summary>
    [Fact]
    public void VerifierVectors_AreReproducedExactly()
    {
        var root = RequireArenaRoot();
        RequireMeasuredInstall(root);
        var chunks = LooseChunks(root);
        var cityData = CityData(root);
        var quest = QuestTarget(root);
        using var world = OpenGenerator(root);
        var vectors = ArenaRandomDungeonVectors.Verifier();
        Assert.Equal(16, vectors.Count);

        var failures = new List<string>();
        foreach (var vector in vectors)
        {
            var seed = SeedOf(vector, cityData, world, failures);
            var kind = vector.Kind == "wild" ? ArenaRandomDungeonKind.Wilderness : ArenaRandomDungeonKind.Named;
            var dungeon = ArenaRandomDungeonGenerator.Generate(seed, kind, chunks, vector.Kind == "quest" ? quest : null);
            Compare(dungeon, vector, failures);
            if (vector.Kind == "quest")
            {
                Assert.NotNull(dungeon.Levels[^1].QuestChest);
            }
        }

        Assert.True(failures.Count == 0, $"{failures.Count} mismatch(es): {string.Join("; ", failures.Take(40))}");
    }

    /// <summary>
    ///     All 112 named dungeons (CITYDATA locals 34 to 47 of provinces 0 to 7), seeded from the install's CITYDATA, match
    ///     the investigator's vectors level by level; so do its three quest-forced dungeons (compared without the chest, the
    ///     vectors' form) and its seventeen wilderness ones (eight synthetic windows and nine real doors of three cities).
    /// </summary>
    [Fact]
    public void InvestigatorVectors_EveryNamedQuestAndWildernessDungeon()
    {
        var root = RequireArenaRoot();
        RequireMeasuredInstall(root);
        var chunks = LooseChunks(root);
        var cityData = CityData(root);
        using var world = OpenGenerator(root);
        var vectors = ArenaRandomDungeonVectors.Investigator();
        Assert.Equal(112, vectors.Count(static v => v.Kind == "named"));
        Assert.Equal(3, vectors.Count(static v => v.Kind == "quest"));
        Assert.Equal(17, vectors.Count(static v => v.Kind == "wild"));
        Assert.Equal(112, vectors.Where(static v => v.Kind == "named").Select(static v => (v.Province, v.Local)).Distinct()
            .Count(static slot => slot.Province is >= 0 and <= 7 && slot.Local is >= 34 and <= 47));

        var failures = new List<string>();
        foreach (var vector in vectors)
        {
            var seed = SeedOf(vector, cityData, world, failures);
            var kind = vector.Kind == "wild" ? ArenaRandomDungeonKind.Wilderness : ArenaRandomDungeonKind.Named;
            var layout = ArenaRandomDungeonGenerator.Layout(seed, kind, vector.Kind == "quest");
            var levels = Enumerable.Range(0, layout.LevelCount).Select(level =>
                ArenaRandomDungeonGenerator.BuildLevel(layout, level, ArenaRandomDungeonGenerator.Picks(layout, level),
                    chunks, null)).ToList();
            Compare(new ArenaRandomDungeon(layout, levels, false, chunks), vector, failures);
        }

        Assert.True(failures.Count == 0, $"{failures.Count} mismatch(es): {string.Join("; ", failures.Take(40))}");
    }

    /// <summary>
    ///     The control that the loose file is the one the game reads while it exists: forced onto the RANDOM1.MIF in
    ///     GLOBAL.BSA (a different revision, 25 of its 32 levels differ, which the game reads only when no loose file opens)
    ///     the generator reproduces exactly 8 of the 112 named dungeons, from the loose file all 112. The picks do not depend
    ///     on the file, so a dungeon matches with the archived copy only when every chunk it uses is one of the 7 unchanged.
    /// </summary>
    [Fact]
    public void ArchivedRandom1_ReproducesOnlyEightNamedDungeons()
    {
        var root = RequireArenaRoot();
        RequireMeasuredInstall(root);
        var cityData = CityData(root);
        using var archive = ArchiveReader.Open(Path.Combine(root, "GLOBAL.BSA"));
        var entry = archive.ListFiles().FirstOrDefault(static e =>
            string.Equals(e.Name, ArenaRandomDungeonChunks.FileName, StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(entry);
        var bytes = archive.ReadFile(entry.FullPath);
        Assert.NotNull(bytes);
        Assert.Equal(ArenaRandomDungeonVectors.InputSha256("RANDOM1.MIF (GLOBAL.BSA)"), Sha256(bytes));
        var archived = ArenaRandomDungeonChunks.Parse(bytes, ArenaRandomDungeonChunks.FileName, fromArchive: true);
        var loose = LooseChunks(root);
        var named = ArenaRandomDungeonVectors.Investigator().Where(static v => v.Kind == "named").ToList();

        int Matches(ArenaRandomDungeonChunks chunks)
        {
            var matches = 0;
            foreach (var vector in named)
            {
                var failures = new List<string>();
                var seed = SeedOf(vector, cityData, null, failures);
                Compare(ArenaRandomDungeonGenerator.Generate(seed, ArenaRandomDungeonKind.Named, chunks), vector, failures);
                matches += failures.Count == 0 ? 1 : 0;
            }

            return matches;
        }

        Assert.Equal(named.Count, Matches(loose));
        Assert.Equal(ArenaRandomDungeonVectors.ArchivedRandom1Matches(), Matches(archived));
    }

    /// <summary>
    ///     RD1.INF, the .INF of every level, names what the generator writes: ITEM[7] is CHESTC.IMG (the chest; the
    ///     investigator's ITEM[13] reading was corrected by the verifier), 0x1D1D draws *LEVELUP and 0x1C1C *LEVELDOWN, so a
    ///     generated level's stairs are the level transitions the map finds, at the layout's voxels.
    /// </summary>
    [Fact]
    public void Rd1Inf_NamesTheChestAndTheStairsTheGeneratorWrites()
    {
        var root = RequireArenaRoot();
        RequireMeasuredInstall(root);
        using var library = ArenaLevelLibrary.Open(ArchiveReader.Opener, root);
        var inf = library.ResolveInf(ArenaRandomDungeonGenerator.InfName);
        Assert.NotNull(inf);
        var chest = ArenaRandomDungeonQuestTarget.FromInf(ArenaInfMenuTables.FromInf(inf)).ChestFlat;
        Assert.Equal("CHESTC.IMG", inf.Flats[chest].TextureName.ToUpperInvariant());

        var cityData = CityData(root);
        var slot = cityData.Provinces[0].Locations[34];
        var dungeon = ArenaRandomDungeonGenerator.Generate(ArenaDungeonSeed.Seed(slot.X, slot.Y, 0),
            ArenaRandomDungeonKind.Named, LooseChunks(root));
        var first = dungeon.Levels[0];
        var transitions = ArenaLevelMarkers.Transitions(first.Planes, ArenaInfVoxelTextures.FromInf(inf)).ToList();

        Assert.Contains(transitions, marker => marker.Kind == ArenaVoxelMarkerKind.LevelUp &&
                                               (marker.Column, marker.Row) == first.UpStair);
        Assert.Contains(transitions, marker => marker.Kind == ArenaVoxelMarkerKind.LevelDown &&
                                               (marker.Column, marker.Row) == first.DownStair);
    }

    /// <summary>
    ///     The door finder over every city's wilderness (the 256 with a grid) against the verifier's census, which ran the
    ///     game's own grid generator in emulation: each city's word, door count, edge-door count and four nearest doors,
    ///     and the totals (56,241 doors, 1,366 entered with a window corner of -1, per WILD block 10/17/49).
    /// </summary>
    [Fact]
    public void Finder_MatchesTheVerifiersDoorCensus()
    {
        var root = RequireArenaRoot();
        RequireMeasuredInstall(root);
        using var world = OpenGenerator(root);
        var (doors, edgeDoors, byBlock, cities) = ArenaRandomDungeonVectors.Census();
        Assert.Equal(256, cities.Count);

        var failures = new List<string>();
        var totalDoors = 0;
        var totalEdge = 0;
        var blocks = new Dictionary<int, int>();
        foreach (var city in cities)
        {
            var found = world.WildernessDungeons.Find(city.Province, city.Local);
            totalDoors += found.Doors.Count;
            totalEdge += found.EdgeDoors;
            foreach (var door in found.Doors)
            {
                blocks[door.Block] = blocks.GetValueOrDefault(door.Block) + 1;
            }

            var nearest = found.Doors
                .OrderBy(static d => Square(2 * (d.ChunkX * 64 + d.LocalX) + 1 - 4096) +
                                     Square(2 * (d.ChunkY * 64 + d.LocalY) + 1 - 4096))
                .ThenBy(static d => d.ChunkY).ThenBy(static d => d.ChunkX).ThenBy(static d => d.LocalY)
                .ThenBy(static d => d.LocalX).Take(4)
                .Select(static d => new[] { d.ChunkX, d.ChunkY, d.LocalX, d.LocalY, d.Block });
            if (Hex(found.CityWord) != city.CityWord || found.Doors.Count != city.Doors ||
                found.EdgeDoors != city.EdgeDoors || !nearest.SelectMany(static n => n)
                    .SequenceEqual(city.Nearest.SelectMany(static n => n)))
            {
                failures.Add($"{city.Province}:{city.Local} {city.Name}");
            }
        }

        Assert.True(failures.Count == 0, $"{failures.Count} cit(ies) differ: {string.Join("; ", failures.Take(40))}");
        Assert.Equal(doors, totalDoors);
        Assert.Equal(edgeDoors, totalEdge);
        Assert.Equal(byBlock.OrderBy(static b => b.Key), blocks.OrderBy(static b => b.Key));

        static long Square(long value)
        {
            return value * value;
        }
    }
}
