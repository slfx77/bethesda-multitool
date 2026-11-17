using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Tes3;
using BethesdaMultitool.Core.Formats.Tes3;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>What Tes3ResponseWhen needs: the merged Morrowind dialogue with its id index, and the strings.</summary>
internal sealed record Tes3WhenContext(Tes3DialogueContext Dialogue, IStringCatalog Strings);

/// <summary>
///     When a Morrowind response is said, as DATA (QUEST-DIALOGUE-UI P3-1, design 2.6): the INFO's stored filters as
///     labeled pairs (xEdit's labels; no comparison implied) and each SCVR condition as a line, every line without a
///     state (no Morrowind rules are applied). The operator characters, which replies a Choice number reaches and the
///     function names are not read in Morrowind.exe (R1, R2): each such line's tooltip says so; the Choice answers'
///     words are read by Morrowind rule 27 (Tes3ChoiceArgument), as the Choice tooltip says. Conditions of types 7
///     to C (Not ID, Not Faction, Not Class, Not Race, Not Cell, Not Local) stay in script terms (raw parts, drawn
///     last).
/// </summary>
internal static class Tes3ResponseWhen
{
    /// <summary>A journal entry's text is cut to this many characters on its line; the tooltip has it whole.</summary>
    internal const int JournalCut = 60;

    /// <summary>The response's lines; <see cref="ResponseWhen.None" /> for an INFO without Morrowind data.</summary>
    internal static ResponseWhen Describe(DialogueRecord info, Tes3WhenContext context)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(context);
        if (info.Tes3 is not { } detail)
        {
            return ResponseWhen.None;
        }

        var s = context.Strings;
        var culture = s.Culture;
        var ids = context.Dialogue.Ids;
        var dialogue = context.Dialogue.Dialogue;
        var topic = dialogue.FindTopicOfInfo(info.FormId) ??
                    (info.TopicFormId is { } topicFormId ? dialogue.FindTopic(topicFormId) : null);
        var journal = (topic?.Topic?.Tes3DialogType ?? detail.DialogType) == Tes3DialogType.Journal;
        var lines = new List<ConditionLine>();

        if (journal)
        {
            // A journal topic's own row keeps its index in normal view, then the quest flags in xEdit's words.
            lines.Add(Plain(s.Format("Dialogue_Tes3_JournalIndex",
                detail.DispositionOrIndex.ToString(culture))));
            AddFlag(lines, detail.QuestNamed, "Dialogue_Tes3_QuestNamed", s);
            AddFlag(lines, detail.QuestFinished, "Dialogue_Tes3_QuestFinished", s);
            AddFlag(lines, detail.QuestRestarted, "Dialogue_Tes3_QuestRestarted", s);
        }

        AddPair(lines, "Dialogue_Tes3_Race", detail.Race, Tes3ReferenceFields.Races, context);
        AddPair(lines, "Dialogue_Tes3_Class", detail.Class, Tes3ReferenceFields.Classes, context);
        if (!string.IsNullOrEmpty(detail.Faction))
        {
            var faction = Link(ids, detail.Faction, Tes3ReferenceFields.Factions);
            lines.Add(detail.SpeakerRank >= 0
                ? Line(s.GetString("Dialogue_Tes3_FactionRank"), [faction], Text(detail.SpeakerRank, culture))
                : Line(s.GetString("Dialogue_Tes3_Faction"), [faction]));
        }
        else if (detail.SpeakerRank >= 0)
        {
            // A rank stored without a faction (9 INFOs of Morrowind.esm, measured by the review): said as stored.
            lines.Add(Plain(s.Format("Dialogue_Tes3_Rank", detail.SpeakerRank.ToString(culture))));
        }

        if (Tes3RecordLabels.Sex(detail.Sex) is { } sex)
        {
            lines.Add(Plain(s.Format("Dialogue_Tes3_Sex", sex)));
        }

        AddPair(lines, "Dialogue_Tes3_Cell", detail.Cell, Tes3ReferenceFields.Cells, context);
        if (!string.IsNullOrEmpty(detail.PlayerFaction))
        {
            var playerFaction = Link(ids, detail.PlayerFaction, Tes3ReferenceFields.Factions);
            lines.Add(detail.PlayerRank >= 0
                ? Line(s.GetString("Dialogue_Tes3_PlayerFactionRank"), [playerFaction],
                    Text(detail.PlayerRank, culture))
                : Line(s.GetString("Dialogue_Tes3_PlayerFaction"), [playerFaction]));
        }

        if (!journal && detail.DispositionOrIndex != 0)
        {
            lines.Add(Plain(s.Format("Dialogue_Tes3_Disposition", detail.DispositionOrIndex.ToString(culture))));
        }

        foreach (var condition in detail.Conditions)
        {
            lines.Add(ScvrLine(condition, topic, context));
        }

        return new ResponseWhen(lines, null, null, null, null, null);
    }

    /// <summary>The text cut to <see cref="JournalCut" /> characters (the last three are "...").</summary>
    internal static string Cut(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Length <= JournalCut ? text : string.Concat(text.AsSpan(0, JournalCut - 3), "...");
    }

    private static ConditionLine ScvrLine(Tes3InfoCondition condition, TopicDialogueNode? topic,
        Tes3WhenContext context)
    {
        var s = context.Strings;
        var note = s.GetString("Dialogue_Tes3_OperatorNote");
        var comparison = Comparison(condition, s);
        switch (condition.TypeCode)
        {
            case "4" when JournalLine(condition, context) is { } journalLine:
                return journalLine;
            case "5" when comparison is not null:
                return Line(s.GetString("Dialogue_Tes3_Item"),
                    [Link(context.Dialogue.Ids, condition.Variable, Tes3ReferenceFields.Items)], comparison, note);
            case "6" when comparison is not null:
                return Line(s.GetString("Dialogue_Tes3_DeadCount"),
                    [Link(context.Dialogue.Ids, condition.Variable, Tes3ReferenceFields.Actors)], comparison, note);
            case "1" when condition.FunctionCode == "50" && condition.OperatorCode == "0" &&
                          condition.IntValue is { } number:
                return ChoiceLine(number, topic, context, note);
            case "1" when comparison is not null:
                var function = Tes3RecordLabels.FunctionName(condition.FunctionCode) ?? condition.FunctionCode;
                return Line(s.GetString("Dialogue_Tes3_Function"), [new PhrasePart(function)], comparison,
                    note + " " + s.GetString("Dialogue_Tes3_FunctionNote"));
            case "2" when comparison is not null:
                return Line(s.GetString("Dialogue_Tes3_Global"), [new PhrasePart(condition.Variable)], comparison,
                    note);
            case "3" when comparison is not null:
                return Line(s.GetString("Dialogue_Tes3_Local"), [new PhrasePart(condition.Variable)], comparison,
                    note);
            default:
                // Types 7 to C, an unknown type or operator, or a condition without a value: script terms.
                return new ConditionLine([new PhrasePart(Tes3RecordLabels.FormatCondition(condition), Raw: true)],
                    null, note);
        }
    }

    /// <summary>
    ///     "Journal {name} is at {n}" and its kin by the operator character, then the entry's text cut at 60 when the
    ///     merged journal holds an entry with that index (its whole text in the tooltip). The name is the journal's
    ///     QSTN entry's text when it has one, else the journal id, linked to the journal topic.
    /// </summary>
    private static ConditionLine? JournalLine(Tes3InfoCondition condition, Tes3WhenContext context)
    {
        var key = condition.OperatorCode switch
        {
            "0" => "Dialogue_Tes3_JournalAt",
            "1" => "Dialogue_Tes3_JournalNotAt",
            "2" => "Dialogue_Tes3_JournalPast",
            "3" => "Dialogue_Tes3_JournalAtOrLater",
            "4" => "Dialogue_Tes3_JournalBefore",
            "5" => "Dialogue_Tes3_JournalAtOrEarlier",
            _ => null
        };
        if (key is null || condition.IntValue is not { } index)
        {
            return null;
        }

        var s = context.Strings;
        var dialogue = context.Dialogue.Dialogue;
        var journalTopic = dialogue.FindTopic(condition.Variable);
        var named = journalTopic?.InfoChain
            .Find(node => node.Info.Tes3?.QuestNamed == true)?.Info.Tes3?.Response;
        var name = new PhrasePart(string.IsNullOrEmpty(named) ? condition.Variable : named,
            journalTopic?.TopicFormId);
        var parts = ConditionPhrases.Compose(s.GetString(key), [name], [new PhrasePart(index.ToString(s.Culture))]);
        var note = s.GetString("Dialogue_Tes3_OperatorNote");
        if (dialogue.FindJournalEntry(condition.Variable, index)?.Info.Tes3?.Response is not { Length: > 0 } entry)
        {
            return new ConditionLine(parts, null, note);
        }

        // The short form names the journal and its index without the entry (the tooltip keeps the entry).
        return new ConditionLine(
            ConditionPhrases.Compose(s.GetString("Dialogue_Tes3_JournalEntry"), parts, [new PhrasePart(Cut(entry))]),
            null, note + Environment.NewLine + entry)
        {
            ShortParts = parts
        };
    }

    /// <summary>
    ///     <c>Choice 1: "text"</c>: every distinct text the topic's INFOs offer for number n in their result texts
    ///     (each read by Morrowind rule 27), joined by " or ", else "Choice n". The tooltip says which part is read
    ///     in Morrowind.exe and which is ours (R2, the replies a number reaches).
    /// </summary>
    private static ConditionLine ChoiceLine(int number, TopicDialogueNode? topic, Tes3WhenContext context,
        string operatorNote)
    {
        var s = context.Strings;
        var culture = s.Culture;
        var texts = new List<string>();
        foreach (var node in topic?.InfoChain ?? Enumerable.Empty<InfoDialogueNode>())
        {
            if (node.Info.Tes3 is not { } detail)
            {
                continue;
            }

            foreach (var choice in detail.Choices)
            {
                if (choice.Number == number && !texts.Contains(choice.Text, StringComparer.Ordinal))
                {
                    texts.Add(choice.Text);
                }
            }
        }

        var tooltip = operatorNote + " " + s.Format("Dialogue_Tes3_ChoiceNote", number.ToString(culture));
        if (texts.Count == 0)
        {
            return new ConditionLine([new PhrasePart(s.Format("Dialogue_Tes3_ChoiceNumber",
                number.ToString(culture)))], null, tooltip)
            { IsChoice = true };
        }

        var text = s.Format("Dialogue_Tes3_Choice", number.ToString(culture), texts[0]) +
                   string.Concat(texts.Skip(1).Select(other => s.Format("Dialogue_Tes3_ChoiceOr", other)));
        return new ConditionLine([new PhrasePart(text)], null, tooltip) { IsChoice = true };
    }

    /// <summary>"is 24 or more" and its kin by the operator character (the measured table), or null.</summary>
    private static IReadOnlyList<PhrasePart>? Comparison(Tes3InfoCondition condition, IStringCatalog strings)
    {
        var key = condition.OperatorCode switch
        {
            "0" => "Dialogue_Compare_Eq",
            "1" => "Dialogue_Compare_Ne",
            "2" => "Dialogue_Compare_Gt",
            "3" => "Dialogue_Compare_Ge",
            "4" => "Dialogue_Compare_Lt",
            "5" => "Dialogue_Compare_Le",
            _ => null
        };
        string? value = null;
        if (condition.IntValue is { } integer)
        {
            value = integer.ToString(strings.Culture);
        }
        else if (condition.FloatValue is { } real && float.IsFinite(real))
        {
            value = real.ToString("0.######", strings.Culture);
        }

        if (key is null || value is null)
        {
            return null;
        }

        return [new PhrasePart(strings.Format(key, value))];
    }

    private static void AddPair(List<ConditionLine> lines, string key, string? id, string[] types,
        Tes3WhenContext context)
    {
        if (!string.IsNullOrEmpty(id))
        {
            lines.Add(Line(context.Strings.GetString(key), [Link(context.Dialogue.Ids, id, types)]));
        }
    }

    private static void AddFlag(List<ConditionLine> lines, bool? flag, string key, IStringCatalog strings)
    {
        if (flag == true)
        {
            lines.Add(new ConditionLine([new PhrasePart(strings.GetString(key))], null,
                strings.GetString("Dialogue_XEditLabelNote")));
        }
    }

    /// <summary>A stored id as a part: the record's name linked when the id resolves, else the id as stored.</summary>
    private static PhrasePart Link(Tes3IdIndex ids, string id, string[] types)
    {
        if (ids.Resolve(id, types).FormId is not { } formId)
        {
            return new PhrasePart(id);
        }

        var name = ids.NameOf(formId);
        return new PhrasePart(string.IsNullOrEmpty(name) ? id : name, formId);
    }

    private static IReadOnlyList<PhrasePart> Text(int value, CultureInfo culture) =>
        [new PhrasePart(value.ToString(culture))];

    private static ConditionLine Plain(string text) => new([new PhrasePart(text)], null);

    private static ConditionLine Line(string format, IReadOnlyList<PhrasePart> first,
        IReadOnlyList<PhrasePart>? second = null, string? tooltip = null) =>
        new(second is null ? ConditionPhrases.Compose(format, first) : ConditionPhrases.Compose(format, first, second),
            null, tooltip);
}
