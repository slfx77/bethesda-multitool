using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Script.Conditions;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     A response's story key (DIALOGUE-STORY-ORDER M.2, Revision 2): the earliest stage of ITS OWN quest at which its
///     stage tests can hold. OURS: no game's program was read for it. The scale is the quest's stored stages plus 0.
///     The conditions are grouped as the app groups them (<see cref="ConditionGroups.Split" />: a condition with the OR
///     flag joins the next; the groups are joined by AND). A group counts only when every member is a stage test on the
///     response's quest (the function by NAME from the game's own table, never a comparison against a global); its set
///     is the union of its members' sets, and the counted groups intersect. Members: GetStage OP n gives the stages s
///     with s OP n (<c>==</c> exact; <c>&gt;</c>, <c>&gt;=</c> lower bounds; <c>&lt;</c>, <c>&lt;=</c>, <c>!=</c> upper
///     bounds); GetStageDone(q, n) OP v bounds NOTHING when it can hold with stage n not done (a quest can set its
///     stages out of order: the design's S5), gives the stages from n on when it holds only with n done, and nothing
///     else otherwise. The operator is the type byte's top three bits (<see cref="DialogueCondition.ComparisonOperator"
///     />).
/// </summary>
/// <param name="Status">What the tests say.</param>
/// <param name="Value">The key (Key and Upper), else null.</param>
internal readonly record struct StageKey(StageKeyStatus Status, int? Value)
{
    /// <summary>No counted group: no key.</summary>
    internal static readonly StageKey NoKey = new(StageKeyStatus.None, null);

    /// <summary>
    ///     The key of <paramref name="info" /> on <paramref name="quest" /> with that quest's stored stages
    ///     <paramref name="stages" /> (0 is added); no key without a quest or without stages for it.
    /// </summary>
    internal static StageKey For(DialogueRecord info, uint? quest, IReadOnlyCollection<int>? stages, BethesdaGame game)
    {
        ArgumentNullException.ThrowIfNull(info);
        if (quest is not { } questId || questId == 0 || stages is null)
        {
            return NoKey;
        }

        var scale = new SortedSet<int>(stages) { 0 };
        var table = ConditionFunctionTable.For(game);
        var allowed = new SortedSet<int>(scale);
        var counted = false;
        var lower = false;
        var conditions = info.Conditions;
        foreach (var (start, count) in ConditionGroups.Split(conditions))
        {
            var union = new SortedSet<int>();
            var upper = false;
            var stageGroup = true;
            for (var i = start; i < start + count && stageGroup; i++)
            {
                stageGroup = Member(conditions[i], questId, scale, table, union, ref upper);
            }

            if (!stageGroup)
            {
                continue;
            }

            counted = true;
            allowed.IntersectWith(union);
            lower |= !upper;
        }

        if (!counted)
        {
            return NoKey;
        }

        if (allowed.Count == 0)
        {
            return new StageKey(StageKeyStatus.Impossible, null);
        }

        return new StageKey(lower ? StageKeyStatus.Key : StageKeyStatus.Upper, allowed.Min);
    }

    /// <summary>
    ///     Adds one member's stages to <paramref name="union" />; false when the member is not a stage test on
    ///     <paramref name="quest" /> (the group then does not count). Sets <paramref name="upper" /> for an upper
    ///     bound.
    /// </summary>
    private static bool Member(DialogueCondition condition, uint quest, SortedSet<int> scale,
        ConditionFunctionTable table, SortedSet<int> union, ref bool upper)
    {
        if (condition.UsesGlobalComparison || condition.Parameter1 != quest)
        {
            return false;
        }

        var op = (condition.Type >> 5) & 0x7;
        if (op > 5)
        {
            return false;
        }

        var value = condition.ComparisonValue;
        switch (table.GetName(condition.FunctionIndex))
        {
            case "GetStage":
                foreach (var stage in scale)
                {
                    if (Holds(stage, op, value))
                    {
                        union.Add(stage);
                    }
                }

                upper |= op is 1 or 4 or 5;
                return true;
            case "GetStageDone":
                if (Holds(0, op, value))
                {
                    // It can hold with the stage not done: it bounds nothing.
                    union.UnionWith(scale);
                    upper = true;
                }
                else if (Holds(1, op, value))
                {
                    var from = unchecked((int)condition.Parameter2);
                    union.UnionWith(scale.Where(stage => stage >= from));
                }

                return true;
            default:
                return false;
        }
    }

    private static bool Holds(float left, int op, float right) => op switch
    {
        0 => left == right,
        1 => left != right,
        2 => left > right,
        3 => left >= right,
        4 => left < right,
        _ => left <= right
    };
}
