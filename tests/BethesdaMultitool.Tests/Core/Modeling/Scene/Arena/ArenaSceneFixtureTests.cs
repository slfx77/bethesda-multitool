using BethesdaMultitool.Core.Compression;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;

/// <summary>
///     The fixtures the Arena scene tests stand on: the literal-only LZHUF encoder reproduces the hand-derived vector and
///     round-trips through the production decoder, the MIF builder's maps parse back through <see cref="ArenaMifFile" />
///     with every plane and table intact, and its RMD chunks meet the arithmetic and parse through
///     <see cref="ArenaRmdFile" />.
/// </summary>
public sealed class ArenaSceneFixtureTests
{
    /// <summary>"AAB" encodes to E6 E2 F3 80, the vector LzhufCodecTests derived by hand.</summary>
    [Fact]
    public void LzhufTestEncoder_ReproducesTheHandDerivedVector()
    {
        Assert.Equal(new byte[] { 0xE6, 0xE2, 0xF3, 0x80 }, LzhufTestEncoder.Compress("AAB"u8));
    }

    /// <summary>Seeded streams of every length class decode back exactly through the production decoder.</summary>
    [Theory]
    [InlineData(1, 1)]
    [InlineData(7, 300)]
    [InlineData(11, 4096)]
    [InlineData(13, 32768)]
    public void LzhufTestEncoder_RoundTripsThroughTheDecoder(int seed, int length)
    {
        var random = new Random(seed);
        var data = new byte[length];
        for (var i = 0; i < data.Length; i++)
        {
            data[i] = random.Next(4) == 0 ? (byte)random.Next(256) : (byte)(i % 3);
        }

        Assert.Equal(data, LzhufCodec.Decompress(LzhufTestEncoder.Compress(data), data.Length));
    }

    /// <summary>A built map parses back: dimensions, start point, starting level, planes, tables and the raw chunk.</summary>
    [Fact]
    public void MapBuilder_ParsesBackThroughTheMapParser()
    {
        var map = new ArenaSceneTestData.Map(4, 3) { StartingLevel = 1 };
        map.StartPoints.Add((320, 160));
        map.AddLevel().SetMap1Voxel(0, 0, 0x0202);
        var second = map.AddLevel(null);
        second.Name = "Level two";
        second.Floor = Enumerable.Range(0, 12).Select(static i => (ushort)(i << 8)).ToArray();
        second.SetMap1Voxel(3, 2, 0xB001);
        second.Locks.Add((1, 2, 7));
        second.Triggers.Add((2, 0, 0, -1));
        second.Targets.Add((3, 1));
        second.Extra.Add(("FLAT", [9]));

        var parsed = ArenaMifFile.Parse(map.Build(), "T.MIF");

        Assert.Equal(4, parsed.Width);
        Assert.Equal(3, parsed.Depth);
        Assert.Equal(1, parsed.StartingLevelIndex);
        Assert.Equal(new ArenaMifStartPoint(320, 160), parsed.StartPoints[0]);
        Assert.Equal(2, parsed.Levels.Count);
        Assert.Equal("TEST.INF", parsed.Levels[0].InfoFile);
        Assert.Equal(0x0202, parsed.Levels[0].Map1[0]);
        Assert.Null(parsed.Levels[1].InfoFile);
        Assert.Equal("Level two", parsed.Levels[1].LevelName);
        Assert.Equal(11 << 8, parsed.Levels[1].Floor[11]);
        Assert.Equal(0xB001, parsed.Levels[1].Map1[3 + 2 * 4]);
        Assert.Equal(new ArenaMifLock(1, 2, 7), Assert.Single(parsed.Levels[1].Locks));
        Assert.Equal(new ArenaMifTrigger(2, 0, 0, -1), Assert.Single(parsed.Levels[1].Triggers));
        Assert.Equal(new ArenaMifTarget(3, 1), Assert.Single(parsed.Levels[1].Targets));
        Assert.Equal(new byte[] { 9 }, parsed.Levels[1].UndecodedChunks["FLAT"]);
        var walk = ArenaMifSceneSource.Walk(map.Build());
        Assert.NotNull(walk);
        Assert.True(walk.Tiles);
        Assert.Equal(2, walk.Levels);
    }

    /// <summary>Both RMD forms meet the arithmetic and parse to the same MAP1 plane.</summary>
    [Fact]
    public void RmdBuilders_MeetTheArithmeticAndParse()
    {
        var raw = ArenaSceneTestData.RawRmd(5);
        var rle = ArenaSceneTestData.RleRmd(5, trailing: 3);

        Assert.Equal(raw.Length, ArenaRmdSceneSource.Measure(raw, raw.Length, out var rawCompressed));
        Assert.False(rawCompressed);
        Assert.Equal(rle.Length - 3, ArenaRmdSceneSource.Measure(rle, rle.Length, out var rleCompressed));
        Assert.True(rleCompressed);
        Assert.Equal(ArenaRmdFile.Parse(raw, "A.RMD").Map1, ArenaRmdFile.Parse(rle, "B.RMD").Map1);
        Assert.Equal(0x0101, ArenaRmdFile.Parse(rle, "B.RMD").Map1[5]);
    }
}
