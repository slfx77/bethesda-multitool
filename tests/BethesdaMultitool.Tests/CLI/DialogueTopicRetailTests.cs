using BethesdaMultitool.CLI.Commands.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     What <c>dialogue topic</c> prints above a topic's lines, and the emotions of the lines, on the installed
///     masters. The expected numbers come from a reader of the plugins' bytes that shares no code with the app.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class DialogueTopicRetailTests
{
    private const uint Greeting = 0x000000C8;
    private const uint SkyrimSceneTopic = 0x0001310A;

    private static readonly string[] OblivionSections = ["Identity", "Associated Quests", "Removed Quests"];
    private static readonly string[] OblivionIdentity = ["Form ID", "Editor ID", "Name", "Type", "Responses"];

    /// <summary>Skyrim.esm's TRDT emotions, 0 to 7.</summary>
    private static readonly Dictionary<string, int> SkyrimEmotions = new(StringComparer.Ordinal)
    {
        ["Neutral"] = 14502,
        ["Anger"] = 4806,
        ["Disgust"] = 3013,
        ["Fear"] = 2046,
        ["Sad"] = 1692,
        ["Happy"] = 4868,
        ["Surprise"] = 2124,
        ["Puzzled"] = 1376
    };

    /// <summary>Oblivion's GREETING stores 294 QSTI quests; the New Vegas table showed one of them.</summary>
    [Fact]
    public async Task Oblivion_greeting_prints_every_quest_it_stores()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = RealAssetPaths.Masters.Oblivion();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("the installed Oblivion.esm"));
        // Cache-owned result: never dispose it.
        var loaded = await RealAssetEsmCache.LoadAsync(master, TestContext.Current.CancellationToken);

        var model = DialogueCommand.BuildTopicModel(loaded.Records, Greeting);

        Assert.True(model is not null, "GREETING has no model");
        Assert.All(model.Sections, section => Assert.Contains(section.Title, OblivionSections));
        Assert.Equal(OblivionIdentity, Section(model, "Identity").Entries.Select(entry => entry.Label));
        Assert.Equal("3743", Entry(model, "Identity", "Responses"));
        var quests = Assert.Single(Section(model, "Associated Quests").Entries).Items;
        Assert.Equal(294, quests?.Count);
        Assert.Contains(quests!, item => item.LinkedFormId == 0x0003E8FF);
    }

    /// <summary>A Skyrim topic prints Skyrim's category and no Speaker; the lines carry Skyrim's emotions.</summary>
    [Fact]
    public async Task Skyrim_topic_and_emotions_are_Skyrims()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = RealAssetPaths.Masters.Skyrim();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("the installed Skyrim.esm"));
        var records = (await RealAssetEsmCache.LoadAsync(master, TestContext.Current.CancellationToken)).Records;

        var model = DialogueCommand.BuildTopicModel(records, SkyrimSceneTopic);

        Assert.True(model is not null, "the topic has no model");
        Assert.Equal("Scene", Entry(model, "Identity", "Category"));
        Assert.Equal("50.00", Entry(model, "Identity", "Priority"));
        Assert.DoesNotContain(model.Sections, section => section.Title == RecordDetailBuilders.TopicInfoSectionTitle);
        Assert.DoesNotContain(Section(model, "Identity").Entries, entry => entry.Label == "Speaker");

        var emotions = records.Dialogues.SelectMany(info => info.Responses)
            .GroupBy(response => response.EmotionName, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
        Assert.Equal(SkyrimEmotions.OrderBy(pair => pair.Key, StringComparer.Ordinal),
            emotions.OrderBy(pair => pair.Key, StringComparer.Ordinal));
    }

    private static RecordDetailSection Section(RecordDetailModel model, string title) =>
        Assert.Single(model.Sections, section => section.Title == title);

    private static string? Entry(RecordDetailModel model, string title, string label) =>
        Assert.Single(Section(model, title).Entries, entry => entry.Label == label).Value;
}
