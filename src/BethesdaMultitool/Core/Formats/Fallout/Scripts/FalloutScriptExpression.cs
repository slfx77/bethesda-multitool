using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Fallout.Scripts;

/// <summary>
///     The expression that produced one value of a Fallout script, as <see cref="FalloutScriptExpressionReader" />
///     finds it by counting stack effects backward inside a straight run: a literal, an opcode over its arguments, or
///     a procedure call. Nothing is evaluated: a computed value stays the expression it is.
/// </summary>
/// <param name="Kind">What the node is.</param>
/// <param name="Value">The push word of a literal; the opcode value of an opcode or a call (0x8005).</param>
/// <param name="Operand">A literal's u32 operand; 0 for the other kinds.</param>
/// <param name="Arguments">An opcode's or a call's arguments in push order; empty for a literal.</param>
/// <param name="Callee">A call's procedure-index expression; null for the other kinds.</param>
/// <param name="FirstIndex">The index of the expression's first instruction.</param>
/// <param name="LastIndex">The index of its last instruction (the one that leaves the value).</param>
internal sealed record FalloutScriptExpression(
    FalloutScriptExpressionKind Kind,
    int Value,
    uint Operand,
    IReadOnlyList<FalloutScriptExpression> Arguments,
    FalloutScriptExpression? Callee,
    int FirstIndex,
    int LastIndex)
{
    /// <summary>The most characters <see cref="Describe" /> writes before it cuts the text.</summary>
    public const int MaximumDescribedLength = 240;

    /// <summary>0x8046, negate.</summary>
    public const int NegateValue = 0x8046;

    /// <summary>A value the stack did not hold, written "?".</summary>
    /// <param name="index">The index of the instruction that needed it.</param>
    /// <returns>The placeholder.</returns>
    public static FalloutScriptExpression MissingAt(int index)
    {
        return new FalloutScriptExpression(FalloutScriptExpressionKind.Missing, 0, 0, [], null, index, index);
    }

    private static readonly Dictionary<int, string> Infix = new()
    {
        [0x8033] = "==",
        [0x8034] = "!=",
        [0x8035] = "<=",
        [0x8036] = ">=",
        [0x8037] = "<",
        [0x8038] = ">",
        [0x8039] = "+",
        [0x803A] = "-",
        [0x803B] = "*",
        [0x803C] = "/",
        [0x803D] = "%",
        [0x803E] = "and",
        [0x803F] = "or",
        [0x8040] = "&",
        [0x8041] = "|",
        [0x8042] = "^"
    };

    /// <summary>
    ///     Whether an argument is a NAME operand: the last argument of 0x8014 to 0x8017 when it is a 9001 push, an
    ///     offset into the identifier table (written bare: <c>Killian_barter_var</c>); every other 9001 operand is a
    ///     string-table offset.
    /// </summary>
    /// <param name="opcode">The consuming opcode's value.</param>
    /// <param name="position">The argument's place, in push order.</param>
    /// <param name="count">How many arguments the opcode takes.</param>
    /// <param name="argument">The argument.</param>
    /// <returns>True for a name.</returns>
    public static bool IsNameArgument(int opcode, int position, int count, FalloutScriptExpression argument)
    {
        ArgumentNullException.ThrowIfNull(argument);
        return opcode is >= 0x8014 and <= 0x8017 && position == count - 1
                                                 && argument.Kind == FalloutScriptExpressionKind.String;
    }

    /// <summary>
    ///     The integer this expression is when it is a constant: an integer literal, or a negated one (the compiler
    ///     writes -1 as push 1, negate).
    /// </summary>
    /// <param name="value">The constant.</param>
    /// <returns>True for a constant.</returns>
    public bool TryGetInteger(out int value)
    {
        switch (Kind)
        {
            case FalloutScriptExpressionKind.Integer:
                value = unchecked((int)Operand);
                return true;
            case FalloutScriptExpressionKind.Opcode
                when Value == NegateValue && Arguments.Count == 1 && Arguments[0].TryGetInteger(out var inner):
                value = unchecked(-inner);
                return true;
            default:
                value = 0;
                return false;
        }
    }

    /// <summary>
    ///     The expression as text: comparisons and arithmetic infix, other opcodes as calls by their table name,
    ///     procedure calls by the procedure's name, strings quoted; cut at <see cref="MaximumDescribedLength" />.
    /// </summary>
    /// <param name="file">The script, for names and strings.</param>
    /// <returns>The text.</returns>
    public string Describe(FalloutScriptFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        var builder = new StringBuilder();
        Append(builder, file);
        return builder.Length <= MaximumDescribedLength
            ? builder.ToString()
            : string.Concat(builder.ToString(0, MaximumDescribedLength - 3), "...");
    }

    private void Append(StringBuilder builder, FalloutScriptFile file)
    {
        if (builder.Length > MaximumDescribedLength)
        {
            return;
        }

        switch (Kind)
        {
            case FalloutScriptExpressionKind.Integer:
                builder.Append(unchecked((int)Operand).ToString(CultureInfo.InvariantCulture));
                return;
            case FalloutScriptExpressionKind.Float:
                builder.Append(BitConverter.UInt32BitsToSingle(Operand).ToString("R", CultureInfo.InvariantCulture));
                return;
            case FalloutScriptExpressionKind.String:
                AppendString(builder, file);
                return;
            case FalloutScriptExpressionKind.ProcedureCall:
                AppendCall(builder, file);
                return;
            case FalloutScriptExpressionKind.Missing:
                builder.Append('?');
                return;
            default:
                AppendOpcode(builder, file);
                return;
        }
    }

    private void AppendString(StringBuilder builder, FalloutScriptFile file)
    {
        var text = file.Strings.Find(Operand);
        if (text is null)
        {
            builder.Append(CultureInfo.InvariantCulture, $"string 0x{Operand:X} (no such entry)");
            return;
        }

        builder.Append('"').Append(text).Append('"');
    }

    private void AppendCall(StringBuilder builder, FalloutScriptFile file)
    {
        if (Callee is not null && Callee.TryGetInteger(out var index))
        {
            builder.Append(file.ProcedureName(index));
        }
        else
        {
            builder.Append("call(");
            Callee?.Append(builder, file);
            builder.Append(')');
        }

        AppendArguments(builder, file);
    }

    private void AppendOpcode(StringBuilder builder, FalloutScriptFile file)
    {
        if (TryGetInteger(out var constant))
        {
            builder.Append(constant.ToString(CultureInfo.InvariantCulture));
            return;
        }

        if (Arguments.Count == 2 && Infix.TryGetValue(Value, out var symbol))
        {
            builder.Append('(');
            Arguments[0].Append(builder, file);
            builder.Append(' ').Append(symbol).Append(' ');
            Arguments[1].Append(builder, file);
            builder.Append(')');
            return;
        }

        var name = file.OpcodeTable.DisplayName(Value);
        if (Arguments.Count == 1 && Value is 0x8045 or NegateValue or 0x8043)
        {
            builder.Append(Value switch
            {
                0x8045 => "not ",
                NegateValue => "-",
                _ => "~"
            });
            Arguments[0].Append(builder, file);
            return;
        }

        builder.Append(name);
        if (Arguments.Count > 0)
        {
            AppendArguments(builder, file); // a value without arguments (self_obj, dude_obj) reads as its name
        }
    }

    private void AppendArguments(StringBuilder builder, FalloutScriptFile file)
    {
        builder.Append('(');
        for (var i = 0; i < Arguments.Count; i++)
        {
            if (i > 0)
            {
                builder.Append(", ");
            }

            if (IsNameArgument(Value, i, Arguments.Count, Arguments[i]))
            {
                builder.Append(file.Identifiers.Find(Arguments[i].Operand) ?? "(no such name)");
                continue;
            }

            Arguments[i].Append(builder, file);
        }

        builder.Append(')');
    }
}
