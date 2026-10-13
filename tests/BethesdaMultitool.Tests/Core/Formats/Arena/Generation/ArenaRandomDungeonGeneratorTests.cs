using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Arena.Generation;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena.Generation;

/// <summary>
///     The random dungeon generator against fixed vectors computed from the verified rule set
///     (TestOutput/arena-random-dungeon-re-verify-20261012; seeds, layouts and picks are pure arithmetic, so they need no
///     game data), and its plane assembly over a synthetic RANDOM1.MIF (<see cref="ArenaRandomDungeonTestData" />).
/// </summary>
public sealed class ArenaRandomDungeonGeneratorTests
{
    private const int Width = 64;

    /// <summary>The first five draws from seed 0xFB7FEEBF.</summary>
    private static readonly int[] SeedDraws = [56527, 14885, 51235, 27045, 1191];

    /// <summary>Chunks 0, 0, 0 and 1 in a 2 x 2 level's slots.</summary>
    private static readonly int[] CapPicks = [0, 0, 0, 1];

    /// <summary>Chunks 1, 0, 0 and 0 in a 2 x 2 level's slots.</summary>
    private static readonly int[] LastLevelPicks = [1, 0, 0, 0];

    /// <summary>Chunks 0 and 1 in a 2 x 1 level's slots.</summary>
    private static readonly int[] FirstTwoChunks = [0, 1];

    /// <summary>A one-level dungeon's stair list, [p0, p1], for seed 0x4AD64FA8.</summary>
    private static readonly byte[] SingleLevelStairs = [0, 2];

    /// <summary>
    ///     The generator's draws from the province 0 local 34 seed: <c>state *= 0x006D002D</c>, the new state's high word, no
    ///     increment (an increment of 1 would give 56,527 and then 14,886).
    /// </summary>
    [Fact]
    public void Random_FromADungeonSeed_DrawsTheHighWordsOfTheMultipliedState()
    {
        var random = new ArenaRandom(0xFB7FEEBF);

        Assert.Equal(SeedDraws, Enumerable.Range(0, 5).Select(_ => (int)random.Next()));
        Assert.Equal(0x04A746C3u, random.State);
    }

    /// <summary>
    ///     1194:3B0C: the province added to the low byte without a carry. Province 5 local 43 sits at x = 253, where the
    ///     carry matters: 253 + 5 = 258 keeps 0x02 in the low byte and drops the 0x100 a 32-bit add would carry, which would
    ///     give 0xEF9FDFBF instead.
    /// </summary>
    [Fact]
    public void NamedSeed_AddsTheProvinceWithoutCarry_ForProvinceFiveLocal43()
    {
        Assert.Equal(0xEF9FFFBFu, ArenaDungeonSeed.Seed(253, 131, 5));
        Assert.NotEqual(0xEF9FDFBFu, ArenaDungeonSeed.Seed(253, 131, 5));
        Assert.Equal(0xFB7FEEBFu, ArenaDungeonSeed.Seed(138, 36, 0));
    }

    /// <summary>
    ///     The level count, base seed and stair list of five seeds (named, a forced quest target, wilderness), as the rule
    ///     set computes them: the count drawn even for a quest target, the base after it, then positions row first, each
    ///     redrawn until it differs from the previous one, stored [p0, p1, p1, ..., pN].
    /// </summary>
    [Theory]
    [InlineData(0xFB7FEEBFu, ArenaRandomDungeonKind.Named, false, 2, 0xDCCFF793u, "2,0,0,2")]
    [InlineData(0xFB7FEEBFu, ArenaRandomDungeonKind.Named, true, 4, 0xDCCFF793u, "2,0,0,2,2,0,0,2")]
    [InlineData(0x039C03FFu, ArenaRandomDungeonKind.Wilderness, false, 2, 0x55FFB3D3u, "10,0,0,10")]
    [InlineData(0x02BC0EC0u, ArenaRandomDungeonKind.Wilderness, false, 1, 0xC2CE97C0u, "0,2")]
    [InlineData(0xEF9FFFBFu, ArenaRandomDungeonKind.Named, false, 1, 0x0372F493u, "0,2")]
    internal void Layout_MatchesTheRuleSet(uint seed, ArenaRandomDungeonKind kind, bool quest, int levels, uint baseSeed,
        string stairs)
    {
        var layout = ArenaRandomDungeonGenerator.Layout(seed, kind, quest);

        Assert.Equal(levels, layout.LevelCount);
        Assert.Equal(baseSeed, layout.BaseSeed);
        Assert.Equal(stairs, string.Join(",", layout.Stairs));
        Assert.Equal(64, layout.Width);
        Assert.Equal(kind == ArenaRandomDungeonKind.Wilderness ? 64 : 32, layout.Depth);
    }

    /// <summary>
    ///     Each level reseeds with base + level and draws the tileset, then one chunk per slot, row-major: the quest-forced
    ///     province 0 local 34 dungeon's four levels and a wilderness dungeon's two.
    /// </summary>
    [Fact]
    public void Picks_ReseedEachLevelWithTheBasePlusTheLevel()
    {
        var quest = ArenaRandomDungeonGenerator.Layout(0xFB7FEEBF, ArenaRandomDungeonKind.Named, questTarget: true);
        var wilderness = ArenaRandomDungeonGenerator.Layout(0x039C03FF, ArenaRandomDungeonKind.Wilderness);

        Assert.Equal("8:11,13 16:21,22 24:31,30 0:1,6", Picks(quest));
        Assert.Equal("8:11,9,15,14 16:21,18,17,23", Picks(wilderness));
    }

    /// <summary>
    ///     The stair table at DGROUP:6564: column 10 + 32c and row 10 + 32r, and its unreachable sixteenth word, row 105;
    ///     an odd position byte is refused.
    /// </summary>
    [Fact]
    public void StairVoxel_ReadsTheTable_IncludingItsSlip()
    {
        Assert.Equal((10, 10), ArenaRandomDungeonGenerator.StairVoxel(0));
        Assert.Equal((42, 10), ArenaRandomDungeonGenerator.StairVoxel(2));
        Assert.Equal((10, 42), ArenaRandomDungeonGenerator.StairVoxel(8));
        Assert.Equal((42, 42), ArenaRandomDungeonGenerator.StairVoxel(10));
        Assert.Equal((106, 105), ArenaRandomDungeonGenerator.StairVoxel(30));
        Assert.Throws<ArgumentOutOfRangeException>(() => ArenaRandomDungeonGenerator.StairVoxel(3));
    }

    /// <summary>
    ///     The player starts south of level 0's up stair (0000:2978): province 0 local 34's stair byte 2 is voxel (42, 10),
    ///     so x = 42 * 128 + 64 and z = 11 * 128 + 64; level 1 is entered through level 0's down stair, (10, 10).
    /// </summary>
    [Fact]
    public void Arrival_IsSouthOfTheUpStair()
    {
        var layout = ArenaRandomDungeonGenerator.Layout(0xFB7FEEBF, ArenaRandomDungeonKind.Named);

        Assert.Equal(new ArenaMifStartPoint(5440, 1472), layout.Arrival(0));
        Assert.Equal(new ArenaMifStartPoint(1344, 1472), layout.Arrival(1));
        Assert.Equal((10, 10), layout.DownStair(0));
        Assert.Null(layout.DownStair(1));
    }

    /// <summary>
    ///     Plane assembly over chunks 0, 0, 0, 1 of a 2 x 2 level: each chunk's MAP1 and FLOR verbatim in its slot; TARG
    ///     offset per slot by a 16-bit add (0x05F0 + 0x20 carries into the row: (0x10, 6)); the third chunk's 30 entries
    ///     would take the level to 90 and add none, and the fourth's 4 still fit, exactly 64 (a cap of "below 64" or a stop
    ///     at the first refusal both fail here); TRIG and LOCK not offset; the stairs; the ring.
    /// </summary>
    [Fact]
    public void BuildLevel_CopiesChunks_OffsetsAndCapsTargets_KeepsTriggersAndLocksAsStored()
    {
        var chunks = ArenaRandomDungeonTestData.Chunks(2);
        var layout = ArenaRandomDungeonGenerator.Layout(0x039C03FF, ArenaRandomDungeonKind.Wilderness);

        var level = ArenaRandomDungeonGenerator.BuildLevel(layout, 0, new ArenaRandomDungeonPicks(0, CapPicks), chunks,
            null);

        var planes = level.Planes;
        Assert.Equal((64, 64), (planes.Width, planes.Depth));
        Assert.Empty(planes.Map2);
        Assert.Equal(ArenaRandomDungeonTestData.Map1Word(0, 1, 1), At(planes.Map1, 1, 1));
        Assert.Equal(ArenaRandomDungeonTestData.Map1Word(0, 1, 1), At(planes.Map1, 33, 1));
        Assert.Equal(ArenaRandomDungeonTestData.Map1Word(0, 1, 1), At(planes.Map1, 1, 33));
        Assert.Equal(ArenaRandomDungeonTestData.Map1Word(1, 1, 1), At(planes.Map1, 33, 33));
        Assert.Equal(ArenaRandomDungeonTestData.FloorWord(0, 0, 0), At(planes.Floor, 0, 0));
        Assert.Equal(ArenaRandomDungeonTestData.FloorWord(1, 31, 31), At(planes.Floor, 63, 63));
        for (var i = 0; i < 64; i++)
        {
            Assert.Equal(ArenaRandomDungeonGenerator.BorderWord, At(planes.Map1, i, 0));
            Assert.Equal(ArenaRandomDungeonGenerator.BorderWord, At(planes.Map1, i, 63));
            Assert.Equal(ArenaRandomDungeonGenerator.BorderWord, At(planes.Map1, 0, i));
            Assert.Equal(ArenaRandomDungeonGenerator.BorderWord, At(planes.Map1, 63, i));
        }

        Assert.Equal(ArenaRandomDungeonGenerator.UpStairWord, At(planes.Map1, 42, 42));
        Assert.Equal(ArenaRandomDungeonGenerator.DownStairWord, At(planes.Map1, 10, 10));
        Assert.Equal((42, 42), level.UpStair);
        Assert.Equal((10, 10), level.DownStair);

        Assert.Equal(ArenaRandomDungeonGenerator.TargetCap, level.Targets.Count);
        Assert.Equal(new ArenaMifTarget(0, 31), level.Targets[0]);
        Assert.Equal(new ArenaMifTarget(0xF0, 5), level.Targets[29]);
        Assert.Equal(new ArenaMifTarget(32, 31), level.Targets[30]);
        Assert.Equal(new ArenaMifTarget(0x10, 6), level.Targets[59]);
        Assert.Equal(
            new[] { new ArenaMifTarget(33, 34), new ArenaMifTarget(35, 36), new ArenaMifTarget(37, 38), new ArenaMifTarget(39, 40) },
            level.Targets.Skip(60));
        Assert.Equal(new ArenaMifTrigger(9, 10, -1, 18), Assert.Single(level.Triggers));
        Assert.Equal(new ArenaMifLock(11, 12, 3), Assert.Single(level.Locks));
        Assert.Null(level.QuestChest);
    }

    /// <summary>The last level has no down stair: its up stair is written and the other stair voxel keeps the chunk's word.</summary>
    [Fact]
    public void BuildLevel_LastLevel_HasNoDownStair()
    {
        var chunks = ArenaRandomDungeonTestData.Chunks(2);
        var layout = ArenaRandomDungeonGenerator.Layout(0x039C03FF, ArenaRandomDungeonKind.Wilderness);

        var level = ArenaRandomDungeonGenerator.BuildLevel(layout, 1, new ArenaRandomDungeonPicks(0, LastLevelPicks), chunks,
            null);

        Assert.Equal(ArenaRandomDungeonGenerator.UpStairWord, At(level.Planes.Map1, 10, 10));
        Assert.Equal(ArenaRandomDungeonTestData.Map1Word(0, 10, 10), At(level.Planes.Map1, 42, 42));
        Assert.Null(level.DownStair);
    }

    /// <summary>
    ///     A main-quest target: four levels, and on the last one the chest 0x8000 | ITEM[7] on the last TARG (chunk 1's (7, 8)
    ///     in the second slot, so (39, 8)), that TARG taken off the list and the word it replaced kept; an earlier level has
    ///     no chest.
    /// </summary>
    [Fact]
    public void BuildLevel_QuestTarget_PutsTheChestOnTheLastTargetOfTheLastLevel()
    {
        var chunks = ArenaRandomDungeonTestData.Chunks(2);
        var layout = ArenaRandomDungeonGenerator.Layout(0xFB7FEEBF, ArenaRandomDungeonKind.Named, questTarget: true);
        var quest = new ArenaRandomDungeonQuestTarget(0x07);
        var picks = new ArenaRandomDungeonPicks(0, FirstTwoChunks);

        var third = ArenaRandomDungeonGenerator.BuildLevel(layout, 2, picks, chunks, quest);
        var last = ArenaRandomDungeonGenerator.BuildLevel(layout, 3, picks, chunks, quest);

        Assert.Null(third.QuestChest);
        Assert.Equal(34, third.Targets.Count);
        Assert.Equal(new ArenaRandomDungeonQuestChest(39, 8, 0x8007, ArenaRandomDungeonTestData.Map1Word(1, 7, 8)),
            last.QuestChest);
        Assert.Equal(33, last.Targets.Count);
        Assert.Equal(new ArenaMifTarget(37, 6), last.Targets[^1]);
        Assert.Equal(0x8007, At(last.Planes.Map1, 39, 8));
    }

    /// <summary>
    ///     A whole named dungeon over the two-chunk file: seed 0x4AD64FA8 gives one level whose picks are chunks 0 and 1
    ///     (base 0x12340088, stairs [0, 2]); the result carries the file's SHA-256 and is no quest's target.
    /// </summary>
    [Fact]
    public void Generate_AssemblesEveryLevelFromTheSeed()
    {
        var bytes = ArenaRandomDungeonTestData.Random1(2);
        var chunks = ArenaRandomDungeonChunks.Parse(bytes, ArenaRandomDungeonChunks.FileName);

        var dungeon = ArenaRandomDungeonGenerator.Generate(0x4AD64FA8, ArenaRandomDungeonKind.Named, chunks);

        Assert.Equal(1, dungeon.Layout.LevelCount);
        Assert.Equal(0x12340088u, dungeon.Layout.BaseSeed);
        Assert.Equal(SingleLevelStairs, dungeon.Layout.Stairs);
        Assert.Equal(new ArenaMifStartPoint(1344, 1472), dungeon.Start);
        var level = Assert.Single(dungeon.Levels);
        Assert.Equal(0, level.Picks.Tileset);
        Assert.Equal(FirstTwoChunks, level.Picks.Chunks);
        Assert.Equal(ArenaRandomDungeonTestData.Map1Word(0, 1, 1), At(level.Planes.Map1, 1, 1));
        Assert.Equal(ArenaRandomDungeonTestData.Map1Word(1, 1, 1), At(level.Planes.Map1, 33, 1));
        Assert.Equal(ArenaRandomDungeonGenerator.UpStairWord, At(level.Planes.Map1, 10, 10));
        Assert.Null(level.DownStair);
        Assert.Equal(34, level.Targets.Count);
        Assert.False(dungeon.IsQuestTarget);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(bytes)), dungeon.Source.Sha256);
        Assert.Equal(ArenaDataFileResidency.Loose, dungeon.Source.Residency);
        Assert.Equal("loose", dungeon.Source.ResidencyLabel);
    }

    /// <summary>Seed 1 draws RANDOM1.MIF levels 16 and 18, which a two-level file lacks: refused, never wrapped.</summary>
    [Fact]
    public void Generate_RefusesAPickTheFileLacks()
    {
        var chunks = ArenaRandomDungeonTestData.Chunks(2);

        Assert.Throws<InvalidDataException>(() =>
            ArenaRandomDungeonGenerator.Generate(1, ArenaRandomDungeonKind.Named, chunks));
    }

    /// <summary>A generated level reads as a parsed interior level naming RD1.INF, with its lists and no MAP2.</summary>
    [Fact]
    public void ToMifLevel_IsAnInteriorLevelNamingRd1()
    {
        var dungeon = ArenaRandomDungeonGenerator.Generate(0x4AD64FA8, ArenaRandomDungeonKind.Named,
            ArenaRandomDungeonTestData.Chunks(2));
        var level = dungeon.Levels[0];

        var mif = level.ToMifLevel();

        Assert.Equal(ArenaRandomDungeonGenerator.InfName, mif.InfoFile);
        Assert.Equal(ArenaMapKind.Interior, ArenaLevelLibrary.KindOf(mif));
        Assert.Same(level.Planes.Map1, mif.Map1);
        Assert.Empty(mif.Map2);
        Assert.Equal(level.Targets, mif.Targets);
        Assert.Equal(level.Triggers, mif.Triggers);
    }

    /// <summary>The chest flat is ITEM[7] of the .INF, read through the ITEM table.</summary>
    [Fact]
    public void QuestTarget_ReadsItemSevenOfTheInf()
    {
        var inf = ArenaInfFile.ParseText(ArenaSceneTestData.InfWithFlats("A.IMG", "B.IMG", "*ITEM 7", "CHESTC.IMG"),
            ArenaRandomDungeonGenerator.InfName);

        var quest = ArenaRandomDungeonQuestTarget.FromInf(ArenaInfMenuTables.FromInf(inf));

        Assert.Equal(2, quest.ChestFlat);
    }

    /// <summary>
    ///     The chunk file is refused when its levels are not 32 x 32 or bytes follow its last LEVL record, where the game's
    ///     size walk and the parser would disagree.
    /// </summary>
    [Fact]
    public void Chunks_RefuseAFileTheGameWouldReadDifferently()
    {
        var small = new ArenaSceneTestData.Map(16, 16);
        small.AddLevel().SetMap1Voxel(0, 0, 1).SetFloorVoxel(0, 0, 1);
        byte[] trailing = [.. ArenaRandomDungeonTestData.Random1(2), .. "JUNK"u8.ToArray(), 0, 0];

        Assert.Throws<InvalidDataException>(() => ArenaRandomDungeonChunks.Parse(small.Build(), "SMALL.MIF"));
        Assert.Throws<InvalidDataException>(() => ArenaRandomDungeonChunks.Parse(trailing, "TRAILING.MIF"));
        Assert.Equal(2, ArenaRandomDungeonTestData.Chunks(2).Chunks.Count);
    }

    /// <summary>Chunks the archive served say so: residency Archive, labeled GLOBAL.BSA in the generated documents.</summary>
    [Fact]
    public void Chunks_FromTheArchive_StateTheirResidency()
    {
        var chunks = ArenaRandomDungeonChunks.Parse(ArenaRandomDungeonTestData.Random1(2), ArenaRandomDungeonChunks.FileName,
            fromArchive: true);

        Assert.Equal(ArenaDataFileResidency.Archive, chunks.Residency);
        Assert.Equal(ArenaLevelLibrary.GlobalArchiveName, chunks.ResidencyLabel);
    }

    private static ushort At(ushort[] plane, int column, int row)
    {
        return plane[column + row * Width];
    }

    private static string Picks(ArenaRandomDungeonLayout layout)
    {
        return string.Join(" ", Enumerable.Range(0, layout.LevelCount).Select(level =>
        {
            var picks = ArenaRandomDungeonGenerator.Picks(layout, level);
            return picks.Tileset.ToString(CultureInfo.InvariantCulture) + ":" + string.Join(",", picks.Chunks);
        }));
    }
}
