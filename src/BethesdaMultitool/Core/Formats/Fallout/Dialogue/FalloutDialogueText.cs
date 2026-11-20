using System.Globalization;
using BethesdaMultitool.Core.Games;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.Formats.Fallout.Dialogue;

/// <summary>
///     The text tree of a conversation and the statistics of an install, as <c>dialogue tree</c> and
///     <c>dialogue stats</c> print them for a Fallout or Fallout 2 install: the script with its list and comment, its
///     carriers, each step ("Start", "Node", "Choice") with its rows by moment, each row's short condition and the
///     procedure it stands in when another than the step's, and each option with its target and its Intelligence
///     gate. With <c>full</c> each row's whole condition chain follows it. Every word comes from the catalog.
/// </summary>
internal static class FalloutDialogueText
{
    /// <summary>The most carriers a script's line names; the rest are counted.</summary>
    public const int ShownCarriers = 12;

    private const string HeaderIndent = "  ";
    private const string RowIndent = "    ";
    private const string Gap = "   ";
    private const string DetailIndent = "          ";

    /// <summary>The text of one script's conversation.</summary>
    /// <param name="conversation">The conversation.</param>
    /// <param name="carriers">The script's carriers (prototypes first), empty when not known.</param>
    /// <param name="full">Whether each row's whole condition chain and the procedures not reached are written.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The lines.</returns>
    public static IReadOnlyList<string> Write(
        FalloutConversation conversation, IReadOnlyList<FalloutCarrier> carriers, bool full, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        ArgumentNullException.ThrowIfNull(carriers);
        ArgumentNullException.ThrowIfNull(strings);
        var lines = new List<string>
        {
            conversation.Listed
                ? strings.Format("Cli_FalloutDialogue_ScriptListed", conversation.Name,
                    string.Join(", ", conversation.ListNumbers.Select(Number)), conversation.Comment,
                    GameName(conversation.Game, strings))
                : strings.Format("Cli_FalloutDialogue_ScriptUnlisted", conversation.Name,
                    GameName(conversation.Game, strings)),
            HeaderIndent + strings.Format("Cli_FalloutDialogue_Counts", Number(conversation.ProcedureCount),
                Number(conversation.ProceduresWithLine.Count),
                Number(conversation.ProceduresWithLine.Count - conversation.NotReached.Count),
                Number(conversation.Steps.Count), Number(conversation.ChoiceSteps.Count))
        };
        if (carriers.Count > 0)
        {
            lines.Add(HeaderIndent + strings.Format("Cli_FalloutDialogue_CarriedBy", Carriers(carriers, strings)));
        }

        if (full && conversation.NotReached.Count > 0)
        {
            lines.Add(HeaderIndent
                      + strings.Format("Cli_FalloutDialogue_NotReached", string.Join(", ", conversation.NotReached)));
        }

        if (!conversation.HasConversation)
        {
            lines.Add(HeaderIndent + strings.GetString("Cli_FalloutDialogue_NoConversation"));
            return lines;
        }

        foreach (var step in conversation.Steps.Concat(conversation.ChoiceSteps))
        {
            lines.AddRange(WriteStep(step, full, strings));
        }

        return lines;
    }

    /// <summary>The text of one step: its heading, its rows and their options.</summary>
    /// <param name="step">The step.</param>
    /// <param name="full">Whether each row's whole condition chain follows it.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The lines.</returns>
    public static IReadOnlyList<string> WriteStep(FalloutStep step, bool full, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(strings);
        var key = step.Kind switch
        {
            FalloutStepKind.Start => "Cli_FalloutDialogue_Start",
            FalloutStepKind.Node => "Cli_FalloutDialogue_Node",
            _ => "Cli_FalloutDialogue_Choice"
        };
        var lines = new List<string> { HeaderIndent + strings.Format(key, step.Name) };
        foreach (var row in step.Rows)
        {
            var via = row.Procedure is { } procedure && procedure != step.Procedure
                ? Gap + strings.Format("Cli_FalloutDialogue_Via", row.ProcedureName)
                : string.Empty;
            lines.Add(RowIndent + row.Label.PadRight(3) + " " + RowText(row, strings) + When(row.Guards, strings)
                      + via);
            if (row.Kind == FalloutStepRowKind.RunTimeCall)
            {
                lines.Add(DetailIndent + (row.Candidates.Count > 0
                    ? strings.Format("Dialogue_Fallout_Candidates", Number(row.Candidates.Count),
                        string.Join(", ", row.CandidateNames))
                    : strings.GetString("Dialogue_Fallout_NoCandidates")));
            }

            if (full && row.Guards.Count > 0)
            {
                lines.Add(DetailIndent + strings.Format("Cli_FalloutDialogue_Conditions",
                    string.Join("; ", row.Guards.Select(guard => guard.Condition.Text))));
            }

            foreach (var option in row.Options)
            {
                var gate = Gate(option, strings);
                lines.Add(DetailIndent + strings.Format("Cli_FalloutDialogue_Option", option.Message.Words,
                    option.TargetName) + (gate.Length > 0 ? Gap + gate : string.Empty)
                          + When(option.Guards, strings));
            }
        }

        if (step.Cut)
        {
            lines.Add(RowIndent
                      + strings.Format("Cli_FalloutDialogue_Cut", Number(FalloutConversationReader.MaximumEvents)));
        }

        if (full && step.NotEntered.Count > 0)
        {
            lines.Add(RowIndent
                      + strings.Format("Cli_FalloutDialogue_NotEntered", string.Join(", ", step.NotEntered)));
        }

        return lines;
    }

    /// <summary>The Intelligence gate of an option in words; empty for gsay_option and for iq 0.</summary>
    /// <param name="option">The option.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The words.</returns>
    public static string Gate(FalloutStepOption option, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(option);
        ArgumentNullException.ThrowIfNull(strings);
        if (!option.IsIntelligenceOption)
        {
            return string.Empty;
        }

        if (option.Intelligence is not { } iq)
        {
            return strings.GetString("Dialogue_Fallout_Gate_ByScript");
        }

        if (iq > 0)
        {
            return strings.Format("Dialogue_Fallout_Gate_Min", Number(iq));
        }

        return iq < 0 ? strings.Format("Dialogue_Fallout_Gate_Max", Number(-iq)) : string.Empty;
    }

    /// <summary>The short condition of a guard chain ("   when Gender is male +1"), empty without guards.</summary>
    /// <param name="guards">The chain, outermost first.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The words.</returns>
    public static string When(IReadOnlyList<FalloutGuardTerm> guards, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(guards);
        ArgumentNullException.ThrowIfNull(strings);
        if (guards.Count == 0)
        {
            return string.Empty;
        }

        var innermost = guards[^1].Condition;
        var more = guards.Count - 1 + innermost.ExtraTerms;
        return Gap + (more > 0
            ? strings.Format("Cli_FalloutDialogue_WhenMore", innermost.Short, Number(more))
            : strings.Format("Cli_FalloutDialogue_When", innermost.Short));
    }

    /// <summary>The statistics of an install, one line per measurement.</summary>
    /// <param name="statistics">The counts.</param>
    /// <param name="game">The install's game.</param>
    /// <param name="root">The install root.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The lines.</returns>
    public static IReadOnlyList<string> WriteStatistics(
        FalloutDialogueStatistics statistics, BethesdaGame game, string root, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(statistics);
        ArgumentNullException.ThrowIfNull(strings);
        var s = statistics;
        return
        [
            strings.Format("Cli_FalloutDialogue_StatsHeader", GameName(game, strings), root, s.Scripts, s.Unread),
            strings.Format("Cli_FalloutDialogue_StatsScripts", s.WithReplyOrOption, s.WithConversation, s.Listed,
                s.Unlisted, s.WithReplyOrOption - s.WithConversation),
            strings.Format("Cli_FalloutDialogue_StatsProcedures", s.ProceduresWithLine, s.NotReached),
            strings.Format("Cli_FalloutDialogue_StatsSteps", s.Steps, s.ChoiceSteps, s.StepsCut),
            strings.Format("Cli_FalloutDialogue_StatsMoments", s.StepsWithLine, s.OneLine, s.Alternatives, s.Sequences,
                s.SequencesOfOwnLines, s.SequencesWithCalledLine),
            strings.Format("Cli_FalloutDialogue_StatsOptions", s.ReachedOptions, s.ToLine, s.ToNoNewLine,
                s.ToRunTimeCall, s.RunTimeScripts, s.ToFloatOnly, s.ToNothing, s.WithoutTarget),
            strings.Format("Cli_FalloutDialogue_StatsFloats", s.Floats, s.FloatsOverSpeaker, s.FloatsOverPlayer,
                s.FloatsOverOther, s.MessageWindowLines, s.FloatsWithoutConversation)
        ];
    }

    /// <summary>The game's name as the text states it.</summary>
    /// <param name="game">Fallout1 or Fallout2.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The name.</returns>
    public static string GameName(BethesdaGame game, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        return strings.GetString(game == BethesdaGame.Fallout2
            ? "Cli_FalloutDialogue_Game2"
            : "Cli_FalloutDialogue_Game1");
    }

    private static string RowText(FalloutStepRow row, IStringCatalog strings)
    {
        return row.Kind switch
        {
            FalloutStepRowKind.Line => row.Message!.Words,
            FalloutStepRowKind.Float => strings.Format("Cli_FalloutDialogue_Float", row.Speaker switch
            {
                FalloutFloatSpeaker.Speaker => strings.GetString("Dialogue_Fallout_FloatsOverSpeaker"),
                FalloutFloatSpeaker.Player => strings.GetString("Dialogue_Fallout_FloatsOverPlayer"),
                _ => strings.Format("Dialogue_Fallout_FloatsOverOther", row.SpeakerObject)
            }, row.Message!.Words),
            FalloutStepRowKind.RunTimeCall => strings.Format("Dialogue_Fallout_RunTime", row.Target),
            FalloutStepRowKind.NoNewLine => strings.GetString("Dialogue_Fallout_NoNewLine"),
            _ => strings.GetString("Dialogue_Fallout_NoReply")
        };
    }

    private static string Carriers(IReadOnlyList<FalloutCarrier> carriers, IStringCatalog strings)
    {
        var shown = carriers.Take(ShownCarriers).Select(carrier => CarrierText(carrier, strings)).ToList();
        if (carriers.Count > ShownCarriers)
        {
            shown.Add(strings.Format("Cli_FalloutDialogue_CarrierMore", Number(carriers.Count - ShownCarriers)));
        }

        return string.Join("; ", shown);
    }

    private static string CarrierText(FalloutCarrier carrier, IStringCatalog strings)
    {
        var name = carrier.Name ?? Hex(carrier.ProtoId);
        if (carrier.Kind == FalloutCarrierKind.Prototype)
        {
            return strings.Format("Cli_FalloutDialogue_CarrierPrototype", name);
        }

        return carrier.Count > 1
            ? strings.Format("Cli_FalloutDialogue_CarrierPlacedMany", name, carrier.Map, Number(carrier.Count))
            : strings.Format("Cli_FalloutDialogue_CarrierPlaced", name, carrier.Map);
    }

    private static string Hex(uint protoId)
    {
        return string.Create(CultureInfo.InvariantCulture, $"0x{protoId:X8}");
    }

    private static string Number(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }
}
