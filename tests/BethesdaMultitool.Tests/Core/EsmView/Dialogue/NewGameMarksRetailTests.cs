using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     QUEST-DIALOGUE-UI package 2, retail (RUN_BUCKET_B=1): the owner's Oblivion example on the installed
///     Oblivion.esm, and the count of each mark over every INFO of Oblivion.esm and FalloutNV.esm against the fix
///     pass's prediction (DIALOGUE-WHEN scratch/predict.py). Every number is a prediction until this runs.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class NewGameMarksRetailTests
{
    private const uint HeirloomTopic = 0x00035680;

    private static readonly uint[] HeirloomStoredOrder = [0x00002E56, 0x00002E5A, 0x00002E91];

    private static readonly NewGameMark[] HeirloomMarks =
    [
        NewGameMark.NotSaid,
        NewGameMark.NotSaid,
        NewGameMark.NotSaid
    ];

    private static readonly string[] HeirloomReasons =
    [
        "Not true at a new game: Newheim's Flagon is running.",
        "Not true at a new game: Newheim's Flagon is running.",
        "Not true at a new game: Newheim's Flagon is running."
    ];

    /// <summary>
    ///     Newheim's Flagon, topic Heirloom: its three responses in stored order (the order of the owner's picture),
    ///     all Not said at a new game, each because its quest Newheim's Flagon (FGC03Flagon, DATA flags 0) does not
    ///     run: the gate is each card's first line and false. Near miss: a facts read that misses Oblivion's QUST
    ///     records gives Depends on play (the gate Unknown); the facts are checked too.
    /// </summary>
    [Fact]
    public async Task Oblivion_heirloom_marks()
    {
        var path = RealAssetPaths.Masters.Oblivion();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage("Oblivion.esm"));

        // Never disposed: RealAssetEsmCache owns the result and shares it across this collection.
        var result = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        var records = result.Records;
        var context = DialogueResponseWhen.CreateContext(records, records.CreateResolver(), English());
        var infos = records.Dialogues.Where(info => info.TopicFormId == HeirloomTopic).ToList();
        DialogueInfoOrder.Sort(infos);

        Assert.Equal(HeirloomStoredOrder, infos.Select(info => info.FormId));
        var described = infos.Select(info => DialogueResponseWhen.Describe(info, context)).ToList();
        Assert.Equal(HeirloomMarks, described.Select(item => item.Mark!.Value));
        Assert.Equal(HeirloomReasons, described.Select(item => item.Reason));

        // The facts were read from the stored records: Den of Thieves (FGC03Thieves) is a QUST of the master.
        Assert.True(context.State!.Facts.QuestFlags.ContainsKey(0x00035715));
        Assert.All(described, item => Assert.Equal(ConditionTruth.False, item.Lines[0].Truth));
        Assert.True(context.State.Facts.Actors.ContainsKey(0x00035740));
    }

    /// <summary>
    ///     The count of each mark over every INFO, PREDICTED by the fix pass's helper (DIALOGUE-WHEN
    ///     scratch/predict.py, one pass over each master that models these rules: the established speaker, the quest
    ///     gate and its own conditions, quest variables and creature sex Unknown, any leveled list making a count
    ///     Unknown). The design's census no longer applies (it judged neither the gate nor quest variables as Unknown).
    ///     Exact both ways: a count above or below the prediction fails, with the report; the exact counts are written
    ///     to the test output. A difference is either a rule the helper models differently or an INFO the C# parse
    ///     holds and the helper does not (or the reverse): the report says which count moved.
    /// </summary>
    [Theory]
    [InlineData("Oblivion", 19_278, 219, 10_368, 8_691)]
    [InlineData("FalloutNV", 23_247, 8_603, 4_431, 10_213)]
    public async Task Mark_counts_match_the_prediction(string master, int infoCount, int said, int notSaid,
        int depends)
    {
        var path = master == "Oblivion" ? RealAssetPaths.Masters.Oblivion() : RealAssetPaths.Masters.FalloutNv();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage($"{master}.esm"));

        // Never disposed: RealAssetEsmCache owns the result and shares it across this collection.
        var result = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        var records = result.Records;
        var context = DialogueResponseWhen.CreateContext(records, records.CreateResolver(), English());
        var infos = records.Dialogues
            .Where(info => info.Tes3 is null && !info.IsSynthesizedGreetingEntry)
            .ToList();
        var marks = infos
            .Select(info => DialogueResponseWhen.Describe(info, context).Mark)
            .ToList();
        var counted = (
            Said: marks.Count(mark => mark == NewGameMark.Said),
            NotSaid: marks.Count(mark => mark == NewGameMark.NotSaid),
            Depends: marks.Count(mark => mark == NewGameMark.DependsOnPlay));
        var facts = context.State!.Facts;
        var report = string.Format(CultureInfo.InvariantCulture,
            "{0}: INFO {1} (predicted {2}); said {3} (predicted {4}), not said {5} (predicted {6}), depends on play " +
            "{7} (predicted {8}); quests {9}, globals {10}, actors {11}",
            master, infos.Count, infoCount, counted.Said, said, counted.NotSaid, notSaid, counted.Depends, depends,
            facts.QuestFlags.Count, facts.Globals.Count, facts.Actors.Count);
        TestContext.Current.TestOutputHelper?.WriteLine(report);

        Assert.Equal(infos.Count, counted.Said + counted.NotSaid + counted.Depends);
        Assert.True(infos.Count == infoCount && counted.Said == said && counted.NotSaid == notSaid &&
                    counted.Depends == depends, report);
    }

    private static Slfx77.Multitool.Core.Localization.IStringCatalog English() =>
        ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
}
