using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Fallout.Dialogue;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Ui;
using Xunit;
using F = BethesdaMultitool.Tests.Core.Formats.Fallout.Dialogue.FalloutDialogueViewFixtures;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     The Fallout arms of the Dialogue tab's shared rules (F12-DIALOGUE-GUI section 5), each with a case of the
///     fixture install and a case proving the arm is not taken for a plugin game's topic or record: the player's line,
///     the step's record, the row plan (labels, speakers, notes, the count line and its note, "Same words as", the
///     number column), the picker's order and kind words, and the self link of a choice.
/// </summary>
public sealed class FalloutDialogueArmsTests
{
    private static readonly string[] StartLabels = ["1", "2"];

    private static readonly string[] StartSpeakers = ["Villager", "The player"];

    private static readonly string[] OrderedNames = ["Zeta", "Alpha"];

    private static readonly string[] ByName = ["Alpha", "Zeta"];

    [Fact]
    public void OnlyAnOptionTopicIsThePlayersLine()
    {
        // Fallout: an option is the player's chosen line, a step never is. Control: the same Start step read under
        // Fallout 3's kind table (type 0) is a line the player picks, so the arm is the game's.
        var view = F.View();
        var start = F.Step(view, "TEST", "talk_p_proc");
        var option = F.Option(view, "TEST", "Goodbye.");
        var candidateLike = option with { Topic = option.Topic! with { Fallout = null } };

        Assert.True(DialogueStepRules.PlayerSpeaks(option, BethesdaGame.Fallout2));
        Assert.False(DialogueStepRules.PlayerSpeaks(start, BethesdaGame.Fallout1));
        Assert.False(DialogueStepRules.PlayerSpeaks(candidateLike, BethesdaGame.Fallout2));
        Assert.True(DialogueStepRules.PlayerSpeaks(start, BethesdaGame.Fallout3));
    }

    [Fact]
    public void AFalloutTopicHasNoStepRecord()
    {
        // The option's "This step" is the option itself, never the row that offered it. Control: a plugin topic
        // entered from another topic's response keeps that response as its record.
        var view = F.View();
        var start = F.Step(view, "TEST", "talk_p_proc");
        var option = F.Option(view, "TEST", "Goodbye.");
        var source = start.InfoChain[0].Info;
        var plugin = new TopicDialogueNode
        {
            TopicFormId = 0x10,
            Topic = new DialogTopicRecord { FormId = 0x10 }
        };
        var other = new TopicDialogueNode
        {
            TopicFormId = 0x20,
            Topic = new DialogTopicRecord { FormId = 0x20 }
        };

        Assert.Null(DialogueStepRules.StepRecord(source, start, option, option.InfoChain));
        Assert.Same(source, DialogueStepRules.StepRecord(source, other, plugin, []));
    }

    [Fact]
    public void TheRowPlanNumbersByMomentAndSaysWhoFloats()
    {
        // The Start step: "Who are you?" (1) by the script's speaker, "Floating." (2) over the player, as one line
        // after another, with the static reading's note even for one row. Control: plugin rows count responses and
        // number 1, 2, with no note for one plugin's order.
        var view = F.View();
        var test = F.Script(view, "TEST");
        var rows = F.Step(view, "TEST", "talk_p_proc").InfoChain.Select(node => node.Info).ToList();
        string Name(uint? id) => id == test.SpeakerFormId ? "Villager" : "?";

        var plan = ResponseRowPlan.Build(rows, ResponseOrderSource.ScriptWalk, Name,
            info => FalloutResponseWhen.Describe(info.Fallout!), null, F.Strings, game: BethesdaGame.Fallout2);
        var one = ResponseRowPlan.Build([rows[0]], ResponseOrderSource.ScriptWalk, Name,
            _ => ResponseWhen.None, null, F.Strings, game: BethesdaGame.Fallout2);
        var plugin = ResponseRowPlan.Build([Plugin(1, "Thanks."), Plugin(2, "Got it.")],
            ResponseOrderSource.StoredPlugin, _ => "Doc", _ => ResponseWhen.None, null, F.Strings);

        Assert.Equal(StartLabels, plan.Rows.Select(row => row.NumberText));
        Assert.Equal(StartSpeakers, plan.Rows.Select(row => row.Speaker));
        Assert.Equal("floats over the player", plan.Rows[1].TextNote);
        Assert.All(plan.Rows, row => Assert.Null(row.SpeakerFormId));
        Assert.Equal("2 lines, one after the other", plan.CountText);
        Assert.StartsWith("Read from the compiled script without running it.", plan.InfoNote, StringComparison.Ordinal);
        Assert.NotNull(one.OrderNote);
        Assert.Equal("2 responses", plugin.CountText);
        Assert.Equal(StartLabels, plugin.Rows.Select(row => row.NumberText));
        Assert.Null(plugin.OrderNote);
        Assert.Null(ResponseRowPlan.OrderNote(1, ResponseOrderSource.MemoryDump, F.Strings));
    }

    [Fact]
    public void SameWordsNameTheEarlierRowsLabelAndTheColumnFitsTheLongestLabel()
    {
        // Two alternatives with one text: the second has the same words as "1a"; a label "1.27" takes four
        // characters. Control: plugin rows say "Same words as 1" and their column is the row count's digits.
        var view = F.View();
        var line = F.Step(view, "TEST", "talk_p_proc").InfoChain[0].Info;
        DialogueRecord Labeled(uint formId, string label) => line with
        {
            FormId = formId,
            Fallout = new FalloutLineDetail
            {
                Script = line.Fallout!.Script,
                Step = line.Fallout.Step,
                Row = line.Fallout.Row with { Label = label }
            }
        };

        var fallout = ResponseRowPlan.Build([Labeled(1, "1a"), Labeled(2, "1b"), Labeled(3, "1.27")],
            ResponseOrderSource.ScriptWalk, _ => "Villager", _ => ResponseWhen.None, null, F.Strings);
        var plugin = ResponseRowPlan.Build([Plugin(1, "Thanks."), Plugin(2, "Thanks.")],
            ResponseOrderSource.StoredPlugin, _ => "Doc", _ => ResponseWhen.None, null, F.Strings);

        Assert.Equal("1a", fallout.Rows[1].SameWordsAsText);
        Assert.Equal(1, fallout.Rows[1].SameWordsAs);
        Assert.Equal("3 alternatives of one line", fallout.CountText);
        Assert.Equal(new ResponseRowColumns(48), ResponseRowPlan.ColumnWidths(fallout.Rows, 1.0));
        Assert.NotEqual(ResponseRowPlan.ColumnWidths(fallout.Rows.Count, 1.0),
            ResponseRowPlan.ColumnWidths(fallout.Rows, 1.0));
        Assert.Equal("1", plugin.Rows[1].SameWordsAsText);
        Assert.Equal(ResponseRowPlan.ColumnWidths(plugin.Rows.Count, 1.0), ResponseRowPlan.ColumnWidths(plugin.Rows,
            1.0));
    }

    [Fact]
    public void ThePickerListsAScriptsStepsInTheirOrderAndPluginTopicsByName()
    {
        // Fallout steps by their place (Zeta is the Start), plugin topics by name. Near miss for the first: by name.
        var zeta = Step("Zeta", 0);
        var alpha = Step("Alpha", 1);
        var plugin = new[] { Named("Zeta"), Named("Alpha") };

        Assert.Equal(OrderedNames, DialogueQuestTopicIndex.InPickerOrder(new[] { alpha, zeta }, topic => topic)
            .Select(topic => topic.TopicName));
        Assert.Equal(ByName, DialogueQuestTopicIndex.InPickerOrder(plugin, topic => topic)
            .Select(topic => topic.TopicName));
    }

    [Fact]
    public void APickerStepDrawsStartOrItsProcedureUnderAScriptAndASpeaker()
    {
        // Control: a plugin topic of type 0 is only said, and under a speaker's kind row says nothing.
        var view = F.View();
        var start = F.Step(view, "TEST", "talk_p_proc").Topic;
        var zulu = F.Step(view, "TEST", "Zulu").Topic;
        var plugin = new DialogTopicRecord { TopicType = 0 };

        Assert.Equal(new PickerTopicKind("Start", null), PickerTopicKind.For(start, false));
        Assert.Equal(new PickerTopicKind("Zulu", null), PickerTopicKind.For(zulu, true));
        Assert.Equal(new PickerTopicKind(null, "Topic"), PickerTopicKind.For(plugin, false));
        Assert.Equal(new PickerTopicKind(null, null), PickerTopicKind.For(plugin, true));
    }

    [Fact]
    public void APluginTopicThatLinksToItselfIsStillLeftOut()
    {
        // The Fallout exception (FalloutDialogueViewTests: an option offered again by its target stays) is a Fallout
        // choice's alone: a plugin topic linking to itself is no button of its own step.
        var topic = new TopicDialogueNode
        {
            TopicFormId = 0x30,
            Topic = new DialogTopicRecord { FormId = 0x30 }
        };
        var info = new InfoDialogueNode { Info = Plugin(0x31, "Again?") };
        info.ChoiceTopics.Add(topic);
        topic.InfoChain.Add(info);

        Assert.Empty(DialogueViewerHelper.CollectLinkedTopics(topic.InfoChain, topic.TopicFormId));
        Assert.Single(DialogueViewerHelper.CollectLinkedTopics(topic.InfoChain, 0x99));
    }

    private static DialogueRecord Plugin(uint formId, string text)
    {
        return new DialogueRecord
        {
            FormId = formId,
            Responses = [new DialogueResponse { Text = text }]
        };
    }

    private static TopicDialogueNode Step(string name, int order)
    {
        return new TopicDialogueNode
        {
            TopicName = name,
            Topic = new DialogTopicRecord
            {
                Fallout = new FalloutTopicDetail
                {
                    Kind = order == 0 ? FalloutTopicKind.Start : FalloutTopicKind.Node,
                    Order = order
                }
            }
        };
    }

    private static TopicDialogueNode Named(string name)
    {
        return new TopicDialogueNode
        {
            TopicName = name,
            Topic = new DialogTopicRecord { EditorId = name }
        };
    }
}
