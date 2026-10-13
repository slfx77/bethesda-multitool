using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the object alpha rule's measured tables (<see cref="BosObjectAlphaTable" />)
///     and of the standalone export, over the staged build trees of both discs. Every figure was measured beforehand by
///     TestOutput/bos-objalpha-impl-20261012/scratch/scripts (census_meshes.py, census_bindings.py over the OBJ-ALPHA
///     verifier's pair cache, census_polarity.py, census_standalone.py), Python written from the spec and the reports,
///     never from the code under test.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BosObjectAlphaRetailTests
{
    /// <summary>The largest section read whole (the S8 readers' bound; the largest retail mesh is 198,094 bytes).</summary>
    private const int MaximumMeshBytes = 4 * 1024 * 1024;

    /// <summary>Spec 15.1: the per-class slot type tables (slot i at record +0x30 + 4 i).</summary>
    private static readonly Dictionary<uint, int[]> ClassSlots = new()
    {
        [0] = [1, 2, 2, 1, 2],
        [1] = [1, 2, 2, 1, 2, 2, 2, 2, 2, 3],
        [2] = [1, 2, 2, 3, 3, 3],
        [3] = [1, 2, 2, 3],
        [4] = [1, 2, 2, 0, 1, 2, 2, 1, 2, 0],
        [13] = [1, 2, 2, 0, 1, 2, 2, 1, 2, 0],
        [6] = [3, 3, 2],
        [12] = [1, 2, 2, 1, 1, 1, 2, 2, 2]
    };

    /// <summary>
    ///     ⚑ The Xbox mesh's <c>+0x10</c> flags give the PS2 twin's ALPHA_1 class on 636 of the 648 mesh tags both discs
    ///     share (0x10 -> 0x09, 0x18 -> 0x29, 0x08 -> 0x48, else 0x01), and the table's 12 exceptions are exactly the tags it
    ///     misses, so <see cref="BosObjectAlphaTable.XboxClass" /> gives the PS2 class on 648 of 648. The Xbox flags byte is
    ///     the PS2 flags' low byte on all 648; the PS2 classes by tag are 0x01 455, 0x09 110, 0x29 56, 0x48 27, one class per
    ///     tag. ⛔ Rivals: "0x88 additive, else 0x01" misses 170 tags, "0x10 environment, else 0x01" 83.
    /// </summary>
    [Fact]
    public void TheXboxFlagsGiveThePs2ClassAndTheTableClosesTheRest()
    {
        var ps2 = Ps2MeshHeads();
        var xbox = new Dictionary<uint, HashSet<byte>>();
        foreach (var section in BosMeshRetailCorpus.Sections(BosMeshRetailCorpus.RequireXboxResx(), out _, out _))
        {
            if (section.Section.Size > MaximumMeshBytes)
            {
                continue;
            }

            var bytes = BosMeshRetailCorpus.Read(section);
            if (BosXboxMesh.IsMesh(bytes))
            {
                Add(xbox, section.Section.Tag, bytes[BosXboxMesh.RenderFlagsOffset]);
            }
        }

        var both = ps2.Keys.Intersect(xbox.Keys).ToList();
        Assert.Equal((648, 648, 648), (ps2.Count, xbox.Count, both.Count));
        Assert.All(ps2.Values, static head => Assert.Single(head.Classes));
        Assert.Equal("Translucent 455, Environment 110, FixedAdditive 56, Additive 27",
            string.Join(", ", ps2.Values.GroupBy(static head => head.Classes.Single()).OrderByDescending(static g => g.Count())
                .Select(static group => group.Key + " " + group.Count())));
        Assert.Equal(648, both.Count(tag => xbox[tag].SetEquals(ps2[tag].FlagLowBytes)));

        var flagMisses = both.Where(tag => xbox[tag].Any(flags =>
            BosObjectAlphaTable.XboxFlagClass(flags) != ps2[tag].Classes.Single())).ToHashSet();
        Assert.True(flagMisses.SetEquals(BosObjectAlphaTable.XboxClassExceptions.Keys));
        Assert.Equal(648, both.Count(tag => xbox[tag].All(flags =>
            BosObjectAlphaTable.XboxClass(tag, flags, out _) == ps2[tag].Classes.Single())));

        Assert.Equal(170, both.Count(tag => xbox[tag].Any(flags =>
            ((flags & 0x88) != 0 ? BosObjectAlphaClass.Additive : BosObjectAlphaClass.Translucent) !=
            ps2[tag].Classes.Single())));
        Assert.Equal(83, both.Count(tag => xbox[tag].Any(flags =>
            ((flags & 0x10) != 0 ? BosObjectAlphaClass.Environment : BosObjectAlphaClass.Translucent) !=
            ps2[tag].Classes.Single())));
    }

    /// <summary>
    ///     ⚑ Over the default-visible submeshes of every PS2 mesh content, exactly three tags draw a context-1 batch with
    ///     blending off (PRIM 0x11C), on every such batch: 90B64264 (apple) 29, BF8FDF63 (Chain-Link Gate) 5, E17D69FC
    ///     (hardwood) 29; the table lists exactly those. ⛔ Control: every other mesh draws every context-1 batch blended.
    /// </summary>
    [Fact]
    public void ThreePs2MeshesDrawEveryBaseBatchWithBlendingOff()
    {
        var data = BosMeshRetailCorpus.RequirePs2Data();
        var unblended = new Dictionary<uint, (int Blended, int Unblended)>();
        var blendedOnly = new HashSet<uint>();
        foreach (var section in BosMeshRetailCorpus.Sections(data, out _, out _))
        {
            var head = BosMeshRetailCorpus.Read(section, BosMeshRetailCorpus.HeadLength);
            if (!BosPs2Mesh.TryReadLayout(head, section.Section.Size, out _, out _) ||
                unblended.ContainsKey(section.Section.Tag) || blendedOnly.Contains(section.Section.Tag))
            {
                continue;
            }

            var mesh = BosPs2Mesh.Parse(BosMeshRetailCorpus.Read(section), section.Relative);
            var prims = BosObjectAlpha.CountPrims(mesh, mesh.DefaultVisibleMask);
            if (prims.Unblended > 0)
            {
                unblended.Add(section.Section.Tag, prims);
            }
            else
            {
                blendedOnly.Add(section.Section.Tag);
            }
        }

        Assert.True(unblended.Keys.ToHashSet().SetEquals(BosObjectAlphaTable.UnblendedMeshes));
        Assert.Equal((0, 29), unblended[0x90B64264]);
        Assert.Equal((0, 5), unblended[0xBF8FDF63]);
        Assert.Equal((0, 29), unblended[0xE17D69FC]);
        Assert.Equal(645, blendedOnly.Count);
    }

    /// <summary>
    ///     ⚑ The binding table IS the DDF pair census: the (mesh, texture) pairs of the 55 PS2 DDFs by the slot tables (each
    ///     type-1 slot with the first type-2 slot after it; class 1's <c>+0xB8</c> / <c>+0xBC</c>), the class-3 records whose
    ///     <c>+0xC0</c> is not 0 left out as the fix-up 0x0012F808 leaves them: 738 pairs, 179 with no PS2 mesh, 34 without a
    ///     texture, 1 whose texture does not decode, 524 resolving (the verifier's binding figures). They bind 437 textures;
    ///     the 9 bound only to ALPHA_1 0x48 meshes and the 53 bound to no 0x01 mesh and not only to 0x48 are exactly the
    ///     table's, every other bound texture reads Transparency. ⛔ Control: with the skipped class-3 records the census is
    ///     830 pairs, 616 resolving, 92 more.
    /// </summary>
    [Fact]
    public void TheDdfPairCensusIsTheBindingTable()
    {
        var data = BosMeshRetailCorpus.RequirePs2Data();
        var meshes = Ps2MeshHeads();
        var textures = new HashSet<uint>();
        foreach (var section in BosMeshRetailCorpus.Sections(data, out _, out _))
        {
            if (section.Section.Size > BosTexture.HeaderLength + ushort.MaxValue * 16L + BosTexture.MaximumTrailingPadLength ||
                textures.Contains(section.Section.Tag))
            {
                continue;
            }

            if (BosTexture.TryParse(BosMeshRetailCorpus.Read(section), section.Relative, out _, out _))
            {
                textures.Add(section.Section.Tag);
            }
        }

        var fixedUp = new HashSet<(uint Mesh, uint Texture)>();
        var skipped = new HashSet<(uint Mesh, uint Texture)>();
        var files = 0;
        foreach (var path in Directory.EnumerateFiles(data, "*", SearchOption.AllDirectories)
                     .Where(static file => string.Equals(Path.GetExtension(file), ".ddf", StringComparison.OrdinalIgnoreCase)))
        {
            var bytes = File.ReadAllBytes(path);
            Assert.True(BosDataFile.TryParse(bytes, path, out var dataFile, out var error), error);
            files++;
            foreach (var record in dataFile.Records)
            {
                Pairs(record.Type, BosDataFile.Read(bytes, record), fixedUp, skipped);
            }
        }

        Assert.Equal(55, files);
        var resolving = fixedUp.Where(pair => meshes.ContainsKey(pair.Mesh) && pair.Texture != 0 &&
                                              textures.Contains(pair.Texture)).ToList();
        Assert.Equal(738, fixedUp.Count);
        Assert.Equal(179, fixedUp.Count(pair => !meshes.ContainsKey(pair.Mesh)));
        Assert.Equal(34, fixedUp.Count(pair => meshes.ContainsKey(pair.Mesh) && pair.Texture == 0));
        Assert.Equal(1, fixedUp.Count(pair => meshes.ContainsKey(pair.Mesh) && pair.Texture != 0 &&
                                              !textures.Contains(pair.Texture)));
        Assert.Equal(524, resolving.Count);

        var classes = resolving.GroupBy(static pair => pair.Texture)
            .ToDictionary(static group => group.Key, group => group.Select(pair => meshes[pair.Mesh].Classes.Single()).ToHashSet());
        Assert.Equal(437, classes.Count);
        var additive = classes.Where(static pair => pair.Value.All(static c => c == BosObjectAlphaClass.Additive))
            .Select(static pair => pair.Key).ToHashSet();
        var auxiliary = classes.Where(static pair => !pair.Value.Contains(BosObjectAlphaClass.Translucent) &&
                                                     !pair.Value.All(static c => c == BosObjectAlphaClass.Additive))
            .Select(static pair => pair.Key).ToHashSet();
        Assert.True(additive.SetEquals(BosObjectAlphaTable.AdditiveTextures));
        Assert.True(auxiliary.SetEquals(BosObjectAlphaTable.AuxiliaryTextures));
        Assert.All(classes.Keys.Except(additive).Except(auxiliary), static tag =>
            Assert.Equal(BosObjectTextureBinding.Transparency, BosObjectAlphaTable.Binding(tag)));

        var all = fixedUp.Union(skipped).ToList();
        Assert.Equal(830, all.Count);
        Assert.Equal(616, all.Count(pair => meshes.ContainsKey(pair.Mesh) && pair.Texture != 0 &&
                                            textures.Contains(pair.Texture)));
    }

    /// <summary>
    ///     ⚑ The oracle outside the tables: for every PS2 TFX-3 texture whose Xbox twin (the same tag) has the same index
    ///     image (the first section decoding per tag on each disc, in clump order), the Xbox palette alpha of every
    ///     used entry is a' = 2a on exactly the 7 additive textures checkable this way (51D7D45F, A12D5EC7, AB6334CA,
    ///     AF92C940, AFEF6DFC, C2DF853D, F8275956) and a' = (256 - 2a) &amp; 0xFF on the 539 others (46 auxiliary, 323 bound
    ///     to 0x01, 3 of them reading both ways, 170 bound to no object mesh); no twin reads neither way. ⛔ Control: the
    ///     world rule a' = 2a - 1 fits no used entry above 0.
    /// </summary>
    [Fact]
    public void TheXboxStoresOnlyTheAdditiveTexturesUninverted()
    {
        var ps2 = FirstTextures(BosMeshRetailCorpus.RequirePs2Data(),
            static (bytes, name) => BosTexture.TryParse(bytes, name, out var texture, out _) ? texture : null);
        var xbox = FirstTextures(BosMeshRetailCorpus.RequireXboxResx(),
            static (bytes, name) => BosXboxTexture.TryParse(bytes, name, out var texture, out _) ? texture : null);

        var same = new HashSet<uint>();
        var inverted = new HashSet<uint>();
        var neither = new HashSet<uint>();
        var worldRule = 0;
        foreach (var (tag, twin) in ps2)
        {
            if (!twin.IsHighlight2 || twin.Indices is not { } indices || twin.Clut is not { } clut ||
                !xbox.TryGetValue(tag, out var stored) || !twin.IsFullyCovered ||
                (stored.Width, stored.Height) != (twin.Width, twin.Height) || !stored.Indices.AsSpan().SequenceEqual(indices))
            {
                continue;
            }

            var pairs = indices.Distinct()
                .Select(index => (A: (int)(clut[index] >> 24), Stored: (int)(stored.Palette[index] >> 24))).ToList();
            var isSame = pairs.All(static p => p.Stored == ((2 * p.A) & 0xFF));
            var isInverted = pairs.All(static p => p.Stored == ((256 - 2 * p.A) & 0xFF));
            worldRule += pairs.Count(static p => p.A > 0 && p.Stored == 2 * p.A - 1);
            if (isSame && !isInverted)
            {
                same.Add(tag);
            }
            else if (isInverted)
            {
                inverted.Add(tag);
            }
            else
            {
                neither.Add(tag);
            }
        }

        uint[] checkable = [0x51D7D45F, 0xA12D5EC7, 0xAB6334CA, 0xAF92C940, 0xAFEF6DFC, 0xC2DF853D, 0xF8275956];
        Assert.True(same.SetEquals(checkable));
        Assert.True(same.IsSubsetOf(BosObjectAlphaTable.AdditiveTextures));
        Assert.Empty(inverted.Intersect(BosObjectAlphaTable.AdditiveTextures));
        Assert.Empty(neither);
        Assert.Equal(539, inverted.Count);
        Assert.Equal(0, worldRule);
    }

    /// <summary>
    ///     ⚑ The standalone export (<c>sprite render</c>'s route, each section's binding by its tag): of the 2,983 PS2
    ///     sections, 352 are TFX 0 (2 flag, 347 graded, 3 true colour) and export as before; of the 2,631 TFX 3, the 2,242
    ///     whose every covered alpha is exactly 1 (2,176 Transparency, 66 Auxiliary) export opaque (checked texel by texel
    ///     on the fully covered ones), and of the 389
    ///     graded (200 Transparency, 148 Auxiliary, 41 Additive) the export changes on 189, 148 and 19 against the old
    ///     TFX-blind lowering (the section read as TFX 0). Every fully covered TFX-3 CLUT section's alpha equals the rule
    ///     written out here (holes 0; Additive At x 255 / 128; Auxiliary 255; Transparency 255 at At &lt;= 1, else
    ///     (128 - At) x 255 / 128).
    /// </summary>
    [Fact]
    public void EveryHighlight2TextureExportsByTheObjectRule()
    {
        var data = BosMeshRetailCorpus.RequirePs2Data();
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var changed = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var checkedTexels = 0L;
        var mismatches = 0L;
        var flagNotOpaque = 0L;
        foreach (var section in BosMeshRetailCorpus.Sections(data, out _, out _))
        {
            if (section.Section.Size > BosTexture.HeaderLength + ushort.MaxValue * 16L + BosTexture.MaximumTrailingPadLength)
            {
                continue;
            }

            var bytes = BosMeshRetailCorpus.Read(section);
            if (!BosTexture.IsTexture(bytes))
            {
                continue;
            }

            var binding = BosObjectAlphaTable.Binding(section.Section.Tag);
            var texture = BosTexture.Parse(bytes, section.Relative, binding);
            if (!texture.IsHighlight2)
            {
                Increment(counts, ModulateKind(texture));
                continue;
            }

            var kind = string.Concat(binding.ToString(), texture.AlphaIsFlag ? " flag" : " graded");
            Increment(counts, kind);
            var modulate = (byte[])bytes.Clone();
            BinaryPrimitives.WriteUInt32LittleEndian(modulate.AsSpan(0x0C), texture.Packed & ~(3u << 21));
            if (!BosTexture.Parse(modulate, section.Relative).Rgba.AsSpan().SequenceEqual(texture.Rgba))
            {
                Increment(changed, kind);
            }

            if (!texture.IsFullyCovered || texture.Clut is not { } clut || texture.Indices is not { } indices)
            {
                continue;
            }

            for (var t = 0; t < indices.Length; t++)
            {
                var alpha = texture.Rgba[t * 4 + 3];
                mismatches += alpha == Expected(binding, (int)(clut[indices[t]] >> 24)) ? 0 : 1;
                flagNotOpaque += texture.AlphaIsFlag && alpha != 255 ? 1 : 0;
            }

            checkedTexels += indices.Length;
        }

        Assert.Equal("Additive graded 41, Auxiliary flag 66, Auxiliary graded 148, Transparency flag 2176, " +
                     "Transparency graded 200, tfx0 flag 2, tfx0 graded 347, tfx0 truecolor 3", Join(counts));
        Assert.Equal("Additive graded 19, Auxiliary graded 148, Transparency graded 189", Join(changed));
        Assert.True(checkedTexels > 0);
        Assert.Equal((0L, 0L), (mismatches, flagNotOpaque));
    }

    /// <summary>The first section per tag that <paramref name="decode" /> reads, in clump and section order.</summary>
    private static Dictionary<uint, T> FirstTextures<T>(string root, Func<byte[], string, T?> decode)
        where T : class
    {
        var first = new Dictionary<uint, T>();
        foreach (var section in BosMeshRetailCorpus.Sections(root, out _, out _))
        {
            if (first.ContainsKey(section.Section.Tag) || section.Section.Size > MaximumMeshBytes)
            {
                continue;
            }

            if (decode(BosMeshRetailCorpus.Read(section), section.Relative) is { } texture)
            {
                first.Add(section.Section.Tag, texture);
            }
        }

        return first;
    }

    /// <summary>A TFX-0 section's census kind: true colour, flag (every covered alpha 0 or 1) or graded.</summary>
    private static string ModulateKind(BosTexture texture)
    {
        if (texture.IsTrueColour)
        {
            return "tfx0 truecolor";
        }

        return texture.AlphaIsFlag ? "tfx0 flag" : "tfx0 graded";
    }

    /// <summary>The rule, written out independently: holes 0; Additive At x 255 / 128; Auxiliary 255; else a transparency.</summary>
    private static int Expected(BosObjectTextureBinding binding, int at)
    {
        if (at >= 0x7F)
        {
            return 0;
        }

        return binding switch
        {
            BosObjectTextureBinding.Additive => Math.Min(255, (at * 255 + 64) / 128),
            BosObjectTextureBinding.Auxiliary => 255,
            _ => at <= 1 ? 255 : Math.Min(255, ((128 - at) * 255 + 64) / 128)
        };
    }

    /// <summary>Every PS2 mesh tag's ALPHA_1 classes and +0x10 flags low bytes, from each section's head.</summary>
    private static Dictionary<uint, MeshHead> Ps2MeshHeads()
    {
        var heads = new Dictionary<uint, MeshHead>();
        foreach (var section in BosMeshRetailCorpus.Sections(BosMeshRetailCorpus.RequirePs2Data(), out _, out _))
        {
            var head = BosMeshRetailCorpus.Read(section, BosMeshRetailCorpus.HeadLength);
            if (!BosPs2Mesh.TryReadLayout(head, section.Section.Size, out _, out _))
            {
                continue;
            }

            if (!heads.TryGetValue(section.Section.Tag, out var entry))
            {
                entry = new MeshHead();
                heads.Add(section.Section.Tag, entry);
            }

            entry.Classes.Add(BosObjectAlpha.Classify(BinaryPrimitives.ReadUInt64LittleEndian(head.AsSpan(BosPs2Mesh.Alpha1Offset))));
            entry.FlagLowBytes.Add(head[BosPs2Mesh.FlagsOffset]);
        }

        return heads;
    }

    /// <summary>
    ///     A record's (mesh, texture) pairs by its class's slot table (see <see cref="TheDdfPairCensusIsTheBindingTable" />),
    ///     into <paramref name="fixedUp" />, or its <c>+0x30</c> / <c>+0x34</c> pair into <paramref name="skipped" /> for a
    ///     class-3 record whose <c>+0xC0</c> is not 0. A mesh tag of 0 makes no pair.
    /// </summary>
    private static void Pairs(uint type, ReadOnlySpan<byte> payload, HashSet<(uint, uint)> fixedUp,
        HashSet<(uint, uint)> skipped)
    {
        if (!ClassSlots.TryGetValue(type, out var table))
        {
            return;
        }

        if (type == 3 && payload.Length >= 0xC4 && BinaryPrimitives.ReadUInt32LittleEndian(payload[0xC0..]) != 0)
        {
            var mesh = BinaryPrimitives.ReadUInt32LittleEndian(payload[0x30..]);
            if (mesh != 0)
            {
                skipped.Add((mesh, BinaryPrimitives.ReadUInt32LittleEndian(payload[0x34..])));
            }

            return;
        }

        for (var i = 0; i < table.Length; i++)
        {
            if (table[i] != 1 || 0x30 + 4 * i + 4 > payload.Length)
            {
                continue;
            }

            var mesh = BinaryPrimitives.ReadUInt32LittleEndian(payload[(0x30 + 4 * i)..]);
            var texture = 0u;
            for (var j = i + 1; j < table.Length; j++)
            {
                if (table[j] != 2)
                {
                    continue;
                }

                if (0x30 + 4 * j + 4 <= payload.Length)
                {
                    texture = BinaryPrimitives.ReadUInt32LittleEndian(payload[(0x30 + 4 * j)..]);
                }

                break;
            }

            if (mesh != 0)
            {
                fixedUp.Add((mesh, texture));
            }
        }

        if (type == 1 && payload.Length >= 0xC0)
        {
            var mesh = BinaryPrimitives.ReadUInt32LittleEndian(payload[0xB8..]);
            if (mesh != 0)
            {
                fixedUp.Add((mesh, BinaryPrimitives.ReadUInt32LittleEndian(payload[0xBC..])));
            }
        }
    }

    private static void Add(Dictionary<uint, HashSet<byte>> map, uint tag, byte value)
    {
        if (!map.TryGetValue(tag, out var set))
        {
            set = [];
            map.Add(tag, set);
        }

        set.Add(value);
    }

    private static void Increment(SortedDictionary<string, int> counts, string key)
    {
        counts[key] = counts.GetValueOrDefault(key) + 1;
    }

    private static string Join(SortedDictionary<string, int> counts)
    {
        return string.Join(", ", counts.Select(static pair =>
            pair.Key + " " + pair.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }

    /// <summary>One PS2 mesh tag's ALPHA_1 classes and flags low bytes over its sections.</summary>
    private sealed class MeshHead
    {
        public HashSet<BosObjectAlphaClass> Classes { get; } = [];

        public HashSet<byte> FlagLowBytes { get; } = [];
    }
}
