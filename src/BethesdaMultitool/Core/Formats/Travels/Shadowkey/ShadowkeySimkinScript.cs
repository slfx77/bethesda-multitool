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
    IReadOnlyList<ShadowkeySimkinCall> Calls)
{
    /// <summary>The first character of the member's name in the text (a byte offset: the text is Latin-1).</summary>
    public int SourceStart { get; init; }

    /// <summary>From the name to the end of the member's closing <c>]</c>.</summary>
    public int SourceLength { get; init; }

    /// <summary>Whether the parse kept the body's tokens (<see cref="ShadowkeySimkinScript.ParseText" /> with keepTokens).</summary>
    public bool TokensKept { get; init; }

    /// <summary>The body's tokens between its outer braces, when kept; empty otherwise.</summary>
    public IReadOnlyList<ShadowkeySimkinToken> BodyTokens { get; init; } = [];

    /// <summary>
    ///     For each entry of <see cref="Calls" />, in order, the index in <see cref="BodyTokens" /> of the call's name
    ///     token, when kept; empty otherwise.
    /// </summary>
    public IReadOnlyList<int> CallNameTokens { get; init; } = [];
}

/// <summary>The form of one Simkin token.</summary>
internal enum ShadowkeySimkinTokenKind
{
    /// <summary>A letter or <c>_</c>, then letters, digits and <c>_</c>.</summary>
    Identifier,

    /// <summary>An ASCII digit, then letters, digits and <c>.</c>.</summary>
    Number,

    /// <summary>A string in double quotes.</summary>
    String,

    /// <summary>Any other single character.</summary>
    Punctuation
}

/// <summary>
///     One token as the reader cut it: its kind; its text (a string's text without its quotes, each backslash escape
///     taken); the reader's line (LF only, the line every existing consumer reads); and its span in the Latin-1 text,
///     which is the file's byte span too, one byte one character (a string's span includes both quotes; an unterminated
///     string runs to the end of the text). The install's binary files are LITTLE-endian (the N-Gage's ARM); nothing
///     here reads them.
/// </summary>
/// <param name="Kind">The token's form.</param>
/// <param name="Text">The token's text.</param>
/// <param name="Line">The reader's 1-based line (LF only).</param>
/// <param name="Offset">The first character of the token in the text.</param>
/// <param name="Length">The token's characters in the text.</param>
internal readonly record struct ShadowkeySimkinToken(
    ShadowkeySimkinTokenKind Kind, string Text, int Line, int Offset, int Length)
{
    /// <summary>Whether this is the punctuation <paramref name="punctuation" />.</summary>
    /// <param name="punctuation">The one-character text.</param>
    /// <returns>True for that punctuation.</returns>
    public bool Is(string punctuation)
    {
        return Kind == ShadowkeySimkinTokenKind.Punctuation && string.Equals(Text, punctuation, StringComparison.Ordinal);
    }
}

/// <summary>What the member walk made of a member it met.</summary>
internal enum ShadowkeySimkinMemberKind
{
    /// <summary>A method the reader keeps (it is in <see cref="ShadowkeySimkinScript.Methods" />).</summary>
    Method,

    /// <summary>A later method of a name already kept (ordinal): not read; the first is kept.</summary>
    LaterMethod,

    /// <summary><c>NAME[ (params)</c> with no <c>{</c> after the <c>)</c>: skipped to the next <c>]</c>.</summary>
    MethodWithoutBody,

    /// <summary><c>NAME[ (params</c> whose parameters run to the end of its member (a Tolerated note).</summary>
    Unfinished,

    /// <summary><c>NAME[ value ]</c> whose value does not start with <c>(</c>.</summary>
    Field
}

/// <summary>
///     One member the walk met, in file order: its name (the label as simkin.dll cuts it, which may hold <c>-:/._\~</c>,
///     so a commented-out <c>//OnDetect</c> is a member of that name), what the walk made of it, its parameter names (none
///     for a field), the reader's line of its name (LF only), and its source span in the Latin-1 text (a byte span: one
///     byte one character) from the first character of its name to the end of its closing <c>]</c>. The install's binary
///     files are LITTLE-endian (the N-Gage's ARM); nothing here reads them.
/// </summary>
/// <param name="Name">The member name.</param>
/// <param name="Kind">What the walk made of it.</param>
/// <param name="Parameters">The parameter names; none for a field.</param>
/// <param name="Line">The reader's 1-based line of the name (LF only).</param>
/// <param name="SourceStart">The first character of the name.</param>
/// <param name="SourceLength">From the name to the end of the closing <c>]</c>.</param>
internal sealed record ShadowkeySimkinMember(
    string Name, ShadowkeySimkinMemberKind Kind, IReadOnlyList<string> Parameters, int Line, int SourceStart,
    int SourceLength);

/// <summary>Where the walk skipped a run of tokens.</summary>
internal enum ShadowkeySimkinSkipKind
{
    /// <summary>Before the first <c>{</c> of the file.</summary>
    BeforeList,

    /// <summary>
    ///     In the member list, between its members: what is not a label followed by its <c>[ ]</c> at the list's own level
    ///     (a label with no data, a nested <c>{ }</c> node, a <c>[ ]</c> with no label); each such stretch is one run.
    /// </summary>
    MemberLevel,

    /// <summary>After a method body's closing <c>}</c>, up to (not including) its member's <c>]</c>.</summary>
    BetweenBodyAndBracket,

    /// <summary>After the <c>)</c> of a method with no body, up to (not including) its member's <c>]</c>.</summary>
    MethodWithoutBody,

    /// <summary>After the <c>}</c> that closes the member list, to the end of the file: simkin.dll's reader stops there.</summary>
    AfterList
}

/// <summary>
///     One run of tokens the walk skipped: where, how many, the reader's line of its first token (LF only), its source
///     span in the Latin-1 text (first token's start to last token's end; a byte span), whether every token is an
///     identifier (a fact; what Simkin makes of such names is not read), and a preview: the first eight tokens' texts
///     joined by one space (a string token in double quotes around its text; every control character written as
///     <c>\x</c> and two hex digits, so the preview is one line), then " ..." when there are more than eight; a
///     preview longer than 120 characters is cut to its first 117 characters followed by "...". <see cref="Tokens" />
///     holds the run's tokens only when the parse was asked to keep tokens. The install's binary files are
///     LITTLE-endian (the N-Gage's ARM); nothing here reads them.
/// </summary>
/// <param name="Kind">Where the walk was.</param>
/// <param name="TokenCount">The tokens of the run, 1 or more.</param>
/// <param name="Line">The reader's 1-based line of the first token (LF only).</param>
/// <param name="SourceStart">The first character of the first token.</param>
/// <param name="SourceLength">To the end of the last token.</param>
/// <param name="AllIdentifiers">Whether every token of the run is an identifier.</param>
/// <param name="Preview">The run's first tokens on one line.</param>
internal sealed record ShadowkeySimkinSkippedRun(
    ShadowkeySimkinSkipKind Kind, int TokenCount, int Line, int SourceStart, int SourceLength, bool AllIdentifiers,
    string Preview)
{
    /// <summary>The run's tokens when the parse kept tokens; empty otherwise.</summary>
    public IReadOnlyList<ShadowkeySimkinToken> Tokens { get; init; } = [];
}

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
///         Members follow simkin.dll's own tree reader (its rule Read in the DLL and Emulated under Unicorn on 2026-12-18;
///         docs/formats/reference/shadowkey.md "How the game reads a script file"), on the raw characters, before any
///         token: from the file's first <c>{</c>, outside brackets only a letter or digit, white space, one of
///         <c>- : / . _ \ ~</c> (a label's characters) or <c>[ { }</c> may stand; a <c>[</c> opens a data run that ends
///         at the <c>]</c> bringing the bracket count back to zero, a backslash taking the next character literally, so
///         a <c>]</c> in a string or a comment ends it too; the read stops when the <c>{</c> that opened the list is
///         closed, and what follows is ignored. A file that breaks the rule (another character outside brackets, the
///         end inside a data run or inside an open <c>{</c>) is refused by the game, which then holds no member and
///         runs none of them: it is not parsed, its <see cref="Refusal" /> starting <see cref="GameRefusalPrefix" />. A
///         member is a label followed by its data run at the list's own level; a data run whose first character that is
///         not white space is <c>(</c> is a method, <c>NAME[ (params) { body } ]</c>, read from the tokens of the run
///         alone; any other is a field. The first method of a name is kept (simkin.dll keeps both; which one a call
///         reaches is not read). A file with no <c>{</c> or no method is not parsed either (<see cref="IsParsed" />
///         false, with the reason). In a method, parameters or a body that do not close inside the member are kept to
///         the member's end with a <c>Tolerated</c> note (<see cref="IsTolerated" />). Every token the walk passes over
///         is listed in <see cref="SkippedRuns" />, never as a note of its own in <see cref="Notes" />. Retail (measured
///         2026-12-18 over the 1,535 scripts by a walk of this rule written apart from this code): 3 files refused by the
///         game and 5 with no <c>{</c>; 4,245 methods kept, 5 later methods of a kept name, 8 methods with no body (7 of
///         them commented out line by line under a label such as <c>//OnDetect</c>) and 620 fields; 1 file tolerated
///         (crypt2\pedestal_entity.s); skipped, 114 tokens at member level in 33 runs, 8 after the list in 7, 71 between
///         a body and its <c>]</c> in 2 and 7 in a member with no body in 1. <see cref="Members" /> lists every member
///         the walk met, kept or not. Note lines count LF only, as
///         <see cref="ShadowkeySimkinToken.Line" /> does.
///     </para>
///     <para>
///         Tokens (<see cref="ShadowkeySimkinToken" />) carry their offset and length in the Latin-1 text, which is the
///         file's byte span too. A parse keeps a method's body tokens only when asked (<see cref="ParseText" /> with
///         keepTokens); <see cref="Parse(ReadOnlySpan{byte}, string)" /> keeps none.
///     </para>
///     <para>
///         Bounds: at most <see cref="MaximumBytes" /> (the largest retail script is 21,784 bytes; the 1,535 files hold
///         1,057,138) and <see cref="MaximumTokens" />; past either the script is not parsed, never read partly.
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

    /// <summary>The start of <see cref="Refusal" /> for a file simkin.dll's reader refuses.</summary>
    public const string GameRefusalPrefix = "simkin.dll refuses the file: ";

    /// <summary>The block keywords whose blocks make a call conditional.</summary>
    private static readonly HashSet<string> ConditionKeywords =
        new(["if", "while", "else", "for", "switch", "foreach"], StringComparer.Ordinal);

    /// <summary>The keywords followed by a parenthesized condition, never a call.</summary>
    private static readonly HashSet<string> ConditionHeads =
        new(["if", "while", "for", "switch", "foreach"], StringComparer.Ordinal);

    private ShadowkeySimkinScript(string name, bool isParsed, string? refusal, IReadOnlyList<ShadowkeySimkinMethod> methods,
        IReadOnlyList<string> notes, IReadOnlyList<ShadowkeySimkinMember> members,
        IReadOnlyList<ShadowkeySimkinSkippedRun> skipped)
    {
        Name = name;
        IsParsed = isParsed;
        Refusal = refusal;
        Methods = methods;
        Notes = notes;
        Members = members;
        SkippedRuns = skipped;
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

    /// <summary>Every member the walk met, in file order: methods kept and not, and fields.</summary>
    public IReadOnlyList<ShadowkeySimkinMember> Members { get; }

    /// <summary>
    ///     Every run of tokens the walk skipped, in file order. Never in <see cref="Notes" />: the notes decide
    ///     <see cref="IsTolerated" />.
    /// </summary>
    public IReadOnlyList<ShadowkeySimkinSkippedRun> SkippedRuns { get; }

    /// <summary>The tokens in <see cref="SkippedRuns" />.</summary>
    public int SkippedTokens => SkippedRuns.Sum(static run => run.TokenCount);

    /// <summary>The first method of a name, compared without case, or null.</summary>
    /// <param name="name">The member name.</param>
    /// <returns>The method, or null.</returns>
    public ShadowkeySimkinMethod? Method(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return Methods.FirstOrDefault(method => string.Equals(method.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Parses one script (see the type remarks); never throws for its content. Keeps no token.</summary>
    /// <param name="bytes">The file's bytes.</param>
    /// <param name="name">The script's name, for the notes.</param>
    /// <returns>The script.</returns>
    public static ShadowkeySimkinScript Parse(ReadOnlySpan<byte> bytes, string name)
    {
        return Parse(bytes, name, false);
    }

    /// <summary>Parses one script; with <paramref name="keepTokens" /> each method keeps its body tokens.</summary>
    /// <param name="bytes">The file's bytes.</param>
    /// <param name="name">The script's name, for the notes.</param>
    /// <param name="keepTokens">Whether each method keeps its body tokens and each skipped run its tokens.</param>
    /// <returns>The script.</returns>
    internal static ShadowkeySimkinScript Parse(ReadOnlySpan<byte> bytes, string name, bool keepTokens)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (bytes.Length > MaximumBytes)
        {
            return Unreadable(name, string.Create(CultureInfo.InvariantCulture,
                $"the script is {bytes.Length} bytes, more than the reader's {MaximumBytes}-byte budget"));
        }

        return ParseText(Encoding.Latin1.GetString(bytes), name, keepTokens);
    }

    /// <summary>
    ///     Parses the Latin-1 text of one script (one character per byte, so the text's length is the file's byte count);
    ///     the same rules and budgets as Parse, so a caller that holds the text decodes it once.
    /// </summary>
    /// <param name="text">The file's bytes as Latin-1.</param>
    /// <param name="name">The script's name, for the notes.</param>
    /// <param name="keepTokens">Whether each method keeps its body tokens and each skipped run its tokens.</param>
    /// <returns>The script.</returns>
    internal static ShadowkeySimkinScript ParseText(string text, string name, bool keepTokens)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(name);
        if (text.Length > MaximumBytes)
        {
            return Unreadable(name, string.Create(CultureInfo.InvariantCulture,
                $"the script is {text.Length} bytes, more than the reader's {MaximumBytes}-byte budget"));
        }

        if (!Tokenize(text, 0, text.Length, 1, []))
        {
            return Unreadable(name, string.Create(CultureInfo.InvariantCulture,
                $"the script holds more than {MaximumTokens} tokens"));
        }

        var open = text.IndexOf('{', StringComparison.Ordinal);
        if (open < 0)
        {
            return Unreadable(name, "no '{' opens the member list");
        }

        var items = new List<TreeItem>();
        if (ReadTree(text, open, items, out var listEnd) is { } refusal)
        {
            return Unreadable(name, GameRefusalPrefix + refusal);
        }

        var notes = new List<string>();
        var methods = new List<ShadowkeySimkinMethod>();
        var log = new WalkLog(keepTokens);
        log.Skip(Segment(text, 0, open), ShadowkeySimkinSkipKind.BeforeList);
        foreach (var item in items)
        {
            if (item.RunStart < 0)
            {
                log.Skip(Segment(text, item.Start, item.End), ShadowkeySimkinSkipKind.MemberLevel);
                continue;
            }

            var label = new ShadowkeySimkinToken(ShadowkeySimkinTokenKind.Identifier, text[item.Start..item.LabelEnd],
                LineAt(text, item.Start), item.Start, item.LabelEnd - item.Start);
            if (StartsMethod(text, item.RunStart + 1, item.End - 1))
            {
                ReadMethod(Segment(text, item.RunStart + 1, item.End - 1), label, item.End, methods, notes, log);
            }
            else
            {
                log.Member(label, ShadowkeySimkinMemberKind.Field, [], item.End);
            }
        }

        log.Skip(Segment(text, listEnd, text.Length), ShadowkeySimkinSkipKind.AfterList);
        return methods.Count == 0
            ? new ShadowkeySimkinScript(name, false, "the member list holds no method", [], notes.AsReadOnly(),
                log.Members.AsReadOnly(), log.Skipped.AsReadOnly())
            : new ShadowkeySimkinScript(name, true, null, methods.AsReadOnly(), notes.AsReadOnly(),
                log.Members.AsReadOnly(), log.Skipped.AsReadOnly());
    }

    /// <summary>A script that was not read (past a budget, or its file does not open), with the reason.</summary>
    /// <param name="name">The script's name.</param>
    /// <param name="reason">Why it was not read.</param>
    /// <returns>The unparsed script.</returns>
    public static ShadowkeySimkinScript Unreadable(string name, string reason)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(reason);
        return new ShadowkeySimkinScript(name, false, reason, [], [], [], []);
    }

    /// <summary>
    ///     Reads one method member from the tokens of its data run (the first is its <c>(</c>); the member ends at
    ///     <paramref name="end" />, just past its <c>]</c>.
    /// </summary>
    private static void ReadMethod(List<ShadowkeySimkinToken> tokens, ShadowkeySimkinToken nameToken, int end,
        List<ShadowkeySimkinMethod> methods, List<string> notes, WalkLog log)
    {
        var culture = CultureInfo.InvariantCulture;
        var parameters = new List<string>();
        var j = 1;
        while (j < tokens.Count && !tokens[j].Is(")"))
        {
            if (tokens[j].Kind == ShadowkeySimkinTokenKind.Identifier)
            {
                parameters.Add(tokens[j].Text);
            }

            j++;
        }

        if (j >= tokens.Count)
        {
            notes.Add(ToleratedPrefix + string.Create(culture,
                $"the parameters of '{nameToken.Text}' (line {nameToken.Line}) run to the end of its member"));
            log.Member(nameToken, ShadowkeySimkinMemberKind.Unfinished, parameters, end);
            return;
        }

        j++;
        if (j >= tokens.Count || !tokens[j].Is("{"))
        {
            notes.Add(string.Create(culture, $"'{nameToken.Text}' (line {nameToken.Line}) has no body and is skipped"));
            log.Skip(tokens, ShadowkeySimkinSkipKind.MethodWithoutBody, j, tokens.Count);
            log.Member(nameToken, ShadowkeySimkinMemberKind.MethodWithoutBody, parameters, end);
            return;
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
        var later = methods.Exists(method => string.Equals(method.Name, nameToken.Text, StringComparison.Ordinal));
        if (later)
        {
            notes.Add(string.Create(culture,
                $"a later member '{nameToken.Text}' (line {nameToken.Line}) is ignored; the first is kept"));
        }

        if (ended)
        {
            notes.Add(ToleratedPrefix + string.Create(culture,
                $"the body of '{nameToken.Text}' (line {nameToken.Line}) does not close inside its member"));
        }
        else
        {
            log.Skip(tokens, ShadowkeySimkinSkipKind.BetweenBodyAndBracket, j + 1, tokens.Count);
        }

        Keep(nameToken, parameters, body, later, end, methods, log);
    }

    /// <summary>
    ///     Records the method member ending at <paramref name="end" /> and, unless it is a later member of a kept name,
    ///     adds the method with its span and, when the log keeps tokens, its body tokens and the index of each call's
    ///     name token. A later member's calls are not computed, as before.
    /// </summary>
    private static void Keep(ShadowkeySimkinToken nameToken, List<string> parameters,
        List<ShadowkeySimkinToken> body, bool later, int end, List<ShadowkeySimkinMethod> methods, WalkLog log)
    {
        log.Member(nameToken, later ? ShadowkeySimkinMemberKind.LaterMethod : ShadowkeySimkinMemberKind.Method,
            parameters, end);
        if (later)
        {
            return;
        }

        var member = log.Members[^1];
        var nameTokens = new List<int>();
        var calls = Calls(body, parameters, nameTokens);
        methods.Add(new ShadowkeySimkinMethod(nameToken.Text, parameters.AsReadOnly(), nameToken.Line, calls)
        {
            SourceStart = member.SourceStart,
            SourceLength = member.SourceLength,
            TokensKept = log.KeepTokens,
            BodyTokens = log.KeepTokens ? body.AsReadOnly() : [],
            CallNameTokens = log.KeepTokens ? nameTokens.AsReadOnly() : []
        });
    }

    /// <summary>
    ///     simkin.dll's tree reader over the raw text from the list's opening <c>{</c> at <paramref name="open" /> (see
    ///     the type remarks): adds the list's own members (a label and its data run) and the stretches between them to
    ///     <paramref name="items" /> in file order, sets <paramref name="listEnd" /> just past the <c>}</c> that closes
    ///     the list, and returns null; or returns why the game refuses the file.
    /// </summary>
    private static string? ReadTree(string text, int open, List<TreeItem> items, out int listEnd)
    {
        var culture = CultureInfo.InvariantCulture;
        listEnd = text.Length;
        var depth = 1;
        var gapStart = open + 1;
        var labelStart = -1;
        var labelEnd = -1;
        var i = open + 1;
        while (i < text.Length)
        {
            var c = text[i];
            if (IsSimkinSpace(c))
            {
                i++;
                continue;
            }

            if (c == '[')
            {
                var runStart = i;
                var brackets = 1;
                i++;
                while (i < text.Length && brackets > 0)
                {
                    var d = text[i];
                    if (d == '\\')
                    {
                        i += 2;
                        continue;
                    }

                    if (d == '[')
                    {
                        brackets++;
                    }
                    else if (d == ']')
                    {
                        brackets--;
                    }

                    i++;
                }

                if (brackets > 0)
                {
                    return string.Create(culture, $"the file ends inside the '[' on line {LineAt(text, runStart)}");
                }

                if (depth == 1 && labelStart >= 0)
                {
                    AddStretch(items, gapStart, labelStart);
                    items.Add(new TreeItem(labelStart, labelEnd, runStart, i));
                    gapStart = i;
                }

                labelStart = -1;
                continue;
            }

            if (c == '{')
            {
                labelStart = -1;
                depth++;
                i++;
                continue;
            }

            if (c == '}')
            {
                labelStart = -1;
                depth--;
                i++;
                if (depth == 0)
                {
                    AddStretch(items, gapStart, i - 1);
                    listEnd = i;
                    return null;
                }

                continue;
            }

            if (IsLabelCharacter(c))
            {
                labelStart = i;
                while (i < text.Length && IsLabelCharacter(text[i]))
                {
                    i++;
                }

                labelEnd = i;
                continue;
            }

            return string.Create(culture,
                $"{Describe(c)} on line {LineAt(text, i)} stands outside brackets, where only a letter, a digit, white space or one of - : / . _ \\ ~ [ {{ }} may");
        }

        return "the file ends inside an open '{'";
    }

    /// <summary>Adds the stretch text[start..end) between members when it is not empty.</summary>
    private static void AddStretch(List<TreeItem> items, int start, int end)
    {
        if (end > start)
        {
            items.Add(new TreeItem(start, start, -1, end));
        }
    }

    /// <summary>The white space simkin.dll's reader passes over outside brackets.</summary>
    private static bool IsSimkinSpace(char c)
    {
        return c is ' ' or '\t' or '\n' or '\r' or '\f' or '\v';
    }

    /// <summary>A character of a label: an ASCII letter or digit, or one of <c>- : / . _ \ ~</c>.</summary>
    private static bool IsLabelCharacter(char c)
    {
        return char.IsAsciiLetterOrDigit(c) || c is '-' or ':' or '/' or '.' or '_' or '\\' or '~';
    }

    /// <summary>Whether the first character of text[start..end) that is not white space is <c>(</c>.</summary>
    private static bool StartsMethod(string text, int start, int end)
    {
        for (var i = start; i < end; i++)
        {
            if (!IsSimkinSpace(text[i]))
            {
                return text[i] == '(';
            }
        }

        return false;
    }

    /// <summary>A character for a refusal: itself in quotes when printable ASCII, else its code point.</summary>
    private static string Describe(char c)
    {
        return c is >= ' ' and <= '~'
            ? "'" + c + "'"
            : string.Create(CultureInfo.InvariantCulture, $"the character U+{(int)c:X4}");
    }

    /// <summary>The reader's 1-based line (LF only) of the character at <paramref name="offset" />.</summary>
    private static int LineAt(string text, int offset)
    {
        return text.AsSpan(0, offset).Count('\n') + 1;
    }

    /// <summary>The tokens of text[start..end) alone, with their offsets and lines in the whole text.</summary>
    private static List<ShadowkeySimkinToken> Segment(string text, int start, int end)
    {
        var tokens = new List<ShadowkeySimkinToken>();
        _ = Tokenize(text, start, end, LineAt(text, start), tokens);
        return tokens;
    }

    /// <summary>
    ///     Every call of a body (see <see cref="ShadowkeySimkinCall" />); <paramref name="nameTokens" /> receives, per call
    ///     in order, the index of its name token in the body.
    /// </summary>
    private static IReadOnlyList<ShadowkeySimkinCall> Calls(List<ShadowkeySimkinToken> body, List<string> parameters,
        List<int> nameTokens)
    {
        var calls = new List<ShadowkeySimkinCall>();
        var stack = new List<(int Id, string Kind, int Open)>();
        var next = 0;
        string? pending = null;
        for (var k = 0; k < body.Count; k++)
        {
            var token = body[k];
            if (token.Kind == ShadowkeySimkinTokenKind.Identifier && ConditionKeywords.Contains(token.Text))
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
            else if (token.Kind == ShadowkeySimkinTokenKind.Identifier && k + 1 < body.Count && body[k + 1].Is("(") &&
                     !ConditionHeads.Contains(token.Text))
            {
                calls.Add(Call(body, k, stack, parameters, calls.Count));
                nameTokens.Add(k);
            }
        }

        return calls.AsReadOnly();
    }

    private static ShadowkeySimkinCall Call(List<ShadowkeySimkinToken> body, int k,
        List<(int Id, string Kind, int Open)> stack,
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

                if (depth == 0 && x.Kind == ShadowkeySimkinTokenKind.Punctuation &&
                    x.Text is ";" or "{" or "}" or "=" or "," or "!")
                {
                    break;
                }

                parts.Add(x.Text);
            }

            parts.Reverse();
            receiver = string.Concat(parts);
        }

        var arguments = new List<ShadowkeySimkinArgument>();
        var current = new List<ShadowkeySimkinToken>();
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
    private static List<ShadowkeySimkinToken>? Condition(List<ShadowkeySimkinToken> body, int open)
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
    private static (string Parameter, string Label)? LabelTest(List<ShadowkeySimkinToken> condition,
        List<string> parameters)
    {
        var compared = condition.Where(static token => !token.Is("=")).ToList();
        var equals = condition.Count - compared.Count;
        if (compared.Count != 2 || equals is < 1 or > 2)
        {
            return null;
        }

        var (first, second) = (compared[0], compared[1]);
        var (identifier, text) =
            first.Kind == ShadowkeySimkinTokenKind.Identifier && second.Kind == ShadowkeySimkinTokenKind.String
                ? (first, second)
                : (second, first);
        if (identifier.Kind != ShadowkeySimkinTokenKind.Identifier || text.Kind != ShadowkeySimkinTokenKind.String ||
            !parameters.Exists(name => string.Equals(name, identifier.Text, StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }

        return (identifier.Text, text.Text);
    }

    /// <summary>An argument from its tokens (see <see cref="ShadowkeySimkinArgumentKind" />).</summary>
    private static ShadowkeySimkinArgument Argument(List<ShadowkeySimkinToken> tokens)
    {
        if (tokens.Count == 1 && tokens[0].Kind == ShadowkeySimkinTokenKind.String)
        {
            return new ShadowkeySimkinArgument(ShadowkeySimkinArgumentKind.String, 0, tokens[0].Text);
        }

        if (tokens.Count == 1 && tokens[0].Kind == ShadowkeySimkinTokenKind.Identifier &&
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
    private static long? Fold(List<ShadowkeySimkinToken> tokens)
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

                if (k >= tokens.Count || tokens[k].Kind != ShadowkeySimkinTokenKind.Number ||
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
    private static string Text(List<ShadowkeySimkinToken> tokens)
    {
        var builder = new StringBuilder();
        foreach (var token in tokens)
        {
            if (token.Kind == ShadowkeySimkinTokenKind.String)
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

    /// <summary>
    ///     Splits text[start..end) into tokens, the first on line <paramref name="line" />; a comment or a string that
    ///     reaches <paramref name="end" /> ends there. False past <see cref="MaximumTokens" />.
    /// </summary>
    private static bool Tokenize(string text, int start, int end, int line, List<ShadowkeySimkinToken> tokens)
    {
        var i = start;
        while (i < end)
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

            if (c == '/' && i + 1 < end && text[i + 1] == '/')
            {
                while (i < end && text[i] is not ('\r' or '\n'))
                {
                    i++;
                }

                continue;
            }

            if (c == '/' && i + 1 < end && text[i + 1] == '*')
            {
                var close = text.IndexOf("*/", i + 2, end - (i + 2), StringComparison.Ordinal);
                close = close < 0 ? end : close + 2;
                for (var n = i; n < close; n++)
                {
                    if (text[n] == '\n')
                    {
                        line++;
                    }
                }

                i = close;
                continue;
            }

            if (c == '"')
            {
                var first = line;
                var value = new StringBuilder();
                var j = i + 1;
                while (j < end && text[j] != '"')
                {
                    if (text[j] == '\\' && j + 1 < end)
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

                tokens.Add(new ShadowkeySimkinToken(ShadowkeySimkinTokenKind.String, value.ToString(), first, i,
                    Math.Min(j + 1, end) - i));
                i = j + 1;
                continue;
            }

            if (char.IsLetter(c) || c == '_')
            {
                var j = i;
                while (j < end && (char.IsLetterOrDigit(text[j]) || text[j] == '_'))
                {
                    j++;
                }

                tokens.Add(new ShadowkeySimkinToken(ShadowkeySimkinTokenKind.Identifier, text[i..j], line, i, j - i));
                i = j;
                continue;
            }

            if (char.IsAsciiDigit(c))
            {
                var j = i;
                while (j < end && (char.IsLetterOrDigit(text[j]) || text[j] == '.'))
                {
                    j++;
                }

                tokens.Add(new ShadowkeySimkinToken(ShadowkeySimkinTokenKind.Number, text[i..j], line, i, j - i));
                i = j;
                continue;
            }

            tokens.Add(new ShadowkeySimkinToken(ShadowkeySimkinTokenKind.Punctuation, c.ToString(), line, i, 1));
            i++;
        }

        return tokens.Count <= MaximumTokens;
    }

    /// <summary>A member of the list (a label and its data run) or, when RunStart is negative, a stretch between members.</summary>
    /// <param name="Start">The label's first character, or the stretch's.</param>
    /// <param name="LabelEnd">Just past the label (a stretch: its start).</param>
    /// <param name="RunStart">The data run's <c>[</c>, or -1 for a stretch.</param>
    /// <param name="End">Just past the data run's <c>]</c>, or the stretch's end.</param>
    private readonly record struct TreeItem(int Start, int LabelEnd, int RunStart, int End);

    /// <summary>What the walk met, recorded beside it; it decides nothing.</summary>
    /// <param name="keepTokens">Whether runs and methods keep their tokens.</param>
    private sealed class WalkLog(bool keepTokens)
    {
        private const int PreviewTokens = 8;
        private const int MaximumPreviewCharacters = 120;

        public bool KeepTokens { get; } = keepTokens;

        public List<ShadowkeySimkinMember> Members { get; } = [];

        public List<ShadowkeySimkinSkippedRun> Skipped { get; } = [];

        /// <summary>Records all of <paramref name="tokens" /> as one run; nothing when there is none.</summary>
        public void Skip(List<ShadowkeySimkinToken> tokens, ShadowkeySimkinSkipKind kind)
        {
            Skip(tokens, kind, 0, tokens.Count);
        }

        /// <summary>Records tokens[first..end) as one run; nothing when first is negative or end is not above first.</summary>
        public void Skip(List<ShadowkeySimkinToken> tokens, ShadowkeySimkinSkipKind kind, int first, int end)
        {
            if (first < 0 || end <= first)
            {
                return;
            }

            var allIdentifiers = true;
            for (var i = first; i < end; i++)
            {
                if (tokens[i].Kind != ShadowkeySimkinTokenKind.Identifier)
                {
                    allIdentifiers = false;
                    break;
                }
            }

            var start = tokens[first].Offset;
            var last = tokens[end - 1];
            Skipped.Add(new ShadowkeySimkinSkippedRun(kind, end - first, tokens[first].Line, start,
                last.Offset + last.Length - start, allIdentifiers, Preview(tokens, first, end))
            {
                Tokens = KeepTokens ? tokens.GetRange(first, end - first).AsReadOnly() : []
            });
        }

        /// <summary>Records a member spanning from its name to <paramref name="end" />, just past its <c>]</c>.</summary>
        public void Member(ShadowkeySimkinToken name, ShadowkeySimkinMemberKind kind, IReadOnlyList<string> parameters,
            int end)
        {
            Members.Add(new ShadowkeySimkinMember(name.Text, kind, parameters.ToArray(), name.Line, name.Offset,
                end - name.Offset));
        }

        /// <summary>The first eight tokens on one line (see <see cref="ShadowkeySimkinSkippedRun" />).</summary>
        private static string Preview(List<ShadowkeySimkinToken> tokens, int first, int end)
        {
            var builder = new StringBuilder();
            var shown = Math.Min(end - first, PreviewTokens);
            for (var i = 0; i < shown; i++)
            {
                if (i > 0)
                {
                    builder.Append(' ');
                }

                var token = tokens[first + i];
                var text = ShadowkeySimkinLines.Escape(token.Text);
                if (token.Kind == ShadowkeySimkinTokenKind.String)
                {
                    builder.Append('"').Append(text).Append('"');
                }
                else
                {
                    builder.Append(text);
                }
            }

            if (end - first > PreviewTokens)
            {
                builder.Append(" ...");
            }

            var preview = builder.ToString();
            return preview.Length > MaximumPreviewCharacters
                ? preview[..(MaximumPreviewCharacters - 3)] + "..."
                : preview;
        }
    }
}
