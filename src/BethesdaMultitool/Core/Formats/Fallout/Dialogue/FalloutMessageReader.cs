using System.Globalization;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;

namespace BethesdaMultitool.Core.Formats.Fallout.Dialogue;

/// <summary>
///     Builds the <see cref="FalloutMessageRef" /> of a line, an option or a float of one script: a string literal is
///     its own text; a constant (list, number) pair takes its text by the list rule when the script is LISTED and
///     never otherwise; a constant <c>random(a, b)</c> names each text that exists and each number the file lacks; a
///     script variable names the constants stored into it on the step's path before the row, else every constant the
///     script stores into it; a number plus a condition names n and n + 1; message_str and strings joined with + are
///     shown part by part; anything else is the expression.
/// </summary>
internal sealed class FalloutMessageReader
{
    /// <summary>The longest range whose numbers are looked up.</summary>
    public const int MaximumRange = 200;

    private const int RandomValue = 0x80B4;
    private const int AddValue = 0x8039;

    private readonly IReadOnlyDictionary<int, IReadOnlyList<int>> _storedConstants;
    private readonly Dictionary<(int List, int Number), string?> _texts = [];
    private readonly FalloutScriptFile _file;
    private readonly bool _listed;
    private readonly Func<int, FalloutMessageFile?> _messages;
    private readonly FalloutConditionWords _words;

    /// <summary>The reader of one script.</summary>
    /// <param name="file">The script.</param>
    /// <param name="listed">Whether SCRIPTS.LST names the script: an unlisted script never gets a text.</param>
    /// <param name="messages">The message file of a list number (the list rule), or null when none is shipped.</param>
    /// <param name="storedConstants">The constants the script stores into each script variable, in file order.</param>
    /// <param name="words">The script's words.</param>
    public FalloutMessageReader(
        FalloutScriptFile file, bool listed, Func<int, FalloutMessageFile?> messages,
        IReadOnlyDictionary<int, IReadOnlyList<int>> storedConstants, FalloutConditionWords words)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(messages);
        ArgumentNullException.ThrowIfNull(storedConstants);
        ArgumentNullException.ThrowIfNull(words);
        _file = file;
        _listed = listed;
        _messages = messages;
        _storedConstants = storedConstants;
        _words = words;
    }

    /// <summary>
    ///     A message's text by the list rule, its white space collapsed; null when unlisted or not found. Each (list,
    ///     number) is looked up and collapsed once per script (rows and the options under them ask again).
    /// </summary>
    /// <param name="list">The list number.</param>
    /// <param name="number">The message number.</param>
    /// <returns>The text, or null.</returns>
    public string? Find(int list, int number)
    {
        if (!_listed)
        {
            return null;
        }

        if (!_texts.TryGetValue((list, number), out var collapsed))
        {
            collapsed = _messages(list)?.Find(number) is { } text
                ? string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                : null;
            _texts[(list, number)] = collapsed;
        }

        return collapsed;
    }

    /// <summary>The reference of a (list, message) pair: a line's or an option's text.</summary>
    /// <param name="list">The list argument.</param>
    /// <param name="message">The message argument.</param>
    /// <param name="onPath">
    ///     The (variable, constant) stores the step's walk made before the row that can be on its path, in walk
    ///     order, each with the condition it stands under beyond the row's own (null when none).
    /// </param>
    /// <returns>The reference.</returns>
    public FalloutMessageRef Of(
        FalloutScriptExpression? list, FalloutScriptExpression? message,
        IReadOnlyList<(int Variable, int Value, string? Condition)> onPath)
    {
        ArgumentNullException.ThrowIfNull(onPath);
        if (message is { Kind: FalloutScriptExpressionKind.String })
        {
            return FalloutMessageRef.Bare(FalloutMessageRefKind.Text, StringText(message));
        }

        int? listNumber = list is not null && list.TryGetInteger(out var constantList) ? constantList : null;
        if (message is { Kind: FalloutScriptExpressionKind.Opcode, Value: FalloutScriptEvents.MessageStringValue }
            && message.Arguments.Count == 2 && message.Arguments[0].TryGetInteger(out var innerList)
            && message.Arguments[1].TryGetInteger(out _))
        {
            (listNumber, message) = (innerList, message.Arguments[1]);
        }

        if (listNumber is { } number && message is not null)
        {
            if (message.TryGetInteger(out var constant))
            {
                return Pair(number, constant);
            }

            if (Range(number, message) is { } range)
            {
                return range;
            }

            if (Variable(number, message, onPath) is { } variable)
            {
                return variable;
            }

            if (Condition(number, message) is { } condition)
            {
                return condition;
            }
        }

        if (message is not null && IsText(message))
        {
            return FalloutMessageRef.Bare(FalloutMessageRefKind.Parts, Parts(message));
        }

        return FalloutMessageRef.Bare(FalloutMessageRefKind.Expression,
            Format("Dialogue_Fallout_ListAndNumber", _words.Text(list), _words.Text(message)));
    }

    /// <summary>The reference of a float's text: message_str of a pair, a string, or parts.</summary>
    /// <param name="text">The text argument.</param>
    /// <param name="onPath">The stores the step's walk made before the row.</param>
    /// <returns>The reference.</returns>
    public FalloutMessageRef OfText(
        FalloutScriptExpression? text, IReadOnlyList<(int Variable, int Value, string? Condition)> onPath)
    {
        if (text is { Kind: FalloutScriptExpressionKind.Opcode, Value: FalloutScriptEvents.MessageStringValue }
            && text.Arguments.Count == 2)
        {
            return Of(text.Arguments[0], text.Arguments[1], onPath);
        }

        if (text is { Kind: FalloutScriptExpressionKind.String })
        {
            return FalloutMessageRef.Bare(FalloutMessageRefKind.Text, StringText(text));
        }

        return text is null
            ? FalloutMessageRef.Bare(FalloutMessageRefKind.Expression, "?")
            : FalloutMessageRef.Bare(FalloutMessageRefKind.Parts, Parts(text));
    }

    private FalloutMessageRef Pair(int list, int number)
    {
        if (!_listed)
        {
            return new FalloutMessageRef(FalloutMessageRefKind.Unlisted, list, [number], [null], [],
                Format("Dialogue_Fallout_ListAndNumber", list, number));
        }

        var text = Find(list, number);
        return text is null
            ? new FalloutMessageRef(FalloutMessageRefKind.NoSuchMessage, list, [number], [null], [],
                Format("Dialogue_Fallout_NoSuchMessage", list, number))
            : new FalloutMessageRef(FalloutMessageRefKind.Text, list, [number], [text], [], Quote(text));
    }

    private FalloutMessageRef? Range(int list, FalloutScriptExpression message)
    {
        if (message is not { Kind: FalloutScriptExpressionKind.Opcode, Value: RandomValue }
            || message.Arguments.Count != 2 || !message.Arguments[0].TryGetInteger(out var low)
            || !message.Arguments[1].TryGetInteger(out var high))
        {
            return null;
        }

        if (!_listed)
        {
            return new FalloutMessageRef(FalloutMessageRefKind.Unlisted, list, [], [], [],
                Format("Dialogue_Fallout_OneOfUnlisted", list, low, high));
        }

        var numbers = new List<int>();
        var texts = new List<string?>();
        var missing = new List<int>();
        for (var number = low; number <= Math.Min(high, low + MaximumRange); number++)
        {
            var text = Find(list, number);
            numbers.Add(number);
            texts.Add(text);
            if (text is null)
            {
                missing.Add(number);
            }
        }

        var words = Format("Dialogue_Fallout_OneOf", low, high,
            string.Join(" / ", texts.Where(t => t is not null).Select(t => Quote(t!))));
        if (missing.Count > 0)
        {
            words = Format("Dialogue_Fallout_RangeMissing", words,
                string.Join(", ", missing.Select(n => n.ToString(CultureInfo.InvariantCulture))));
        }

        return new FalloutMessageRef(FalloutMessageRefKind.Range, list, numbers, texts, missing, words);
    }

    private FalloutMessageRef? Variable(
        int list, FalloutScriptExpression message, IReadOnlyList<(int Variable, int Value, string? Condition)> onPath)
    {
        if (message is not { Kind: FalloutScriptExpressionKind.Opcode, Value: FalloutScriptEvents.FetchGlobalValue }
            || message.Arguments.Count != 1 || !message.Arguments[0].TryGetInteger(out var variable))
        {
            return null;
        }

        var conditions = new Dictionary<int, string?>();
        foreach (var store in onPath.Where(store => store.Variable == variable))
        {
            conditions.TryAdd(store.Value, store.Condition);
        }

        var values = conditions.Keys.ToList();
        var key = "Dialogue_Fallout_ScriptVariable_OnPath";
        if (values.Count == 0)
        {
            key = "Dialogue_Fallout_ScriptVariable_Stored";
            values = _storedConstants.TryGetValue(variable, out var stored) ? [.. stored.Distinct()] : [];
        }

        if (values.Count == 0)
        {
            return new FalloutMessageRef(FalloutMessageRefKind.Variable, list, [], [], [],
                Format("Dialogue_Fallout_ScriptVariable_None", list, variable));
        }

        var texts = values.Select(value => Find(list, value)).ToList();
        var parts = values.Select((value, i) => Conditioned(texts[i] is { } text
            ? Format("Dialogue_Fallout_NumberAndText", value, Quote(text))
            : Format("Dialogue_Fallout_Number", value), conditions.GetValueOrDefault(value)));
        return new FalloutMessageRef(FalloutMessageRefKind.Variable, list, values, texts, [],
            Format(key, variable, parts.Aggregate((left, right) => Format("Dialogue_Fallout_Or", left, right))));
    }

    private string Conditioned(string part, string? condition)
    {
        return condition is null ? part : Format("Dialogue_Fallout_StoredWhen", part, condition);
    }

    private FalloutMessageRef? Condition(int list, FalloutScriptExpression message)
    {
        if (message is not { Kind: FalloutScriptExpressionKind.Opcode, Value: AddValue }
            || message.Arguments.Count != 2 || !message.Arguments[0].TryGetInteger(out var number)
            || message.Arguments[1] is not
            {
                Kind: FalloutScriptExpressionKind.Opcode,
                Value: (>= 0x8033 and <= 0x8038) or 0x803E or 0x803F or 0x8045
            })
        {
            return null;
        }

        var first = Find(list, number);
        var second = Find(list, number + 1);
        var words = first is null && second is null
            ? Format("Dialogue_Fallout_ByCondition", number, number + 1)
            : Format("Dialogue_Fallout_ByConditionTexts", number, number + 1,
                first is null ? Format("Dialogue_Fallout_Number", number) : Quote(first),
                second is null ? Format("Dialogue_Fallout_Number", number + 1) : Quote(second));
        return new FalloutMessageRef(FalloutMessageRefKind.Condition, list, [number, number + 1], [first, second], [],
            words);
    }

    /// <summary>A text-valued expression: message_str, a string, or a sum holding one of them.</summary>
    private static bool IsText(FalloutScriptExpression expression)
    {
        var stack = new Stack<FalloutScriptExpression>();
        stack.Push(expression);
        var budget = 100;
        while (stack.Count > 0 && budget-- > 0)
        {
            var node = stack.Pop();
            if (node.Kind == FalloutScriptExpressionKind.String
                || node is { Kind: FalloutScriptExpressionKind.Opcode, Value: FalloutScriptEvents.MessageStringValue })
            {
                return true;
            }

            if (node is { Kind: FalloutScriptExpressionKind.Opcode, Value: AddValue, Arguments.Count: 2 })
            {
                stack.Push(node.Arguments[0]);
                stack.Push(node.Arguments[1]);
            }
        }

        return false;
    }

    private string Parts(FalloutScriptExpression expression)
    {
        var parts = new List<string>();
        var stack = new Stack<FalloutScriptExpression>();
        stack.Push(expression);
        var budget = 100;
        while (stack.Count > 0 && budget-- > 0)
        {
            var node = stack.Pop();
            if (node is { Kind: FalloutScriptExpressionKind.Opcode, Value: AddValue, Arguments.Count: 2 })
            {
                stack.Push(node.Arguments[1]);
                stack.Push(node.Arguments[0]);
                continue;
            }

            if (node is { Kind: FalloutScriptExpressionKind.Opcode, Value: FalloutScriptEvents.MessageStringValue }
                && node.Arguments.Count == 2 && node.Arguments[0].TryGetInteger(out var list)
                && node.Arguments[1].TryGetInteger(out var number))
            {
                parts.Add(Pair(list, number).Words);
                continue;
            }

            parts.Add(node.Kind == FalloutScriptExpressionKind.String
                ? StringText(node)
                : "[" + _words.Text(node) + "]");
        }

        return string.Join(" + ", parts);
    }

    private string StringText(FalloutScriptExpression literal)
    {
        return _file.Strings.Find(literal.Operand) is { } text
            ? Quote(string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)))
            : _words.Text(literal);
    }

    private static string Quote(string text)
    {
        return "\"" + text + "\"";
    }

    private string Format(string key, params object?[] arguments)
    {
        return _words.Strings.Format(key, arguments);
    }
}
