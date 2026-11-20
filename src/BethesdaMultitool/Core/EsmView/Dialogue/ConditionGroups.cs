using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Script.Conditions;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     The code's combination rule for a CTDA list (ConditionDescriber.DescribeAll): a condition with the OR flag
///     (type bit 0x01) joins the next into its group, and the groups are joined by AND; here it is three-valued.
///     New Vegas: READ, "New Vegas rule 6: OR binds an item to the next one; groups ANDed; short-circuit; empty list
///     true; ... Read by both." (DIALOGUE-SYSTEM-RE L1-NV/A-verify/VERIFY.md, the game's Xbox 360 MemDebug program of
///     August 22, 2010: TESCondition::IsTrue, confirmed). Its three-valued Kleene form gives the same decided result
///     whatever the short-circuit order. Every other game: its program's rule is not read (R2 of QUEST-DIALOGUE-UI).
/// </summary>
internal static class ConditionGroups
{
    /// <summary>The groups as (first index, count), in stored order.</summary>
    internal static IReadOnlyList<(int Start, int Count)> Split(IReadOnlyList<DialogueCondition> conditions)
    {
        ArgumentNullException.ThrowIfNull(conditions);
        var groups = new List<(int Start, int Count)>();
        var start = 0;
        for (var i = 0; i < conditions.Count; i++)
        {
            if (!conditions[i].IsOr || i == conditions.Count - 1)
            {
                groups.Add((start, i - start + 1));
                start = i + 1;
            }
        }

        return groups;
    }

    /// <summary>
    ///     The speaker a condition list itself establishes: the FormID named by every group that has exactly one
    ///     member which is GetIsID (by the game's own table), run on the Subject, read positively ("is"), and not
    ///     joined by OR. Null when no such group exists or two of them name different FormIDs. A GetIsID run on the
    ///     Target or inside an OR group establishes nothing.
    /// </summary>
    internal static uint? LoneSubjectGetIsId(IReadOnlyList<DialogueCondition> conditions, BethesdaGame game)
    {
        ArgumentNullException.ThrowIfNull(conditions);
        var table = ConditionFunctionTable.For(game);
        uint? named = null;
        foreach (var (start, count) in Split(conditions))
        {
            var only = conditions[start];
            if (count != 1 || only.IsOr || table.GetName(only.FunctionIndex) != "GetIsID" ||
                ConditionRunOn.Of(only, game) != ConditionRunOn.Subject || ConditionPhrases.Polarity(only) != true)
            {
                continue;
            }

            if (named is { } other && other != only.Parameter1)
            {
                return null;
            }

            named = only.Parameter1;
        }

        return named;
    }

    /// <summary>An OR group: True if any member is True; False if every member is False; else Unknown.</summary>
    internal static ConditionTruth Any(IEnumerable<ConditionTruth> members)
    {
        ArgumentNullException.ThrowIfNull(members);
        var sawUnknown = false;
        foreach (var truth in members)
        {
            if (truth == ConditionTruth.True)
            {
                return ConditionTruth.True;
            }

            if (truth == ConditionTruth.Unknown)
            {
                sawUnknown = true;
            }
        }

        return sawUnknown ? ConditionTruth.Unknown : ConditionTruth.False;
    }

    /// <summary>
    ///     The groups joined by AND: False if any group is False; True if every group is True (and for no group);
    ///     else Unknown.
    /// </summary>
    internal static ConditionTruth All(IEnumerable<ConditionTruth> groups)
    {
        ArgumentNullException.ThrowIfNull(groups);
        var sawUnknown = false;
        foreach (var truth in groups)
        {
            if (truth == ConditionTruth.False)
            {
                return ConditionTruth.False;
            }

            if (truth == ConditionTruth.Unknown)
            {
                sawUnknown = true;
            }
        }

        return sawUnknown ? ConditionTruth.Unknown : ConditionTruth.True;
    }
}
