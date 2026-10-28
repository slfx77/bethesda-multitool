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
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the 0x48 switch to Shared's Additive (bos-map-layers, design 4.A.16, review
///     D-10) on both discs: the PLACED outcomes whose document's mesh is an ALPHA_1 0x48 mesh, counted by placement from
///     each level's documents row (an inspection read; the decision reads the uploaded texels in every purpose), against
///     the independent verifier's census (VERDICT.txt al-5, al-12, CONFIRMED: 524 placements a console in 24 levels, 480
///     without a depth write, the 44 others all the Glowing Radscorpion mesh 51D7E92F; per level WARE_2 135, WARE_1 112,
///     BAR 12, RINS_3 2, MILL_3 4).
/// </summary>
/// <remarks>
///     ⚠ ESTIMATE of the population: the verifier counted fixed-up records whose drawn mesh (+0x30) is 0x48 and placed;
///     BMT counts the placements of its Placed outcomes. They agree when every such placement places (its mesh resolves
///     and keeps a visible triangle), which the S9 census (every mesh tag resolves, in-1) supports; the first
///     RUN_BUCKET_B run confirms it, and a difference is the placements BMT does not place, to be named before re-pinning.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BosLevelSceneAdditiveRetailTests
{
    private const string GlowingRadscorpion = "0x51D7E92F";

    /// <summary>
    ///     ⚑ Every level of a disc: the Additive documents' placements total 524, 480 of them without a depth write, the
    ///     other 44 all on the Glowing Radscorpion mesh; per level WARE_2 135, WARE_1 112, BAR 12, RINS_3 2, MILL_3 4; every
    ///     such document's row names the Additive mode. ⛔ Placement-level near miss: the depth-write split (were every 0x48
    ///     placement taken as no-depth, the count would be 524, not 480), and a 0x48 document left BLEND fails the mode
    ///     check.
    /// </summary>
    /// <param name="console">ps2 or xbox.</param>
    [Theory]
    [InlineData("ps2")]
    [InlineData("xbox")]
    public async Task AdditivePlacements_MatchTheCensus(string console)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = console == "ps2"
            ? RealAssetPaths.Consoles.BrotherhoodOfSteelPs2Build()
            : RealAssetPaths.Consoles.BrotherhoodOfSteelXboxExtracted();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Fallout: Brotherhood of Steel " + console + " build"));
        var perLevel = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        long placements = 0;
        long noDepth = 0;
        long radscorpionDepth = 0;
        foreach (var level in new BosLevelLocator(root).Levels)
        {
            ModelDocument document;
            try
            {
                document = await ReadAsync(root, level.DataFilePath);
            }
            catch (NotSupportedException) when (console == "xbox")
            {
                continue; // LAB_2b: the Xbox disc ships no world.
            }

            var row = BosLevelSceneTestSupport.Row(document, BosLevelSceneObjectNativeState.DocumentsKind);
            var columns = row["columns"]!.AsArray().Select(static column => column!.GetValue<string>()).ToList();
            foreach (var entry in row["documents"]!.AsArray().Select(static item => item!.AsArray()))
            {
                string? Text(string column) => entry[columns.IndexOf(column)]?.GetValue<string>();
                long Number(string column) => entry[columns.IndexOf(column)]!.GetValue<int>();
                if (Text("outcome") != "Placed" || Text("alphaClass") != "Additive")
                {
                    continue;
                }

                Assert.Equal("Additive", Text("alphaMode"));
                var count = Number("placements");
                var unwritten = Number("noDepthWritePlacements");
                placements += count;
                noDepth += unwritten;
                if (Text("meshTag") == GlowingRadscorpion)
                {
                    radscorpionDepth += count - unwritten;
                }
                else
                {
                    Assert.Equal(count, unwritten);
                }

                perLevel[level.Code] = perLevel.GetValueOrDefault(level.Code) + count;
            }
        }

        Assert.Equal(524, placements);
        Assert.Equal(480, noDepth);
        Assert.NotEqual(placements, noDepth);
        Assert.Equal(44, radscorpionDepth);
        Assert.Equal(24, perLevel.Count);
        Assert.Equal(135, perLevel["WARE_2"]);
        Assert.Equal(112, perLevel["WARE_1"]);
        Assert.Equal(12, perLevel["BAR"]);
        Assert.Equal(2, perLevel["RINS_3"]);
        Assert.Equal(4, perLevel["MILL_3"]);
    }

    private static async Task<ModelDocument> ReadAsync(string root, string path)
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
                companionResolver: levels.ResolveAsync, purpose: ModelReadPurpose.Inspection);
            return new BosLevelSceneModelReader().Read(item, context, token).Document;
        }
        finally
        {
            await cache.DisposeAsync();
        }
    }
}
