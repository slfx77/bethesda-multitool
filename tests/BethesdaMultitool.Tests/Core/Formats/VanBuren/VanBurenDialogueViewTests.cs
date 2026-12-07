using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.VanBuren;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using Slfx77.Multitool.Core.Localization;
using Xunit;
using DetailRow = BethesdaMultitool.Core.EsmView.Dialogue.DialogueRecordDetailBuilder.DetailRow;
using F = BethesdaMultitool.Tests.Core.Formats.VanBuren.VanBurenScriptFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.VanBuren;

/// <summary>
///     The Van Buren conversations in the Dialogue tab (VB-SCRIPTS, VanBurenDialogueView) over the synthetic
///     conversation of <see cref="VanBurenScriptFixtures" />: one quest node, its Start and its nodes (N1 left out),
///     each node's lines with their conditions, every reply under every line, a reply stepping straight into the node
///     its link always opens, the ways on of a start, the speaker from the template naming the conversation, and the
///     Details' records and stored text. Every expected value was worked by hand from the fixture's listing, the view's
///     id order and the staged resw words (RESW-KEYS.txt).
/// </summary>
public sealed class VanBurenDialogueViewTests
{
    private const uint ScriptRecord = 0x65434417u;

    private const uint TemplateRecord = 0x6394D385u;

    private static readonly IStringCatalog Strings = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));

    private static readonly string[] Titles = ["Start", "Hello, <CHARNAME>.", "I am the Overseer."];

    private static readonly string?[] PickerDetails = ["RL1_N1", "N2", "N3"];

    private static readonly int[] Orders = [1, 2, 3];

    private static readonly uint[] TopicIds = [0xFF000003u, 0xFF000004u, 0xFF000005u];

    private static readonly string[] NodeTwoTexts = ["Hello, <CHARNAME>.", "Hello again."];

    private static readonly string[] ReplyTitles = ["Who are you?", "Goodbye."];

    private static readonly string[] StartNotes =
    [
        "Leads to N2: Hello, <CHARNAME>.",
        "Ends the conversation. F3.exe refuses a call its actions make: see Details."
    ];

    private static readonly string[] LineLabels =
        ["Conversation", "Node", "String", "Stored text", "Condition", "Node action"];

    private static readonly string?[] LineValues =
    [
        "Talk.dlg", "N2 (Node 2)", "2", "{c255}Hello, <CHARNAME>.", "NTC1_N2: IsDumbPC()",
        "NA2: SetGlobal(\"Talked\", 1)"
    ];

    private static readonly string[] ReplyLabels =
    [
        "Conversation", "Offered by", "Reply", "String", "Stored text", "Condition", "Action", "Link function",
        "Leads to"
    ];

    private static readonly string?[] ReplyValues =
    [
        "Talk.dlg", "N2 (Node 2)", "2", "5", "{c16711680}Goodbye.", "RC2_N2 never holds: it only returns 0",
        "RA2_N2: SetGlobal(\"Talked\", 2)", "RL2_N2", "the conversation ends"
    ];

    private static readonly string?[] EndValues =
    [
        "Talk.dlg", "2", "RL1_N1", "the conversation ends",
        "LA2_R1_N1: Myself(), FloatingSpeechText(?, 7 \"I like dogs!\", 5000)",
        "FloatingSpeechText(?, 7 \"I like dogs!\", 5000): F3.exe checks for 6 arguments, this call passes 3"
    ];

    private static readonly string?[] StartTopicValues =
    [
        "Talk.dlg", "Critters_TMTalker", "OnStartDialogue calls RL1_N1",
        "N1 is never called: OnStartDialogue calls its link directly"
    ];

    private static readonly uint[] AddedIds = [0xFF000009u, 0xFF00000Au, 0xFF00000Bu];

    private static VanBurenDialogueView View(bool withTemplate = true, IReadOnlyList<string>? texts = null)
    {
        var records = new RecordCollection { Game = BethesdaGame.VanBuren };
        records.GenericRecords.Add(new GenericEsmRecord
        {
            FormId = ScriptRecord,
            RecordType = "VSCR",
            EditorId = "Talk_dlg"
        });
        if (withTemplate)
        {
            records.GenericRecords.Add(new GenericEsmRecord
            {
                FormId = TemplateRecord,
                RecordType = "VCRT",
                EditorId = "Critters_TMTalker",
                FullName = "Talker",
                Fields = new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["DialogueScript"] = F.ConversationName,
                    ["EntityScript"] = "Talk.amx"
                }
            });
        }

        var table = VanBurenStringTable.Parse(VanBurenSyntheticInstall.StringTable(texts ?? F.Strings), "English.stf");
        return VanBurenDialogueView.Build([new VanBurenDialogueSource(F.ConversationName, F.ParsedConversation())],
            table, records, Strings, TestContext.Current.CancellationToken);
    }

    private static TopicDialogueNode Topic(VanBurenDialogueView view, int place)
    {
        return Assert.Single(view.Tree.QuestTrees.Values).Topics[place];
    }

    /// <summary>
    ///     One quest node "Talk" (editor id Talk.dlg, the name the game loads); its topics the Start, then N2 and N3
    ///     titled by their first line as shown (N1, which no code calls, left out); picker details the start link and
    ///     the node functions; the ids in build order. Counts: 1 conversation, 2 nodes, 3 lines, 2 replies (N1's is
    ///     the Start), 6 rows. Near misses: N1 listed, a node titled by its editor label ("Node 2").
    /// </summary>
    [Fact]
    public void AConversationIsAQuestNodeOfItsStartAndItsNodes()
    {
        var view = View();
        var node = Assert.Single(view.Tree.QuestTrees.Values);

        Assert.Equal(0xFF000001u, node.QuestFormId);
        Assert.Equal("Talk", node.QuestName);
        Assert.Equal("Talk.dlg", view.Names.GetEditorId(node.QuestFormId));
        Assert.Equal(Titles, node.Topics.Select(static topic => topic.TopicName));
        Assert.Equal(PickerDetails, node.Topics.Select(static topic => topic.Topic!.Classic!.PickerDetail()));
        Assert.Equal(Orders, node.Topics.Select(static topic => topic.Topic!.Classic!.Order));
        Assert.Equal(TopicIds, node.Topics.Select(static topic => topic.TopicFormId));
        Assert.Equal(new VanBurenDialogueCounts(1, 2, 3, 2, 6), view.Counts);
    }

    /// <summary>
    ///     The speaker is the template whose EEOV names the conversation, by its name ("Talker"), its editor id the
    ///     template's. With no such template the speaker is the conversation's own name. Either way its picker row
    ///     draws the name alone, with no second text (look 147's A1). Near misses: build 87's "Named by template
    ///     Critters_TMTalker" and "No template names this conversation", which left the name no room in the picker.
    /// </summary>
    [Fact]
    public void TheSpeakerIsTheTemplateNamingTheConversation()
    {
        var view = View();
        var row = Topic(view, 1).InfoChain[0].Info;

        Assert.Equal(0xFF000002u, row.SpeakerFormId);
        Assert.Equal("Talker", view.Names.GetDisplayName(0xFF000002u));
        Assert.Equal("Critters_TMTalker", view.Names.GetEditorId(0xFF000002u));
        Assert.Null(view.SpeakerDetail(0xFF000002u));

        var alone = View(false);
        Assert.Equal("Talk", alone.Names.GetDisplayName(0xFF000002u));
        Assert.Equal("Talk", alone.Names.GetEditorId(0xFF000002u));
        Assert.Null(alone.SpeakerDetail(0xFF000002u));
    }

    /// <summary>
    ///     N2's rows are its two lines as shown (markup left out), numbered 1 and 2; the first behind NTC1_N2 in script
    ///     terms, the second Otherwise (NTC2_N2 always holds, so it is not shown); "2 lines" and its note; no end line
    ///     (N2 registers replies). N3's one line ends in "This node registers no reply." Near misses: the stored
    ///     "{c255}" text shown, the always-true NTC2_N2 shown.
    /// </summary>
    [Fact]
    public void ANodesLinesShowTheirTextAndTheirConditions()
    {
        var view = View();
        var two = Topic(view, 1);
        var rows = two.InfoChain.Select(static node => node.Info).ToList();

        Assert.Equal(NodeTwoTexts, rows.Select(static row => Assert.Single(row.Responses).Text));
        Assert.Equal("2", rows[1].Classic!.Label);
        var first = Assert.Single(rows[0].Classic!.Conditions().Lines);
        Assert.Equal("NTC1_N2: IsDumbPC()", first.Text);
        Assert.True(first.IsScript);
        Assert.Equal("Otherwise: only when the rows before it did not run",
            Assert.Single(rows[1].Classic!.Conditions().Lines).Text);
        Assert.Equal("2 lines, each registered when its conditions hold",
            ClassicDialogueLine.CountLineOf(rows, Strings));
        Assert.NotNull(rows[0].Classic!.OrderNote(Strings));
        Assert.Null(rows[0].Classic!.EndLine(Strings));
        Assert.False(rows[0].Classic!.ShortFormRuleApplies);

        var three = Topic(view, 2).InfoChain[0].Info;
        Assert.Equal("This node registers no reply.", three.Classic!.EndLine(Strings));
        Assert.Equal("1 line", three.Classic!.CountLine([three.Classic!], Strings));
    }

    /// <summary>
    ///     Every line of N2 offers its two replies, titled by the player's line; reply 1's link always opens N3, so its
    ///     rows ARE N3's rows (a click steps straight into N3) and its button draws nothing more; reply 2's button says
    ///     its condition and that it ends the conversation, and its one row says so. A reply is the player's line; a
    ///     node and the Start never are (DialogueStepRules, VanBuren). Near misses: a copy of N3's rows, PlayerSpeaks
    ///     null for Van Buren.
    /// </summary>
    [Fact]
    public void EveryLineOffersTheNodesReplies()
    {
        var view = View();
        var two = Topic(view, 1);
        var three = Topic(view, 2);
        var replies = two.InfoChain[0].ChoiceTopics;

        Assert.Equal(ReplyTitles, replies.Select(static topic => topic.TopicName));
        Assert.Equal(2, two.InfoChain[1].ChoiceTopics.Count);
        Assert.Same(replies[1], two.InfoChain[1].ChoiceTopics[1]);
        Assert.Same(three.InfoChain, replies[0].InfoChain);
        Assert.Null(ClassicDialogueTopic.ChoiceWordsOf(replies[0], two.InfoChain[0], Strings));
        Assert.Equal("When: RC2_N2; ends the conversation",
            ClassicDialogueTopic.ChoiceWordsOf(replies[1], two.InfoChain[0], Strings));
        Assert.Equal("Ends the conversation.",
            Assert.Single(replies[1].InfoChain).Info.Classic!.Note(Strings));

        Assert.True(DialogueStepRules.PlayerSpeaks(replies[0], BethesdaGame.VanBuren));
        Assert.False(DialogueStepRules.PlayerSpeaks(two, BethesdaGame.VanBuren));
        Assert.False(DialogueStepRules.PlayerSpeaks(Topic(view, 0), BethesdaGame.VanBuren));
        Assert.Null(DialogueStepRules.PlayerSpeaks(replies[0], BethesdaGame.Unknown));
    }

    /// <summary>
    ///     The Start's rows are RL1_N1's ways on in code order: N2 behind LC1_R1_N1 (its row's button opens N2, the
    ///     button's words "opens N2"), then the end, Otherwise, whose action's three-argument FloatingSpeechText F3.exe
    ///     refuses (it checks 6), said in its note and its Details. Near misses: the Start entered at N1, the refused
    ///     bark shown as said.
    /// </summary>
    [Fact]
    public void TheStartGoesOnInCodeOrder()
    {
        var view = View();
        var start = Topic(view, 0);
        var rows = start.InfoChain;

        Assert.Equal(StartNotes, rows.Select(static row => row.Info.Classic!.Note(Strings)));
        Assert.Same(Topic(view, 1), Assert.Single(rows[0].ChoiceTopics));
        Assert.Equal("opens N2", ClassicDialogueTopic.ChoiceWordsOf(Topic(view, 1), rows[0], Strings));
        Assert.Equal("LC1_R1_N1: GetGlobal(\"Talked\")",
            Assert.Single(rows[0].Info.Classic!.Conditions().Lines).Text);
        Assert.Equal("Otherwise: only when the rows before it did not run",
            Assert.Single(rows[1].Info.Classic!.Conditions().Lines).Text);
        Assert.Empty(rows[1].ChoiceTopics);
        Assert.Equal("2 ways on, in code order",
            ClassicDialogueLine.CountLineOf([.. rows.Select(static row => row.Info)], Strings));
        Assert.Equal(EndValues, Values(rows[1].Info.Classic!.Details()));
        Assert.Equal(StartTopicValues, Values(start.Topic!.Classic!.StepDetails()));
        Assert.Equal(TemplateRecord, start.Topic!.Classic!.StepDetails()[1].LinkFormId);
    }

    /// <summary>
    ///     A call's English.stf argument is shown in ONE pair of quotes (look 147's A2): English.stf stores 495 of its
    ///     3,281 lines wrapped in their own pair (950 is "I like dogs!", quotes included), and that pair comes off
    ///     before the line is cut to 40 characters, so a long line is cut inside the quotes and still closes with one.
    ///     A line that only starts with a quote keeps it, and a bare line is quoted as before. Near misses: build 87's
    ///     7 ""I like dogs!"", and a long line opened by two quotes and closed by one.
    /// </summary>
    [Theory]
    [InlineData("\"I like dogs!\"", "FloatingSpeechText(?, 7 \"I like dogs!\", 5000)")]
    [InlineData("{c255}\"I like dogs!\"", "FloatingSpeechText(?, 7 \"I like dogs!\", 5000)")]
    [InlineData("\"Dogs are smart, and the smartest dogs are the loyal ones!\"",
        "FloatingSpeechText(?, 7 \"Dogs are smart, and the smartest dogs a\u2026\", 5000)")]
    [InlineData("\"Glowy\"?  What?", "FloatingSpeechText(?, 7 \"\"Glowy\"?  What?\", 5000)")]
    [InlineData("I like dogs!", "FloatingSpeechText(?, 7 \"I like dogs!\", 5000)")]
    public void ACallsStoredLineIsQuotedOnce(string stored, string call)
    {
        string[] texts = [.. F.Strings];
        texts[6] = stored;
        var details = Topic(View(texts: texts), 0).InfoChain[1].Info.Classic!.Details();

        Assert.Equal("LA2_R1_N1: Myself(), " + call, details[^2].Value);
        Assert.Equal(call + ": F3.exe checks for 6 arguments, this call passes 3", details[^1].Value);
    }

    /// <summary>
    ///     A line's Details link the VSCR record (0x65434417, Talk.dlg hashed under 0x65) and the VSTF record of its
    ///     string (0x64000002), keep the stored text with its markup, and name its condition and its node's action in
    ///     script terms. A reply's Details name the node offering it, its number, string, condition, action, link and
    ///     where it leads.
    /// </summary>
    [Fact]
    public void DetailsNameTheRecordsAndTheStoredText()
    {
        var view = View();
        var row = Topic(view, 1).InfoChain[0];
        var details = row.Info.Classic!.Details();

        Assert.Equal(LineLabels, details.Select(static detail => detail.Label));
        Assert.Equal(LineValues, Values(details));
        Assert.Equal(ScriptRecord, details[0].LinkFormId);
        Assert.Equal(0x64000002u, details[2].LinkFormId);

        var reply = row.ChoiceTopics[1].Topic!.Classic!.ChoiceDetails(row.Info.Classic);
        Assert.Equal(ReplyLabels, reply.Select(static detail => detail.Label));
        Assert.Equal(ReplyValues, Values(reply));
        Assert.Equal(0x64000005u, reply[3].LinkFormId);
    }

    /// <summary>
    ///     Back and Forward reach what no list holds: the two reply topics and reply 2's end row, by their own ids;
    ///     reply 1's rows are N3's, which N3's own listing indexes. An id the index holds is kept.
    /// </summary>
    [Fact]
    public void AddToIndexesTheRepliesAndTheirOwnRows()
    {
        var view = View();
        var index = new Dictionary<uint, TopicDialogueNode>();

        view.AddTo(index);

        Assert.Equal(AddedIds, index.Keys.Order());
        Assert.Same(index[0xFF00000Au], index[0xFF00000Bu]);
        Assert.Same(view.ExtraTopics[1], index[0xFF00000Au]);
    }

    /// <summary>The browse word for Van Buren is "Conversation"; Battlespire keeps "Talker" (the near miss).</summary>
    [Fact]
    public void TheBrowseWordIsConversation()
    {
        Assert.Equal("Conversation", ClassicDialogueTopic.BrowseWord(BethesdaGame.VanBuren, Strings));
        Assert.Equal("Talker", ClassicDialogueTopic.BrowseWord(BethesdaGame.Battlespire, Strings));
    }

    /// <summary>
    ///     The shown text leaves out the color, italic, bold and underline codes and keeps tokens and any other brace.
    /// </summary>
    [Theory]
    [InlineData("{c255}Hi.", "Hi.")]
    [InlineData("{ic255}You{}?", "You?")]
    [InlineData("I'll {b}take {}it.", "I'll take it.")]
    [InlineData("Hello, <CHARNAME>.", "Hello, <CHARNAME>.")]
    [InlineData("{not code}", "{not code}")]
    [InlineData("{C255}upper", "{C255}upper")]
    public void MarkupIsLeftOutOfTheShownText(string stored, string shown)
    {
        Assert.Equal(shown, VanBurenDialogueWords.Shown(stored));
    }

    private static List<string?> Values(List<DetailRow> rows) => [.. rows.Select(static row => row.Value)];
}
