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
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the additive object draw on both discs. PS2: the 0x48 switch to Shared's
///     Additive (bos-map-layers, design 4.A.16, review D-10): the PLACED outcomes whose document's mesh is an ALPHA_1 0x48
///     mesh, counted by placement from each level's documents row (an inspection read; the decision reads the uploaded
///     texels in every purpose), against the independent verifier's census (VERDICT.txt al-5, al-12, CONFIRMED: 524
///     placements in 24 levels, 480 without a depth write, the 44 others all the Glowing Radscorpion mesh 51D7E92F; per
///     level WARE_2 135, WARE_1 112, BAR 12, RINS_3 2, MILL_3 4). Xbox: the Xbox's own draw (rule
///     <c>bmt.bos.level.object-xbox-alpha/2</c>, BOS-XBOX-LIGHT): every mesh whose <c>+0x10</c> render flags carry 0x88 is
///     drawn additive, measured by BOS-XBOX-LIGHT tools/m03_xbox_placements.py (a Python walk of the Xbox placement lists,
///     records and mesh sections, never the code under test, whose PS2-class 0x48 population reproduces the verifier's
///     524 / 480 / 44 and the five per-level figures exactly).
/// </summary>
/// <remarks>
///     ⚠ ESTIMATE of the population: the verifier and m03 counted placed records whose drawn mesh (+0x30) resolves on the
///     disc; BMT counts the placements of its Placed outcomes whose texture decodes within the level's texel budget. They
///     agree when every such placement places and is textured (the S9 census: every mesh tag resolves, in-1; m03: every
///     0x88 placement's +0x34 names an Xbox texture); the first RUN_BUCKET_B run confirms the Xbox figures, and a difference
///     is the placements BMT does not place or texture, to be named before re-pinning.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BosLevelSceneAdditiveRetailTests
{
    private const string GlowingRadscorpion = "0x51D7E92F";

    private const string Corona19 = "0xAB6318E2";

    /// <summary>
    ///     ⚑ PS2, every level: the Additive documents' placements total 524, 480 of them without a depth write, the other 44
    ///     all on the Glowing Radscorpion mesh; per level WARE_2 135, WARE_1 112, BAR 12, RINS_3 2, MILL_3 4; every such
    ///     document's row names the Additive mode. ⛔ Placement-level near miss: the depth-write split (were every 0x48
    ///     placement taken as no-depth, the count would be 524, not 480), and a 0x48 document left BLEND fails the mode
    ///     check.
    /// </summary>
    [Fact]
    public async Task Ps2AdditivePlacements_MatchTheCensus()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Consoles.BrotherhoodOfSteelPs2Build();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Fallout: Brotherhood of Steel ps2 build"));
        var perLevel = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        long placements = 0;
        long noDepth = 0;
        long radscorpionDepth = 0;
        foreach (var level in new BosLevelLocator(root).Levels)
        {
            foreach (var row in await RowsAsync(root, level.DataFilePath))
            {
                if (row.Text("outcome") != "Placed" || row.Text("alphaClass") != "Additive")
                {
                    continue;
                }

                Assert.Equal("Additive", row.Text("alphaMode"));
                var count = row.Number("placements");
                var unwritten = row.Number("noDepthWritePlacements");
                placements += count;
                noDepth += unwritten;
                if (row.Text("meshTag") == GlowingRadscorpion)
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

    /// <summary>
    ///     ⚑ Xbox, every level (LAB_2b ships no world): a placed textured document is Additive exactly when its mesh's
    ///     render flags carry 0x88; the Additive documents' placements total 2,232 in 52 levels (per level WARE_2 143, WARE_1
    ///     114, CRB_2 168, BAR 40, T_GAZ 6), 2,160 of them on records with <c>+0x08</c> bit 4 (the Xbox draws all 2,232
    ///     without a depth write, DEPTH_MASK 0); of the 524 placements whose mesh is 0x48 on the PS2, 519 are Additive and the
    ///     5 of Corona_19_IntDiner (AB6318E2, flags 0) are MASK.
    ///     ⛔ Controls: the PS2 rule's population on the same disc (the PS2 twin's class 0x48) is 524 placements, not 2,232;
    ///     reading 0x08 alone or 0x80 alone as the tag cannot be told apart on retail (every 0x88 mesh carries 0x08 and none
    ///     0x80, m02), so the test reads the row's flags &amp; 0x88 as the rule states.
    /// </summary>
    [Fact]
    public async Task XboxAdditivePlacements_FollowTheXboxsOwnTags()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Consoles.BrotherhoodOfSteelXboxExtracted();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Fallout: Brotherhood of Steel xbox build"));
        var perLevel = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        long placements = 0;
        long recordNoDepth = 0;
        long ps2Additive = 0;
        long ps2AdditiveDrawnAdditive = 0;
        long corona = 0;
        foreach (var level in new BosLevelLocator(root).Levels)
        {
            List<DocumentRow> rows;
            try
            {
                rows = await RowsAsync(root, level.DataFilePath);
            }
            catch (NotSupportedException)
            {
                continue; // LAB_2b: the Xbox disc ships no world.
            }

            foreach (var row in rows)
            {
                if (row.Text("outcome") != "Placed" || row.Value("alphaMode") is null)
                {
                    continue;
                }

                var count = row.Number("placements");
                var additive = (row.Number("meshFlags") & BosObjectAlpha.XboxAdditiveFlags) != 0;
                Assert.Equal(additive, row.Text("alphaMode") == "Additive");
                Assert.Equal(BosLevelSceneFormat.ObjectXboxAlphaRuleId, row.Text("alphaRule"));
                if (row.Text("alphaClass") == "Additive")
                {
                    ps2Additive += count;
                    ps2AdditiveDrawnAdditive += additive ? count : 0;
                    if (row.Text("meshTag") == Corona19)
                    {
                        Assert.Equal("Mask", row.Text("alphaMode"));
                        corona += count;
                    }
                }

                if (!additive)
                {
                    continue;
                }

                placements += count;
                recordNoDepth += row.Number("noDepthWritePlacements");
                perLevel[level.Code] = perLevel.GetValueOrDefault(level.Code) + count;
            }
        }

        Assert.Equal(2232, placements);
        Assert.Equal(2160, recordNoDepth);
        Assert.Equal(52, perLevel.Count);
        Assert.Equal(143, perLevel["WARE_2"]);
        Assert.Equal(114, perLevel["WARE_1"]);
        Assert.Equal(168, perLevel["CRB_2"]);
        Assert.Equal(40, perLevel["BAR"]);
        Assert.Equal(6, perLevel["T_GAZ"]);
        Assert.Equal((524L, 519L, 5L), (ps2Additive, ps2AdditiveDrawnAdditive, corona));

        // ⛔ Control: the PS2 rule's population.
        Assert.NotEqual(ps2Additive, placements);
    }

    private static async Task<List<DocumentRow>> RowsAsync(string root, string path)
    {
        var document = await ReadAsync(root, path);
        var row = BosLevelSceneTestSupport.Row(document, BosLevelSceneObjectNativeState.DocumentsKind);
        var columns = row["columns"]!.AsArray().Select(static column => column!.GetValue<string>()).ToList();
        return
        [
            .. row["documents"]!.AsArray().Select(item => new DocumentRow(item!.AsArray(), columns))
        ];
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

    /// <summary>One document's row, read by column name.</summary>
    private sealed class DocumentRow(JsonArray entry, List<string> columns)
    {
        public string? Text(string column)
        {
            return Value(column)?.GetValue<string>();
        }

        public long Number(string column)
        {
            return Value(column)!.GetValue<int>();
        }

        public JsonNode? Value(string column)
        {
            var index = columns.IndexOf(column);
            Assert.True(index >= 0, column);
            return entry[index];
        }
    }
}
