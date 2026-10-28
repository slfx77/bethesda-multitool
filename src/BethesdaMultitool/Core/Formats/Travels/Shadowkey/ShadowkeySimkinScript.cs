using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Travels.Shadowkey;

/// <summary>The form of one argument of a Simkin call as written.</summary>
internal enum ShadowkeySimkinArgumentKind
{
    /// <summary>An integer literal, or a sum or difference of integer literals (<c>0 + 512</c>), folded.</summary>
    Integer,

    /// <summary>A string literal.</summary>
    String,

    /// <summary><c>true</c> or <c>false</c> in any case (retail writes <c>ShowEntity(false)</c> and <c>False</c>).</summary>
    Boolean,

    /// <summary>Anything else, kept as its text (a call such as <c>Random(206, 306)</c>, a variable).</summary>
    Expression
}

/// <summary>One argument of a Simkin call.</summary>
/// <param name="Kind">The argument's form.</param>
/// <param name="Value">The folded integer, or 1 / 0 for a boolean; 0 otherwise.</param>
/// <param name="Text">The string's text, or the expression as written (tokens joined); empty for an integer.</param>
internal sealed record ShadowkeySimkinArgument(ShadowkeySimkinArgumentKind Kind, long Value, string Text)
{
    /// <summary>The argument as the Inspection prints it.</summary>
    public override string ToString()
    {
        return Kind switch
        {
            ShadowkeySimkinArgumentKind.Integer => Value.ToString(CultureInfo.InvariantCulture),
            ShadowkeySimkinArgumentKind.String => "\"" + Text + "\"",
            ShadowkeySimkinArgumentKind.Boolean => Value != 0 ? "true" : "false",
            _ => Text
        };
    }
}

/// <summary>One call in a Simkin method body, with the blocks that enclose it.</summary>
/// <param name="Receiver">The dotted prefix as written (<c>""</c>, <c>"Level"</c>, <c>"GetPlayer()"</c>).</param>
/// <param name="Method">The called name.</param>
/// <param name="Arguments">The arguments, split at the call's own commas.</param>
/// <param name="Line">The 1-based line of the name.</param>
/// <param name="IsConditional">True under an <c>if</c>, <c>else</c>, <c>while</c>, <c>for</c>, <c>switch</c> or <c>foreach</c> block.</param>
/// <param name="BlockId">The innermost enclosing block (0 = the method body itself; each <c>{</c> numbers one).</param>
/// <param name="Ordinal">The call's position in its method, in source order.</param>
/// <param name="GuardLabel">
///     The string the innermost enclosing <c>if( p = "label" )</c> compares the method's own parameter p with, or null.
/// </param>
/// <param name="GuardParameter">That parameter's name, or null.</param>
/// <param name="OuterGuards">The text of every other enclosing condition, innermost first.</param>
internal sealed record ShadowkeySimkinCall(
    string Receiver,
    string Method,
    IReadOnlyList<ShadowkeySimkinArgument> Arguments,
    int Line,
    bool IsConditional,
    int BlockId,
    int Ordinal,
    string? GuardLabel,
    string? GuardParameter,
    IReadOnlyList<string> OuterGuards)
{
    /// <summary>The call as the Inspection prints it: <c>Name(a, b)</c>.</summary>
    public string Describe()
    {
        var prefix = Receiver.Length > 0 ? Receiver + "." : string.Empty;
        return prefix + Method + "(" + string.Join(", ", Arguments) + ")";
    }
}

/// <summary>One method member <c>Name[ (params) { body } ]</c> of a Simkin script.</summary>
/// <param name="Name">The member name.</param>
/// <param name="Parameters">The parameter names.</param>
/// <param name="Line">The 1-based line of the name.</param>
/// <param name="Calls">Every call of the body, in source order.</param>
internal sealed record ShadowkeySimkinMethod(
    string Name,
    IReadOnlyList<string> Parameters,
    int Line,
    IReadOnlyList<ShadowkeySimkinCall> Calls);

/// <summary>
///     A bounded, literal-only reader of one Shadowkey Simkin script (<c>.s</c>): its method members and, per method, every
///     call with its arguments and enclosing blocks. NOT an interpreter: nothing is evaluated but the sum or difference of
///     integer literals (docs/formats/shadowkey-6r51-script-state-20261028.md).
/// </summary>
/// <remarks>
///     <para>
///         Text: Latin-1. Tokens: identifiers (a letter or <c>_</c>, then letters, digits and <c>_</c>), numbers (a digit,
///         then letters, digits and <c>.</c>), strings (<c>"..."</c>, a backslash taking the next character literally) and
///         single punctuation characters; <c>//</c> to the end of the line and <c>/* ... */</c> are dropped outside strings,
///         as simkin.dll's lexer drops them (keeping them as code changes SetSkin on 40 retail placements and SetModel on 52).
///     </para>
///     <para>
///         Members: a file is <c>{</c> members <c>}</c>; a member is <c>NAME[ value ]</c> (a field) or
///         <c>NAME[ (params) { body } ]</c> (a method); the first member of a name is kept. The reader tolerates the four
///         malformed retail files (a missing <c>]</c> or final <c>}</c>, or a body that runs to the end of the file) by
///         closing at the end of the file and records a <c>Tolerated</c> note (<see cref="IsTolerated" />); a file with no
///         member list or no method is not parsed (<see cref="IsParsed" /> false, with the reason).
///     </para>
///     <para>
///         Bounds: at most <see cref="MaximumBytes" /> (the largest retail script is under 40 KB; the 1,535 files hold 1.06
///         MB) and <see cref="MaximumTokens" />; past either the script is not parsed, never read partly.
///     </para>
/// </remarks>
internal sealed class ShadowkeySimkinScript
{
    /// <summary>The largest script the reader parses.</summary>
    public const int MaximumBytes = 64 * 1024;

    /// <summary>The most tokens the reader takes from one script.</summary>
    public const int MaximumTokens = 100_000;

    /// <summary>The prefix of the note a tolerated malformation carries.</summary>
    public const string ToleratedPrefix = "Tolerated: ";

    /// <summary>The block keywords whose blocks make a call conditional.</summary>
    private static readonly HashSet<string> ConditionKeywords =
        new(["if", "while", "else", "for", "switch", "foreach"], StringComparer.Ordinal);

    /// <summary>The keywords followed by a parenthesized condition, never a call.</summary>
    private static readonly HashSet<string> ConditionHeads =
        new(["if", "while", "for", "switch", "foreach"], StringComparer.Ordinal);

    private ShadowkeySimkinScript(string name, bool isParsed, string? refusal, IReadOnlyList<ShadowkeySimkinMethod> methods,
        IReadOnlyList<string> notes)
    {
        Name = name;
        IsParsed = isParsed;
        Refusal = refusal;
        Methods = methods;
        Notes = notes;
    }

    /// <summary>The script's name (its path as the caller names it).</summary>
    public string Name { get; }

    /// <summary>Whether a member list with at least one method was read.</summary>
    public bool IsParsed { get; }

    /// <summary>Why the script was not parsed, or null.</summary>
    public string? Refusal { get; }

    /// <summary>The methods, the first of each name, in file order.</summary>
    public IReadOnlyList<ShadowkeySimkinMethod> Methods { get; }

    /// <summary>What the reader noted: tolerated malformations, members without a body, later members of a kept name.</summary>
    public IReadOnlyList<string> Notes { get; }

    /// <summary>Whether a malformation was tolerated (a note starts with <see cref="ToleratedPrefix" />).</summary>
    public bool IsTolerated => Notes.Any(static note => note.StartsWith(ToleratedPrefix, StringComparison.Ordinal));

    /// <summary>The first method of a name, compared without case, or null.</summary>
    /// <param name="name">The member name.</param>
    /// <returns>The method, or null.</returns>
    public ShadowkeySimkinMethod? Method(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return Methods.FirstOrDefault(method => string.Equals(method.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Parses one script (see the type remarks); never throws for its content.</summary>
    /// <param name="bytes">The file's bytes.</param>
    /// <param name="name">The script's name, for the notes.</param>
    /// <returns>The script.</returns>
    public static ShadowkeySimkinScript Parse(ReadOnlySpan<byte> bytes, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (bytes.Length > MaximumBytes)
        {
            return Unreadable(name, string.Create(CultureInfo.InvariantCulture,
                $"the script is {bytes.Length} bytes, more than the reader's {MaximumBytes}-byte budget"));
        }

        var tokens = new List<Token>();
        if (!Tokenize(Encoding.Latin1.GetString(bytes), tokens))
        {
            return Unreadable(name, string.Create(CultureInfo.InvariantCulture,
                $"the script holds more than {MaximumTokens} tokens"));
        }

        var notes = new List<string>();
        var methods = new List<ShadowkeySimkinMethod>();
        var open = tokens.FindIndex(static token => token.Is("{"));
        if (open < 0)
        {
            return Unreadable(name, "no '{' opens the member list");
        }

        var closed = false;
        var k = open + 1;
        while (k < tokens.Count)
        {
            var token = tokens[k];
            if (token.Is("}"))
            {
                closed = true;
                break;
            }

            if (token.Kind != TokenKind.Identifier || k + 1 >= tokens.Count || !tokens[k + 1].Is("["))
            {
                k++;
                continue;
            }

            k += 2;
            if (k < tokens.Count && tokens[k].Is("("))
            {
                if (!ReadMethod(tokens, token, ref k, methods, notes))
                {
                    break;
                }
            }
            else
            {
                k = SkipField(tokens, token, k, notes);
            }
        }

        if (!closed && notes.All(static note => !note.StartsWith(ToleratedPrefix, StringComparison.Ordinal)))
        {
            notes.Add(ToleratedPrefix + "no '}' closes the member list; it is closed at the end of the file");
        }

        return methods.Count == 0
            ? new ShadowkeySimkinScript(name, false, "the member list holds no method", [], notes.AsReadOnly())
            : new ShadowkeySimkinScript(name, true, null, methods.AsReadOnly(), notes.AsReadOnly());
    }

    /// <summary>A script that was not read (past a budget, or its file does not open), with the reason.</summary>
    /// <param name="name">The script's name.</param>
    /// <param name="reason">Why it was not read.</param>
    /// <returns>The unparsed script.</returns>
    public static ShadowkeySimkinScript Unreadable(string name, string reason)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(reason);
        return new ShadowkeySimkinScript(name, false, reason, [], []);
    }

    /// <summary>Reads one method member from its <c>(</c>; false when the file ends inside it (the walk stops).</summary>
    private static bool ReadMethod(List<Token> tokens, Token nameToken, ref int k, List<ShadowkeySimkinMethod> methods,
        List<string> notes)
    {
        var culture = CultureInfo.InvariantCulture;
        var parameters = new List<string>();
        var j = k + 1;
        while (j < tokens.Count && !tokens[j].Is(")"))
        {
            if (tokens[j].Kind == TokenKind.Identifier)
            {
                parameters.Add(tokens[j].Text);
            }

            j++;
        }

        if (j >= tokens.Count)
        {
            notes.Add(ToleratedPrefix + string.Create(culture,
                $"the parameters of '{nameToken.Text}' (line {nameToken.Line}) run to the end of the file"));
            k = j;
            return false;
        }

        j++;
        if (j >= tokens.Count || !tokens[j].Is("{"))
        {
            notes.Add(string.Create(culture, $"'{nameToken.Text}' (line {nameToken.Line}) has no body and is skipped"));
            while (j < tokens.Count && !tokens[j].Is("]"))
            {
                j++;
            }

            k = j + 1;
            return true;
        }

        var bodyStart = j;
        var depth = 0;
        while (j < tokens.Count)
        {
            if (tokens[j].Is("{"))
            {
                depth++;
            }
            else if (tokens[j].Is("}"))
            {
                depth--;
                if (depth == 0)
                {
                    break;
                }
            }

            j++;
        }

        var ended = j >= tokens.Count;
        var body = tokens.GetRange(bodyStart + 1, (ended ? tokens.Count : j) - bodyStart - 1);
        if (methods.Exists(method => string.Equals(method.Name, nameToken.Text, StringComparison.Ordinal)))
        {
            notes.Add(string.Create(culture,
                $"a later member '{nameToken.Text}' (line {nameToken.Line}) is ignored; the first is kept"));
        }
        else
        {
            methods.Add(new ShadowkeySimkinMethod(nameToken.Text, parameters.AsReadOnly(), nameToken.Line,
                Calls(body, parameters)));
        }

        if (ended)
        {
            notes.Add(ToleratedPrefix + string.Create(culture,
                $"the body of '{nameToken.Text}' (line {nameToken.Line}) runs to the end of the file"));
            k = j;
            return false;
        }

        j++;
        while (j < tokens.Count && !tokens[j].Is("]"))
        {
            j++;
        }

        if (j >= tokens.Count)
        {
            notes.Add(ToleratedPrefix + string.Create(culture,
                $"'{nameToken.Text}' (line {nameToken.Line}) has no closing ']'; it is closed at the end of the file"));
        }

        k = j + 1;
        return j < tokens.Count;
    }

    /// <summary>Skips a field member's bracketed value; returns the index after it.</summary>
    private static int SkipField(List<Token> tokens, Token nameToken, int k, List<string> notes)
    {
        var depth = 1;
        var j = k;
        while (j < tokens.Count)
        {
            if (tokens[j].Is("["))
            {
                depth++;
            }
            else if (tokens[j].Is("]"))
            {
                depth--;
                if (depth == 0)
                {
                    break;
                }
            }

            j++;
        }

        if (j >= tokens.Count)
        {
            notes.Add(ToleratedPrefix + string.Create(CultureInfo.InvariantCulture,
                $"the field '{nameToken.Text}' (line {nameToken.Line}) has no closing ']'"));
        }

        return j + 1;
    }

    /// <summary>Every call of a body (see <see cref="ShadowkeySimkinCall" />).</summary>
    private static IReadOnlyList<ShadowkeySimkinCall> Calls(List<Token> body, List<string> parameters)
    {
        var calls = new List<ShadowkeySimkinCall>();
        var stack = new List<(int Id, string Kind, int Open)>();
        var next = 0;
        string? pending = null;
        for (var k = 0; k < body.Count; k++)
        {
            var token = body[k];
            if (token.Kind == TokenKind.Identifier && ConditionKeywords.Contains(token.Text))
            {
                pending = token.Text;
            }

            if (token.Is("{"))
            {
                next++;
                stack.Add((next, pending ?? "block", k));
                pending = null;
            }
            else if (token.Is("}"))
            {
                if (stack.Count > 0)
                {
                    stack.RemoveAt(stack.Count - 1);
                }
            }
            else if (token.Kind == TokenKind.Identifier && k + 1 < body.Count && body[k + 1].Is("(") &&
                     !ConditionHeads.Contains(token.Text))
            {
                calls.Add(Call(body, k, stack, parameters, calls.Count));
            }
        }

        return calls.AsReadOnly();
    }

    private static ShadowkeySimkinCall Call(List<Token> body, int k, List<(int Id, string Kind, int Open)> stack,
        List<string> parameters, int ordinal)
    {
        var receiver = string.Empty;
        if (k >= 1 && body[k - 1].Is("."))
        {
            var parts = new List<string>();
            var depth = 0;
            for (var m = k - 2; m >= 0; m--)
            {
                var x = body[m];
                if (x.Is(")"))
                {
                    depth++;
                }

                if (x.Is("("))
                {
                    if (depth == 0)
                    {
                        break;
                    }

                    depth--;
                }

                if (depth == 0 && x.Kind == TokenKind.Punctuation && x.Text is ";" or "{" or "}" or "=" or "," or "!")
                {
                    break;
                }

                parts.Add(x.Text);
            }

            parts.Reverse();
            receiver = string.Concat(parts);
        }

        var arguments = new List<ShadowkeySimkinArgument>();
        var current = new List<Token>();
        var level = 1;
        for (var j = k + 2; j < body.Count; j++)
        {
            var x = body[j];
            if (x.Is("("))
            {
                level++;
            }

            if (x.Is(")"))
            {
                level--;
                if (level == 0)
                {
                    break;
                }
            }

            if (x.Is(",") && level == 1)
            {
                arguments.Add(Argument(current));
                current = [];
            }
            else
            {
                current.Add(x);
            }
        }

        if (current.Count > 0)
        {
            arguments.Add(Argument(current));
        }

        var conditional = stack.Exists(static block => ConditionKeywords.Contains(block.Kind));
        string? label = null, parameter = null;
        var outer = new List<string>();
        for (var s = stack.Count - 1; s >= 0; s--)
        {
            var (_, kind, open) = stack[s];
            if (kind == "block")
            {
                continue;
            }

            var condition = Condition(body, open);
            if (label is null && kind == "if" && condition is not null &&
                LabelTest(condition, parameters) is { } test)
            {
                (parameter, label) = test;
                continue;
            }

            outer.Add(condition is null ? kind : kind + "( " + Text(condition) + " )");
        }

        return new ShadowkeySimkinCall(receiver, body[k].Text, arguments.AsReadOnly(), body[k].Line, conditional,
            stack.Count > 0 ? stack[^1].Id : 0, ordinal, label, parameter, outer.AsReadOnly());
    }

    /// <summary>The condition tokens of the block opened at <paramref name="open" />: <c>( ... )</c> right before it, or null.</summary>
    private static List<Token>? Condition(List<Token> body, int open)
    {
        var end = open - 1;
        if (end < 0 || !body[end].Is(")"))
        {
            return null;
        }

        var depth = 0;
        for (var m = end; m >= 0; m--)
        {
            if (body[m].Is(")"))
            {
                depth++;
            }
            else if (body[m].Is("("))
            {
                depth--;
                if (depth == 0)
                {
                    return body.GetRange(m + 1, end - m - 1);
                }
            }
        }

        return null;
    }

    /// <summary>A test <c>p = "label"</c> (or <c>==</c>, either side) of a method parameter p, or null.</summary>
    private static (string Parameter, string Label)? LabelTest(List<Token> condition, List<string> parameters)
    {
        var compared = condition.Where(static token => !token.Is("=")).ToList();
        var equals = condition.Count - compared.Count;
        if (compared.Count != 2 || equals is < 1 or > 2)
        {
            return null;
        }

        var (first, second) = (compared[0], compared[1]);
        var (identifier, text) = first.Kind == TokenKind.Identifier && second.Kind == TokenKind.String
            ? (first, second)
            : (second, first);
        if (identifier.Kind != TokenKind.Identifier || text.Kind != TokenKind.String ||
            !parameters.Exists(name => string.Equals(name, identifier.Text, StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }

        return (identifier.Text, text.Text);
    }

    /// <summary>An argument from its tokens (see <see cref="ShadowkeySimkinArgumentKind" />).</summary>
    private static ShadowkeySimkinArgument Argument(List<Token> tokens)
    {
        if (tokens.Count == 1 && tokens[0].Kind == TokenKind.String)
        {
            return new ShadowkeySimkinArgument(ShadowkeySimkinArgumentKind.String, 0, tokens[0].Text);
        }

        if (tokens.Count == 1 && tokens[0].Kind == TokenKind.Identifier &&
            (string.Equals(tokens[0].Text, "true", StringComparison.OrdinalIgnoreCase) ||
             string.Equals(tokens[0].Text, "false", StringComparison.OrdinalIgnoreCase)))
        {
            var value = string.Equals(tokens[0].Text, "true", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            return new ShadowkeySimkinArgument(ShadowkeySimkinArgumentKind.Boolean, value, tokens[0].Text);
        }

        return Fold(tokens) is { } folded
            ? new ShadowkeySimkinArgument(ShadowkeySimkinArgumentKind.Integer, folded, string.Empty)
            : new ShadowkeySimkinArgument(ShadowkeySimkinArgumentKind.Expression, 0, Text(tokens));
    }

    /// <summary>
    ///     The value of <c>[sign] n (op [sign] n)*</c> with op <c>+</c> or <c>-</c> over decimal integer literals, or null
    ///     for anything else (an overflow included).
    /// </summary>
    private static long? Fold(List<Token> tokens)
    {
        var k = 0;
        long total = 0;
        var op = 1;
        var expectOperand = true;
        while (k < tokens.Count)
        {
            if (expectOperand)
            {
                var sign = 1;
                if (tokens[k].Is("-") || tokens[k].Is("+"))
                {
                    sign = tokens[k].Is("-") ? -1 : 1;
                    k++;
                }

                if (k >= tokens.Count || tokens[k].Kind != TokenKind.Number ||
                    !tokens[k].Text.All(char.IsAsciiDigit) ||
                    !long.TryParse(tokens[k].Text, NumberStyles.None, CultureInfo.InvariantCulture, out var value))
                {
                    return null;
                }

                try
                {
                    total = checked(total + op * sign * value);
                }
                catch (OverflowException)
                {
                    return null;
                }

                k++;
                expectOperand = false;
            }
            else
            {
                if (!tokens[k].Is("+") && !tokens[k].Is("-"))
                {
                    return null;
                }

                op = tokens[k].Is("-") ? -1 : 1;
                k++;
                expectOperand = true;
            }
        }

        return expectOperand ? null : total;
    }

    /// <summary>Tokens as text: strings quoted, a space after each comma and around a comparison.</summary>
    private static string Text(List<Token> tokens)
    {
        var builder = new StringBuilder();
        foreach (var token in tokens)
        {
            if (token.Kind == TokenKind.String)
            {
                builder.Append('"').Append(token.Text).Append('"');
            }
            else if (token.Is(","))
            {
                builder.Append(", ");
            }
            else if (token.Is("="))
            {
                builder.Append(" = ");
            }
            else
            {
                builder.Append(token.Text);
            }
        }

        return builder.ToString().Replace(" =  = ", " == ", StringComparison.Ordinal);
    }

    /// <summary>Splits the text into tokens; false past <see cref="MaximumTokens" />.</summary>
    private static bool Tokenize(string text, List<Token> tokens)
    {
        var i = 0;
        var line = 1;
        while (i < text.Length)
        {
            if (tokens.Count > MaximumTokens)
            {
                return false;
            }

            var c = text[i];
            if (c == '\n')
            {
                line++;
                i++;
                continue;
            }

            if (c is ' ' or '\t' or '\r' or '\f' or '\v')
            {
                i++;
                continue;
            }

            if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
            {
                while (i < text.Length && text[i] is not ('\r' or '\n'))
                {
                    i++;
                }

                continue;
            }

            if (c == '/' && i + 1 < text.Length && text[i + 1] == '*')
            {
                var end = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                end = end < 0 ? text.Length : end + 2;
                for (var n = i; n < end; n++)
                {
                    if (text[n] == '\n')
                    {
                        line++;
                    }
                }

                i = end;
                continue;
            }

            if (c == '"')
            {
                var start = line;
                var value = new StringBuilder();
                var j = i + 1;
                while (j < text.Length && text[j] != '"')
                {
                    if (text[j] == '\\' && j + 1 < text.Length)
                    {
                        value.Append(text[j + 1]);
                        j += 2;
                        continue;
                    }

                    if (text[j] == '\n')
                    {
                        line++;
                    }

                    value.Append(text[j]);
                    j++;
                }

                tokens.Add(new Token(TokenKind.String, value.ToString(), start));
                i = j + 1;
                continue;
            }

            if (char.IsLetter(c) || c == '_')
            {
                var j = i;
                while (j < text.Length && (char.IsLetterOrDigit(text[j]) || text[j] == '_'))
                {
                    j++;
                }

                tokens.Add(new Token(TokenKind.Identifier, text[i..j], line));
                i = j;
                continue;
            }

            if (char.IsAsciiDigit(c))
            {
                var j = i;
                while (j < text.Length && (char.IsLetterOrDigit(text[j]) || text[j] == '.'))
                {
                    j++;
                }

                tokens.Add(new Token(TokenKind.Number, text[i..j], line));
                i = j;
                continue;
            }

            tokens.Add(new Token(TokenKind.Punctuation, c.ToString(), line));
            i++;
        }

        return tokens.Count <= MaximumTokens;
    }

    private enum TokenKind
    {
        Identifier,
        Number,
        String,
        Punctuation
    }

    private readonly record struct Token(TokenKind Kind, string Text, int Line)
    {
        public bool Is(string punctuation)
        {
            return Kind == TokenKind.Punctuation && string.Equals(Text, punctuation, StringComparison.Ordinal);
        }
    }
}
