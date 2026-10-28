using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.BrotherhoodOfSteel;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the automap decoder (<see cref="BosAutomap" />) and the level map
///     (<see cref="BosLevelWorldMapBuilder" />) on both discs, each level loaded the way the world adapter loads it
///     (<see cref="BosLevelWorldSource" />: the level file and its level clump), against figures measured outside the C# code.
/// </summary>
/// <remarks>
///     <para>
///         Every pin was computed by this package's own Python decoder (TestOutput/bos-automap-map-20261013/scratch/scripts:
///         automap.py, pins.py, placement_scan.py, extent_check.py), written from the V-PSMT4 verifier's binding brief and
///         never from the C# code; the census matches the investigator's and the verifier's (TestOutput/bos-vpsmt4-20261013,
///         TestOutput/bos-vpsmt4-verify-20261013): 54 PS2 automaps, 10 direct (DPSM 0x14) and 44 swizzled (DPSM 0), flags
///         0x2450, TBW = 2 ceil(w / 128), TW and TH = ceil(log2), TCC 1, TFX 0, the allocation 32 (TBW / 2) ceil(h / 128) + 5,
///         GIF offset 0x40 on 27 and 0x80 on 27, one texel IMAGE packet on 26 (the 10 direct and 16 swizzled) and two on 28.
///         The Python decoder's swizzled indices equal its own GS model (PSMT4 written, PSMCT32 read back) on BAR's, T_GAZ's,
///         TUTOR's, CRB_3's and LAB_2B's automaps (0 texels differ).
///     </para>
///     <para>
///         Xbox (53 twins, LAB_2b has no Xbox world): every automap a P8 texture, flags 0xC454, the same size as its PS2
///         twin; the normalized mutual information I / sqrt(H_ps2 H_xbox) of the two index rasters 0.649 (MILL_4) to 0.942
///         (T_GAZ), as the investigator measured (median 0.775); ⛔ with the PS2 rows reversed it falls by 0.271 or more on
///         every level (LAB_BA least: 0.799 to 0.529), so the test sees the orientation.
///     </para>
///     <para>
///         Placement (spec 13.4, float32 as the C# computes it): all 112 Player1 placements of the 54 levels lie on a drawn
///         texel (GS alpha &gt;= 2), the 54 default starts among them; ⛔ with the stored rows read top-down 55 of 112. The
///         starts nearest a texel edge (BRDG_1 placement 17 at 0.00015 of a texel, MILL_2 placement 715) have every
///         neighboring texel drawn, so the count does not hang on a rounding.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BosLevelWorldAutomapRetailTests
{
    private const int Levels = 54;

    /// <summary>The 10 PS2 levels whose texels are one direct PSMT4 transfer.</summary>
    private static readonly string[] DirectLevels =
        ["BAR", "BRDG_1", "CRTR_B", "MILL_1", "MILL_B", "PIT", "RESD_2", "T_GAZ", "VTWR_B", "WARE_B"];

    /// <summary>
    ///     Per level: size, GIF offset, texel IMAGE packets, and the SHA-256 of the index raster and of the layer RGBA, both
    ///     stored row 0 first (pins.py).
    /// </summary>
    private static readonly Dictionary<string, (int Width, int Height, int Gif, int Packets, string Indices, string Rgba)>
        Pins = new(StringComparer.Ordinal)
        {
            ["BAR"] = (331, 316, 0x80, 1,
                "21227e3cf6d2e3b89bc144b859db0138375a493e9fe69ca12b4c34782f0df9a5",
                "0797d2b90ef8ab784c337907d9b2e0fe5eea028d0b4d0b5092294943de8ee053"),
            ["T_GAZ"] = (287, 345, 0x40, 1,
                "a49dde5cd5ac5660fed4fec11ecf43083dc249785eb78e92fce062868ca914b3",
                "bb96f981e0cb491aa02c5241a14d51d5bc45fad3ad0e1c77340ca50e4f27b123"),
            ["TUTOR"] = (691, 820, 0x80, 2,
                "170bfa34467d0d05f3d8b0bfa95f6881d21ff52408ff893dbfbfa950430a2dfd",
                "e6c4f9c4e0034385cfa7ab33cc094c13130a04cd74457cc9eaf03d89630388ac"),
            ["CRB_3"] = (474, 820, 0x80, 1,
                "9a49767e7a4abbe3f1e75534bb12809b3d32c85a8a632b2ef669a6e4695f3c37",
                "cea5e4c12775a8dd84b095a7f04e4799b6b8e6bccfd3aaf90cc0d483dffba70a"),
            ["LAB_2B"] = (995, 851, 0x80, 2,
                "0f8b5516d8248d1606a98dce8a51e12fffcbb81e84ebf426ed02eb832ed3fa9b",
                "92c88b8fb35af28fe53a8c489d5322807927996ba239670d797f0d6e9cca7a3a"),
            ["CRB_4"] = (994, 735, 0x40, 2,
                "148ea295a4423b5237f8ee953ab252c73cd16076ece66913d1ee3e854aa6f020",
                "47bdd3b5694b4fe9cc3ca8c5a0213a61c885d562b0ff2fbd57313515c65b18ae")
        };

    /// <summary>BAR's CLUT as stored, R | G &lt;&lt; 8 | B &lt;&lt; 16 | A &lt;&lt; 24 (pins.py).</summary>
    private static readonly uint[] BarClut =
    [
        0x00000000, 0x18141616, 0x272C3036, 0x27142038, 0x392C323A, 0x02363A3E, 0x48323840, 0x27363C42,
        0x5A3A4248, 0x7140464E, 0x2742484E, 0x033E4850, 0x44444C54, 0x26485056, 0x26545C62, 0x277A8894
    ];

    /// <summary>
    ///     ⚑ Every PS2 automap decodes, routed on its texel transfer's DPSM: the 10 direct and 44 swizzled levels, every
    ///     header and transfer field as both reports pin them, and six levels' index rasters and layer RGBA byte for byte as
    ///     the Python decoder computed them (the direct odd-width BAR and T_GAZ, the two-packet TUTOR, LAB_2B and CRB_4, the
    ///     one-packet CRB_3), BAR's CLUT word for word.
    /// </summary>
    [Fact]
    public async Task EveryPs2Automap_DecodesByItsTransfer()
    {
        var build = Require(RealAssetPaths.Consoles.BrotherhoodOfSteelPs2Build(), "DATA",
            "Fallout: Brotherhood of Steel PS2 build tree");
        var token = TestContext.Current.CancellationToken;
        await using var source = BosLevelWorldSource.Open(build, 1);
        var catalog = await source.LoadCatalogAsync(token);
        Assert.Equal(Levels, catalog.Entries.Count);
        var direct = new List<string>();
        var swizzled = 0;
        var gifs = new Dictionary<int, int>();
        var packets = new Dictionary<int, int>();
        var pinned = 0;

        foreach (var entry in catalog.Entries)
        {
            var automap = await Ps2AutomapAsync(source, entry, token);
            var code = Code(entry.Id);
            Assert.Equal(BosPlatform.Ps2, automap.Platform);
            Assert.Equal(0x2450u, automap.Flags);
            Assert.Equal(2 * ((automap.Width + 127) / 128), automap.TextureBufferWidth);
            Assert.Equal(BosGsLayout.Psmt4, (int)((automap.Packed >> 6) & 0x3F));
            Assert.Equal(Log2Ceiling(automap.Width), (int)((automap.Packed >> 12) & 0xF));
            Assert.Equal(Log2Ceiling(automap.Height), (int)((automap.Packed >> 16) & 0xF));
            Assert.Equal(1u, (automap.Packed >> 20) & 1);
            Assert.Equal(0u, (automap.Packed >> 21) & 3);
            Assert.Equal(32 * (automap.TextureBufferWidth / 2) * ((automap.Height + 127) / 128) + 5,
                automap.AllocationBlocks);
            if (automap.Form == BosAutomapForm.Ps2Direct)
            {
                direct.Add(code);
                Assert.Equal(automap.TextureBufferWidth, automap.TransferBufferWidth);
                Assert.Equal(automap.Width * automap.Height, automap.TransferWidth * automap.TransferHeight);
                Assert.Equal(1, automap.TexelPackets);
            }
            else
            {
                Assert.Equal(BosAutomapForm.Ps2Swizzled, automap.Form);
                swizzled++;
                Assert.Equal(automap.TextureBufferWidth / 2, automap.TransferBufferWidth);
                Assert.Equal(64 * automap.TransferBufferWidth, automap.TransferWidth);
                Assert.Equal(32 * ((automap.Height + 127) / 128), automap.TransferHeight);
            }

            gifs[automap.GifOffset] = gifs.GetValueOrDefault(automap.GifOffset) + 1;
            packets[automap.TexelPackets] = packets.GetValueOrDefault(automap.TexelPackets) + 1;
            if (Pins.TryGetValue(code, out var pin))
            {
                pinned++;
                Assert.Equal((pin.Width, pin.Height, pin.Gif, pin.Packets),
                    (automap.Width, automap.Height, automap.GifOffset, automap.TexelPackets));
                Assert.Equal(pin.Indices, Sha256(automap.Indices));
                Assert.Equal(pin.Rgba, Sha256(automap.Rgba));
            }

            if (code == "BAR")
            {
                Assert.Equal(BarClut, automap.Palette);
            }
        }

        Assert.Equal(DirectLevels, direct.Order(StringComparer.Ordinal));
        Assert.Equal(44, swizzled);
        Assert.Equal(27, gifs[0x40]);
        Assert.Equal(27, gifs[0x80]);
        Assert.Equal(26, packets[1]);
        Assert.Equal(28, packets[2]);
        Assert.Equal(Pins.Count, pinned);
    }

    /// <summary>
    ///     ⚑ Every Xbox automap (53; LAB_2b has no Xbox world) is a P8 texture of its PS2 twin's size, flags 0xC454, and the
    ///     two index rasters agree: NMI at least 0.6 on every level (measured 0.649 to 0.942) and ⛔ at least 0.2 above the
    ///     agreement with the PS2 rows reversed (measured 0.271 or more). Every one draws through the loader's saturation
    ///     boost (bit 0x08 clear on 53 of 53, the verified census of 2026-10-14). Xbox BAR's map is labeled with the assumed
    ///     alpha scale.
    /// </summary>
    [Fact]
    public async Task EveryXboxAutomap_AgreesWithItsPs2Twin()
    {
        var build = Require(RealAssetPaths.Consoles.BrotherhoodOfSteelPs2Build(), "DATA",
            "Fallout: Brotherhood of Steel PS2 build tree");
        var extracted = Require(RealAssetPaths.Consoles.BrotherhoodOfSteelXboxExtracted(), "resx",
            "Fallout: Brotherhood of Steel Xbox extracted tree");
        var token = TestContext.Current.CancellationToken;
        await using var ps2 = BosLevelWorldSource.Open(build, 1);
        await using var xbox = BosLevelWorldSource.Open(extracted, 2);
        var ps2Catalog = await ps2.LoadCatalogAsync(token);
        var xboxCatalog = await xbox.LoadCatalogAsync(token);
        var xboxEntries = xboxCatalog.Entries.Where(static entry => entry.HasMap2D)
            .ToDictionary(static entry => Code(entry.Id), static entry => entry, StringComparer.Ordinal);
        Assert.Equal(Levels - 1, xboxEntries.Count);
        var twins = 0;

        foreach (var entry in ps2Catalog.Entries)
        {
            var code = Code(entry.Id);
            if (!xboxEntries.TryGetValue(code, out var twin))
            {
                Assert.Equal("LAB_2B", code);
                continue;
            }

            var automap = await Ps2AutomapAsync(ps2, entry, token);
            var level = await xbox.LoadLevelAsync(twin.Id, token);
            Assert.NotNull(level);
            Assert.True(BosAutomap.TryRead(level.World, out var p8, out var error), error);
            Assert.Equal(BosAutomapForm.XboxP8, p8.Form);
            Assert.Equal(0xC454u, p8.Flags);
            Assert.True(p8.IsSaturationBoosted, code);
            Assert.Equal((automap.Width, automap.Height), (p8.Width, p8.Height));
            var agreement = Nmi(automap.Indices, p8.Indices);
            var reversed = Nmi(RowsReversed(automap), p8.Indices);
            Assert.True(agreement >= 0.6, $"{code}: NMI {agreement:0.000}");
            Assert.True(agreement - reversed >= 0.2, $"{code}: NMI {agreement:0.000}, rows reversed {reversed:0.000}");
            twins++;
        }

        Assert.Equal(Levels - 1, twins);
        var bar = await xbox.LoadMapAsync(xboxEntries["BAR"], token);
        Assert.NotNull(bar);
        var barAutomap = BosLevelWorldMapBuilder.Layer(bar.Document, BosLevelWorldMapBuilder.AutomapLayerId);
        Assert.NotNull(barAutomap);
        Assert.Equal(BosLevelWorldMapBuilder.AutomapLabel(BosPlatform.Xbox), barAutomap.Label);
    }

    /// <summary>
    ///     ⚑ Every PS2 level's map loads with the automap raster where <see cref="BosLevelWorldFrame.AutomapBounds" /> puts it
    ///     and one start marker per Player1 placement: all 112 stand on a drawn texel, the 54 the 3D view opens at among them;
    ///     ⛔ read with the stored rows top-down, no more than 60 would (55 measured).
    /// </summary>
    [Fact]
    public async Task EveryPs2Map_StandsItsStartsOnDrawnTexels()
    {
        var build = Require(RealAssetPaths.Consoles.BrotherhoodOfSteelPs2Build(), "DATA",
            "Fallout: Brotherhood of Steel PS2 build tree");
        var token = TestContext.Current.CancellationToken;
        await using var source = BosLevelWorldSource.Open(build, 1);
        var catalog = await source.LoadCatalogAsync(token);
        var starts = 0;
        var drawn = 0;
        var opening = 0;
        var reversed = 0;

        foreach (var entry in catalog.Entries)
        {
            var map = await source.LoadMapAsync(entry, token);
            Assert.NotNull(map);
            // Layers by identity (review D-1): the raster layers come first since bos-map-layers.
            var automapLayer = BosLevelWorldMapBuilder.Layer(map.Document, BosLevelWorldMapBuilder.AutomapLayerId);
            var startsLayer = BosLevelWorldMapBuilder.Layer(map.Document, BosLevelWorldMapBuilder.StartsLayerId);
            Assert.NotNull(automapLayer);
            Assert.NotNull(startsLayer);
            var raster = Assert.Single(automapLayer.Rasters);
            Assert.Equal(BosLevelWorldFrame.AutomapBounds(map.Placement), raster.Bounds);
            var placements = map.Level.Placements;
            Assert.NotNull(placements);
            Assert.NotEmpty(startsLayer.Markers);
            foreach (var marker in startsLayer.Markers)
            {
                Assert.True(BosLevelWorldMapBuilder.TryDecodeStart(marker.Id, out var index));
                var placement = placements.Entries[index];
                var column = (int)Math.Floor(map.Placement.Column(placement.X));
                var row = (int)Math.Floor(map.Placement.Row(placement.Y));
                starts++;
                if (IsDrawn(map.Automap, column, row))
                {
                    drawn++;
                    if (marker.CategoryIndex == BosLevelWorldMapBuilder.OpeningStartCategory)
                    {
                        opening++;
                    }
                }

                if (IsDrawn(map.Automap, column, map.Automap.Height - 1 - row))
                {
                    reversed++;
                }
            }
        }

        Assert.Equal(112, starts);
        Assert.Equal(112, drawn);
        Assert.Equal(Levels, opening);
        Assert.InRange(reversed, 0, 60);
    }

    private static async Task<BosAutomap> Ps2AutomapAsync(BosLevelWorldSource source, WorldEntry entry,
        CancellationToken token)
    {
        var level = await source.LoadLevelAsync(entry.Id, token);
        Assert.NotNull(level);
        Assert.Equal(BosPlatform.Ps2, level.Level.Platform);
        Assert.True(BosAutomap.TryRead(level.World, out var automap, out var error), error);
        return automap;
    }

    private static bool IsDrawn(BosAutomap automap, int column, int row)
    {
        return column >= 0 && row >= 0 && column < automap.Width && row < automap.Height &&
               automap.GsAlphaAt(column, row) >= BosAutomap.DrawnAlpha;
    }

    /// <summary>The normalized mutual information I / sqrt(H_a H_b) of two index rasters of equal length.</summary>
    private static double Nmi(byte[] a, byte[] b)
    {
        Assert.Equal(a.Length, b.Length);
        var joint = new int[256 * 256];
        var countA = new int[256];
        var countB = new int[256];
        for (var k = 0; k < a.Length; k++)
        {
            joint[(a[k] << 8) | b[k]]++;
            countA[a[k]]++;
            countB[b[k]]++;
        }

        double total = a.Length;
        var entropyA = Entropy(countA, total);
        var entropyB = Entropy(countB, total);
        var information = 0.0;
        for (var i = 0; i < joint.Length; i++)
        {
            if (joint[i] > 0)
            {
                information += joint[i] / total *
                               Math.Log(joint[i] * total / ((double)countA[i >> 8] * countB[i & 0xFF]));
            }
        }

        return entropyA > 0 && entropyB > 0 ? information / Math.Sqrt(entropyA * entropyB) : 0;
    }

    private static double Entropy(int[] counts, double total)
    {
        var entropy = 0.0;
        foreach (var count in counts)
        {
            if (count > 0)
            {
                entropy -= count / total * Math.Log(count / total);
            }
        }

        return entropy;
    }

    private static byte[] RowsReversed(BosAutomap automap)
    {
        var reversed = new byte[automap.Indices.Length];
        for (var v = 0; v < automap.Height; v++)
        {
            Array.Copy(automap.Indices, v * automap.Width, reversed, (automap.Height - 1 - v) * automap.Width,
                automap.Width);
        }

        return reversed;
    }

    private static int Log2Ceiling(int value)
    {
        var log = 0;
        while (1 << log < value)
        {
            log++;
        }

        return log;
    }

    private static string Sha256(byte[] bytes)
    {
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    private static string Code(string entryId)
    {
        return entryId[(entryId.LastIndexOf('/') + 1)..].ToUpperInvariant();
    }

    private static string Require(string? directory, string dataRoot, string what)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(directory is null, RealAssetPaths.SkipMessage(what));
        Assert.SkipWhen(!Directory.Exists(Path.Combine(directory, dataRoot)), RealAssetPaths.SkipMessage(what));
        return directory;
    }
}
