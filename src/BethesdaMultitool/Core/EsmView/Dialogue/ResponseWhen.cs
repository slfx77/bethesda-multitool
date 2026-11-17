using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Script.Conditions;
using BethesdaMultitool.Core.Games;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     A piece of a condition line: text, a record name that links to its FormID, or (Raw) the compact condition
///     text kept for a condition the phrase table does not cover, which the window sets apart in a monospace run.
/// </summary>
internal readonly record struct PhrasePart(string Text, uint? FormId = null, bool Raw = false);

/// <summary>One condition group as a line, with its truth at the state (null when the game has no rules).</summary>
internal sealed record ConditionLine(IReadOnlyList<PhrasePart> Parts, ConditionTruth? Truth)
{
    /// <summary>The line's plain text, links included as their names.</summary>
    public string Text => string.Concat(Parts.Select(part => part.Text));
}

/// <summary>A response's mark at a state: its own conditions hold, do not hold, or only play decides.</summary>
internal enum NewGameMark
{
    Said,
    NotSaid,
    DependsOnPlay
}

/// <summary>
///     What a response card shows: the condition lines, and the mark with its reason, what a mark means and the
///     state's assumption (all null for a game without rules). The first QuestLineCount lines are the response's
///     quest block (its quest's gate line and the quest's own conditions); the rest are the response's own.
/// </summary>
internal sealed record ResponseWhen(
    IReadOnlyList<ConditionLine> Lines,
    NewGameMark? Mark,
    string? MarkText,
    string? Reason,
    string? Meaning,
    string? Assumption,
    int QuestLineCount = 0)
{
    internal static ResponseWhen None { get; } = new([], null, null, null, null, null);

    /// <summary>The quest block: the gate line and the quest's own condition lines, as planned.</summary>
    internal IReadOnlyList<ConditionLine> QuestBlock => Lines.Take(QuestLineCount).ToList();

    /// <summary>The response without its quest block in its lines; the mark and its reason unchanged.</summary>
    internal ResponseWhen WithoutQuestBlock() =>
        this with { Lines = Lines.Skip(QuestLineCount).ToList(), QuestLineCount = 0 };

    /// <summary>The mark's explanation: its reason, what a mark means, and the state's assumption.</summary>
    public string Detail => string.Join(" ", new[] { Reason, Meaning, Assumption }.OfType<string>());
}

/// <summary>Everything DialogueResponseWhen.Describe needs, made once per load order.</summary>
internal sealed record ResponseWhenContext(
    BethesdaGame Game,
    FormIdResolver Resolver,
    ConditionDisplayContext Display,
    IStringCatalog Strings,
    NewGameState? State,
    NewGameConditionRules? Rules);
