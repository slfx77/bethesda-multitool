using BethesdaMultitool.Core.Formats.Bsa.Index;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Media.Sprite;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Battlespire;

/// <summary>
///     The one decision point for a Battlespire BSI image's display palette (<see cref="BsiDisplayPalette" />) and every
///     path routed through it, on a synthetic image whose <c>HICL</c> and <c>CMAP</c> hold THE SAME COLOURS IN DIFFERENT
///     ORDERS, as the retail chunks do (measured 2026-10-08): HICL word <c>k</c> is the x555 colour (R, G, B) =
///     (<c>k % 32</c>, <c>31 - k % 32</c>, <c>(k / 4) % 32</c>) shifted left one bit, and CMAP entry <c>i</c> is the 6-bit
///     form (each 5-bit value times 2) of HICL word <c>127 - i / 2</c>'s colour. The frame's texels are 0, 2, 200 and 254,
///     the last two above 127, which read words 100 and 127.
///     <para>
///         The expected pixels are pinned literals computed independently of BMT (receipt <c>h07_expected.json</c>,
///         TestOutput/battlespire-hicl-palette-20261008, written from the rule: texel <c>t</c> is word <c>t &gt;&gt; 1</c>
///         shifted right one bit, read x555, each channel widened by <c>(v &lt;&lt; 3) | (v &gt;&gt; 2)</c>). The control
///         on every route is the CMAP reading of the same texels, which differs on all four.
///     </para>
/// </summary>
public sealed class BsiDisplayPaletteTests : IDisposable
{
    /// <summary>Texels 0, 2, 200 and 254 as the staged rule draws them: RGBA from HICL words 0, 1, 100 and 127.</summary>
    private static readonly byte[] HiclPixels = [0, 255, 0, 255, 8, 247, 0, 255, 33, 222, 206, 255, 255, 0, 255, 255];

    /// <summary>The same texels through the CMAP (6-bit bit replication of entries 0, 2, 200 and 254): the control.</summary>
    private static readonly byte[] CmapPixels = [251, 0, 251, 255, 243, 8, 251, 255, 219, 32, 48, 255, 0, 251, 0, 255];

    private static readonly byte[] Texels = [0, 2, 200, 254];

    /// <summary>The tables an HICL palette keeps beside its entries: the CMAP and the HTBL light ramp.</summary>
    private static readonly string[] HiclAuxiliaryTables = ["CMAP", "HTBL"];

    /// <summary>The table a CMAP fallback palette keeps: the HTBL light ramp.</summary>
    private static readonly string[] CmapFallbackAuxiliaryTables = ["HTBL"];

    private readonly ClassicContainerFixture _fixture = new();
    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-bsi-display-palette-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        _fixture.Dispose();
        Directory.Delete(_directory, true);
    }

    [Fact]
    public void TheDisplayPalette_IsTheHiclInTheGamesOrder_AndTheCmapReadingIsAnotherPicture()
    {
        var image = Assert.Single(BsiFile.Parse(Bsi(HighColor(), ColorMap(), LightRamp()), "WALL35.BSI").Images);

        Assert.Equal(BsiDisplayPaletteSource.HighColor, BsiDisplayPalette.SourceOf(image));
        Assert.Same(image.HighColor, image.DisplayPalette);
        Assert.Equal(HiclPixels, Rgba(image.DisplayPalette!, Texels));

        // Control: the CMAP holds the same colours in another order, so reading it draws other pixels on every texel.
        var cmap = Rgba(image.ColorMap!, Texels);
        Assert.Equal(CmapPixels, cmap);
        Assert.All(Enumerable.Range(0, Texels.Length),
            i => Assert.NotEqual(HiclPixels.AsSpan(i * 4, 3).ToArray(), cmap.AsSpan(i * 4, 3).ToArray()));
    }

    [Fact]
    public void AnOddSlot_RepeatsTheEvenSlotBelowIt()
    {
        var palette = Assert.Single(BsiFile.Parse(Bsi(HighColor(), ColorMap(), null), "WALL35.BSI").Images).DisplayPalette!;

        Assert.Equal((33, 222, 206, 255), AsInts(palette.GetEntry(201)));
        Assert.All(Enumerable.Range(0, 128), k => Assert.Equal(palette.GetEntry(2 * k), palette.GetEntry(2 * k + 1)));

        // Control: the slots are not all one colour, so the equality above is not vacuous.
        Assert.NotEqual(palette.GetEntry(0), palette.GetEntry(2));
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(1, 8, 8)]
    [InlineData(30, 247, 240)]
    [InlineData(31, 255, 248)]
    public void Widen5_IsBitReplication_NotAPlainShift(int value, int expected, int plainShift)
    {
        Assert.Equal(expected, BsiDisplayPalette.Widen5(value));

        // Control: a plain << 3 agrees only where the top two bits are clear.
        Assert.Equal(plainShift, (value << 3) & 0xFF);
        Assert.Equal(value < 4, expected == plainShift);
    }

    [Fact]
    public void Widen5_RefusesAValueOutsideFiveBits()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => BsiDisplayPalette.Widen5(32));
        Assert.Throws<ArgumentOutOfRangeException>(() => BsiDisplayPalette.Widen5(-1));
    }

    [Theory]
    [InlineData(0x0000, 0, 0, 0)]
    [InlineData(0x7FFF, 255, 255, 255)]
    [InlineData(0x7C00, 255, 0, 0)]
    [InlineData(0x03E0, 0, 255, 0)]
    [InlineData(0x001F, 0, 0, 255)]
    [InlineData(0x3FFF, 123, 255, 255)]
    [InlineData(0x4210, 132, 132, 132)]
    public void ExpandX555_ReadsRedFromBits10To14(int color15, int r, int g, int b)
    {
        Assert.Equal(((byte)r, (byte)g, (byte)b), BsiDisplayPalette.ExpandX555(color15));
    }

    [Fact]
    public void WithoutAnHicl_TheCmapIsTheFallback_AndWithNeitherThereIsNoPalette()
    {
        var noHicl = Assert.Single(BsiFile.Parse(Bsi(null, ColorMap(), null), "WHITE.BSI").Images);
        Assert.Equal(BsiDisplayPaletteSource.ColorMap, BsiDisplayPalette.SourceOf(noHicl));
        Assert.Same(noHicl.ColorMap, noHicl.DisplayPalette);
        Assert.Equal(CmapPixels, Rgba(noHicl.DisplayPalette!, Texels));

        // An HICL of the wrong length reads as absent, as the parser has always read it.
        var shortHicl = Assert.Single(BsiFile.Parse(Bsi(HighColor()[..254], ColorMap(), null), "WHITE.BSI").Images);
        Assert.Equal(BsiDisplayPaletteSource.ColorMap, BsiDisplayPalette.SourceOf(shortHicl));

        var neither = Assert.Single(BsiFile.Parse(Bsi(null, null, null), "BLANK.BSI").Images);
        Assert.Equal(BsiDisplayPaletteSource.None, BsiDisplayPalette.SourceOf(neither));
        Assert.Null(neither.DisplayPalette);

        // The header-only view decides the same way.
        Assert.Equal(BsiDisplayPaletteSource.ColorMap,
            BsiDisplayPalette.SourceOf(Assert.Single(BsiFile.ReadHeaders(Bsi(null, ColorMap(), null), "W.BSI").Images)));
        Assert.Equal(BsiDisplayPaletteSource.HighColor,
            BsiDisplayPalette.SourceOf(Assert.Single(BsiFile.ReadHeaders(Bsi(HighColor(), ColorMap(), null), "W.BSI").Images)));
    }

    [Fact]
    public void SpriteRender_DrawsTheHiclOrder()
    {
        var frames = SpriteRenderPipeline.DecodeBytes(Bsi(HighColor(), ColorMap(), LightRamp()), "WALL35.BSI",
            static _ => null);

        Assert.Equal(HiclPixels, Assert.Single(frames.Frames).Texture.Pixels);
        Assert.NotEqual(CmapPixels, Assert.Single(frames.Frames).Texture.Pixels);
    }

    [Fact]
    public void TheMeshTextureResolver_AndTheFlatSource_DrawTheHiclOrder()
    {
        var bsi = Bsi(HighColor(), ColorMap(), LightRamp());
        File.Copy(_fixture.WriteNamedBsa(("WALL35.BSI", bsi, false)), Path.Combine(_directory, "BSI.BSA"), true);

        // wall35 = 0xC4EBA5BD in GAME.EXE's base-40 key.
        using var textures = BattlespireTextureResolver.Open(ArchiveReader.Opener, _directory);
        var texture = textures.ResolveDecoded(0xC4EB, 0xA5BD);
        Assert.NotNull(texture);
        Assert.Equal(HiclPixels, texture.Pixels);

        using var flats = BattlespireFlatSpriteSource.Open(ArchiveReader.Opener, _directory);
        var flat = flats.ResolveDecoded(Bs6FlatBillboard.FlatTextureArchive, flats.Register("wall35"));
        Assert.NotNull(flat);
        Assert.Equal(HiclPixels, flat.Pixels);
        Assert.NotEqual(CmapPixels, flat.Pixels);
    }

    [Fact]
    public void TheModelPalette_IsTheHiclAsX555_WithTheCmapAndTheHtblAsTables()
    {
        var hicl = HighColor();
        var cmap = ColorMap();
        var ramp = LightRamp();
        var palette = ModelPalette(Bsi(hicl, cmap, ramp));

        Assert.Equal((ScenePaletteEncoding.X555, XnGineModelPalettes.BsiContainer), (palette.Encoding, palette.Container));
        Assert.Equal(hicl, palette.OriginalContent.ToArray());
        Assert.Equal((BsiDisplayPalette.HighColorRuleId, SceneValueProvenance.Assumed),
            (palette.ExpansionRule.Id, palette.ExpansionRule.Provenance));
        Assert.Equal("image:0:HICL", palette.Location!.ElementIdentity);
        Assert.Equal(HiclPixels, Texels.SelectMany(t => Entry(palette.Entries[t])).ToArray());
        Assert.Equal(HiclAuxiliaryTables, palette.AuxiliaryTables.Select(static t => t.Name).ToArray());
        Assert.Equal(cmap, palette.AuxiliaryTables[0].CopyContent());
        Assert.Equal(XnGineModelPalettes.ColorMapEncoding, palette.AuxiliaryTables[0].Encoding);
        Assert.Equal(XnGineModelPalettes.ColorMapTableRuleId, palette.AuxiliaryTables[0].Interpretation!.Id);
        Assert.Equal(ramp, palette.AuxiliaryTables[1].CopyContent());

        // Control: an image without an HICL takes its CMAP, Vga6, with no CMAP table beside it.
        var fallback = ModelPalette(Bsi(null, cmap, ramp));
        Assert.Equal(ScenePaletteEncoding.Vga6, fallback.Encoding);
        Assert.Equal(cmap, fallback.OriginalContent.ToArray());
        Assert.Equal(XnGineModelPalettes.Vga6RuleId, fallback.ExpansionRule.Id);
        Assert.Equal("image:0:CMAP", fallback.Location!.ElementIdentity);
        Assert.Equal(CmapPixels, Texels.SelectMany(t => Entry(fallback.Entries[t])).ToArray());
        Assert.Equal(CmapFallbackAuxiliaryTables, fallback.AuxiliaryTables.Select(static t => t.Name).ToArray());
    }

    /// <summary>HICL word k: the x555 colour (k % 32, 31 - k % 32, (k / 4) % 32) shifted left one bit, little-endian.</summary>
    private static byte[] HighColor()
    {
        var chunk = new byte[256];
        for (var k = 0; k < 128; k++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(chunk.AsSpan(2 * k), (ushort)(Color15(k) << 1));
        }

        return chunk;
    }

    /// <summary>
    ///     CMAP entry i: HICL word 127 - i / 2's colour, each 5-bit channel times 2 (so CMAP &gt;&gt; 1 is that colour).
    /// </summary>
    private static byte[] ColorMap()
    {
        var map = new byte[768];
        for (var i = 0; i < 256; i++)
        {
            var color = Color15(127 - i / 2);
            map[i * 3] = (byte)(((color >> 10) & 31) * 2);
            map[i * 3 + 1] = (byte)(((color >> 5) & 31) * 2);
            map[i * 3 + 2] = (byte)((color & 31) * 2);
        }

        return map;
    }

    /// <summary>An 8,192-byte HTBL of arbitrary words: tables are retained, never applied.</summary>
    private static byte[] LightRamp()
    {
        return Enumerable.Range(0, 8192).Select(static i => (byte)(i * 11)).ToArray();
    }

    private static int Color15(int k)
    {
        return ((k % 32) << 10) | ((31 - k % 32) << 5) | ((k / 4) % 32);
    }

    /// <summary>
    ///     One 4 x 1 image of the texels 0, 2, 200 and 254: BHDR, then HICL, HTBL and CMAP when given (a null chunk is
    ///     left out), then DATA and END. Chunk lengths are big-endian, as the format stores them.
    /// </summary>
    private static byte[] Bsi(byte[]? highColor, byte[]? colorMap, byte[]? lightRamp)
    {
        var header = new byte[26];
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(4), 4);
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(6), 1);
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(14), 1);
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(22), 256);
        using var stream = new MemoryStream();
        Chunk(stream, "BHDR", header);
        if (highColor is not null)
        {
            Chunk(stream, "HICL", highColor);
        }

        if (lightRamp is not null)
        {
            Chunk(stream, "HTBL", lightRamp);
        }

        if (colorMap is not null)
        {
            Chunk(stream, "CMAP", colorMap);
        }

        Chunk(stream, "DATA", Texels);
        Chunk(stream, "END ", []);
        return stream.ToArray();
    }

    private static void Chunk(Stream stream, string tag, byte[] payload)
    {
        var header = new byte[8];
        Encoding.ASCII.GetBytes(tag, header.AsSpan(0, 4));
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4), (uint)payload.Length);
        stream.Write(header);
        stream.Write(payload);
    }

    private static ScenePalette ModelPalette(byte[] bytes)
    {
        var header = Assert.Single(BsiFile.ReadHeaders(bytes, "WALL35.BSI").Images);
        var source = new InMemoryAssetSource();
        var item = new ModelSourceItem(source, source.Add("gamedata/WALL35.BSI", bytes));
        var file = new XnGineCompanionFile("WALL35.BSI", item, bytes, Convert.ToHexStringLower(SHA256.HashData(bytes)));
        var palettes = new XnGineModelPalettes();
        Assert.Equal(0, palettes.AddBsi(file, header, out var reason));
        Assert.Null(reason);
        return Assert.Single(palettes.Palettes);
    }

    private static byte[] Rgba(Palette palette, IEnumerable<byte> texels)
    {
        return texels.SelectMany(t =>
        {
            var (r, g, b, a) = palette.GetEntry(t);
            return new[] { r, g, b, a };
        }).ToArray();
    }

    private static byte[] Entry(ScenePaletteEntry entry)
    {
        return [entry.R, entry.G, entry.B, entry.A];
    }

    private static (int, int, int, int) AsInts((byte R, byte G, byte B, byte A) entry)
    {
        return (entry.R, entry.G, entry.B, entry.A);
    }
}
