using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Modeling.Shadowkey;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Shadowkey.ShadowkeyModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Shadowkey;

/// <summary>
///     Bucket B (<c>RUN_BUCKET_B=1</c>) for the color-key rules reverse-engineered from <c>6R51.APP</c> on 2026-10-12, on the
///     retail Shadowkey application directory. Every figure was measured first by the package's own bounded script
///     (<c>TestOutput/shadowkey-colorkey-fix-20261012/scratch/census_skin_key.py</c>, its output beside it), which walks the
///     record words without BMT code; this test walks them again on its own and then checks the readers against the walk.
/// </summary>
/// <remarks>
///     <para>
///         Definitions (record u16 words, little-endian; <c>T</c> the counted texture header's skin-count word, <c>n</c> a
///         texel of skin <c>s</c>): stored = word <c>T + 3 + s x w x h + n</c>, displayed = word
///         <c>T + 4 + s x w x h + n</c> (the game's), keyed = a displayed texel equal to 0x0F0F on all 16 bits.
///     </para>
///     <para>
///         Measured: 226 records, 319 skins, 1,302,848 texels. Key texels: stored 101,118, DISPLAYED 101,090, two words
///         ahead 101,064 (the control shift), each in the same 44 records (so the record count does not discriminate the
///         shift; the texel total and the 15,866 positions whose key state differs between stored and displayed, in 44
///         records, do). Near misses 0x0F0E, 0x1F0F, 0x0E0F and 0x8F0F: none, stored or displayed. The final displayed
///         texel is the sequence-count word on 226 of 226 records. Zones: 21, 13 with a magenta entry (always index 6), 85
///         <c>.ztx</c> texels index it, all in <c>erthcave</c> texture 4, and the <c>.zlu</c> maps it to 0x0F0F at every
///         bank and level. These match the verifier's own census (<c>skin_shift_census.txt</c>, <c>ztx_census.txt</c>).
///     </para>
///     <para>
///         Skies (the sky drawer's window, reverse-engineered and verified 2026-10-12; measured first by
///         <c>scratch/census_sky_window.py</c>): <c>T</c> the texture-header section's first word, stored = word
///         <c>T + 3 + n</c> (counted) or <c>T + 2 + n</c> (uncounted), shown = word <c>T + 4 + n</c>, n below 65,536. The
///         figures equal the sky verifier's census (<c>TestOutput/shadowkey-sky-offset-re-verify-20261012/census.txt</c>).
///     </para>
/// </remarks>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class ShadowkeyColorKeyRetailTests
{
    private const ushort Key = 0x0F0F;

    private static string RequireRoot()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.ShadowkeyRoot();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Shadowkey (system/apps/6R51)"));
        return root;
    }

    private static ShadowkeyModelPack LoadModelPack(string root)
    {
        return ShadowkeyModelPack.Parse(
            File.ReadAllBytes(Path.Combine(root, "models.idx")),
            File.ReadAllBytes(Path.Combine(root, "models.huge")),
            File.ReadAllText(Path.Combine(root, "models.txt")),
            "models.huge");
    }

    /// <summary>
    ///     The pack, walked word by word on its own: 101,090 displayed key texels in 44 records (stored 101,118 and two
    ///     words ahead 101,064, in the same 44); 15,866 positions change key state between stored and displayed. The
    ///     reader's displayed texels equal the walk's on all 319 skins, and every keyed record's document draws exactly
    ///     its displayed key texels at alpha 0 under a MASK material, 101,090 in all.
    /// </summary>
    [Fact]
    public void ThePackDisplays101090KeyTexelsIn44Records_AndTheDocumentsCutExactlyThose()
    {
        var root = RequireRoot();
        var pack = LoadModelPack(root);

        var records = 0;
        var skins = 0;
        long texels = 0;
        var keys = new long[3];
        var keyRecords = new[] { new SortedSet<int>(), new SortedSet<int>(), new SortedSet<int>() };
        long stateChanges = 0;
        var stateRecords = new HashSet<int>();
        long nearMisses = 0;
        var lastIsSequenceCount = 0;
        long documentCutouts = 0;
        foreach (var entry in pack.Entries)
        {
            TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
            var mesh = pack.GetMesh(entry.Index);
            if (mesh is null)
            {
                continue;
            }

            records++;
            var bytes = pack.GetEntryBytes(entry.Index).ToArray();
            var words = new ushort[bytes.Length / 2];
            for (var i = 0; i < words.Length; i++)
            {
                words[i] = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(2 * i));
            }

            int frames = words[1], vertices = words[2], uvs = words[3], faces = words[4];
            var t = 7 + 3 * vertices * frames + 2 * uvs + 6 * faces;
            int count = words[t], width = words[t + 1], height = words[t + 2];
            var n = width * height;
            var sequenceCountWord = t + 3 + count * n;
            Assert.Equal(mesh.Sequences.Count, words[sequenceCountWord]);
            var recordKeys = 0;
            for (var skin = 0; skin < count; skin++)
            {
                skins++;
                var first = t + 3 + skin * n;
                Assert.Equal(words.AsSpan(first + 1, n).ToArray(), mesh.DisplayedSkinTexels(skin));
                for (var i = 0; i < n; i++)
                {
                    texels++;
                    for (var shift = 0; shift < 3; shift++)
                    {
                        if (words[first + i + shift] == Key)
                        {
                            keys[shift]++;
                            keyRecords[shift].Add(entry.Index);
                        }
                    }

                    if ((words[first + i] == Key) != (words[first + i + 1] == Key))
                    {
                        stateChanges++;
                        stateRecords.Add(entry.Index);
                    }

                    if (words[first + i + 1] is 0x0F0E or 0x1F0F or 0x0E0F or 0x8F0F)
                    {
                        nearMisses++;
                    }
                }

                recordKeys += mesh.KeyedTexelCount(skin);
            }

            if (mesh.DisplayedSkinTexels(count - 1)[^1] == words[sequenceCountWord])
            {
                lastIsSequenceCount++;
            }

            if (recordKeys == 0)
            {
                continue;
            }

            var document = ReadMesh(bytes, path: $"{entry.Index:000}_{entry.FileName}").Document;
            for (var skin = 0; skin < document.Images.Count; skin++)
            {
                var cut = StandardPng(document.Images[skin]).Rgba().Where(static (_, i) => i % 4 == 3)
                    .Count(static alpha => alpha == 0);
                Assert.Equal(mesh.KeyedTexelCount(skin), cut);
                Assert.Equal(cut > 0 ? SceneAlphaMode.Mask : SceneAlphaMode.Opaque, document.Materials[skin].AlphaMode);
                documentCutouts += cut;
            }
        }

        Assert.Equal(226, records);
        Assert.Equal(319, skins);
        Assert.Equal(1_302_848, texels);
        Assert.Equal(101_090, keys[1]);
        Assert.Equal(44, keyRecords[1].Count);
        Assert.Equal(101_090, documentCutouts);
        // Controls: the stored reading and the reading two words ahead count other totals over the same 44 records.
        Assert.Equal(101_118, keys[0]);
        Assert.Equal(101_064, keys[2]);
        Assert.Equal(keyRecords[1], keyRecords[0]);
        Assert.Equal(keyRecords[1], keyRecords[2]);
        Assert.Equal(15_866, stateChanges);
        Assert.Equal(44, stateRecords.Count);
        Assert.Equal(0, nearMisses);
        Assert.Equal(226, lastIsSequenceCount);
        // One record by name: slot 51 displays 11,928 key texels (stored 11,929).
        Assert.Equal(11_928, pack.GetMesh(51)!.KeyedTexelCount(0));
    }

    /// <summary>
    ///     The zone textures: 85 texels in the 21 zones index the magenta palette entry (6), all in erthcave texture 4, and
    ///     the zone reader draws them opaque magenta (no tRNS, no transparent palette index), as the game's .ztx
    ///     rasterizers do. Control: erthcave's light table maps entry 6 to the key value 0x0F0F at every bank and level,
    ///     the table the old reading took as its reason to key it.
    /// </summary>
    [Fact]
    public void Erthcave_Texture4_Draws85TexelsThroughMagentaEntry6_Opaque()
    {
        var root = RequireRoot();

        var hits = new List<(string Zone, int Texture, int Count)>();
        var zonesWithMagenta = 0;
        foreach (var ztx in Directory.GetFiles(root, "*.ztx").Order(StringComparer.OrdinalIgnoreCase))
        {
            var stem = Path.GetFileNameWithoutExtension(ztx);
            var paletteBytes = File.ReadAllBytes(Path.Combine(root, stem + ".pal"));
            if (ShadowkeyZonePalette.FindMagentaIndex(paletteBytes) is not { } magenta)
            {
                continue;
            }

            Assert.Equal(6, magenta);
            zonesWithMagenta++;
            var bank = ShadowkeyTextureBank.Parse(ShadowkeyCompressedFile.Inflate(File.ReadAllBytes(ztx), stem + ".ztx"),
                stem + ".ztx");
            for (var n = 0; n < bank.Count; n++)
            {
                var count = bank.Textures[n].Indices.Count(static index => index == 6);
                if (count > 0)
                {
                    hits.Add((stem.ToLowerInvariant(), n, count));
                }
            }
        }

        Assert.Equal(13, zonesWithMagenta);
        Assert.Equal(new[] { ("erthcave", 4, 85) }, hits);

        var table = ShadowkeyLightTable.Parse(ShadowkeyCompressedFile.Inflate(
            File.ReadAllBytes(Path.Combine(root, "erthcave.zlu")), "erthcave.zlu"), "erthcave.zlu");
        for (var bankIndex = 0; bankIndex < ShadowkeyLightTable.Banks; bankIndex++)
        {
            for (var level = 0; level < ShadowkeyLightTable.Levels; level++)
            {
                Assert.Equal(ShadowkeyLightTable.MagentaEntry, table.Lookup(bankIndex, level, 6));
            }
        }

        var document = ReadRetailZone(root, "erthcave").Document;
        var palette = Assert.Single(document.Palettes);
        Assert.Empty(palette.TransparentIndices);
        Assert.Equal(new ScenePaletteEntry(0xFF, 0x00, 0xFF, 255), palette.Entries[6]);
        var textures = document.Images.Where(static i => i.Source?.Container == ShadowkeyModelImages.TextureContainer)
            .ToList();
        Assert.All(textures, static image => Assert.Empty(StandardPng(image).Alpha));
        var png = StandardPng(textures[4]);
        var rgba = png.Rgba();
        var magentaTexels = Enumerable.Range(0, png.Samples.Length).Where(i => png.Samples[i] == 6).ToList();
        Assert.Equal(85, magentaTexels.Count);
        Assert.All(magentaTexels, i => Assert.Equal(new byte[] { 255, 0, 255, 255 }, rgba.AsSpan(i * 4, 4).ToArray()));
        // The terrain draws each texture through its .zlu rows (zone textures 2026-10-26): every variant material is
        // opaque, magenta included (the rows map index 6 to 0x0F0F, drawn as a color).
        var variants = document.Materials.Where(static m => m.Name.Contains("erthcave.ztx", StringComparison.Ordinal))
            .ToList();
        Assert.NotEmpty(variants);
        Assert.All(variants, static m => Assert.Equal(SceneAlphaMode.Opaque, m.AlphaMode));
    }

    /// <summary>
    ///     The 21 retail skies, walked word by word on their own: the window at record word T + 4 changes 137,096 positions
    ///     of the 12 counted skies against the stored reading (drgnfld, ghstpass, snowline and stouttp 23,559 each, dstar_e
    ///     and dstar_w 12,845, glaciercrawl 9,798, azra 7,368, and delfhide, fearfrst, lakvan and raiders 1, the
    ///     sequence-count word at texel 65,535) and 9 of the 9 uncounted ones (1 each: the sequence-count word 1 at texel
    ///     65,534 against a stored 0; all nine are otherwise 0x0000, so nothing visible changes), with no top nibble set
    ///     and no 0x0F0F anywhere in a window. The reader's window equals the walk's, and each zone's sky image holds
    ///     exactly the window's bytes, unkeyed. Control: one word later than the game's (T + 5) changes 149,930 counted
    ///     positions. Retail cannot tell the uncounted two-word shift from a one-word one (both change 9 positions, all in
    ///     the sequence words); only <c>ShadowkeySkyWindowTests</c> does.
    /// </summary>
    [Fact]
    public void TheSkyWindowChanges137096CountedAnd9UncountedPositions_AndEveryZoneShowsIt()
    {
        var root = RequireRoot();
        const int window = 256 * 256;
        var expected = new SortedDictionary<string, int>(StringComparer.Ordinal)
        {
            ["azra"] = 7368, ["broken1"] = 1, ["broken2"] = 1, ["crypt1"] = 1, ["crypt2"] = 1, ["crypt3"] = 1,
            ["delfhide"] = 1, ["drgnfld"] = 23559, ["dstar_e"] = 12845, ["dstar_w"] = 12845, ["erthcave"] = 1,
            ["fearfrst"] = 1, ["ffarena"] = 1, ["ghstpass"] = 23559, ["glaciercrawl"] = 9798, ["lakvan"] = 1,
            ["lothcav"] = 1, ["raiders"] = 1, ["snowline"] = 23559, ["stouttp"] = 23559, ["twilite"] = 1
        };

        var changed = new SortedDictionary<string, int>(StringComparer.Ordinal);
        long counted = 0;
        long uncounted = 0;
        long countedLater = 0;
        long uncountedOneWord = 0;
        var countedSkies = 0;
        var topNibbleOrKeyWords = 0;
        foreach (var zsk in Directory.GetFiles(root, "*.zsk").Order(StringComparer.OrdinalIgnoreCase))
        {
            TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
            var stem = Path.GetFileNameWithoutExtension(zsk).ToLowerInvariant();
            var name = stem + ".zsk";
            var payload = ShadowkeyCompressedFile.Inflate(File.ReadAllBytes(zsk), name);
            var words = new ushort[payload.Length / 2];
            for (var i = 0; i < words.Length; i++)
            {
                words[i] = BinaryPrimitives.ReadUInt16LittleEndian(payload.AsSpan(2 * i));
            }

            int frames = words[1], vertices = words[2], uvs = words[3], faces = words[4];
            var t = 7 + 3 * vertices * frames + 2 * uvs + 6 * faces;
            var mesh = ShadowkeyMesh.Parse(payload, name, ShadowkeyMesh.DetectTextureHeader(payload, name));
            Assert.Equal(2 * t, mesh.Section("texture-header").Offset);
            var isCounted = mesh.TextureHeader == ShadowkeyTextureHeader.Counted;
            var first = t + (isCounted ? 3 : 2);
            var count = 0;
            for (var n = 0; n < window; n++)
            {
                var shown = words[t + 4 + n];
                if ((shown & 0xF000) != 0 || shown == Key)
                {
                    topNibbleOrKeyWords++;
                }

                if (shown != words[first + n])
                {
                    count++;
                }

                if (isCounted && words[t + 5 + n] != words[first + n])
                {
                    countedLater++;
                }

                if (!isCounted && words[t + 3 + n] != words[first + n])
                {
                    uncountedOneWord++;
                }
            }

            changed[stem] = count;
            if (isCounted)
            {
                countedSkies++;
                counted += count;
            }
            else
            {
                uncounted += count;
            }

            // The reader agrees with the walk, and the zone shows exactly the window.
            Assert.Equal(words.AsSpan(t + 4, window).ToArray(), mesh.SkyTexels());
            Assert.Equal((2 * (t + 4), 2 * window), mesh.SkyTexelBlock());
            var document = ReadRetailZone(root, stem).Document;
            var image = Assert.Single(document.Images, static i =>
                i.Source is { Container: ShadowkeyModelImages.SkinContainer, Location.ElementIdentity: { } element } &&
                element.EndsWith(".zsk:skin:0", StringComparison.Ordinal));
            Assert.Equal(payload.AsSpan(2 * (t + 4), 2 * window).ToArray(), image.Source!.Original!.CopyContent());
            Assert.Equal(ShadowkeyModelImages.SkyWindowLayout(mesh.TextureHeader), image.Source.Descriptor.Layout);
            Assert.Empty(StandardPng(image).Alpha);
        }

        Assert.Equal(12, countedSkies);
        Assert.Equal(0, topNibbleOrKeyWords);
        Assert.Equal(expected.ToArray(), changed.ToArray());
        Assert.Equal(137_096, counted);
        Assert.Equal(9, uncounted);
        // Controls: the window one word later on the counted skies; the one-word shift on the uncounted ones, which
        // retail cannot separate from the game's two words.
        Assert.Equal(149_930, countedLater);
        Assert.Equal(9, uncountedOneWord);
    }

    private static ModelReadResult ReadRetailZone(string root, string stem)
    {
        var source = new FolderAssetSource(root);
        var path = Path.Combine(root, stem + ".zmp");
        var item = new ModelSourceItem(source,
            new AssetEntry(new AssetReference(source.Id, stem + ".zmp"), new FileInfo(path).Length, Provenance: path));
        using var input = File.OpenRead(path);
        var context = new ModelReadContext(item, input, new NoCacheScope());
        return new ShadowkeyZoneModelReader().Read(item, context, CancellationToken.None);
    }
}
