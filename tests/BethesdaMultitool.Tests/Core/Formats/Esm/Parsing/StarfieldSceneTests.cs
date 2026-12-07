using BethesdaMultitool.CLI.Commands.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue.Scenes;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Games;
using Xunit;
using Record = BethesdaMultitool.Tests.Core.Formats.Esm.Parsing.Fallout4ScenePluginBytes.Record;
using static BethesdaMultitool.Tests.Core.Formats.Esm.Parsing.Fallout4ScenePluginBytes;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

public sealed class StarfieldSceneTests
{
    [Fact]
    public void SceneKeepsPhaseConditionsAndQuestAliasesSeparateFromNestedActionFields()
    {
        var records = Parse(BethesdaGame.Starfield,
        [
            new Record("QUST", 0x100, 0,
            [
                U32("ALST", 9), Z("ALID", "Guide"), Empty("ALED"),
                U32("ALCS", 40), Empty("ALED"), Z("ALID", "Outside")
            ]),
            new Record("SCEN", 0x200, 0,
            [
                Z("EDID", "MenuTest"), U32("FNAM", 0x10),
                .. Phase("Greeting", start: [Ctda(72, 1)], completion: [Ctda(14, 2)]),
                I32("ALID", 9), U32("LNAM", 2), U32("DNAM", 26),
                .. Action(1, 4, 0, 0, U32("PNAM", 0x500)),
                .. Action(5, 5, 0, 0, U32("DATA", 0x700)),
                .. Action(6, 6, 0, 0, U32("HNAM", 17)),
                U32("PNAM", 0x100)
            ])
        ], []);

        var scene = Assert.Single(records.Scenes);
        Assert.True(scene.IsPlayerDialogueScene);
        Assert.False(scene.PreventsPlayerExit);
        Assert.Equal(0x100u, scene.QuestFormId);
        var phase = Assert.Single(scene.Phases);
        Assert.Equal("Greeting", phase.Name);
        Assert.Equal((ushort)72, Assert.Single(phase.StartConditions).FunctionIndex);
        Assert.Equal((ushort)14, Assert.Single(phase.CompletionConditions).FunctionIndex);
        var actor = Assert.Single(scene.Actors);
        Assert.Equal("Guide", actor.AliasName);
        Assert.Equal(2u, actor.Flags);
        Assert.Equal(26u, actor.BehaviourFlags);
        Assert.Equal([SceneActionType.Package, SceneActionType.Radio, SceneActionType.Move],
            scene.Actions.Select(action => action.Type));
        Assert.Equal(0x700u, scene.Actions[1].TopicFormId);
    }

    [Fact]
    public void ChoicesKeepAuthoredOrderAndOnlyPairResponsesWithTheirOwnOpening()
    {
        var choices = new List<RawSubrecord> { U32("ESCS", 0xBAD) };
        for (uint i = 0; i < 5; i++)
        {
            choices.Add(U32("ESCE", 0x300 + i));
            if (i == 1)
            {
                continue;
            }

            choices.Add(U32("ESCS", 0x400 + i));
        }

        choices.AddRange([U32("ESCE", 0x305), U32("PPST", 0x501), U32("PNST", 0x502),
            U32("PASP", 0x600), U32("PAPI", 3), Z("PAPN", "Farewell"), U32("ESCS", 0x405)]);
        var records = Parse(BethesdaGame.Starfield,
        [
            new Record("SCEN", 0x200, 0,
            [
                Z("EDID", "Choices"), .. Phase("Greet"), .. Action(3, 1, 0, 0, [.. choices]),
                .. Action(4, 2, 0, 0, U32("STSC", 0x600), U32("LCEP", 0x601))
            ])
        ], []);
        var scene = Assert.Single(records.Scenes);
        var action = scene.Actions[0];
        Assert.Equal(6, action.StarfieldChoices.Count);
        Assert.Null(action.StarfieldChoices[1].NpcTopicFormId);
        Assert.Equal(0x402u, action.StarfieldChoices[2].NpcTopicFormId);
        var last = action.StarfieldChoices[^1];
        Assert.Equal(0x305u, last.PlayerTopicFormId);
        Assert.Equal(0x405u, last.NpcTopicFormId);
        Assert.Equal(0x501u, last.PlayerSubtypeFormId);
        Assert.Equal(0x502u, last.NpcSubtypeFormId);
        Assert.Equal(0x600u, last.StartSceneFormId);
        Assert.Equal(3u, last.PhaseIndex);
        Assert.Equal("Farewell", last.PhaseName);
        Assert.Equal([0x600u, 0x601u], scene.Actions[1].StartSceneFormIds);

        var lines = DialogueSceneCommand.Lines(records, "Choices", out var found);
        Assert.True(found);
        Assert.Contains("    Choice 6", lines);
        Assert.Contains(lines, line => line.Contains("NPC 00000405", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, line => line.Contains("Positive", StringComparison.Ordinal));
    }
}
