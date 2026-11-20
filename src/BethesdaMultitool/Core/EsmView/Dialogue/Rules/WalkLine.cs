namespace BethesdaMultitool.Core.EsmView.Dialogue.Rules;

/// <summary>
///     One numbered line of a walk (DIALOGUE-SYSTEM-RE design A.4): its number from 1, what it states, the walk indices
///     of the entries it names (<see cref="WalkEntry.Index" />), its invariant detail, and the rule that decides it.
///     <see cref="Text" /> is never shown as it is: it is the name of the condition function or of the per-response
///     test the line is about (for example "GetQuestVariable", "SayOnce", "LinkFrom"), or empty; the words a person
///     reads are a later package's.
/// </summary>
internal sealed record WalkLine(int Number, WalkStep Step, IReadOnlyList<int> Entries, string Text,
    DialogueRuleRef Rule);
