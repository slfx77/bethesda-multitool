using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Ui;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>Which of the response list footer's two topic lists a <see cref="DialogueFooterList" /> is.</summary>
internal enum DialogueFooterListKind
{
    /// <summary>The topics the step's responses unlock ("Topics this line unlocks").</summary>
    Unlocked,

    /// <summary>The loop-back list, our reading of the topic list ("Topics you can pick next").</summary>
    Loopback
}

/// <summary>
///     What a footer list's rows read when they are made: whether editor IDs show (the tab's Show Editor ID), the
///     topics visited so far (the tab's own set, read when the rows are made, never copied), the loaded game (the
///     flags a response stores) and the display strings.
/// </summary>
internal sealed record DialogueFooterListInputs(
    bool ShowEditorIds,
    IReadOnlySet<uint> Visited,
    BethesdaGame Game,
    IStringCatalog Strings);

/// <summary>
///     One topic of a footer list, with what its button shows in display order: the challenge outcome, the speech
///     check's difficulty, "Visited", "No INFO", the name, "(ends conversation)" (DialogueTreeRenderer.
///     BuildChoiceContent draws these). <see cref="Name" /> is also the prompt the step it opens takes;
///     <see cref="Source" /> is the response that unlocks the topic (null for a loop-back topic, and for a topic only
///     a follow-up response unlocks). Its accessible name (ToString, the name a list row takes from its item) is the
///     words it shows, in the order it shows them (RowAccessibleName).
/// </summary>
internal sealed record DialogueFooterChoice(
    TopicDialogueNode Topic,
    InfoDialogueNode? Source,
    string Name,
    string? Outcome,
    string? SpeechDifficulty,
    bool EndsConversation,
    bool Visited,
    bool NoInfo,
    string AccessibleName)
{
    /// <summary>The words the row shows, in display order (the row's UI Automation name).</summary>
    public override string ToString() => AccessibleName;
}

/// <summary>
///     One topic list of the Dialogue tab's response list footer (DIALOGUE-FOOTER-LAZY, November 20, 2026): the
///     loop-back list or the unlocked topics. A list of at most <see cref="InlineLimit" /> topics is drawn as today,
///     one button per topic; a longer one is drawn as ONE collapsed control whose header says what it holds and how
///     many (<see cref="Title" />), and its rows are made only when it is first opened (<see cref="Choices" />), into a
///     virtualized list of bounded height. A Morrowind greeting's loop-back list held 2,355 buttons in the window (the
///     triage of the hang, TRIAGE-hang.md 1 and 2); no list here makes a row before it is asked for.
/// </summary>
internal sealed class DialogueFooterList
{
    /// <summary>
    ///     The longest list drawn inline: ten topics. Ten rows fill the opened list's bounded height (ten rows of a
    ///     list row's 40 epx minimum), so a list of ten or fewer would not scroll in it and gains nothing from being
    ///     folded, while its ten buttons stay a bounded cost (ten Tab stops, some 40 automation elements).
    /// </summary>
    internal const int InlineLimit = 10;

    private readonly IReadOnlyList<(TopicDialogueNode Topic, InfoDialogueNode? Source)> _topics;
    private readonly DialogueFooterListInputs _inputs;
    private IReadOnlyList<DialogueFooterChoice>? _choices;

    private DialogueFooterList(DialogueFooterListKind kind,
        IReadOnlyList<(TopicDialogueNode Topic, InfoDialogueNode? Source)> topics, DialogueFooterListInputs inputs)
    {
        Kind = kind;
        _topics = topics;
        _inputs = inputs;
        Label = inputs.Strings.GetString(kind == DialogueFooterListKind.Loopback
            ? "Dialogue_LoopbackHeader"
            : "Dialogue_UnlockedTopics");
    }

    /// <summary>Which list this is.</summary>
    internal DialogueFooterListKind Kind { get; }

    /// <summary>The topics the list holds (its rows, whether or not they are made yet).</summary>
    internal int Count => _topics.Count;

    /// <summary>Whether the list is one collapsed control: more than <see cref="InlineLimit" /> topics.</summary>
    internal bool Collapsed => _topics.Count > InlineLimit;

    /// <summary>The list's heading, as today ("Topics you can pick next ...", "Topics this line unlocks").</summary>
    internal string Label { get; }

    /// <summary>
    ///     The collapsed control's header and accessible name: the heading and the count ("Topics you can pick next
    ///     (our reading of the topic list): 2,355 topics").
    /// </summary>
    internal string Title => _inputs.Strings.Format("Dialogue_FooterList_Title", Label,
        _topics.Count.ToString("N0", _inputs.Strings.Culture));

    /// <summary>Whether <see cref="Choices" /> made the rows (a collapsed list makes none until it opens).</summary>
    internal bool ChoicesMade => _choices is not null;

    /// <summary>
    ///     The loop-back list: <paramref name="topics" /> in their order (DialogueViewerHelper.
    ///     CollectLoopbackTopicList's), each named by its topic text, or its editor ID under Show Editor ID.
    /// </summary>
    internal static DialogueFooterList Loopback(IReadOnlyList<TopicDialogueNode> topics,
        DialogueFooterListInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(topics);
        ArgumentNullException.ThrowIfNull(inputs);
        return new DialogueFooterList(DialogueFooterListKind.Loopback,
            [.. topics.Select(topic => (topic, (InfoDialogueNode?)null))], inputs);
    }

    /// <summary>
    ///     The unlocked topics (DialogueFooterFacts.UnlockedTopics, in the source's order): a topic with its source
    ///     response is named as a reply button names it (its prompt, the challenge outcome taken off), one without as
    ///     a topic button.
    /// </summary>
    internal static DialogueFooterList Unlocked(
        IReadOnlyList<(TopicDialogueNode Topic, InfoDialogueNode? Source)> unlocked, DialogueFooterListInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(unlocked);
        ArgumentNullException.ThrowIfNull(inputs);
        return new DialogueFooterList(DialogueFooterListKind.Unlocked, [.. unlocked], inputs);
    }

    /// <summary>The rows, made on the first call (for a collapsed list: when it first opens) and kept.</summary>
    internal IReadOnlyList<DialogueFooterChoice> Choices() =>
        _choices ??= [.. _topics.Select(entry => Choice(entry.Topic, entry.Source))];

    private DialogueFooterChoice Choice(TopicDialogueNode topic, InfoDialogueNode? source)
    {
        var strings = _inputs.Strings;
        string name;
        string? outcome = null;
        string? difficulty = null;
        var ends = false;
        if (source is not null)
        {
            // As a reply button (DialogueConversationBuilder.CreatePlayerChoiceButton) names and marks its topic.
            name = _inputs.ShowEditorIds
                ? DialogueViewerHelper.ResolveEditorIdDisplay(topic)
                : DialogueViewerHelper.ResolvePromptText(source, topic);
            outcome = DialogueMetadataBuilder.DetectChallengeOutcome(ref name);
            difficulty = topic.InfoChain
                .Find(node => StoredInfoFlags.For(node.Info, _inputs.Game).IsSpeechChallenge)?.Info.DifficultyName;
            ends = topic.InfoChain.Count > 0 &&
                   topic.InfoChain.TrueForAll(node => StoredInfoFlags.For(node.Info, _inputs.Game).IsGoodbye);
        }
        else
        {
            name = _inputs.ShowEditorIds
                ? DialogueViewerHelper.ResolveEditorIdDisplay(topic)
                : DialogueViewerHelper.ResolveTopicDisplayText(topic);
        }

        var visited = _inputs.Visited.Contains(topic.TopicFormId);
        var noInfo = topic.InfoChain.Count == 0;
        var accessibleName = RowAccessibleName.Columns(
            outcome,
            difficulty is null ? null : strings.Format("Dialogue_Flag_Speech", difficulty),
            visited ? strings.GetString("Dialogue_Choice_Visited") : null,
            noInfo ? strings.GetString("Dialogue_Choice_NoInfo") : null,
            name,
            ends ? strings.GetString("Dialogue_Choice_EndsConversation") : null);
        return new DialogueFooterChoice(topic, source, name, outcome, difficulty, ends, visited, noInfo,
            accessibleName);
    }
}
