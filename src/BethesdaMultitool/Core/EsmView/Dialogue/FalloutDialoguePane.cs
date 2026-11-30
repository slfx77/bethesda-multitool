using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Fallout.Dialogue;
using BethesdaMultitool.Core.Games;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     Every word the Dialogue tab draws for a Fallout or Fallout 2 conversation (F12-DIALOGUE-GUI sections 7 and 8),
///     from the catalog: the browse mode's first word, a script's name, a step's title and picker detail, a row's
///     speaker, its text (a constant text only) or the reader's words in its place, the count line and its note, the
///     end line of a row without a choice, and a choice's words. The reading is static: a text that is no constant is
///     never guessed, it is the reader's words ("One of messages 350 to 352: ...").
/// </summary>
internal static class FalloutDialoguePane
{
    /// <summary>
    ///     The browse mode's first word: "Script" for Fallout and Fallout 2 (a quest node is a script there), "Quest"
    ///     for every other game.
    /// </summary>
    /// <param name="game">The shown records' game.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The word.</returns>
    internal static string BrowseWord(BethesdaGame game, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        return strings.GetString(game is BethesdaGame.Fallout1 or BethesdaGame.Fallout2
            ? "Dialogue_Fallout_Browse_Script"
            : "Dialogue_Fallout_Browse_Quest");
    }

    /// <summary>The picker's name of a script SCRIPTS.LST does not name: "BARRACUS (not in SCRIPTS.LST)".</summary>
    /// <param name="stem">The script's file stem.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The name.</returns>
    internal static string UnlistedName(string stem, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        return strings.Format("Dialogue_Fallout_UnlistedScript", stem);
    }

    /// <summary>
    ///     The text of a reference when it is a constant text (a string literal, or a listed script's constant pair the
    ///     list rule finds); null for every other kind, an unlisted script's pair included.
    /// </summary>
    /// <param name="message">The reference, or null.</param>
    /// <returns>The text, or null.</returns>
    internal static string? Text(FalloutMessageRef? message)
    {
        if (message is not { Kind: FalloutMessageRefKind.Text })
        {
            return null;
        }

        if (message.Texts.Count == 1)
        {
            return message.Texts[0];
        }

        // A string literal is its own text, in quotes; a literal the string table does not hold is not quoted.
        var words = message.Words;
        return message.Texts.Count == 0 && words.Length >= 2 && words[0] == '"' && words[^1] == '"'
            ? words[1..^1]
            : null;
    }

    /// <summary>The constant text of a line or a float; null for other rows and a text that is no constant.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The text, or null.</returns>
    internal static string? RowText(FalloutStepRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.Kind is FalloutStepRowKind.Line or FalloutStepRowKind.Float ? Text(row.Message) : null;
    }

    /// <summary>
    ///     What a row draws besides its text, or in its place: a float's object ("floats over the speaker"), the
    ///     reader's words of a text that is no constant, a run-time call's target, "No new line", "No reply follows.";
    ///     null for a line with a constant text.
    /// </summary>
    /// <param name="row">The row.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The note, or null.</returns>
    internal static string? Note(FalloutStepRow row, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(strings);
        switch (row.Kind)
        {
            case FalloutStepRowKind.Line:
                return RowText(row) is null ? row.Message?.Words ?? "?" : null;
            case FalloutStepRowKind.Float:
                {
                    var over = row.Speaker switch
                    {
                        FalloutFloatSpeaker.Speaker => strings.GetString("Dialogue_Fallout_FloatsOverSpeaker"),
                        FalloutFloatSpeaker.Player => strings.GetString("Dialogue_Fallout_FloatsOverPlayer"),
                        _ => strings.Format("Dialogue_Fallout_FloatsOverOther", row.SpeakerObject)
                    };
                    return RowText(row) is null
                        ? strings.Format("Dialogue_LineName", over, row.Message?.Words ?? "?")
                        : over;
                }

            case FalloutStepRowKind.RunTimeCall:
                return row.Candidates.Count > 0
                    ? strings.Format("Dialogue_Fallout_RunTime", row.Target)
                    : strings.Format("Dialogue_Fallout_RunTimeNoCandidates", row.Target);
            case FalloutStepRowKind.NoNewLine:
                return strings.GetString("Dialogue_Fallout_NoNewLine");
            default:
                return strings.GetString("Dialogue_Fallout_NoReply");
        }
    }

    /// <summary>A step's title in the picker and the header: its first row's text, else that row's note.</summary>
    /// <param name="step">The step.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The title.</returns>
    internal static string StepTitle(FalloutStep step, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(strings);
        if (step.Rows.Count == 0)
        {
            return step.Name;
        }

        var first = step.Rows[0];
        return RowText(first) ?? Note(first, strings) ?? step.Name;
    }

    /// <summary>
    ///     A row's speaker column: "The player" for a float over the player, "Another object" for a float over any
    ///     other object (its expression is in Details), else the script's speaker ("Speaker not named" for a script
    ///     SCRIPTS.LST does not name).
    /// </summary>
    /// <param name="row">The row.</param>
    /// <param name="speakerFormId">The script's speaker id, or null.</param>
    /// <param name="speakerName">The name of a speaker id.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The speaker's words.</returns>
    internal static string Speaker(FalloutStepRow row, uint? speakerFormId, Func<uint?, string> speakerName,
        IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(speakerName);
        ArgumentNullException.ThrowIfNull(strings);
        if (row.Kind == FalloutStepRowKind.Float && row.Speaker == FalloutFloatSpeaker.Player)
        {
            return strings.GetString("Dialogue_Fallout_SpeakerPlayer");
        }

        if (row.Kind == FalloutStepRowKind.Float && row.Speaker == FalloutFloatSpeaker.OtherObject)
        {
            return strings.GetString("Dialogue_Fallout_SpeakerOther");
        }

        return speakerFormId is > 0 ? speakerName(speakerFormId) : strings.GetString("Dialogue_Speaker_Unnamed");
    }

    /// <summary>
    ///     The header's count line over the shown rows that say or do something (lines, floats, run-time calls; "No new
    ///     line" and "No reply follows." count none): "1 line", "4 alternatives of one line", "2 lines, one after the
    ///     other", "5 lines in 3 moments"; empty when there is none.
    /// </summary>
    /// <param name="rows">The shown rows.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The count line, or empty.</returns>
    internal static string CountLine(IReadOnlyList<FalloutStepRow> rows, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(strings);
        var said = rows
            .Where(static row => row.Kind is not (FalloutStepRowKind.NoNewLine or FalloutStepRowKind.NoReply))
            .ToList();
        if (said.Count == 0)
        {
            return "";
        }

        if (said.Count == 1)
        {
            return strings.GetString("Dialogue_Fallout_Count_One");
        }

        var count = said.Count.ToString(strings.Culture);
        var moments = said.Select(static row => row.Moment).Distinct().Count();
        if (moments == 1)
        {
            return strings.Format("Dialogue_Fallout_Count_Alternatives", count);
        }

        return moments == said.Count
            ? strings.Format("Dialogue_Fallout_Count_Sequence", count)
            : strings.Format("Dialogue_Fallout_Count_Moments", count, moments.ToString(strings.Culture));
    }

    /// <summary>The count line's Info note: how the rows were read and what their numbers and conditions say.</summary>
    /// <param name="strings">The catalog.</param>
    /// <returns>The note.</returns>
    internal static string OrderNote(IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        return strings.GetString("Dialogue_Fallout_OrderNote");
    }

    /// <summary>
    ///     The end line of a row that offers no choice: "Line 2 follows." when a row of a later moment that is no
    ///     alternative of it comes after it in the walk, else "No choice is offered after this line."; null for a "No
    ///     reply follows." row, which says it itself. What the game does after a step with no line is not known: the
    ///     line never says the conversation ends.
    /// </summary>
    /// <param name="step">The row's step.</param>
    /// <param name="row">The row.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The end line, or null.</returns>
    internal static string? EndLine(FalloutStep step, FalloutStepRow row, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(strings);
        if (row.Kind == FalloutStepRowKind.NoReply)
        {
            return null;
        }

        int? next = null;
        var after = false;
        foreach (var other in step.Rows)
        {
            if (ReferenceEquals(other, row))
            {
                after = true;
                continue;
            }

            if (after && other.Moment > row.Moment
                      && other.Kind is not (FalloutStepRowKind.NoNewLine or FalloutStepRowKind.NoReply)
                      && !FalloutGuardTerm.AreAlternatives(row.Guards, other.Guards)
                      && (next is null || other.Moment < next))
            {
                next = other.Moment;
            }
        }

        return next is { } moment
            ? strings.Format("Dialogue_Fallout_End_Follows", moment.ToString(strings.Culture))
            : strings.GetString("Dialogue_Fallout_End_NoChoice");
    }

    /// <summary>
    ///     The words a Fallout choice button draws after its text: an option's Intelligence gate and its own short
    ///     condition as the row offering it reads them ("Intelligence 4+, When: local 4 is 0"), "candidate" for a
    ///     run-time candidate; null for a choice with neither and for every topic of another game. Every choice can be
    ///     taken in the tab, whatever its gate or condition says.
    /// </summary>
    /// <param name="linked">The choice's topic.</param>
    /// <param name="source">The row the button is under.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The words, or null.</returns>
    internal static string? ChoiceWords(TopicDialogueNode linked, InfoDialogueNode source, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(linked);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(strings);
        if (linked.Topic?.Fallout is not { } detail)
        {
            return null;
        }

        if (detail.Kind == FalloutTopicKind.Candidate)
        {
            return strings.GetString("Dialogue_Fallout_Candidate");
        }

        if (detail.Option is not { } option)
        {
            return null;
        }

        var own = source.Info.Fallout?.Row.Options.FirstOrDefault(candidate =>
            candidate.Procedure == option.Procedure && candidate.Offset == option.Offset) ?? option;
        var gate = FalloutDialogueText.Gate(own, strings);
        var when = ShortWhen(own.Guards, strings) is { } condition
            ? strings.Format("Dialogue_LineName", strings.GetString("Dialogue_When"), condition)
            : null;
        if (gate.Length == 0)
        {
            return when;
        }

        return when is null ? gate : strings.Format("Dialogue_Fallout_ChoiceWords", gate, when);
    }

    /// <summary>A choice button's name: its text, then its words ("Who are you?, Intelligence 4+").</summary>
    /// <param name="text">The button's text.</param>
    /// <param name="words">The choice's words, or null.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The name.</returns>
    internal static string ChoiceName(string text, string? words, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        return words is null ? text : strings.Format("Dialogue_Fallout_ChoiceName", text, words);
    }

    /// <summary>
    ///     The short form of a guard chain, as the CLI's "when" says it: the innermost guard's short form and how many
    ///     terms it leaves out ("Gender is male +1"); null without a guard.
    /// </summary>
    /// <param name="guards">The chain, outermost first.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The words, or null.</returns>
    internal static string? ShortWhen(IReadOnlyList<FalloutGuardTerm> guards, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(guards);
        ArgumentNullException.ThrowIfNull(strings);
        if (guards.Count == 0)
        {
            return null;
        }

        var innermost = guards[^1].Condition;
        var more = guards.Count - 1 + innermost.ExtraTerms;
        return more > 0
            ? strings.Format("Dialogue_Fallout_ShortMore", innermost.Short, more.ToString(strings.Culture))
            : innermost.Short;
    }

    /// <summary>
    ///     A picker step's detail beside its title: "Start" for a Start step, else its procedure's name ("Killian01").
    /// </summary>
    /// <param name="topic">The topic's Fallout detail.</param>
    /// <returns>The detail, or null for a topic without a step.</returns>
    internal static string? PickerDetail(FalloutTopicDetail topic)
    {
        ArgumentNullException.ThrowIfNull(topic);
        return topic.Kind == FalloutTopicKind.Start
            ? KindWord(FalloutTopicKind.Start, topic.Script.Strings)
            : topic.Step?.Name;
    }

    /// <summary>The word of a topic's kind: "Start", "Node", "Choice", "Option", "Candidate".</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The word.</returns>
    internal static string KindWord(FalloutTopicKind kind, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        return strings.GetString(kind switch
        {
            FalloutTopicKind.Start => "Dialogue_Fallout_Kind_Start",
            FalloutTopicKind.Node => "Dialogue_Fallout_Kind_Node",
            FalloutTopicKind.Choice => "Dialogue_Fallout_Kind_Choice",
            FalloutTopicKind.Option => "Dialogue_Fallout_Kind_Option",
            _ => "Dialogue_Fallout_Kind_Candidate"
        });
    }
}
