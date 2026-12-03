using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Esm.Export.Map;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Export.Map;

/// <summary>Opens real temporary BSAs through the provider used by world maps and dump exports.</summary>
public sealed class Xbox360MapMarkerIconTests
{
    private const string FalloutIcons = @"textures\interface\icons\world map";
    private const string Oblivion75 = @"textures\menus75\map\world";
    private const string Oblivion50 = @"textures\menus50\map\world";

    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void FalloutReadsPrimaryConsoleArtAndFallsBackPerMarker(BethesdaGame game)
    {
        var (master, donorBsa) = game == BethesdaGame.Fallout3
            ? ("Fallout3.esm", "Fallout - Textures.bsa")
            : ("FalloutNV.esm", "Fallout - Textures2.bsa");
        using var temp = CliExeRunner.CreateTempDirectory();
        var primary = Path.Combine(temp.Path, "console", "Data");
        var donor = Path.Combine(temp.Path, "pc", "Data");
        var city = SyntheticXdrChain.Build(SyntheticDdxFiles.Dxt1, 64, 7, out var knownMips);
        WriteArchive(Path.Combine(primary, "Fallout - Textures.bsa"),
            ($@"{FalloutIcons}\icon_map_city.dds", "DDS "u8.ToArray()),
            ($@"{FalloutIcons}\icon_map_city.ddx", city),
            ($@"{FalloutIcons}\icon_map_cave.ddx", "3XDR"u8.ToArray()),
            ($@"{FalloutIcons}\icon_map_factory.ddx", "3XDR"u8.ToArray()));
        WriteArchive(Path.Combine(donor, donorBsa),
            ($@"{FalloutIcons}\icon_map_city.dds", SyntheticDds.SolidDxt1(0xF800)),
            ($@"{FalloutIcons}\icon_map_cave.dds", SyntheticDds.SolidDxt1(0x07E0)),
            ($@"{FalloutIcons}\icon_map_settlement.dds", SyntheticDds.SolidDxt1(0x001F)));

        using var provider = new ArchiveFirstMapMarkerIconProvider(game,
            [Path.Combine(primary, master), Path.Combine(donor, master)]);
        var decoded = Assert.IsType<DecodedTexture>(ReadMarker(provider, game, 1));
        var expected = Assert.IsType<DecodedTexture>(
            DdsTextureDecoder.Decode(SyntheticDds.FourCc("DXT1", 64, 64, knownMips[0])));
        Assert.Equal((64, 64), (decoded.Width, decoded.Height));
        Assert.Equal(expected.Pixels, decoded.Pixels);
        AssertColor(ReadMarker(provider, game, 5), 0, 255, 0);
        AssertColor(ReadMarker(provider, game, 2), 0, 0, 255);
        Assert.Null(ReadMarker(provider, game, 6));
    }

    [Fact]
    public void NewVegasExplicitConsoleArchiveWinsOverPcBesideItWhileMasterPrefersPc()
    {
        using var temp = CliExeRunner.CreateTempDirectory();
        var xbox = Path.Combine(temp.Path, "Fallout - Textures.bsa");
        var pc = Path.Combine(temp.Path, "Fallout - Textures2.bsa");
        WriteArchive(xbox, ($@"{FalloutIcons}\icon_map_city.ddx",
            SyntheticXdrChain.Build(SyntheticDdxFiles.Dxt1, 64, 7, out _)));
        WriteArchive(pc, ($@"{FalloutIcons}\icon_map_city.dds", SyntheticDds.SolidDxt1(0xF800)));

        const BethesdaGame game = BethesdaGame.FalloutNewVegas;
        using var explicitArchive = new ArchiveFirstMapMarkerIconProvider(game, [xbox]);
        var selected = Assert.IsType<DecodedTexture>(ReadMarker(explicitArchive, game, 1));
        Assert.Equal((64, 64), (selected.Width, selected.Height));
        using var master = new ArchiveFirstMapMarkerIconProvider(game, [Path.Combine(temp.Path, "FalloutNV.esm")]);
        AssertColor(ReadMarker(master, game, 1), 255, 0, 0);
    }

    [Fact]
    public void OblivionUsesNestedArchiveMenuSizesAndTheExistingPcDdsPath()
    {
        using var temp = CliExeRunner.CreateTempDirectory();
        var nested = Path.Combine(temp.Path, "Textures", "Oblivion - Textures.bsa");
        var master = Path.Combine(temp.Path, "Oblivion.esm");
        var red = OblivionTexture(0xF800);
        var blue = OblivionTexture(0x001F);
        WriteArchive(nested,
            ($@"{Oblivion75}\world_map_icon_camp.ddx", red),
            ($@"{Oblivion50}\world_map_icon_camp.ddx", blue),
            ($@"{Oblivion75}\world_map_icon_cave.ddx", "XDDO"u8.ToArray()),
            ($@"{Oblivion50}\world_map_icon_cave.ddx", blue),
            ($@"{Oblivion50}\world_map_city_icon.ddx", red),
            ($@"{Oblivion75}\world_map_icon_fort_ruin.ddx", "XDDO"u8.ToArray()));

        const BethesdaGame game = BethesdaGame.Oblivion;
        using (var console = new ArchiveFirstMapMarkerIconProvider(game, [master]))
        {
            AssertColor(ReadMarker(console, game, 1), 255, 0, 0);
            AssertColor(ReadMarker(console, game, 2), 0, 0, 255);
            AssertColor(ReadMarker(console, game, 3), 255, 0, 0);
            Assert.Null(ReadMarker(console, game, 5));
        }

        WriteArchive(Path.Combine(temp.Path, "Oblivion - Textures - Compressed.bsa"),
            (@"textures\menus\map\world\world_map_icon_camp.dds", SyntheticDds.SolidDxt1(0x07E0)));
        using var pc = new ArchiveFirstMapMarkerIconProvider(game, [master]);
        AssertColor(ReadMarker(pc, game, 1), 0, 255, 0);
    }

    /// <summary>
    ///     The retail menus75 tiles fill only the top-left 24 x 24 of their 32 x 32 texture, the rest alpha 0. The
    ///     provider hands the padded texture on, so the map and the dump export crop Oblivion's art as they crop
    ///     Fallout's; uncropped, the tile would draw at three quarters of its height and off its marker. Control: a
    ///     tile that fills its texture, as the PC and menus50 tiles do, comes back whole from the crop.
    /// </summary>
    [Fact]
    public void OblivionConsoleTileCropsToItsTopLeftCorner()
    {
        using var temp = CliExeRunner.CreateTempDirectory();
        var red = SyntheticDds.SolidDxt1(0xF800)[128..];
        var padded = new byte[8 * 8 * 8];
        for (var y = 0; y < 8; y++)
        {
            for (var x = 0; x < 8; x++)
            {
                var block = x < 6 && y < 6 ? red : SyntheticDds.TransparentDxt1Block;
                block.CopyTo(padded, ((y * 8) + x) * 8);
            }
        }

        var (fetch, payload) = SyntheticOblivionXboxTexture.Texture(SyntheticOblivionXboxTexture.Dxt1, 32, 32, padded);
        var tileArt = SyntheticOblivionXboxTexture.Xddo(@"textures\pad", fetch, payload);
        WriteArchive(Path.Combine(temp.Path, "Textures", "Oblivion - Textures.bsa"),
            ($@"{Oblivion75}\world_map_icon_camp.ddx", tileArt),
            ($@"{Oblivion75}\world_map_icon_cave.ddx", OblivionTexture(0x001F)));

        const BethesdaGame game = BethesdaGame.Oblivion;
        using var provider = new ArchiveFirstMapMarkerIconProvider(game, [Path.Combine(temp.Path, "Oblivion.esm")]);
        var tile = Assert.IsType<DecodedTexture>(ReadMarker(provider, game, 1));
        Assert.Equal((32, 32), (tile.Width, tile.Height));
        AssertColor(tile, 255, 0, 0);
        Assert.True(MapMarkerIconPixels.TrimsPadding(game));
        var (pixels, width, height) = MapMarkerIconPixels.CropToOpaqueBounds(tile.Pixels, tile.Width, tile.Height);
        Assert.Equal((24, 24), (width, height));
        Assert.Equal(tile.Pixels[..4], pixels[^4..]);

        var full = Assert.IsType<DecodedTexture>(ReadMarker(provider, game, 2));
        Assert.Same(full.Pixels, MapMarkerIconPixels.CropToOpaqueBounds(full.Pixels, full.Width, full.Height).Pixels);
        Assert.False(MapMarkerIconPixels.TrimsPadding(BethesdaGame.Skyrim));
    }

    private static DecodedTexture? ReadMarker(ArchiveFirstMapMarkerIconProvider provider, BethesdaGame game,
        int rawValue)
    {
        var marker = MapMarkerCatalog.Resolve(game, rawValue);
        return provider.Resolve(marker, payload =>
            payload.Format == MapMarkerIconPayloadFormat.Dds && payload.Bytes.AsSpan().StartsWith("DDS "u8)
                ? DdsTextureDecoder.Decode(payload.Bytes)
                : null);
    }

    private static void AssertColor(DecodedTexture? texture, byte red, byte green, byte blue)
    {
        Assert.NotNull(texture);
        Assert.Equal(new byte[] { red, green, blue, 255 }, texture.Pixels[..4]);
    }

    private static byte[] OblivionTexture(ushort color)
    {
        // One RGB565 color in every BC1 block of the level, encoded into the Xbox layout by the independent fixture.
        var blocks = SyntheticDds.Repeat(SyntheticDds.SolidDxt1(color)[128..], 16 * 16);
        var (fetch, payload) = SyntheticOblivionXboxTexture.Texture(SyntheticOblivionXboxTexture.Dxt1, 64, 64, blocks);
        return SyntheticOblivionXboxTexture.Xddo(@"textures\marker", fetch, payload);
    }

    private static void WriteArchive(string path, params (string Name, byte[] Bytes)[] entries)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var writer = BsaWriter.CreateWithAutoFlags(entries.Select(static entry => entry.Name),
            compressFiles: false);
        foreach (var (name, bytes) in entries)
        {
            writer.AddFile(name, bytes);
        }
        writer.Write(path);
    }
}
