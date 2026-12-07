using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic;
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
        var groupedInfo = Assert.Single(records.Dialogues, row => row.FormId == 0x0022BC78);
        var parentInfo = Assert.Single(records.Dialogues, row => row.FormId == 0x0022BC77);
        AssertGroupedInfoRebase(groupedInfo, parentInfo);

        var topic = Assert.Single(tree.QuestTrees[0x2FAE].Topics, node => node.TopicFormId == 0x56F0);
        Assert.Equal(0x003D0A98u, topic.InfoChain[0].Info.FormId);
        var quest = Assert.Single(records.Quests, row => row.FormId == 0x0005B4B0);
        Assert.Equal("Marooned", quest.FullName);
        Assert.Equal((byte)30, quest.Priority);
        Assert.Equal(13, quest.Stages.Count);
        Assert.Single(quest.Conditions);
        Assert.Equal("Give Betty Howser a repair kit", Assert.Single(quest.Objectives, row => row.Index == 20).DisplayText);
    }

    private static void AssertGroupedInfoRebase(DialogueRecord info, DialogueRecord group)
    {
        static uint Map(uint id) => 0x05000000u | id;

        var copy = RecordCollectionFormIdRebaser.RebaseModel(info, Map, BethesdaGame.Starfield);
        var groupCopy = RecordCollectionFormIdRebaser.RebaseModel(group, Map, BethesdaGame.Starfield);
        var response = Assert.Single(info.Responses);
        var responseCopy = Assert.Single(copy.Responses);

        Assert.Equal(new StarfieldInfoData(10, 0, 0, 0x0022BC77), info.Starfield);
        Assert.Equal(new StarfieldInfoData(10, 0, 0, 0x0522BC77), copy.Starfield);
        Assert.Equal(groupCopy.FormId, copy.Starfield!.GroupFormId);
        Assert.Equal(new StarfieldInfoData(0x308, 0, 0x40, null), groupCopy.Starfield);
        Assert.Equal(new StarfieldResponseData(0x000D755D, 0x0022DD3E, 0f), response.Starfield);
        Assert.Equal(new StarfieldResponseData(0x050D755D, 0x0022DD3E, 0f), responseCopy.Starfield);
        Assert.NotSame(info.Starfield, copy.Starfield);
        Assert.NotSame(group.Starfield, groupCopy.Starfield);
        Assert.NotSame(response.Starfield, responseCopy.Starfield);
    }
}
