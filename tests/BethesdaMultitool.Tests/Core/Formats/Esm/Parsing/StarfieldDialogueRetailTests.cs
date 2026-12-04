using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class StarfieldDialogueRetailTests
{
    [Fact]
    public async Task InstalledMasterGroupsAuthoredTopicsAndResolvesItsEnglishResponses()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var esm = RealAssetPaths.Masters.Starfield();
        Assert.SkipUnless(esm is not null, RealAssetPaths.SkipMessage("Starfield.esm"));
        Assert.SkipUnless(new FileInfo(esm).Length == 1_457_098_709 &&
            File.Exists(Path.Combine(Path.GetDirectoryName(esm)!, "Starfield - Localization.ba2")),
            "Requires the measured Steam master and its localization archive.");
        var load = await RealAssetEsmCache.LoadAloneAsync(esm, TestContext.Current.CancellationToken);
        var records = load.Records;
        Assert.Equal(2077, records.Quests.Count);
        Assert.Equal(68154, records.DialogTopics.Count);
        Assert.Equal(126347, records.Dialogues.Count);
        var tree = Assert.IsType<DialogueTreeResult>(records.DialogueTree);
        Assert.Equal(1375, tree.QuestTrees.Count);
        Assert.Empty(tree.OrphanTopics);
        Assert.Equal(43292, records.Dialogues.Sum(info => info.Conditions.Count));
        Assert.Equal(5629, records.Dialogues.Count(info => info.SpeakerFormId is > 0));
        Assert.Equal(4295, records.Dialogues.Count(info => info.SharedInfoFormId is > 0));
        var responses = records.Dialogues.SelectMany(info => info.Responses).ToList();
        Assert.Equal(130284, responses.Count);
        Assert.Equal(130276, responses.Count(response => !string.IsNullOrEmpty(response.Text)));
        var info = Assert.Single(records.Dialogues, row => row.FormId == 0x0022B3FA);
        var response = Assert.Single(info.Responses);
        Assert.Equal("Thank you for listening.", response.Text);
        Assert.Equal(0x005F6E59u, response.Starfield!.WemFileId);
        Assert.Equal(0x000D755Du, response.Starfield.EmotionKeywordFormId);

        var topic = Assert.Single(tree.QuestTrees[0x2FAE].Topics, node => node.TopicFormId == 0x56F0);
        Assert.Equal(0x003D0A98u, topic.InfoChain[0].Info.FormId);
        var quest = Assert.Single(records.Quests, row => row.FormId == 0x0005B4B0);
        Assert.Equal("Marooned", quest.FullName);
        Assert.Equal((byte)30, quest.Priority);
        Assert.Equal(13, quest.Stages.Count);
        Assert.Single(quest.Conditions);
        Assert.Equal("Give Betty Howser a repair kit", Assert.Single(quest.Objectives, row => row.Index == 20).DisplayText);
    }
}
