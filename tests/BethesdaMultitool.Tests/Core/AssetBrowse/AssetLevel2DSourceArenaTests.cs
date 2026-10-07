using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Rendering.Level2D;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The 2D Maps pane opens an Arena <c>.MIF</c> at the level the 3D pane shows: the one the player
///     enters on (MHDR byte 18), clamped into the levels the file carries. It used to open level 0 whatever
///     the map said, so a map that starts on another level showed one level in 3D and another in 2D.
/// </summary>
/// <remarks>
///     The map is built as real bytes, as in <c>Level2DSourceTests</c>: every voxel plane reuses the
///     hand-derived LZHUF "AAB" vector, so no encoder is needed. Level 0 authors only FLOR and every later
///     level also authors MAP1, so the chosen level shows in the layer list as well as in the display name.
/// </remarks>
public sealed class AssetLevel2DSourceArenaTests
{
    private const int LzhufAabLength = 3;
    private static readonly byte[] LzhufAab = [0xE6, 0xE2, 0xF3, 0x80];

    private static List<byte> Chunk(string tag, IEnumerable<byte> payload)
    {
        var body = payload.ToList();
        var bytes = new List<byte>(Encoding.ASCII.GetBytes(tag))
        {
            (byte)(body.Count & 0xFF),
            (byte)((body.Count >> 8) & 0xFF)
        };
        bytes.AddRange(body);
        return bytes;
    }

    /// <summary>A 1x1 map entered on <paramref name="startingLevel" /> with <paramref name="levels" /> levels.</summary>
    private static byte[] Map(int startingLevel, int levels)
    {
        var header = new byte[ArenaMifFile.HeaderPayloadSize];
        header[18] = (byte)startingLevel;
        header[19] = (byte)levels;
        header[21] = 1; // width
        header[23] = 1; // depth

        var plane = new List<byte> { LzhufAabLength & 0xFF, (LzhufAabLength >> 8) & 0xFF };
        plane.AddRange(LzhufAab);

        var bytes = Chunk("MHDR", header);
        for (var level = 0; level < levels; level++)
        {
            var chunks = Chunk("FLOR", plane);
            if (level > 0)
            {
                chunks.AddRange(Chunk("MAP1", plane));
            }

            bytes.AddRange(Chunk("LEVL", chunks));
        }

        return [.. bytes];
    }

    private static AssetBrowseSession Session(byte[] mif)
    {
        var fileSystem = new MemoryGameFileSystem("fixture", ("TESTMAP.MIF", mif));
        return new AssetBrowseSession(fileSystem, "fixture", "fixture", AssetTreeBuilder.Build(fileSystem, "fixture"));
    }

    [Theory]
    [InlineData(1, "TESTMAP L01", true)]
    [InlineData(0, "TESTMAP L00", false)]
    [InlineData(5, "TESTMAP L01", true)]
    public void ATwoLevelMapOpensAtTheLevelThePlayerEntersOn(int startingLevel, string expectedName, bool expectsWalls)
    {
        using var session = Session(Map(startingLevel, 2));
        var node = Assert.Single(session.Root.Children, n => n.Name == "TESTMAP.MIF");

        var source = AssetLevel2DSource.TryOpen(session, node, TestContext.Current.CancellationToken);

        Assert.NotNull(source);
        Assert.Equal(expectedName, source.DisplayName);
        Assert.Equal(expectsWalls ? 2 : 1, source.Layers.Count);
        Assert.Equal(Level2DLayer.Floor, source.Layers[0]);
        Assert.Equal(expectsWalls, source.Layers.Contains(Level2DLayer.Walls));
    }

    [Theory]
    [InlineData(0, 3, 0)]
    [InlineData(2, 3, 2)]
    [InlineData(9, 3, 2)]
    [InlineData(4, 1, 0)]
    public void ThePreviewLevelIsTheStartingLevelClampedIntoTheFile(int startingLevel, int levels, int expected)
    {
        var map = ArenaMifFile.Parse(Map(startingLevel, levels), "TESTMAP.MIF");

        Assert.Equal(levels, map.Levels.Count);
        Assert.Equal(expected, ArenaLevelPreview.PreviewLevelIndex(map));
    }

    [Fact]
    public void AMapWithNoLevelsGetsNoView()
    {
        var bytes = Map(0, 0);
        using var session = Session(bytes);
        var node = Assert.Single(session.Root.Children, n => n.Name == "TESTMAP.MIF");

        Assert.Equal(0, ArenaLevelPreview.PreviewLevelIndex(ArenaMifFile.Parse(bytes, "TESTMAP.MIF")));
        Assert.Null(AssetLevel2DSource.TryOpen(session, node, TestContext.Current.CancellationToken));
    }
}
