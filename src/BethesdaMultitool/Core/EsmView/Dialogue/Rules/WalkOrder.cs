namespace BethesdaMultitool.Core.EsmView.Dialogue.Rules;

/// <summary>
///     A topic's responses in the order the game walks them (<see cref="Entries" />, each entry's Index its place),
///     and the rules that laid the order out, each with its provenance.
/// </summary>
internal sealed record WalkOrder(
    uint TopicFormId,
    IReadOnlyList<WalkEntry> Entries,
    IReadOnlyList<DialogueRuleRef> Rules);
