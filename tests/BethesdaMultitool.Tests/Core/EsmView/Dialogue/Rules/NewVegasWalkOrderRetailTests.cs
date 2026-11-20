using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue.Rules;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue.Rules;

/// <summary>
///     NV-ORDER, retail (RUN_BUCKET_B=1): New Vegas's walk order (rules 1 to 3) over the installed FalloutNV.esm,
///     against what this package's bounded reader measured on November 17, 2026 (NV-ORDER/measure/nv_order_census.py,
///     out/census.txt and out/goodbye.txt: the installed master, 245,650,747 bytes, SHA-256 50991d36...; 18,215 DIAL,
///     23,247 INFO, 436 QUST). Each number is a prediction until this runs: the reader read the file, this reads BMT's
///     records. The 14 are the topics where the priority sort changes the order of the GROUPS THAT HOLD RESPONSES (in
///     creation order: the DIAL's QSTI list, then quests met only on an INFO); on the QSTI list alone it changes the
///     order in 13 (the review: DoctorAddiction 0x000963C4 in; 188ClayThoughtsHow and VDialogueTheStreetSS1Fem01Wooo
///     out, their moved group a quest met only on an INFO). The one pinned is the first in file order, GOODBYE
///     0x000000D4 (the design D.5 note).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class NewVegasWalkOrderRetailTests
{
    private const uint Goodbye = 0x000000D4;
    private const uint CrimsonCaravanGoodbye = 0x0014B274;

    [Fact]
    public async Task The_masters_walk_order_has_the_measured_counts_and_pins_GOODBYE()
    {
        var path = RealAssetPaths.Masters.FalloutNv();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage("FalloutNV.esm"));

        // Never disposed: RealAssetEsmCache owns the result and shares it across this collection.
        var result = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        var records = result.Records;
        var quests = records.Quests.GroupBy(quest => quest.FormId)
            .ToDictionary(group => group.Key, group => group.First());
        var infos = records.Dialogues
            .Where(info => info.Tes3 is null && !info.IsSynthesizedGreetingEntry)
            .ToList();
        var infoById = infos.GroupBy(info => info.FormId).ToDictionary(group => group.Key, group => group.First());
        var stored = infos.Where(info => info.TopicFormId is not null)
            .GroupBy(info => info.TopicFormId!.Value)
            .ToDictionary(group => group.Key, group => group.ToList());

        int twoOrMoreQsti = 0, linkedEntries = 0, linkedTopics = 0, walkDiffers = 0, ownDiffers = 0, sortChanges = 0;
        int notLaidOut = 0, infoTwice = 0;
        var sortChanged = new List<uint>();
        WalkOrder? goodbye = null;
        foreach (var topic in records.DialogTopics)
        {
            if (topic.QuestOrder.Count >= 2)
            {
                twoOrMoreQsti++;
            }

            var own = stored.GetValueOrDefault(topic.FormId, []);
            if (own.Count == 0 && topic.InfoLinks.Count == 0)
            {
                continue;
            }

            if (NewVegasWalkOrder.For(BethesdaGame.FalloutNewVegas, topic, own, quests, infoById) is not { } walk)
            {
                notLaidOut++;
                continue;
            }

            var linked = walk.Entries.Count(entry => entry.LinkedFromTopic is not null);
            linkedEntries += linked;
            linkedTopics += linked > 0 ? 1 : 0;
            var ids = walk.Entries.Select(entry => entry.Info.FormId).ToList();
            walkDiffers += ids.SequenceEqual(own.Select(info => info.FormId)) ? 0 : 1;
            ownDiffers += walk.Entries.Where(entry => entry.LinkedFromTopic is null).Select(entry => entry.Info.FormId)
                .SequenceEqual(own.Select(info => info.FormId)) ? 0 : 1;
            infoTwice += ids.Distinct().Count() == ids.Count ? 0 : 1;

            // Rule 1's sort: the groups holding own responses in creation order (QSTI order, then quests met only
            // on an INFO) against the walk's order of the same groups.
            var created = topic.QuestOrder.Cast<uint?>().ToList();
            foreach (var info in own)
            {
                var quest = Fallout3NewVegasStoredQuest(info);
                if (!created.Contains(quest))
                {
                    created.Add(quest);
                }
            }

            var withOwn = own.Select(Fallout3NewVegasStoredQuest).ToHashSet();
            var before = created.Where(withOwn.Contains).ToList();
            var after = walk.Entries.Where(entry => entry.LinkedFromTopic is null).Select(entry => entry.Quest)
                .Distinct().ToList();
            if (!before.SequenceEqual(after))
            {
                sortChanges++;
                sortChanged.Add(topic.FormId);
            }

            if (topic.FormId == Goodbye)
            {
                goodbye = walk;
            }
        }

        var report = string.Format(CultureInfo.InvariantCulture,
            "DIAL {0}, two or more QSTI {1}; links {2} ({3} with INFX, {4} before any QSTI); linked entries {5} " +
            "in {6} topics; walk differs {7}, own order differs {8}; sort changes {9} (first 0x{10:X8}); " +
            "not laid out {11}; an INFO twice {12}",
            records.DialogTopics.Count, twoOrMoreQsti, records.DialogTopics.Sum(topic => topic.InfoLinks.Count),
            records.DialogTopics.Sum(topic => topic.InfoLinks.Count(link => link.Index is not null)),
            records.DialogTopics.Sum(topic => topic.InfoLinks.Count(link => link.QuestFormId is null)), linkedEntries,
            linkedTopics, walkDiffers, ownDiffers, sortChanges, sortChanged.FirstOrDefault(), notLaidOut, infoTwice);
        TestContext.Current.TestOutputHelper?.WriteLine(report);

        // Measured (census.txt): 138 DIAL with two or more QSTI; 2,625 INFC, 2,433 with an INFX, 18 before any QSTI;
        // 2,432 linked entries walked in 1,791 topics (the design's "at most 2,432", no repeated INFC lowered it);
        // 1,841 topics walk otherwise than stored, 53 of them without counting the links (the verifier's 53); the
        // priority sort changes the order of the groups that hold responses in 14 topics, the first GOODBYE; every
        // topic is laid out; no INFO twice.
        Assert.True(twoOrMoreQsti == 138, report);
        Assert.True(records.DialogTopics.Sum(topic => topic.InfoLinks.Count) == 2_625, report);
        Assert.True(linkedEntries == 2_432 && linkedTopics == 1_791, report);
        Assert.True(walkDiffers == 1_841 && ownDiffers == 53, report);
        Assert.True(sortChanges == 14 && sortChanged[0] == Goodbye, report);
        Assert.True(notLaidOut == 0 && infoTwice == 0, report);

        // GOODBYE (goodbye.txt): 277 entries, 3 linked; VDialogueCrimsonCaravan's (priority 56) first response
        // 0x0014B274 walks 40th (index 39). Near misses: the stored order puts it at index 63, the QSTI order
        // without the priority sort at index 212.
        Assert.NotNull(goodbye);
        Assert.Equal(277, goodbye.Entries.Count);
        Assert.Equal(3, goodbye.Entries.Count(entry => entry.LinkedFromTopic is not null));
        var caravan = Assert.Single(goodbye.Entries, entry => entry.Info.FormId == CrimsonCaravanGoodbye);
        Assert.Equal(39, caravan.Index);
        Assert.Equal(63, stored[Goodbye].FindIndex(info => info.FormId == CrimsonCaravanGoodbye));
    }

    /// <summary>The INFO's own QSTI as the plugin stores it (the walk's group of an own response).</summary>
    private static uint? Fallout3NewVegasStoredQuest(DialogueRecord info) =>
        info.LocalAttribution is { } local ? local.QuestFormId : info.QuestFormId;
}
