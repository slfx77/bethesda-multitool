using System.Buffers.Binary;
using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the placed objects' texture alpha (OBJ-ALPHA,
///     <see cref="BosLevelSceneFormat.ObjectAlphaRuleId" />) on both discs. Every figure was measured beforehand by
///     TestOutput/bos-objalpha-impl-20261012/scratch/scripts/census_placed.py, a Python mirror of the rule over the S9
///     placement rule (its scripts' placement reader, the resident clump order), the verifier's mesh and texture decoders
///     and the measured tables, never read back from the code under test. Reads are inspection reads but for the one
///     that inspects a PNG: the decision reads the uploaded texels, so both purposes decide alike.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BosLevelSceneObjectAlphaRetailTests
{
    private const string ChainLinkGate = "0xBF8FDF63";

    private const string ChingTsun = "0x0A176E90";

    private const string Cobweb = "0xF8275956";

    private const string Corona19 = "0xAB6318E2";

    private const string FogSmoke = "0xAB5864F1";

    /// <summary>
    ///     ⚑ Every PS2 level: 1,669 drawn object, actor and held-weapon documents (S9c: an actor's document is posed per
    ///     rest animation, 56 more than S9b's 1,496, and 110 weapon documents are new; bmt.bos.level.actor-weapon/3 adds
    ///     the 7 left-hand weapon documents: 117 new weapon documents, 119 weapon documents in all, 2 of them already made
    ///     by placed objects): 0x01 OPAQUE 1,302, MASK 22, BLEND 84; 0x09 OPAQUE 46, MASK 13; 0x29 OPAQUE 131; 0x48 ADDITIVE
    ///     71 (BLEND until bos-map-layers 2026-10-28: the same 71 documents, only the mode's name changes); their 11,414 placements (10,367 plus 1,047 held weapons), 2,226 of them on a record with <c>+0x08</c> bit 4
    ///     (no depth write; S9c scratch/scripts/census_alpha_s9c.py, the OBJ-ALPHA census with S9c's document keys; the 7
    ///     new documents and their 24 placements by
    ///     TestOutput/bos-actor-weapons-20261014/receipts/alpha_new.py, the same rule: 7FC5BA4C / 1C90AA41 in CRB_1A, CRB_1B
    ///     and MILL_B, 7B0323F0 / 45C9A6B3 in MILL_2, MILL_3 and MILL_4, F4634141 / F46324F9 in LAB_BA, every one 0x01 with
    ///     blending on and every uploaded texel at most 1, so OPAQUE as its right-hand twin; the left-hand records' flags
    ///     0x300C and 0x3008 leave bit 4 clear). Pins: CRB_5's Chain-Link Gate (BF8FDF63 / BF8FD563) MASK with blending
    ///     off on its 5 context-1 tags, 150,040 of its 262,144 uploaded texels cut (81,614 at most 1, 30,490 graded, kept
    ///     solid); GARDEN's NPC_chingtsun (0A178A98) BLEND, 8,514 of 77,824 cut; WARE_1's cobweb texture F8275956
    ///     (additive-only) BLEND under 0x48 with 14,772 low and 50,764 graded texels and no hole.
    /// </summary>
    [Fact]
    public async Task EveryPs2Level_DrawsTheCensusModes()
    {
        var root = RequirePs2Build();
        var census = new AlphaCensus();
        foreach (var level in new BosLevelLocator(root).Levels)
        {
            census.Add(level.Code, (await ReadAsync(root, level.DataFilePath, ModelReadPurpose.Inspection)).Document);
        }

        Assert.Equal("Additive Additive 71, Environment Mask 13, Environment Opaque 46, FixedAdditive Opaque 131, " +
                     "Translucent Blend 84, Translucent Mask 22, Translucent Opaque 1302", census.Modes());
        Assert.Equal((1669, 11414L, 2226L), (census.Documents, census.Placements, census.NoDepth));

        var gate = census.Find("CRB_5", ChainLinkGate);
        Assert.Equal(("Translucent", "Mask", true), (gate.Text("alphaClass"), gate.Text("alphaMode"), gate.Flag("unblended")));
        Assert.Equal((0, 5), (gate.Number("blendedTags"), gate.Number("unblendedTags")));
        Assert.Equal((262144, 81614, 30490, 150040), gate.Counts());
        var ching = census.Find("GARDEN", ChingTsun);
        Assert.Equal(("Translucent", "Blend"), (ching.Text("alphaClass"), ching.Text("alphaMode")));
        Assert.Equal((77824, 68577, 733, 8514), ching.Counts());
        var cobwebs = census.FindByTexture("WARE_1", Cobweb);
        Assert.Equal(10, cobwebs.Count);
        Assert.All(cobwebs, static cobweb =>
        {
            Assert.Equal(("Additive", "Additive", true),
                (cobweb.Text("alphaClass"), cobweb.Text("alphaMode"), cobweb.Flag("additiveTexture")));
            Assert.Equal((65536, 14772, 50764, 0), cobweb.Counts());
        });
    }

    /// <summary>
    ///     ⚑ Every Xbox level (LAB_2b refused, no world) draws the Xbox's OWN object alpha (rule
    ///     <c>bmt.bos.level.object-xbox-alpha/2</c>, BOS-XBOX-LIGHT; default.xbe 0x00077EA0): for every placed textured
    ///     document the mode is recomputed here from the bytes alone and equals the row's, under that rule's id: the row's
    ///     mesh render flags (ADDITIVE when &amp; 0x88; OPAQUE when &amp; 0x10 without 0x88, the environment class kept
    ///     opaque until reflect.xpu's alpha output is read), else the texture section read from its clump file by the row's
    ///     offset and size, its P8 header and palette parsed here: MASK when a texel's stored a' gives min(255, 2 a') &lt;=
    ///     0x40 (ALPHA_REF 0x40, GREATER), else OPAQUE. The certain totals stay: 1,641 documents, 11,247 placements, 2,185
    ///     of them without a depth write on the PS2's reading of bit 4 (no mode moves them). Pins (BOS-XBOX-LIGHT tools/m02,
    ///     m03 and m05): Corona_19_IntDiner AB6318E2 (0x48 on the PS2, flags 0) MASK; FOG_smoke AB5864F1 (0x01 on the PS2,
    ///     flags 0x08) ADDITIVE; WARE_1's cobwebs F8275956 ADDITIVE, their PS2 bands (a' / 2) as before; CRB_5's Chain-Link
    ///     Gate BF8FDF63 MASK, its bands as before.
    ///     ⛔ Controls: the PS2 look (<see cref="BosObjectAlpha.Decide" /> over the row's class, blending and bands, the
    ///     drawing of rule /1) decides another mode on documents of the four transitions the census is sure of: 0x29
    ///     OPAQUE to ADDITIVE (1,468 placements), 0x01 BLEND to ADDITIVE (FOG_smoke's 240), 0x48 ADDITIVE to MASK
    ///     (Corona_19's 5) and 0x09 MASK to OPAQUE (the PS2 look's 13 hole-cut environment documents); some environment
    ///     document holds a texel the 0x40 test discards, so alpha testing normal.xpu's alpha there would draw it MASK; the
    ///     cobweb texture read inverted ((256 - a') / 2) would not reproduce its PS2 counts.
    /// </summary>
    [Fact]
    public async Task EveryXboxLevel_DrawsTheXboxsOwnObjectAlpha()
    {
        var root = RequireXboxTree();
        var clumps = Directory.EnumerateFiles(root, "*.clp", SearchOption.AllDirectories)
            .ToDictionary(static path => Path.GetFileName(path), static path => path, StringComparer.OrdinalIgnoreCase);
        var xbox = new AlphaCensus();
        var refused = new List<string>();
        foreach (var level in new BosLevelLocator(root).Levels)
        {
            try
            {
                xbox.Add(level.Code, (await ReadAsync(root, level.DataFilePath, ModelReadPurpose.Inspection)).Document);
            }
            catch (NotSupportedException)
            {
                refused.Add(level.Code);
            }
        }

        Assert.Equal(["LAB_2b"], refused);
        Assert.Equal((1641, 11247L, 2185L), (xbox.Documents, xbox.Placements, xbox.NoDepth));
        var transitions = new HashSet<(string Class, string Ps2, string Xbox)>();
        var environmentWithDiscards = 0;
        foreach (var row in xbox.Rows)
        {
            var flags = row.Number("meshFlags");
            var discarded = Discarded(clumps, row);
            Assert.Equal(XboxMode(flags, discarded), row.Text("alphaMode"));
            Assert.Equal(BosLevelSceneFormat.ObjectXboxAlphaRuleId, row.Text("alphaRule"));
            environmentWithDiscards += (flags & 0x10) != 0 && (flags & 0x88) == 0 && discarded > 0 ? 1 : 0;
            var ps2 = BosObjectAlpha.Decide(Enum.Parse<BosObjectAlphaClass>(row.Text("alphaClass")),
                row.Flag("unblended"), new BosObjectAlphaCounts(row.Number("alphaTexels"), row.Number("alphaLow"),
                    row.Number("alphaGraded"), row.Number("alphaHoles")));
            transitions.Add((row.Text("alphaClass"), ps2.ToString(), row.Text("alphaMode")));
        }

        Assert.All(xbox.Rows.Where(static row => row.Text("meshTag") == Corona19).ToList(),
            static row => Assert.Equal("Mask", row.Text("alphaMode")));
        Assert.Contains(xbox.Rows, static row => row.Text("meshTag") == Corona19);
        Assert.All(xbox.Rows.Where(static row => row.Text("meshTag") == FogSmoke).ToList(),
            static row => Assert.Equal("Additive", row.Text("alphaMode")));
        Assert.Contains(xbox.Rows, static row => row.Text("meshTag") == FogSmoke);
        var gate = xbox.Find("CRB_5", ChainLinkGate);
        Assert.Equal(("Mask", true), (gate.Text("alphaMode"), gate.Flag("unblended")));
        Assert.Equal((262144, 81614, 30490, 150040), gate.Counts());
        var cobweb = xbox.FindByTexture("WARE_1", Cobweb)[0];
        Assert.Equal("Additive", cobweb.Text("alphaMode"));
        Assert.True(cobweb.Flag("additiveTexture"));
        Assert.Equal((65536, 14772, 50764, 0), cobweb.Counts());

        // ⛔ Controls: the PS2 look's transitions, the environment documents the alpha test would cut, and the cobweb
        // read inverted.
        Assert.Contains(("FixedAdditive", "Opaque", "Additive"), transitions);
        Assert.Contains(("Translucent", "Blend", "Additive"), transitions);
        Assert.Contains(("Additive", "Additive", "Mask"), transitions);
        Assert.Contains(("Environment", "Mask", "Opaque"), transitions);
        Assert.NotEqual(0, environmentWithDiscards);
        Assert.NotEqual((65536, 14772, 50764, 0), InvertedCobwebCounts(root));
    }

    /// <summary>
    ///     The Xbox's own mode, written out: 0x88 additive; 0x10 without 0x88 (reflect.xpu, its alpha output not read)
    ///     OPAQUE; else MASK when a texel is discarded, else OPAQUE.
    /// </summary>
    private static string XboxMode(int renderFlags, int discarded)
    {
        if ((renderFlags & 0x88) != 0)
        {
            return "Additive";
        }

        if ((renderFlags & 0x10) != 0)
        {
            return "Opaque";
        }

        return discarded > 0 ? "Mask" : "Opaque";
    }

    /// <summary>
    ///     The texels of the row's texture the Xbox's ALPHA_REF 0x40 GREATER test discards, read here from the clump file:
    ///     u16 width and height, u32 flags (0x4000), u32 data offset, the 1,024-byte RGBA palette, then width x height
    ///     indices; a texel is discarded when min(255, 2 a') of its entry's stored alpha is 0x40 or less.
    /// </summary>
    private static int Discarded(Dictionary<string, string> clumps, DocumentRow row)
    {
        var clump = clumps[Path.GetFileName(row.Text("textureClump").Replace('/', Path.DirectorySeparatorChar))];
        using var stream = File.OpenRead(clump);
        stream.Position = row.Number("textureOffset");
        var bytes = new byte[row.Number("textureSize")];
        stream.ReadExactly(bytes);
        var width = BinaryPrimitives.ReadUInt16LittleEndian(bytes);
        var height = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(2));
        Assert.NotEqual(0u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4)) & 0x4000);
        var data = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(8));
        Assert.Equal(bytes.Length, data + 1024 + width * height);
        var discarded = 0;
        foreach (var index in bytes.AsSpan(data + 1024, width * height))
        {
            discarded += Math.Min(255, 2 * bytes[data + 4 * index + 3]) <= 0x40 ? 1 : 0;
        }

        return discarded;
    }

    /// <summary>
    ///     ⚑ GARDEN, a conversion read: NPC_chingtsun's PNG tRNS gives every palette entry of At &lt;= 1 255 (the body
    ///     opaque) and every entry of At &gt;= 0x7F 0 (the card filler cut), the graded ones 1 - At / 128; the apple and the
    ///     hardwood, drawn with blending off, are MASK over a 0 / 255 tRNS. ⛔ Rival: the old scaled branch would give At 1
    ///     the alpha 2.
    /// </summary>
    [Fact]
    public async Task Ps2Garden_DrawsChingTsunOpaqueWithItsCardsCut()
    {
        var root = RequirePs2Build();
        var level = Assert.Single(new BosLevelLocator(root).Levels, static entry => entry.Code == "GARDEN");
        var document = (await ReadAsync(root, level.DataFilePath, ModelReadPurpose.Conversion)).Document;

        var (material, palette, trns) = Image(document, "#0A178A98");
        Assert.Equal(SceneAlphaMode.Blend, material.AlphaMode);
        Assert.Equal(palette.Entries.Count, trns.Length);
        for (var i = 0; i < trns.Length; i++)
        {
            var at = palette.Entries[i].A;
            Assert.Equal(Transparency(at), trns[i]);
        }

        Assert.Contains(palette.Entries, static entry => entry.A == 1);
        Assert.Contains(palette.Entries, static entry => entry.A >= 0x7F);
        Assert.Equal(2, BosTexture.ScaleAlpha(1));

        string[] masked = ["#90B6290C", "#E17D6224"];
        foreach (var name in masked)
        {
            var (mask, maskPalette, maskTrns) = Image(document, name);
            Assert.Equal(SceneAlphaMode.Mask, mask.AlphaMode);
            Assert.All(Enumerable.Range(0, maskTrns.Length), i =>
                Assert.Equal(maskPalette.Entries[i].A >= 0x7F ? 0 : 255, maskTrns[i]));
        }
    }

    /// <summary>1 - At / 128 with At &lt;= 1 opaque and At &gt;= 0x7F cut, written out here.</summary>
    private static int Transparency(int at)
    {
        if (at >= 0x7F)
        {
            return 0;
        }

        return at <= 1 ? 255 : Math.Min(255, ((128 - at) * 255 + 64) / 128);
    }

    /// <summary>The cobweb texture's Xbox counts read the rival way, (256 - a') / 2, from WARE_1's resident clumps.</summary>
    private static (int, int, int, int) InvertedCobwebCounts(string xboxRoot)
    {
        foreach (var path in Directory.EnumerateFiles(xboxRoot, "*.clp", SearchOption.AllDirectories)
                     .Order(StringComparer.Ordinal))
        {
            using var stream = File.OpenRead(path);
            if (!BosClumpFile.TryOpen(stream, Path.GetFileName(path), out var clump, out _) ||
                !clump.TryFind(0xF8275956, out var section))
            {
                continue;
            }

            var bytes = BosClumpFile.ReadSection(stream, section);
            var stored = new int[256];
            if (!BosXboxTexture.TryCountStoredAlpha(bytes, stored))
            {
                continue;
            }

            var counts = BosObjectAlpha.Counts(BosPlatform.Xbox, stored, false);
            return (counts.Texels, counts.Low, counts.Graded, counts.Holes);
        }

        Assert.Fail("the cobweb texture F8275956 is in no Xbox clump");
        return default;
    }

    /// <summary>The material, palette row and PNG tRNS of the image <paramref name="name" /> (the first material binding it).</summary>
    private static (SceneMaterial Material, ScenePalette Palette, byte[] Trns) Image(ModelDocument document, string name)
    {
        var index = document.Images.Select(static (image, i) => (image, i)).First(pair => pair.image.Name == name).i;
        var material = document.Materials.First(candidate => candidate.Texture?.ImageIndex == index);
        var source = document.Images[index].Source!;
        var palette = document.Palettes[source.PaletteIndex!.Value];
        var png = source.Derivation!.Payload!.CopyContent();
        var at = 8;
        while (at + 12 <= png.Length)
        {
            var length = (int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(at));
            if (System.Text.Encoding.ASCII.GetString(png, at + 4, 4) == "tRNS")
            {
                return (material, palette, png.AsSpan(at + 8, length).ToArray());
            }

            at += 12 + length;
        }

        return (material, palette, Array.Empty<byte>());
    }

    private static async Task<ModelReadResult> ReadAsync(string root, string path, ModelReadPurpose purpose)
    {
        var token = TestContext.Current.CancellationToken;
        await using var source = new FolderAssetSource(root);
        await using var levels = BethesdaSceneWorkflow.OpenLevelCompanions(null);
        var full = Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));
        var item = new ModelSourceItem(source,
            new AssetEntry(new AssetReference(source.Id, path), new FileInfo(full).Length, Provenance: full));
        await using var stream = await item.OpenReadAsync(token);
        var cache = BethesdaModelRegistration.CreateCache();
        try
        {
            var context = new ModelReadContext(item, stream, cache, ModelNativeDetail.Metadata,
                companionResolver: levels.ResolveAsync, purpose: purpose);
            var result = new BosLevelSceneModelReader().Read(item, context, token);
            SceneValidation.ValidateStructure(result.Document, token);
            return result;
        }
        finally
        {
            await cache.DisposeAsync();
        }
    }

    private static string RequirePs2Build()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var build = RealAssetPaths.Consoles.BrotherhoodOfSteelPs2Build();
        Assert.SkipWhen(build is null, RealAssetPaths.SkipMessage("Fallout: Brotherhood of Steel PS2 build tree"));
        Assert.SkipWhen(!Directory.Exists(Path.Combine(build, "DATA")),
            RealAssetPaths.SkipMessage("the PS2 build's DATA tree"));
        return build;
    }

    private static string RequireXboxTree()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var extracted = RealAssetPaths.Consoles.BrotherhoodOfSteelXboxExtracted();
        Assert.SkipWhen(extracted is null, RealAssetPaths.SkipMessage("Fallout: Brotherhood of Steel Xbox tree"));
        Assert.SkipWhen(!Directory.Exists(Path.Combine(extracted, "resx")),
            RealAssetPaths.SkipMessage("the Xbox disc's resx tree"));
        return extracted;
    }

    /// <summary>One drawn document's row, read by column name.</summary>
    private sealed class DocumentRow(string level, JsonArray entry, List<string> columns)
    {
        public string Level { get; } = level;

        public string Text(string column)
        {
            return Value(column)!.GetValue<string>();
        }

        public int Number(string column)
        {
            return Value(column)!.GetValue<int>();
        }

        public bool Flag(string column)
        {
            return Value(column)!.GetValue<bool>();
        }

        public (int Texels, int Low, int Graded, int Holes) Counts()
        {
            return (Number("alphaTexels"), Number("alphaLow"), Number("alphaGraded"), Number("alphaHoles"));
        }

        public JsonNode? Value(string column)
        {
            var index = columns.IndexOf(column);
            Assert.True(index >= 0, column);
            return entry[index];
        }
    }

    /// <summary>The drawn documents of every level read: modes by class, placements, and the rows themselves.</summary>
    private sealed class AlphaCensus
    {
        private readonly List<DocumentRow> _rows = [];
        private readonly SortedDictionary<string, int> _modes = new(StringComparer.Ordinal);

        /// <summary>Every placed textured document read, in read order.</summary>
        public IReadOnlyList<DocumentRow> Rows => _rows;

        public int Documents { get; private set; }

        public long Placements { get; private set; }

        public long NoDepth { get; private set; }

        public void Add(string level, ModelDocument document)
        {
            var row = BosLevelSceneTestSupport.Row(document, BosLevelSceneObjectNativeState.DocumentsKind);
            var columns = row["columns"]!.AsArray().Select(static column => column!.GetValue<string>()).ToList();
            foreach (var entry in row["documents"]!.AsArray().Select(static item => item!.AsArray()))
            {
                var drawn = new DocumentRow(level.ToUpperInvariant(), entry, columns);
                if (drawn.Text("outcome") != "Placed" || drawn.Value("alphaMode") is null)
                {
                    continue;
                }

                _rows.Add(drawn);
                var key = string.Concat(drawn.Text("alphaClass"), " ", drawn.Text("alphaMode"));
                _modes[key] = _modes.GetValueOrDefault(key) + 1;
                Documents++;
                Placements += drawn.Number("placements");
                NoDepth += drawn.Number("noDepthWritePlacements");
            }
        }

        public string Modes()
        {
            return string.Join(", ", _modes.Select(static pair =>
                string.Create(CultureInfo.InvariantCulture, $"{pair.Key} {pair.Value}")));
        }

        public DocumentRow Find(string level, string meshTag)
        {
            return Assert.Single(_rows, row =>
                string.Equals(row.Level, level, StringComparison.OrdinalIgnoreCase) && row.Text("meshTag") == meshTag);
        }

        public List<DocumentRow> FindByTexture(string level, string textureTag)
        {
            return _rows.Where(row => string.Equals(row.Level, level, StringComparison.OrdinalIgnoreCase) &&
                    row.Text("textureTag") == textureTag)
                .ToList();
        }
    }
}
