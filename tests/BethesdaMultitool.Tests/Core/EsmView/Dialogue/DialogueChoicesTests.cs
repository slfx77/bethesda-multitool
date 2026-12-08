using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Games;
using Slfx77.Multitool.Core.Localization;
using Xunit;
using F = BethesdaMultitool.Tests.Core.Formats.Fallout.Dialogue.FalloutDialogueViewFixtures;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     CHOICES-STEPPER M1 and M2: the Choices region lists what the opened (or only) response offers as its game
///     stores it: its links in stored order, each topic once, no link inferred from another response's TCLF, no union
///     of several responses, and the end text of a response that offers none (else the region collapses). Synthetic
///     topics as DialogueFooterListTests builds them; the strings are their keys; Oblivion unless a test names its
///     game.
/// </summary>
public sealed class DialogueChoicesTests
{
    private const byte Goodbye = 0x01;
    private const byte SpeechChallenge = 0x80;

    private static readonly IStringCatalog Keys = new KeyEchoCatalog();

    private static readonly float[] StoredPriorities = [10f, 50f, 30f];
    private static readonly string[] FalloutOptions = ["Goodbye.", "Sixth.", "Again."];

    /// <summary>
    ///     A response's links come back in the order it stores them, whatever their topics' priorities (New Vegas reads
    ///     "its choices, unsorted"; Skyrim keeps stored order), in Replies and in the region alike. Near miss: today's
    ///     priority sort, high first (50, 30, 10).
    /// </summary>
    [Fact]
    public void Replies_keep_stored_order()
    {
        var row = Linked(0x100, Prioritized(0xA, 10), Prioritized(0xB, 50), Prioritized(0xC, 30));

        var replies = DialogueChoices.Replies(row, BethesdaGame.Oblivion);
        var region = DialogueChoices.For([row], row, Inputs());

        Assert.Equal(StoredPriorities, replies.Select(reply => reply.Target.Topic!.Priority));
        Assert.Equal(StoredPriorities, region.Choices.Select(choice => choice.Target.Topic!.Priority));
    }

    /// <summary>
    ///     A topic in the response's ChoiceTopics that its LinkToTopics (TCLT) does not name is one the tree builder
    ///     inferred from another response's TCLF; it is left out. Near miss: every ChoiceTopics entry listed (B and X).
    /// </summary>
    [Fact]
    public void Replies_leave_out_links_the_response_does_not_store()
    {
        var b = Topic(0xB, "Bandits", "bandits");
        var x = Topic(0xE, "Inferred", "inferred");
        var row = Row(0x100, null, 0, [b, x], [b]);

        var reply = Assert.Single(DialogueChoices.Replies(row, BethesdaGame.Oblivion));
        var choice = Assert.Single(DialogueChoices.For([row], row, Inputs()).Choices);

        Assert.Same(b, reply.Target);
        Assert.Same(row, reply.Source);
        Assert.Same(b, choice.Target);
    }

    /// <summary>
    ///     Morrowind's Choice answers are in ChoiceTopics with no TCLT to name them: both are kept, in order. Control:
    ///     the same row read as an Oblivion response offers none. Near miss: the TCLT rule applied to Morrowind.
    /// </summary>
    [Fact]
    public void Morrowind_answers_are_kept()
    {
        var first = Topic(0xA1, "Yes", null);
        var second = Topic(0xA2, "No", null);
        var row = Row(0x100, null, 0, [first, second], []);

        var answers = DialogueChoices.Replies(row, BethesdaGame.Morrowind);
        var region = DialogueChoices.For([row], row, Inputs(game: BethesdaGame.Morrowind));

        Assert.Collection(answers,
            answer => Assert.Same(first, answer.Target),
            answer => Assert.Same(second, answer.Target));
        Assert.Equal(2, region.Choices.Count);
        Assert.Empty(DialogueChoices.Replies(row, BethesdaGame.Oblivion));
    }

    /// <summary>
    ///     A response that stores a link to its own topic offers it (no read rule drops a self-link). Near miss:
    ///     today's exclusion of the shown topic (DialogueViewerHelper.CollectLinkedTopics), which leaves nothing.
    /// </summary>
    [Fact]
    public void A_self_link_is_offered()
    {
        var self = Topic(0x50, "Tell me again", "tellagain");
        var row = new InfoDialogueNode
        {
            Info = new DialogueRecord
            {
                FormId = 0x100,
                TopicFormId = self.TopicFormId,
                LinkToTopics = [self.TopicFormId]
            },
            ChoiceTopics = [self]
        };
        self.InfoChain.Add(row);

        var reply = Assert.Single(DialogueChoices.Replies(row, BethesdaGame.Oblivion));
        var choice = Assert.Single(DialogueChoices.For(self.InfoChain, row, Inputs()).Choices);

        Assert.Same(self, reply.Target);
        Assert.Same(self, choice.Target);
    }

    /// <summary>
    ///     The row's links come first, then its follow-up's, each topic once with the first response that offers it.
    ///     Near misses: B twice, or B credited to the follow-up.
    /// </summary>
    [Fact]
    public void Follow_up_links_follow_each_topic_once()
    {
        var b = Topic(0xB, "Bandits", "bandits");
        var c = Topic(0xC, "Caravans", "caravans");
        var followUp = Linked(0x101, b, c);
        var row = Row(0x100, null, 0, [b], [b], followUp);

        var replies = DialogueChoices.Replies(row, BethesdaGame.Oblivion);

        Assert.Collection(replies,
            reply =>
            {
                Assert.Same(b, reply.Target);
                Assert.Same(row, reply.Source);
            },
            reply =>
            {
                Assert.Same(c, reply.Target);
                Assert.Same(followUp, reply.Source);
            });
    }

    /// <summary>
    ///     A Goodbye response offers no choice even with links, and the region says that it ends the conversation.
    ///     Near misses: its links listed, or the region collapsed.
    /// </summary>
    [Fact]
    public void A_Goodbye_response_offers_none_and_ends()
    {
        var b = Topic(0xB, "Bandits", "bandits");
        var row = Row(0x100, null, Goodbye, [b], [b]);

        var region = DialogueChoices.For([row], row, Inputs());

        Assert.Empty(DialogueChoices.Replies(row, BethesdaGame.Oblivion));
        Assert.Empty(region.Choices);
        Assert.Equal("Dialogue_End_Goodbye", region.EndText);
        Assert.False(region.IsEmpty);
    }

    /// <summary>
    ///     Several responses shown and none opened give nothing (no game lists a union of its responses' replies); the
    ///     opened one gives its own; a single response gives its own unopened. Near miss: the union of B and C.
    /// </summary>
    [Fact]
    public void No_union_without_an_opened_row()
    {
        var b = Topic(0xB, "Bandits", "bandits");
        var c = Topic(0xC, "Caravans", "caravans");
        var first = Linked(0x100, b);
        var second = Linked(0x101, c);

        var none = DialogueChoices.For([first, second], null, Inputs());
        var opened = DialogueChoices.For([first, second], second, Inputs());
        var only = DialogueChoices.For([first], null, Inputs());

        Assert.True(none.IsEmpty);
        Assert.Same(c, Assert.Single(opened.Choices).Target);
        Assert.Same(b, Assert.Single(only.Choices).Target);
    }

    /// <summary>
    ///     A plugin response with no link and no Goodbye flag shows nothing: the region collapses. Near miss: an end
    ///     line of our reading ("the conversation goes back to the topic list").
    /// </summary>
    [Fact]
    public void A_plain_row_without_links_collapses()
    {
        var row = Row(0x100, null, 0, [], []);

        Assert.True(DialogueChoices.For([row], row, Inputs()).IsEmpty);
        Assert.True(DialogueChoices.For([row], null, Inputs()).IsEmpty);
    }

    /// <summary>
    ///     A classic view row says its own end: the Fallout fixture's Start step floats "Floating." after "Who are
    ///     you?", and that float ends the walk ("No choice is offered after this line."). The first row offers its
    ///     three options in script order, and "Goodbye." carries its words ("Intelligence 4+, When: local 4 is 0").
    ///     Near misses: no end text (the Goodbye rule alone), the options dropped by the TCLT rule (a view row stores
    ///     no TCLT), or a choice without its words.
    /// </summary>
    [Fact]
    public void A_classic_row_says_its_own_end()
    {
        var view = F.View();
        var start = F.Step(view, "TEST", "talk_p_proc");
        var inputs = new DialogueChoiceInputs(BethesdaGame.Fallout2, false, F.Strings);

        var floating = DialogueChoices.For(start.InfoChain, start.InfoChain[1], inputs);
        var first = DialogueChoices.For(start.InfoChain, start.InfoChain[0], inputs);

        Assert.Empty(floating.Choices);
        Assert.Equal("No choice is offered after this line.", floating.EndText);
        Assert.Equal(FalloutOptions, first.Choices.Select(choice => choice.Target.TopicName));
        Assert.Equal("Intelligence 4+, When: local 4 is 0", first.Choices[0].Words);
        Assert.Null(first.EndText);
    }

    /// <summary>
    ///     A choice reads as its row: the source's prompt with the challenge outcome taken off and said first, the
    ///     speech check of the target's response with its difficulty, then the text. Near miss: the footer's
    ///     "(ends conversation)" word after the text (DialogueFooterListTests' unlocked row), or the prompt kept whole.
    /// </summary>
    [Fact]
    public void A_choice_reads_as_its_row()
    {
        var pay = Topic(0xC, null, "MQPay", Info(0x200, null, Goodbye | SpeechChallenge, 4));
        var source = Row(0x400, "[SUCCEEDED] I'll pay.", 0, [pay], [pay]);

        var choice = Assert.Single(DialogueChoices.For([source], source, Inputs()).Choices);

        Assert.Equal("I'll pay.", choice.Text);
        Assert.Equal("SUCCEEDED", choice.Outcome);
        Assert.Equal("Hard", choice.SpeechDifficulty);
        Assert.Equal("Dialogue_Flag_Speech|Hard", choice.Speech);
        Assert.Null(choice.Words);
        Assert.Same(pay, choice.Target);
        Assert.Same(source, choice.Source);
        Assert.Equal("SUCCEEDED, Dialogue_Flag_Speech|Hard, I'll pay.", choice.ToString());
    }

    /// <summary>
    ///     Under Show Editor ID a choice is named "editor ID (FormID)". Near miss: the topic text ("Background").
    /// </summary>
    [Fact]
    public void Editor_ids_name_the_choice()
    {
        var background = Topic(0xA, "Background", "background");
        var row = Linked(0x100, background);

        var choice = Assert.Single(DialogueChoices.For([row], row, Inputs(showEditorIds: true)).Choices);

        Assert.Equal("background (0x0000000A)", choice.Text);
        Assert.Equal("background (0x0000000A)", choice.ToString());
    }

    /// <summary>
    ///     The row to focus after Back or Forward is the choice taken from the stop, else the first; with no choice
    ///     there is none (-1). Near misses: the first row while the taken choice is listed, or 0 for an empty list.
    /// </summary>
    [Fact]
    public void FocusRow_finds_the_choice_taken()
    {
        var b = Topic(0xB, "Bandits", "bandits");
        var c = Topic(0xC, "Caravans", "caravans");
        var row = Linked(0x100, b, c);
        var choices = DialogueChoices.For([row], row, Inputs()).Choices;

        Assert.Equal(1, DialogueChoices.FocusRow(choices, c.TopicFormId));
        Assert.Equal(0, DialogueChoices.FocusRow(choices, 0xFFFF));
        Assert.Equal(0, DialogueChoices.FocusRow(choices, null));
        Assert.Equal(-1, DialogueChoices.FocusRow([], c.TopicFormId));
    }

    /// <summary>The region's inputs: Oblivion unless named, editor IDs off, the key echo catalog.</summary>
    private static DialogueChoiceInputs Inputs(bool showEditorIds = false,
        BethesdaGame game = BethesdaGame.Oblivion) =>
        new(game, showEditorIds, Keys);

    /// <summary>A response whose ChoiceTopics and LinkToTopics (TCLT) both list the topics.</summary>
    private static InfoDialogueNode Linked(uint formId, params TopicDialogueNode[] topics) =>
        Row(formId, null, 0, topics, topics);

    /// <summary>
    ///     A response offering <paramref name="offered" /> (its ChoiceTopics) that stores links to
    ///     <paramref name="stored" /> (its LinkToTopics), with its follow-up responses.
    /// </summary>
    private static InfoDialogueNode Row(uint formId, string? prompt, byte flags, TopicDialogueNode[] offered,
        TopicDialogueNode[] stored, params InfoDialogueNode[] followUps) =>
        new()
        {
            Info = new DialogueRecord
            {
                FormId = formId,
                PromptText = prompt,
                InfoFlags = flags,
                LinkToTopics = [.. stored.Select(static topic => topic.TopicFormId)]
            },
            ChoiceTopics = [.. offered],
            FollowUpInfos = [.. followUps]
        };

    /// <summary>A topic with a priority and a name that says it, and no responses.</summary>
    private static TopicDialogueNode Prioritized(uint formId, float priority) =>
        new()
        {
            Topic = new DialogTopicRecord
            {
                FormId = formId,
                FullName = string.Create(CultureInfo.InvariantCulture, $"Priority {priority}"),
                Priority = priority
            },
            TopicFormId = formId
        };

    /// <summary>A topic with its name (FULL), its editor ID and its responses.</summary>
    private static TopicDialogueNode Topic(uint formId, string? name, string? editorId,
        params InfoDialogueNode[] infos) =>
        new()
        {
            Topic = new DialogTopicRecord { FormId = formId, EditorId = editorId, FullName = name },
            TopicFormId = formId,
            TopicName = editorId,
            InfoChain = [.. infos]
        };

    /// <summary>A topic's response with its prompt, flags and speech difficulty, and one spoken line.</summary>
    private static InfoDialogueNode Info(uint formId, string? prompt, byte flags, uint difficulty) =>
        new()
        {
            Info = new DialogueRecord
            {
                FormId = formId,
                PromptText = prompt,
                InfoFlags = flags,
                Difficulty = difficulty,
                Responses = [new DialogueResponse { Text = "A line." }]
            }
        };

    /// <summary>A catalog that resolves a message to its key and its arguments, separated by '|'.</summary>
    private sealed class KeyEchoCatalog : IStringCatalog
    {
        /// <inheritdoc />
        public CultureInfo Culture => CultureInfo.InvariantCulture;

        /// <inheritdoc />
        public string GetString(string key) => key;

        /// <inheritdoc />
        public string Format(string key, params object?[] arguments) =>
            key + "|" + string.Join("|",
                arguments.Select(static argument => Convert.ToString(argument, CultureInfo.InvariantCulture)));
    }
}
