namespace BethesdaMultitool.Core.Formats.Fallout.Scripts;

/// <summary>
///     The flow of one region (a procedure body or the init code) of a Fallout script, read statically: the jump
///     targets, the calls (static ones name their procedure by the two literals before 8005), each <c>if</c> and each
///     <c>while</c> (a kind of its own) with its condition and else target, the guards of an instruction with their
///     side, and the loops that hold it. Script-wide: the static call list and the procedure names stored into
///     variables, the two inputs of a later package's reach. Jumps and conditions have constant targets inside their
///     procedure in the six builds (38,537 and 253,440); nothing is evaluated and no loop is followed.
/// </summary>
internal sealed class FalloutScriptFlow
{
    /// <summary>0x8013, store_global.</summary>
    private const int StoreGlobalValue = 0x8013;

    private FalloutScriptFlow(
        int? procedure, int start, int end, IReadOnlyList<int> jumpTargets, IReadOnlyList<FalloutScriptCall> calls,
        IReadOnlyList<FalloutScriptBranch> branches, IReadOnlyDictionary<int, int> jumpsByOffset)
    {
        Procedure = procedure;
        Start = start;
        End = end;
        JumpTargets = jumpTargets;
        Calls = calls;
        Branches = branches;
        JumpsByOffset = jumpsByOffset;
    }

    /// <summary>The procedure whose body this is; null for the init code.</summary>
    public int? Procedure { get; }

    /// <summary>The region's first offset.</summary>
    public int Start { get; }

    /// <summary>The offset after the region.</summary>
    public int End { get; }

    /// <summary>
    ///     Every constant target of a jump, an <c>if</c> or a <c>while</c> in the region, ascending, once each.
    /// </summary>
    public IReadOnlyList<int> JumpTargets { get; }

    /// <summary>The region's calls, in code order, each with its guards.</summary>
    public IReadOnlyList<FalloutScriptCall> Calls { get; }

    /// <summary>The region's <c>if</c> and <c>while</c> instructions, in code order.</summary>
    public IReadOnlyList<FalloutScriptBranch> Branches { get; }

    /// <summary>The region's <c>if</c> instructions, in code order.</summary>
    public IEnumerable<FalloutScriptBranch> Ifs => Branches.Where(static b => !b.IsWhile);

    /// <summary>The region's <c>while</c> instructions, in code order.</summary>
    public IEnumerable<FalloutScriptBranch> Whiles => Branches.Where(static b => b.IsWhile);

    /// <summary>The constant target of each plain jump (0x8004), by the jump's offset.</summary>
    public IReadOnlyDictionary<int, int> JumpsByOffset { get; }

    /// <summary>
    ///     The flow of a procedure's body, or of the init code when <paramref name="procedure" /> is null.
    /// </summary>
    /// <param name="file">The script.</param>
    /// <param name="procedure">The procedure, or null for the init code.</param>
    /// <returns>The flow; empty for a procedure without a body.</returns>
    public static FalloutScriptFlow Of(FalloutScriptFile file, FalloutScriptProcedure? procedure)
    {
        ArgumentNullException.ThrowIfNull(file);
        int start, end;
        if (procedure is null)
        {
            (start, end) = (file.CodeStart, file.InitEnd);
        }
        else
        {
            start = (int)procedure.BodyOffset;
            end = procedure.HasBody ? procedure.BodyEnd : start;
        }

        var reader = file.Reader;
        var list = file.Instructions;
        var targets = new SortedSet<int>();
        var callSites = new List<(int Index, int Offset)>();
        var branches = new List<FalloutScriptBranch>();
        var jumps = new Dictionary<int, int>();
        var first = file.IndexOf(start);
        for (var i = first; i >= 0 && i < list.Count && list[i].Offset < end; i++)
        {
            var instruction = list[i];
            var control = file.OpcodeTable.Find(instruction.Word)?.Control;
            switch (control)
            {
                case FalloutScriptControlKind.Jump:
                    if (reader.ReadTarget(i) is { } jumpTarget)
                    {
                        targets.Add(jumpTarget);
                        jumps[instruction.Offset] = jumpTarget;
                    }

                    break;
                case FalloutScriptControlKind.If:
                case FalloutScriptControlKind.While:
                    {
                        // One read: the target is ReadTarget's rule over the same branch (a constant, 0 or more).
                        reader.ReadBranch(i, out var condition, out var targetExpression);
                        int? elseTarget = targetExpression is not null
                                          && targetExpression.TryGetInteger(out var landingOffset) && landingOffset >= 0
                            ? landingOffset
                            : null;
                        if (elseTarget is { } landing)
                        {
                            targets.Add(landing);
                        }

                        branches.Add(new FalloutScriptBranch(instruction.Offset, control.Value, condition, elseTarget));
                        break;
                    }

                case FalloutScriptControlKind.Call:
                    callSites.Add((i, instruction.Offset));
                    break;
            }
        }

        var flow = new FalloutScriptFlow(procedure?.Index, start, end, [.. targets], [], branches, jumps);
        var calls = callSites.Select(site => ReadCall(reader, site.Index, site.Offset, flow)).ToList();
        return new FalloutScriptFlow(procedure?.Index, start, end, flow.JumpTargets, calls, branches, jumps);
    }

    /// <summary>
    ///     The script-wide static call list: every call of every procedure that owns its body (procedure 0, which
    ///     shares procedure 1's, is not read twice) and of the init code, in file order, each with its caller, its
    ///     callee (null when chosen at run time) and its guards.
    /// </summary>
    /// <param name="file">The script.</param>
    /// <returns>The calls.</returns>
    public static IReadOnlyList<FalloutScriptCall> StaticCallsOf(FalloutScriptFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        var calls = new List<FalloutScriptCall>(Of(file, null).Calls);
        foreach (var procedure in file.Procedures)
        {
            if (procedure.HasBody && procedure.SharesBodyWith is null)
            {
                calls.AddRange(Of(file, procedure).Calls);
            }
        }

        return calls.OrderBy(static c => c.Offset).ToList();
    }

    /// <summary>
    ///     The procedure names the script stores into script variables (store_global with a string value and a
    ///     constant variable number), in file order: the candidates of its calls chosen at run time.
    /// </summary>
    /// <param name="file">The script.</param>
    /// <returns>The stored names.</returns>
    public static IReadOnlyList<FalloutScriptStoredName> StoredNamesOf(FalloutScriptFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        var stored = new List<FalloutScriptStoredName>();
        var list = file.Instructions;
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i].Value != StoreGlobalValue || file.Reader.ReadArgumentsOf(i) is not { Count: 2 } arguments)
            {
                continue;
            }

            var text = arguments.FirstOrDefault(static a => a.Kind == FalloutScriptExpressionKind.String);
            var number = arguments.FirstOrDefault(static a => a.Kind == FalloutScriptExpressionKind.Integer);
            if (text is null || number is null || file.Strings.Find(text.Operand) is not { } name)
            {
                continue;
            }

            int? procedure = null;
            foreach (var candidate in file.Procedures)
            {
                if (string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    procedure = candidate.Index;
                    break;
                }
            }

            stored.Add(new FalloutScriptStoredName(list[i].Offset, file.ProcedureAt(list[i].Offset),
                unchecked((int)number.Operand), name, procedure));
        }

        return stored;
    }

    /// <summary>
    ///     The <c>if</c> sides that hold the instruction at <paramref name="offset" />, outermost first. A <c>while</c>
    ///     is not a guard.
    /// </summary>
    /// <param name="offset">An instruction's offset inside the region.</param>
    /// <returns>The guards.</returns>
    public IReadOnlyList<FalloutScriptGuard> GuardsOf(int offset)
    {
        var guards = new List<FalloutScriptGuard>();
        foreach (var branch in Branches)
        {
            if (branch.IsWhile || branch.ElseTarget is not { } elseTarget || branch.Offset >= offset)
            {
                continue;
            }

            if (offset < elseTarget)
            {
                guards.Add(new FalloutScriptGuard(branch, FalloutScriptGuardSide.Then));
                continue;
            }

            // The then side ends with a jump past the else side; the instruction before the else target is it.
            if (CloserOf(elseTarget) is { } closer && closer > elseTarget && offset < closer)
            {
                guards.Add(new FalloutScriptGuard(branch, FalloutScriptGuardSide.Else));
            }
        }

        return guards;
    }

    /// <summary>The <c>while</c> instructions whose body holds <paramref name="offset" />, outermost first.</summary>
    /// <param name="offset">An instruction's offset inside the region.</param>
    /// <returns>The loops.</returns>
    public IReadOnlyList<FalloutScriptBranch> LoopsOf(int offset)
    {
        return Branches.Where(b => b.IsWhile && b.ElseTarget is { } exit && b.Offset < offset && offset < exit)
            .ToList();
    }

    private int? CloserOf(int elseTarget)
    {
        // The jump word is the last instruction before the else target: 2 bytes back.
        return JumpsByOffset.TryGetValue(elseTarget - 2, out var target) ? target : null;
    }

    private static FalloutScriptCall ReadCall(
        FalloutScriptExpressionReader reader, int index, int offset, FalloutScriptFlow flow)
    {
        var call = reader.ReadCall(index);
        var guards = flow.GuardsOf(offset);
        if (call?.Callee is { } callee && callee.TryGetInteger(out var procedure))
        {
            return new FalloutScriptCall(offset, procedure, call.Arguments.Count, call, flow.Procedure, guards);
        }

        return new FalloutScriptCall(offset, null, null, call, flow.Procedure, guards);
    }
}
