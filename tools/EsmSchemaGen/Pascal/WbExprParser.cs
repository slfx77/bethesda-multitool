namespace EsmSchemaGen.Pascal;

/// <summary>
///     Recursive-descent parser over the token stream for a single xEdit builder expression — a
///     <c>wb*</c> call, a bracketed list, or a literal. It does not understand Pascal control flow;
///     callers feed it one self-contained <c>wbExpr</c> (e.g. a whole <c>wbRecord(...)</c> or the RHS
///     of an <c>ident := …</c> assignment). The grammar:
///     <code>
///     value     := primary ('/' numeric-primary)?
///     primary   := list | str | num | '-' num | ident-or-call
///     idOrCall  := IDENT ('(' args ')')? modifier*        // call/symbol with optional fluent chain
///                | IDENT                                   // bare identifier value (itU32, nil, …)
///     list      := '[' (value (',' value)*)? ']'
///     args      := (value (',' value)*)?
///     modifier  := '.' IDENT ('(' args ')')?
///     </code>
///     <para>
///         The extended dialect (SF-SCHEMA, Starfield only) adds three forms: an inline <c>function</c> or
///         <c>procedure</c> argument is consumed to its matching <c>end</c> as an opaque <see cref="WbCallback" /> (P2);
///         <c>a + b</c> folds numbers and strings and otherwise becomes a <see cref="WbSetSum" /> (P3); and the first
///         argument of <c>IfThen(</c> is kept as raw tokens in a <see cref="WbCondition" /> (P6). The default dialect is
///         HEAD's grammar unchanged.
///     </para>
/// </summary>
public sealed class WbExprParser
{
    private readonly List<Token> _tokens;
    private readonly bool _extended;
    private int _pos;

    private WbExprParser(List<Token> tokens, bool extended)
    {
        _tokens = tokens;
        _extended = extended;
    }

    /// <summary>Parse a single expression from raw Pascal source text.</summary>
    public static WbValue Parse(string source) => Parse(source, extended: false);

    /// <summary>Parse a single expression from raw Pascal source text in the chosen dialect.</summary>
    public static WbValue Parse(string source, bool extended)
    {
        var parser = new WbExprParser(PascalLexer.Tokenize(source, extended), extended);
        var value = parser.ParseValue();
        return value;
    }

    /// <summary>Parse from an existing token list, advancing a shared cursor (used by the file walker).</summary>
    public static WbValue ParseValue(List<Token> tokens, ref int pos) => ParseValue(tokens, ref pos, extended: false);

    /// <summary>Parse from an existing token list in the chosen dialect, advancing a shared cursor.</summary>
    public static WbValue ParseValue(List<Token> tokens, ref int pos, bool extended)
    {
        var parser = new WbExprParser(tokens, extended) { _pos = pos };
        var value = parser.ParseValue();
        pos = parser._pos;
        return value;
    }

    /// <summary>
    ///     Whether an identifier opens a Pascal block that a matching <c>end</c> closes (<c>begin</c>, <c>case</c>,
    ///     <c>try</c>, <c>asm</c>), compared ignoring case.
    /// </summary>
    public static bool IsBlockOpen(string identifier)
    {
        return identifier.Equals("begin", StringComparison.OrdinalIgnoreCase) ||
               identifier.Equals("case", StringComparison.OrdinalIgnoreCase) ||
               identifier.Equals("try", StringComparison.OrdinalIgnoreCase) ||
               identifier.Equals("asm", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     The index of the <c>end</c> that closes the block opened at <paramref name="openIndex" /> (a <c>begin</c>,
    ///     <c>case</c>, <c>try</c> or <c>asm</c> identifier), counting nested blocks.
    /// </summary>
    /// <exception cref="FormatException">The token list ends before the block closes.</exception>
    public static int FindBlockEnd(List<Token> tokens, int openIndex)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        var depth = 0;
        for (var i = openIndex; i < tokens.Count; i++)
        {
            var token = tokens[i];
            if (token.Kind == TokenKind.Eof)
            {
                break;
            }

            if (token.Kind != TokenKind.Ident)
            {
                continue;
            }

            if (IsBlockOpen(token.Text))
            {
                depth++;
            }
            else if (token.Text.Equals("end", StringComparison.OrdinalIgnoreCase))
            {
                depth--;
                if (depth == 0)
                {
                    return i;
                }
            }
        }

        throw new FormatException($"Unterminated block opened at token {openIndex}.");
    }

    /// <summary>
    ///     Skips an anonymous <c>function</c> or <c>procedure</c> whose keyword is at <paramref name="keywordIndex" />:
    ///     its parameter list, its result type and its <c>begin ... end</c> body. Returns the index after the body.
    /// </summary>
    /// <exception cref="FormatException">The routine has no body or the token list ends inside it.</exception>
    public static int SkipRoutine(List<Token> tokens, int keywordIndex)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        var i = keywordIndex + 1;
        if (i < tokens.Count && tokens[i].Kind == TokenKind.LParen)
        {
            var depth = 0;
            for (; i < tokens.Count; i++)
            {
                if (tokens[i].Kind == TokenKind.LParen)
                {
                    depth++;
                }
                else if (tokens[i].Kind == TokenKind.RParen)
                {
                    depth--;
                    if (depth == 0)
                    {
                        i++;
                        break;
                    }
                }
                else if (tokens[i].Kind == TokenKind.Eof)
                {
                    throw new FormatException("Unterminated routine parameter list.");
                }
            }
        }

        while (i < tokens.Count &&
               !(tokens[i].Kind == TokenKind.Ident && tokens[i].Text.Equals("begin", StringComparison.OrdinalIgnoreCase)))
        {
            if (tokens[i].Kind == TokenKind.Eof)
            {
                throw new FormatException("Routine without a body.");
            }

            i++;
        }

        return FindBlockEnd(tokens, i) + 1;
    }

    private Token Peek => _tokens[_pos];

    private Token Next() => _tokens[_pos++];

    private bool Is(TokenKind kind) => Peek.Kind == kind;

    private Token Expect(TokenKind kind)
    {
        if (Peek.Kind != kind)
        {
            throw new FormatException($"Expected {kind} but found {Peek.Kind} '{Peek.Text}' at token {_pos}.");
        }

        return Next();
    }

    private WbValue ParseValue()
    {
        var left = ParseTerm();
        while (_extended && Is(TokenKind.Plus))
        {
            Next();
            left = Add(left, ParseTerm());
        }

        return left;
    }

    /// <summary>P3: numbers add, strings concatenate, anything else is a set expression the IR builder resolves.</summary>
    private static WbValue Add(WbValue left, WbValue right)
    {
        return (left, right) switch
        {
            (WbNum a, WbNum b) => a.IsFloat || b.IsFloat
                ? new WbNum((long)(a.FloatValue + b.FloatValue), true, a.FloatValue + b.FloatValue)
                : new WbNum(a.IntValue + b.IntValue, false, a.IntValue + b.IntValue),
            (WbStr a, WbStr b) => new WbStr(a.Value + b.Value),
            _ => new WbSetSum(left, right)
        };
    }

    private WbValue ParseTerm()
    {
        var left = ParsePrimary();
        if (!Is(TokenKind.Slash))
        {
            return left;
        }

        Next();
        var right = ParsePrimary();
        if (left is not WbNum numerator || !TryNumericValue(right, out var denominator))
        {
            throw new FormatException("Division in the xEdit builder DSL must have numeric operands.");
        }

        if (denominator == 0)
        {
            throw new FormatException("Division by zero in the xEdit builder DSL.");
        }

        var quotient = numerator.FloatValue / denominator;
        return new WbNum((long)quotient, true, quotient);
    }

    private WbValue ParsePrimary()
    {
        switch (Peek.Kind)
        {
            case TokenKind.LBracket:
                return ParseList();
            case TokenKind.Str:
                return new WbStr(Next().Text);
            case TokenKind.Int:
            {
                var t = Next();
                return new WbNum(t.IntValue, false, t.IntValue);
            }
            case TokenKind.Float:
            {
                var t = Next();
                return new WbNum((long)t.FloatValue, true, t.FloatValue);
            }
            case TokenKind.Minus:
            {
                Next();
                var inner = ParseTerm();
                return inner switch
                {
                    WbNum num => new WbNum(-num.IntValue, num.IsFloat, -num.FloatValue),
                    _ => inner
                };
            }
            case TokenKind.Ident when _extended &&
                                      (Peek.Text.Equals("function", StringComparison.OrdinalIgnoreCase) ||
                                       Peek.Text.Equals("procedure", StringComparison.OrdinalIgnoreCase)):
                // P2: an inline anonymous routine (a decider or a callback) is consumed whole and kept opaque.
                _pos = SkipRoutine(_tokens, _pos);
                return new WbCallback();
            case TokenKind.Ident:
                return ParseIdentOrCall();
            default:
                throw new FormatException($"Unexpected token {Peek.Kind} '{Peek.Text}' at {_pos}.");
        }
    }

    private static bool TryNumericValue(WbValue value, out double number)
    {
        switch (value)
        {
            case WbNum numeric:
                number = numeric.FloatValue;
                return true;
            case WbIdent id when id.Name.Equals("pi", StringComparison.OrdinalIgnoreCase):
                number = Math.PI;
                return true;
            default:
                number = 0;
                return false;
        }
    }

    private WbValue ParseIdentOrCall()
    {
        var name = Next().Text;

        // Pascal literals are case-insensitive. Keep the original dialect's exact spelling behavior
        // unchanged: only the Starfield walker opts into the extended dialect.
        if (_extended)
        {
            if (name.Equals("nil", StringComparison.OrdinalIgnoreCase))
            {
                return new WbNil();
            }

            if (name.Equals("true", StringComparison.OrdinalIgnoreCase))
            {
                return new WbBool(true);
            }

            if (name.Equals("false", StringComparison.OrdinalIgnoreCase))
            {
                return new WbBool(false);
            }
        }

        switch (name)
        {
            case "nil":
                return new WbNil();
            case "True":
                return new WbBool(true);
            case "False":
                return new WbBool(false);
        }

        if (_extended && name.Equals("IfThen", StringComparison.OrdinalIgnoreCase) && Is(TokenKind.LParen))
        {
            return ParseIfThen(name);
        }

        IReadOnlyList<WbValue>? args = null;
        if (Is(TokenKind.LParen))
        {
            args = ParseArgs();
        }

        var modifiers = ParseModifiers();

        if (args is not null || modifiers.Count > 0)
        {
            return new WbCall(name, args ?? [], modifiers);
        }

        return new WbIdent(name);
    }

    /// <summary>
    ///     P6: <c>IfThen(condition, a, b)</c>. The condition is an arbitrary Pascal boolean expression, so it is kept
    ///     as the raw tokens up to the first comma outside parentheses and brackets; the two arms parse as values.
    /// </summary>
    private WbCall ParseIfThen(string name)
    {
        Expect(TokenKind.LParen);
        var condition = new List<Token>();
        var depth = 0;
        while (true)
        {
            var kind = Peek.Kind;
            if (kind == TokenKind.Eof)
            {
                throw new FormatException("Unterminated IfThen condition.");
            }

            if (depth == 0 && kind == TokenKind.Comma)
            {
                break;
            }

            if (kind is TokenKind.LParen or TokenKind.LBracket)
            {
                depth++;
            }
            else if (kind is TokenKind.RParen or TokenKind.RBracket)
            {
                if (depth == 0)
                {
                    throw new FormatException("IfThen with fewer than three arguments.");
                }

                depth--;
            }

            condition.Add(Next());
        }

        Next(); // the comma after the condition
        var whenTrue = ParseValue();
        Expect(TokenKind.Comma);
        var whenFalse = ParseValue();
        Expect(TokenKind.RParen);
        var modifiers = ParseModifiers();
        return new WbCall(name, [new WbCondition(condition), whenTrue, whenFalse], modifiers);
    }

    private List<WbValue> ParseArgs()
    {
        Expect(TokenKind.LParen);
        var args = new List<WbValue>();
        if (!Is(TokenKind.RParen))
        {
            args.Add(ParseValue());
            while (Is(TokenKind.Comma))
            {
                Next();
                if (Is(TokenKind.RParen))
                {
                    break; // tolerate a trailing comma
                }

                args.Add(ParseValue());
            }
        }

        Expect(TokenKind.RParen);
        return args;
    }

    private List<WbModifier> ParseModifiers()
    {
        var modifiers = new List<WbModifier>();
        while (Is(TokenKind.Dot))
        {
            Next();
            var name = Expect(TokenKind.Ident).Text;
            IReadOnlyList<WbValue> args = Is(TokenKind.LParen) ? ParseModifierArgs() : [];
            modifiers.Add(new WbModifier(name, args));
        }

        return modifiers;
    }

    /// <summary>
    ///     Parse a fluent modifier's argument list, tolerating xEdit's procedural content — inline
    ///     anonymous <c>function(...) begin … end</c> callbacks (e.g. <c>.SetGetFormIDCallback</c>) and
    ///     operator expressions (e.g. <c>.IncludeFlag(dfX, not wbAllowEditHEDRVersion)</c>). Modifier
    ///     arguments are display/conflict/callback metadata the schema does not need, so on any parse
    ///     difficulty the args are discarded via a balanced-paren skip rather than failing the whole
    ///     record. Simple cases (e.g. <c>SetDefaultNativeValue(1)</c>) still parse cleanly, preserving
    ///     their values. Record/struct/member argument lists stay strict, so genuine bugs surface there.
    /// </summary>
    private List<WbValue> ParseModifierArgs()
    {
        var save = _pos;
        try
        {
            return ParseArgs();
        }
        catch (FormatException)
        {
            _pos = save;
            SkipBalancedParens();
            return [];
        }
    }

    private void SkipBalancedParens()
    {
        Expect(TokenKind.LParen);
        var depth = 1;
        while (depth > 0 && !Is(TokenKind.Eof))
        {
            switch (Next().Kind)
            {
                case TokenKind.LParen:
                    depth++;
                    break;
                case TokenKind.RParen:
                    depth--;
                    break;
            }
        }
    }

    private WbValue ParseList()
    {
        Expect(TokenKind.LBracket);
        var items = new List<WbValue>();
        if (!Is(TokenKind.RBracket))
        {
            items.Add(ParseValue());
            while (Is(TokenKind.Comma))
            {
                Next();
                if (Is(TokenKind.RBracket))
                {
                    break; // tolerate a trailing comma
                }

                items.Add(ParseValue());
            }
        }

        Expect(TokenKind.RBracket);
        return new WbList(items);
    }
}
