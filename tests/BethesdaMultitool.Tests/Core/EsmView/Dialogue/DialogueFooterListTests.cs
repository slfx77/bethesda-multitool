using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Games;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     DIALOGUE-FOOTER-LAZY (the triage of the hang, TRIAGE-hang.md 1 and 2: Morrowind's loop-back footer held 2,355
///     buttons): a footer topic list of more than ten topics is one collapsed control whose rows are made only when it
///     opens, a list of ten or fewer stays inline; the rows read as the buttons before the package read (their names,
///     Show Editor ID, the words in display order). Synthetic topics; the strings are their keys.
/// </summary>
public sealed class DialogueFooterListTests
{
    private const byte Goodbye = 0x01;
    private const byte SpeechChallenge = 0x80;

    private static readonly IStringCatalog Keys = new KeyEchoCatalog();

    private static readonly string[] PlainNames = ["Background", "Little secret"];
    private static readonly string[] PlainAccessible =
        ["Dialogue_Choice_Visited, Background", "Dialogue_Choice_NoInfo, Little secret"];
    private static readonly string[] EditorIdNames = ["background (0x0000000A)", "little secret (0x0000000B)"];

    /// <summary>
    ///     The rule is by count: 0, 1 and 10 topics inline, 11 and 2,355 collapsed; no row is made by the plan. Near
    ///     miss: a limit of 11 (11 inline) or a ">=" rule (10 collapsed).
    /// </summary>
    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(DialogueFooterList.InlineLimit, false)]
    [InlineData(DialogueFooterList.InlineLimit + 1, true)]
    [InlineData(2355, true)]
    public void A_list_folds_above_ten_topics(int count, bool collapsed)
    {
        var list = DialogueFooterList.Loopback(Topics(count), Inputs(showEditorIds: false));

        Assert.Equal(10, DialogueFooterList.InlineLimit);
        Assert.Equal(count, list.Count);
        Assert.Equal(collapsed, list.Collapsed);
        Assert.False(list.ChoicesMade);
    }

    /// <summary>
    ///     Morrowind's 2,355 topics: the title names the heading and the count of TOPICS before any row exists, the
    ///     rows are made on the first ask, all of them, in order, and kept. Near miss: the rows made by the plan, or a
    ///     title counting the rows made so far (0).
    /// </summary>
    [Fact]
    public void A_collapsed_list_makes_its_rows_only_when_asked()
    {
        var list = DialogueFooterList.Loopback(Topics(2355), Inputs(showEditorIds: false));

        Assert.Equal("Dialogue_FooterList_Title|Dialogue_LoopbackHeader|2,355", list.Title);
        Assert.Equal("Dialogue_LoopbackHeader", list.Label);
        Assert.Equal(DialogueFooterListKind.Loopback, list.Kind);
        Assert.False(list.ChoicesMade);

        var rows = list.Choices();

        Assert.True(list.ChoicesMade);
        Assert.Equal(2355, rows.Count);
        Assert.Equal("Topic 1", rows[0].Name);
        Assert.Equal("Topic 2355", rows[2354].Name);
        Assert.Same(rows, list.Choices());
    }

    /// <summary>
    ///     A loop-back row is named by its topic text, or "editor ID (FormID)" under Show Editor ID, and its accessible
    ///     name carries the words it shows before the name ("Visited", "No INFO"). Near miss: the name without the
    ///     words, or the topic text while editor IDs show.
    /// </summary>
    [Fact]
    public void Loopback_rows_read_as_their_buttons()
    {
        var background = Topic(0xA, "Background", "background", Info(0x100, null, 0, 0));
        var secret = Topic(0xB, "Little secret", "little secret");
        var visited = new HashSet<uint> { 0xA };

        var plain = DialogueFooterList.Loopback([background, secret], Inputs(false, visited)).Choices();
        var ids = DialogueFooterList.Loopback([background, secret], Inputs(true, visited)).Choices();

        Assert.Equal(PlainNames, plain.Select(row => row.Name));
        Assert.Equal(PlainAccessible, plain.Select(row => row.ToString()));
        Assert.True(plain[0].Visited);
        Assert.True(plain[1].NoInfo);
        Assert.Null(plain[0].Source);
        Assert.Equal(EditorIdNames, ids.Select(row => row.Name));
        Assert.Equal("Dialogue_Choice_NoInfo, little secret (0x0000000B)", ids[1].ToString());
    }

    /// <summary>
    ///     An unlocked topic with its source response is named as a reply button names it: the source's prompt with
    ///     the challenge outcome taken off and said first, the speech check's difficulty, "(ends conversation)" when
    ///     every response is Goodbye; one without a source by its topic text. Near miss: the prompt kept whole
    ///     ("[SUCCEEDED] I'll pay."), or the response text the topic falls back to.
    /// </summary>
    [Fact]
    public void Unlocked_rows_read_as_their_buttons()
    {
        var pay = Topic(0xC, null, "MQPay", Info(0x200, null, Goodbye | SpeechChallenge, 4));
        var rumors = Topic(0xD, "Rumors", "rumors", Info(0x300, null, 0, 0));
        var source = Info(0x400, "[SUCCEEDED] I'll pay.", 0, 0);

        var list = DialogueFooterList.Unlocked([(pay, source), (rumors, null)], Inputs(false, []));
        var rows = list.Choices();

        Assert.Equal(DialogueFooterListKind.Unlocked, list.Kind);
        Assert.Equal("Dialogue_UnlockedTopics", list.Label);
        Assert.Equal("I'll pay.", rows[0].Name);
        Assert.Equal("SUCCEEDED", rows[0].Outcome);
        Assert.Equal("Hard", rows[0].SpeechDifficulty);
        Assert.True(rows[0].EndsConversation);
        Assert.Same(source, rows[0].Source);
        Assert.Equal("SUCCEEDED, Dialogue_Flag_Speech|Hard, I'll pay., Dialogue_Choice_EndsConversation",
            rows[0].ToString());
        Assert.Equal("Rumors", rows[1].Name);
        Assert.Equal("Rumors", rows[1].ToString());
        Assert.Null(rows[1].Source);
    }

    private static DialogueFooterListInputs Inputs(bool showEditorIds, HashSet<uint>? visited = null) =>
        new(showEditorIds, visited ?? [], BethesdaGame.Oblivion, Keys);

    private static List<TopicDialogueNode> Topics(int count) =>
    [
        .. Enumerable.Range(1, count).Select(i =>
            Topic((uint)i, string.Create(CultureInfo.InvariantCulture, $"Topic {i}"), null, Info((uint)(0x1000 + i),
                null, 0, 0)))
    ];

    private static TopicDialogueNode Topic(uint formId, string? name, string? editorId,
        params InfoDialogueNode[] infos) =>
        new()
        {
            Topic = new DialogTopicRecord { FormId = formId, EditorId = editorId, FullName = name },
            TopicFormId = formId,
            TopicName = editorId,
            InfoChain = [.. infos]
        };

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
