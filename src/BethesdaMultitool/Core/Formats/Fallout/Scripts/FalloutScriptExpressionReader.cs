namespace BethesdaMultitool.Core.Formats.Fallout.Scripts;

/// <summary>
///     The straight-run rule: the values an instruction pops were produced by the instructions directly before it,
///     found by counting stack effects backward (each opcode's pops from its game's table), as long as no jump lands
///     between the first of them and the instruction. Every <c>if</c> condition of the two CD builds builds this way
///     (24,104 of 24,104 and 170,975 of 170,975: design M6), and so does every reply, message and option call (15,386
///     and 37,586). A call's value is recognized with its whole caller sequence: push the return address, 800D, the
///     arguments, push the count, push the index, 8005 (REPORT.md part 1, "Calls"). Bounded: a scan looks back at most
///     <see cref="MaximumScan" /> instructions.
/// </summary>
internal sealed class FalloutScriptExpressionReader
{
    /// <summary>The most instructions one scan looks back.</summary>
    public const int MaximumScan = 400;

    /// <summary>0x8015, store_external: its top operand is a name, the one below it a value.</summary>
    public const int StoreExternalValue = 0x8015;

    /// <summary>The interpreter's moves that never leave a value inside an expression.</summary>
    private static readonly HashSet<int> NotInExpressions =
    [
        0x8004, 0x800C, 0x800D, 0x800E, 0x8010, 0x8011, 0x8018, 0x8019, 0x801B, 0x801C, 0x801D, 0x8029, 0x802A,
        0x802B, 0x802F, 0x8030, 0x8031
    ];

    private readonly IReadOnlyList<FalloutScriptInstruction> _instructions;
    private readonly HashSet<int> _labels;
    private readonly FalloutScriptOpcodeTable _table;

    /// <summary>A reader over decoded instructions.</summary>
    /// <param name="instructions">The instructions, in file order.</param>
    /// <param name="table">The game's opcode table.</param>
    /// <param name="labels">The indexes of instructions a jump lands on or a body starts at.</param>
    public FalloutScriptExpressionReader(
        IReadOnlyList<FalloutScriptInstruction> instructions, FalloutScriptOpcodeTable table, IEnumerable<int> labels)
    {
        ArgumentNullException.ThrowIfNull(instructions);
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(labels);
        _instructions = instructions;
        _table = table;
        _labels = [.. labels];
    }

    /// <summary>The indexes of the instructions a jump lands on or a body starts at.</summary>
    public IReadOnlySet<int> Labels => _labels;

    /// <summary>
    ///     The reader of a script: its labels are every body's first instruction and every constant target of a jump,
    ///     an <c>if</c> or a <c>while</c> (each read by the rule itself, before any label is known).
    /// </summary>
    /// <param name="file">The script.</param>
    /// <returns>The reader.</returns>
    public static FalloutScriptExpressionReader For(FalloutScriptFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        var list = file.Instructions;
        var labels = new HashSet<int>();
        foreach (var procedure in file.Procedures)
        {
            if (procedure.HasBody && file.IndexOf((int)procedure.BodyOffset) is var start and >= 0)
            {
                labels.Add(start);
            }
        }

        var unlabeled = new FalloutScriptExpressionReader(list, file.OpcodeTable, []);
        for (var i = 0; i < list.Count; i++)
        {
            if (unlabeled.ReadTarget(i) is { } target && file.IndexOf(target) is var landing and >= 0)
            {
                labels.Add(landing);
            }
        }

        return new FalloutScriptExpressionReader(list, file.OpcodeTable, labels);
    }

    /// <summary>
    ///     Whether the 9001 push at <paramref name="index" /> is a NAME operand: the top operand of 0x8014 to 0x8017,
    ///     relative to the identifier table; every other 9001 operand is relative to the string table.
    /// </summary>
    /// <param name="instructions">The instructions.</param>
    /// <param name="index">The push's index.</param>
    /// <returns>True for a name operand (the four values name the same handlers in both games).</returns>
    public static bool IsNameOperand(IReadOnlyList<FalloutScriptInstruction> instructions, int index)
    {
        ArgumentNullException.ThrowIfNull(instructions);
        return index + 1 < instructions.Count && instructions[index + 1].Value is >= 0x8014 and <= 0x8017;
    }

    /// <summary>
    ///     The constant target of the jump, <c>if</c> or <c>while</c> at <paramref name="index" />, or null when the
    ///     instruction is none of them or its target is not a constant.
    /// </summary>
    /// <param name="index">An instruction index.</param>
    /// <returns>The target offset, or null.</returns>
    public int? ReadTarget(int index)
    {
        if (!ReadBranch(index, out _, out var target) || target is null)
        {
            return null;
        }

        return target.TryGetInteger(out var offset) && offset >= 0 ? offset : null;
    }

    /// <summary>
    ///     The condition and the target of the jump, <c>if</c> or <c>while</c> at <paramref name="index" />. A jump has
    ///     its target on top; an <c>if</c> pops its condition, then its target, both a straight run before it. A
    ///     <c>while</c>'s target is pushed ONCE, before the loop's head, and stays on the stack while the condition
    ///     holds: it is the integer push directly before the condition's first instruction, never part of the run.
    /// </summary>
    /// <param name="index">An instruction index.</param>
    /// <param name="condition">The condition (null for a jump, or when it is not a straight run).</param>
    /// <param name="target">The target expression, or null when it is not found.</param>
    /// <returns>True when the instruction is a jump, an <c>if</c> or a <c>while</c>.</returns>
    public bool ReadBranch(int index, out FalloutScriptExpression? condition, out FalloutScriptExpression? target)
    {
        condition = null;
        target = null;
        if (index < 0 || index >= _instructions.Count)
        {
            return false;
        }

        switch (_table.Find(_instructions[index].Word)?.Control)
        {
            case FalloutScriptControlKind.Jump:
                target = ReadArguments(index, 1)?[0];
                return true;
            case FalloutScriptControlKind.If:
                {
                    var arguments = ReadArguments(index, 2);
                    target = arguments?[0];
                    condition = arguments?[1];
                    return true;
                }

            case FalloutScriptControlKind.While:
                {
                    condition = ReadArguments(index, 1)?[0];
                    var below = condition is null ? -1 : condition.FirstIndex - 1;
                    if (below >= 0 && _instructions[below].Word == FalloutScriptInstruction.IntegerPush)
                    {
                        var push = _instructions[below];
                        target = new FalloutScriptExpression(FalloutScriptExpressionKind.Integer, push.Word,
                            push.Operand ?? 0, [], null, below, below);
                    }

                    return true;
                }

            default:
                return false;
        }
    }

    /// <summary>
    ///     The values the instruction at <paramref name="index" /> pops, by its table effect, in push order; null when
    ///     the instruction states no effect or they are not a straight run.
    /// </summary>
    /// <param name="index">An instruction index.</param>
    /// <returns>The arguments, or null.</returns>
    public IReadOnlyList<FalloutScriptExpression>? ReadArgumentsOf(int index)
    {
        if (index < 0 || index >= _instructions.Count || _table.Find(_instructions[index].Word) is not { } opcode)
        {
            return null;
        }

        return opcode.Pops is { } pops ? ReadArguments(index, pops) : null;
    }

    /// <summary>
    ///     The <paramref name="count" /> values on top of the stack when the instruction at <paramref name="index" />
    ///     runs, in push order (the first is the deepest); null when they are not a straight run.
    /// </summary>
    /// <param name="index">The consuming instruction's index.</param>
    /// <param name="count">How many values.</param>
    /// <returns>The expressions, or null.</returns>
    public IReadOnlyList<FalloutScriptExpression>? ReadArguments(int index, int count)
    {
        if (index < 0 || index > _instructions.Count || count < 0)
        {
            return null;
        }

        var low = Math.Max(0, index - MaximumScan);
        var budget = MaximumScan;
        var arguments = new FalloutScriptExpression[count];
        var start = index;
        for (var i = count - 1; i >= 0; i--)
        {
            var value = ReadValue(start - 1, low, ref budget);
            if (value is null)
            {
                return null;
            }

            arguments[i] = value;
            start = value.FirstIndex;
        }

        for (var q = start + 1; q <= index; q++)
        {
            if (_labels.Contains(q))
            {
                return null;
            }
        }

        return arguments;
    }

    /// <summary>
    ///     The procedure call that ends at the 8005 at <paramref name="index" />, its return-address prefix included,
    ///     or null when it is not a straight run (a dynamic call's index is an expression, not a literal).
    /// </summary>
    /// <param name="index">The 8005's index.</param>
    /// <returns>The call, or null.</returns>
    public FalloutScriptExpression? ReadCall(int index)
    {
        if (index < 0 || index >= _instructions.Count
                      || _instructions[index].Value != FalloutScriptOpcode.CallValue)
        {
            return null;
        }

        var budget = MaximumScan;
        var call = ReadValue(index, Math.Max(0, index - MaximumScan), ref budget);
        if (call is null)
        {
            return null;
        }

        for (var q = call.FirstIndex + 1; q <= index; q++)
        {
            if (_labels.Contains(q))
            {
                return null;
            }
        }

        return call;
    }

    private FalloutScriptExpression? ReadValue(int index, int low, ref int budget)
    {
        if (index < low || index >= _instructions.Count || budget <= 0)
        {
            return null;
        }

        budget--;
        var instruction = _instructions[index];
        var value = instruction.Value;
        if (value == FalloutScriptOpcode.PushValue)
        {
            var kind = instruction.Word switch
            {
                FalloutScriptInstruction.IntegerPush => FalloutScriptExpressionKind.Integer,
                FalloutScriptInstruction.StringPush => FalloutScriptExpressionKind.String,
                _ => FalloutScriptExpressionKind.Float
            };
            return new FalloutScriptExpression(kind, instruction.Word, instruction.Operand ?? 0, [], null, index,
                index);
        }

        if (value == FalloutScriptOpcode.CallValue)
        {
            return ReadCallValue(index, low, ref budget);
        }

        if (NotInExpressions.Contains(value) || _table.Find(instruction.Word) is not { } opcode
                                             || opcode.Pops is not { } pops || opcode.Pushes != 1)
        {
            return null;
        }

        var arguments = new FalloutScriptExpression[pops];
        var start = index;
        for (var i = pops - 1; i >= 0; i--)
        {
            var argument = ReadValue(start - 1, low, ref budget);
            if (argument is null)
            {
                return null;
            }

            arguments[i] = argument;
            start = argument.FirstIndex;
        }

        return new FalloutScriptExpression(FalloutScriptExpressionKind.Opcode, value, 0, arguments, null, start,
            index);
    }

    private FalloutScriptExpression? ReadCallValue(int index, int low, ref int budget)
    {
        var callee = ReadValue(index - 1, low, ref budget);
        if (callee is null)
        {
            return null;
        }

        var count = ReadValue(callee.FirstIndex - 1, low, ref budget);
        if (count is null || count.Kind != FalloutScriptExpressionKind.Integer || count.Operand > 32)
        {
            return null;
        }

        var arguments = new FalloutScriptExpression[count.Operand];
        var start = count.FirstIndex;
        for (var i = arguments.Length - 1; i >= 0; i--)
        {
            var argument = ReadValue(start - 1, low, ref budget);
            if (argument is null)
            {
                return null;
            }

            arguments[i] = argument;
            start = argument.FirstIndex;
        }

        // The caller's prefix: push the return address, then 800D moves it to the return stack.
        if (start - 2 < low || _instructions[start - 1].Value != FalloutScriptOpcode.DataToReturnValue
                            || _instructions[start - 2].Word != FalloutScriptInstruction.IntegerPush)
        {
            return null;
        }

        return new FalloutScriptExpression(FalloutScriptExpressionKind.ProcedureCall, FalloutScriptOpcode.CallValue, 0,
            arguments, callee, start - 2, index);
    }
}
