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
///     a NIF's baked material path — the decode-time lookup is a single dictionary hit, so any
///     mismatch silently disables every swap.
/// </summary>
public sealed class MaterialSwapTests
{
    private static KeyValuePair<string, ShapeTextureOverride> Entry(string shape, string? diffuse)
    {
        return new KeyValuePair<string, ShapeTextureOverride>(shape, new ShapeTextureOverride(diffuse, null));
    }

    private static Dictionary<string, string> Swaps(params (string From, string To)[] pairs)
    {
        var dict = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (from, to) in pairs)
        {
            dict[from] = to;
        }

        return dict;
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
        Assert.Equal("materials\\architecture\\b.bgsm", set.MaterialSwaps!["materials\\architecture\\a.bgsm"]);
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
        Assert.Null(AlternateTextureSet.Create([], new Dictionary<string, string>()));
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

    [Theory]
    [InlineData("")]
    [InlineData("01")]
    [InlineData("_decal")]
    [InlineData("decal_8bit")]
    public void ParseMaterialSwaps_ExpandsCapturedForestPairWithFiniteSameSuffix(string suffix)
    {
        // Synthetic BNAM/SNAM bytes reproduce the original SeventySix.esm MSWP 002568AD pair.
        var record = ParseMaterialSwaps(
            (@"Landscape\Ground\TEMP_GroundTexture01*.bgsm", @"Landscape\Ground\ForestGrass01*.BGSM"));

        Assert.Equal(13, record.Swaps.Count);
        Assert.Equal($@"materials\landscape\ground\forestgrass01{suffix}.bgsm",
            record.Swaps[$@"materials\landscape\ground\temp_groundtexture01{suffix}.bgsm"]);
        Assert.False(record.Swaps.ContainsKey(@"materials\landscape\ground\temp_groundtexture0103.bgsm"));
        Assert.False(record.Swaps.ContainsKey(@"materials\landscape\ground\temp_groundtexture01*.bgsm"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ParseMaterialSwaps_LaterConcretePairWinsExpandedCollision(bool wildcardLast)
    {
        var wildcard = (From: @"Landscape\Ground\TEMP_GroundTexture01*.bgsm",
            To: @"Landscape\Ground\ForestGrass01*.BGSM");
        var exact = (From: @"Landscape\Ground\TEMP_GroundTexture01_decal.bgsm",
            To: @"Landscape\Ground\DirtGravel01Decal.BGSM");
        var record = wildcardLast ? ParseMaterialSwaps(exact, wildcard) : ParseMaterialSwaps(wildcard, exact);

        Assert.Equal(13, record.Swaps.Count);
        Assert.Equal(wildcardLast
                ? @"materials\landscape\ground\forestgrass01_decal.bgsm"
                : @"materials\landscape\ground\dirtgravel01decal.bgsm",
            record.Swaps[@"materials\landscape\ground\temp_groundtexture01_decal.bgsm"]);
        Assert.Equal(@"materials\landscape\ground\forestgrass01.bgsm",
            record.Swaps[@"materials\landscape\ground\temp_groundtexture01.bgsm"]);
    }

    [Fact]
    public void ParseMaterialSwaps_ExpandsOnlyFirstStarInEachPath()
    {
        var record = ParseMaterialSwaps((@"Landscape\Ground\TEMP*_*.bgsm", @"Landscape\Ground\Forest*_*.bgsm"));

        Assert.Equal(13, record.Swaps.Count);
        Assert.Equal(@"materials\landscape\ground\forest_*.bgsm",
            record.Swaps[@"materials\landscape\ground\temp_*.bgsm"]);
        Assert.Equal(@"materials\landscape\ground\forest01_*.bgsm",
            record.Swaps[@"materials\landscape\ground\temp01_*.bgsm"]);
        Assert.False(record.Swaps.ContainsKey(@"materials\landscape\ground\temp_01.bgsm"));
    }

    [Fact]
    public void ParseMaterialSwaps_StarredSourceCanUseOneLiteralTarget()
    {
        var record = ParseMaterialSwaps((@"Landscape\Ground\TEMP*.bgsm", @"Landscape\Ground\Forest.bgsm"));

        Assert.Equal(13, record.Swaps.Count);
        Assert.All(record.Swaps.Values, target => Assert.Equal(@"materials\landscape\ground\forest.bgsm", target));
    }

    [Fact]
    public void ParseMaterialSwaps_UnstarredSourceKeepsLiteralReplacementAndLaterOverwrite()
    {
        var record = ParseMaterialSwaps(
            (@"Landscape\Ground\TEMP.bgsm", @"Landscape\Ground\Old.bgsm"),
            (@"landscape/ground/temp.BGSM", @"Landscape\Ground\Forest*.bgsm"));

        var pair = Assert.Single(record.Swaps);
        Assert.Equal(@"materials\landscape\ground\temp.bgsm", pair.Key);
        Assert.Equal(@"materials\landscape\ground\forest*.bgsm", pair.Value);
    }

    /// <summary>Runs synthetic MSWP subrecords through the production record handler.</summary>
    private static MaterialSwapRecord ParseMaterialSwaps(params (string From, string To)[] pairs)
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
        }

        var bytes = BuildRecordBytes(formId, "MSWP", false, fields.ToArray());
        var record = new DetectedMainRecord("MSWP", (uint)(bytes.Length - 24), 0, formId, 0, false);
        var context = new RecordParserContext(
            new EsmRecordScanResult { Game = BethesdaGame.Fallout76, MainRecords = [record] },
            null, new ByteArrayMemoryAccessor(bytes), bytes.Length, null);
        return Assert.Single(new TerrainTextureRecordHandler(context).ParseMaterialSwaps());
    }
}