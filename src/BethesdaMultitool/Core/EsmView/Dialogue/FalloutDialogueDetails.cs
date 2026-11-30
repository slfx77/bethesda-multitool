using BethesdaMultitool.Core.Formats.Fallout.Dialogue;
using Slfx77.Multitool.Core.Localization;
using DetailRow = BethesdaMultitool.Core.EsmView.Dialogue.DialogueRecordDetailBuilder.DetailRow;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     The folded Details rows of a Fallout or Fallout 2 row, step and choice (F12-DIALOGUE-GUI section 8), in the
///     catalog their script's words were built in. Every Script row links to the script's record in the Records tab
///     (<see cref="FalloutDialogueScript.RecordFormId" />, F12-SCRIPT-RECORDS). A row: its script (list numbers and
///     comment), its procedure (and the step's, when called from another), its call and offset, its list, numbers and
///     message file, the reader's words of a text that is no constant, who a float is over, its reaction, a run-time
///     call's target and candidates. A step: its script, its kind and procedure, its carriers (twelve, then "and N
///     more"), the calls its walk did not enter, the walk's bound when cut, and the script's procedures with a line
///     that nothing reaches, counted and named: they are not shown as steps. A choice: an option's text, call, target,
///     Intelligence gate, reaction and own conditions as the row offering it reads them; a candidate's procedure and
///     the call that chooses it. What the reading cannot know is said where it matters: what a second line on one path
///     does, and what follows a step with no line.
/// </summary>
internal static class FalloutDialogueDetails
{
    /// <summary>The carriers a step's row names; the rest are counted.</summary>
    internal const int ShownCarriers = 12;

    /// <summary>The rows of one row ("This response").</summary>
    /// <param name="line">The row.</param>
    /// <returns>The rows.</returns>
    internal static List<DetailRow> Row(FalloutLineDetail line)
    {
        ArgumentNullException.ThrowIfNull(line);
        var script = line.Script;
        var s = script.Strings;
        var row = line.Row;
        var rows = new List<DetailRow> { ScriptRow(script) };
        var procedure = row.ProcedureName ?? line.Step.Name;
        rows.Add(new DetailRow(s.GetString("Dialogue_Fallout_Detail_Procedure"),
            row.Procedure is { } called && called != line.Step.Procedure
                ? s.Format("Dialogue_Fallout_Detail_CalledFrom", procedure, line.Step.Name)
                : procedure));
        if (row.Call is { } call && row.Offset is { } offset)
        {
            rows.Add(new DetailRow(s.GetString("Dialogue_Fallout_Detail_Call"),
                s.Format("Dialogue_Fallout_Detail_CallAt", call, offset)));
        }

        if (row.Message is { } message)
        {
            AddMessage(rows, script, message);
        }

        if (row.Kind == FalloutStepRowKind.Float)
        {
            rows.Add(new DetailRow(s.GetString("Dialogue_Fallout_Detail_FloatsOver"), row.Speaker switch
            {
                FalloutFloatSpeaker.Speaker => s.GetString("Dialogue_Fallout_FloatsOverSpeaker"),
                FalloutFloatSpeaker.Player => s.GetString("Dialogue_Fallout_FloatsOverPlayer"),
                _ => s.Format("Dialogue_Fallout_FloatsOverOther", row.SpeakerObject)
            }));
        }

        if (row.Reaction is { } reaction)
        {
            rows.Add(new DetailRow(s.GetString("Dialogue_Fallout_Detail_Reaction"), reaction));
        }

        if (row.Kind == FalloutStepRowKind.RunTimeCall)
        {
            rows.Add(new DetailRow(s.GetString("Dialogue_Fallout_Detail_RunTime"), row.Target));
            rows.Add(new DetailRow(s.GetString("Dialogue_Fallout_Detail_Candidates"), row.Candidates.Count > 0
                ? s.Format("Dialogue_Fallout_Candidates", row.Candidates.Count.ToString(s.Culture),
                    string.Join(", ", row.CandidateNames))
                : s.GetString("Dialogue_Fallout_NoCandidates")));
        }

        if (row.Kind == FalloutStepRowKind.NoReply)
        {
            rows.Add(new DetailRow(s.GetString("Dialogue_Fallout_Detail_NotKnown"),
                s.GetString("Dialogue_Fallout_NotKnown_NoLine")));
        }

        return rows;
    }

    /// <summary>
    ///     The rows of a topic shown as a step ("This step"): a step's own rows; an option's or a candidate's rows,
    ///     then those of the step choosing it opens.
    /// </summary>
    /// <param name="topic">The topic's Fallout detail.</param>
    /// <returns>The rows.</returns>
    internal static List<DetailRow> Step(FalloutTopicDetail topic)
    {
        ArgumentNullException.ThrowIfNull(topic);
        if (topic.Kind is FalloutTopicKind.Option or FalloutTopicKind.Candidate)
        {
            var rows = Choice(topic, null);
            if (topic.Step is { } target)
            {
                rows.AddRange(StepRows(topic.Script, target));
            }

            return rows;
        }

        return topic.Step is { } step ? StepRows(topic.Script, step) : [ScriptRow(topic.Script)];
    }

    /// <summary>
    ///     The rows of a choice under a row ("Reply: ..."): an option as <paramref name="source" />, the row offering
    ///     it, reads it (its own conditions are the ones beyond that row's); a candidate's procedure and its call.
    /// </summary>
    /// <param name="topic">The choice's Fallout detail.</param>
    /// <param name="source">The row offering it, or null for the option as its first row reads it.</param>
    /// <returns>The rows.</returns>
    internal static List<DetailRow> Choice(FalloutTopicDetail topic, FalloutLineDetail? source)
    {
        ArgumentNullException.ThrowIfNull(topic);
        var script = topic.Script;
        var s = script.Strings;
        if (topic.Kind == FalloutTopicKind.Candidate)
        {
            return
            [
                new DetailRow(FalloutDialoguePane.KindWord(FalloutTopicKind.Candidate, s), topic.CandidateName),
                new DetailRow(s.GetString("Dialogue_Fallout_Detail_ChosenBy"), topic.RunTimeCall?.Target)
            ];
        }

        if (topic.Option is not { } first)
        {
            return topic.Step is { } step ? StepRows(script, step) : [ScriptRow(script)];
        }

        var option = source?.Row.Options.FirstOrDefault(candidate =>
            candidate.Procedure == first.Procedure && candidate.Offset == first.Offset) ?? first;
        var gate = FalloutDialogueText.Gate(option, s);
        var call = option.IsIntelligenceOption ? "giq_option" : "gsay_option";
        var holder = script.Conversation.StepOf(option.Procedure)?.Name ?? "?";
        var rows = new List<DetailRow>
        {
            new(FalloutDialoguePane.KindWord(FalloutTopicKind.Option, s), option.Message.Words),
            new(s.GetString("Dialogue_Fallout_Detail_Call"),
                s.Format("Dialogue_LineName", holder, s.Format("Dialogue_Fallout_Detail_CallAt", call, option.Offset))),
            new(s.GetString("Dialogue_Fallout_Detail_Opens"), option.TargetName),
            new(s.GetString("Dialogue_Fallout_Detail_Intelligence"),
                gate.Length > 0 ? gate : s.GetString("Dialogue_Fallout_Detail_NoGate")),
            new(s.GetString("Dialogue_Fallout_Detail_Reaction"), option.Reaction)
        };
        if (option.Guards.Count > 0)
        {
            rows.Add(new DetailRow(s.GetString("Dialogue_Fallout_Detail_Conditions"),
                string.Join("; ", option.Guards.Select(guard => guard.Condition.Text))));
        }

        if (option.Message.List is { } list && script.Conversation.Listed && script.MessageFileOf(list) is { } file)
        {
            rows.Add(new DetailRow(s.GetString("Dialogue_Fallout_Detail_MessageFile"), file));
        }

        return rows;
    }

    /// <summary>The rows of one step: its script, kind and procedure, carriers, walk, what nothing reaches.</summary>
    private static List<DetailRow> StepRows(FalloutDialogueScript script, FalloutStep step)
    {
        var s = script.Strings;
        var kind = step.Kind switch
        {
            FalloutStepKind.Start => FalloutTopicKind.Start,
            FalloutStepKind.Node => FalloutTopicKind.Node,
            _ => FalloutTopicKind.Choice
        };
        var rows = new List<DetailRow>
        {
            ScriptRow(script),
            new(FalloutDialoguePane.KindWord(kind, s), step.Name)
        };
        if (script.Carriers.Count > 0)
        {
            rows.Add(new DetailRow(s.GetString("Dialogue_Fallout_Detail_CarriedBy"), Carriers(script.Carriers, s)));
        }

        if (step.NotEntered.Count > 0)
        {
            rows.Add(new DetailRow(s.GetString("Dialogue_Fallout_Detail_NotEntered"),
                string.Join(", ", step.NotEntered)));
        }

        if (step.Cut)
        {
            rows.Add(new DetailRow(s.GetString("Dialogue_Fallout_Detail_Walk"), s.Format("Dialogue_Fallout_Detail_Cut",
                FalloutConversationReader.MaximumEvents.ToString(s.Culture))));
        }

        if (FalloutConversationReader.CountMoments([.. step.Lines]) > 1)
        {
            rows.Add(new DetailRow(s.GetString("Dialogue_Fallout_Detail_NotKnown"),
                s.GetString("Dialogue_Fallout_NotKnown_SecondLine")));
        }

        var notReached = script.Conversation.NotReached;
        if (notReached.Count > 0)
        {
            rows.Add(new DetailRow(s.GetString("Dialogue_Fallout_Detail_NotReached"),
                s.Format("Dialogue_Fallout_Detail_NotReachedValue", notReached.Count.ToString(s.Culture),
                    string.Join(", ", notReached))));
        }

        return rows;
    }

    /// <summary>The script's row: its name, list numbers and comment, or that SCRIPTS.LST does not name it.</summary>
    private static DetailRow ScriptRow(FalloutDialogueScript script)
    {
        var s = script.Strings;
        var conversation = script.Conversation;
        string value;
        if (!conversation.Listed)
        {
            value = s.Format("Dialogue_Fallout_Detail_ScriptUnlisted", conversation.Stem);
        }
        else
        {
            value = s.Format("Dialogue_Fallout_Detail_ScriptLists", conversation.Name,
                string.Join(", ", conversation.ListNumbers.Select(number => number.ToString(s.Culture))));
            if (conversation.Comment.Length > 0)
            {
                value = s.Format("Dialogue_LineName", value, conversation.Comment);
            }
        }

        // The script's record in the Records tab (F12-SCRIPT-RECORDS): the row's value is the link to it.
        return new DetailRow(s.GetString("Dialogue_Fallout_Detail_Script"), value,
            script.RecordFormId != 0 ? script.RecordFormId : null);
    }

    /// <summary>A text's rows: its list and numbers, its message file (listed scripts), the reader's words.</summary>
    private static void AddMessage(List<DetailRow> rows, FalloutDialogueScript script, FalloutMessageRef message)
    {
        var s = script.Strings;
        if (message.List is { } list)
        {
            var numbers = string.Join(", ", message.Numbers.Select(number => number.ToString(s.Culture)));
            rows.Add(new DetailRow(s.GetString("Dialogue_Fallout_Detail_Message"), message.Numbers.Count == 0
                ? s.Format("Dialogue_Fallout_Detail_List", list.ToString(s.Culture))
                : s.Format("Dialogue_Fallout_ListAndNumber", list.ToString(s.Culture), numbers)));
            if (script.Conversation.Listed && script.MessageFileOf(list) is { } file)
            {
                rows.Add(new DetailRow(s.GetString("Dialogue_Fallout_Detail_MessageFile"), file));
            }
        }

        if (FalloutDialoguePane.Text(message) is null)
        {
            rows.Add(new DetailRow(s.GetString("Dialogue_Fallout_Detail_Text"), message.Words));
        }
    }

    /// <summary>The carriers in words: the first twelve, then how many more.</summary>
    private static string Carriers(IReadOnlyList<FalloutCarrier> carriers, IStringCatalog strings)
    {
        var shown = carriers.Take(ShownCarriers).Select(carrier => CarrierText(carrier, strings)).ToList();
        if (carriers.Count > ShownCarriers)
        {
            shown.Add(strings.Format("Dialogue_Fallout_Carrier_More",
                (carriers.Count - ShownCarriers).ToString(strings.Culture)));
        }

        return string.Join("; ", shown);
    }

    private static string CarrierText(FalloutCarrier carrier, IStringCatalog strings)
    {
        var name = carrier.Name ?? string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"0x{carrier.ProtoId:X8}");
        if (carrier.Kind == FalloutCarrierKind.Prototype)
        {
            return strings.Format("Dialogue_Fallout_Carrier_Prototype", name);
        }

        return carrier.Count > 1
            ? strings.Format("Dialogue_Fallout_Carrier_PlacedMany", name, carrier.Map,
                carrier.Count.ToString(strings.Culture))
            : strings.Format("Dialogue_Fallout_Carrier_Placed", name, carrier.Map);
    }
}
