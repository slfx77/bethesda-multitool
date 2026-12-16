using BethesdaMultitool.CLI.Commands.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue.Scenes;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Esm.Parsing.Fallout4ScenePluginBytes;
using Record = BethesdaMultitool.Tests.Core.Formats.Esm.Parsing.Fallout4ScenePluginBytes.Record;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

/// <summary>
///     Fallout 76's scenes: Fallout 4's layout with a list of choices (ESCE, ESCS) where Fallout 4 has four slots, and
///     INFO links that name the phase they lead to. Counts of the master: Fallout76MasterRetailTests.
/// </summary>
public sealed class Fallout76SceneTests
{
    private const uint Scene = 0x01000800;
    private static readonly byte[] NewFlags = [0x41, 0x00, 0x04, 0x00, 0, 0, 0, 0];
    private static readonly byte[] OldFlags = [0x42, 0x00, 0xAA, 0x0A];

    /// <summary>
    ///     An ESCE and the ESCS after it are one choice; an ESCS without its ESCE is a choice too, and a zero is no
    ///     topic. Near miss: the same bytes as Fallout 4, which has no such list.
    /// </summary>
    [Fact]
    public void Choices_PairEachExitWithTheTopicAfterIt()
    {
        var records = Plugin(BethesdaGame.Fallout76);

        var scene = Assert.Single(records.Scenes);
        Assert.Equal(BethesdaGame.Fallout76, scene.Game);
        Assert.Equal(0x01000700u, scene.QuestFormId);
        Assert.Equal(["Greeting", "Choice"], scene.Phases.Select(phase => phase.Name));
        Assert.Equal("Guide", scene.Actions[1].AliasName);
        Assert.Equal(
            [
                new Fallout76SceneChoice { ExitTopicFormId = 0x01000920, ChoiceTopicFormId = 0x01000911 },
                new Fallout76SceneChoice { ChoiceTopicFormId = 0x01000912 },
                new Fallout76SceneChoice { ExitTopicFormId = 0x01000921 },
                new Fallout76SceneChoice { ChoiceTopicFormId = 0x01000913 }
            ],
            scene.Actions[1].Fallout76Choices);

        Assert.All(Plugin(BethesdaGame.Fallout4).Scenes.SelectMany(each => each.Actions),
            action => Assert.Empty(action.Fallout76Choices));
    }

    /// <summary>
    ///     The INFO's own data: the flags in four bytes of an eight-byte ENAM and in two of a four-byte one, the form
    ///     flags, the group and the scene link with its phase. Near miss: Fallout 4, which keeps its own data and
    ///     reads the flags in two bytes.
    /// </summary>
    [Fact]
    public void Infos_KeepTheirFlagsGroupAndSceneLink()
    {
        var infos = Plugin(BethesdaGame.Fallout76).Dialogues.ToDictionary(info => info.FormId);
        var fallout4 = Plugin(BethesdaGame.Fallout4).Dialogues.ToDictionary(info => info.FormId);

        Assert.Equal(
            new Fallout76InfoData { Flags = 0x40041, StartSceneFormId = Scene, StartScenePhaseName = "Choice" },
            infos[0x01000A11].Fallout76);
        Assert.Equal(
            new Fallout76InfoData
            {
                Flags = 0x42,
                GroupFormId = 0x01000A30,
                StartSceneFormId = 0x01000801,
                StartScenePhase = 2
            },
            infos[0x01000A12].Fallout76);
        Assert.Equal(new Fallout76InfoData { RecordFlags = 0x40 }, infos[0x01000A30].Fallout76);
        Assert.True(infos[0x01000A30].Fallout76!.IsGroup);
        Assert.Equal((byte)0x02, infos[0x01000A12].InfoFlags);
        Assert.Null(infos[0x01000A11].Fallout4);

        Assert.Null(fallout4[0x01000A11].Fallout76);
        Assert.Equal((ushort)0x41, fallout4[0x01000A11].Fallout4!.Flags);
    }

    /// <summary>
    ///     <c>dialogue scene</c> prints each choice with what the player picks, what the NPC says and where it leads,
    ///     the phase by its name and its index in that scene. Near miss: Fallout 4's slot words and rules.
    /// </summary>
    [Fact]
    public void SceneCommand_PrintsEachChoiceAndItsLink()
    {
        var lines = DialogueSceneCommand.Lines(Plugin(BethesdaGame.Fallout76), "testscene", out var found);

        Assert.True(found);
        Assert.Equal(
            [
                "SCEN 01000800 TestScene  quest 01000700 TestQuest  FNAM 0x20",
                "Phase 0  Greeting",
                "  Dialogue, Guide: Hello.",
                "Phase 1  Choice",
                "  Player Dialogue, Guide",
                "    Choice 1  \"Who are you?\"",
                "      A guide.",
                "        starts this scene again at phase 1, \"Choice\"",
                "        flag 0x40 is set (End Running Scene in Fallout 4; not read in Fallout 76)",
                "      Exit: Never mind.",
                "    Choice 2",
                "      \"Trade\": Look around.",
                "        starts 01000801 (not a scene of this file) at phase 2",
                "        flag 0x40 is set (End Running Scene in Fallout 4; not read in Fallout 76)",
                "      (an INFO group)",
                "    Choice 3: (no line)",
                "    Choice 4: (no line)"
            ], lines);
    }

    /// <summary>In a load order the new FormIDs move with the others; a choice with no exit keeps none.</summary>
    [Fact]
    public void Rebase_MovesTheChoicesAndTheLinks()
    {
        var records = new RecordCollection
        {
            Game = BethesdaGame.Fallout76,
            Scenes =
            [
                new SceneRecord
                {
                    Game = BethesdaGame.Fallout76, FormId = Scene,
                    Actions =
                    [
                        new SceneAction
                        {
                            Fallout76Choices =
                            [
                                new Fallout76SceneChoice
                                {
                                    ExitTopicFormId = 0x01000920, ChoiceTopicFormId = 0x01000911
                                },
                                new Fallout76SceneChoice { ChoiceTopicFormId = 0x01000912 }
                            ]
                        }
                    ]
                }
            ],
            Dialogues =
            [
                new DialogueRecord
                {
                    FormId = 0x01000A11,
                    Fallout76 = new Fallout76InfoData { GroupFormId = 0x01000A30, StartSceneFormId = Scene }
                }
            ]
        };

        var moved = RecordCollectionFormIdRebaser.Rebase(records, id => 0x05000000 | (id & 0x00FFFFFF));

        Assert.Equal(
            [
                new Fallout76SceneChoice { ExitTopicFormId = 0x05000920, ChoiceTopicFormId = 0x05000911 },
                new Fallout76SceneChoice { ChoiceTopicFormId = 0x05000912 }
            ],
            Assert.Single(Assert.Single(moved.Scenes).Actions).Fallout76Choices);
        Assert.Equal(new Fallout76InfoData { GroupFormId = 0x05000A30, StartSceneFormId = 0x05000800 },
            Assert.Single(moved.Dialogues).Fallout76);
    }

    /// <summary>
    ///     A quest with one alias, a scene of two phases (a line, then four choices) and their topics.
    /// </summary>
    private static RecordCollection Plugin(BethesdaGame game)
    {
        var records = new List<Record>
        {
            new("QUST", 0x01000700, 0, [Z("EDID", "TestQuest"), U32("ALST", 0), Z("ALID", "Guide")]),
            new("INFO", 0x01000A01, 0, [Z("NAM1", "Hello.")]),
            new("INFO", 0x01000A11, 0,
            [
                Sub("ENAM", NewFlags), Z("NAM1", "A guide."), Z("RNAM", "Who are you?"), U32("TSCE", Scene),
                Z("NAM0", "Choice")
            ]),
            new("INFO", 0x01000A12, 0,
            [
                Sub("ENAM", OldFlags), U32("GNAM", 0x01000A30), Z("NAM1", "Look around."), Z("RNAM", "Trade"),
                U32("TSCE", 0x01000801), U32("INTV", 2), Z("NAM0", "")
            ]),
            new("INFO", 0x01000A30, 0x40, []),
            new("INFO", 0x01000A20, 0, [Z("NAM1", "Never mind.")]),
            new("SCEN", Scene, 0,
            [
                Z("EDID", "TestScene"), U32("FNAM", 0x20), .. Phase("Greeting"), .. Phase("Choice"),
                .. Action(0, 1, 0, 0, U32("DATA", 0x01000901)),
                .. Action(3, 2, 1, 1,
                    U32("ESCE", 0x01000920), U32("ESCS", 0x01000911), U32("ESCS", 0x01000912),
                    U32("ESCE", 0x01000921), U32("ESCS", 0), U32("ESCE", 0), U32("ESCS", 0x01000913)),
                U32("PNAM", 0x01000700)
            ])
        };
        return Parse(game, records, new Dictionary<uint, List<uint>>
        {
            [0x01000901] = [0x01000A01],
            [0x01000911] = [0x01000A11],
            [0x01000912] = [0x01000A12, 0x01000A30],
            [0x01000920] = [0x01000A20]
        });
    }
}
