using System.Text.Json.Nodes;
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
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the S10 alpha rules on retail levels, by CONVERSION reads (every texture
///     decoded): BAR (Af 0x80 from its record, 99 flag-0x10 elements with darkening batches), DCKS_3 (Af 0x80 from its start
///     script over the record's 0x64, 78 cutouts) and MILL_1 (Af 0x6E from its record, 7 cutouts) on the PS2, and DCKS_3 on
///     the Xbox. Every figure was measured beforehand by the S10 census scripts (TestOutput/bos-s10-alpha-20261012
///     scratch/scripts/census_texels.py and census_records.py, a Python decoder written from spec 9), and on the PS2 each
///     per-element texel figure equals the V-ALPHA verifier's own census (out/census_elements.tsv, an independent decoder:
///     0 mismatches over the 3,241 textured elements of the three levels). Covered texels are those of listed blocks inside
///     width x height.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BosLevelSceneAlphaRetailTests
{
    private const string Bar = "DATA/C1/BAR/BAR.DDF";
    private const string Docks3 = "DATA/C2/DCKS_3/DCKS_3.DDF";
    private const string Mill1 = "DATA/C1/MILL_1/MILL_1.DDF";
    private const string XboxDocks3 = "resx/c2/DCKS_3/DCKS_3.ddf";

    /// <summary>
    ///     ⚑ BAR (Af 0x80, its record's): 287 textured plain elements, 2,012,038 covered texels, darkening sum 139,443,071
    ///     (mean factor 0.5414, the verifier's per-level figure); every plain element's palette changes, and 241 change a
    ///     covered texel while 46 do not (every covered texel of those 46 is pure black, census_texels.py); the 99 flag-0x10
    ///     elements with darkening batches (976 batches) each draw a <c>/darkened</c> primitive, 30,626 triangles in all, and
    ///     the stored ALPHA_1 and TEST_1 of all 2,729 batches agree with their elements' classes (456,879 of 456,879 over
    ///     the 54 PS2 levels, census_records.py).
    ///     ⛔ Control: the split loses nothing: the element primitives still sum to BAR's 90,404 kept triangles.
    /// </summary>
    [Fact]
    public async Task Bar_DarkensItsPlainElementsAndSplitsItsDarkeningBatches()
    {
        var build = RequirePs2Build();
        var document = (await ReadAsync(build, Bar)).Document;
        var row = Alpha(document);

        Assert.Equal((0x80, "Record"), (row["ambient"]!["alpha"]!.GetValue<int>(),
            row["ambient"]!["source"]!.GetValue<string>()));
        Assert.Equal([128, 128, 128, 0x80], Bytes(row, "record"));
        Assert.Equal([128, 128, 128, 0x80], Bytes(row, "start"));
        Assert.Equal((287, 138, 0), (Textured(row, "Plain"), Textured(row, "Environment"), Textured(row, "Cutout")));
        var texels = row["texels"]!;
        Assert.Equal((2012038L, 139443071L), (texels["plainCovered"]!.GetValue<long>(),
            texels["plainDarkening"]!.GetValue<long>()));
        Assert.Equal(0.5414, texels["plainMeanFactor"]!.GetValue<double>(), 4);
        Assert.Equal((241, 46), (texels["plainChangedElements"]!.GetValue<int>(),
            texels["plainUnchangedElements"]!.GetValue<int>()));
        var plain = AlphaElements(document).Where(static e => e[2]!.GetValue<string>() == "Plain" && e[3] is not null)
            .ToList();
        Assert.Equal(287, plain.Count);
        Assert.All(plain, static e => Assert.True(e[7]!.GetValue<int>() > 0));
        var darkening = row["darkening"]!;
        Assert.Equal((99, 976, 30626L), (darkening["splitElements"]!.GetValue<int>(),
            darkening["splitBatches"]!.GetValue<int>(), darkening["splitTriangles"]!.GetValue<long>()));
        Assert.Empty(darkening["unsplit"]!.AsArray());
        Assert.Equal((2729, 0), (row["stateCheck"]!["checkedBatches"]!.GetValue<int>(),
            row["stateCheck"]!["mismatches"]!.GetValue<int>()));
        var darkened = document.Meshes.SelectMany(static mesh => mesh.Primitives)
            .Where(static p => p.Name.EndsWith(BosLevelSceneTextures.DarkeningSuffix, StringComparison.Ordinal))
            .ToList();
        Assert.Equal(99, darkened.Count);
        Assert.Equal(30626L, darkened.Sum(static p => (long)p.Indices.Count / 3));

        // ⛔ Control: every element's primitives together.
        Assert.Equal(90404L, ElementTriangles(document));
    }

    /// <summary>
    ///     ⚑ DCKS_3 draws at Af 0x80 (its start script; record 0x64): its 78 cutouts keep 710,179 of 1,754,570 covered
    ///     texels and discard 1,044,391; its 2,145 plain elements' darkening sum is 1,737,225,629 over 38,217,690 covered
    ///     texels (mean factor 0.3551), every one changed; every cutout's material is MASK at 0.5. Its record is (40, 40, 60,
    ///     0x64) and its first-visit start-up state (90, 90, 130, 0x80), V-LIGHT's start state (out/start_state.json).
    ///     ⛔ Control: the record's Af 0x64 would keep 719,886 cutout texels (9,707 more, the verifier's figure) and sum
    ///     2,444,773,941 (mean 0.4998), so the override is what the counts show.
    /// </summary>
    [Fact]
    public async Task Docks3_DrawsAtItsStartScriptsAf()
    {
        var build = RequirePs2Build();
        var document = (await ReadAsync(build, Docks3)).Document;
        var row = Alpha(document);

        Assert.Equal((0x80, "StartScript", "DOCKS_3"), (row["ambient"]!["alpha"]!.GetValue<int>(),
            row["ambient"]!["source"]!.GetValue<string>(), row["ambient"]!["script"]!["longName"]!.GetValue<string>()));
        Assert.Equal([40, 40, 60, 0x64], Bytes(row, "record"));
        Assert.Equal([90, 90, 130, 0x80], Bytes(row, "start"));
        Assert.Equal((78, 2145), (Textured(row, "Cutout"), Textured(row, "Plain")));
        var texels = row["texels"]!;
        AssertCutouts(texels, 1754570, 710179);
        Assert.Equal((38217690L, 1737225629L), (texels["plainCovered"]!.GetValue<long>(),
            texels["plainDarkening"]!.GetValue<long>()));
        Assert.Equal(0.3551, texels["plainMeanFactor"]!.GetValue<double>(), 4);
        Assert.Equal(0, texels["plainUnchangedElements"]!.GetValue<int>());
        // The world elements' materials only (named by BosLevelSceneWorld.ElementName): placed objects add MASK
        // materials of their own through the object alpha rule.
        var elementPrefix = BosLevelSceneWorld.ElementName(0)[..^1];
        var cutouts = document.Materials.Where(m => m.AlphaMode == SceneAlphaMode.Mask &&
            m.Name.StartsWith(elementPrefix, StringComparison.Ordinal)).ToList();
        Assert.Equal(78, cutouts.Count);
        Assert.All(cutouts, static m => Assert.Equal(0.5f, m.AlphaCutoff));
        Assert.Equal(0, row["darkening"]!["splitElements"]!.GetValue<int>());

        // ⛔ Control: the record's Af.
        Assert.Equal(9707L, 719886L - texels["cutoutKept"]!.GetValue<long>());
        Assert.NotEqual(2444773941L, texels["plainDarkening"]!.GetValue<long>());
    }

    /// <summary>
    ///     ⚑ MILL_1 draws at its record's Af 0x6E (no start-up script writes its ambient): its 7 cutouts keep 110,683 of
    ///     304,808 covered texels; its 449 plain elements sum 909,701,738 over 10,749,264 covered texels (mean 0.6612).
    ///     ⛔ Control: at Af 0x80 the boundary moves from At 54 to At 46, so the kept count would differ on any texture
    ///     holding alpha 47 to 54; the record is what the row names.
    /// </summary>
    [Fact]
    public async Task Mill1_DrawsAtItsRecordsAf()
    {
        var build = RequirePs2Build();
        var document = (await ReadAsync(build, Mill1)).Document;
        var row = Alpha(document);

        Assert.Equal((0x6E, "Record"), (row["ambient"]!["alpha"]!.GetValue<int>(),
            row["ambient"]!["source"]!.GetValue<string>()));
        Assert.Null(row["ambient"]!["script"]);
        Assert.Equal([118, 118, 115, 0x6E], Bytes(row, "record"));
        Assert.Equal([118, 118, 115, 0x6E], Bytes(row, "start"));
        var texels = row["texels"]!;
        AssertCutouts(texels, 304808, 110683);
        Assert.Equal((10749264L, 909701738L), (texels["plainCovered"]!.GetValue<long>(),
            texels["plainDarkening"]!.GetValue<long>()));
        Assert.Equal(0.6612, texels["plainMeanFactor"]!.GetValue<double>(), 4);
        Assert.Equal((449, 0), (texels["plainChangedElements"]!.GetValue<int>(),
            texels["plainUnchangedElements"]!.GetValue<int>()));
    }

    /// <summary>
    ///     ⚑ The Xbox DCKS_3, whose palettes store a' = 2a - 1, read back to the PS2 alpha: the same Af 0x80 (its records
    ///     and its scripts are the PS2's), its cutouts keep 710,179 of 1,754,570 covered texels, the PS2's figures exactly;
    ///     its plain elements sum 1,737,191,085 over 38,217,418 covered texels; no element is split (the Xbox draws a flag-0x10
    ///     element whole); the lighting note names the Xbox's own light chain and states that the world alpha follows the
    ///     PS2 rules. The figures hold under the Xbox chain (BOS-XBOX-LIGHT): DCKS_3 keeps no light whose alpha is not 0,
    ///     so its vertex alpha is B_a on every vertex under either chain (tools/m04_xbox_light_chain.py: 0 vertices whose
    ///     alpha a light changes), and the cutout and darkening counts read the alpha alone.
    ///     ⛔ Control: read raw, a' 93 (a PS2 alpha of 47, discarded) halved without the + 1 is 46, kept, so the counts pin
    ///     the read-back.
    /// </summary>
    [Fact]
    public async Task XboxDocks3_ReadsTheStoredAlphaBack()
    {
        var root = RequireXboxTree();
        var document = (await ReadAsync(root, XboxDocks3)).Document;
        var row = Alpha(document);

        Assert.Equal(0x80, row["ambient"]!["alpha"]!.GetValue<int>());
        Assert.Equal([40, 40, 60, 0x64], Bytes(row, "record"));
        Assert.Equal([90, 90, 130, 0x80], Bytes(row, "start"));
        var texels = row["texels"]!;
        AssertCutouts(texels, 1754570, 710179);
        Assert.Equal((38217418L, 1737191085L), (texels["plainCovered"]!.GetValue<long>(),
            texels["plainDarkening"]!.GetValue<long>()));
        Assert.Equal(0, row["darkening"]!["splitElements"]!.GetValue<int>());
        var lighting = Message(document, BosLevelSceneDiagnostics.Lighting);
        Assert.Contains("the Xbox's own chain", lighting, StringComparison.Ordinal);
        Assert.Contains(BosLevelSceneDiagnostics.XboxWorldAlphaNote, lighting, StringComparison.Ordinal);

        // ⛔ Control: the halved byte without the + 1.
        Assert.Equal(46, 93 >> 1);
    }

    private static void AssertCutouts(JsonNode texels, long covered, long kept)
    {
        Assert.Equal((covered, kept, covered - kept), (texels["cutoutCovered"]!.GetValue<long>(),
            texels["cutoutKept"]!.GetValue<long>(), texels["cutoutDiscarded"]!.GetValue<long>()));
    }

    /// <summary>One of the alpha row's ambient byte arrays (record or start) as an int array.</summary>
    private static int[] Bytes(JsonObject row, string name)
    {
        return row["ambient"]![name]!.AsArray().Select(static value => value!.GetValue<int>()).ToArray();
    }

    private static int Textured(JsonObject row, string alphaClass)
    {
        return row["classes"]![alphaClass]!["textured"]!.GetValue<int>();
    }

    private static JsonObject Alpha(ModelDocument document)
    {
        var state = document.NativeStates.First(static row => row.Kind == BosLevelSceneNativeState.AlphaKind);
        return JsonNode.Parse(state.PayloadJson)!.AsObject();
    }

    private static List<JsonArray> AlphaElements(ModelDocument document)
    {
        return
        [
            .. document.NativeStates.Where(static row => row.Kind == BosLevelSceneNativeState.AlphaElementsKind)
                .SelectMany(static row => JsonNode.Parse(row.PayloadJson)!["elements"]!.AsArray())
                .Select(static element => element!.AsArray())
        ];
    }

    private static long ElementTriangles(ModelDocument document)
    {
        long triangles = 0;
        foreach (var node in document.Nodes.Where(static node => node.Name.StartsWith("element:", StringComparison.Ordinal)))
        {
            triangles += document.Meshes[node.MeshIndex!.Value].Primitives.Sum(static p => (long)p.Indices.Count / 3);
        }

        return triangles;
    }

    private static string Message(ModelDocument document, string code)
    {
        var diagnostic = Assert.Single(document.Diagnostics, row => row.Code == code);
        return diagnostic.Message.Resolve(Slfx77.Multitool.Core.Localization.SharedStrings.Create(
            System.Globalization.CultureInfo.InvariantCulture));
    }

    private static async Task<ModelReadResult> ReadAsync(string root, string path)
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
                companionResolver: levels.ResolveAsync, purpose: ModelReadPurpose.Conversion);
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
}
