using BethesdaMultitool.Core.Formats.Tactics;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     Every word the Dialogue tab draws up front for Fallout Tactics' mission speech (TAC-SPEECH), from the catalog: a
///     node's mode, a row's note in place of a line the game never shows, the window a fixed text is shown in, the end
///     line (the event a row posts when chosen, and how many triggers answer it), the count line (the game's random
///     pick) and its note (how BOS.exe plays the node). Minimal up front: voice, keys, slots and how a node is reached
///     are in the Details (TacticsDialogueDetails). The game offers no choice, so nothing here is a reply or a
///     condition.
/// </summary>
internal static class TacticsDialoguePane
{
    /// <summary>A node's mode: "Windowed", "Floating", or "mode 7" for a byte no play path is read for.</summary>
    /// <param name="node">The node.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The word.</returns>
    internal static string ModeWord(TacticsSpeechNode node, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(strings);
        return node.Mode switch
        {
            TacticsSpeechMode.Windowed => strings.GetString("Dialogue_Tactics_Mode_Windowed"),
            TacticsSpeechMode.Floating => strings.GetString("Dialogue_Tactics_Mode_Floating"),
            _ => strings.Format("Dialogue_Tactics_Mode_Other", node.ModeByte.ToString(strings.Culture))
        };
    }

    /// <summary>The speaker words of a row with no speaker: the window a fixed text is shown in.</summary>
    /// <param name="kind">The row's kind.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The words.</returns>
    internal static string WindowWords(TacticsLineKind kind, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        return strings.GetString(kind switch
        {
            TacticsLineKind.Briefing => "Dialogue_Tactics_Window_Briefing",
            TacticsLineKind.WorldText => "Dialogue_Tactics_Window_WorldText",
            TacticsLineKind.Debrief => "Dialogue_Tactics_Window_Debrief",
            _ => "Dialogue_Speaker_Unnamed"
        });
    }

    /// <summary>
    ///     What a row draws in place of a line: a key the speech files give no line or an empty one (never chosen), a
    ///     node with no row, a fixed text whose key has no line or an empty one; null for a row that shows its line. A
    ///     key a file defines (its "Line from" row names the file) is said to hold an empty line, not none.
    /// </summary>
    /// <param name="line">The row.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The note, or null.</returns>
    internal static string? Note(TacticsLineDetail line, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(strings);
        return line.Kind switch
        {
            TacticsLineKind.Row when line.Row is { IsChosen: false } row => strings.Format(row.Source is null
                ? "Dialogue_Tactics_Note_NoLine"
                : "Dialogue_Tactics_Note_EmptyLine", row.Key),
            TacticsLineKind.Empty => strings.GetString("Dialogue_Tactics_Note_Empty"),
            TacticsLineKind.Briefing or TacticsLineKind.WorldText or TacticsLineKind.Debrief
                when line.Text is { Text: null or { Length: 0 } } text => strings.Format(text.Source is null
                    ? "Dialogue_Tactics_Note_NoText"
                    : "Dialogue_Tactics_Note_EmptyText", text.Key),
            _ => null
        };
    }

    /// <summary>
    ///     The end line of a row the game may choose: the event it posts then (slot j's, TacticsSpeechNode.PostedEvent)
    ///     and how many of the mission's triggers answer it with a Speech Occured condition: "When chosen, it posts the
    ///     event Boss_A00_W, which trigger 1 "Boss answers" answers."; null for every other row (its note says it).
    /// </summary>
    /// <param name="line">The row.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The end line, or null.</returns>
    internal static string? EndLine(TacticsLineDetail line, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(strings);
        if (line.Kind != TacticsLineKind.Row || line.Play is not { } play || line.Row is not { IsChosen: true } row)
        {
            return null;
        }

        var posted = play.PostedEvent(row);
        if (posted.Length == 0)
        {
            return strings.GetString("Dialogue_Tactics_End_NoEvent");
        }

        var answers = line.Mission.Speech.AnswersTo(posted).ToList();
        return answers.Count switch
        {
            0 => strings.Format("Dialogue_Tactics_End_Event", posted),
            1 => strings.Format("Dialogue_Tactics_End_EventOne", posted, TriggerName(answers[0], strings)),
            _ => strings.Format("Dialogue_Tactics_End_EventMany", posted, answers.Count.ToString(strings.Culture))
        };
    }

    /// <summary>
    ///     The header's count line: for a node, how many rows the game picks among ("3 lines, one chosen at random", "1
    ///     line", or that it plays nothing); for a fixed list, what it is.
    /// </summary>
    /// <param name="line">The first shown row.</param>
    /// <param name="count">How many rows are shown.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The count line.</returns>
    internal static string CountLine(TacticsLineDetail line, int count, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(strings);
        var number = count.ToString(strings.Culture);
        switch (line.Kind)
        {
            case TacticsLineKind.Row or TacticsLineKind.Empty when line.Play is { } play:
                return play.Candidates switch
                {
                    0 => strings.GetString("Dialogue_Tactics_Count_None"),
                    1 => strings.GetString("Dialogue_Tactics_Count_One"),
                    _ => strings.Format("Dialogue_Tactics_Count_Random", play.Candidates.ToString(strings.Culture))
                };
            case TacticsLineKind.Briefing:
                return strings.GetString("Dialogue_Tactics_Count_Briefing");
            case TacticsLineKind.WorldText:
                return count == 1
                    ? strings.GetString("Dialogue_Tactics_Count_WorldTextOne")
                    : strings.Format("Dialogue_Tactics_Count_WorldTexts", number);
            case TacticsLineKind.Debrief:
                return count == 1
                    ? strings.GetString("Dialogue_Tactics_Count_DebriefOne")
                    : strings.Format("Dialogue_Tactics_Count_Debriefs", number);
            default:
                return string.Empty;
        }
    }

    /// <summary>
    ///     The count line's Info note: how BOS.exe plays the node (Windowed, Floating) or shows the fixed list.
    /// </summary>
    /// <param name="line">The first shown row.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The note, or null.</returns>
    internal static string? OrderNote(TacticsLineDetail line, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(strings);
        return line.Kind switch
        {
            TacticsLineKind.Row or TacticsLineKind.Empty when line.Play is { } play => strings.GetString(
                play.Node.Mode switch
                {
                    TacticsSpeechMode.Windowed => "Dialogue_Tactics_Order_Windowed",
                    TacticsSpeechMode.Floating => "Dialogue_Tactics_Order_Floating",
                    _ => "Dialogue_Tactics_Order_Mode"
                }),
            TacticsLineKind.Briefing => strings.GetString("Dialogue_Tactics_Order_Briefing"),
            TacticsLineKind.WorldText => strings.GetString("Dialogue_Tactics_Order_WorldTexts"),
            TacticsLineKind.Debrief => strings.GetString("Dialogue_Tactics_Order_Debrief"),
            _ => null
        };
    }

    /// <summary>A trigger by its place and name: trigger 3 "Boss answers".</summary>
    /// <param name="trigger">The trigger.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The words.</returns>
    internal static string TriggerName(TacticsSpeechTrigger trigger, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(trigger);
        ArgumentNullException.ThrowIfNull(strings);
        return strings.Format("Dialogue_Tactics_Trigger", trigger.Order.ToString(strings.Culture), trigger.Name);
    }
}
