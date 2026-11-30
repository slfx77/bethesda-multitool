using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Tes3;

/// <summary>
///     The merged order of Morrowind, Tribunal and Bloodmoon (Morrowind rules 3 and 4) against Bethesda's own merge,
///     the GOTY Xbox master, whose stored INFO order is the merged order of the same content. Every expected value was
///     measured over the stored bytes by MW-MERGE-ORDER's own reader on November 17, 2026
///     (TestOutput/matrix-plan-20261116/MW-MERGE-ORDER/measure: merge_order.txt, idle_rows.txt).
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class Tes3DialogueMergeOrderRetailTests
{
    private static readonly string[] SteamOrder = ["Morrowind.esm", "Tribunal.esm", "Bloodmoon.esm"];
    private static readonly string[] Differing = ["attack", "greeting 1"];

    /// <summary>
    ///     2,882 of the GOTY master's 2,884 topics hold the merged INFOs in its order. The two others differ in content
    ///     only: "attack" lacks INFO 3188920798324024752, which only the GOTY master holds, and "greeting 1" holds
    ///     2736297202775214789 (Tribunal's), which the GOTY master does not; their common INFOs are in the same order.
    ///     The rule changes two topics (rule_change.txt). "idle": Tribunal's empty-PNAM INFO 16462055017136588 is row
    ///     611 and Bloodmoon's unchanged-PNAM redefinition 2839423402756528244 row 679. "greeting 1": row 554 is
    ///     Tribunal's 19137490125553988 (Nerile Andaren). Near miss: the rule this package replaced, which puts every
    ///     redefinition again after its PNAM: 2,881 equal, "idle" also differs and its row 611 is
    ///     2839423402756528244, "greeting 1"'s common INFOs are out of the GOTY order and its row 554 is Bloodmoon's
    ///     14849203321598615886 (Thelsa Dral).
    ///     The masters are loaded through the cache by name from the folder of RealAssetPaths.Masters.Morrowind() and
    ///     merged in their release order, Morrowind, Tribunal, Bloodmoon (source i stamped i), the order every value
    ///     was measured in (merge_order.py and idle_rows.py load them so); a missing file skips, named. Not in the
    ///     order EsmLoadOrderResolver gives the folder: that order follows the files' modification times
    ///     (Tes3LoadOrderRule), which are the install's, not the game's (build 71's install stored Bloodmoon.esm a day
    ///     before Morrowind.esm and Tribunal.esm a day after it, so the resolver gave Morrowind, Bloodmoon, Tribunal
    ///     and this test skipped). Tes3RecordsRetailTests.TheMergedDataFilesLoadMorrowindTribunalBloodmoon pins the
    ///     resolver's order.
    /// </summary>
    [Fact]
    public async Task TheMergedOrderIsTheGotyXboxMastersIn2882Of2884Topics()
    {
        var esm = RealAssetPaths.Masters.Morrowind();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(esm is null, RealAssetPaths.SkipMessage("Morrowind.esm"));
        var root = RealAssetPaths.Consoles.MorrowindXboxGotyBuild();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Morrowind GOTY Xbox build"));
        var folder = Path.GetDirectoryName(esm)!;
        var cancellationToken = TestContext.Current.CancellationToken;

        var missing = SteamOrder.Where(name => !File.Exists(Path.Combine(folder, name))).ToList();
        Assert.SkipUnless(missing.Count == 0, RealAssetPaths.SkipMessage(string.Join(", ", missing)));

        var sources = new List<SemanticSource>();
        foreach (var name in SteamOrder)
        {
            var path = Path.Combine(folder, name);
            var loaded = await RealAssetEsmCache.LoadAsync(path, cancellationToken);
            sources.Add(new SemanticSource
            {
                FilePath = path,
                FileType = AnalysisFileType.EsmFile,
                Records = loaded.Records,
                Resolver = loaded.Resolver
            });
        }

        var merged = new SemanticSourceSet(sources).BuildMergedRecords();
        Assert.NotNull(merged);
        var view = Tes3DialogueTreeBuilder.For(merged);
        var xbox = await RealAssetEsmCache.LoadAsync(Path.Combine(root, "Data Files", "Morrowind.esm"),
            cancellationToken);
        var stored = StoredOrder(xbox.Records);

        Assert.Equal(2_884, stored.Count);
        var mergedIds = stored.Keys.ToDictionary(name => name, name => Ids(view, name), StringComparer.Ordinal);
        var differing = stored.Keys
            .Where(name => !mergedIds[name].SequenceEqual(stored[name], StringComparer.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToList();
        Assert.Equal(Differing, differing);
        Assert.Equal(2_882, stored.Count - differing.Count);

        foreach (var name in Differing)
        {
            var common = mergedIds[name].Intersect(stored[name], StringComparer.Ordinal).ToHashSet();
            Assert.Equal(stored[name].Where(common.Contains), mergedIds[name].Where(common.Contains));
        }

        Assert.Equal("3188920798324024752",
            Assert.Single(stored["attack"].Except(mergedIds["attack"], StringComparer.Ordinal)));
        Assert.Empty(mergedIds["attack"].Except(stored["attack"], StringComparer.Ordinal));
        Assert.Equal("2736297202775214789",
            Assert.Single(mergedIds["greeting 1"].Except(stored["greeting 1"], StringComparer.Ordinal)));
        Assert.Empty(stored["greeting 1"].Except(mergedIds["greeting 1"], StringComparer.Ordinal));

        var idle = mergedIds["idle"];
        Assert.Equal(879, idle.Count);
        Assert.Equal("16462055017136588", idle[610]);
        Assert.Equal("2839423402756528244", idle[678]);
        var greeting = mergedIds["greeting 1"];
        Assert.Equal(1_528, greeting.Count);
        Assert.Equal("19137490125553988", greeting[553]);

        // The GOTY master opened alone is a first file: its view keeps the stored order in all 2,884 topics
        // (alone.txt). The rule this package replaced does too, so this pins the first file's branch on real data;
        // it does not discriminate.
        var xboxView = Tes3DialogueTreeBuilder.For(xbox.Records);
        Assert.All(stored, pair => Assert.Equal(pair.Value, Ids(xboxView, pair.Key)));
    }

    /// <summary>The merged view's INFO ids of the topic <paramref name="name" />, in walk order.</summary>
    private static List<string> Ids(Tes3DialogueView view, string name)
    {
        return view.FindTopic(name)?.InfoChain.Select(node => node.Info.Tes3!.Id).ToList() ?? [];
    }

    /// <summary>
    ///     Each topic of one file (name lowercased) with its INFO ids in stored order (the scanner's FormIDs).
    /// </summary>
    private static Dictionary<string, List<string>> StoredOrder(RecordCollection records)
    {
        var names = records.DialogTopics
            .Where(topic => !string.IsNullOrEmpty(topic.EditorId))
            .ToDictionary(topic => topic.FormId, topic => topic.EditorId!.ToLowerInvariant());
        var order = names.Values.Distinct(StringComparer.Ordinal)
            .ToDictionary(name => name, _ => new List<string>(), StringComparer.Ordinal);
        foreach (var info in records.Dialogues.Where(info => info.Tes3 is not null).OrderBy(info => info.FormId))
        {
            if (info.TopicFormId is { } topic && names.TryGetValue(topic, out var name))
            {
                order[name].Add(info.Tes3!.Id);
            }
        }

        return order;
    }
}
