// Runtime condition expression parser and evaluator for nif.xml
// Handles expressions like: "Has Vertices", "Num Vertices > 0", "((Data Flags #BITAND# 63) != 0)"
// These conditions depend on field values read at runtime, not just version info

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Nif.Conditions;

/// <summary>
///     Parses and evaluates nif.xml runtime condition expressions.
///     These conditions depend on field values read during parsing.
///     Grammar:
///     expr     -> or_expr
///     or_expr  -> and_expr (('#OR#' | '||') and_expr)*
///     and_expr -> compare (('#AND#' | '&amp;&amp;') compare)*
///     compare  -> '(' expr ')' | '!' compare | field_expr
///     field_expr -> value ((op value) | empty)
///     value    -> '(' bitop_expr ')' | field_name | number
///     bitop_expr -> value ('#BITAND#' | '#BITOR#') value
///     op       -> '#GT#' | '#GTE#' | '#LT#' | '#LTE#' | '#EQ#' | '#NEQ#' | '!=' | '==' | etc.
///     The strict compile (<see cref="TryCompileStrict" />) alone also reads, inside a value, a right shift
///     '#RSH#' below the bitwise operators and a division ('/' or '#DIV#') below that (cut-2 package K5: the
///     <c>arg="Vertex Desc #RSH# 44"</c> of every BSVertexData field and the <c>length="Data Size / Vertex Size"</c> of
///     the Skyrim SE NiSkinPartition), so a field name stops at '/' there; the fail-open evaluators keep their grammar.
///     Since cut-2 package K6 the strict compile also reads nif.xml's float constants '#FLT_MAX#' and '#FLT_INF#' on the
///     right of a comparison with one field, compared as float32 (the BS 130 BSLightingShaderProperty's
///     <c>cond="(Rimlight Power #GTE# #FLT_MAX#) #AND# (Rimlight Power #LT# #FLT_INF#)"</c>). Since cut-2 package K7 it
///     also reads a field name prefixed with '$' as that string field's presence (<see cref="StringPresenceNode" />:
///     1 when it holds a non-empty string), the BS 155 shaders' <c>cond="!$Name"</c>.
/// </summary>
public sealed class NifConditionExpr
{
    /// <summary>nif.xml's condexpr token for float32 max (3.402823466e+38), a strict-grammar float constant.</summary>
    internal const string FloatMaxToken = "#FLT_MAX#";

    /// <summary>nif.xml's condexpr token for +infinity, a float constant of the strict grammar.</summary>
    internal const string FloatInfinityToken = "#FLT_INF#";

    // Static caches for compiled expressions - expressions are constant strings from nif.xml
    private static readonly ConcurrentDictionary<string, Func<IReadOnlyDictionary<string, object>, bool>>
        ConditionCache = new();

    private static readonly ConcurrentDictionary<string, Func<IReadOnlyDictionary<string, object>, long>> ValueCache =
        new();

    private readonly bool _arithmetic;
    private readonly string _expression;
    private int _pos;

    private NifConditionExpr(string expression, bool arithmetic = false)
    {
        _expression = expression.Trim();
        _arithmetic = arithmetic;
        _pos = 0;
    }

    /// <summary>
    ///     Evaluates a condition expression against field values.
    /// </summary>
    public static bool Evaluate(string? expression, IReadOnlyDictionary<string, object> fieldValues)
    {
        if (string.IsNullOrWhiteSpace(expression))
        {
            return true; // No condition = always include
        }

        // Use cached compiled expression or compile and cache
        var evaluator = ConditionCache.GetOrAdd(expression, static expr =>
        {
            try
            {
                var parser = new NifConditionExpr(expr);
                var ast = parser.ParseExpr();
                return ctx => ast.Eval(ctx);
            }
            catch
            {
                // On parse error, return a function that always returns true (conservative)
                return _ => true;
            }
        });

        return evaluator(fieldValues);
    }

    /// <summary>
    ///     Evaluates a value expression and returns a numeric result.
    ///     Used for evaluating arg expressions like "1" or "#ARG#".
    /// </summary>
    public static long EvaluateValue(string? expression, IReadOnlyDictionary<string, object> fieldValues)
    {
        if (string.IsNullOrWhiteSpace(expression))
        {
            return 0;
        }

        // Use cached compiled expression or compile and cache
        var evaluator = ValueCache.GetOrAdd(expression, static expr =>
        {
            try
            {
                var parser = new NifConditionExpr(expr);
                var valueAst = parser.ParseValueExpr();
                return ctx => valueAst.Eval(ctx);
            }
            catch
            {
                // On parse error, return 0
                return _ => 0;
            }
        });

        return evaluator(fieldValues);
    }

    /// <summary>
    ///     Pre-parses an expression into an evaluatable form for repeated use.
    /// </summary>
    public static Func<IReadOnlyDictionary<string, object>, bool> Compile(string? expression)
    {
        if (string.IsNullOrWhiteSpace(expression))
        {
            return _ => true;
        }

        try
        {
            var parser = new NifConditionExpr(expression);
            var ast = parser.ParseExpr();
            return ctx => ast.Eval(ctx);
        }
        catch
        {
            return _ => true;
        }
    }

    /// <summary>
    ///     Strict compile for the non-mutating NIF block decoder (<c>Nif/Decoding</c>). Additive: <see cref="Evaluate" />,
    ///     <see cref="EvaluateValue" /> and <see cref="Compile" /> keep failing open for the converter. This method instead
    ///     returns false with a reason when the expression does not parse, when the parser stops before the end of the
    ///     text (for example at an operator this grammar does not know, such as <c>#MUL#</c>, which the fail-open path
    ///     silently drops together with everything after it), or when it uses a <c>#TOKEN#</c> other than <c>#ARG#</c>
    ///     (the fail-open path reads any such token as a field worth 0). Cut-2 package K5: this grammar alone also reads
    ///     '#RSH#' (an unsigned right shift) and '/' or '#DIV#' (an integer division) inside a value expression; '#MUL#'
    ///     stays unsupported. Cut-2 package K6: it also reads '#FLT_MAX#' and '#FLT_INF#' on the right of a comparison
    ///     whose left side is one field name, as a float32 comparison (<see cref="FloatCompareCondNode" />); anywhere else
    ///     such a token is still a name a field expression cannot evaluate. Cut-2 package K7: it also reads a field name
    ///     that starts with '$' (nif.xml's <c>$Name</c>) as the presence of that string field, 1 or 0
    ///     (<see cref="StringPresenceNode" />); the fail-open evaluators keep reading such a name as a missing field.
    /// </summary>
    /// <param name="expression">The nif.xml attribute text.</param>
    /// <param name="kind">Whether to parse a boolean condition or an integer value.</param>
    /// <param name="compiled">The compiled expression and the names it references, on success.</param>
    /// <param name="error">Why the expression was rejected, on failure.</param>
    internal static bool TryCompileStrict(
        string? expression,
        NifStrictExpressionKind kind,
        [NotNullWhen(true)] out NifStrictExpression? compiled,
        [NotNullWhen(false)] out string? error)
    {
        compiled = null;
        if (string.IsNullOrWhiteSpace(expression))
        {
            error = "The expression is empty.";
            return false;
        }

        var parser = new NifConditionExpr(expression, arithmetic: true);
        ICondNode? condition = null;
        IValueNode? value = null;
        try
        {
            if (kind == NifStrictExpressionKind.Condition)
            {
                condition = parser.ParseExpr();
            }
            else
            {
                value = parser.ParseValueExpr();
            }

            parser.SkipWhitespace();
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException
                                       or IndexOutOfRangeException)
        {
            error = $"'{expression}' does not parse: {ex.Message}";
            return false;
        }

        if (parser._pos != parser._expression.Length)
        {
            error = $"'{expression}' stops parsing at '{parser._expression[parser._pos..]}' " +
                    "(an operator or token this grammar does not support).";
            return false;
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        condition?.GatherFields(names);
        value?.GatherFields(names);
        foreach (var name in names)
        {
            if (name.Length == 0)
            {
                error = $"'{expression}' contains an empty field name.";
                return false;
            }

            if (name.StartsWith('#') &&
                !string.Equals(name, NifStrictExpression.ArgumentToken, StringComparison.Ordinal))
            {
                error = $"'{expression}' uses the token {name}, which a field expression cannot evaluate.";
                return false;
            }
        }

        var ordered = names.Order(StringComparer.Ordinal).ToArray();
        compiled = new NifStrictExpression(expression, kind, condition, value, ordered);
        error = null;
        return true;
    }

    #region Lexer

    private void SkipWhitespace()
    {
        while (_pos < _expression.Length && char.IsWhiteSpace(_expression[_pos]))
        {
            _pos++;
        }
    }

    private bool Match(string s)
    {
        SkipWhitespace();
        if (_pos + s.Length <= _expression.Length &&
            _expression.AsSpan(_pos, s.Length).Equals(s.AsSpan(), StringComparison.OrdinalIgnoreCase))
        {
            _pos += s.Length;
            return true;
        }

        return false;
    }

    private bool Peek(char c)
    {
        SkipWhitespace();
        return _pos < _expression.Length && _expression[_pos] == c;
    }

    private bool PeekOperator()
    {
        SkipWhitespace();
        if (_pos >= _expression.Length)
        {
            return false;
        }

        // Check for multi-char operators
        var remaining = _expression.AsSpan(_pos);
        return remaining.StartsWith("#GT#", StringComparison.OrdinalIgnoreCase) ||
               remaining.StartsWith("#GTE#", StringComparison.OrdinalIgnoreCase) ||
               remaining.StartsWith("#LT#", StringComparison.OrdinalIgnoreCase) ||
               remaining.StartsWith("#LTE#", StringComparison.OrdinalIgnoreCase) ||
               remaining.StartsWith("#EQ#", StringComparison.OrdinalIgnoreCase) ||
               remaining.StartsWith("#NEQ#", StringComparison.OrdinalIgnoreCase) ||
               remaining.StartsWith("!=", StringComparison.Ordinal) ||
               remaining.StartsWith("==", StringComparison.Ordinal) ||
               remaining.StartsWith(">=", StringComparison.Ordinal) ||
               remaining.StartsWith("<=", StringComparison.Ordinal) ||
               _expression[_pos] == '>' ||
               _expression[_pos] == '<';
    }

    private void Expect(char c)
    {
        SkipWhitespace();
        if (_pos >= _expression.Length || _expression[_pos] != c)
        {
            throw new FormatException($"Expected '{c}' at position {_pos}");
        }

        _pos++;
    }

    private string ReadIdentifier()
    {
        SkipWhitespace();
        var start = _pos;

        // Field names can contain spaces and special characters
        // Read until we hit an operator, parenthesis, or end
        while (_pos < _expression.Length)
        {
            var c = _expression[_pos];

            // Stop at operators and special chars ('/' only in the strict grammar, where it divides)
            if (c == '(' || c == ')' || c == '!' || c == '#' ||
                c == '>' || c == '<' || c == '=' ||
                c == '&' || c == '|' || (_arithmetic && c == '/'))
            {
                break;
            }

            _pos++;
        }

        return _expression[start.._pos].Trim();
    }

    private bool TryReadNumber(out long value)
    {
        SkipWhitespace();
        var start = _pos;
        value = 0;

        if (_pos >= _expression.Length)
        {
            return false;
        }

        // Check for hex prefix
        if (_pos + 2 < _expression.Length &&
            _expression[_pos] == '0' &&
            (_expression[_pos + 1] == 'x' || _expression[_pos + 1] == 'X'))
        {
            _pos += 2;
            var hexStart = _pos;
            while (_pos < _expression.Length && IsHexDigit(_expression[_pos]))
            {
                _pos++;
            }

            if (_pos > hexStart)
            {
                value = long.Parse(_expression[hexStart.._pos], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                return true;
            }

            _pos = start;
            return false;
        }

        // Check for negative numbers
        var negative = false;
        if (_expression[_pos] == '-')
        {
            negative = true;
            _pos++;
        }

        // Decimal number
        var numStart = _pos;
        while (_pos < _expression.Length && char.IsDigit(_expression[_pos]))
        {
            _pos++;
        }

        if (_pos > numStart)
        {
            value = long.Parse(_expression[numStart.._pos], CultureInfo.InvariantCulture);
            if (negative)
            {
                value = -value;
            }

            return true;
        }

        _pos = start;
        return false;
    }

    private static bool IsHexDigit(char c)
    {
        return char.IsDigit(c) || c is >= 'a' and <= 'f' or >= 'A' and <= 'F';
    }

    #endregion

    #region Parser

    private ICondNode ParseExpr()
    {
        return ParseOrExpr();
    }

    private ICondNode ParseOrExpr()
    {
        var left = ParseAndExpr();

        while (Match("#OR#") || Match("||"))
        {
            var right = ParseAndExpr();
            left = new OrCondNode(left, right);
        }

        return left;
    }

    private ICondNode ParseAndExpr()
    {
        var left = ParseUnary();

        while (Match("#AND#") || Match("&&"))
        {
            var right = ParseUnary();
            left = new AndCondNode(left, right);
        }

        return left;
    }

    private ICondNode ParseUnary()
    {
        if (Match("!") || Match("#NOT#"))
        {
            return new NotCondNode(ParseUnary());
        }

        return ParsePrimary();
    }

    private ICondNode ParsePrimary()
    {
        SkipWhitespace();

        // Parenthesized expression - could be condition or value
        if (Peek('('))
        {
            // Save position to backtrack if needed
            var savedPos = _pos;

            // Try parsing as a value expression first (handles bitwise ops)
            try
            {
                var valueExpr = ParseValueExpr();

                // If followed by comparison operator, it's a value comparison
                if (PeekOperator())
                {
                    return Comparison(valueExpr, ReadOperator());
                }

                // Not followed by operator - could be boolean field in parens like "(Has Normals)"
                // or a parenthesized condition expression
                // If it's just a field, treat as boolean
                if (valueExpr is FieldNode)
                {
                    return new BoolCondNode(valueExpr);
                }

                // If it's a bitwise expression result, treat as boolean (non-zero = true)
                return new BoolCondNode(valueExpr);
            }
            catch
            {
                // Value parsing failed, try as condition expression
                _pos = savedPos;
                Expect('(');
                var expr = ParseExpr();
                Expect(')');

                // Check if this is followed by an operator (bit comparison result)
                if (PeekOperator())
                {
                    return Comparison(new WrappedNode(expr), ReadOperator());
                }

                return expr;
            }
        }

        // Simple field reference or comparison
        var left = ParseValueExpr();

        // Check for comparison operator
        if (PeekOperator())
        {
            return Comparison(left, ReadOperator());
        }

        // Boolean field: "Has Vertices" means fieldValue != 0
        return new BoolCondNode(left);
    }

    /// <summary>
    ///     The right side of a comparison: in the strict grammar alone a float constant (<c>#FLT_MAX#</c> or
    ///     <c>#FLT_INF#</c>, cut-2 package K6) compares a bare field as a float32 (<see cref="FloatCompareCondNode" />);
    ///     otherwise a value expression compared as an integer.
    /// </summary>
    /// <exception cref="FormatException">A float constant is compared with anything but one field name.</exception>
    private ICondNode Comparison(IValueNode left, ConditionCompareOp op)
    {
        if (!_arithmetic || !TryReadFloatConstant(out var constant))
        {
            return new CompareCondNode(left, op, ParseValueExpr());
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        left.GatherFields(names);
        if (left is not FieldNode || names.Count != 1)
        {
            throw new FormatException($"A float constant compares only with a field name, at position {_pos}.");
        }

        return new FloatCompareCondNode(names.First(), op, constant);
    }

    /// <summary>Reads a float constant token: <c>#FLT_MAX#</c> (float32 max) or <c>#FLT_INF#</c> (+infinity).</summary>
    private bool TryReadFloatConstant(out float value)
    {
        if (Match(FloatMaxToken))
        {
            value = float.MaxValue;
            return true;
        }

        if (Match(FloatInfinityToken))
        {
            value = float.PositiveInfinity;
            return true;
        }

        value = 0f;
        return false;
    }

    /// <summary>
    ///     Parse a value expression: handles bitwise OR (lowest precedence in values)
    /// </summary>
    private IValueNode ParseValueExpr()
    {
        var left = ParseBitAndExpr();

        while (Match("#BITOR#") || Match("|"))
        {
            var right = ParseBitAndExpr();
            left = new BitOrNode(left, right);
        }

        return left;
    }

    /// <summary>
    ///     Parse bitwise AND expression (higher precedence than OR)
    /// </summary>
    private IValueNode ParseBitAndExpr()
    {
        var left = ParseShiftExpr();

        while (Match("#BITAND#") || Match("&"))
        {
            var right = ParseShiftExpr();
            left = new BitAndNode(left, right);
        }

        return left;
    }

    /// <summary>
    ///     Parse an unsigned right shift (higher precedence than bitwise AND); the strict grammar only, so the fail-open
    ///     path still stops at '#RSH#' exactly as before.
    /// </summary>
    private IValueNode ParseShiftExpr()
    {
        var left = ParseDivideExpr();

        while (_arithmetic && Match("#RSH#"))
        {
            var right = ParseDivideExpr();
            left = new ShiftRightNode(left, right);
        }

        return left;
    }

    /// <summary>
    ///     Parse an integer division (higher precedence than the shift); the strict grammar only, where a field name
    ///     stops at '/'.
    /// </summary>
    private IValueNode ParseDivideExpr()
    {
        var left = ParseValueAtom();

        while (_arithmetic && (Match("#DIV#") || Match("/")))
        {
            var right = ParseValueAtom();
            left = new DivideNode(left, right);
        }

        return left;
    }

    /// <summary>
    ///     Parse atomic value: number, field name, or parenthesized value expression
    /// </summary>
    private IValueNode ParseValueAtom()
    {
        SkipWhitespace();

        // Parenthesized sub-expression
        if (Peek('('))
        {
            Expect('(');
            var expr = ParseValueExpr();
            Expect(')');
            return expr;
        }

        // Try to read a number first
        if (TryReadNumber(out var num))
        {
            return new LiteralNode(num);
        }

        // Handle special tokens that start with # (like #ARG#)
        if (Peek('#'))
        {
            var specialToken = ReadSpecialToken();
            if (!string.IsNullOrEmpty(specialToken))
            {
                return new FieldNode(specialToken);
            }
        }

        // Otherwise it's a field name
        var fieldName = ReadIdentifier();
        if (string.IsNullOrEmpty(fieldName))
        {
            throw new FormatException($"Expected field name or number at position {_pos}");
        }

        // Cut-2 package K7: in the strict grammar '$Name' is the presence of the string field Name (nif.xml's BS 155
        // shaders). A '$' with no name after it does not parse (TryCompileStrict reports it).
        if (_arithmetic && fieldName.StartsWith('$'))
        {
            var stringField = fieldName[1..].Trim();
            if (stringField.Length == 0)
            {
                throw new FormatException($"Expected a field name after '$' at position {_pos}");
            }

            return new StringPresenceNode(stringField);
        }

        return new FieldNode(fieldName);
    }

    /// <summary>
    ///     Read a special token like #ARG# that starts and ends with #
    /// </summary>
    private string ReadSpecialToken()
    {
        SkipWhitespace();
        if (_pos >= _expression.Length || _expression[_pos] != '#')
        {
            return string.Empty;
        }

        var start = _pos;
        _pos++; // Skip opening #

        // Read until we find the closing #
        while (_pos < _expression.Length && _expression[_pos] != '#')
        {
            _pos++;
        }

        if (_pos < _expression.Length && _expression[_pos] == '#')
        {
            _pos++; // Skip closing #
            return _expression[start.._pos]; // Return full token including both #
        }

        // No closing # found, reset position
        _pos = start;
        return string.Empty;
    }

    private ConditionCompareOp ReadOperator()
    {
        if (Match("#GT#") || Match(">"))
        {
            return ConditionCompareOp.Gt;
        }

        if (Match("#GTE#") || Match(">="))
        {
            return ConditionCompareOp.Gte;
        }

        if (Match("#LT#") || Match("<"))
        {
            return ConditionCompareOp.Lt;
        }

        if (Match("#LTE#") || Match("<="))
        {
            return ConditionCompareOp.Lte;
        }

        if (Match("#EQ#") || Match("=="))
        {
            return ConditionCompareOp.Eq;
        }

        if (Match("#NEQ#") || Match("!="))
        {
            return ConditionCompareOp.Neq;
        }

        throw new FormatException($"Expected operator at position {_pos}");
    }

    #endregion
}
