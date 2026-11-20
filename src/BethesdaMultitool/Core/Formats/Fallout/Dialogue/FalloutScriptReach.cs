using BethesdaMultitool.Core.Formats.Fallout.Scripts;

namespace BethesdaMultitool.Core.Formats.Fallout.Dialogue;

/// <summary>
///     The reach of a script (DESIGN-F12 section 4, "Reach"): the roots are the procedures named in the game's own
///     handler table (<see cref="FalloutScriptOpcodeTable.HandlerNames" />, <c>start</c> among them; compared ignoring
///     case, its unused slots aside); reached are the roots, every procedure a reached one calls statically, every
///     reached option's target and, where a reached procedure calls <c>lookup_string_proc(script variable k)</c>, the
///     procedures the script stores BY NAME into variable k. No script runs another's code, so nothing else is reached.
///     Measured with the package's model of this type on the two CDs (November 20, 2026): the procedures with a line
///     that nothing reaches are 637 of 5,811 (Fallout) and 584 of 9,544 (Fallout 2).
/// </summary>
internal sealed class FalloutScriptReach
{
    private const string UnusedHandlerSlot = "none_x_bad";

    private readonly IReadOnlyDictionary<int, IReadOnlyList<int>> _storedNames;

    private FalloutScriptReach(
        IReadOnlyList<int> roots, IReadOnlySet<int> reached, IReadOnlyDictionary<int, IReadOnlyList<int>> storedNames,
        bool reachesRunTimeCall)
    {
        Roots = roots;
        Reached = reached;
        _storedNames = storedNames;
        ReachesRunTimeCall = reachesRunTimeCall;
    }

    /// <summary>The handlers the script defines (body owners), in procedure order.</summary>
    public IReadOnlyList<int> Roots { get; }

    /// <summary>Every reached procedure, as the index of its body owner.</summary>
    public IReadOnlySet<int> Reached { get; }

    /// <summary>Whether a reached procedure calls a procedure chosen at run time.</summary>
    public bool ReachesRunTimeCall { get; }

    /// <summary>
    ///     The reach of a script over its events (<see cref="FalloutScriptEvents.Of" /> of every body owner but
    ///     procedure 0, keyed by procedure index).
    /// </summary>
    /// <param name="file">The script.</param>
    /// <param name="events">The events of each body owner.</param>
    /// <returns>The reach.</returns>
    public static FalloutScriptReach Of(
        FalloutScriptFile file, IReadOnlyDictionary<int, IReadOnlyList<FalloutScriptEvent>> events)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(events);
        var stored = StoredNamesOf(file, events);
        var roots = events.Keys.Where(i => IsHandler(file, file.Procedures[i].Name)).Order().ToList();
        var reached = new HashSet<int>(roots);
        var frontier = new Stack<int>(roots);
        var runTime = false;
        var budget = 100_000;
        while (frontier.Count > 0 && budget-- > 0)
        {
            var procedure = frontier.Pop();
            foreach (var scriptEvent in events[procedure])
            {
                IEnumerable<int> next = scriptEvent.Kind switch
                {
                    FalloutScriptEventKind.Call when scriptEvent.Callee is { } callee => [callee],
                    FalloutScriptEventKind.Option when FalloutScriptEvents.TargetOf(file, scriptEvent) is { } target =>
                        [target],
                    FalloutScriptEventKind.RunTimeCall => CandidatesIn(stored, scriptEvent.Statement.Callee),
                    _ => []
                };
                runTime |= scriptEvent.Kind == FalloutScriptEventKind.RunTimeCall;
                foreach (var target in next)
                {
                    if (events.ContainsKey(target) && reached.Add(target))
                    {
                        frontier.Push(target);
                    }
                }
            }
        }

        return new FalloutScriptReach(roots, reached, stored, runTime);
    }

    /// <summary>
    ///     The candidates of a call chosen at run time: the procedures the script stores by name into the variable its
    ///     <c>lookup_string_proc</c> reads, in file order; empty for any other call.
    /// </summary>
    /// <param name="callee">The call's procedure expression.</param>
    /// <returns>The candidates, as body owners.</returns>
    public IReadOnlyList<int> CandidatesOf(FalloutScriptExpression? callee)
    {
        return CandidatesIn(_storedNames, callee);
    }

    /// <summary>
    ///     Whether a procedure name is one of the game's handler names (its unused slots aside), ignoring case.
    /// </summary>
    /// <param name="file">The script, for its game's table.</param>
    /// <param name="name">A procedure name.</param>
    /// <returns>True for a handler.</returns>
    public static bool IsHandler(FalloutScriptFile file, string? name)
    {
        ArgumentNullException.ThrowIfNull(file);
        return name is not null && file.OpcodeTable.HandlerNames.Any(handler =>
            !string.Equals(handler, UnusedHandlerSlot, StringComparison.Ordinal)
            && string.Equals(handler, name, StringComparison.OrdinalIgnoreCase));
    }

    private static IReadOnlyList<int> CandidatesIn(
        IReadOnlyDictionary<int, IReadOnlyList<int>> stored, FalloutScriptExpression? callee)
    {
        return FalloutScriptEvents.LookedUpVariable(callee) is { } variable
               && stored.TryGetValue(variable, out var names)
            ? names
            : [];
    }

    /// <summary>
    ///     The procedures each script variable is given BY NAME (store_global with a string that names a body owner),
    ///     in file order of the stores, each once.
    /// </summary>
    private static Dictionary<int, IReadOnlyList<int>> StoredNamesOf(
        FalloutScriptFile file, IReadOnlyDictionary<int, IReadOnlyList<FalloutScriptEvent>> events)
    {
        var stored = new Dictionary<int, List<int>>();
        foreach (var procedure in events.Keys.OrderBy(i => file.Procedures[i].BodyOffset))
        {
            foreach (var scriptEvent in events[procedure])
            {
                if (scriptEvent.Kind != FalloutScriptEventKind.Store
                    || scriptEvent.Statement.Arguments[0] is not { Kind: FalloutScriptExpressionKind.String } value
                    || file.Strings.Find(value.Operand) is not { } text
                    || !scriptEvent.Statement.Arguments[1].TryGetInteger(out var variable)
                    || FalloutScriptEvents.ProcedureNamed(file, text) is not { } named || !events.ContainsKey(named))
                {
                    continue;
                }

                if (!stored.TryGetValue(variable, out var list))
                {
                    list = [];
                    stored[variable] = list;
                }

                if (!list.Contains(named))
                {
                    list.Add(named);
                }
            }
        }

        return stored.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<int>)pair.Value);
    }
}
