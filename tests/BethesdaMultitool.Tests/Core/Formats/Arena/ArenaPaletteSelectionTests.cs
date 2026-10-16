using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Media.Sprite;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>Observable colour/source regressions for screen palettes, per-frame routing and explicit selection.</summary>
public sealed class ArenaPaletteSelectionTests : IDisposable
{
    private static readonly string[] ExpectedCatalogChoices = ["PAL.COL", "TAMRIEL.MNU"];
    private readonly string _root = Directory.CreateTempSubdirectory("bmt-palette-").FullName;
    private static readonly string[] Provinces =
    ["HIGHROCK.IMG", "HAMERFEL.IMG", "SKYRIM.IMG", "MOROWIND.IMG", "SUMERSET.IMG", "VALNWOOD.IMG", "ELSWEYR.IMG", "BLAKMRSH.IMG"];

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static byte[] Pixel(SpriteRenderPipeline.DecodedFrames decoded, int frame = 0) =>
        decoded.Frames[frame].Texture.Pixels.AsSpan(4, 4).ToArray();

    private static SpriteRenderPipeline.DecodedFrames Decode(byte[] image, string name,
        Dictionary<string, byte[]> sources, string? selected = null, bool choices = false) =>
        SpriteRenderPipeline.DecodeBytes(image, name, file => sources.GetValueOrDefault(file),
            game: ClassicSpriteGame.Arena, arenaPaletteSource: selected, includePaletteChoices: choices);

    private static Dictionary<string, byte[]> Sources()
    {
        var result = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase) { ["PAL.COL"] = ArenaPaletteFixture.Col(255) };
        for (var i = 0; i < Provinces.Length; i++) result.Add(Provinces[i], ArenaPaletteFixture.Image((byte)(i + 1), embedded: true));
        return result;
    }

    [Theory]
    [InlineData("CITY.IMG", 176)]
    [InlineData("TOWN.IMG", 90)]
    [InlineData("VILLAGE.IMG", 64)]
    [InlineData("DUNGEON.IMG", 112)]
    public void ProvinceIcons_UseAnAvailableMapInsteadOfWorldPal(string name, int size)
    {
        var sources = Sources();
        sources.Remove("HIGHROCK.IMG");
        var decoded = Decode(ArenaPaletteFixture.Raw(size), name, sources);
        Assert.Equal(new byte[] { 8, 0, 0, 255 }, Pixel(decoded));
        Assert.Equal("HAMERFEL.IMG", decoded.PaletteSource);
        Assert.Equal(0, decoded.Frames[0].Texture.Pixels[3]);
    }

    [Theory]
    [InlineData("MAPBLINK.CIF")]
    [InlineData("MAPOUT.CIF")]
    [InlineData("OUTPROV.CIF")]
    public void WorldMapMarkers_LoadTheMnuPalette(string name)
    {
        var sources = Sources();
        sources["TAMRIEL.MNU"] = ArenaPaletteFixture.Image(green6: 63, embedded: true);
        var decoded = Decode(ArenaPaletteFixture.Cif(2), name, sources);
        Assert.Equal(new byte[] { 0, 255, 0, 255 }, Pixel(decoded));
        Assert.All(decoded.Frames, frame => Assert.Equal("TAMRIEL.MNU", frame.PaletteSource));
    }

    [Fact]
    public void AutomapPointer_UsesAutomapPalette()
    {
        var sources = Sources();
        sources["AUTOMAP.IMG"] = ArenaPaletteFixture.Image(blue6: 63, embedded: true);
        var decoded = Decode(ArenaPaletteFixture.Image(), "POINTER.IMG", sources);
        Assert.Equal(new byte[] { 0, 0, 255, 255 }, Pixel(decoded));
        Assert.Equal("AUTOMAP.IMG", decoded.PaletteSource);
    }

    [Fact]
    public void StaffFrames_UseEightDifferentSourcesAndKeepTransparentZero()
    {
        var decoded = Decode(ArenaPaletteFixture.Cif(8), "STAFDUNG.CIF", Sources());
        Assert.Equal(8, decoded.Frames.Count);
        for (var i = 0; i < 8; i++)
        {
            Assert.Equal(new byte[] { (byte)((i + 1) * 4), 0, 0, 255 }, Pixel(decoded, i));
            Assert.Equal(0, decoded.Frames[i].Texture.Pixels[3]);
            Assert.Equal(Provinces[i], decoded.Frames[i].PaletteSource);
            Assert.Contains($"f{i:D2}: {Provinces[i]}", decoded.PaletteSource, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void MissingStaffPalette_ReportsTheFallbackForOnlyThatFrame()
    {
        var sources = Sources();
        sources.Remove("SKYRIM.IMG");
        var decoded = Decode(ArenaPaletteFixture.Cif(8), "STAFDUNG.CIF", sources);
        Assert.Equal("PAL.COL", decoded.Frames[2].PaletteSource);
        Assert.Equal(new byte[] { 255, 0, 0, 255 }, Pixel(decoded, 2));
        Assert.Equal("MOROWIND.IMG", decoded.Frames[3].PaletteSource);
        Assert.Equal(new byte[] { 16, 0, 0, 255 }, Pixel(decoded, 3));
    }

    [Fact]
    public void ExtraStaffFrame_DoesNotInventAnImperialRoute()
    {
        var sources = Sources();
        sources["IMPERIAL.IMG"] = ArenaPaletteFixture.Image(green6: 63, embedded: true);
        var decoded = Decode(ArenaPaletteFixture.Cif(9), "STAFDUNG.CIF", sources);
        Assert.Equal("PAL.COL", decoded.Frames[8].PaletteSource);
        Assert.Equal(new byte[] { 255, 0, 0, 255 }, Pixel(decoded, 8));
    }

    [Fact]
    public void ExplicitScreenSource_AppliesToAllStaffFrames()
    {
        var sources = Sources();
        sources["LOGBOOK.IMG"] = ArenaPaletteFixture.Image(green6: 63, embedded: true);
        var decoded = Decode(ArenaPaletteFixture.Cif(8), "STAFDUNG.CIF", sources, "LOGBOOK.IMG");
        for (var i = 0; i < 8; i++)
        {
            Assert.Equal(new byte[] { 0, 255, 0, 255 }, Pixel(decoded, i));
            Assert.Equal(0, decoded.Frames[i].Texture.Pixels[3]);
            Assert.Equal("LOGBOOK.IMG", decoded.Frames[i].PaletteSource);
        }
    }

    [Fact]
    public void EmbeddedPaletteWinsWithoutReadingTheSelectedSource()
    {
        var decoded = SpriteRenderPipeline.DecodeBytes(ArenaPaletteFixture.Image(blue6: 63, embedded: true),
            "FORM1.IMG", _ => throw new InvalidOperationException("Embedded image must not read companions."),
            arenaPaletteSource: "LOGBOOK.IMG", includePaletteChoices: true);
        Assert.Equal(new byte[] { 0, 0, 255, 255 }, Pixel(decoded));
        Assert.Equal("embedded", decoded.PaletteSource);
        Assert.NotNull(decoded.PaletteChoices);
        Assert.Empty(decoded.PaletteChoices);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void InvalidExplicitSource_DoesNotFallBackToPal(int invalidKind)
    {
        var sources = Sources();
        if (invalidKind == 1) sources["LOGBOOK.IMG"] = [1, 2, 3];
        if (invalidKind == 2) sources["LOGBOOK.IMG"] = ArenaPaletteFixture.Image();
        if (invalidKind == 1)
            Assert.Throws<InvalidDataException>(() => Decode(ArenaPaletteFixture.Image(), "NOAK1.IMG", sources, "LOGBOOK.IMG"));
        else
            Assert.Throws<FileNotFoundException>(() => Decode(ArenaPaletteFixture.Image(), "NOAK1.IMG", sources, "LOGBOOK.IMG"));
    }

    [Fact]
    public void Catalog_IsBoundedAndSkipsMissingMalformedAndPaletteLessSources()
    {
        var asked = new List<string>();
        var sources = new Dictionary<string, byte[]>
        {
            ["PAL.COL"] = ArenaPaletteFixture.Col(255), ["LOGBOOK.IMG"] = [1, 2, 3],
            ["SCROLL03.IMG"] = ArenaPaletteFixture.Image(),
            ["TAMRIEL.MNU"] = ArenaPaletteFixture.Image(green6: 63, embedded: true)
        };
        var decoded = SpriteRenderPipeline.DecodeBytes(ArenaPaletteFixture.Image(), "NOAK1.IMG", name =>
        {
            asked.Add(name);
            return sources.GetValueOrDefault(name);
        }, includePaletteChoices: true);
        Assert.Equal(ExpectedCatalogChoices, decoded.PaletteChoices);
        Assert.Equal(asked.Count, asked.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.DoesNotContain("DAYTIME.COL", asked);
        Assert.DoesNotContain("DREARY.COL", asked);
        Assert.True(asked.Count <= 24);
        Assert.Single(decoded.Frames);
        Assert.Equal(new byte[] { 255, 0, 0, 255 }, Pixel(decoded));
    }

    [Fact]
    public void ArchiveRoute_PrefersLooseScroll03BeforeArchivedHistory_AndMatchesBrowser()
    {
        var image = ArenaPaletteFixture.Image();
        var loose = ArenaPaletteFixture.Image(green6: 63, embedded: true);
        var archive = Path.Combine(_root, "GLOBAL.BSA");
        File.WriteAllBytes(archive, ArenaPaletteFixture.Archive(("INTRO01.IMG", image), ("SCROLL03.IMG", image),
            ("HISTORY.IMG", ArenaPaletteFixture.Image(blue6: 63, embedded: true))));
        File.WriteAllBytes(Path.Combine(_root, "SCROLL03.IMG"), loose);
        var cli = SpriteRenderPipeline.Decode(archive, "INTRO01.IMG", game: ClassicSpriteGame.Arena);
        var browser = Decode(image, "INTRO01.IMG", new() { ["SCROLL03.IMG"] = loose });
        Assert.Equal(new byte[] { 0, 255, 0, 255 }, Pixel(cli));
        Assert.Equal(Pixel(browser), Pixel(cli));
        Assert.Equal("SCROLL03.IMG", Path.GetFileName(cli.PaletteSource));
    }

    [Fact]
    public void PaletteLessLooseReplacement_ShadowsSameArchiveName()
    {
        var image = ArenaPaletteFixture.Image();
        var archive = Path.Combine(_root, "GLOBAL.BSA");
        File.WriteAllBytes(archive, ArenaPaletteFixture.Archive(("INTRO01.IMG", image),
            ("SCROLL03.IMG", ArenaPaletteFixture.Image(green6: 63, embedded: true)),
            ("HISTORY.IMG", ArenaPaletteFixture.Image(blue6: 63, embedded: true))));
        File.WriteAllBytes(Path.Combine(_root, "SCROLL03.IMG"), image);
        var decoded = SpriteRenderPipeline.Decode(archive, "INTRO01.IMG", game: ClassicSpriteGame.Arena);
        Assert.Equal(new byte[] { 0, 0, 255, 255 }, Pixel(decoded));
        Assert.Equal("GLOBAL.BSA:HISTORY.IMG", decoded.PaletteSource);
    }

    [Theory]
    [InlineData("LOGBOOK.IMG")]
    [InlineData("TAMRIEL.MNU")]
    public void CompanionPalettes_KeepDecoderClampingAndTransparentZero(string sourceName)
    {
        var source = ArenaPaletteFixture.Image(64, 255, 32, embedded: true);
        var decoded = Decode(ArenaPaletteFixture.Image(), "NOAK1.IMG", new() { [sourceName] = source }, sourceName);
        Assert.Equal(new byte[] { 255, 255, 130, 255 }, Pixel(decoded));
        Assert.Equal(0, decoded.Frames[0].Texture.Pixels[3]);
    }

    [Fact]
    public void Names_AreCaseInsensitiveAndFrameRoutesIgnorePrefixes()
    {
        Assert.Equal("SKYRIM.IMG", ArenaPaletteRouting.GetFramePaletteSource(@"assets\stafdung.cif", 2));
        Assert.Equal("TAMRIEL.MNU", Assert.Single(ArenaPaletteRouting.GetPaletteCandidates("assets/mapblink.cif")));
        Assert.Null(ArenaPaletteRouting.GetFramePaletteSource("STAFDUNG2.CIF", 0));
    }

    [Fact]
    public void DaggerfallSky_KeepsItsEmbeddedPerFramePalettes()
    {
        var sky = new byte[DaggerfallSkyFile.FileLength];
        for (var i = 0; i < 32; i++) ArenaPaletteFixture.Col((byte)(100 + i)).CopyTo(sky, i * 776);
        for (var i = 0; i < 64; i++) sky[DaggerfallSkyFile.ImageDataOffset + i * 512 * 220 + 1] = ArenaPaletteFixture.Probe;
        var decoded = SpriteRenderPipeline.DecodeBytes(sky, "SKY00.DAT", _ =>
            throw new InvalidOperationException("Sky must keep its embedded palettes."),
            sourceGame: ClassicSpriteGame.Daggerfall, includePaletteChoices: true);
        Assert.Equal(64, decoded.Frames.Count);
        Assert.Equal(new byte[] { 107, 0, 0, 255 }, Pixel(decoded, 7));
        Assert.Equal(Pixel(decoded, 7), Pixel(decoded, 39));
        Assert.Null(decoded.PaletteChoices);
    }

    [Fact]
    public void ArenaSelection_IsRejectedForOtherGames()
    {
        Assert.Throws<InvalidDataException>(() => SpriteRenderPipeline.DecodeBytes(ArenaPaletteFixture.Image(),
            "art.img", _ => ArenaPaletteFixture.Col(255), game: ClassicSpriteGame.Daggerfall,
            arenaPaletteSource: "PAL.COL"));
    }
}
