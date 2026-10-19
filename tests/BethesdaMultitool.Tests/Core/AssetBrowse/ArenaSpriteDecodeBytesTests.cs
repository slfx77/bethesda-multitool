using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Media.Sprite;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The Arena half of the shared sprite route (<c>SpriteRenderPipeline.DecodeBytes</c>, which the
///     asset browser's thumbnail and preview take and <c>sprite render</c> shares through
///     <c>DecodeCore</c>): palette ROUTING by screen, index-0 transparency, ghost shading and the
///     moons' sky entry.
///     <para>
///         Every vector uses two palettes that disagree on the probed index, so a test passes only
///         when the right one is chosen; under the old rule (PAL.COL for everything, index 0 opaque
///         in every .IMG, ghost texels drawn as colors) each of the routed/transparent/ghost
///         vectors fails. The ghost vector also fails under the former row t - 1 shade, and the
///         moon vector wherever entry 4 draws PAL.COL's color.
///     </para>
/// </summary>
public sealed class ArenaSpriteDecodeBytesTests
{
    private const byte Probe = 5;

    private static readonly byte[] Red = [255, 0, 0, 255];
    private static readonly byte[] Green = [0, 255, 0, 255];
    private static readonly byte[] Blue = [0, 0, 255, 255];

    /// <summary>A 776-byte Arena .COL (8-bit components) whose entry <see cref="Probe" /> is the given colour.</summary>
    private static byte[] Col(byte r, byte g, byte b, int index = Probe)
    {
        var file = new byte[Palette.ColFileLength];
        BinaryPrimitives.WriteUInt32LittleEndian(file, Palette.ColFileLength);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(4), Palette.DaggerfallColMagic);
        file[8 + index * 3] = r;
        file[8 + index * 3 + 1] = g;
        file[8 + index * 3 + 2] = b;
        return file;
    }

    /// <summary>
    ///     A headered, uncompressed Arena .IMG; with <paramref name="embedded6Bit" /> it sets flag
    ///     0x0100 and appends that 768-byte 6-bit palette.
    /// </summary>
    private static byte[] Img(int width, int height, byte[] pixels, byte[]? embedded6Bit = null)
    {
        var header = new byte[12];
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(4), (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(6), (ushort)height);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(8), (ushort)(embedded6Bit is null ? 0x0000 : 0x0100));
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(10), (ushort)pixels.Length);
        return [.. header, .. pixels, .. embedded6Bit ?? []];
    }

    /// <summary>A 6-bit palette block whose entry <see cref="Probe" /> is the given colour.</summary>
    private static byte[] Vga(byte r, byte g, byte b)
    {
        var rgb = new byte[Palette.RgbByteCount];
        rgb[Probe * 3] = r;
        rgb[Probe * 3 + 1] = g;
        rgb[Probe * 3 + 2] = b;
        return rgb;
    }

    /// <summary>A one-frame, 8-bit, one-row .CFA holding exactly <paramref name="indices" />.</summary>
    private static byte[] Cfa(params byte[] indices)
    {
        const int headerSize = 76;
        var file = new byte[headerSize];
        BinaryPrimitives.WriteUInt16LittleEndian(file, (ushort)indices.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(2), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(4), (ushort)indices.Length);
        file[10] = 8;
        file[11] = 1;
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(12), headerSize);

        // One RLE literal packet: control n - 1, then the n bytes.
        return [.. file, (byte)(indices.Length - 1), .. indices];
    }

    /// <summary>A one-frame, one-row .DFA holding exactly <paramref name="indices" />.</summary>
    private static byte[] Dfa(params byte[] indices)
    {
        var header = new byte[12];
        BinaryPrimitives.WriteUInt16LittleEndian(header, 1);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(6), (ushort)indices.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(8), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(10), (ushort)(indices.Length + 1));

        // The first frame is one RLE literal packet: control n - 1, then the n bytes.
        return [.. header, (byte)(indices.Length - 1), .. indices];
    }

    private static SpriteRenderPipeline.PaletteLookup Lookup(Dictionary<string, byte[]> files, List<string>? asked = null)
    {
        return name =>
        {
            asked?.Add(name);
            return files.TryGetValue(name.ToUpperInvariant(), out var bytes) ? bytes : null;
        };
    }

    private static byte[] Pixel(SpriteRenderPipeline.DecodedFrames decoded, int pixel, int frame = 0)
    {
        var pixels = decoded.Frames[frame].Texture.Pixels;
        return pixels.AsSpan(pixel * 4, 4).ToArray();
    }

    // ---- transparency -------------------------------------------------------------------------

    [Fact]
    public void HeaderedImg_IndexZeroIsTransparent()
    {
        // A wilderness flat (NOAK1.IMG, NGRAVE1.IMG, NBOULDR1.IMG are all headered, no palette).
        var decoded = SpriteRenderPipeline.DecodeBytes(
            Img(2, 1, [0, Probe]), "NOAK1.IMG", Lookup(new() { ["PAL.COL"] = Col(255, 0, 0) }));

        Assert.Equal(0, Pixel(decoded, 0)[3]);
        Assert.Equal(Red, Pixel(decoded, 1));
    }

    [Fact]
    public void WallTexture_IndexZeroStaysOpaque()
    {
        // Any 4096-byte .IMG is a headerless 64x64 surface texture; it does not use 0 as background.
        var wall = new byte[64 * 64];
        wall[1] = Probe;
        var decoded = SpriteRenderPipeline.DecodeBytes(wall, "WALL01.IMG", Lookup(new() { ["PAL.COL"] = Col(255, 0, 0) }));

        Assert.Equal(new byte[] { 0, 0, 0, 255 }, Pixel(decoded, 0));
        Assert.Equal(Red, Pixel(decoded, 1));
    }

    [Fact]
    public void SetTile_IndexZeroStaysOpaque()
    {
        var decoded = SpriteRenderPipeline.DecodeBytes(
            new byte[64 * 64], "TILES.SET", Lookup(new() { ["PAL.COL"] = Col(255, 0, 0) }));

        Assert.Equal(255, Pixel(decoded, 0)[3]);
    }

    [Fact]
    public void HasHeader_SeparatesHeaderedArtFromHeaderlessForms()
    {
        Assert.True(ArenaImgDecoder.Decode(Img(1, 1, [0]), "FLAT.IMG").HasHeader);
        Assert.False(ArenaImgDecoder.Decode(new byte[64 * 64], "WALL.IMG").HasHeader);
        Assert.False(ArenaImgDecoder.Decode(new byte[64 * 64], "TILES.SET").HasHeader);
        Assert.False(ArenaImgDecoder.Decode(new byte[8 * 8], "VILLAGE.IMG").HasHeader);
    }

    // ---- palette routing ----------------------------------------------------------------------

    [Fact]
    public void CharacterSheetArt_IsLitByCharshtCol()
    {
        var asked = new List<string>();
        var decoded = SpriteRenderPipeline.DecodeBytes(
            Img(2, 1, [0, Probe]), "FPANTS.IMG",
            Lookup(new() { ["PAL.COL"] = Col(255, 0, 0), ["CHARSHT.COL"] = Col(0, 255, 0) }, asked));

        Assert.Equal(Green, Pixel(decoded, 1));
        Assert.Equal("CHARSHT.COL", decoded.PaletteSource);
        Assert.Equal("CHARSHT.COL", asked[0]);
    }

    [Fact]
    public void InGameArt_IsStillLitByPalCol()
    {
        // The control for the vector above: same bytes, unrouted name, same two palettes.
        var decoded = SpriteRenderPipeline.DecodeBytes(
            Img(2, 1, [0, Probe]), "NOAK1.IMG",
            Lookup(new() { ["PAL.COL"] = Col(255, 0, 0), ["CHARSHT.COL"] = Col(0, 255, 0) }));

        Assert.Equal(Red, Pixel(decoded, 1));
        Assert.Equal("PAL.COL", decoded.PaletteSource);
    }

    [Fact]
    public void SpellmakerForm_BorrowsTheEmbeddedPaletteOfSpellmkrImg()
    {
        var decoded = SpriteRenderPipeline.DecodeBytes(
            Img(2, 1, [0, Probe]), "FORM1.IMG",
            Lookup(new()
            {
                ["PAL.COL"] = Col(255, 0, 0),
                ["SPELLMKR.IMG"] = Img(1, 1, [0], Vga(0, 0, 63))
            }));

        Assert.Equal(Blue, Pixel(decoded, 1));
        Assert.Equal("SPELLMKR.IMG", decoded.PaletteSource);
    }

    [Fact]
    public void ScrollPage_SkipsAPaletteSourceWithoutAPalette_AndTakesTheFallback()
    {
        // The archive copy of SCROLL03.IMG has no embedded palette; HISTORY.IMG carries the same one.
        var decoded = SpriteRenderPipeline.DecodeBytes(
            Img(2, 1, [0, Probe]), "INTRO01.IMG",
            Lookup(new()
            {
                ["PAL.COL"] = Col(255, 0, 0),
                ["SCROLL03.IMG"] = Img(1, 1, [0]),
                ["HISTORY.IMG"] = Img(1, 1, [0], Vga(0, 0, 63))
            }));

        Assert.Equal(Blue, Pixel(decoded, 1));
        Assert.Equal("HISTORY.IMG", decoded.PaletteSource);
    }

    [Fact]
    public void ScrollPage_PrefersThePatchedScroll03WhenItCarriesThePalette()
    {
        var decoded = SpriteRenderPipeline.DecodeBytes(
            Img(2, 1, [0, Probe]), "INTRO01.IMG",
            Lookup(new()
            {
                ["PAL.COL"] = Col(255, 0, 0),
                ["SCROLL03.IMG"] = Img(1, 1, [0], Vga(0, 63, 0)),
                ["HISTORY.IMG"] = Img(1, 1, [0], Vga(0, 0, 63))
            }));

        Assert.Equal(Green, Pixel(decoded, 1));
        Assert.Equal("SCROLL03.IMG", decoded.PaletteSource);
    }

    [Fact]
    public void RoutedPaletteMissing_FallsBackToPalCol()
    {
        var decoded = SpriteRenderPipeline.DecodeBytes(
            Img(2, 1, [0, Probe]), "FPANTS.IMG", Lookup(new() { ["PAL.COL"] = Col(255, 0, 0) }));

        Assert.Equal(Red, Pixel(decoded, 1));
        Assert.Equal("PAL.COL", decoded.PaletteSource);
    }

    [Fact]
    public void EmbeddedPalette_StillWinsOverAnyRoute()
    {
        var decoded = SpriteRenderPipeline.DecodeBytes(
            Img(2, 1, [0, Probe], Vga(0, 0, 63)), "FPANTS.IMG",
            Lookup(new() { ["PAL.COL"] = Col(255, 0, 0), ["CHARSHT.COL"] = Col(0, 255, 0) }));

        Assert.Equal(Blue, Pixel(decoded, 1));
        Assert.Equal("embedded", decoded.PaletteSource);
    }

    // ---- ghosts -------------------------------------------------------------------------------

    [Fact]
    public void GhostCfa_TexelTShadesAtRowT_13DrawsTheFogColor_And14DrawsEntry158()
    {
        var pal = Col(255, 0, 0, 1);
        pal[8 + 0x70 * 3] = 15;
        pal[8 + 0x70 * 3 + 1] = 15;
        pal[8 + 0x70 * 3 + 2] = 27;
        pal[8 + 158 * 3] = 225;
        pal[8 + 158 * 3 + 1] = 2;
        pal[8 + 158 * 3 + 2] = 2;

        var decoded = SpriteRenderPipeline.DecodeBytes(
            Cfa(0, 1, 12, 13, 14), "GHOST1.CFA", Lookup(new() { ["PAL.COL"] = pal }));

        Assert.Equal(0, Pixel(decoded, 0)[3]);

        // Texel t is light row t (ACD.EXE 0000:9546): texel 1 darkens, where the former row t - 1
        // rule drew it at row 0's opacity, 0.
        Assert.Equal(new byte[] { 0, 0, 0, 14 }, Pixel(decoded, 1));
        Assert.Equal(new byte[] { 0, 0, 0, 156 }, Pixel(decoded, 2));

        // Texel 13 is the silhouette: PAL.COL's fog color 0x70, opaque.
        Assert.Equal(new byte[] { 15, 15, 27, 255 }, Pixel(decoded, 3));
        Assert.Equal(new byte[] { 225, 2, 2, 255 }, Pixel(decoded, 4));
        Assert.StartsWith("PAL.COL", decoded.PaletteSource, StringComparison.Ordinal);
        Assert.Contains("NORMAL.LGT rows 1-12", decoded.PaletteSource, StringComparison.Ordinal);
    }

    [Fact]
    public void OrdinaryCfa_DrawsLowTexelsAsColours()
    {
        // One texel above 15 makes it an ordinary creature: texel 1 is PAL.COL entry 1, opaque.
        var decoded = SpriteRenderPipeline.DecodeBytes(
            Cfa(0, 1, 20), "GOBLIN1.CFA", Lookup(new() { ["PAL.COL"] = Col(255, 0, 0, 1) }));

        Assert.Equal(Red, Pixel(decoded, 1));
        Assert.Equal("PAL.COL", decoded.PaletteSource);
    }

    // ---- moons --------------------------------------------------------------------------------

    /// <summary>A PAL.COL whose entry 4 is the retail red (170, 0, 0) and entry <see cref="Probe" /> green.</summary>
    private static byte[] MoonPalette()
    {
        var pal = Col(0, 255, 0);
        pal[8 + ArenaSkySprites.MoonSkyEntry * 3] = 170;
        return pal;
    }

    [Fact]
    public void Moon_DrawsItsSkyEntryAsTheNightSky_AndEveryOtherIndexFromPalCol()
    {
        var decoded = SpriteRenderPipeline.DecodeBytes(
            Dfa(0, ArenaSkySprites.MoonSkyEntry, Probe), "MOON01.DFA", Lookup(new() { ["PAL.COL"] = MoonPalette() }));

        Assert.Equal(0, Pixel(decoded, 0)[3]);
        Assert.Equal(new byte[] { 0, 0, 34, 255 }, Pixel(decoded, 1));
        Assert.Equal(Green, Pixel(decoded, 2));
        Assert.StartsWith("PAL.COL", decoded.PaletteSource, StringComparison.Ordinal);
        Assert.Contains("DAYTIME.COL", decoded.PaletteSource, StringComparison.Ordinal);
    }

    [Fact]
    public void OtherDfa_KeepsPalColsEntry4()
    {
        // The control for the vector above: the same bytes under a name that is not a moon.
        var decoded = SpriteRenderPipeline.DecodeBytes(
            Dfa(0, ArenaSkySprites.MoonSkyEntry, Probe), "LAMP1.DFA", Lookup(new() { ["PAL.COL"] = MoonPalette() }));

        Assert.Equal(new byte[] { 170, 0, 0, 255 }, Pixel(decoded, 1));
        Assert.Equal("PAL.COL", decoded.PaletteSource);
    }

    [Fact]
    public void Moon_KeepsTheScreenPaletteSelector_WhereAGhostHasNone()
    {
        var files = new Dictionary<string, byte[]> { ["PAL.COL"] = MoonPalette() };

        var moon = SpriteRenderPipeline.DecodeBytes(Dfa(0, 4), "MOON02.DFA", Lookup(files), includePaletteChoices: true);
        var ghost = SpriteRenderPipeline.DecodeBytes(Cfa(0, 1), "GHOST1.CFA", Lookup(files), includePaletteChoices: true);

        Assert.NotNull(moon.PaletteChoices);
        Assert.Equal("PAL.COL", Assert.Single(moon.PaletteChoices));
        Assert.NotNull(ghost.PaletteChoices);
        Assert.Empty(ghost.PaletteChoices);
    }
}
