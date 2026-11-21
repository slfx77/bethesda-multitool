using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;

namespace BethesdaMultitool.Core.EsmView.Dialogue.Rules;

/// <summary>
///     One numbered line of a walk (DIALOGUE-SYSTEM-RE design A.4): its number from 1, what it states, the walk indices
///     of the entries it names (<see cref="WalkEntry.Index" />), its invariant detail, and the rule that decides it.
///     <see cref="Text" /> is never shown as it is: it is the name of the condition function or of the per-response
///     test the line is about (for example "GetQuestVariable", "SayOnce", "LinkFrom"), or empty; the words a person
///     reads come from the rule set's TestWords (NV-ANSWER).
/// </summary>
internal sealed record WalkLine(int Number, WalkStep Step, IReadOnlyList<int> Entries, string Text,
    DialogueRuleRef Rule)
{
    /// <summary>
    ///     The stored condition group the line names (its first false group, or its first undecided one), or null when
    ///     the line names no stored condition (a per-response test, the context filter, the gate's running bit).
    /// </summary>
    public IReadOnlyList<DialogueCondition>? Group { get; init; }

    /// <summary>
    ///     The line's open test when it is a stored condition with a fact (WalkTest.For): the test the case split may
    ///     suppose. Null on a decided line, a line that names no stored condition, and a test with no fact.
    /// </summary>
    public WalkTest? Test { get; init; }
}
