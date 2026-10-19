using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Media.Sprite;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>
///     Opt-in checks against the retail TES Arena install (<c>RUN_BUCKET_B=1</c>) for the four Arena
///     sprite rules in the shared decode route (<c>SpriteRenderPipeline</c>, which both the Explore
///     gallery/preview and <c>sprite render</c> run): screen palette routing
///     (<see cref="ArenaPaletteRouting" />), index-0 transparency of headered art, ghost and wraith
///     shading (<see cref="ArenaLightLevelTexels" />) and the moons' sky entry
///     (<see cref="ArenaSkySprites" />).
///     <para>
///         Each rule has a DIRECT test over the files the owner reported (0ARGHELM, FORM*, INTRO*,
///         GHOST1, FPANTS, FACES10, NOAK1, NGRAVE1, NBOULDR1), which fails on the old rule, and a
///         CONTROL that discriminates: the smoothness measure picks the routed palette on the
///         routed files AND picks PAL.COL on the in-game portrait sets, which are the same faces in
///         another layout; the border-band identity that ties INTRO01-09 to SCROLL03 rejects the
///         INTRO1-7 placeholders; the transparency split shows index 0 is the background of
///         headered art and not of surface textures. Loose files shadow GLOBAL.BSA, as in the game.
///     </para>
///     <para>
///         The ghost and wraith rule (texel t applies light-table row t to the pixel behind) and the
///         moons' sky entry are read from ACD.EXE and emulated by the binding verifier
///         (<c>TestOutput/arena-sprite-palettes-re-20261016-verify/VERDICT.txt</c>); the counts pinned
///         here reproduce its receipts. The composite's control is the former row t - 1 rule, which
///         matches only where neighboring rows agree: most of a dark wall, almost none of a bright one.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ArenaSpritePaletteRetailTests
{
    private static readonly string[] GhostAndWraithAnimations =
    [
        "GHOST1.CFA", "GHOST2.CFA", "GHOST3.CFA", "GHOST4.CFA", "GHOST5.CFA", "GHOST6.CFA",
        "WRAITH1.CFA", "WRAITH2.CFA", "WRAITH3.CFA", "WRAITH4.CFA", "WRAITH5.CFA", "WRAITH6.CFA"
    ];

    /// <summary>Every file the owner reported with a wrong palette (GHOST1.CFA is covered by the ghost tests).</summary>
    public static TheoryData<string, string> ReportedFiles
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach (var (name, source) in ReportedRows())
            {
                data.Add(name, source);
            }

            return data;
        }
    }

    /// <summary>The reported files and the palette source each must resolve: 36 rows.</summary>
    private static IEnumerable<(string Name, string Source)> ReportedRows()
    {
        yield return ("0ARGHELM.IMG", "CHARSHT.COL");
        yield return ("FPANTS.IMG", "CHARSHT.COL");
        yield return ("FACES10.CIF", "CHARSHT.COL");
        foreach (var form in FormNames())
        {
            yield return (form, "SPELLMKR.IMG");
        }

        for (var i = 1; i <= 9; i++)
        {
            yield return ($"INTRO0{i}.IMG", "SCROLL03.IMG");
        }

        for (var i = 1; i <= 7; i++)
        {
            yield return ($"INTRO{i}.IMG", "PARCH.IMG");
        }
    }

    private static IEnumerable<string> FormNames()
    {
        for (var i = 1; i <= 15; i++)
        {
            yield return $"FORM{i}.IMG";
        }

        yield return "FORM4A.IMG";
        yield return "FORM6A.IMG";
    }

    private static IEnumerable<string> FaceSets(string middle)
    {
        for (var race = 0; race <= 7; race++)
        {
            yield return $"FACES{middle}{race}.CIF";
            yield return $"FACESF{middle}{race}.CIF";
        }
    }

    [Theory]
    [MemberData(nameof(ReportedFiles))]
    public void ReportedFile_ResolvesThePaletteItsScreenLoads(string fileName, string expectedSource)
    {
        using var install = Install.Open();

        var decoded = SpriteRenderPipeline.DecodeBytes(install.Require(fileName), fileName, install.Read);

        // The old rule answered PAL.COL for every one of these.
        Assert.Equal(expectedSource, decoded.PaletteSource);
    }

    /// <summary>The reported files plus the transparency, ghost, wraith and moon cases and an unrouted control.</summary>
    public static TheoryData<string> ParityFiles
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (var (name, _) in ReportedRows())
            {
                data.Add(name);
            }

            data.Add("GHOST1.CFA");
            data.Add("WRAITH1.CFA");
            data.Add("MOON01.DFA");
            data.Add("NOAK1.IMG");
            data.Add("NGRAVE1.IMG");
            data.Add("NBOULDR1.IMG");
            data.Add("FACES00.CIF");
            return data;
        }
    }

    [Theory]
    [MemberData(nameof(ParityFiles))]
    public void CliAndBrowserRoutes_DecodeIdentically(string fileName)
    {
        using var install = Install.Open();

        // `sprite render GLOBAL.BSA -e <name>`: palettes from the archive, then beside it.
        var cli = SpriteRenderPipeline.Decode(install.ArchivePath, fileName);

        // The Explore gallery/preview: bytes in hand, palettes through the merged filesystem.
        var browser = SpriteRenderPipeline.DecodeBytes(install.Require(fileName), fileName, install.Read);

        // The two may NAME different sources (the CLI reaches HISTORY.IMG inside the archive before
        // the patched SCROLL03.IMG beside it) but must produce the same pixels.
        Assert.Equal(browser.Frames.Count, cli.Frames.Count);
        for (var i = 0; i < cli.Frames.Count; i++)
        {
            Assert.Equal(browser.Frames[i].Texture.Pixels, cli.Frames[i].Texture.Pixels);
        }
    }

    [Fact]
    public void Control_SmoothnessPrefersTheRoutedPalette_AndPalColForTheInGamePortraitSets()
    {
        using var install = Install.Open();
        var pal = install.Col("PAL.COL");
        var charsheet = install.Col("CHARSHT.COL");

        var routedFiles = ReportedRows().Select(row => row.Name)
            .Concat(FaceSets("1"))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var routedLosses = new List<string>();
        foreach (var name in routedFiles)
        {
            var routed = install.RoutedPalette(name);
            var frames = install.Frames(name);
            var withRoute = Smoothness(frames, routed);
            var withPal = Smoothness(frames, pal);
            if (withRoute >= withPal)
            {
                routedLosses.Add($"{name}: routed {withRoute:F3} vs PAL.COL {withPal:F3}");
            }
        }

        // The other half of the control: the in-game portrait sets are the same faces in another
        // layout, lit by PAL.COL, and the same measure must prefer PAL.COL there (16 of 16).
        var portraitLosses = new List<string>();
        foreach (var name in FaceSets("0"))
        {
            var frames = install.Frames(name);
            var withPal = Smoothness(frames, pal);
            var withCharsheet = Smoothness(frames, charsheet);
            if (withPal >= withCharsheet)
            {
                portraitLosses.Add($"{name}: PAL.COL {withPal:F3} vs CHARSHT.COL {withCharsheet:F3}");
            }
        }

        Assert.Equal(51, routedFiles.Count);
        Assert.True(routedLosses.Count == 0, "Routed palette not smoother: " + string.Join("; ", routedLosses));
        Assert.True(portraitLosses.Count == 0, "PAL.COL not smoother on a portrait set: " + string.Join("; ", portraitLosses));
    }

    [Fact]
    public void ScrollPages_ShareTheScrollBorderOfTheScroll03ThatCarriesThePalette()
    {
        using var install = Install.Open();
        var scroll03 = ArenaImgDecoder.Decode(install.Require("SCROLL03.IMG"), "SCROLL03.IMG");
        var parch = ArenaImgDecoder.Decode(install.Require("PARCH.IMG"), "PARCH.IMG");

        foreach (var page in new[] { "SCROLL01.IMG", "SCROLL02.IMG" }.Concat(
                     Enumerable.Range(1, 9).Select(i => $"INTRO0{i}.IMG")))
        {
            var image = ArenaImgDecoder.Decode(install.Require(page), page).Image;
            // Measured 0.985 (SCROLL01) to 0.991; the placeholder control below scores 0.237.
            Assert.True(BorderIdentity(image, scroll03.Image) >= 0.98,
                $"{page} shares only {BorderIdentity(image, scroll03.Image):F3} of the border band with SCROLL03.IMG");
        }

        // Control: the placeholder pages are a different scroll, and match PARCH.IMG instead.
        var placeholder = ArenaImgDecoder.Decode(install.Require("INTRO1.IMG"), "INTRO1.IMG").Image;
        Assert.True(BorderIdentity(placeholder, scroll03.Image) < 0.5);
        Assert.True(BorderIdentity(placeholder, parch.Image) >= 0.75);

        // The loose, patched SCROLL03.IMG carries the scroll palette; the archive copy does not,
        // and HISTORY.IMG carries the byte-identical palette in every GLOBAL.BSA.
        var scrollPalette = scroll03.EmbeddedPalette;
        Assert.NotNull(scrollPalette);
        Assert.Null(ArenaImgDecoder.Decode(install.RequireArchived("SCROLL03.IMG"), "SCROLL03.IMG").EmbeddedPalette);
        var history = ArenaImgDecoder.Decode(install.Require("HISTORY.IMG"), "HISTORY.IMG").EmbeddedPalette;
        Assert.NotNull(history);
        Assert.Equal(scrollPalette.Rgba.ToArray(), history.Rgba.ToArray());
    }

    [Fact]
    public void SpellmakerScreens_PaintWithTheIndicesTheFormsUse_AndShareTheirColours()
    {
        using var install = Install.Open();
        var formIndices = new HashSet<byte>();
        foreach (var form in FormNames())
        {
            formIndices.UnionWith(install.Frames(form).SelectMany(frame => frame.Indices));
        }

        formIndices.Remove(0);
        Assert.Equal(19, formIndices.Count);

        var spellmakerPalette = ArenaImgDecoder.Decode(install.Require("SPELLMKR.IMG"), "SPELLMKR.IMG").EmbeddedPalette;
        Assert.NotNull(spellmakerPalette);
        foreach (var screen in new[] { "SPELLMKR.IMG", "BUYSPELL.IMG", "CHARSPEL.IMG", "LOGBOOK.IMG" })
        {
            var decoded = ArenaImgDecoder.Decode(install.Require(screen), screen);
            Assert.True(Share(decoded.Images, formIndices) >= 0.30, $"{screen}: {Share(decoded.Images, formIndices):F3}");
            var palette = decoded.EmbeddedPalette;
            Assert.NotNull(palette);
            foreach (var index in formIndices)
            {
                Assert.Equal(spellmakerPalette.GetEntry(index), palette.GetEntry(index));
            }
        }

        // Control: the character-sheet background and the wall textures barely touch those indices.
        var charbk = ArenaImgDecoder.Decode(install.Require("CHARBK00.IMG"), "CHARBK00.IMG");
        Assert.True(Share(charbk.Images, formIndices) <= 0.05);
        var walls = install.ArchivedImgNames()
            .Select(name => install.Require(name))
            .Where(bytes => bytes.Length == 64 * 64)
            .Select(bytes => new IndexedBitmap(64, 64, bytes))
            .ToList();
        Assert.True(Share(walls, formIndices) <= 0.05);
    }

    [Fact]
    public void CharacterSheetBackgrounds_EmbedCharshtCol()
    {
        using var install = Install.Open();
        var charsheet = install.Col("CHARSHT.COL");

        foreach (var prefix in new[] { "CHARBK0", "CHRBKF0" })
        {
            for (var i = 0; i <= 7; i++)
            {
                var name = $"{prefix}{i}.IMG";
                var embedded = ArenaImgDecoder.Decode(install.Require(name), name).EmbeddedPalette;
                Assert.NotNull(embedded);
                for (var index = 0; index < Palette.EntryCount; index++)
                {
                    var a = embedded.GetEntry(index);
                    var b = charsheet.GetEntry(index);
                    Assert.True(Math.Abs(a.R - b.R) <= 3 && Math.Abs(a.G - b.G) <= 3 && Math.Abs(a.B - b.B) <= 3,
                        $"{name} entry {index}: {a} vs CHARSHT.COL {b}");
                }
            }
        }
    }

    [Fact]
    public void OnlyTheGhostAndWraithAnimations_AreDrawnInLightLevelTexelsAlone()
    {
        using var install = Install.Open();
        var cfaNames = install.ArchivedNames(".CFA").ToList();

        var claimed = cfaNames
            .Where(name => ArenaLightLevelTexels.UsesOnlyLightLevelTexels(
                ArenaCfaDecoder.Decode(install.Require(name), name)))
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();

        Assert.Equal(340, cfaNames.Count);
        Assert.Equal(GhostAndWraithAnimations.Order(StringComparer.OrdinalIgnoreCase), claimed);
    }

    /// <summary>
    ///     The preview's no-backdrop fallback over every pixel of GHOST1 and WRAITH1: texel t at row t's
    ///     darkening (row t - 1's under the former rule, PAL.COL entry t under the oldest), 13 as the
    ///     fog color 0x70, 14 and 15 as entries 158 and 159. The texel counts are the verifier's census
    ///     (TestOutput/arena-sprite-palettes-re-20261016-verify/out/v21_ghost_census.txt): only the
    ///     wraiths draw 13 and 15.
    /// </summary>
    [Theory]
    [InlineData("GHOST1.CFA", 21_643, 0, 120, 0)]
    [InlineData("WRAITH1.CFA", 28_499, 1_775, 22, 24)]
    public void GhostAndWraith_PreviewTexelTAtRowT_AndTheSilhouetteAsTheFogColor(
        string fileName, int expectedOpaque, int expectedSilhouette, int expectedFirstFill, int expectedSecondFill)
    {
        using var install = Install.Open();
        var pal = install.Col("PAL.COL");
        var frames = ArenaCfaDecoder.Decode(install.Require(fileName), fileName);

        var decoded = SpriteRenderPipeline.DecodeBytes(install.Require(fileName), fileName, install.Read);

        Assert.Equal(frames.Count, decoded.Frames.Count);
        var counts = new int[ArenaLightLevelTexels.DrawTableRowCount];
        for (var f = 0; f < frames.Count; f++)
        {
            var pixels = decoded.Frames[f].Texture.Pixels;
            var indices = frames[f].Indices;
            for (var i = 0; i < indices.Length; i++)
            {
                var texel = indices[i];
                counts[texel]++;
                var rgba = (pixels[i * 4], pixels[i * 4 + 1], pixels[i * 4 + 2], pixels[i * 4 + 3]);
                if (texel == 0)
                {
                    Assert.Equal(0, rgba.Item4);
                }
                else if (texel <= ArenaLightLevelTexels.HighestShadingTexel)
                {
                    Assert.Equal(((byte)0, (byte)0, (byte)0, ArenaLightLevelTexels.ShadeAlpha[texel]), rgba);
                }
                else
                {
                    var expected = pal.GetEntry(PreviewEntry(texel));
                    Assert.Equal((expected.R, expected.G, expected.B, (byte)255), rgba);
                }
            }
        }

        Assert.Equal(expectedOpaque, counts.Sum() - counts[0]);
        Assert.Equal(expectedSilhouette, counts[ArenaLightLevelTexels.SilhouetteTexel]);
        Assert.Equal(expectedFirstFill, counts[ArenaLightLevelTexels.FirstSubstitutedTexel]);
        Assert.Equal(expectedSecondFill, counts[ArenaLightLevelTexels.SecondSubstitutedTexel]);
    }

    /// <summary>
    ///     <see cref="ArenaLightLevelTexels.Composite" /> over every frame of the six ghost or six wraith
    ///     files, a retail wall tiled behind them, against the game's draw as the verifier emulated it
    ///     (out = LT[t * 256 + background], 66,592 of 66,592 pixels), modeled here independently of the
    ///     code under test. The NORMAL.LGT rows draw through the level-load table, as an interior
    ///     without fog does; the FOG.LGT rows through the rebuilt one, since the game rebuilds the
    ///     table on the first fog frame (2294:0C56..0C9D). The verifier modeled fog with the
    ///     level-load layout too; W03MUD.IMG holds no index below 16, where the two differ, so the
    ///     counts agree. The near miss is the former row t - 1 rule; its pinned agreement reproduces
    ///     TestOutput/arena-sprite-palettes-re-20261016-verify/out/v70_ghost_rgb.txt (and
    ///     TestOutput/arena-ghost-palette-fix-20261019/receipts/pin_values.txt).
    /// </summary>
    [Theory]
    [InlineData("NORMAL.LGT", 0x70, "GHOST", "W03MUD.IMG", 79_207, 38_210)]
    [InlineData("NORMAL.LGT", 0x70, "WRAITH", "W03MUD.IMG", 97_918, 42_051)]
    [InlineData("NORMAL.LGT", 0x70, "GHOST", "SROAD.IMG", 79_207, 352)]
    [InlineData("NORMAL.LGT", 0x70, "WRAITH", "SROAD.IMG", 97_918, 102)]
    [InlineData("NORMAL.LGT", 0x70, "WRAITH", "BK01PAL.IMG", 97_918, 89_600)]
    [InlineData("FOG.LGT", 0x64, "GHOST", "W03MUD.IMG", 79_207, 18_283)]
    [InlineData("FOG.LGT", 0x64, "WRAITH", "W03MUD.IMG", 97_918, 19_755)]
    public void TranslucentCreatures_ComposeAsRowTOverTheBackground_WhereTheFormerRowTMinus1RuleFails(
        string lightTableName, int fogColor, string creature, string wallName, int expectedOpaque,
        int expectedFormerMatches)
    {
        using var install = Install.Open();
        var lgt = install.Require(lightTableName);
        var wraith = creature == "WRAITH";
        var rebuilt = lightTableName == "FOG.LGT";
        var game = GameDrawTable(lgt, fogColor, wraith ? 0x9F : 0x9E, rebuilt);
        var drawTable = ArenaLightLevelTexels.BuildDrawTable(ArenaLightTable.Parse(lgt), (byte)fogColor,
            wraith ? ArenaTranslucentCreature.Wraith : ArenaTranslucentCreature.Ghost,
            rebuilt ? ArenaDrawTableState.Rebuilt : ArenaDrawTableState.LevelLoad);
        var wall = ArenaImgDecoder.Decode(install.Require(wallName), wallName).Image;
        Assert.Equal((64, 64), (wall.Width, wall.Height));

        long pixels = 0;
        long exact = 0;
        long opaque = 0;
        long formerMatches = 0;
        for (var file = 1; file <= 6; file++)
        {
            var name = $"{creature}{file}.CFA";
            var frames = ArenaCfaDecoder.Decode(install.Require(name), name);
            for (var f = 0; f < frames.Count; f++)
            {
                var frame = frames[f];
                var drawn = ArenaLightLevelTexels.Composite(frame, wall, drawTable);
                for (var y = 0; y < frame.Height; y++)
                {
                    for (var x = 0; x < frame.Width; x++)
                    {
                        int texel = frame.Indices[y * frame.Width + x];
                        int background = wall.Indices[(y % 64) * 64 + x % 64];
                        var expected = texel == 0 ? background : game[texel * 256 + background];
                        pixels++;
                        exact += drawn.Indices[y * frame.Width + x] == expected ? 1 : 0;
                        if (texel != 0)
                        {
                            opaque++;
                            formerMatches += FormerRule(game, texel, background) == expected ? 1 : 0;
                        }
                    }
                }
            }
        }

        Assert.Equal(pixels, exact);
        Assert.Equal(expectedOpaque, opaque);
        Assert.Equal(expectedFormerMatches, formerMatches);
        Assert.True(formerMatches < opaque, "The former rule must fail somewhere, or this control discriminates nothing.");
    }

    [Fact]
    public void NormalLgtRowOne_IsNotTheIdentity_SoTexelOneDarkensWhereRowZeroLeftItUnchanged()
    {
        using var install = Install.Open();
        var table = ArenaLightTable.Parse(install.Require("NORMAL.LGT"));

        // The former rule gave texel 1 row 0, the identity; the game's row 1 changes 159 of the 240
        // indices from 16 up.
        Assert.True(table.IsIdentity(0));
        var row = table.Level(1);
        var changed = 0;
        for (var i = ArenaLightTable.ReservedIndexCount; i < Palette.EntryCount; i++)
        {
            changed += row[i] == i ? 0 : 1;
        }

        Assert.Equal(159, changed);
    }

    /// <summary>
    ///     The moons' index 4 is a sky entry (ACD.EXE blits them over the sky with no remap), drawn as
    ///     the night sky; every other index stays PAL.COL's. The counts are the verifier's census
    ///     (TestOutput/arena-sprite-palettes-re-20261016-verify/out/v73_dac_users.txt): 62% and 70% of
    ///     the moons' pixels.
    /// </summary>
    [Theory]
    [InlineData("MOON01.DFA", 36, 27_873, 17_305)]
    [InlineData("MOON02.DFA", 36, 26_663, 18_594)]
    public void Moon_DrawsIndex4AsTheNightSky_NotAsPalColRed(
        string fileName, int expectedFrames, int expectedOpaque, int expectedSky)
    {
        using var install = Install.Open();
        var pal = install.Col("PAL.COL");
        var frames = ArenaDfaDecoder.Decode(install.Require(fileName));

        var decoded = SpriteRenderPipeline.DecodeBytes(install.Require(fileName), fileName, install.Read);

        Assert.Equal(expectedFrames, frames.Count);
        Assert.Equal(frames.Count, decoded.Frames.Count);
        long opaque = 0;
        long sky = 0;
        for (var f = 0; f < frames.Count; f++)
        {
            var pixels = decoded.Frames[f].Texture.Pixels;
            var indices = frames[f].Indices;
            for (var i = 0; i < indices.Length; i++)
            {
                var index = indices[i];
                var rgba = (pixels[i * 4], pixels[i * 4 + 1], pixels[i * 4 + 2], pixels[i * 4 + 3]);
                if (index == 0)
                {
                    Assert.Equal(0, rgba.Item4);
                }
                else if (index == ArenaSkySprites.MoonSkyEntry)
                {
                    opaque++;
                    sky++;
                    Assert.Equal(((byte)0, (byte)0, (byte)34, (byte)255), rgba);
                }
                else
                {
                    opaque++;
                    var expected = pal.GetEntry(index);
                    Assert.Equal((expected.R, expected.G, expected.B, (byte)255), rgba);
                }
            }
        }

        Assert.Equal(expectedOpaque, opaque);
        Assert.Equal(expectedSky, sky);
        Assert.Contains("DAYTIME.COL", decoded.PaletteSource, StringComparison.Ordinal);

        // The control: through PAL.COL every one of those pixels was red.
        Assert.Equal(((byte)170, (byte)0, (byte)0, (byte)255), pal.GetEntry(ArenaSkySprites.MoonSkyEntry));
    }

    [Fact]
    public void NightSky_IsDaytimeColsNightWindow_AsStored()
    {
        using var install = Install.Open();
        var daytime = install.Col("DAYTIME.COL");

        // At night palette entries 1..8 take DAYTIME.COL's file entries 0..7 (2294:0341, window 0), so
        // entry 4 takes file entry 3; entries 0..8 are one blue, so the window's alignment cannot matter.
        for (var entry = 0; entry <= 8; entry++)
        {
            Assert.Equal(
                (ArenaSkySprites.NightSkyRed, ArenaSkySprites.NightSkyGreen, ArenaSkySprites.NightSkyBlue, (byte)255),
                daytime.GetEntry(entry));
        }

        // The DAC holds the stored value shifted right 2: the verdict's 6-bit (0, 0, 8).
        Assert.Equal(8, daytime.GetEntry(3).B >> 2);
    }

    /// <summary>The PAL.COL entry the preview draws a translucent creature's texel 13, 14 or 15 as.</summary>
    private static int PreviewEntry(byte texel)
    {
        return texel switch
        {
            ArenaLightLevelTexels.SilhouetteTexel => ArenaLightLevelTexels.SilhouetteColor,
            ArenaLightLevelTexels.FirstSubstitutedTexel => ArenaLightLevelTexels.FirstSubstitute,
            _ => ArenaLightLevelTexels.SecondSubstitute
        };
    }

    /// <summary>
    ///     LT as the game builds it, modeled here rather than by the code under test: the 13 .LGT
    ///     rows; row 13 16 zeros then 240 times the fog color at level load (the verifier's model,
    ///     0000:AAA2) or 256 times the fog color after a rebuild (2294:0BCB..0BDB, 0C8D..0C9D); row 14
    ///     0x9E; row 15 the given fill.
    /// </summary>
    private static byte[] GameDrawTable(byte[] lgt, int fogColor, int row15Fill, bool rebuilt)
    {
        var table = new byte[16 * 256];
        lgt.CopyTo(table, 0);
        for (var i = rebuilt ? 0 : 16; i < 256; i++)
        {
            table[13 * 256 + i] = (byte)fogColor;
        }

        for (var i = 0; i < 256; i++)
        {
            table[14 * 256 + i] = 0x9E;
            table[15 * 256 + i] = (byte)row15Fill;
        }

        return table;
    }

    /// <summary>BMT's former index rule: row t - 1 for texels 1..13, entries 158 and 159 for 14 and 15.</summary>
    private static int FormerRule(byte[] table, int texel, int background)
    {
        if (texel <= 13)
        {
            return table[(texel - 1) * 256 + background];
        }

        return texel == 14 ? 158 : 159;
    }

    [Fact]
    public void ShadeAlpha_IsTheAverageDarkeningOfTheRetailNormalLgtRows()
    {
        using var install = Install.Open();
        var pal = install.Col("PAL.COL");
        var table = ArenaLightTable.Parse(install.Require("NORMAL.LGT"));

        Assert.True(table.IsIdentity(0));
        for (var row = 0; row < ArenaLightTable.LevelCount; row++)
        {
            var map = table.Level(row);
            double kept = 0;
            double original = 0;
            for (var i = ArenaLightTable.ReservedIndexCount; i < Palette.EntryCount; i++)
            {
                kept += Luminance(pal.GetEntry(map[i]));
                original += Luminance(pal.GetEntry(i));
            }

            var alpha = (int)Math.Round(255 * (1 - kept / original));
            Assert.InRange(ArenaLightLevelTexels.ShadeAlpha[row], alpha - 1, alpha + 1);
        }
    }

    [Theory]
    [InlineData("NOAK1.IMG")]
    [InlineData("NGRAVE1.IMG")]
    [InlineData("NBOULDR1.IMG")]
    public void WildernessFlat_IndexZeroIsTransparent_AndNothingElseIs(string fileName)
    {
        using var install = Install.Open();
        var indices = ArenaImgDecoder.Decode(install.Require(fileName), fileName).Image.Indices;

        var decoded = SpriteRenderPipeline.DecodeBytes(install.Require(fileName), fileName, install.Read);

        var pixels = Assert.Single(decoded.Frames).Texture.Pixels;
        Assert.Contains((byte)0, indices);
        for (var i = 0; i < indices.Length; i++)
        {
            // The old rule drew index 0 as opaque black.
            Assert.Equal(indices[i] == 0 ? 0 : 255, pixels[i * 4 + 3]);
        }

        Assert.Equal("PAL.COL", decoded.PaletteSource);
    }

    [Fact]
    public void Control_IndexZeroIsTheBackgroundOfHeaderedArt_NotOfSurfaceTextures()
    {
        using var install = Install.Open();
        var headered = new List<double>();
        var textures = new List<double>();
        foreach (var name in install.ArchivedImgNames())
        {
            var bytes = install.Require(name);
            var decoded = ArenaImgDecoder.Decode(bytes, name);
            if (decoded.HasHeader && decoded.EmbeddedPalette is null)
            {
                headered.Add(BorderZeroShare(decoded.Image));
            }
            else if (!decoded.HasHeader && bytes.Length == 64 * 64)
            {
                textures.Add(BorderZeroShare(decoded.Image));
            }
        }

        // Measured 2026-10-07: 0.712 over 423 headered images, 0.088 over 456 textures.
        Assert.Equal(423, headered.Count);
        Assert.Equal(456, textures.Count);
        Assert.True(headered.Average() >= 0.6, $"headered mean {headered.Average():F3}");
        Assert.True(textures.Average() <= 0.15, $"texture mean {textures.Average():F3}");
    }

    // ---- measures -----------------------------------------------------------------------------

    /// <summary>
    ///     Mean RGB distance between 4-neighbour pixels divided by the expected distance between two
    ///     random pixels of the same image (index 0 excluded from both): lower is more coherent. The
    ///     ratio is scale-free, so a palette cannot win by being dark.
    /// </summary>
    private static double Smoothness(IReadOnlyList<IndexedBitmap> frames, Palette palette)
    {
        var histogram = new long[Palette.EntryCount];
        var adjacency = new long[Palette.EntryCount, Palette.EntryCount];
        long pairs = 0;
        foreach (var frame in frames)
        {
            var width = frame.Width;
            var indices = frame.Indices;
            for (var y = 0; y < frame.Height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    int here = indices[y * width + x];
                    if (here == 0)
                    {
                        continue;
                    }

                    histogram[here]++;
                    if (x + 1 < width && indices[y * width + x + 1] is var right && right != 0)
                    {
                        adjacency[here, right]++;
                        pairs++;
                    }

                    if (y + 1 < frame.Height && indices[(y + 1) * width + x] is var down && down != 0)
                    {
                        adjacency[here, down]++;
                        pairs++;
                    }
                }
            }
        }

        var rgba = palette.Rgba.ToArray();
        double adjacent = 0;
        double random = 0;
        long total = histogram.Sum();
        for (var a = 1; a < Palette.EntryCount; a++)
        {
            for (var b = 1; b < Palette.EntryCount; b++)
            {
                var distance = Distance(rgba, a, b);
                adjacent += adjacency[a, b] * distance;
                random += (double)histogram[a] * histogram[b] * distance;
            }
        }

        return adjacent / pairs / (random / ((double)total * total));
    }

    private static double Distance(byte[] rgba, int a, int b)
    {
        double dr = rgba[a * 4] - rgba[b * 4];
        double dg = rgba[a * 4 + 1] - rgba[b * 4 + 1];
        double db = rgba[a * 4 + 2] - rgba[b * 4 + 2];
        return Math.Sqrt(dr * dr + dg * dg + db * db);
    }

    private static double Luminance((byte R, byte G, byte B, byte A) entry)
    {
        return 0.299 * entry.R + 0.587 * entry.G + 0.114 * entry.B;
    }

    /// <summary>Share of the pixels in a <paramref name="band" />-pixel border where the two images hold the same index.</summary>
    private static double BorderIdentity(IndexedBitmap first, IndexedBitmap second, int band = 12)
    {
        Assert.Equal((first.Width, first.Height), (second.Width, second.Height));
        long same = 0;
        long total = 0;
        for (var y = 0; y < first.Height; y++)
        {
            for (var x = 0; x < first.Width; x++)
            {
                if (x >= band && x < first.Width - band && y >= band && y < first.Height - band)
                {
                    continue;
                }

                var i = y * first.Width + x;
                total++;
                same += first.Indices[i] == second.Indices[i] ? 1 : 0;
            }
        }

        return (double)same / total;
    }

    /// <summary>Share of an image's border pixels (outermost row and column) that are index 0.</summary>
    private static double BorderZeroShare(IndexedBitmap image)
    {
        long zero = 0;
        long total = 0;
        for (var y = 0; y < image.Height; y++)
        {
            for (var x = 0; x < image.Width; x++)
            {
                if (x != 0 && x != image.Width - 1 && y != 0 && y != image.Height - 1)
                {
                    continue;
                }

                total++;
                zero += image.Indices[y * image.Width + x] == 0 ? 1 : 0;
            }
        }

        return (double)zero / total;
    }

    /// <summary>Share of the non-zero pixels of <paramref name="images" /> whose index is in <paramref name="set" />.</summary>
    private static double Share(IEnumerable<IndexedBitmap> images, HashSet<byte> set)
    {
        long inSet = 0;
        long total = 0;
        foreach (var index in images.SelectMany(image => image.Indices))
        {
            if (index == 0)
            {
                continue;
            }

            total++;
            inSet += set.Contains(index) ? 1 : 0;
        }

        return (double)inSet / total;
    }

    /// <summary>The retail install: loose files shadow GLOBAL.BSA, which is the game's own precedence.</summary>
    private sealed class Install : IDisposable
    {
        private readonly ArchiveHandle _archive;
        private readonly string _root;

        private Install(string root, string archivePath, ArchiveHandle archive)
        {
            _root = root;
            ArchivePath = archivePath;
            _archive = archive;
        }

        /// <summary>GLOBAL.BSA, for the CLI route that opens the archive itself.</summary>
        public string ArchivePath { get; }

        public static Install Open()
        {
            BucketBTestGuard.SkipUnlessEnabled();
            var root = RealAssetPaths.Classics.Arena();
            Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Elder Scrolls: Arena"));
            var archivePath = Path.Combine(root, "GLOBAL.BSA");
            Assert.SkipWhen(!File.Exists(archivePath), RealAssetPaths.SkipMessage("GLOBAL.BSA"));
            return new Install(root, archivePath, ArchiveReader.Open(archivePath));
        }

        /// <summary>The <see cref="SpriteRenderPipeline.PaletteLookup" /> the browser's merged filesystem would give.</summary>
        public byte[]? Read(string name)
        {
            var loose = Path.Combine(_root, name);
            return File.Exists(loose) ? File.ReadAllBytes(loose) : _archive.ReadFile(name);
        }

        public byte[] Require(string name)
        {
            return Read(name) ?? throw new FileNotFoundException($"{name} is neither loose nor in GLOBAL.BSA.");
        }

        public byte[] RequireArchived(string name)
        {
            return _archive.ReadFile(name) ?? throw new FileNotFoundException($"{name} is not in GLOBAL.BSA.");
        }

        public IEnumerable<string> ArchivedNames(string extension)
        {
            return _archive.ListFiles()
                .Select(entry => entry.Name)
                .Where(name => name.EndsWith(extension, StringComparison.OrdinalIgnoreCase));
        }

        public IEnumerable<string> ArchivedImgNames()
        {
            return ArchivedNames(".IMG");
        }

        public Palette Col(string name)
        {
            return Palette.LoadArenaCol(Require(name));
        }

        /// <summary>The palette the routing table names first, read independently of the pipeline.</summary>
        public Palette RoutedPalette(string fileName)
        {
            var source = ArenaPaletteRouting.GetPaletteCandidates(fileName)[0];
            return source.EndsWith(".COL", StringComparison.OrdinalIgnoreCase)
                ? Col(source)
                : ArenaImgDecoder.Decode(Require(source), source).EmbeddedPalette
                  ?? throw new InvalidDataException($"{source} carries no embedded palette.");
        }

        public IReadOnlyList<IndexedBitmap> Frames(string name)
        {
            var bytes = Require(name);
            return name.EndsWith(".CIF", StringComparison.OrdinalIgnoreCase)
                ? ArenaCifDecoder.Decode(bytes, name)
                : ArenaImgDecoder.Decode(bytes, name).Images;
        }

        public void Dispose()
        {
            _archive.Dispose();
        }
    }
}
