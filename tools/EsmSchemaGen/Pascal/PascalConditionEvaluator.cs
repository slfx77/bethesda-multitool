namespace EsmSchemaGen.Pascal;

/// <summary>
///     Evaluates the Pascal boolean conditions the Starfield definitions branch on (SF-SCHEMA form P6): the first
///     argument of <c>IfThen</c> and the <c>if</c> statements inside function templates (P4). Only the game being
///     emitted is known, so the evaluator answers true, false or unknown (null):
///     <list type="bullet">
///         <item><c>wbIsStarfield</c> is true and the other <c>wbIsX</c> game tests are false;</item>
///         <item><c>wbGameMode</c> is <c>gmSF1</c>, the last value of xEdit's <c>TwbGameMode</c> (wbInterface.pas:4877);</item>
///         <item>
///             <c>wbSimpleRecords</c> and <c>wbRemoveOffsetData</c> are false (Assumed: the detailed layouts are taken,
///             SA-5; xEdit's own default for <c>wbSimpleRecords</c> is true);
///         </item>
///         <item>
///             a template parameter or local bound to <c>True</c>, <c>False</c>, an integer or <c>nil</c> takes that
///             value, and <c>Assigned(x)</c> is false for <c>nil</c> and true for any other bound value;
///         </item>
///         <item><c>not</c>, <c>and</c>, <c>or</c>, parentheses and the six comparisons over integers.</item>
///     </list>
///     Anything else is unknown, and an unknown operand makes the whole condition unknown unless <c>and</c> or
///     <c>or</c> is decided by its other side. Only the Starfield definitions (game <c>SF1</c>) are evaluated; for any
///     other game every condition is unknown.
/// </summary>
public static class PascalConditionEvaluator
{
    /// <summary>xEdit's TwbGameMode in declaration order (wbInterface.pas:4877).</summary>
    private static readonly string[] GameModes =
    [
        "gmTES3", "gmTES4", "gmTES4R", "gmFO3", "gmFNV", "gmTES5", "gmEnderal", "gmFO4", "gmSSE", "gmTES5VR",
        "gmEnderalSE", "gmFO4VR", "gmFO76", "gmSF1"
    ];

    private static readonly HashSet<string> OtherGameTests = new(StringComparer.OrdinalIgnoreCase)
    {
        "wbIsMorrowind", "wbIsOblivion", "wbIsOblivionR", "wbIsFallout3", "wbIsFalloutNV", "wbIsSkyrim",
        "wbIsSkyrimSE", "wbIsEnderal", "wbIsEnderalSE", "wbIsFallout4", "wbIsFallout76"
    };

    private static readonly object Nil = new();

    /// <summary>
    ///     The condition's value for <paramref name="game" /> (only <c>SF1</c> is modeled), or null when it cannot be
    ///     decided. <paramref name="lookup" /> resolves template parameters and locals by name; it may be null.
    /// </summary>
    public static bool? Evaluate(IReadOnlyList<Token> tokens, string? game, Func<string, WbValue?>? lookup = null)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        if (!string.Equals(game, "SF1", StringComparison.Ordinal) || tokens.Count == 0)
        {
            return null;
        }

        var state = new State(tokens, lookup);
        try
        {
            var value = state.ParseOr();
            return state.AtEnd ? value as bool? : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private sealed class State(IReadOnlyList<Token> tokens, Func<string, WbValue?>? lookup)
    {
        private int _pos;

        public bool AtEnd => _pos >= tokens.Count || tokens[_pos].Kind == TokenKind.Eof;

        private Token? Peek => AtEnd ? null : tokens[_pos];

        private bool IsWord(string word)
        {
            return Peek is { Kind: TokenKind.Ident } token &&
                   token.Text.Equals(word, StringComparison.OrdinalIgnoreCase);
        }

        public object? ParseOr()
        {
            var left = ParseAnd();
            while (IsWord("or"))
            {
                _pos++;
                var right = ParseAnd();
                left = (left, right) switch
                {
                    (true, _) or (_, true) => true,
                    (false, false) => false,
                    _ => null
                };
            }

            return left;
        }

        private object? ParseAnd()
        {
            var left = ParseNot();
            while (IsWord("and"))
            {
                _pos++;
                var right = ParseNot();
                left = (left, right) switch
                {
                    (false, _) or (_, false) => false,
                    (true, true) => true,
                    _ => null
                };
            }

            return left;
        }

        private object? ParseNot()
        {
            if (IsWord("not"))
            {
                _pos++;
                return ParseNot() is bool value ? !value : null;
            }

            return ParseRelation();
        }

        private object? ParseRelation()
        {
            var left = ParsePrimary();
            var op = ReadOperator();
            if (op is null)
            {
                return left;
            }

            var right = ParsePrimary();
            if (left is long a && right is long b)
            {
                return op switch
                {
                    "<" => a < b,
                    ">" => a > b,
                    "=" => a == b,
                    "<=" => a <= b,
                    ">=" => a >= b,
                    "<>" => a != b,
                    _ => null
                };
            }

            if (left is bool x && right is bool y)
            {
                return op switch
                {
                    "=" => x == y,
                    "<>" => x != y,
                    _ => null
                };
            }

            return null;
        }

        private string? ReadOperator()
        {
            if (Peek is not { } first || first.Kind is not (TokenKind.Less or TokenKind.Greater or TokenKind.Equal))
            {
                return null;
            }

            _pos++;
            var text = first.Text;
            if (Peek is { } second && first.Kind != TokenKind.Equal &&
                second.Kind is TokenKind.Equal or TokenKind.Greater &&
                !(first.Kind == TokenKind.Greater && second.Kind == TokenKind.Greater))
            {
                text += second.Text;
                _pos++;
            }

            return text;
        }

        private object? ParsePrimary()
        {
            if (Peek is not { } token)
            {
                throw new FormatException("Condition ended early.");
            }

            switch (token.Kind)
            {
                case TokenKind.LParen:
                {
                    _pos++;
                    var inner = ParseOr();
                    if (Peek is not { Kind: TokenKind.RParen })
                    {
                        throw new FormatException("Unbalanced condition.");
                    }

                    _pos++;
                    return inner;
                }
                case TokenKind.Int:
                    _pos++;
                    return token.IntValue;
                case TokenKind.Minus:
                    _pos++;
                    return ParsePrimary() is long negated ? -negated : null;
                case TokenKind.Str:
                case TokenKind.Float:
                    _pos++;
                    return null;
                case TokenKind.Ident:
                    _pos++;
                    return Peek is { Kind: TokenKind.LParen }
                        ? ParseCall(token.Text)
                        : Identifier(token.Text);
                default:
                    throw new FormatException("Unexpected token in a condition.");
            }
        }

        private object? ParseCall(string name)
        {
            // Assigned(x) is the one call with a known value; any other call is unknown. Arguments are consumed.
            _pos++; // '('
            object? firstArgument = null;
            var argumentIndex = 0;
            while (Peek is { } token && token.Kind != TokenKind.RParen)
            {
                if (token.Kind == TokenKind.Comma)
                {
                    _pos++;
                    argumentIndex++;
                    continue;
                }

                var value = ParseOr();
                if (argumentIndex == 0)
                {
                    firstArgument = value;
                }
            }

            if (Peek is not { Kind: TokenKind.RParen })
            {
                throw new FormatException("Unterminated call in a condition.");
            }

            _pos++;
            if (!name.Equals("Assigned", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            return firstArgument switch
            {
                null => null,
                _ when ReferenceEquals(firstArgument, Nil) => false,
                _ => true
            };
        }

        private object? Identifier(string name)
        {
            if (name.Equals("True", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (name.Equals("False", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (name.Equals("nil", StringComparison.OrdinalIgnoreCase))
            {
                return Nil;
            }

            if (name.Equals("wbIsStarfield", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (OtherGameTests.Contains(name) ||
                name.Equals("wbSimpleRecords", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("wbRemoveOffsetData", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (name.Equals("wbGameMode", StringComparison.OrdinalIgnoreCase))
            {
                return (long)(GameModes.Length - 1);
            }

            var mode = Array.FindIndex(GameModes, m => m.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (mode >= 0)
            {
                return (long)mode;
            }

            return lookup?.Invoke(name) switch
            {
                WbBool b => b.Value,
                WbNum { IsFloat: false } n => n.IntValue,
                WbNil => Nil,
                null => null,
                _ => (object)"bound"
            };
        }
    }
}
