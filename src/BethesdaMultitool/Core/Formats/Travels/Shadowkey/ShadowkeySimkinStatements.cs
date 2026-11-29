using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Travels.Shadowkey;

/// <summary>The kind of one block of a Simkin method body (<see cref="ShadowkeySimkinStatements" />).</summary>
internal enum ShadowkeySimkinBlockKind
{
    /// <summary>The method body itself, between its outer braces (Id 0).</summary>
    Body,

    /// <summary>A <c>{</c> after <c>if ( ... )</c>.</summary>
    If,

    /// <summary>A <c>{</c> directly after <c>else</c>.</summary>
    Else,

    /// <summary>A <c>{</c> after <c>while ( ... )</c>.</summary>
    While,

    /// <summary>A <c>{</c> after <c>for ( ... )</c>.</summary>
    For,

    /// <summary>A <c>{</c> after <c>foreach ( ... )</c>.</summary>
    Foreach,

    /// <summary>A <c>{</c> after <c>switch ( ... )</c>.</summary>
    Switch,

    /// <summary>A <c>{</c> that closes a <c>case</c> label.</summary>
    Case,

    /// <summary>Any other <c>{</c>.</summary>
    Block
}

/// <summary>
///     One block of a method body. Id 0 is the body; the others are numbered in the order of their opening braces.
///     The scripts are Latin-1 text, one byte one character, so every offset here is a byte offset in the file too (the
///     install's binary files are LITTLE-endian, the N-Gage's ARM; nothing here reads them).
/// </summary>
/// <param name="Id">0 for the body, then 1, 2, ... in the order of the opening braces.</param>
/// <param name="ParentId">The block that holds this one; -1 for the body.</param>
/// <param name="Kind">What opened the block.</param>
/// <param name="Head">
///     The source between the head's parentheses (if, while, for, foreach, switch) or between <c>case</c> and the
///     <c>{</c> (case), verbatim; null for the body, an else and a block.
/// </param>
/// <param name="HeadStart">The first character of <paramref name="Head" /> in the text; -1 when there is none.</param>
/// <param name="HeadLength">The characters of <paramref name="Head" />; 0 when there is none.</param>
/// <param name="HeadFirstToken">
///     The first body token between those parentheses (or after <c>case</c>); for an empty head (<c>if () {</c>) the
///     index of its <c>)</c>, with <paramref name="HeadTokenCount" /> 0; -1 for the body, an else and a block.
/// </param>
/// <param name="HeadTokenCount">The body tokens between those parentheses (or after <c>case</c>).</param>
/// <param name="KeywordToken">
///     The body-token index of its keyword (if, else, case and the others); -1 for the body and a block.
/// </param>
/// <param name="OpenToken">The body-token index of its <c>{</c>; -1 for the body.</param>
/// <param name="CloseToken">
///     The body-token index of its <c>}</c>; the body's token count when it never closes (and for the body).
/// </param>
/// <param name="ElseOf">
///     For an else, the If whose <c>}</c> is the token right before the <c>else</c> in the same parent; else null.
/// </param>
/// <param name="CaseOf">
///     For a case, the nearest enclosing switch block; null for any other block and for a case outside a switch (no
///     note is kept for that).
/// </param>
/// <param name="Depth">0 for the body, 1 for a block directly in the body, and so on.</param>
internal sealed record ShadowkeySimkinBlock(
    int Id, int ParentId, ShadowkeySimkinBlockKind Kind, string? Head, int HeadStart, int HeadLength,
    int HeadFirstToken, int HeadTokenCount, int KeywordToken, int OpenToken, int CloseToken, int? ElseOf, int? CaseOf,
    int Depth);

/// <summary>The kind of one statement of a Simkin method body (<see cref="ShadowkeySimkinStatements" />).</summary>
internal enum ShadowkeySimkinStatementKind
{
    /// <summary>One call chain whose last element is called, alone or assigned to a target.</summary>
    Call,

    /// <summary>A target, one free <c>=</c> and a value that is not one call chain.</summary>
    Assignment,

    /// <summary>A statement whose first token is <c>return</c>.</summary>
    Return,

    /// <summary>Anything else.</summary>
    Other,

    /// <summary>A statement whose parenthesis depth at its last token is above 0.</summary>
    Unclosed
}

/// <summary>
///     One statement of a method body, in source order. Its offsets are in the Latin-1 text, one byte one character, so
///     they are byte offsets in the file too (the install's binary files are LITTLE-endian, which nothing here reads).
/// </summary>
/// <param name="Ordinal">The statement's position in the method, from 0.</param>
/// <param name="Kind">What the statement is.</param>
/// <param name="BlockId">The block that directly holds it.</param>
/// <param name="FirstToken">The body-token index of its first token.</param>
/// <param name="TokenCount">Its tokens, the ending <c>;</c> included.</param>
/// <param name="SourceStart">The first character of its first token in the text.</param>
/// <param name="SourceLength">From there to the end of its last token.</param>
/// <param name="CallOrdinal">For a Call, the ordinal in the method's Calls of the chain's last call; else null.</param>
/// <param name="AssignedTo">For a Call whose result is assigned, the target's source, verbatim; else null.</param>
/// <param name="Target">For an Assignment, the source before its free <c>=</c>, verbatim; else null.</param>
/// <param name="Value">
///     For an Assignment, the source after its free <c>=</c> without the ending <c>;</c>; for a Return, the source after
///     <c>return</c> without the <c>;</c>, null when nothing follows; else null.
/// </param>
internal sealed record ShadowkeySimkinStatement(
    int Ordinal, ShadowkeySimkinStatementKind Kind, int BlockId, int FirstToken, int TokenCount, int SourceStart,
    int SourceLength, int? CallOrdinal, string? AssignedTo, string? Target, string? Value);

/// <summary>Where one call of the method stands.</summary>
/// <param name="CallOrdinal">The call's ordinal in the method's Calls.</param>
/// <param name="StatementOrdinal">The statement whose tokens hold the call's name; null when the name lies in a head.</param>
/// <param name="HeadBlockId">The block whose head holds the call's name; null when it lies in a statement.</param>
/// <param name="IsFinal">Whether the call is its statement's <see cref="ShadowkeySimkinStatement.CallOrdinal" />.</param>
/// <param name="IsClosed">Whether the <c>(</c> after its name has a matching <c>)</c> in the body tokens.</param>
internal sealed record ShadowkeySimkinCallPlace(
    int CallOrdinal, int? StatementOrdinal, int? HeadBlockId, bool IsFinal, bool IsClosed);

/// <summary>
///     A method's blocks (the body first), statements and call places, or why it is unstructured (then all three and
///     the notes are empty), and the notes of the cut. Every line in Unstructured and Notes counts CR LF, LF and a lone
///     CR each as one line end (<see cref="ShadowkeySimkinLines" />).
/// </summary>
/// <param name="Blocks">The blocks in Id order; the body is Blocks[0].</param>
/// <param name="Statements">The statements in source order.</param>
/// <param name="CallPlaces">One place per entry of the method's Calls, in that order.</param>
/// <param name="Unstructured">Why the method has no structure (the reason, then <c> at line N</c>), or null.</param>
/// <param name="Notes">What the cut noted (an else that follows no if block).</param>
internal sealed record ShadowkeySimkinBody(
    IReadOnlyList<ShadowkeySimkinBlock> Blocks, IReadOnlyList<ShadowkeySimkinStatement> Statements,
    IReadOnlyList<ShadowkeySimkinCallPlace> CallPlaces, string? Unstructured, IReadOnlyList<string> Notes);

/// <summary>
///     The blocks and statements of one Simkin method, cut from the tokens its parse kept
///     (<see cref="ShadowkeySimkinMethod.BodyTokens" />). Not an interpreter, and no second lexer: it reads those tokens,
///     and the text only to copy a head's or a statement's source. The scripts are Latin-1 text, one byte one character;
///     the install's binary files are LITTLE-endian (the N-Gage's ARM), which nothing here reads. See
///     docs/formats/reference/shadowkey.md.
/// </summary>
/// <remarks>
///     <para>
///         Blocks. A <c>{</c> opens an If, While, For, Foreach or Switch when the token before it is a <c>)</c> whose
///         matching <c>(</c> (no brace between them) directly follows that keyword; the keyword, the parentheses and what
///         they hold are the block's head tokens. A <c>{</c> directly after <c>else</c> opens an Else (head token: the
///         else). A <c>{</c> that ends a <c>case</c> label (the case, at least one token, no <c>{</c>, <c>}</c> or
///         <c>;</c> between) opens a Case. Any other <c>{</c> opens a Block. Keywords compare exactly.
///     </para>
///     <para>
///         Statements. A statement is a maximal run of tokens that are neither head tokens nor braces, cut after each
///         <c>;</c> met at parenthesis depth 0; the depth starts at 0 with each statement and never falls below 0. A
///         brace or a head ends a statement at any depth, so the tokens before a head are a statement of their own. A run
///         of a lone <c>;</c> is no statement. In this order: a first token <c>return</c> makes a Return; a depth above 0
///         at the last token an Unclosed statement; exactly one call chain (a name, then <c>.</c> names, each optionally
///         called, the last one called) a Call; exactly one free <c>=</c> at depth 0 (not after adjacent punctuation
///         other than <c>)</c> or <c>]</c>, not before an adjacent <c>=</c>) an Assignment, or a Call assigned to its
///         target when the value is one call chain; anything else is Other.
///     </para>
///     <para>
///         Unstructured. The first of these, in token order, leaves the method with no blocks, statements or call places
///         and names the line: a head keyword outside parentheses not followed by <c>(</c>; a head keyword whose
///         <c>)</c> is not followed by <c>{</c> (or that has no <c>)</c> before a brace); an else not followed by
///         <c>{</c>; a case whose first <c>{</c>, <c>}</c> or <c>;</c> is not a <c>{</c> after at least one token;
///         nesting deeper than <see cref="MaximumDepth" />; more than <see cref="MaximumBlocks" /> blocks; more than
///         <see cref="MaximumStatements" /> statements. The method's Calls never change.
///     </para>
/// </remarks>
internal static class ShadowkeySimkinStatements
{
    /// <summary>The deepest block a structured method holds (the body is depth 0).</summary>
    public const int MaximumDepth = 64;

    /// <summary>The most blocks besides the body a structured method holds.</summary>
    public const int MaximumBlocks = 4096;

    /// <summary>The most statements a structured method holds.</summary>
    public const int MaximumStatements = 8192;

    private static readonly Dictionary<string, ShadowkeySimkinBlockKind> HeadKinds = new(StringComparer.Ordinal)
    {
        ["if"] = ShadowkeySimkinBlockKind.If,
        ["while"] = ShadowkeySimkinBlockKind.While,
        ["for"] = ShadowkeySimkinBlockKind.For,
        ["foreach"] = ShadowkeySimkinBlockKind.Foreach,
        ["switch"] = ShadowkeySimkinBlockKind.Switch
    };

    /// <summary>Cuts one kept method into its blocks and statements (see the type remarks).</summary>
    /// <param name="method">A method whose parse kept its tokens.</param>
    /// <param name="text">The script's text the tokens were cut from.</param>
    /// <param name="lineStarts">The line starts of that text (<see cref="ShadowkeySimkinLines.Starts" />).</param>
    /// <param name="cancellationToken">Checked while the tokens are walked.</param>
    /// <returns>The method's body.</returns>
    /// <exception cref="InvalidOperationException">The method's tokens were not kept (TokensKept false).</exception>
    public static ShadowkeySimkinBody Read(
        ShadowkeySimkinMethod method, string text, int[] lineStarts, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(lineStarts);
        if (!method.TokensKept)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                $"the parse of '{method.Name}' did not keep its body tokens"));
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new Cut(method, text, lineStarts, cancellationToken).Run();
    }

    /// <summary>One cut of one method: the paren matches and head plan first, then one walk in token order.</summary>
    private sealed class Cut
    {
        private readonly IReadOnlyList<ShadowkeySimkinToken> _tokens;
        private readonly IReadOnlyList<int> _callNameTokens;
        private readonly string _text;
        private readonly int[] _lineStarts;
        private readonly CancellationToken _cancellationToken;
        private readonly int _count;
        private readonly int[] _openOf;
        private readonly int[] _closeOf;
        private readonly int[] _braces;
        private readonly int[] _nextDelimiter;
        private readonly int[] _callAt;
        private readonly int[] _headOf;
        private readonly int[] _statementOf;
        private readonly List<HeadPlan> _plans = [];
        private readonly List<ShadowkeySimkinBlock> _blocks = [];
        private readonly List<int> _open = [];
        private readonly List<ShadowkeySimkinStatement> _statements = [];
        private readonly List<string> _notes = [];
        private int _start = -1;
        private int _depth;
        private int _lastCloseToken = -1;
        private int _lastClosedId = -1;

        public Cut(ShadowkeySimkinMethod method, string text, int[] lineStarts, CancellationToken cancellationToken)
        {
            _tokens = method.BodyTokens;
            _callNameTokens = method.CallNameTokens;
            _text = text;
            _lineStarts = lineStarts;
            _cancellationToken = cancellationToken;
            _count = _tokens.Count;
            _openOf = Filled(_count);
            _closeOf = Filled(_count);
            _braces = new int[_count + 1];
            _nextDelimiter = new int[_count + 1];
            _callAt = Filled(_count);
            _headOf = Filled(_count);
            _statementOf = Filled(_count);
        }

        public ShadowkeySimkinBody Run()
        {
            Plan();
            _blocks.Add(new ShadowkeySimkinBlock(0, -1, ShadowkeySimkinBlockKind.Body, null, -1, 0, -1, 0, -1, -1,
                _count, null, null, 0));
            _open.Add(0);
            var brace = 0;
            for (var k = 0; k < _count; k++)
            {
                Checkpoint(k);
                var token = _tokens[k];
                if (token.Is("{"))
                {
                    EndStatement(k);
                    var refused = Open(k, _plans[brace]);
                    brace++;
                    if (refused is not null)
                    {
                        return Unstructured(refused, k);
                    }

                    continue;
                }

                if (token.Is("}"))
                {
                    EndStatement(k);
                    Close(k);
                    continue;
                }

                if (_headOf[k] >= 0)
                {
                    EndStatement(k);
                    continue;
                }

                if (_start < 0 && token.Is(";"))
                {
                    continue;
                }

                if (Check(k, token) is { } reason)
                {
                    return Unstructured(reason, k);
                }

                if (_start < 0)
                {
                    if (_statements.Count >= MaximumStatements)
                    {
                        return Unstructured(string.Create(CultureInfo.InvariantCulture,
                            $"more than {MaximumStatements} statements"), k);
                    }

                    _start = k;
                    _depth = 0;
                }

                if (token.Is("("))
                {
                    _depth++;
                }
                else if (token.Is(")") && _depth > 0)
                {
                    _depth--;
                }
                else if (token.Is(";") && _depth == 0)
                {
                    EndStatement(k + 1);
                }
            }

            EndStatement(_count);
            return new ShadowkeySimkinBody(_blocks.AsReadOnly(), _statements.AsReadOnly(), Places(), null,
                _notes.AsReadOnly());
        }

        /// <summary>The parenthesis matches (one stack, braces ignored), brace counts, delimiters and every head.</summary>
        private void Plan()
        {
            var stack = new List<int>();
            for (var k = 0; k < _count; k++)
            {
                Checkpoint(k);
                var token = _tokens[k];
                if (token.Is("("))
                {
                    stack.Add(k);
                }
                else if (token.Is(")") && stack.Count > 0)
                {
                    var open = stack[^1];
                    stack.RemoveAt(stack.Count - 1);
                    _openOf[k] = open;
                    _closeOf[open] = k;
                }

                _braces[k + 1] = _braces[k] + (token.Is("{") || token.Is("}") ? 1 : 0);
            }

            _nextDelimiter[_count] = _count;
            for (var k = _count - 1; k >= 0; k--)
            {
                _nextDelimiter[k] = IsDelimiter(_tokens[k]) ? k : _nextDelimiter[k + 1];
            }

            for (var j = 0; j < _callNameTokens.Count; j++)
            {
                if (_callNameTokens[j] >= 0 && _callNameTokens[j] < _count)
                {
                    _callAt[_callNameTokens[j]] = j;
                }
            }

            for (var k = 0; k < _count; k++)
            {
                if (!_tokens[k].Is("{"))
                {
                    continue;
                }

                var plan = PlanOf(k);
                _plans.Add(plan);
                for (var t = plan.KeywordToken; t >= 0 && t < k; t++)
                {
                    _headOf[t] = _plans.Count;
                }
            }
        }

        /// <summary>What the <c>{</c> at <paramref name="open" /> opens, and its head.</summary>
        private HeadPlan PlanOf(int open)
        {
            if (open > 0 && _tokens[open - 1].Is(")"))
            {
                var close = open - 1;
                var paren = _openOf[close];
                if (paren >= 1 && BracesBetween(paren, close) == 0 &&
                    _tokens[paren - 1].Kind == ShadowkeySimkinTokenKind.Identifier &&
                    HeadKinds.TryGetValue(_tokens[paren - 1].Text, out var kind))
                {
                    var start = _tokens[paren].Offset + _tokens[paren].Length;
                    return new HeadPlan(kind, paren - 1, paren + 1, close - paren - 1, start,
                        _tokens[close].Offset - start);
                }
            }

            if (open > 0 && IsWord(_tokens[open - 1], "else"))
            {
                return new HeadPlan(ShadowkeySimkinBlockKind.Else, open - 1, -1, 0, -1, 0);
            }

            for (var m = open - 1; m >= 0 && !IsDelimiter(_tokens[m]); m--)
            {
                if (!IsWord(_tokens[m], "case"))
                {
                    continue;
                }

                if (m < open - 1)
                {
                    var start = _tokens[m].Offset + _tokens[m].Length;
                    return new HeadPlan(ShadowkeySimkinBlockKind.Case, m, m + 1, open - m - 1, start,
                        _tokens[open].Offset - start);
                }

                break;
            }

            return new HeadPlan(ShadowkeySimkinBlockKind.Block, -1, -1, 0, -1, 0);
        }

        /// <summary>Opens the block of the <c>{</c> at <paramref name="open" />; the reason when a bound refuses it.</summary>
        private string? Open(int open, HeadPlan plan)
        {
            var culture = CultureInfo.InvariantCulture;
            var id = _blocks.Count;
            var parent = _open[^1];
            var depth = _blocks[parent].Depth + 1;
            if (depth > MaximumDepth)
            {
                return string.Create(culture, $"blocks nested deeper than {MaximumDepth}");
            }

            if (id > MaximumBlocks)
            {
                return string.Create(culture, $"more than {MaximumBlocks} blocks");
            }

            int? elseOf = null;
            if (plan.Kind == ShadowkeySimkinBlockKind.Else)
            {
                var before = plan.KeywordToken - 1;
                if (before >= 0 && before == _lastCloseToken && _lastClosedId > 0 &&
                    _blocks[_lastClosedId].Kind == ShadowkeySimkinBlockKind.If && _blocks[_lastClosedId].ParentId == parent)
                {
                    elseOf = _lastClosedId;
                }
                else
                {
                    _notes.Add(string.Create(culture, $"else at line {LineOf(plan.KeywordToken)} follows no if block"));
                }
            }

            int? caseOf = null;
            if (plan.Kind == ShadowkeySimkinBlockKind.Case)
            {
                for (var above = parent; above >= 0; above = _blocks[above].ParentId)
                {
                    if (_blocks[above].Kind == ShadowkeySimkinBlockKind.Switch)
                    {
                        caseOf = above;
                        break;
                    }
                }
            }

            var head = plan.HeadStart < 0 ? null : _text.Substring(plan.HeadStart, plan.HeadLength);
            _blocks.Add(new ShadowkeySimkinBlock(id, parent, plan.Kind, head, plan.HeadStart, plan.HeadLength,
                plan.HeadFirstToken, plan.HeadTokenCount, plan.KeywordToken, open, _count, elseOf, caseOf, depth));
            _open.Add(id);
            return null;
        }

        private void Close(int close)
        {
            _lastClosedId = -1;
            if (_open.Count > 1)
            {
                var id = _open[^1];
                _open.RemoveAt(_open.Count - 1);
                _blocks[id] = _blocks[id] with { CloseToken = close };
                _lastClosedId = id;
            }

            _lastCloseToken = close;
        }

        /// <summary>The unstructured reason a statement token names, or null (head keywords, else, case).</summary>
        private string? Check(int k, ShadowkeySimkinToken token)
        {
            if (token.Kind != ShadowkeySimkinTokenKind.Identifier)
            {
                return null;
            }

            if (HeadKinds.ContainsKey(token.Text))
            {
                if (_start >= 0 && _depth > 0)
                {
                    return null;
                }

                if (k + 1 >= _count || !_tokens[k + 1].Is("("))
                {
                    return "a head keyword '" + token.Text + "' is not followed by (";
                }

                var close = _closeOf[k + 1];
                return close < 0 || BracesBetween(k + 1, close) > 0 || close + 1 >= _count || !_tokens[close + 1].Is("{")
                    ? "a head whose ) is not followed by {"
                    : null;
            }

            if (string.Equals(token.Text, "else", StringComparison.Ordinal))
            {
                return "an else not followed by {";
            }

            if (string.Equals(token.Text, "case", StringComparison.Ordinal))
            {
                var end = _nextDelimiter[k + 1];
                return end >= _count || !_tokens[end].Is("{") || end == k + 1
                    ? "a case not followed by { after its label"
                    : null;
            }

            return null;
        }

        /// <summary>Ends the open statement before the token at <paramref name="end" />, if one is open.</summary>
        private void EndStatement(int end)
        {
            if (_start < 0)
            {
                return;
            }

            var first = _start;
            _start = -1;
            var ordinal = _statements.Count;
            for (var t = first; t < end; t++)
            {
                _statementOf[t] = ordinal;
            }

            _statements.Add(Classify(ordinal, first, end));
        }

        private ShadowkeySimkinStatement Classify(int ordinal, int first, int end)
        {
            var block = _open[^1];
            var start = _tokens[first].Offset;
            var length = _tokens[end - 1].Offset + _tokens[end - 1].Length - start;
            var valueEnd = _tokens[end - 1].Is(";") ? end - 1 : end;
            if (IsWord(_tokens[first], "return"))
            {
                var value = valueEnd > first + 1 ? Source(first + 1, valueEnd) : null;
                return Statement(ShadowkeySimkinStatementKind.Return, null, null, null, value);
            }

            if (_depth > 0)
            {
                return Statement(ShadowkeySimkinStatementKind.Unclosed, null, null, null, null);
            }

            if (ChainCall(first, valueEnd) is { } call)
            {
                return Statement(ShadowkeySimkinStatementKind.Call, call, null, null, null);
            }

            var freeEquals = FreeEquals(first, end);
            if (freeEquals < 0)
            {
                return Statement(ShadowkeySimkinStatementKind.Other, null, null, null, null);
            }

            var target = Source(first, freeEquals);
            return ChainCall(freeEquals + 1, valueEnd) is { } assigned
                ? Statement(ShadowkeySimkinStatementKind.Call, assigned, target, null, null)
                : Statement(ShadowkeySimkinStatementKind.Assignment, null, null, target,
                    Source(freeEquals + 1, valueEnd));

            ShadowkeySimkinStatement Statement(ShadowkeySimkinStatementKind kind, int? callOrdinal, string? assignedTo,
                string? assignmentTarget, string? assignmentValue)
            {
                return new ShadowkeySimkinStatement(ordinal, kind, block, first, end - first, start, length, callOrdinal,
                    assignedTo, assignmentTarget, assignmentValue);
            }
        }

        /// <summary>The ordinal of the last call when tokens[first..end) are exactly one call chain; else null.</summary>
        private int? ChainCall(int first, int end)
        {
            if (first >= end || _tokens[first].Kind != ShadowkeySimkinTokenKind.Identifier)
            {
                return null;
            }

            var last = first;
            var position = first + 1;
            var called = false;
            while (true)
            {
                if (position < end && _tokens[position].Is("("))
                {
                    var close = _closeOf[position];
                    if (close < 0 || close >= end)
                    {
                        return null;
                    }

                    position = close + 1;
                    called = true;
                }

                if (position >= end)
                {
                    break;
                }

                if (!_tokens[position].Is(".") || position + 1 >= end ||
                    _tokens[position + 1].Kind != ShadowkeySimkinTokenKind.Identifier)
                {
                    return null;
                }

                last = position + 1;
                position += 2;
                called = false;
            }

            if (!called || _callAt[last] < 0)
            {
                return null;
            }

            return _callAt[last];
        }

        /// <summary>
        ///     The index of the one free <c>=</c> at depth 0 of tokens[first..end), or -1 when there is not exactly one.
        /// </summary>
        private int FreeEquals(int first, int end)
        {
            var depth = 0;
            var found = -1;
            var count = 0;
            for (var m = first; m < end; m++)
            {
                var token = _tokens[m];
                if (token.Is("("))
                {
                    depth++;
                }
                else if (token.Is(")"))
                {
                    depth = Math.Max(0, depth - 1);
                }
                else if (token.Is("=") && depth == 0 && IsFree(m, first, end))
                {
                    count++;
                    found = m;
                }
            }

            return count == 1 ? found : -1;
        }

        private bool IsFree(int at, int first, int end)
        {
            if (at > first)
            {
                var before = _tokens[at - 1];
                if (before.Kind == ShadowkeySimkinTokenKind.Punctuation && Adjacent(before, _tokens[at]) &&
                    !before.Is(")") && !before.Is("]"))
                {
                    return false;
                }
            }

            return at + 1 >= end || !_tokens[at + 1].Is("=") || !Adjacent(_tokens[at], _tokens[at + 1]);
        }

        private List<ShadowkeySimkinCallPlace> Places()
        {
            var places = new List<ShadowkeySimkinCallPlace>(_callNameTokens.Count);
            for (var j = 0; j < _callNameTokens.Count; j++)
            {
                var name = _callNameTokens[j];
                int? statement = null;
                int? head = null;
                if (_statementOf[name] >= 0)
                {
                    statement = _statementOf[name];
                }
                else if (_headOf[name] >= 0)
                {
                    head = _headOf[name];
                }

                var isFinal = statement is { } s && _statements[s].CallOrdinal == j;
                var isClosed = name + 1 < _count && _tokens[name + 1].Is("(") && _closeOf[name + 1] >= 0;
                places.Add(new ShadowkeySimkinCallPlace(j, statement, head, isFinal, isClosed));
            }

            return places;
        }

        private ShadowkeySimkinBody Unstructured(string reason, int at)
        {
            return new ShadowkeySimkinBody([], [], [],
                reason + string.Create(CultureInfo.InvariantCulture, $" at line {LineOf(at)}"), []);
        }

        /// <summary>The source from the start of tokens[first] to the end of tokens[end - 1], verbatim; "" when empty.</summary>
        private string Source(int first, int end)
        {
            if (end <= first)
            {
                return string.Empty;
            }

            var start = _tokens[first].Offset;
            return _text.Substring(start, _tokens[end - 1].Offset + _tokens[end - 1].Length - start);
        }

        private int LineOf(int token)
        {
            return ShadowkeySimkinLines.LineOf(_lineStarts, _tokens[token].Offset);
        }

        /// <summary>The braces strictly between the tokens at <paramref name="first" /> and <paramref name="last" />.</summary>
        private int BracesBetween(int first, int last)
        {
            return _braces[last] - _braces[first + 1];
        }

        private void Checkpoint(int k)
        {
            if ((k & 1023) == 0)
            {
                _cancellationToken.ThrowIfCancellationRequested();
            }
        }

        private static bool IsDelimiter(ShadowkeySimkinToken token)
        {
            return token.Is("{") || token.Is("}") || token.Is(";");
        }

        private static bool IsWord(ShadowkeySimkinToken token, string word)
        {
            return token.Kind == ShadowkeySimkinTokenKind.Identifier &&
                   string.Equals(token.Text, word, StringComparison.Ordinal);
        }

        private static bool Adjacent(ShadowkeySimkinToken first, ShadowkeySimkinToken second)
        {
            return second.Offset == first.Offset + first.Length;
        }

        private static int[] Filled(int count)
        {
            var values = new int[count];
            Array.Fill(values, -1);
            return values;
        }

        /// <summary>
        ///     What one <c>{</c> opens: its kind, its first head token (the keyword; -1 for a block), the tokens and the
        ///     source span between its parentheses or after its case (-1 and 0 when none).
        /// </summary>
        private readonly record struct HeadPlan(
            ShadowkeySimkinBlockKind Kind, int KeywordToken, int HeadFirstToken, int HeadTokenCount, int HeadStart,
            int HeadLength);
    }
}
