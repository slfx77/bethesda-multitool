using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue.Scenes;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Semantic;

public sealed class StarfieldDialogueRebaseTests
{
    [Fact]
    public void RebaseMovesAuthoredOrderGroupEmotionAndChoiceReferences()
    {
        var records = new RecordCollection
        {
            Game = BethesdaGame.Starfield,
            DialogTopics =
            [
                new DialogTopicRecord
                {
                    FormId = 0x01000100,
                    StarfieldInfoOrder = new uint[] { 0x01000202, 0, 0x01000201 }
                }
            ],
            Dialogues =
            [
                new DialogueRecord
                {
                    FormId = 0x01000201, TopicFormId = 0x01000100,
                    Starfield = new StarfieldInfoData(6, 12, 0x40, 0x01000202),
                    Responses =
                    [
                        new DialogueResponse { Starfield = new StarfieldResponseData(0x01000300, 0x01000300, 0.5f) },
                        new DialogueResponse { Starfield = new StarfieldResponseData(0, 10, 1f) }
                    ]
                },
                new DialogueRecord { FormId = 0x01000202, Starfield = new StarfieldInfoData(0, 0, 0, null) }
            ],
            Scenes =
            [
                new SceneRecord
                {
                    Game = BethesdaGame.Starfield, FormId = 0x01000400,
                    Actions =
                    [
                        new SceneAction
                        {
                            StarfieldChoices =
                            [
                                new StarfieldSceneChoice
                                {
                                    PlayerTopicFormId = 0x01000100, NpcTopicFormId = 0x01000101,
                                    PlayerSubtypeFormId = 0x01000301, NpcSubtypeFormId = 0x01000302,
                                    StartSceneFormId = 0x01000400, PhaseIndex = 3
                                }
                            ]
                        }
                    ]
                }
            ]
        };

        var rebased = RecordCollectionFormIdRebaser.Rebase(records, id => 0x05000000 | (id & 0x00FFFFFF));
        var topic = Assert.Single(rebased.DialogTopics);
        Assert.Equal([0x05000202u, 0u, 0x05000201u], topic.StarfieldInfoOrder);
        Assert.Equal(rebased.Dialogues[0].FormId, topic.StarfieldInfoOrder[2]);
        Assert.Equal(new StarfieldInfoData(6, 12, 0x40, 0x05000202), rebased.Dialogues[0].Starfield);
        Assert.Null(rebased.Dialogues[1].Starfield!.GroupFormId);
        Assert.Equal(new StarfieldResponseData(0x05000300, 0x01000300, 0.5f),
            rebased.Dialogues[0].Responses[0].Starfield);
        Assert.Equal(new StarfieldResponseData(0, 10, 1f), rebased.Dialogues[0].Responses[1].Starfield);
        var choice = Assert.Single(Assert.Single(Assert.Single(rebased.Scenes).Actions).StarfieldChoices);
        Assert.Equal(0x05000100u, choice.PlayerTopicFormId);
        Assert.Equal(0x05000101u, choice.NpcTopicFormId);
        Assert.Equal(0x05000301u, choice.PlayerSubtypeFormId);
        Assert.Equal(0x05000302u, choice.NpcSubtypeFormId);
        Assert.Equal(0x05000400u, choice.StartSceneFormId);
        Assert.Equal(3u, choice.PhaseIndex);
        Assert.Equal(0x01000202u, records.DialogTopics[0].StarfieldInfoOrder[0]);
    }
}
