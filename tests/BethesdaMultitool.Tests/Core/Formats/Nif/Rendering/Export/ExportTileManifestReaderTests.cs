using System.Text.Json;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Export;

/// <summary>
///     The reader the profiler's export-tile route uses to find what a tiled World-tab export saved. The fixture is
///     the manifest shape <c>WorldView3DControl.RunProjectionExportAsync</c> writes (an anonymous object serialized
///     with indentation), including a planned tile that was not saved.
/// </summary>
public sealed class ExportTileManifestReaderTests
{
    private static readonly JsonSerializerOptions IndentedJson = new() { WriteIndented = true };

    [Fact]
    public void ReadTiles_ReturnsEverySavedTileInManifestOrder()
    {
        var json = Manifest(
            2,
            2,
            new { row = 0, col = 0, file = "pose_r0_c0.png", imageW = 1035, imageH = 1035 },
            new { row = 0, col = 1, file = "pose_r0_c1.png", imageW = 1035, imageH = 1035 },
            new { row = 1, col = 1, file = "pose_r1_c1.png", imageW = 1035, imageH = 1035 });

        var tiles = ExportTileManifestReader.ReadTiles(json);

        var expected = new[]
        {
            new ExportTileManifestEntry(0, 0, "pose_r0_c0.png", 1035, 1035),
            new ExportTileManifestEntry(0, 1, "pose_r0_c1.png", 1035, 1035),
            new ExportTileManifestEntry(1, 1, "pose_r1_c1.png", 1035, 1035)
        };
        Assert.Equal(expected, tiles);
    }

    [Fact]
    public void ReadTiles_AcceptsAManifestThatSavedNothing()
    {
        Assert.Empty(ExportTileManifestReader.ReadTiles(Manifest(3, 2)));
    }

    [Theory]
    [InlineData(2, 0)]
    [InlineData(0, 2)]
    [InlineData(-1, 0)]
    [InlineData(0, -1)]
    public void ReadTiles_RejectsATileOutsideTheGrid(int row, int column)
    {
        var json = Manifest(2, 2, new { row, col = column, file = "t.png", imageW = 8, imageH = 8 });

        Assert.Throws<FormatException>(() => ExportTileManifestReader.ReadTiles(json));
    }

    [Fact]
    public void ReadTiles_RejectsATileListedTwice()
    {
        var json = Manifest(
            2,
            2,
            new { row = 1, col = 0, file = "a.png", imageW = 8, imageH = 8 },
            new { row = 1, col = 0, file = "b.png", imageW = 8, imageH = 8 });

        Assert.Throws<FormatException>(() => ExportTileManifestReader.ReadTiles(json));
    }

    [Theory]
    [InlineData(0, 8)]
    [InlineData(8, 0)]
    [InlineData(-8, 8)]
    public void ReadTiles_RejectsANonPositiveTileSize(int width, int height)
    {
        var json = Manifest(1, 1, new { row = 0, col = 0, file = "t.png", imageW = width, imageH = height });

        Assert.Throws<FormatException>(() => ExportTileManifestReader.ReadTiles(json));
    }

    [Theory]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("../outside.png")]
    [InlineData("..\\outside.png")]
    [InlineData("sub/t.png")]
    [InlineData("C:t.png")]
    [InlineData("C:\\t.png")]
    public void ReadTiles_RejectsAFileNameThatLeavesTheManifestDirectory(string fileName)
    {
        var json = Manifest(1, 1, new { row = 0, col = 0, file = fileName, imageW = 8, imageH = 8 });

        Assert.Throws<FormatException>(() => ExportTileManifestReader.ReadTiles(json));
    }

    [Theory]
    [InlineData("{\"tilesWide\": 1, \"tilesTall\": 1}")]
    [InlineData("{\"tilesWide\": 1, \"tilesTall\": 1, \"tiles\": {}}")]
    [InlineData("{\"tilesTall\": 1, \"tiles\": []}")]
    [InlineData("{\"tilesWide\": 0, \"tilesTall\": 1, \"tiles\": []}")]
    [InlineData("{\"tilesWide\": 1, \"tilesTall\": 1, \"tiles\": [1]}")]
    [InlineData("{\"tilesWide\": 1, \"tilesTall\": 1, \"tiles\": [{\"row\": 0, \"col\": 0, \"imageW\": 8, \"imageH\": 8}]}")]
    [InlineData("{\"tilesWide\": 1, \"tilesTall\": 1, \"tiles\": [{\"row\": \"0\", \"col\": 0, \"file\": \"t.png\", \"imageW\": 8, \"imageH\": 8}]}")]
    [InlineData("[]")]
    public void ReadTiles_RejectsAMalformedManifest(string json)
    {
        Assert.Throws<FormatException>(() => ExportTileManifestReader.ReadTiles(json));
    }

    [Fact]
    public void ReadTiles_RejectsTextThatIsNotJson()
    {
        Assert.ThrowsAny<JsonException>(() => ExportTileManifestReader.ReadTiles("not json"));
    }

    private static string Manifest(int tilesWide, int tilesTall, params object[] tiles)
    {
        return JsonSerializer.Serialize(
            new
            {
                projection = "Orthographic",
                azimuthDeg = 0f,
                elevationDeg = 90f,
                tilesWide,
                tilesTall,
                imageWidth = tilesWide * 1035,
                imageHeight = tilesTall * 1035,
                tileWidth = 1035,
                tileHeight = 1035,
                tiles
            },
            IndentedJson);
    }
}
