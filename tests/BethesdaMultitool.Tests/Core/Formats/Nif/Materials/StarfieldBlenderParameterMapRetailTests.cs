using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Bsa.Ba2;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Materials;

/// <summary>
///     Bucket B: <see cref="StarfieldBlenderParameterMap" />'s database-side rule over the retail compiled material
///     database (SF-LAYERS Part B, SPEC 5.2). The test runs TryBuild's database-side checks (B1 a to f; B1 d with the
///     base facts of a raw-UV mesh: MeshUvTransformed false, BaseUvAnimated from the material's own base-layer loop; B1 g
///     and h need the meshes and pass) over every file-backed root that Part A lists with two or more layers (the gate
///     items 7 and 9 use, RESOLUTIONS U8), and the game's count (SF-E4) over every category-6 file root.
/// </summary>
/// <remarks>
///     <para>
///         The pins are the figures of the CURRENT rule with the recommended, provisional owner answers (8.4 refuse,
///         8.6 core, 8.8 inherit), each with SPEC 5.2's label; this C# count is the third count of the eligibility
///         figures. A difference FAILS, names the figure, both values and the first ten roots of the MEASURED set (dbID;
///         the database keys roots by resource CRCs, so no path is recoverable here), and is investigated, never
///         re-pinned in place. Those roots are not necessarily the root that moved: SPEC 5.2 asks for the first
///         differing root, which needs the census's root lists, and census_r4d keeps none for the large sets. The
///         drawn sets are therefore also pinned by model (checked), which narrows a difference to one model.
///         Another database hash prints the measured values and asserts only the bounded relations.
///     </para>
///     <para>
///         Not asserted: the checked category-6 figures over roots with an AUTHORED ShaderModel (17,677 roots, 11,852
///         with count 1). Part A sets ShaderModel through InheritedOrDefault with "BaseMaterial", so a stack cannot tell
///         an unauthored model from an authored BaseMaterial; the test pins Part A's model reading instead (17,827 =
///         17,677 + the 150 unauthored roots; 11,938 = 11,852 + their 86 of count 1; 76 = 12 + their 52 of count 0 + 12
///         of count 2), one program until this test, and checks the twelve named roots of the checked 12.
///     </para>
///     <para>
///         Not asserted (RESOLUTIONS U16): figures measured under the superseded authored count or the five-model list.
///         Under the authored count min(L &amp; 15, 5, c + 1) they were: first refusals b 43 and c 2,200; eligible 5,666
///         (5,569 without an unset replacement); the five-model list's 5,936 roots; the B1 h bound 1,331; 88 replacement
///         masks drawn (84 unset, 2 x 0xFF919191, 2 x 0xFF000000); the drawn-count split 2,418 / 788 / 2,363. Under the
///         Read count over revision 4c's five-model list (census r4d, checked): 5,664 drawn and 5,567 without an unset
///         replacement; not asserted (U16: figures of the five-model list). The census counts the 119 / 117 roots it
///         adds (VegetationStandard2Layer, BodySkin2Layer) by min(L_m &amp; 15, 5, c + 1), which equals the category-6
///         count except at L_m 5 with c 4, not measured. And the investigator's descriptor figures 18,223 engine-read
///         blenders, 104 past-count read slots in 67
///         roots, 138 blenders that blend nothing under the root values (Linear 61, PositionContrast 54,
///         CharacterCombine 16, Additive 7) against 18,073 under the getter fallbacks, 13,722 read layers with no
///         normal intensity, and the channel words 6 (4,711), 63 (3,313), 55 (2,259), 59 (1,719), 54 (1,666). The
///         Read count drops descriptor 0 of 0x10A, 0x6727 and 0x92BE, so the descriptor figures are printed under the
///         current rule instead. Memory: one 105 MB database, no master.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
public sealed class StarfieldBlenderParameterMapRetailTests
{
    /// <summary>materials\materialsbeta.cdb of Steam build 23518663 (105,037,616 bytes).</summary>
    private const string PinnedDatabaseSha256 = "dffdfff899945cc836a373028e917a9561d730dee10a2b7e8d7a90e383bbad1d";

    private const string ChannelTwoIssueSuffix = "samples UV channel index 2 (CE2's One is index 1)";

    /// <summary>The refusal letters in B1's order (B1 i retired; B1 j a counter).</summary>
    private static readonly char[] Letters = ['a', 'b', 'c', 'd', 'e', 'f', 'g', 'h'];

    /// <summary>The twelve category-6 roots whose Read count differs from the model's name, with that count (checked).</summary>
    private static readonly (uint Root, int Count)[] NamedCountExceptions =
    [
        (0x10A, 1), (0x6727, 1), (0x98F, 0), (0x12C9, 0), (0x16F4, 0), (0x25B3, 0), (0x40E3, 0), (0x7D64, 0),
        (0x974D, 0), (0x9776, 0), (0xAD10, 0), (0xB765, 0)
    ];

    [Fact]
    [Trait("Category", BucketBTestGuard.Category)]
    public void RetailDatabase_LayerStackEligibilityAndReadCount()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var archivePath = RealAssetPaths.SteamGameFile("Starfield", @"Data\Starfield - Materials.ba2");
        Assert.SkipUnless(archivePath is not null, RealAssetPaths.SkipMessage("Starfield materials archive"));

        using var extractor = new Ba2Extractor(archivePath);
        var entry = extractor.Archive.FindFile(@"materials\materialsbeta.cdb");
        Assert.NotNull(entry);
        var bytes = extractor.ExtractFile(entry);
        var db = StarfieldMaterialDatabase.Parse(bytes);
        Assert.NotNull(db);
        var hash = Convert.ToHexStringLower(SHA256.HashData(bytes));

        var m = Measure(db);
        var output = TestContext.Current.TestOutputHelper;
        output?.WriteLine(Describe(m));

        // Relations that hold on any database.
        Assert.InRange(m.MultiLayerRoots, 1, m.FileRoots);
        Assert.Equal(m.MultiLayerRoots, m.Drawn.Count + Letters.Sum(letter => m.FirstRefusals[letter].Count));
        Assert.InRange(m.DrawnWithoutUnsetReplacement.Count, 0, m.Drawn.Count);
        Assert.All(m.DrawnCounts, count => Assert.InRange(count, 2, 4));
        Assert.Empty(m.FirstRefusals['g']);
        Assert.Empty(m.FirstRefusals['h']);
        Assert.InRange(m.CategorySixCountOne, 0, m.CategorySixRoots);

        if (!string.Equals(hash, PinnedDatabaseSha256, StringComparison.Ordinal))
        {
            output?.WriteLine($"materialsbeta.cdb {hash} is not the pinned database; the figures above are measured only.");
            return;
        }

        var failures = new List<string>();

        // Census r4 / SF-E2a: multi-layer roots 8,756 (checked).
        Pin(failures, "multi-layer roots (checked)", 8_756, m.MultiLayerRoots, m.MultiLayerRootIds);

        // Read count, recommended answers (3, 4 core, 5 inherit): checked; this test is a third count.
        Pin(failures, "first refusal a (checked)", 840, m.FirstRefusals['a'].Count, m.FirstRefusals['a']);
        Pin(failures, "first refusal b (checked)", 46, m.FirstRefusals['b'].Count, m.FirstRefusals['b']);
        Pin(failures, "first refusal c (checked)", 2_318, m.FirstRefusals['c'].Count, m.FirstRefusals['c']);
        Pin(failures, "first refusal d (checked)", 2, m.FirstRefusals['d'].Count, m.FirstRefusals['d']);
        Pin(failures, "first refusal e (checked)", 5, m.FirstRefusals['e'].Count, m.FirstRefusals['e']);
        Pin(failures, "first refusal f (checked)", 0, m.FirstRefusals['f'].Count, m.FirstRefusals['f']);
        Pin(failures, "drawn (checked)", 5_545, m.Drawn.Count, m.Drawn);
        Pin(
            failures,
            "drawn without an unset replacement, B1 j's predicate (checked)",
            5_450,
            m.DrawnWithoutUnsetReplacement.Count,
            m.DrawnWithoutUnsetReplacement);

        // Second UV set allowed (checked, r4e count and the review).
        Pin(failures, "added with channel Two carried (checked)", 250, m.AddedWithChannelTwo.Count, m.AddedWithChannelTwo);
        Pin(
            failures,
            "added with channel Two carried, without an unset replacement (checked)",
            249,
            m.AddedWithChannelTwoWithoutUnset.Count,
            m.AddedWithChannelTwoWithoutUnset);

        // Drawn by model (census r4d, core list: checked). The model of a drawn root is authored (an unauthored one
        // reads BaseMaterial, which B1 c refuses), so these are the census's sets. A failure names the model that moved.
        Pin(failures, "drawn 2LayerStandard (checked)", 2_326, m.DrawnByModel("2LayerStandard"), []);
        Pin(failures, "drawn 3LayerStandard (checked)", 847, m.DrawnByModel("3LayerStandard"), []);
        Pin(failures, "drawn 4LayerStandard (checked)", 2_372, m.DrawnByModel("4LayerStandard"), []);
        Pin(
            failures,
            "drawn 2LayerStandard without an unset replacement (checked)",
            2_299,
            m.DrawnWithoutUnsetByModel("2LayerStandard"),
            []);
        Pin(
            failures,
            "drawn 3LayerStandard without an unset replacement (checked)",
            788,
            m.DrawnWithoutUnsetByModel("3LayerStandard"),
            []);
        Pin(
            failures,
            "drawn 4LayerStandard without an unset replacement (checked)",
            2_363,
            m.DrawnWithoutUnsetByModel("4LayerStandard"),
            []);

        // The Read count over the category-6 file roots, the model read as Part A reads it (unauthored = BaseMaterial):
        // one program until this test. The checked figures over authored models (17,677 roots, 11,852 of count 1) are
        // not pinned: a stack cannot tell an unauthored model from an authored BaseMaterial (class remarks). Of the
        // checked figures only the twelve named roots are checked here, below.
        Pin(failures, "category-6 roots, Part A's model reading (one program)", 17_827, m.CategorySixRoots, []);
        Pin(failures, "category-6 roots with count 1 (one program)", 11_938, m.CategorySixCountOne, []);
        Pin(
            failures,
            "category-6 roots whose count differs from the model name (one program)",
            76,
            m.CountDiffers.Count,
            m.CountDiffers.Keys);
        foreach (var (root, count) in NamedCountExceptions)
        {
            var found = m.CountDiffers.TryGetValue(root, out var measured);
            if (!found || measured != count)
            {
                var measuredText = found
                    ? measured.ToString(CultureInfo.InvariantCulture)
                    : "not among the differing roots";
                failures.Add(FormattableString.Invariant(
                    $"named count exception 0x{root:X} (checked): pinned count {count}, measured {measuredText}"));
            }
        }

        Pin(failures, "packing guard failures (two programs)", 0, m.PackingGuardFailures.Count, m.PackingGuardFailures);

        // B5: one root with a gap descriptor (0xB09; Measured by the investigator; controls Measured and verified).
        Pin(failures, "roots drawing a gap descriptor (Measured)", 1, m.GapRoots.Count, m.GapRoots);
        if (m.GapRoots.Count == 1 && m.GapRoots[0] != 0xB09)
        {
            failures.Add(FormattableString.Invariant($"gap root (Measured): pinned 0xB09, measured 0x{m.GapRoots[0]:X}"));
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    private static Measurement Measure(StarfieldMaterialDatabase db)
    {
        // Every file-backed .mat root outside materials\layered\root (Part A's census rule).
        var rootDirectory = StarfieldMaterialDatabase.ComputeResourceId(@"materials\layered\root\layers.mat");
        var roots = db.ResourceIds
            .Where(entry => entry.Key.Ext == rootDirectory.Ext && entry.Key.Dir != rootDirectory.Dir)
            .Select(entry => entry.Value)
            .Distinct()
            .Order()
            .ToArray();

        var m = new Measurement { FileRoots = roots.Length };
        foreach (var letter in Letters)
        {
            m.FirstRefusals[letter] = [];
            m.RefusalTexts[letter] = [];
        }

        foreach (var root in roots)
        {
            var stack = db.ResolveLayerStackOfRoot(root);
            CountCategorySix(m, root, stack);
            if (stack.Layers.Count < 2)
            {
                continue;
            }

            m.MultiLayerRoots++;
            m.MultiLayerRootIds.Add(root);
            CountGap(m, root, stack);
            var facts = new StarfieldLayerStackBaseFacts(
                MeshUvTransformed: false,
                BaseUvAnimated: (stack.UvAnimatedLayerMask & 1) != 0,
                HasCompleteOrNoVertexColors: true,
                HasVertexColorStream: true);
            if (StarfieldBlenderParameterMap.TryBuild(stack, facts, out var draw, out var refusal))
            {
                CountDrawn(m, root, stack, draw);
                continue;
            }

            var first = Letter(refusal);
            m.FirstRefusals[first].Add(root);
            if (m.RefusalTexts[first].Count < 10)
            {
                m.RefusalTexts[first].Add(FormattableString.Invariant($"0x{root:X}: {refusal}"));
            }

            if (refusal.StartsWith("uv-channel:", StringComparison.Ordinal))
            {
                var channelTwoCarried = stack with
                {
                    Issues = stack.Issues
                        .Where(issue => !(issue.StartsWith("uv-channel:", StringComparison.Ordinal) &&
                                          issue.EndsWith(ChannelTwoIssueSuffix, StringComparison.Ordinal)))
                        .ToArray()
                };
                if (StarfieldBlenderParameterMap.TryBuild(channelTwoCarried, facts, out var twoDraw, out _))
                {
                    m.AddedWithChannelTwo.Add(root);
                    if (!StarfieldBlenderParameterMap.HasUnsetReplacement(channelTwoCarried, twoDraw.DrawnCount))
                    {
                        m.AddedWithChannelTwoWithoutUnset.Add(root);
                    }
                }
            }
        }

        return m;
    }

    private static void CountCategorySix(Measurement m, uint root, StarfieldLayerStack stack)
    {
        var model = stack.ShaderModel ?? "BaseMaterial";
        if (!StarfieldBlenderParameterMap.CategorySixShaderModels.Contains(model))
        {
            return;
        }

        m.CategorySixRoots++;
        var n = StarfieldBlenderParameterMap.ReadLayerCount(stack);
        if (n == 1)
        {
            m.CategorySixCountOne++;
        }

        var named = model switch
        {
            "2LayerStandard" => 2,
            "3LayerStandard" => 3,
            "4LayerStandard" => 4,
            _ => 1
        };
        if (n != named)
        {
            m.CountDiffers[root] = n;
        }

        var packed = (1 << n) - 1;
        if (n >= 1 && (stack.MaterialLayerSlotMask & packed) != packed)
        {
            m.PackingGuardFailures.Add(root);
        }
    }

    private static void CountGap(Measurement m, uint root, StarfieldLayerStack stack)
    {
        var n = StarfieldBlenderParameterMap.ReadLayerCount(stack);
        for (var d = 0; d < n - 1 && d < 4; d++)
        {
            if ((stack.BlenderSlotMask & (1 << d)) == 0)
            {
                m.GapRoots.Add(root);
                return;
            }
        }
    }

    private static void CountDrawn(Measurement m, uint root, StarfieldLayerStack stack, StarfieldLayerStackDraw draw)
    {
        m.Drawn.Add(root);
        m.DrawnCounts.Add(draw.DrawnCount);
        var model = stack.ShaderModel ?? "BaseMaterial";
        m.DrawnModels[model] = m.DrawnModels.GetValueOrDefault(model) + 1;
        if (!StarfieldBlenderParameterMap.HasUnsetReplacement(stack, draw.DrawnCount))
        {
            m.DrawnWithoutUnsetReplacement.Add(root);
            m.DrawnWithoutUnsetModels[model] = m.DrawnWithoutUnsetModels.GetValueOrDefault(model) + 1;
        }

        if (draw.Notes.Any(note => note.StartsWith("defaults-only-layer:", StringComparison.Ordinal)))
        {
            var baseColor = string.IsNullOrEmpty(stack.Layers[0].Color.TexturePath) ? "untextured" : "textured";
            m.DefaultsOnly.Add(FormattableString.Invariant($"0x{root:X} (base color {baseColor})"));
        }

        if (stack.Layers.All(layer => !layer.Color.IsResolved))
        {
            m.NoColor.Add(root);
        }

        if (draw.Notes.Any(note => note.StartsWith("base-uv:", StringComparison.Ordinal)))
        {
            m.BaseUvNotes++;
        }

        for (var d = 0; d < draw.Blenders.Count; d++)
        {
            var input = draw.Blenders[d].Input;
            if ((stack.BlenderSlotMask & (1 << d)) == 0)
            {
                m.GapDescriptors++;
                continue;
            }

            m.RealDescriptors++;
            m.ChannelWords[input.Channels] = m.ChannelWords.GetValueOrDefault(input.Channels) + 1;
            if ((input.Channels & StarfieldLayerMergeRules.BlendedChannelMask) == 0)
            {
                m.BlendNothingByOperator[input.Operator] = m.BlendNothingByOperator.GetValueOrDefault(input.Operator) + 1;
            }

            // The near miss of the investigator's census: the getter fallbacks (an unauthored bool is false).
            var blender = stack.Blenders[d];
            if (blender is not null)
            {
                var fallbackBools = blender.Bools.Select(value => (bool?)(value ?? false)).ToArray();
                if ((StarfieldBlenderParameterMap.PackChannels(fallbackBools) & StarfieldLayerMergeRules.BlendedChannelMask) == 0)
                {
                    m.BlendNothingUnderGetterFallbacks++;
                }
            }
        }

        foreach (var layer in stack.Layers.Take(draw.DrawnCount))
        {
            if (layer.NormalIntensity is null)
            {
                m.LayersWithoutNormalIntensity++;
            }
            else if (StarfieldBlenderParameterMap.NormalIntensity(layer.NormalIntensity) == 0f)
            {
                m.LayersWithZeroNormalIntensity++;
            }
        }
    }

    private static char Letter(string refusal)
    {
        static bool Starts(string text, string prefix) => text.StartsWith(prefix, StringComparison.Ordinal);

        if (Starts(refusal, "layer-gap:") || Starts(refusal, "blend-mode-unknown:") ||
            Starts(refusal, "uv-channel:") || Starts(refusal, "malformed:"))
        {
            return 'a';
        }

        if (Starts(refusal, "no-blender:") || Starts(refusal, "one-layer:") || Starts(refusal, "layer-slots:"))
        {
            return 'b';
        }

        if (Starts(refusal, "shader-model:"))
        {
            return 'c';
        }

        if (Starts(refusal, "uv-animation:") || Starts(refusal, "uv-base:"))
        {
            return 'd';
        }

        if (Starts(refusal, "address-mirror:"))
        {
            return 'e';
        }

        if (Starts(refusal, "character-combine:"))
        {
            return 'f';
        }

        if (Starts(refusal, "no-vertex-colors:"))
        {
            return 'h';
        }

        Assert.StartsWith("vertex-colors:", refusal, StringComparison.Ordinal);
        return 'g';
    }

    private static void Pin(List<string> failures, string figure, int pinned, int measured, IEnumerable<uint> roots)
    {
        if (pinned == measured)
        {
            return;
        }

        var first = string.Join(", ", roots.Take(10).Select(root => FormattableString.Invariant($"0x{root:X}")));
        failures.Add(FormattableString.Invariant(
            $"{figure}: pinned {pinned}, measured {measured}; first ten roots of the measured set, not necessarily the root that moved (dbID; no path in the database): {(first.Length == 0 ? "(none listed)" : first)}"));
    }

    private static string Describe(Measurement m)
    {
        var text = new StringBuilder();
        text.AppendLine(FormattableString.Invariant(
            $"file roots {m.FileRoots}; multi-layer roots {m.MultiLayerRoots}; drawn {m.Drawn.Count}; without an unset replacement {m.DrawnWithoutUnsetReplacement.Count}"));
        text.AppendLine("first refusals: " + string.Join(
            ", ",
            Letters.Select(letter => FormattableString.Invariant($"{letter} {m.FirstRefusals[letter].Count}"))));
        foreach (var letter in Letters)
        {
            foreach (var line in m.RefusalTexts[letter])
            {
                text.AppendLine(FormattableString.Invariant($"  {letter}: {line}"));
            }
        }

        text.AppendLine(FormattableString.Invariant(
            $"channel Two carried: +{m.AddedWithChannelTwo.Count} drawn, +{m.AddedWithChannelTwoWithoutUnset.Count} without an unset replacement"));
        text.AppendLine(FormattableString.Invariant(
            $"drawn count split: n 2 {m.DrawnCounts.Count(n => n == 2)}, n 3 {m.DrawnCounts.Count(n => n == 3)}, n 4 {m.DrawnCounts.Count(n => n == 4)}"));
        text.AppendLine("drawn by model (without an unset replacement): " + string.Join(
            ", ",
            m.DrawnModels.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => FormattableString.Invariant(
                    $"{pair.Key} {pair.Value} ({m.DrawnWithoutUnsetByModel(pair.Key)})"))));
        text.AppendLine(FormattableString.Invariant(
            $"category-6 roots {m.CategorySixRoots}; count 1 {m.CategorySixCountOne}; count differs from the name {m.CountDiffers.Count}; packing guard failures {m.PackingGuardFailures.Count}"));
        text.AppendLine("gap-descriptor roots: " + string.Join(", ", m.GapRoots.Select(root => FormattableString.Invariant($"0x{root:X}"))));
        text.AppendLine(FormattableString.Invariant(
            $"drawn descriptors (Read count): {m.RealDescriptors} read from a blender + {m.GapDescriptors} gap; blending nothing under the root values {m.BlendNothingByOperator.Values.Sum()} ({string.Join(", ", m.BlendNothingByOperator.OrderByDescending(pair => pair.Value).Select(pair => FormattableString.Invariant($"{pair.Key} {pair.Value}")))}), under the getter fallbacks {m.BlendNothingUnderGetterFallbacks}"));
        text.AppendLine("channel words (top five): " + string.Join(
            ", ",
            m.ChannelWords.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key).Take(5)
                .Select(pair => FormattableString.Invariant($"{pair.Key} ({pair.Value})"))));
        text.AppendLine(FormattableString.Invariant(
            $"drawn layers without an authored normal intensity {m.LayersWithoutNormalIntensity} (the getter fallback would draw 0); with an authored 0 {m.LayersWithZeroNormalIntensity}"));
        text.AppendLine(FormattableString.Invariant(
            $"drawn stacks whose base stream is not the identity (base-uv note): {m.BaseUvNotes}"));
        text.AppendLine(FormattableString.Invariant(
            $"drawn stacks naming no color in any layer (stack-only candidates; the stand-in counted 18, checked): {m.NoColor.Count}: {string.Join(", ", m.NoColor.Select(root => FormattableString.Invariant($"0x{root:X}")))}"));
        text.AppendLine(FormattableString.Invariant(
            $"drawn stacks with a defaults-only-layer note: {m.DefaultsOnly.Count}: {string.Join(", ", m.DefaultsOnly)}"));
        return text.ToString();
    }

    private sealed class Measurement
    {
        internal int FileRoots { get; init; }

        internal int MultiLayerRoots { get; set; }

        internal List<uint> MultiLayerRootIds { get; } = [];

        internal Dictionary<char, List<uint>> FirstRefusals { get; } = [];

        internal Dictionary<char, List<string>> RefusalTexts { get; } = [];

        internal List<uint> Drawn { get; } = [];

        internal List<int> DrawnCounts { get; } = [];

        internal List<uint> DrawnWithoutUnsetReplacement { get; } = [];

        internal Dictionary<string, int> DrawnModels { get; } = new(StringComparer.Ordinal);

        internal Dictionary<string, int> DrawnWithoutUnsetModels { get; } = new(StringComparer.Ordinal);

        internal List<uint> AddedWithChannelTwo { get; } = [];

        internal List<uint> AddedWithChannelTwoWithoutUnset { get; } = [];

        internal int CategorySixRoots { get; set; }

        internal int CategorySixCountOne { get; set; }

        internal Dictionary<uint, int> CountDiffers { get; } = [];

        internal List<uint> PackingGuardFailures { get; } = [];

        internal List<uint> GapRoots { get; } = [];

        internal int RealDescriptors { get; set; }

        internal int GapDescriptors { get; set; }

        internal Dictionary<StarfieldMergeOperator, int> BlendNothingByOperator { get; } = [];

        internal int BlendNothingUnderGetterFallbacks { get; set; }

        internal Dictionary<uint, int> ChannelWords { get; } = [];

        internal int LayersWithoutNormalIntensity { get; set; }

        internal int LayersWithZeroNormalIntensity { get; set; }

        internal int BaseUvNotes { get; set; }

        internal List<uint> NoColor { get; } = [];

        internal List<string> DefaultsOnly { get; } = [];

        internal int DrawnByModel(string model) => DrawnModels.GetValueOrDefault(model);

        internal int DrawnWithoutUnsetByModel(string model) => DrawnWithoutUnsetModels.GetValueOrDefault(model);
    }
}
