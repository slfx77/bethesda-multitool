using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Script.Conditions;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     A dialogue condition in plain words (ours): a phrase table keyed by the function's NAME in the game's own
///     condition table, the record names as links. "Speaker" is Run On Subject and "Listener" Run On Target (ours:
///     the one spoken to, the player or another actor). A function the table does not name, a record parameter the
///     game's table does not class as a FormID, or a Run On other than Subject or Target keeps today's compact text
///     (DialogueConditionDisplayFormatter), as a Raw part.
/// </summary>
internal static class ConditionPhrases
{
    /// <summary>
    ///     The functions whose phrase names who the condition runs on (<see cref="Phrase" />'s cases that call
    ///     <see cref="Who" />), by name in the game's own condition table.
    /// </summary>
    private static readonly HashSet<string> RoleFunctions = new(StringComparer.Ordinal)
    {
        "GetIsID", "GetIsRace", "GetIsClass", "GetInFaction", "GetFactionRank", "GetIsSex", "GetIsVoiceType",
        "GetIsCreature", "GetItemCount"
    };

    /// <summary>The members' phrases joined left to right by Dialogue_When_Or.</summary>
    internal static IReadOnlyList<PhrasePart> Group(IReadOnlyList<DialogueCondition> members,
        ResponseWhenContext context)
    {
        ArgumentNullException.ThrowIfNull(members);
        ArgumentNullException.ThrowIfNull(context);
        if (members.Count == 0)
        {
            return [];
        }

        var or = context.Strings.GetString("Dialogue_When_Or");
        var parts = Member(members[0], context);
        for (var i = 1; i < members.Count; i++)
        {
            parts = Compose(or, parts, Member(members[i], context));
        }

        return parts;
    }

    /// <summary>
    ///     An objective target's group (a QUST QSTA's own CTDA, QUEST-CONDITIONS-GUI): as <see cref="Group" />, except
    ///     that a member whose phrase would name the Speaker or the Listener (<see cref="RoleFunctions" /> run on the
    ///     Subject or the Target) keeps its compact text, marked raw. Those are dialogue words; nothing read from a
    ///     program says what the Subject or the Target is on a target's condition. Measured: FalloutNV.esm 2 such
    ///     conditions (VMS21's GetIsID on the Subject, VMQHouse's GetItemCount on the Target), Fallout3.esm 6 (MS12's
    ///     GetInFaction on the Subject).
    /// </summary>
    internal static IReadOnlyList<PhrasePart> TargetGroup(IReadOnlyList<DialogueCondition> members,
        ResponseWhenContext context)
    {
        ArgumentNullException.ThrowIfNull(members);
        ArgumentNullException.ThrowIfNull(context);
        if (members.Count == 0)
        {
            return [];
        }

        var or = context.Strings.GetString("Dialogue_When_Or");
        var parts = TargetMember(members[0], context);
        for (var i = 1; i < members.Count; i++)
        {
            parts = Compose(or, parts, TargetMember(members[i], context));
        }

        return parts;
    }

    /// <summary>
    ///     One condition's phrase from the table; any other condition: one text part, the compact text of
    ///     DialogueConditionDisplayFormatter.FormatCondition without the "OR" qualifier (the line says "or" itself).
    /// </summary>
    internal static IReadOnlyList<PhrasePart> Member(DialogueCondition condition, ResponseWhenContext context)
    {
        ArgumentNullException.ThrowIfNull(condition);
        ArgumentNullException.ThrowIfNull(context);
        return Phrase(condition, context) ?? [new PhrasePart(CompactText(condition, context), Raw: true)];
    }

    /// <summary>The quest gate's line: "{quest} is running", the quest a link.</summary>
    internal static IReadOnlyList<PhrasePart> QuestRunning(uint quest, ResponseWhenContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        IReadOnlyList<PhrasePart> link = [RecordLink(quest, context)];
        return Compose(context.Strings.GetString("Dialogue_When_Running"), link);
    }

    /// <summary>
    ///     True for one member: GetIsID (by the game's table), on the Subject, positive, naming the speaker.
    /// </summary>
    internal static bool IsOwnSpeaker(IReadOnlyList<DialogueCondition> members, uint? speaker, BethesdaGame game)
    {
        ArgumentNullException.ThrowIfNull(members);
        return members.Count == 1 && speaker is { } id &&
               ConditionFunctionTable.For(game).GetName(members[0].FunctionIndex) == "GetIsID" &&
               ConditionRunOn.Of(members[0], game) == ConditionRunOn.Subject &&
               Polarity(members[0]) == true &&
               members[0].Parameter1 == id;
    }

    /// <summary>
    ///     A yes-or-no function's reading: true for == 1, &gt;= 1, &gt; 0, != 0; false for == 0, &lt; 1, &lt;= 0,
    ///     != 1; null otherwise and for a comparison with a global.
    /// </summary>
    internal static bool? Polarity(DialogueCondition condition)
    {
        ArgumentNullException.ThrowIfNull(condition);
        if (condition.UsesGlobalComparison)
        {
            return null;
        }

        return (condition.ComparisonOperator, condition.ComparisonValue) switch
        {
            ("==", 1f) or (">=", 1f) or (">", 0f) or ("!=", 0f) => true,
            ("==", 0f) or ("<", 1f) or ("<=", 0f) or ("!=", 1f) => false,
            _ => null
        };
    }

    /// <summary>
    ///     Splits a format string on {0}, {1}, ... and puts each argument's parts in place, in the order the format
    ///     names them; adjacent text parts are joined into one, so a link stays a link inside a localized sentence.
    /// </summary>
    internal static IReadOnlyList<PhrasePart> Compose(string format, params IReadOnlyList<PhrasePart>[] arguments)
    {
        ArgumentNullException.ThrowIfNull(format);
        ArgumentNullException.ThrowIfNull(arguments);
        var parts = new List<PhrasePart>();
        var text = 0;
        var i = 0;
        while (i < format.Length)
        {
            var close = format[i] == '{' ? format.IndexOf('}', i + 1) : -1;
            if (close > i + 1 &&
                int.TryParse(format.AsSpan(i + 1, close - i - 1), NumberStyles.None, CultureInfo.InvariantCulture,
                    out var index) &&
                index < arguments.Length)
            {
                Append(parts, new PhrasePart(format[text..i]));
                foreach (var part in arguments[index])
                {
                    Append(parts, part);
                }

                i = close + 1;
                text = i;
                continue;
            }

            i++;
        }

        Append(parts, new PhrasePart(format[text..]));
        return parts;
    }

    /// <summary>
    ///     A target's member: its compact text, marked raw, when its phrase would name a role; else its phrase.
    /// </summary>
    private static IReadOnlyList<PhrasePart> TargetMember(DialogueCondition condition, ResponseWhenContext context) =>
        RoleFunctions.Contains(ConditionFunctionTable.For(context.Game).GetName(condition.FunctionIndex)) &&
        Who(condition, context) is not null
            ? [new PhrasePart(CompactText(condition, context), Raw: true)]
            : Member(condition, context);

    private static IReadOnlyList<PhrasePart>? Phrase(DialogueCondition condition, ResponseWhenContext context)
    {
        var game = context.Game;
        var s = context.Strings;
        var culture = s.Culture;
        var polarity = Polarity(condition);
        switch (ConditionFunctionTable.For(game).GetName(condition.FunctionIndex))
        {
            case "GetStage":
                return Link(condition, context) is { } stageQuest && Comparison(condition, context) is { } stage
                    ? Compose(s.GetString("Dialogue_When_Stage"), stageQuest, stage)
                    : null;
            case "GetStageDone":
                return YesNo(polarity, "Dialogue_When_StageDone", "Dialogue_When_StageNotDone", context,
                    Link(condition, context), Text(condition.Parameter2.ToString(culture)));
            case "GetQuestRunning":
                return YesNo(polarity, "Dialogue_When_Running", "Dialogue_When_NotRunning", context,
                    Link(condition, context));
            case "GetQuestCompleted":
                return YesNo(polarity, "Dialogue_When_Completed", "Dialogue_When_NotCompleted", context,
                    Link(condition, context));
            case "GetObjectiveCompleted":
                return YesNo(polarity, "Dialogue_When_ObjectiveCompleted", "Dialogue_When_ObjectiveNotCompleted",
                    context, Link(condition, context), Text(condition.Parameter2.ToString(culture)));
            case "GetObjectiveDisplayed":
                return YesNo(polarity, "Dialogue_When_ObjectiveShown", "Dialogue_When_ObjectiveNotShown", context,
                    Link(condition, context), Text(condition.Parameter2.ToString(culture)));
            case "GetQuestVariable":
                return Link(condition, context) is { } variableQuest && Comparison(condition, context) is { } value
                    ? Compose(s.GetString("Dialogue_When_QuestVariable"), variableQuest,
                        Text(context.Display.TryGetQuestVariableName(condition.Parameter1, condition.Parameter2,
                            out _) ?? condition.Parameter2.ToString(culture)),
                        value)
                    : null;
            case "GetGlobalValue":
                return Link(condition, context) is { } globalLink && Comparison(condition, context) is { } globalValue
                    ? Compose(s.GetString("Dialogue_When_Global"), globalLink, globalValue)
                    : null;
            case "GetIsID" or "GetIsRace" or "GetIsClass":
                return YesNo(polarity, "Dialogue_When_Is", "Dialogue_When_IsNot", context,
                    Who(condition, context), Link(condition, context));
            case "GetInFaction":
                return YesNo(polarity, "Dialogue_When_InFaction", "Dialogue_When_NotInFaction", context,
                    Who(condition, context), Link(condition, context));
            case "GetFactionRank":
                return Who(condition, context) is { } rankWho && Link(condition, context) is { } faction &&
                       Comparison(condition, context) is { } rank
                    ? Compose(s.GetString("Dialogue_When_FactionRank"), rankWho, faction, rank)
                    : null;
            case "GetIsSex" when condition.Parameter1 is 0 or 1 && polarity is { } positive &&
                                 Who(condition, context) is { } sexWho:
                return Compose(s.GetString(positive == (condition.Parameter1 == 1)
                    ? "Dialogue_When_Female"
                    : "Dialogue_When_Male"), sexWho);
            case "GetIsVoiceType":
                return YesNo(polarity, "Dialogue_When_Voice", "Dialogue_When_NotVoice", context,
                    Who(condition, context), Link(condition, context));
            case "GetIsCreature":
                return YesNo(polarity, "Dialogue_When_Creature", "Dialogue_When_NotCreature", context,
                    Who(condition, context));
            case "GetItemCount":
                return Who(condition, context) is { } countWho && Link(condition, context) is { } item &&
                       Comparison(condition, context) is { } count
                    ? Compose(s.GetString("Dialogue_When_ItemCount"), countWho, item, count)
                    : null;
            default:
                return null;
        }
    }

    /// <summary>A yes-or-no phrase: the positive or the negative key by polarity; null when any argument is.</summary>
    private static IReadOnlyList<PhrasePart>? YesNo(bool? polarity, string positiveKey, string negativeKey,
        ResponseWhenContext context, params IReadOnlyList<PhrasePart>?[] arguments)
    {
        if (polarity is not { } positive || arguments.Any(argument => argument is null))
        {
            return null;
        }

        return Compose(context.Strings.GetString(positive ? positiveKey : negativeKey),
            arguments.Select(argument => argument!).ToArray());
    }

    /// <summary>"Speaker" on the Subject, "Listener" on the Target; null for any other Run On.</summary>
    private static IReadOnlyList<PhrasePart>? Who(DialogueCondition condition, ResponseWhenContext context) =>
        ConditionRunOn.Of(condition, context.Game) switch
        {
            ConditionRunOn.Subject => Text(context.Strings.GetString("Dialogue_Who_Speaker")),
            ConditionRunOn.Target => Text(context.Strings.GetString("Dialogue_Who_Listener")),
            _ => null
        };

    /// <summary>
    ///     The first parameter as a record link, when the game's table classes it as a FormID (aliases and package
    ///     data are not) and it is not 0; else null.
    /// </summary>
    private static IReadOnlyList<PhrasePart>? Link(DialogueCondition condition, ResponseWhenContext context)
    {
        if (condition.Parameter1 == 0 ||
            !DialogueConditionDisplayFormatter.IsFormReference(condition, 0, context.Game))
        {
            return null;
        }

        return [RecordLink(condition.Parameter1, context)];
    }

    /// <summary>"is 24 or more" and its kin, the value in the display culture or a global's name as a link.</summary>
    private static IReadOnlyList<PhrasePart>? Comparison(DialogueCondition condition, ResponseWhenContext context)
    {
        var key = condition.ComparisonOperator switch
        {
            "==" => "Dialogue_Compare_Eq",
            "!=" => "Dialogue_Compare_Ne",
            ">" => "Dialogue_Compare_Gt",
            ">=" => "Dialogue_Compare_Ge",
            "<" => "Dialogue_Compare_Lt",
            "<=" => "Dialogue_Compare_Le",
            _ => null
        };
        if (key is null || (condition.UsesGlobalComparison && condition.ComparisonGlobalFormId == 0) ||
            (!condition.UsesGlobalComparison && !float.IsFinite(condition.ComparisonValue)))
        {
            return null;
        }

        IReadOnlyList<PhrasePart> value = condition.UsesGlobalComparison
            ? [RecordLink(condition.ComparisonGlobalFormId, context)]
            : Text(ConditionDescriber.FormatComparisonValue(condition.ComparisonValue, context.Strings.Culture));
        return Compose(context.Strings.GetString(key), value);
    }

    private static PhrasePart RecordLink(uint formId, ResponseWhenContext context) =>
        new(context.Resolver.GetBestNameWithRefChain(formId) ?? $"0x{formId:X8}", formId);

    private static IReadOnlyList<PhrasePart> Text(string text) => [new PhrasePart(text)];

    private static string CompactText(DialogueCondition condition, ResponseWhenContext context) =>
        DialogueConditionDisplayFormatter.FormatCondition(
            condition with { Type = (byte)(condition.Type & ~0x01) },
            formId => context.Resolver.GetBestNameWithRefChain(formId) ?? $"0x{formId:X8}",
            context.Resolver.ResolveEditorId,
            context.Game);

    private static void Append(List<PhrasePart> parts, PhrasePart part)
    {
        if (part.FormId is null && part.Text.Length == 0)
        {
            return;
        }

        if (part.FormId is null && parts.Count > 0 && parts[^1].FormId is null && parts[^1].Raw == part.Raw)
        {
            parts[^1] = new PhrasePart(parts[^1].Text + part.Text, Raw: part.Raw);
            return;
        }

        parts.Add(part);
    }
}
