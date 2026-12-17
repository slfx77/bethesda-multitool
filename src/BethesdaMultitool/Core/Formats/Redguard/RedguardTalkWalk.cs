using System.Text.RegularExpressions;

namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>A line an answer speaks, with what has to hold on the way to it.</summary>
/// <param name="Tag">The line's four characters.</param>
/// <param name="Player">Whether Cyrus speaks it.</param>
/// <param name="Speaker">The other object that speaks it, as the script names it; null for the script's own.</param>
/// <param name="Offset">The instruction's offset.</param>
/// <param name="Conditions">The branches taken since the answer was chosen.</param>
internal sealed record RedguardTalkWalkLine(
    string Tag, bool Player, string? Speaker, int Offset, IReadOnlyList<string> Conditions);

/// <summary>A way an answer ends.</summary>
/// <param name="MenuOffset">The offset of the menu it opens, or null when the conversation is over.</param>
/// <param name="Conditions">The branches taken since the answer was chosen.</param>
internal sealed record RedguardTalkWalkEnd(int? MenuOffset, IReadOnlyList<string> Conditions);

/// <summary>What an answer leads to.</summary>
/// <param name="Lines">The spoken lines, in script order.</param>
/// <param name="Ends">The ways it ends, in script order; two can lead to one place.</param>
/// <param name="Complete">
///     Whether every way was followed to its end: false when one goes in a circle or leaves the script, or when there
///     are too many to list.
/// </param>
internal sealed record RedguardTalkReply(
    IReadOnlyList<RedguardTalkWalkLine> Lines, IReadOnlyList<RedguardTalkWalkEnd> Ends, bool Complete);

/// <summary>
///     Follows an answer of a Redguard conversation through the object's script to every place it can end at.
///     <list type="bullet">
///         <item>A menu ends it, and so does <c>end</c> once <c>lockoutPlayer(0)</c> has let the player go.</item>
///         <item>
///             An <c>end</c> before that only waits for the next frame, and the script goes on at its target, unless
///             the script stands at that place from frame to frame: then something else has taken over.
///         </item>
///         <item>
///             At a branch both ways are followed, each under its condition, up to the first place every way passes;
///             from there on only the conditions from before the branch count.
///         </item>
///         <item>
///             A comparison of a local variable that nothing on the way writes is decided by an earlier one, so no
///             way is listed that needs the same variable to have two values.
///         </item>
///     </list>
/// </summary>
internal sealed partial class RedguardTalkWalk
{
    // The longest answer of the shipped maps passes 255 states, gives 63 rows and stands under 6 conditions.
    private const int MaximumStates = 5000;
    private const int MaximumRows = 1000;
    private const int MaximumConditions = 64;

    private const int Exit = 0;
    private const int Over = 1;

    private readonly Dictionary<int, RedguardScriptInstruction> _at;
    private readonly HashSet<string> _writtenEveryFrame;
    private readonly Dictionary<int, bool> _waits = [];

    private readonly Dictionary<State, int> _index = [];
    private readonly List<RedguardScriptInstruction?> _steps = [];
    private readonly List<int[]> _next = [];
    private readonly HashSet<string> _written = [];
    private readonly HashSet<int> _open = [];
    private readonly List<RedguardTalkWalkLine> _lines = [];
    private readonly List<RedguardTalkWalkEnd> _ends = [];
    private int[] _meets = [];
    private bool _complete;

    /// <summary>Prepares a script.</summary>
    /// <param name="instructions">The object's script.</param>
    /// <param name="start">The offset of its main part.</param>
    internal RedguardTalkWalk(IReadOnlyList<RedguardScriptInstruction> instructions, int start)
    {
        ArgumentNullException.ThrowIfNull(instructions);
        _at = instructions.ToDictionary(static instruction => instruction.Offset);
        _writtenEveryFrame = start == 0 || instructions.Count == 0
            ? []
            : [.. Reach(instructions[0].Offset, static _ => false).Select(WrittenLocal).OfType<string>()];
    }

    /// <summary>Follows one answer.</summary>
    /// <param name="offset">The first instruction of the answer's arm.</param>
    /// <returns>Its lines in script order, and its ends.</returns>
    internal RedguardTalkReply Follow(int offset)
    {
        _index.Clear();
        _steps.Clear();
        _next.Clear();
        _open.Clear();
        _lines.Clear();
        _ends.Clear();
        _written.Clear();
        _written.UnionWith(_writtenEveryFrame);
        _complete = Explore(offset);
        if (_complete)
        {
            _meets = MeetingPlaces();
            Walk(Over + 1, Exit, [], 0);
        }

        return new RedguardTalkReply([.. _lines], [.. _ends], _complete);
    }

    /// <summary>Numbers every state the answer can be in, with the states after it; false for too many.</summary>
    private bool Explore(int offset)
    {
        _steps.AddRange([null, null]);
        _next.AddRange([[], [Exit]]);
        var states = new Queue<State>();
        Number(new State(offset, null, false), states);
        while (states.TryDequeue(out var state))
        {
            if (_steps.Count > MaximumStates)
            {
                return false;
            }

            var step = _at[state.Offset];
            if (WrittenLocal(step) is { } local)
            {
                _written.Add(local);
            }

            _next[_index[state]] = [.. After(state, step).Select(next => Number(next, states))];
        }

        return true;
    }

    private int Number(State? state, Queue<State> states)
    {
        if (state is not { } found)
        {
            return Over;
        }

        var step = _at.GetValueOrDefault(found.Offset);
        if (step?.Text == RedguardTalkScript.MenuNew)
        {
            found = new State(found.Offset, null, false); // The same menu, however it was reached.
        }

        if (!_index.TryGetValue(found, out var number))
        {
            number = _steps.Count;
            _index.Add(found, number);
            _steps.Add(step);
            _next.Add([Exit]);
            if (step is not null && step.Text != RedguardTalkScript.MenuNew)
            {
                states.Enqueue(found);
            }
        }

        return number;
    }

    // Null stands for the end of the conversation.
    private State?[] After(State state, RedguardScriptInstruction step)
    {
        var free = step.Text.Contains("lockoutPlayer(0)", StringComparison.Ordinal) ||
                   (state.Free && !step.Text.Contains("lockoutPlayer(1)", StringComparison.Ordinal));
        var next = state with { Offset = step.NextOffset, Free = free };
        var target = next with { Offset = step.Target.GetValueOrDefault() };
        var visit = target with { Return = new Place(step.NextOffset, state.Return) };
        return step.Flow switch
        {
            RedguardScriptFlow.If => [next, target],
            RedguardScriptFlow.OnResult =>
                [next, step.Text.EndsWith(" gosub", StringComparison.Ordinal) ? visit : target],
            RedguardScriptFlow.Goto => [target],
            RedguardScriptFlow.Gosub => [visit],
            RedguardScriptFlow.Return => [state.Return is { } back ? new State(back.Offset, back.Outer, free) : null],
            RedguardScriptFlow.End => [free || Waits(target.Offset) ? null : target],
            RedguardScriptFlow.EndInterrupt => [null],
            _ => [next]
        };
    }

    /// <summary>
    ///     Whether the script stands at an offset from frame to frame: its code can lead back there without a menu.
    /// </summary>
    private bool Waits(int offset)
    {
        if (!_waits.TryGetValue(offset, out var waits))
        {
            waits = Reach(offset, static step => step.Text == RedguardTalkScript.MenuNew)
                .Any(step => step.Text != RedguardTalkScript.MenuNew && Ways(step).Contains(offset));
            _waits.Add(offset, waits);
        }

        return waits;
    }

    private static IEnumerable<int> Ways(RedguardScriptInstruction step)
    {
        if (step.Target is { } target)
        {
            yield return target;
        }

        if (step.Flow is not (RedguardScriptFlow.Goto or RedguardScriptFlow.End or RedguardScriptFlow.Return or
            RedguardScriptFlow.EndInterrupt))
        {
            yield return step.NextOffset;
        }
    }

    /// <summary>Every instruction the one at an offset can lead to, itself included; none after a stop.</summary>
    private List<RedguardScriptInstruction> Reach(int offset, Predicate<RedguardScriptInstruction> stop)
    {
        var found = new List<RedguardScriptInstruction>();
        var seen = new HashSet<int> { offset };
        var todo = new Stack<int>([offset]);
        while (todo.TryPop(out var at))
        {
            if (!_at.TryGetValue(at, out var step))
            {
                continue;
            }

            found.Add(step);
            foreach (var way in stop(step) ? [] : Ways(step).Where(seen.Add))
            {
                todo.Push(way);
            }
        }

        return found;
    }

    /// <summary>
    ///     For every state the first one that all its ways pass: its immediate post-dominator, found with the
    ///     iteration of Cooper, Harvey and Kennedy over the reversed graph. The exit stands behind every end.
    /// </summary>
    private int[] MeetingPlaces()
    {
        var before = new List<int>[_next.Count];
        for (var i = 0; i < before.Length; i++)
        {
            before[i] = [];
        }

        for (var i = 0; i < _next.Count; i++)
        {
            foreach (var next in _next[i])
            {
                before[next].Add(i);
            }
        }

        var order = new int[before.Length];
        var sorted = new List<int>(before.Length);
        Array.Fill(order, -1);
        var open = new Stack<(int State, int Edge)>([(Exit, 0)]);
        order[Exit] = 0;
        while (open.TryPop(out var top))
        {
            if (top.Edge == before[top.State].Count)
            {
                order[top.State] = sorted.Count;
                sorted.Add(top.State);
                continue;
            }

            open.Push(top with { Edge = top.Edge + 1 });
            var earlier = before[top.State][top.Edge];
            if (order[earlier] < 0)
            {
                order[earlier] = 0;
                open.Push((earlier, 0));
            }
        }

        var meets = new int[before.Length];
        Array.Fill(meets, -1);
        meets[Exit] = Exit;
        for (var changed = true; changed;)
        {
            changed = false;
            foreach (var state in sorted.AsEnumerable().Reverse().Skip(1))
            {
                var place = -1;
                foreach (var next in _next[state].Where(next => meets[next] >= 0))
                {
                    place = place < 0 ? next : Common(place, next);
                }

                changed |= meets[state] != place;
                meets[state] = place;
            }
        }

        return meets;

        int Common(int one, int other)
        {
            while (one != other)
            {
                if (order[one] < order[other])
                {
                    one = meets[one];
                }
                else
                {
                    other = meets[other];
                }
            }

            return one;
        }
    }

    /// <summary>Lists what is spoken from a state up to another, and where it ends if it does before that.</summary>
    /// <param name="state">The first state.</param>
    /// <param name="stop">The state that is no longer part of it.</param>
    /// <param name="conditions">The branches taken so far.</param>
    /// <param name="chain">
    ///     How many of them, at the end, rule out values of one variable, each straight after the last.
    /// </param>
    private void Walk(int state, int stop, IReadOnlyList<string> conditions, int chain)
    {
        var mine = new List<int>();
        var direct = true;
        while (state != stop && state != Exit)
        {
            if (!_open.Add(state) || conditions.Count > MaximumConditions || _lines.Count + _ends.Count >= MaximumRows)
            {
                _complete = false;
                break;
            }

            mine.Add(state);
            var step = _steps[state];
            if (step is null && state != Over)
            {
                _complete = false; // The script has no instruction there.
                break;
            }

            if (step is null || step.Text == RedguardTalkScript.MenuNew)
            {
                _ends.Add(new RedguardTalkWalkEnd(step?.Offset, conditions));
                break;
            }

            AddLine(step, conditions);
            var next = _next[state];
            if (next.Length == 1 || next[0] == next[1])
            {
                direct &= step.Flow == RedguardScriptFlow.Goto;
                state = next[0];
                continue;
            }

            var (holds, fails) = Branch(step);
            if (Decided(holds, conditions) is { } known)
            {
                state = next[known ? 0 : 1];
            }
            else
            {
                var meet = Math.Max(_meets[state], Exit);
                var (with, length) = Add(conditions, direct ? chain : 0, holds);
                Walk(next[0], meet, with, length);
                (with, length) = Add(conditions, direct ? chain : 0, fails);
                Walk(next[1], meet, with, length);
                state = meet;
            }

            direct = false;
        }

        _open.ExceptWith(mine);
    }

    private void AddLine(RedguardScriptInstruction step, IReadOnlyList<string> conditions)
    {
        if (Speech().Match(step.Text) is not { Success: true } spoken)
        {
            return;
        }

        var speaker = spoken.Groups["object"].Value.Trim('"');
        var player = spoken.Groups["player"].Success || speaker == "player";
        _lines.Add(new RedguardTalkWalkLine(spoken.Groups["tag"].Value, player,
            player || speaker is "" or "me" ? null : speaker, step.Offset, conditions));
    }

    private static (string Holds, string Fails) Branch(RedguardScriptInstruction step)
    {
        if (step.Flow != RedguardScriptFlow.If)
        {
            var result = step.Text.Split(' ')[1]; // on err_... goto: the target is the way it holds for.
            return ("not " + result, result);
        }

        var condition = step.Text["if ".Length..];
        if (condition.Contains(" and ", StringComparison.Ordinal) ||
            condition.Contains(" or ", StringComparison.Ordinal))
        {
            return (condition, "not (" + condition + ")");
        }

        var parts = Comparison().Match(condition);
        var opposite = parts.Groups["operator"].Value switch
        {
            "=" => "<>",
            "<>" => "=",
            "<" => ">=",
            ">=" => "<",
            ">" => "<=",
            _ => ">"
        };
        return (condition, parts.Groups["left"].Value + " " + opposite + " " + parts.Groups["right"].Value);
    }

    private bool? Decided(string condition, IReadOnlyList<string> conditions)
    {
        if (Constant().Match(condition) is not { Success: true } asked || !IsKeptLocal(asked.Groups["left"].Value))
        {
            return null;
        }

        foreach (var earlier in conditions)
        {
            var told = Constant().Match(earlier);
            if (!told.Success || told.Groups["left"].Value != asked.Groups["left"].Value)
            {
                continue;
            }

            var same = told.Groups["right"].Value == asked.Groups["right"].Value;
            if (told.Groups["operator"].Value == "=" || same)
            {
                return (same && told.Groups["operator"].Value == "=") == (asked.Groups["operator"].Value == "=");
            }
        }

        return null;
    }

    private bool IsKeptLocal(string name) => LocalName().IsMatch(name) && !_written.Contains(name);

    // Straight after "x <> 1", "x = 2" says it all: it takes the place of the chain of comparisons that led to it.
    private static (IReadOnlyList<string> Conditions, int Chain) Add(IReadOnlyList<string> conditions, int chain,
        string condition)
    {
        var added = Constant().Match(condition);
        var last = chain > 0 ? Constant().Match(conditions[^1]) : Match.Empty;
        var follows = added.Success && last.Success && last.Groups["operator"].Value == "<>" &&
                      last.Groups["left"].Value == added.Groups["left"].Value;
        return follows && added.Groups["operator"].Value == "="
            ? ([.. conditions.SkipLast(chain), condition], 1)
            : ([.. conditions, condition], follows ? chain + 1 : 1);
    }

    private static string? WrittenLocal(RedguardScriptInstruction step)
    {
        return LocalWrite().Match(step.Text) is { Success: true } written ? written.Groups["local"].Value : null;
    }

    [GeneratedRegex("""^@?(?:(?<object>"[^"]+"|\w+)\.)?(?:(?<player>RTXp|RTXpAnim)|RTX|rtxAnim)\('(?<tag>[^']{4})'""",
        RegexOptions.ExplicitCapture)]
    private static partial Regex Speech();

    [GeneratedRegex(@"^(?<left>.*?) (?<operator><>|<=|>=|=|<|>) (?<right>.*)$", RegexOptions.ExplicitCapture)]
    private static partial Regex Comparison();

    [GeneratedRegex(@"^(?<left>.*) (?<operator><>|=) (?<right>-?\d+)$", RegexOptions.ExplicitCapture)]
    private static partial Regex Constant();

    [GeneratedRegex(@"^local\d+$")]
    private static partial Regex LocalName();

    [GeneratedRegex(@"^(?<local>local\d+)(?: = |\+\+|--)", RegexOptions.ExplicitCapture)]
    private static partial Regex LocalWrite();

    private sealed record Place(int Offset, Place? Outer);

    private readonly record struct State(int Offset, Place? Return, bool Free);
}
