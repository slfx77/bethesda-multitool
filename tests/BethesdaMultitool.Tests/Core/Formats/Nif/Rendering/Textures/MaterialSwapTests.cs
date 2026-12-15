using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Games;
using Xunit;
using static BethesdaMultitool.Tests.Helpers.EsmTestRecordBuilder;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Textures;

/// <summary>
///     Pins the FO4/FO76 MSWP material-swap plumbing: swaps must fold into
///     <see cref="AlternateTextureSet.VariantKey" /> (so a swapped placement gets its own mesh-cache
///     variant, and can never collide with a shape-override-only re-skin), and the MSWP record's path
///     normalization must land on EXACTLY the form <c>NifTexturePathUtility.Normalize</c> produces for
///     a NIF's baked material path, or a mismatch silently disables every swap. The lookup itself follows
///     Fallout 4's program: exact name first, then wildcards.
/// </summary>
public sealed class MaterialSwapTests
{
    private static KeyValuePair<string, ShapeTextureOverride> Entry(string shape, string? diffuse)
    {
        return new KeyValuePair<string, ShapeTextureOverride>(shape, new ShapeTextureOverride(diffuse, null));
    }

    private static MaterialSwapTable Swaps(params (string From, string To)[] pairs)
    {
        return MaterialSwapTable.Create(pairs.Select(static pair => new MaterialSwapPair(pair.From, pair.To)))!;
    }

    [Fact]
    public void Create_SwapsOnly_ReturnsSetWithSwaps()
    {
        var set = AlternateTextureSet.Create(
            [],
            Swaps(("materials\\architecture\\a.bgsm", "materials\\architecture\\b.bgsm")));

        Assert.NotNull(set);
        Assert.Empty(set.Overrides);
        Assert.NotNull(set.MaterialSwaps);
        Assert.Equal("materials\\architecture\\b.bgsm", set.MaterialSwaps!.Replace("materials\\architecture\\a.bgsm"));
    }

    [Fact]
    public void Create_SwapsOnly_KeyDiffersFromOverridesOnly()
    {
        // A swap-only set must never share a cache variant with a shape-override-only set — the
        // "mswp" hash salt is what guarantees that even for adversarially similar path strings.
        var swapsOnly = AlternateTextureSet.Create(
            [],
            Swaps(("materials\\architecture\\a.bgsm", "materials\\architecture\\b.bgsm")));
        var overridesOnly = AlternateTextureSet.Create(
            [Entry("materials\\architecture\\a.bgsm", "materials\\architecture\\b.bgsm")]);

        Assert.NotEqual(overridesOnly!.VariantKey, swapsOnly!.VariantKey);
    }

    [Fact]
    public void Create_SameSwaps_ShareVariantKey()
    {
        var a = AlternateTextureSet.Create(
            [],
            Swaps(("materials\\x\\a.bgsm", "materials\\x\\b.bgsm"), ("materials\\x\\c.bgsm", "materials\\x\\d.bgsm")));
        var b = AlternateTextureSet.Create(
            [],
            Swaps(("materials\\x\\c.bgsm", "materials\\x\\d.bgsm"), ("materials\\x\\a.bgsm", "materials\\x\\b.bgsm")));

        Assert.Equal(a!.VariantKey, b!.VariantKey);
    }

    [Fact]
    public void Create_DifferentSwaps_ProduceDifferentVariantKeys()
    {
        var a = AlternateTextureSet.Create([], Swaps(("materials\\x\\a.bgsm", "materials\\x\\b.bgsm")));
        var b = AlternateTextureSet.Create([], Swaps(("materials\\x\\a.bgsm", "materials\\x\\c.bgsm")));

        Assert.NotEqual(a!.VariantKey, b!.VariantKey);
    }

    [Fact]
    public void Create_SwapsMergedWithOverrides_KeyDiffersFromEitherAlone()
    {
        var overrides = new[] { Entry("BB04:13", "textures\\ads\\ultraluxe.dds") };
        var swaps = Swaps(("materials\\x\\a.bgsm", "materials\\x\\b.bgsm"));

        var overridesOnly = AlternateTextureSet.Create(overrides);
        var swapsOnly = AlternateTextureSet.Create([], swaps);
        var merged = AlternateTextureSet.Create(overrides, swaps);

        Assert.NotEqual(overridesOnly!.VariantKey, merged!.VariantKey);
        Assert.NotEqual(swapsOnly!.VariantKey, merged.VariantKey);
    }

    [Fact]
    public void Create_EmptySwapsAndNoOverrides_ReturnsNull()
    {
        Assert.Null(MaterialSwapTable.Create([]));
        Assert.Null(AlternateTextureSet.Create([], MaterialSwapTable.Create([new MaterialSwapPair("materials\\a.bgsm", null)])));
    }

    [Fact]
    public void NormalizeMaterialPath_MatchesTheNifDecodeSideForm()
    {
        // The three real-world spellings of one material: the MSWP BNAM's prefix-less mixed case, an
        // already-prefixed forward-slash form, and the absolute developer build path FO4 NIFs bake
        // into BSLightingShaderProperty Name. All must normalize to one key or lookups silently miss.
        var fromMswpEntry = MaterialSwapRecord.NormalizeMaterialPath("Architecture\\Buildings\\X.BGSM");
        var fromPrefixedEntry = MaterialSwapRecord.NormalizeMaterialPath("materials/architecture/buildings/x.bgsm");
        var fromNifShader = NifTexturePathUtility.Normalize(
            "C:\\Projects\\Fallout4\\Build\\PC\\Data\\materials\\Architecture\\Buildings\\X.BGSM");

        Assert.Equal("materials\\architecture\\buildings\\x.bgsm", fromNifShader);
        Assert.Equal(fromNifShader, fromMswpEntry);
        Assert.Equal(fromNifShader, fromPrefixedEntry);
    }

    [Fact]
    public void ParseMaterialSwaps_KeepsTheAuthoredPairsAndPaletteRows()
    {
        // Synthetic bytes in the shape of SeventySix.esm's MSWP 002568AD, with a palette row on the second pair.
        var record = ParseMaterialSwaps(
            (@"Landscape\Ground\TEMP_GroundTexture01*.bgsm", @"Landscape\Ground\ForestGrass01*.BGSM", null),
            (@"landscape/ground/Dirt.BGSM", @"Landscape\Ground\Dirt.BGSM", 0.875f));

        Assert.Equal(2, record.Swaps.Count);
        Assert.Equal(@"materials\landscape\ground\forestgrass01*.bgsm",
            record.Swaps[@"materials\landscape\ground\temp_groundtexture01*.bgsm"]);
        var row = Assert.Single(record.ColorRemappingIndices);
        Assert.Equal(@"materials\landscape\ground\dirt.bgsm", row.Key);
        Assert.Equal(0.875f, row.Value);
    }

    [Fact]
    public void ParseMaterialSwaps_ALaterPairReplacesAnEarlierOneWhole()
    {
        var record = ParseMaterialSwaps(
            (@"Ground\A.bgsm", @"Ground\Old.bgsm", 0.5f), (@"ground/a.BGSM", @"Ground\New.bgsm", null));

        Assert.Equal(@"materials\ground\new.bgsm", Assert.Single(record.Swaps).Value);
        Assert.Empty(record.ColorRemappingIndices);
    }

    [Fact]
    public void ParseMaterialSwaps_TheLargestFloatMeansNoPaletteRow()
    {
        var record = ParseMaterialSwaps((@"Ground\A.bgsm", @"Ground\B.bgsm", float.MaxValue));

        Assert.Empty(record.ColorRemappingIndices);
    }

    /// <summary>
    ///     Pairs from the Fallout 4 masters (BNAM, SNAM) with names their models use, and the answer read from
    ///     BGSMaterialSwap::GetSwapMaterial: what each star matched goes to the star at the same place.
    /// </summary>
    [Theory]
    [InlineData(@"lod\rockslab*lod.bgsm", @"lod\coastcliff01lod.bgsm", @"lod\rockslab01_nf_lod.bgsm", @"lod\coastcliff01lod.bgsm")]
    [InlineData(@"landscape\ground\driedgrass01*.bgsm", @"landscape\ground\forestfloor01*.bgsm",
        @"landscape\ground\driedgrass01_8bitdecal.bgsm", @"landscape\ground\forestfloor01_8bitdecal.bgsm")]
    [InlineData(@"landscape\ground\driedgrass01*.bgsm", @"landscape\ground\forestfloor01*.bgsm",
        @"landscape\ground\driedgrass01.bgsm", @"landscape\ground\forestfloor01.bgsm")]
    [InlineData(@"*landscape\ground\coastgrasssand.bgsm", @"*dlc04\landscape\ground\valleygrass.bgsm",
        @"landscape\ground\coastgrasssand.bgsm", @"dlc04\landscape\ground\valleygrass.bgsm")]
    [InlineData(@"a*b*c.bgsm", @"x*y*z.bgsm", @"a1b2c.bgsm", @"x1y2z.bgsm")]
    [InlineData(@"a?.bgsm", @"b.bgsm", @"a7.bgsm", @"b.bgsm")]
    [InlineData(@"lod\rockslab*lod.bgsm", @"lod\coastcliff01lod.bgsm", @"lod\rockslab01.bgsm", null)]
    [InlineData(@"a?.bgsm", @"b.bgsm", @"a.bgsm", null)]
    [InlineData(@"a*b.bgsm", @"x*y.bgsm", @"a1b2b.bgsm", @"x1b2y.bgsm")]
    // The name matches, but the text between the stars is compared as it is written: the game leaves the material.
    [InlineData(@"a?b*.bgsm", @"x*.bgsm", @"a1b2.bgsm", null)]
    public void Replace_WildcardsFollowTheGame(string original, string replacement, string name, string? expected)
    {
        var table = Swaps(("materials\\" + original, "materials\\" + replacement));

        Assert.Equal(expected is null ? null : "materials\\" + expected, table.Replace("materials\\" + name));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Replace_TheExactNameWinsOverAWildcard(bool wildcardFirst)
    {
        var wildcard = (@"materials\a*.bgsm", @"materials\wild.bgsm");
        var exact = (@"materials\a1.bgsm", @"materials\exact.bgsm");
        var table = wildcardFirst ? Swaps(wildcard, exact) : Swaps(exact, wildcard);

        Assert.Equal(@"materials\exact.bgsm", table.Replace(@"materials\a1.bgsm"));
        Assert.Equal(@"materials\wild.bgsm", table.Replace(@"materials\a2.bgsm"));
    }

    [Fact]
    public void ColorRemappingIndex_IsReadByExactNameAndCanStandAlone()
    {
        var table = MaterialSwapTable.Create(
        [
            new MaterialSwapPair(@"materials\a.bgsm", @"materials\a.bgsm", 0.25f),
            new MaterialSwapPair(@"materials\b*.bgsm", @"materials\c.bgsm", 0.5f)
        ]);

        Assert.NotNull(table);
        Assert.Null(table.Replace(@"materials\a.bgsm"));
        Assert.Equal(0.25f, table.ColorRemappingIndex(@"materials\a.bgsm"));
        Assert.Equal(@"materials\c.bgsm", table.Replace(@"materials\b1.bgsm"));
        Assert.Null(table.ColorRemappingIndex(@"materials\b1.bgsm"));
    }

    [Fact]
    public void Create_ThePaletteRowOfAPairSplitsTheVariant()
    {
        static AlternateTextureSet? Variant(float? row) => AlternateTextureSet.Create([],
            MaterialSwapTable.Create([new MaterialSwapPair(@"materials\a.bgsm", @"materials\b.bgsm", row)]));

        Assert.NotEqual(Variant(0.25f)!.VariantKey, Variant(0.5f)!.VariantKey);
        Assert.NotEqual(Variant(0.25f)!.VariantKey, Variant(null)!.VariantKey);
        Assert.Equal(Variant(0.25f)!.VariantKey, Variant(0.25f)!.VariantKey);
    }

    /// <summary>Runs synthetic MSWP subrecords through the production record handler.</summary>
    private static MaterialSwapRecord ParseMaterialSwaps(params (string From, string To, float? Row)[] pairs)
    {
        const uint formId = 0x002568AD;
        var fields = new List<(string sig, byte[] data)>
        {
            ("EDID", NullTermString("SyntheticForestMaterialSwap"))
        };
        foreach (var pair in pairs)
        {
            fields.Add(("BNAM", NullTermString(pair.From)));
            fields.Add(("SNAM", NullTermString(pair.To)));
            if (pair.Row is { } row)
            {
                fields.Add(("CNAM", BitConverter.GetBytes(row)));
            }
        }

        var bytes = BuildRecordBytes(formId, "MSWP", false, fields.ToArray());
        var record = new DetectedMainRecord("MSWP", (uint)(bytes.Length - 24), 0, formId, 0, false);
        var context = new RecordParserContext(
            new EsmRecordScanResult { Game = BethesdaGame.Fallout76, MainRecords = [record] },
            null, new ByteArrayMemoryAccessor(bytes), bytes.Length, null);
        return Assert.Single(new TerrainTextureRecordHandler(context).ParseMaterialSwaps());
    }
}