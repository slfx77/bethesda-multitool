using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue.Scenes;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Semantic;

/// <summary>
///     F4-SCENE-READ fix list item 6: in a load order the rebaser moves every FormID a Fallout 4 scene and its INFOs
///     hold, so a scene's slots still name its plugin's topics when the plugin sits at another index: the scene,
///     its quest and the action's DATA topic (names the registry held), and the five names this package adds:
///     PlayerTopicFormIds, NpcTopicFormIds, StartSceneFormIds, Fallout4InfoData.GroupFormId and StartSceneFormId.
///     An empty slot (0) stays 0. Near miss: any one of the five left as stored.
/// </summary>
public sealed class Fallout4SceneRebaseTests
{
    private const uint Index = 0x05000000;

    [Fact]
    public void Rebase_MovesEverySceneAndInfoFormId()
    {
        var records = new RecordCollection
        {
            Game = BethesdaGame.Fallout4,
            Scenes =
            [
                new SceneRecord
                {
                    FormId = 0x01000800,
                    QuestFormId = 0x01000700,
                    Actions =
                    [
                        new SceneAction
                        {
                            Type = SceneActionType.PlayerDialogue,
                            TopicFormId = 0x01000900,
                            PlayerTopicFormIds = [0x01000911, 0, 0, 0x01000914],
                            NpcTopicFormIds = [0x01000921, 0, 0, 0],
                            StartSceneFormIds = [0x01000801]
                        }
                    ]
                }
            ],
            Dialogues =
            [
                new DialogueRecord
                {
                    FormId = 0x01000A00,
                    Fallout4 = new Fallout4InfoData
                    {
                        GroupFormId = 0x01000A01, StartSceneFormId = 0x01000801, StartScenePhase = 2,
                        ChallengeLevel = 4
                    }
                }
            ]
        };

        var rebased = RecordCollectionFormIdRebaser.Rebase(records, Map);

        var scene = Assert.Single(rebased.Scenes);
        var action = Assert.Single(scene.Actions);
        var info = Assert.Single(rebased.Dialogues).Fallout4!;
        Assert.Equal(0x05000800u, scene.FormId);
        Assert.Equal(0x05000700u, scene.QuestFormId);
        Assert.Equal(0x05000900u, action.TopicFormId);
        Assert.Equal([0x05000911u, 0u, 0u, 0x05000914u], action.PlayerTopicFormIds);
        Assert.Equal([0x05000921u, 0u, 0u, 0u], action.NpcTopicFormIds);
        Assert.Equal([0x05000801u], action.StartSceneFormIds);
        Assert.Equal(0x05000A01u, info.GroupFormId);
        Assert.Equal(0x05000801u, info.StartSceneFormId);
        Assert.Equal(2u, info.StartScenePhase);
        Assert.Equal(4u, info.ChallengeLevel);

        // The source is not aliased: the clone's lists are its own.
        Assert.Equal(0x01000911u, records.Scenes[0].Actions[0].PlayerTopicFormIds[0]);
    }

    private static uint Map(uint formId) => (formId & 0x00FFFFFF) | Index;
}
