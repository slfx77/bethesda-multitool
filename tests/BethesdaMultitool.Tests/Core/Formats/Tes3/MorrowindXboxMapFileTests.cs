using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Media.Sprite;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Tes3;

/// <summary>
///     The Xbox Morrowind's baked maps (<see cref="MorrowindXboxMapFile" />) and their <c>sprite</c> frames, on a file
///     built here: one exterior, one interior of 1 x 2 tiles and a 2 x 2 world map. The DXT1 colors are worked out by
///     hand from the format's arithmetic (565 expanded by c x 255 / max, the thirds rounded as (2a + b + 1) / 3).
/// </summary>
public sealed class MorrowindXboxMapFileTests
{
    private static readonly Encoding Windows1252 = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;

    [Fact]
    public void Parse_ReadsCellsTilesAndTheWorldMap()
    {
        var map = MorrowindXboxMapFile.Parse(MapFile(), "Morrowind.esm.map");

        Assert.Collection(map.Cells,
            exterior =>
            {
                Assert.False(exterior.IsInterior);
                Assert.Equal("Seyda Neen", exterior.Name);
                Assert.Equal((-2, -9), (exterior.First, exterior.Second));
                Assert.Equal((-16384f, -73728f), (exterior.Tiles.Single().X, exterior.Tiles.Single().Y));
            },
            interior =>
            {
                Assert.True(interior.IsInterior);
                Assert.Equal("Fargoth\u2019s House", interior.Name);
                Assert.Equal((1, 2), (interior.First, interior.Second));
                Assert.Equal([(100.5f, -200.125f), (100.5f, 7991.875f)],
                    interior.Tiles.Select(tile => (tile.X, tile.Y)));
            });
        Assert.Equal((2, 9), (map.World.Side, map.World.Second));
        Assert.Equal([1, 2, 3, 255, 4, 5, 6, 255, 7, 8, 9, 255, 10, 11, 12, 255], map.World.DecodeRgba());
    }

    [Fact]
    public void Tiles_DecodeAsDxt1BlocksInRowsRowZeroNorth()
    {
        var pixels = MorrowindXboxMapFile.Parse(MapFile(), "Morrowind.esm.map").Cells[0].Tiles[0].DecodeRgba();

        Assert.Equal(256 * 256 * 4, pixels.Length);
        Assert.Equal([255, 0, 0, 255], Pixel(pixels, 0, 0)); // color 0, red
        Assert.Equal([170, 0, 85, 255], Pixel(pixels, 1, 0)); // index 2: (2 x 255 + 0 + 1) / 3, (0 + 255 + 1) / 3
        Assert.Equal([85, 0, 170, 255], Pixel(pixels, 0, 1)); // index 3
        Assert.Equal([0, 0, 255, 255], Pixel(pixels, 4, 0)); // block 1, color 1, blue
        Assert.Equal([0, 255, 0, 255], Pixel(pixels, 0, 4)); // block 64 starts the second row of blocks
        Assert.Equal([0, 0, 0, 255], Pixel(pixels, 8, 0)); // a zero block
    }

    [Fact]
    public void IsMapFile_TellsTheMapFromAPlugin()
    {
        Assert.True(MorrowindXboxMapFile.IsMapFile(MapFile()));
        Assert.False(MorrowindXboxMapFile.IsMapFile([.. Record("TES3", Sub("HEDR", new byte[300])),
            .. Record("GMST", Sub("NAME", "sKey\0"u8.ToArray()))]));
        Assert.False(MorrowindXboxMapFile.IsMapFile("TES3"u8));
    }

    [Fact]
    public void BakedTilesUseTheExteriorGridAndTheInteriorsNorthMarker()
    {
        var map = new MorrowindXboxBakedMap(MorrowindXboxMapFile.Parse(MapFile(), "Morrowind.esm.map"));
        Assert.Null(map.OverviewToMapPlane);

        var exterior = Assert.Single(map.GetCellTiles(new CellRecord { GridX = -2, GridY = -9 }));
        Assert.Equal(new Vector2(-16384, 65536), Vector2.Transform(Vector2.Zero, exterior.ToMapPlane));
        Assert.Equal(new Vector2(-8192, 73728), Vector2.Transform(new Vector2(256, 256), exterior.ToMapPlane));
        Assert.Empty(map.GetCellTiles(new CellRecord { GridX = 8, GridY = 9 }));

        var interior = new CellRecord { Flags = 1, EditorId = "Fargoth\u2019s House" };
        var northUp = map.GetCellTiles(interior);
        Assert.Equal(2, northUp.Count);
        Assert.Equal(new Vector2(100.5f, 200.125f), Vector2.Transform(new Vector2(0, 256), northUp[0].ToMapPlane));
        var rotated = map.GetCellTiles(interior with
        {
            PlacedObjects = [new PlacedReference { BaseEditorId = "northmarker", RotZ = MathF.PI / 2 }]
        });
        Assert.Equal(2, rotated.Count);
        Assert.InRange(Vector2.Distance(new Vector2(8292.5f, 200.125f),
            Vector2.Transform(Vector2.Zero, rotated[0].ToMapPlane)), 0f, .001f);
        Assert.InRange(Vector2.Distance(new Vector2(100.5f, 200.125f),
            Vector2.Transform(new Vector2(0, 256), rotated[0].ToMapPlane)), 0f, .001f);
        Assert.Empty(map.GetCellTiles(interior with { EditorId = "Interior added by another plugin" }));
    }

    [Fact]
    public async Task ExplorePreviewsTheWorldAndExtractsNorthUpCellPictures()
    {
        var folder = Directory.CreateTempSubdirectory("bmt-xbox-map-assets-");
        var token = TestContext.Current.CancellationToken;
        try
        {
            var input = Path.Combine(folder.FullName, "Morrowind.esm.map");
            var original = MapFile();
            await File.WriteAllBytesAsync(input, original, token);

            using var loose = AssetBrowseSession.OpenFolder(folder.FullName);
            var packed = Assert.Single(loose.Root.Children);
            Assert.Equal(AssetNodeKind.Archive, packed.Kind);
            Assert.Equal(AssetPreviewSurface.Image, AssetPreviewRouting.Select(null, packed, false));
            var world = Assert.Single(AssetImagePreviewSource.TryLoad(loose, packed, token)!.Frames);
            Assert.Equal((2, 2), (world.Width, world.Height));
            Assert.Equal([1, 2, 3, 255, 4, 5, 6, 255, 7, 8, 9, 255, 10, 11, 12, 255], world.Rgba);

            var plan = ExploreSourcePlanner.Create(input, token);
            Assert.Equal(ExploreAssetSourceKind.Archive, plan.AssetKind);
            Assert.Null(plan.AnalysisPath);
            await using var contents = BethesdaBrowseSource.Open(plan, cancellationToken: token);
            var session = contents.Session;
            var mapFolder = Assert.Single(session.Root.Children, node => node.Name == "Contents");
            var exterior = Assert.Single(Assert.Single(mapFolder.Children, node => node.Name == "Exteriors").Children);
            Assert.Equal("Seyda Neen (-2, -9).tga", exterior.Name);
            Assert.Equal(AssetNodeKind.Texture, exterior.Kind);
            var tile = Assert.Single(AssetImagePreviewSource.TryLoad(session, exterior, token)!.Frames);
            Assert.Equal(MorrowindXboxMapFile.Parse(original, input).Cells[0].Tiles[0].DecodeRgba(), tile.Rgba);

            using var copy = new MemoryStream();
            await AssetSelectionExtraction.CopySelectedAsync(session.FileSystem, exterior, copy, token);
            Assert.Equal(exterior.Size, copy.Length);
            Assert.Equal([85, 0, 170, 255], copy.ToArray().AsSpan(22, 4).ToArray());

            var interior = Assert.Single(Assert.Single(mapFolder.Children, node => node.Name == "Interiors").Children);
            Assert.Equal("Fargoth\u2019s House (1)", interior.Name);
            Assert.Equal(["Tile 1.tga", "Tile 2.tga"], interior.Children.Select(node => node.Name));
            Assert.Equal(original, await File.ReadAllBytesAsync(input, token));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("short DATA")]
    [InlineData("missing tile")]
    [InlineData("two XMAP")]
    [InlineData("no XMAP")]
    [InlineData("tile counts")]
    public void Parse_RefusesAFileThatDoesNotFit(string fault)
    {
        var data = fault switch
        {
            "short DATA" => Build(Exterior(new byte[MorrowindXboxMapFile.TileBytes - 1]), Interior(), World()),
            "missing tile" => Build(Exterior(Dxt1()), Interior(dropLastTile: true), World()),
            "two XMAP" => Build(Exterior(Dxt1()), World(), Interior(), World()),
            "no XMAP" => Build(Exterior(Dxt1()), Interior()),
            _ => Build(Exterior(Dxt1()), Interior(tileCounts: (2, 1)), World()),
        };

        Assert.Throws<InvalidDataException>(() => MorrowindXboxMapFile.Parse(data, "Morrowind.esm.map"));
    }

    [Fact]
    public async Task Sprite_ListsAndWritesEveryPicture()
    {
        var folder = Directory.CreateTempSubdirectory("bmt-mwmap-").FullName;
        try
        {
            var input = Path.Combine(folder, "Morrowind.esm.map");
            await File.WriteAllBytesAsync(input, MapFile(), TestContext.Current.CancellationToken);

            var frames = SpriteRenderPipeline.Describe(input, null, ClassicSpriteGame.Auto, out var logicalName,
                out var game, out var summary);
            Assert.Equal("Morrowind.esm.map", logicalName);
            Assert.Equal(ClassicSpriteGame.MorrowindXbox, game);
            Assert.Contains("1 exterior cells and 1 interiors", summary, StringComparison.Ordinal);
            Assert.Equal(["world", "ext_-2_-9", "int_0001_t1", "int_0001_t2"], frames.Select(frame => frame.Label));
            Assert.Equal([2, 256, 256, 256], frames.Select(frame => frame.Width));
            Assert.Equal(
            [
                "World map", "Seyda Neen, cell -2, -9", "Fargoth\u2019s House, tile 1 of 2, east 0, north 0",
                "Fargoth\u2019s House, tile 2 of 2, east 1, north 0",
            ], frames.Select(frame => frame.Detail));

            var output = Path.Combine(folder, "pictures");
            var result = await SpriteRenderPipeline.RenderAsync(input, null, output, null,
                cancellationToken: TestContext.Current.CancellationToken);
            Assert.Equal(
                ["Morrowind.esm_world.png", "Morrowind.esm_ext_-2_-9.png", "Morrowind.esm_int_0001_t1.png",
                    "Morrowind.esm_int_0001_t2.png"],
                result.Frames.Select(frame => Path.GetFileName(frame.Path)));
            var exterior = PngImageDecoder.Decode(await File.ReadAllBytesAsync(result.Frames[1].Path,
                TestContext.Current.CancellationToken));
            Assert.Equal([170, 0, 85, 255], Pixel(exterior.Pixels, 1, 0));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    private static byte[] Pixel(byte[] pixels, int x, int y) => pixels.AsSpan((y * 256 + x) * 4, 4).ToArray();

    /// <summary>As on the discs, the XMAP record stands among the CMAP records.</summary>
    private static byte[] MapFile() => Build(Exterior(Dxt1()), World(), Interior());

    private static byte[] Build(params byte[][] records) =>
        [.. Record("TES3", Sub("HEDR", new byte[300])), .. records.SelectMany(record => record)];

    /// <summary>
    ///     Block 0: red and blue, pixel 1 index 2, pixel 4 index 3; block 1 all blue; block 64 all green.
    /// </summary>
    private static byte[] Dxt1()
    {
        var data = new byte[MorrowindXboxMapFile.TileBytes];
        Block(data, 0, 0xF800, 0x001F, (2u << 2) | (3u << 8));
        Block(data, 1, 0xF800, 0x001F, 0x55555555);
        Block(data, 64, 0x07E0, 0x0000, 0);
        return data;
    }

    private static void Block(byte[] data, int index, ushort first, ushort second, uint bits)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(index * 8), first);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(index * 8 + 2), second);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(index * 8 + 4), bits);
    }

    private static byte[] Exterior(byte[] picture) =>
        Record("CMAP", [.. Sub("HEDR", Header(0, "Seyda Neen", -2, -9, -16384f, -73728f)), .. Sub("DATA", picture)]);

    private static byte[] Interior(bool dropLastTile = false, (int First, int Second)? tileCounts = null)
    {
        var (first, second) = tileCounts ?? (1, 2);
        var body = new List<byte>(Sub("HEDR", Header(1, "Fargoth\u2019s House", 1, 2, 0, 0)));
        float[] ys = [-200.125f, 7991.875f];
        foreach (var y in dropLastTile ? ys[..1] : ys)
        {
            body.AddRange(Sub("HEDR", Header(0, string.Empty, first, second, 100.5f, y)));
            body.AddRange(Sub("DATA", new byte[MorrowindXboxMapFile.TileBytes]));
        }

        return Record("CMAP", [.. body]);
    }

    private static byte[] World()
    {
        var header = new byte[8];
        BinaryPrimitives.WriteInt32LittleEndian(header, 2);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(4), 9);
        return Record("XMAP", [.. Sub("MAPH", header), .. Sub("MAPD", [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12])]);
    }

    private static byte[] Header(byte flag, string name, int first, int second, float x, float y)
    {
        var header = new byte[84];
        header[0] = flag;
        Windows1252.GetBytes(name).CopyTo(header, 1);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(68), first);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(72), second);
        BinaryPrimitives.WriteSingleLittleEndian(header.AsSpan(76), x);
        BinaryPrimitives.WriteSingleLittleEndian(header.AsSpan(80), y);
        return header;
    }

    private static byte[] Record(string tag, byte[] body)
    {
        var record = new byte[16 + body.Length];
        Encoding.ASCII.GetBytes(tag).CopyTo(record, 0);
        BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(4), body.Length);
        body.CopyTo(record, 16);
        return record;
    }

    private static byte[] Sub(string tag, byte[] data)
    {
        var sub = new byte[8 + data.Length];
        Encoding.ASCII.GetBytes(tag).CopyTo(sub, 0);
        BinaryPrimitives.WriteInt32LittleEndian(sub.AsSpan(4), data.Length);
        data.CopyTo(sub, 8);
        return sub;
    }
}
