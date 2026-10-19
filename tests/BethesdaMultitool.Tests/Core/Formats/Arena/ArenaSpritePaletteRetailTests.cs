using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Media.Sprite;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>
///     Opt-in checks against the retail TES Arena install (<c>RUN_BUCKET_B=1</c>) for the three Arena
///     sprite rules in the shared decode route (<c>SpriteRenderPipeline</c>, which both the Explore
///     gallery/preview and <c>sprite render</c> run): screen palette routing
///     (<see cref="ArenaPaletteRouting" />), index-0 transparency of headered art, and ghost shading
///     (<see cref="ArenaLightLevelTexels" />).
///     <para>
///         Each rule has a DIRECT test over the files the owner reported (0ARGHELM, FORM*, INTRO*,
///         GHOST1, FPANTS, FACES10, NOAK1, NGRAVE1, NBOULDR1), which fails on the old rule, and a
///         CONTROL that discriminates: the smoothness measure picks the routed palette on the
///         routed files AND picks PAL.COL on the in-game portrait sets, which are the same faces in
///         another layout; the border-band identity that ties INTRO01-09 to SCROLL03 rejects the
///         INTRO1-7 placeholders; the transparency split shows index 0 is the background of
///         headered art and not of surface textures. Loose files shadow GLOBAL.BSA, as in the game.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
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

    /// <summary>The reported files plus the transparency and ghost cases and an unrouted control.</summary>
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

    [Fact]
    public void Ghost1_IsDrawnAsShade_NotAsTheInterfaceColours()
    {
        using var install = Install.Open();
        var pal = install.Col("PAL.COL");
        var frames = ArenaCfaDecoder.Decode(install.Require("GHOST1.CFA"), "GHOST1.CFA");

        var decoded = SpriteRenderPipeline.DecodeBytes(install.Require("GHOST1.CFA"), "GHOST1.CFA", install.Read);

        Assert.Equal(frames.Count, decoded.Frames.Count);
        long substituted = 0;
        for (var f = 0; f < frames.Count; f++)
        {
            var pixels = decoded.Frames[f].Texture.Pixels;
            var indices = frames[f].Indices;
            for (var i = 0; i < indices.Length; i++)
            {
                var texel = indices[i];
                var rgba = (pixels[i * 4], pixels[i * 4 + 1], pixels[i * 4 + 2], pixels[i * 4 + 3]);
                if (texel == 0)
                {
                    Assert.Equal(0, rgba.Item4);
                }
                else if (texel <= ArenaLightLevelTexels.HighestLightLevelTexel)
                {
                    // Under the old rule this pixel was PAL.COL entry `texel`, opaque.
                    Assert.Equal(((byte)0, (byte)0, (byte)0, ArenaLightLevelTexels.ShadeAlpha[texel - 1]), rgba);
                }
                else
                {
                    var expected = pal.GetEntry(texel == ArenaLightLevelTexels.FirstSubstitutedTexel
                        ? ArenaLightLevelTexels.FirstSubstitute
                        : ArenaLightLevelTexels.SecondSubstitute);
                    Assert.Equal((expected.R, expected.G, expected.B, (byte)255), rgba);
                    substituted++;
                }
            }
        }

        // GHOST1's eyes: 120 texel-14 pixels over its 12 frames.
        Assert.Equal(120, substituted);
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
