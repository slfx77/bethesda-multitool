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

/// <summary>
///     One condition group as a line, with its truth at the state (null when the game has no rules) and, for a line
///     whose wording is ours or cut, the tooltip that says so (null for none).
/// </summary>
internal sealed record ConditionLine(IReadOnlyList<PhrasePart> Parts, ConditionTruth? Truth, string? Tooltip = null)
{
    /// <summary>The line's plain text, links included as their names.</summary>
    public string Text => string.Concat(Parts.Select(part => part.Text));

    /// <summary>
    ///     A Morrowind <c>Choice = n</c> line (Tes3ResponseWhen): the header's player line says the same, so the plan
    ///     drops it from the rows when that line is drawn and is the player's (marked by kind, never matched by text).
    /// </summary>
    internal bool IsChoice { get; init; }

    /// <summary>The OR group's member count (1 for a line of one condition).</summary>
    internal int Alternatives { get; init; } = 1;

    /// <summary>
    ///     The words of the short form (ConditionShortForm): an OR group's first stored member, a Morrowind journal
    ///     line without its entry text; null when the short form says <see cref="Parts" />.
    /// </summary>
    internal IReadOnlyList<PhrasePart>? ShortParts { get; init; }

    /// <summary>A line in script terms: a part the phrase table does not cover (the window draws it last).</summary>
    internal bool IsScript => Parts.Any(part => part.Raw);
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

    /// <summary>
    ///     The response without the lines it shares with every shown response (ResponseListLayout.SharedLines: the
    ///     same parts and the same state); the quest block's count follows the lines it keeps.
    /// </summary>
    internal ResponseWhen WithoutLines(IReadOnlyList<ConditionLine> shared)
    {
        ArgumentNullException.ThrowIfNull(shared);
        if (shared.Count == 0)
        {
            return this;
        }

        var kept = new List<ConditionLine>();
        var questKept = 0;
        for (var i = 0; i < Lines.Count; i++)
        {
            if (shared.Any(line => ResponseListLayout.SameLine(line, Lines[i])))
            {
                continue;
            }

            kept.Add(Lines[i]);
            if (i < QuestLineCount)
            {
                questKept++;
            }
        }

        return this with { Lines = kept, QuestLineCount = questKept };
    }

    /// <summary>The mark's explanation: its reason, what a mark means, and the state's assumption.</summary>
    public string Detail => string.Join(" ", new[] { Reason, Meaning, Assumption }.OfType<string>());
}

/// <summary>
///     Everything DialogueResponseWhen.Describe needs, made once per load order; Tes3 is set for a Morrowind load
///     order the Dialogue tab merged (its INFOs then describe their stored filters and conditions), else null.
/// </summary>
internal sealed record ResponseWhenContext(
    BethesdaGame Game,
    FormIdResolver Resolver,
    ConditionDisplayContext Display,
    IStringCatalog Strings,
    NewGameState? State,
    NewGameConditionRules? Rules,
    Tes3WhenContext? Tes3 = null);
