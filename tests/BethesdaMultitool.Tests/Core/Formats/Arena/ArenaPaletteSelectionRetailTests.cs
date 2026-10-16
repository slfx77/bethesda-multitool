using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Media.Sprite;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>
///     Bounded v1.07 palette-routing gate: named sprites and independent palette-byte expectations.
///     This tests routing/selection, not independent correctness of the existing pixel codecs.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class ArenaPaletteSelectionRetailTests
{
    private static readonly string[] ProvinceSources =
    ["HIGHROCK.IMG", "HAMERFEL.IMG", "SKYRIM.IMG", "MOROWIND.IMG", "SUMERSET.IMG", "VALNWOOD.IMG", "ELSWEYR.IMG", "BLAKMRSH.IMG"];

    [Theory]
    [InlineData("CITY.IMG", 139)]
    [InlineData("TOWN.IMG", 58)]
    [InlineData("VILLAGE.IMG", 43)]
    [InlineData("DUNGEON.IMG", 81)]
    public void ProvinceIcons_UseTheMapPaletteAndRejectPalCol(string name, int expectedOpaque)
    {
        using var data = Retail.Open();
        var indices = data.Require(name); // These four named IMG files are raw, headerless index planes.
        var expected = EmbeddedRgb8(data.Require("HIGHROCK.IMG"));
        var world = data.Require("PAL.COL").AsSpan(8, 768).ToArray();
        var decoded = data.Decode(name);
        Assert.Equal("HIGHROCK.IMG", decoded.PaletteSource);
        CheckPixels(indices, Assert.Single(decoded.Frames).Texture.Pixels, expected);
        Assert.Equal(expectedOpaque, indices.Count(index => index != 0));
        Assert.Equal(expectedOpaque, indices.Count(index => index != 0 && !RgbEquals(expected, world, index)));
        foreach (var province in ProvinceSources.Append("IMPERIAL.IMG"))
        {
            var other = EmbeddedRgb8(data.Require(province));
            Assert.All(indices.Where(index => index != 0), index => Assert.True(RgbEquals(expected, other, index)));
        }
    }

    [Fact]
    public void Staff_AllEightFramesUseTheirOwnProvincePalette()
    {
        using var data = Retail.Open();
        var indexed = ArenaCifDecoder.Decode(data.Require("STAFDUNG.CIF"), "STAFDUNG.CIF");
        var decoded = data.Decode("STAFDUNG.CIF");
        Assert.Equal(8, indexed.Count);
        Assert.Equal(8, decoded.Frames.Count);
        for (var i = 0; i < 8; i++)
        {
            Assert.Equal(ProvinceSources[i], decoded.Frames[i].PaletteSource);
            var expected = EmbeddedRgb8(data.Require(ProvinceSources[i]));
            CheckPixels(indexed[i].Indices, decoded.Frames[i].Texture.Pixels, expected);
            var wrong = data.Require("PAL.COL").AsSpan(8, 768).ToArray();
            Assert.Contains(indexed[i].Indices, index => index != 0 && !RgbEquals(expected, wrong, index));
        }
    }

    [Theory]
    [InlineData("MAPBLINK.CIF", 4)]
    [InlineData("MAPOUT.CIF", 4)]
    [InlineData("OUTPROV.CIF", 9)]
    public void WorldMapMarkers_UseTamrielMnu(string name, int expectedFrames)
    {
        using var data = Retail.Open();
        var indexed = ArenaCifDecoder.Decode(data.Require(name), name);
        var decoded = data.Decode(name);
        Assert.Equal(expectedFrames, indexed.Count);
        Assert.Equal(expectedFrames, decoded.Frames.Count);
        var expected = EmbeddedRgb8(data.Require("TAMRIEL.MNU"));
        for (var i = 0; i < expectedFrames; i++)
        {
            Assert.Equal("TAMRIEL.MNU", decoded.Frames[i].PaletteSource);
            CheckPixels(indexed[i].Indices, decoded.Frames[i].Texture.Pixels, expected);
        }
    }

    [Fact]
    public void Pointer_UsesAutomapAndAllOpaquePixelsRejectPalCol()
    {
        using var data = Retail.Open();
        var indices = Assert.Single(ArenaImgDecoder.Decode(data.Require("POINTER.IMG"), "POINTER.IMG").Images).Indices;
        var expected = EmbeddedRgb8(data.Require("AUTOMAP.IMG"));
        var world = data.Require("PAL.COL").AsSpan(8, 768).ToArray();
        var decoded = data.Decode("POINTER.IMG");
        Assert.Equal("AUTOMAP.IMG", decoded.PaletteSource);
        CheckPixels(indices, Assert.Single(decoded.Frames).Texture.Pixels, expected);
        Assert.Equal(355, indices.Count(index => index != 0 && !RgbEquals(expected, world, index)));
    }

    [Theory]
    [InlineData("LOGBOOK.IMG")]
    [InlineData("MENU.IMG")]
    [InlineData("TAMRIEL.MNU")]
    public void Cursor_ExplicitScreenSourcesChangeColoursWithoutClaimingScreenVisibility(string source)
    {
        using var data = Retail.Open();
        var indices = data.Require("ARENARW.IMG");
        Assert.Equal(256, indices.Length);
        var selected = data.Decode("ARENARW.IMG", source);
        var automatic = data.Decode("ARENARW.IMG");
        CheckPixels(indices, Assert.Single(selected.Frames).Texture.Pixels, EmbeddedRgb8(data.Require(source)));
        Assert.Equal(source, selected.PaletteSource);
        Assert.Equal("PAL.COL", automatic.PaletteSource);
        Assert.NotEqual(automatic.Frames[0].Texture.Pixels, selected.Frames[0].Texture.Pixels);
    }

    [Fact]
    public void LooseScrollPalette_WinsOnCliAndBrowserRoutes()
    {
        using var data = Retail.Open();
        Assert.True(File.Exists(Path.Combine(data.Root, "SCROLL03.IMG")), "This gate requires the patched loose SCROLL03.IMG.");
        var cli = SpriteRenderPipeline.Decode(data.ArchivePath, "INTRO01.IMG", game: ClassicSpriteGame.Arena);
        var browser = data.Decode("INTRO01.IMG");
        Assert.Equal(Path.Combine(data.Root, "SCROLL03.IMG"), cli.PaletteSource);
        Assert.Equal("SCROLL03.IMG", browser.PaletteSource);
        Assert.Equal(browser.Frames[0].Texture.Pixels, cli.Frames[0].Texture.Pixels);
    }

    private static bool RgbEquals(byte[] a, byte[] b, byte index) => a.AsSpan(index * 3, 3).SequenceEqual(b.AsSpan(index * 3, 3));

    // Expected palette bytes are located independently of ArenaPaletteRouting/ReadEmbeddedPalette.
    // The suite explicitly pins the display policy already used by BMT: clamped VGA bit replication.
    private static byte[] EmbeddedRgb8(byte[] image)
    {
        Assert.True(image.Length >= 12);
        Assert.NotEqual(0, BinaryPrimitives.ReadUInt16LittleEndian(image.AsSpan(8)) & 0x100);
        var offset = 12 + BinaryPrimitives.ReadUInt16LittleEndian(image.AsSpan(10));
        Assert.True(offset + 768 <= image.Length);
        return image.AsSpan(offset, 768).ToArray().Select(value =>
        {
            var clamped = Math.Min(value, (byte)63);
            return (byte)((clamped << 2) | (clamped >> 4));
        }).ToArray();
    }

    private static void CheckPixels(byte[] indices, byte[] rgba, byte[] rgb)
    {
        Assert.Equal(indices.Length * 4, rgba.Length);
        var compared = 0;
        for (var i = 0; i < indices.Length; i++)
        {
            if (indices[i] == 0) continue;
            Assert.Equal(rgb.AsSpan(indices[i] * 3, 3).ToArray(), rgba.AsSpan(i * 4, 3).ToArray());
            Assert.Equal(255, rgba[i * 4 + 3]);
            compared++;
        }
        Assert.True(compared > 0);
    }

    private sealed class Retail : IDisposable
    {
        private readonly ArchiveReader _archive;
        public string Root { get; }
        public string ArchivePath => Path.Combine(Root, "GLOBAL.BSA");
        private Retail(string root)
        {
            Root = root;
            using (var stream = File.OpenRead(ArchivePath))
                Assert.Equal("345385c1565d9ca73e2d59d71a422498135485e2d01d4df66355ed804209042d", Convert.ToHexStringLower(SHA256.HashData(stream)));
            _archive = ArchiveReader.Open(ArchivePath);
        }
        public static Retail Open()
        {
            BucketBTestGuard.SkipUnlessEnabled();
            var root = RealAssetPaths.Classics.Arena();
            Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Elder Scrolls: Arena"));
            return new Retail(root);
        }
        public byte[]? Read(string name) => File.Exists(Path.Combine(Root, name))
            ? File.ReadAllBytes(Path.Combine(Root, name)) : _archive.ReadFile(name);
        public byte[] Require(string name) => Read(name) ?? throw new FileNotFoundException(name);
        public SpriteRenderPipeline.DecodedFrames Decode(string name, string? selected = null) =>
            SpriteRenderPipeline.DecodeBytes(Require(name), name, Read, game: ClassicSpriteGame.Arena, arenaPaletteSource: selected);
        public void Dispose() => _archive.Dispose();
    }
}
