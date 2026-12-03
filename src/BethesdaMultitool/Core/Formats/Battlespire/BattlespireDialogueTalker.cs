using System.Globalization;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.Formats.Battlespire;

/// <summary>
///     One talker's conversation as the Dialogue view shows it (BattlespireDialogueView, BS-TALK-VIEW-2): a quest node,
///     the conversation GAME.EXE reads for it, the prefix and the player's sex that open it, the view ids of its node
///     and speaker, the BTXT records of its two files, and the catalog its words were built in. Every row and topic of
///     the conversation refers to this one object.
/// </summary>
internal sealed class BattlespireDialogueTalker
{
    /// <summary>The conversation, as BattlespireTalkConversation reads it.</summary>
    public required BattlespireTalkConversation Conversation { get; init; }

    /// <summary>The install's talk (its flags and their writers, its placed talkers).</summary>
    public required BattlespireTalkInstall Install { get; init; }

    /// <summary>The table as the game loads it (the GoTo and random-entry pointers point into it).</summary>
    public required BattlespireTalkText Table { get; init; }

    /// <summary>The table's stored rows (ours: the spreadsheet's), or null when it does not read as a talk table.</summary>
    public BattlespireTalkTable? Rows { get; init; }

    /// <summary>The prefix that opens it first in ordinal order, upper-cased ("SK1").</summary>
    public required string Prefix { get; init; }

    /// <summary>The prefix, and the player's sex when the other sex opens another conversation ("SK1, male player").</summary>
    public required string Label { get; init; }

    /// <summary>The quest node's name: the table's title and the label ("Scamp Oathkin (SK1)"), or the label alone.</summary>
    public required string DisplayName { get; init; }

    /// <summary>The view id of the talker's quest node.</summary>
    public required uint QuestFormId { get; init; }

    /// <summary>The view id of the talker as a speaker (named by the table's title).</summary>
    public required uint SpeakerFormId { get; init; }

    /// <summary>The BTXT record of the table in the Records tab (BattlespireRecordSource), or 0 when not known.</summary>
    public uint TableRecordFormId { get; init; }

    /// <summary>The BTXT record of the talkcheck file, or 0 when not known.</summary>
    public uint CheckRecordFormId { get; init; }

    /// <summary>The catalog the conversation's words were built in.</summary>
    public required IStringCatalog Strings { get; init; }

    /// <summary>
    ///     The install's flags whose value is known, all 0 (BattlespireDialoguePane.FixedFlagsOf: SkelServe and every
    ///     flag nothing writes); one map for every talker of the view.
    /// </summary>
    public required IReadOnlyDictionary<uint, bool> FixedFlags { get; init; }

    /// <summary>
    ///     The verbs the install's offered replies run (BattlespireDialoguePane.RunVerbsOf): a call's stale verb is
    ///     said only when it is one of them; one set for every talker of the view.
    /// </summary>
    public required IReadOnlySet<BattlespireTalkVerb> RunVerbs { get; init; }

    /// <summary>
    ///     The talk screen's codes its talkers animate with (BattlespireTalkAnimation.Census, BS-DIALOGUE-SPRITE), the
    ///     one the speaker box plays first; <see cref="BattlespireTalkAnimation.None" /> when no talker gives one.
    /// </summary>
    public BattlespireTalkAnimation Animation { get; init; } = BattlespireTalkAnimation.None;

    /// <summary>
    ///     The replies the table's stored rows hold under <paramref name="step" /> that the game's walk never offers
    ///     (ours: the spreadsheet's reading against the game's): the rows around the step's own row whose Replycode
    ///     has the code's fourth and fifth characters (bytes +3 and +4: A1 for SK1A11), as contiguous stored rows, less
    ///     the lines the walk offered. A cell holding a line break ends the game's walk early (SK2A11 loses SK2A1E to
    ///     SK2A1J; KA1A71 loses KA1A7A and KA1A7B). None for a step that hangs, has no line, or when the table has no
    ///     rows. A row with no Replycode is <see cref="NoCodeReply" />.
    /// </summary>
    /// <param name="step">A step of this conversation.</param>
    /// <returns>The lost Replycodes, in table order.</returns>
    public IReadOnlyList<string> LostReplies(BattlespireTalkStep step)
    {
        ArgumentNullException.ThrowIfNull(step);
        if (Rows is null || step.Line == 0 ||
            step.End is BattlespireTalkStepEnd.Hang or BattlespireTalkStepEnd.Missing)
        {
            return [];
        }

        if (CodeBytes(step) is not { } code)
        {
            return [];
        }

        var (third, fourth) = code;
        var rows = Rows.Rows;
        var at = RowOf(rows, step.Line);
        if (at < 0 || !Carries(rows[at], third, fourth))
        {
            return [];
        }

        var first = at;
        while (first > 0 && Carries(rows[first - 1], third, fourth))
        {
            first--;
        }

        var offered = step.Replies.Select(static reply => reply.Line).ToHashSet();
        var lost = new List<string>();
        for (var i = first; i < rows.Count && Carries(rows[i], third, fourth); i++)
        {
            if (!offered.Contains(rows[i].Line))
            {
                lost.Add(rows[i].Cell(3));
            }
        }

        return lost;
    }

    /// <summary>
    ///     The stored reply row with an empty Replycode that ends the game's walk for <paramref name="step" /> (doc 6.4:
    ///     four retail rows, after SK1A2D, FR1A5A and SA1B4A, and SR5A31's own): the row right after the step's stored
    ///     group, or the step's own row, when its Replycode is empty and it holds a PC REPLY. The game never offers it.
    ///     Null for none, for a step that hangs or has no line, when the table has no rows, and when the walk never
    ///     reaches the row: a row of the group from the step's own row on holds a line break (the walk stops inside
    ///     it: <see cref="LostReplies" />), or a blank line stands between (the walk stops on that).
    /// </summary>
    /// <param name="step">A step of this conversation.</param>
    /// <returns>The row, or null.</returns>
    public BattlespireTalkRow? NoCodeReply(BattlespireTalkStep step)
    {
        ArgumentNullException.ThrowIfNull(step);
        if (Rows is null || step.Line == 0 ||
            step.End is BattlespireTalkStepEnd.Hang or BattlespireTalkStepEnd.Missing ||
            CodeBytes(step) is not { } code)
        {
            return null;
        }

        var (third, fourth) = code;
        var rows = Rows.Rows;
        var at = RowOf(rows, step.Line);
        if (at < 0)
        {
            return null;
        }

        var next = at;
        while (next < rows.Count && Carries(rows[next], third, fourth))
        {
            if (rows[next].LastLine != rows[next].Line)
            {
                return null;
            }

            next++;
        }

        if (next >= rows.Count || (next > at && rows[next].Line != rows[next - 1].LastLine + 1))
        {
            return null;
        }

        return rows[next].Cell(3).Length == 0 && rows[next].Cell(7).Length > 0 ? rows[next] : null;
    }

    /// <summary>The code's bytes +3 and +4 from a step's key (its word, then those two bytes), or null.</summary>
    private static (int Third, int Fourth)? CodeBytes(BattlespireTalkStep step)
    {
        var parts = step.Key.Split('|');
        return parts.Length == 3 &&
               int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var third) &&
               int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var fourth)
            ? (third, fourth)
            : null;
    }

    /// <summary>The index of the stored row holding a line, or -1.</summary>
    private static int RowOf(IReadOnlyList<BattlespireTalkRow> rows, int line)
    {
        for (var i = 0; i < rows.Count; i++)
        {
            if (rows[i].Line <= line && line <= rows[i].LastLine)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    ///     Whether a stored row's Replycode has the code's fourth and fifth characters (bytes +3 and +4: the game's
    ///     group test).
    /// </summary>
    private static bool Carries(BattlespireTalkRow row, int third, int fourth)
    {
        var code = row.Cell(3);
        return code.Length >= 5 && code[3] == third && code[4] == fourth;
    }
}
