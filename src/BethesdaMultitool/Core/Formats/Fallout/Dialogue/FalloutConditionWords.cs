using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.Formats.Fallout.Dialogue;

/// <summary>
///     A script's expressions in words (DESIGN-F12 section 3): a NAMED value in the game's own names
///     (<see cref="FalloutScriptNames" />: "Intelligence", "GIZMO_DEAD", "got_Gizmo"; "local 4", "script variable 34"
///     where the files name nothing; "speaker's" for <c>self_obj</c>, nothing for <c>dude_obj</c>), a comparison with
///     <c>==</c> as "is" and <c>!=</c> as "is not" (Gender 0 and 1 as <c>EDITOR.MSG</c> 645 and 646), the other
///     comparisons bare, arithmetic and and / or in brackets, any other opcode by its table name over its arguments.
///     Nothing is evaluated. A guard's SHORT form is its innermost condition: a named value compared with a constant,
///     the first term of an and / or, "a value the script computed earlier" for a condition that reads a procedure
///     variable, else "a computed condition".
/// </summary>
internal sealed class FalloutConditionWords
{
    /// <summary>The deepest expression written in full; below it, "...".</summary>
    public const int MaximumDepth = 30;

    private const int FetchProcedureVariableValue = 0x8032;
    private const int EqualValue = 0x8033;
    private const int NotEqualValue = 0x8034;
    private const int AndValue = 0x803E;
    private const int OrValue = 0x803F;
    private const int BitwiseNotValue = 0x8043;
    private const int NotValue = 0x8045;
    private const int NegateValue = 0x8046;
    private const int LocalValue = 0x80C1;
    private const int MapVariableValue = 0x80C3;
    private const int GlobalValue = 0x80C5;
    private const int StatValue = 0x80CA;
    private const int SkillValue = 0x80AA;
    private const int FetchExternalValue = 0x8014;

    private static readonly Dictionary<int, string> Symbols = new()
    {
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

    private readonly FalloutScriptFile _file;
    private readonly IReadOnlyList<string> _maps;
    private readonly FalloutScriptNames _names;
    private readonly IStringCatalog _strings;

    /// <summary>The words of one script.</summary>
    /// <param name="file">The script.</param>
    /// <param name="names">The names from the game's files.</param>
    /// <param name="maps">The maps that place the script (for map variable names); empty when not known.</param>
    /// <param name="strings">The catalog of the words.</param>
    public FalloutConditionWords(
        FalloutScriptFile file, FalloutScriptNames names, IReadOnlyList<string> maps, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(maps);
        ArgumentNullException.ThrowIfNull(strings);
        _file = file;
        _names = names;
        _maps = maps;
        _strings = strings;
    }

    /// <summary>The catalog the words come from.</summary>
    public IStringCatalog Strings => _strings;

    /// <summary>An expression in words; "?" for a value the stack did not hold.</summary>
    /// <param name="expression">The expression, or null when it was not built.</param>
    /// <returns>The words.</returns>
    public string Text(FalloutScriptExpression? expression)
    {
        return expression is null ? "?" : Text(expression, 0);
    }

    /// <summary>
    ///     The words of a NAMED value: a game global, a local, a map variable, a script variable, an exported
    ///     variable, a stat or a skill of the player or the speaker; null for anything else.
    /// </summary>
    /// <param name="expression">The expression.</param>
    /// <returns>The words, or null.</returns>
    public string? Named(FalloutScriptExpression? expression)
    {
        if (expression is not { Kind: FalloutScriptExpressionKind.Opcode } || expression.Arguments.Count == 0)
        {
            return null;
        }

        var arguments = expression.Arguments;
        var hasNumber = arguments[0].TryGetInteger(out var number);
        return expression.Value switch
        {
            GlobalValue when hasNumber =>
                _names.GlobalName(number) ?? Word("Dialogue_Fallout_Term_GlobalVariable", number),
            LocalValue when hasNumber => Word("Dialogue_Fallout_Term_Local", number),
            MapVariableValue when hasNumber => (_maps.Count > 0 ? _names.MapVariableName(number, _maps) : null)
                                               ?? Word("Dialogue_Fallout_Term_MapVariable", number),
            FalloutScriptEvents.FetchGlobalValue when hasNumber => Word("Dialogue_Fallout_Term_ScriptVariable", number),
            FetchExternalValue when arguments[0].Kind == FalloutScriptExpressionKind.String =>
                _file.Identifiers.Find(arguments[0].Operand) ?? _strings.GetString("Dialogue_Fallout_Term_NoSuchName"),
            StatValue or SkillValue when arguments.Count == 2 => StatOrSkill(expression.Value, arguments),
            _ => null
        };
    }

    /// <summary>A guard's condition with its side, in full and in its short form.</summary>
    /// <param name="condition">The <c>if</c>'s condition, or null when it was not built.</param>
    /// <param name="side">The side that holds the row.</param>
    /// <returns>The term.</returns>
    public FalloutDialogueTerm Guard(FalloutScriptExpression? condition, FalloutScriptGuardSide side)
    {
        var then = side == FalloutScriptGuardSide.Then;
        var text = then ? Text(condition) : Negated(condition);
        if (condition is null)
        {
            return new FalloutDialogueTerm(text, _strings.GetString("Dialogue_Fallout_Computed"), 0);
        }

        if (ReadsProcedureVariable(condition, 0))
        {
            return new FalloutDialogueTerm(text, _strings.GetString("Dialogue_Fallout_ComputedEarlier"), 0);
        }

        if (IsSimple(condition))
        {
            return new FalloutDialogueTerm(text, text, 0);
        }

        if (condition is { Kind: FalloutScriptExpressionKind.Opcode, Value: AndValue or OrValue, Arguments.Count: 2 })
        {
            var leaves = Leaves(condition);
            if (IsSimple(leaves[0]))
            {
                var first = Text(leaves[0]);
                var shown = then ? first : _strings.Format("Dialogue_Fallout_Term_NotFirst", first);
                return new FalloutDialogueTerm(text, shown, leaves.Count - 1);
            }
        }

        return new FalloutDialogueTerm(text, _strings.GetString("Dialogue_Fallout_Computed"), 0);
    }

    /// <summary>Whether an expression holds a constant: a literal or a negated literal.</summary>
    /// <param name="expression">The expression.</param>
    /// <returns>True for a constant.</returns>
    public static bool IsConstant(FalloutScriptExpression? expression)
    {
        return expression is not null && expression.TryGetInteger(out _);
    }

    private string Negated(FalloutScriptExpression? condition)
    {
        if (condition is { Kind: FalloutScriptExpressionKind.Opcode, Value: EqualValue or NotEqualValue }
            && condition.Arguments.Count == 2)
        {
            return Compare(condition.Value == EqualValue ? NotEqualValue : EqualValue, condition.Arguments, 0);
        }

        return _strings.Format("Dialogue_Fallout_Term_Not", Text(condition));
    }

    private bool IsSimple(FalloutScriptExpression expression)
    {
        if (expression is { Kind: FalloutScriptExpressionKind.Opcode, Value: >= EqualValue and <= 0x8038 }
            && expression.Arguments.Count == 2)
        {
            var (left, right) = (expression.Arguments[0], expression.Arguments[1]);
            return (Named(left) is not null && IsConstant(right)) || (Named(right) is not null && IsConstant(left));
        }

        return Named(expression) is not null;
    }

    private static List<FalloutScriptExpression> Leaves(FalloutScriptExpression condition)
    {
        var leaves = new List<FalloutScriptExpression>();
        var stack = new Stack<FalloutScriptExpression>();
        stack.Push(condition);
        var budget = 200;
        while (stack.Count > 0 && budget-- > 0)
        {
            var node = stack.Pop();
            if (node is { Kind: FalloutScriptExpressionKind.Opcode, Value: AndValue or OrValue, Arguments.Count: 2 })
            {
                stack.Push(node.Arguments[1]);
                stack.Push(node.Arguments[0]);
            }
            else
            {
                leaves.Add(node);
            }
        }

        return leaves;
    }

    private static bool ReadsProcedureVariable(FalloutScriptExpression expression, int depth)
    {
        if (depth > MaximumDepth + 10)
        {
            return false;
        }

        if (expression.Kind == FalloutScriptExpressionKind.Opcode && expression.Value == FetchProcedureVariableValue)
        {
            return true;
        }

        return expression.Kind is FalloutScriptExpressionKind.Opcode or FalloutScriptExpressionKind.ProcedureCall
               && expression.Arguments.Any(argument => ReadsProcedureVariable(argument, depth + 1));
    }

    private string Text(FalloutScriptExpression expression, int depth)
    {
        if (depth > MaximumDepth)
        {
            return "...";
        }

        switch (expression.Kind)
        {
            case FalloutScriptExpressionKind.Integer:
                return unchecked((int)expression.Operand).ToString(CultureInfo.InvariantCulture);
            case FalloutScriptExpressionKind.Float:
                return BitConverter.UInt32BitsToSingle(expression.Operand).ToString("G6", CultureInfo.InvariantCulture);
            case FalloutScriptExpressionKind.String:
                return _file.Strings.Find(expression.Operand) is { } text
                    ? "\"" + text + "\""
                    : _strings.Format("Dialogue_Fallout_Term_NoSuchString", expression.Operand);
            case FalloutScriptExpressionKind.Missing:
                return "?";
            case FalloutScriptExpressionKind.ProcedureCall:
                return CallText(expression, depth);
            default:
                return OpcodeText(expression, depth);
        }
    }

    private string CallText(FalloutScriptExpression expression, int depth)
    {
        var name = expression.Callee is { } callee && callee.TryGetInteger(out var index)
            ? _file.ProcedureName(index)
            : "call(" + TextOrMissing(expression.Callee, depth + 1) + ")";
        return name + "(" + string.Join(", ", expression.Arguments.Select(a => Text(a, depth + 1))) + ")";
    }

    private string TextOrMissing(FalloutScriptExpression? expression, int depth)
    {
        return expression is null ? "?" : Text(expression, depth);
    }

    private string OpcodeText(FalloutScriptExpression expression, int depth)
    {
        if (expression.TryGetInteger(out var constant))
        {
            return constant.ToString(CultureInfo.InvariantCulture);
        }

        if (Named(expression) is { } named)
        {
            return named;
        }

        var arguments = expression.Arguments;
        switch (expression.Value)
        {
            case FetchProcedureVariableValue:
                return _strings.GetString("Dialogue_Fallout_ComputedEarlier");
            case EqualValue or NotEqualValue when arguments.Count == 2:
                return Compare(expression.Value, arguments, depth);
            case NotValue when arguments.Count == 1:
                return _strings.Format("Dialogue_Fallout_Term_NotValue", Operand(arguments[0], depth));
            case BitwiseNotValue when arguments.Count == 1:
                return "~" + Text(arguments[0], depth + 1);
            case NegateValue when arguments.Count == 1:
                return "-" + Text(arguments[0], depth + 1);
        }

        if (arguments.Count == 2 && Symbols.TryGetValue(expression.Value, out var symbol))
        {
            var logical = expression.Value is AndValue or OrValue;
            var infix = (logical ? Text(arguments[0], depth + 1) : Operand(arguments[0], depth)) + " " + symbol + " "
                        + (logical ? Text(arguments[1], depth + 1) : Operand(arguments[1], depth));
            return expression.Value is >= 0x8035 and <= 0x8038 ? infix : "(" + infix + ")";
        }

        var name = _file.OpcodeTable.DisplayName(expression.Value);
        if (arguments.Count == 0)
        {
            return name;
        }

        var builder = new StringBuilder(name).Append('(');
        for (var i = 0; i < arguments.Count; i++)
        {
            builder.Append(i > 0 ? ", " : string.Empty).Append(Text(arguments[i], depth + 1));
        }

        return builder.Append(')').ToString();
    }

    private string Compare(int value, IReadOnlyList<FalloutScriptExpression> arguments, int depth)
    {
        var key = value == EqualValue ? "Dialogue_Fallout_Term_Is" : "Dialogue_Fallout_Term_IsNot";
        if (IsGender(arguments[0]) && arguments[1].TryGetInteger(out var gender) && gender is 0 or 1)
        {
            var word = (gender == 0 ? _names.Male : _names.Female)!.ToLowerInvariant();
            return _strings.Format(key, Named(arguments[0]), word);
        }

        return _strings.Format(key, Operand(arguments[0], depth), Operand(arguments[1], depth));
    }

    /// <summary>An operand of a comparison, of arithmetic or of not: a comparison inside it is bracketed.</summary>
    private string Operand(FalloutScriptExpression operand, int depth)
    {
        var text = Text(operand, depth + 1);
        return operand is { Kind: FalloutScriptExpressionKind.Opcode, Value: >= EqualValue and <= 0x8038 }
               && operand.Arguments.Count == 2 && !operand.TryGetInteger(out _)
            ? "(" + text + ")"
            : text;
    }

    private bool IsGender(FalloutScriptExpression expression)
    {
        return _names.Male is not null && _names.Female is not null
                                       && expression is { Kind: FalloutScriptExpressionKind.Opcode, Value: StatValue }
                                       && expression.Arguments.Count == 2
                                       && expression.Arguments[1].TryGetInteger(out var stat)
                                       && stat == FalloutScriptNames.GenderStat
                                       && IsPlayerOrSpeaker(expression.Arguments[0]);
    }

    private static bool IsPlayerOrSpeaker(FalloutScriptExpression expression)
    {
        return expression is
        {
            Kind: FalloutScriptExpressionKind.Opcode,
            Value: FalloutScriptEvents.SelfValue or FalloutScriptEvents.DudeValue,
            Arguments.Count: 0
        };
    }

    private string? StatOrSkill(int value, IReadOnlyList<FalloutScriptExpression> arguments)
    {
        if (!IsPlayerOrSpeaker(arguments[0]) || !arguments[1].TryGetInteger(out var number))
        {
            return null;
        }

        var name = value == StatValue
            ? _names.StatName(number) ?? Word("Dialogue_Fallout_Term_Stat", number)
            : _names.SkillName(number) ?? Word("Dialogue_Fallout_Term_Skill", number);
        return arguments[0].Value == FalloutScriptEvents.DudeValue
            ? name
            : _strings.Format("Dialogue_Fallout_Term_Speakers", name);
    }

    private string Word(string key, int number)
    {
        return _strings.Format(key, number.ToString(CultureInfo.InvariantCulture));
    }
}
