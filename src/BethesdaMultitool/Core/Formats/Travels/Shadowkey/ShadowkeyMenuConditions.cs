namespace BethesdaMultitool.Core.Formats.Travels.Shadowkey;

/// <summary>
///     A head's reading by <see cref="ShadowkeyMenuConditions" />: its text, or null when no rule reads the head, and
///     whether the text joins its parts with "or" at its top level (a printer that joins it to other readings with "and"
///     puts it in parentheses).
/// </summary>
/// <param name="Text">The reading, or null.</param>
/// <param name="IsOrJoin">Whether <paramref name="Text" /> joins its parts with "or" at its top level.</param>
internal sealed record ShadowkeyMenuReading(string? Text, bool IsOrJoin)
{
    /// <summary>No reading.</summary>
    public static ShadowkeyMenuReading None { get; } = new(null, false);
}

/// <summary>
///     BMT's short reading of a stored head (rules C0 to C5 of the remarks), from the head's tokens in the method's kept
///     body tokens (<see cref="ShadowkeySimkinMethod.BodyTokens" />) and the blocks and statements cut from them
///     (<see cref="ShadowkeySimkinStatements" />). It evaluates nothing, and what the game does with a head is not read.
///     The scripts are Latin-1 text, one byte one character; the install's binary files are LITTLE-endian (the N-Gage's
///     ARM), which nothing here reads. See docs/formats/reference/shadowkey.md.
/// </summary>
/// <remarks>
///     <para>
///         Operators: <c>=</c>, <c>!=</c>, <c>&lt;</c>, <c>&gt;</c>, <c>&lt;=</c>, <c>&gt;=</c> and <c>==</c> (printed
///         <c>=</c>); two punctuation tokens are one operator when the second starts where the first ends and the pair
///         spells <c>==</c>, <c>!=</c>, <c>&lt;=</c>, <c>&gt;=</c>, <c>&amp;&amp;</c> or <c>||</c>. The identifiers and,
///         or and not are compared ignoring case and printed lower case. A head that holds <c>!</c> alone,
///         <c>&amp;&amp;</c> or <c>||</c>, or more than <see cref="MaximumHeadTokens" /> tokens, has no reading. An
///         operand V is one number, identifier or string token, a string printed in double quotes with its control
///         characters escaped (<see cref="ShadowkeySimkinLines.Escape" />). GetPlayer, Level, GetOpener, the quest,
///         level, gold and inventory calls, Random and null are compared exactly; true and false ignoring case.
///     </para>
///     <para>
///         C0: while the whole head is one matching pair of parentheses, the pair is dropped. C1: with and at
///         parenthesis depth 0 and no or there (or or and no and), each operand is read by C0 to C3 and the readings
///         are joined with " and " (" or "), an operand that is itself a join put in parentheses; when an operand has
///         no reading, or both words stand at depth 0, the head has none.
///     </para>
///     <para>
///         C2, the atoms: <c>GetPlayer().QuestAssigned(N)</c> alone, with <c>= true</c> or with <c>!= false</c> reads
///         "quest N assigned", with <c>= false</c> or <c>!= true</c> "quest N not assigned" (likewise QuestSolved and
///         QuestCompleted; N a run of digits); <c>GetPlayer().NAME</c>, <c>Level.NAME</c> and <c>GetOpener().NAME</c>
///         with an operator and V read "player NAME", "level NAME" and "opener NAME" with them, NAME as written;
///         <c>GetPlayer().GetLevel()</c> and <c>GetPlayer().GetGold()</c> read "player level" and "player gold";
///         <c>GetPlayer().FindInventory("X") = null</c> reads "player has no item "X"" and <c>!= null</c> "player has
///         item "X""; <c>GetOpener() != null</c> reads "has an opener" and <c>= null</c> "has no opener"; not X, X an
///         atom, reads "not (X)"; a parameter NAME with an operator and V reads "parameter NAME"; any other one
///         identifier with an operator and V is a bare name (C3). Anything else has no reading.
///     </para>
///     <para>
///         C3: a bare NAME is replaced only when the last statement before the head that assigns it (an Assignment
///         whose target is NAME, or a call assigned to NAME) stands in the block that holds the head's block or in a
///         block around that one, assigns one number or string literal (printed as an operand) or
///         <c>Random(A, B)</c> with A and B runs of digits (printed "random A to B"), and no while, for or foreach
///         block that is the head's own block or lies around it holds another statement that assigns NAME; else NAME
///         prints "NAME (a bare name)". C4: a case's one-token label L under <c>switch (E)</c> reads as the atom E = L,
///         its bare names placed at the switch.
///     </para>
///     <para>
///         C5: an else reads the negation of its if's reading: an atom flips (= and !=, &lt; and &gt;=, &gt; and
///         &lt;=, assigned and not assigned, solved and not solved, completed and not completed, has item and has no
///         item, has an opener and has no opener), "not (X)" becomes "not (not (X))", a join "not (join)", and an if
///         with no reading gives "not (its head on one line)"; an else that follows no if has none. A for or foreach
///         head is never read, and no loop head is negated. A reading longer than
///         <see cref="MaximumReadingCharacters" /> characters is none.
///     </para>
/// </remarks>
internal static class ShadowkeyMenuConditions
{
    /// <summary>The most tokens a head may hold and be read.</summary>
    public const int MaximumHeadTokens = 512;

    /// <summary>The longest reading kept; a longer one is none.</summary>
    public const int MaximumReadingCharacters = 2048;

    /// <summary>
    ///     The reading of a block's head (see the type remarks): an if, while or case by C0 to C4, an else by C5.
    /// </summary>
    /// <param name="method">The kept method, with its body tokens.</param>
    /// <param name="body">The method's blocks and statements.</param>
    /// <param name="block">A block of <paramref name="body" />.</param>
    /// <returns>
    ///     The reading; <see cref="ShadowkeyMenuReading.None" /> for a head no rule reads and for any other block.
    /// </returns>
    public static ShadowkeyMenuReading Read(
        ShadowkeySimkinMethod method, ShadowkeySimkinBody body, ShadowkeySimkinBlock block)
    {
        return new ShadowkeyMenuConditionReader(method, body).Read(block);
    }

    /// <summary>The reading of an else block by C5 (see the type remarks).</summary>
    /// <param name="method">The kept method, with its body tokens.</param>
    /// <param name="body">The method's blocks and statements.</param>
    /// <param name="elseBlock">An else block of <paramref name="body" />.</param>
    /// <returns>The reading; <see cref="ShadowkeyMenuReading.None" /> for an else that follows no if.</returns>
    public static ShadowkeyMenuReading ReadElse(
        ShadowkeySimkinMethod method, ShadowkeySimkinBody body, ShadowkeySimkinBlock elseBlock)
    {
        return new ShadowkeyMenuConditionReader(method, body).ReadElse(elseBlock);
    }

    /// <summary>
    ///     The operators of a run of tokens in order, by the rule of the type remarks: a pair of adjacent punctuation
    ///     tokens that spells ==, !=, &lt;=, &gt;=, &amp;&amp; or || is one operator; else each =, !, &lt; and &gt;; and
    ///     the identifiers and, or and not, ignoring case, printed lower case.
    /// </summary>
    /// <param name="tokens">A method's body tokens.</param>
    /// <param name="first">The run's first token.</param>
    /// <param name="count">The run's tokens.</param>
    /// <returns>The operators as printed, in token order.</returns>
    public static List<string> OperatorsOf(IReadOnlyList<ShadowkeySimkinToken> tokens, int first, int count)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        var end = Math.Min(tokens.Count, first + count);
        var operators = new List<string>();
        for (var t = Math.Max(first, 0); t < end; t++)
        {
            var length = PunctuationOperatorAt(tokens, t, end, out var spelled);
            if (length > 0)
            {
                operators.Add(spelled);
                t += length - 1;
                continue;
            }

            if (WordOperator(tokens[t]) is { } word)
            {
                operators.Add(word);
            }
        }

        return operators;
    }

    /// <summary>
    ///     The punctuation operator at <paramref name="index" />: its token count (2 for an adjacent pair that spells ==,
    ///     !=, &lt;=, &gt;=, &amp;&amp; or ||; 1 for =, !, &lt; or &gt;; 0 for none) and its spelling.
    /// </summary>
    internal static int PunctuationOperatorAt(
        IReadOnlyList<ShadowkeySimkinToken> tokens, int index, int end, out string spelled)
    {
        spelled = string.Empty;
        var token = tokens[index];
        if (token.Kind != ShadowkeySimkinTokenKind.Punctuation)
        {
            return 0;
        }

        if (index + 1 < end)
        {
            var next = tokens[index + 1];
            if (next.Kind == ShadowkeySimkinTokenKind.Punctuation && next.Offset == token.Offset + token.Length)
            {
                var pair = token.Text + next.Text;
                if (pair is "==" or "!=" or "<=" or ">=" or "&&" or "||")
                {
                    spelled = pair;
                    return 2;
                }
            }
        }

        if (token.Text is "=" or "!" or "<" or ">")
        {
            spelled = token.Text;
            return 1;
        }

        return 0;
    }

    /// <summary>Whether the token is the identifier <paramref name="word" />, ignoring case.</summary>
    internal static bool IsWord(ShadowkeySimkinToken token, string word)
    {
        return token.Kind == ShadowkeySimkinTokenKind.Identifier &&
               string.Equals(token.Text, word, StringComparison.OrdinalIgnoreCase);
    }

    private static string? WordOperator(ShadowkeySimkinToken token)
    {
        if (IsWord(token, "and"))
        {
            return "and";
        }

        if (IsWord(token, "or"))
        {
            return "or";
        }

        return IsWord(token, "not") ? "not" : null;
    }
}

/// <summary>
///     The readings of one method's heads by the rules of <see cref="ShadowkeyMenuConditions" />: each block's head is
///     read at most once, a switch's head is unwrapped once for all its cases, and the statements that assign each name
///     are indexed once, when a bare name first asks. Not an interpreter: it reads the kept body tokens and the cut's
///     blocks and statements only.
/// </summary>
internal sealed class ShadowkeyMenuConditionReader
{
    private readonly IReadOnlyList<string> _parameters;
    private readonly IReadOnlyList<ShadowkeySimkinToken> _tokens;
    private readonly IReadOnlyList<ShadowkeySimkinBlock> _blocks;
    private readonly IReadOnlyList<ShadowkeySimkinStatement> _statements;
    private readonly Term?[] _terms;
    private readonly bool[] _termRead;
    private readonly (int First, int End)?[] _switchSpans;
    private readonly bool[] _switchSpanRead;
    private Dictionary<string, List<int>>? _assignments;
    private int[]? _firstTokens;

    /// <summary>A reader over one kept method and its cut.</summary>
    /// <param name="method">The kept method, with its body tokens.</param>
    /// <param name="body">The method's blocks and statements.</param>
    public ShadowkeyMenuConditionReader(ShadowkeySimkinMethod method, ShadowkeySimkinBody body)
    {
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(body);
        _parameters = method.Parameters;
        _tokens = method.BodyTokens;
        _blocks = body.Blocks;
        _statements = body.Statements;
        _terms = new Term?[_blocks.Count];
        _termRead = new bool[_blocks.Count];
        _switchSpans = new (int First, int End)?[_blocks.Count];
        _switchSpanRead = new bool[_blocks.Count];
    }

    /// <summary>What joins the parts of a reading at its top level.</summary>
    private enum TermJoin
    {
        None,
        And,
        Or
    }

    /// <summary>
    ///     The reading of a block's head: an if, while or case by C0 to C4, an else by C5; none for any other block.
    /// </summary>
    /// <param name="block">A block of the method's body.</param>
    /// <returns>The reading, or <see cref="ShadowkeyMenuReading.None" />.</returns>
    public ShadowkeyMenuReading Read(ShadowkeySimkinBlock block)
    {
        ArgumentNullException.ThrowIfNull(block);
        if (block.Kind == ShadowkeySimkinBlockKind.Else)
        {
            return ReadElse(block);
        }

        return TermOf(block) is { } term
            ? new ShadowkeyMenuReading(term.Text, term.Join == TermJoin.Or)
            : ShadowkeyMenuReading.None;
    }

    /// <summary>
    ///     The reading of an else block by C5: the negation of its if's reading, else "not (" and its if's head on one
    ///     line and ")"; none for an else that follows no if.
    /// </summary>
    /// <param name="elseBlock">An else block of the method's body.</param>
    /// <returns>The reading, or <see cref="ShadowkeyMenuReading.None" />.</returns>
    public ShadowkeyMenuReading ReadElse(ShadowkeySimkinBlock elseBlock)
    {
        ArgumentNullException.ThrowIfNull(elseBlock);
        if (elseBlock.Kind != ShadowkeySimkinBlockKind.Else || elseBlock.ElseOf is not { } ifId || ifId < 0 ||
            ifId >= _blocks.Count || _blocks[ifId].Kind != ShadowkeySimkinBlockKind.If)
        {
            return ShadowkeyMenuReading.None;
        }

        var ifBlock = _blocks[ifId];
        string? text = null;
        if (TermOf(ifBlock) is { } term)
        {
            text = term.Negated;
        }
        else if (ifBlock.Head is { } head)
        {
            text = "not (" + ShadowkeySimkinLines.OneLine(head, 0, head.Length) + ")";
        }

        return text is not null && text.Length <= ShadowkeyMenuConditions.MaximumReadingCharacters
            ? new ShadowkeyMenuReading(text, false)
            : ShadowkeyMenuReading.None;
    }

    private static string? Comparator(string spelled)
    {
        return spelled switch
        {
            "=" or "==" => "=",
            "!=" or "<" or ">" or "<=" or ">=" => spelled,
            _ => null
        };
    }

    private static string Flip(string comparator)
    {
        return comparator switch
        {
            "=" => "!=",
            "!=" => "=",
            "<" => ">=",
            ">=" => "<",
            ">" => "<=",
            "<=" => ">",
            _ => comparator
        };
    }

    /// <summary>
    ///     An operand as printed: a number or an identifier as written, a string in quotes; null for any other token.
    /// </summary>
    private static string? OperandText(ShadowkeySimkinToken token)
    {
        return token.Kind switch
        {
            ShadowkeySimkinTokenKind.Number or ShadowkeySimkinTokenKind.Identifier => token.Text,
            ShadowkeySimkinTokenKind.String
                when token.Text.Length <= ShadowkeyMenuConditions.MaximumReadingCharacters =>
                "\"" + ShadowkeySimkinLines.Escape(token.Text) + "\"",
            _ => null
        };
    }

    private static Term Compared(string subject, string comparator, string value)
    {
        return new Term(subject + " " + comparator + " " + value, subject + " " + Flip(comparator) + " " + value,
            TermJoin.None);
    }

    private static bool IsDigits(ShadowkeySimkinToken token)
    {
        return token.Kind == ShadowkeySimkinTokenKind.Number && token.Text.All(char.IsAsciiDigit);
    }

    private static int LowerBound(IReadOnlyList<int> values, int value)
    {
        var low = 0;
        var high = values.Count;
        while (low < high)
        {
            var middle = low + ((high - low) / 2);
            if (values[middle] < value)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    /// <summary>The block's reading by C0 to C4, read once; null when no rule reads it.</summary>
    private Term? TermOf(ShadowkeySimkinBlock block)
    {
        var id = block.Id;
        if (id < 0 || id >= _terms.Length)
        {
            return null;
        }

        if (_termRead[id])
        {
            return _terms[id];
        }

        _termRead[id] = true;
        Term? term = block.Kind switch
        {
            ShadowkeySimkinBlockKind.If or ShadowkeySimkinBlockKind.While =>
                HeadSpan(block, out var first, out var end) ? Expression(first, end, block) : null,
            ShadowkeySimkinBlockKind.Case => CaseTerm(block),
            _ => null
        };
        if (term is { } read && read.Text.Length > ShadowkeyMenuConditions.MaximumReadingCharacters)
        {
            term = null;
        }

        _terms[id] = term;
        return term;
    }

    /// <summary>
    ///     The head's tokens, when it holds 1 to <see cref="ShadowkeyMenuConditions.MaximumHeadTokens" /> of them and no
    ///     <c>!</c> alone, <c>&amp;&amp;</c> or <c>||</c>.
    /// </summary>
    private bool HeadSpan(ShadowkeySimkinBlock block, out int first, out int end)
    {
        first = block.HeadFirstToken;
        end = first + block.HeadTokenCount;
        if (first < 0 || block.HeadTokenCount < 1 || block.HeadTokenCount > ShadowkeyMenuConditions.MaximumHeadTokens ||
            end > _tokens.Count)
        {
            return false;
        }

        for (var t = first; t < end; t++)
        {
            var length = ShadowkeyMenuConditions.PunctuationOperatorAt(_tokens, t, end, out var spelled);
            if (spelled is "!" or "&&" or "||")
            {
                return false;
            }

            t += Math.Max(length, 1) - 1;
        }

        return true;
    }

    /// <summary>C4: a case's one-token label L under <c>switch (E)</c>, read as the atom E = L at the switch.</summary>
    private Term? CaseTerm(ShadowkeySimkinBlock block)
    {
        if (block.CaseOf is not { } switchId || switchId < 0 || switchId >= _blocks.Count ||
            block.HeadTokenCount != 1 || block.HeadFirstToken < 0 || block.HeadFirstToken >= _tokens.Count)
        {
            return null;
        }

        if (SwitchSpan(switchId) is not { } span)
        {
            return null;
        }

        return Comparison(span.First, span.End, "=", _tokens[block.HeadFirstToken], _blocks[switchId]);
    }

    /// <summary>
    ///     The switch's head, its wrapping pairs peeled (C0), found once per switch so that no case reads it again; null
    ///     when the head has no span or peels to nothing.
    /// </summary>
    private (int First, int End)? SwitchSpan(int switchId)
    {
        if (_switchSpanRead[switchId])
        {
            return _switchSpans[switchId];
        }

        _switchSpanRead[switchId] = true;
        (int First, int End)? span = null;
        if (HeadSpan(_blocks[switchId], out var first, out var end))
        {
            (first, end) = Unwrap(first, end);
            if (first < end)
            {
                span = (first, end);
            }
        }

        _switchSpans[switchId] = span;
        return span;
    }

    /// <summary>C0 and C1 over a run of head tokens; <paramref name="place" /> is the block whose head it is.</summary>
    private Term? Expression(int first, int end, ShadowkeySimkinBlock place)
    {
        (first, end) = Unwrap(first, end);
        if (first >= end)
        {
            return null;
        }

        var cuts = new List<int>();
        var hasAnd = false;
        var hasOr = false;
        var depth = 0;
        for (var t = first; t < end; t++)
        {
            var token = _tokens[t];
            if (token.Is("("))
            {
                depth++;
            }
            else if (token.Is(")"))
            {
                depth--;
            }
            else if (depth == 0 && ShadowkeyMenuConditions.IsWord(token, "and"))
            {
                hasAnd = true;
                cuts.Add(t);
            }
            else if (depth == 0 && ShadowkeyMenuConditions.IsWord(token, "or"))
            {
                hasOr = true;
                cuts.Add(t);
            }
        }

        if (cuts.Count == 0)
        {
            return Atom(first, end, place);
        }

        if (hasAnd && hasOr)
        {
            return null;
        }

        cuts.Add(end);
        var texts = new List<string>(cuts.Count);
        var start = first;
        foreach (var cut in cuts)
        {
            if (Expression(start, cut, place) is not { } operand)
            {
                return null;
            }

            texts.Add(operand.Join == TermJoin.None ? operand.Text : "(" + operand.Text + ")");
            start = cut + 1;
        }

        var text = string.Join(hasAnd ? " and " : " or ", texts);
        return new Term(text, "not (" + text + ")", hasAnd ? TermJoin.And : TermJoin.Or);
    }

    /// <summary>C2 over one operand with C0 applied: not and an atom, a quest call alone, or one comparison.</summary>
    private Term? Atom(int first, int end, ShadowkeySimkinBlock place)
    {
        if (ShadowkeyMenuConditions.IsWord(_tokens[first], "not"))
        {
            var (innerFirst, innerEnd) = Unwrap(first + 1, end);
            if (innerFirst >= innerEnd || Atom(innerFirst, innerEnd, place) is not { } inner)
            {
                return null;
            }

            var text = "not (" + inner.Text + ")";
            return new Term(text, "not (" + text + ")", TermJoin.None);
        }

        var at = -1;
        var length = 0;
        var spelled = string.Empty;
        var depth = 0;
        for (var t = first; t < end; t++)
        {
            var token = _tokens[t];
            if (token.Is("("))
            {
                depth++;
                continue;
            }

            if (token.Is(")"))
            {
                depth--;
                continue;
            }

            var found = ShadowkeyMenuConditions.PunctuationOperatorAt(_tokens, t, end, out var text);
            if (found == 0 || depth != 0)
            {
                t += Math.Max(found, 1) - 1;
                continue;
            }

            if (at >= 0)
            {
                return null;
            }

            at = t;
            length = found;
            spelled = text;
            t += found - 1;
        }

        if (at < 0)
        {
            return QuestTerm(first, end, null, null);
        }

        if (end - at - length != 1 || Comparator(spelled) is not { } comparator)
        {
            return null;
        }

        return Comparison(first, at, comparator, _tokens[at + length], place);
    }

    /// <summary>C2 and C3: the left side's tokens with a comparator and one operand token.</summary>
    private Term? Comparison(
        int first, int leftEnd, string comparator, ShadowkeySimkinToken value, ShadowkeySimkinBlock place)
    {
        if (OperandText(value) is not { } operand)
        {
            return null;
        }

        var count = leftEnd - first;
        var name = _tokens[first];
        if (count == 1 && name.Kind == ShadowkeySimkinTokenKind.Identifier)
        {
            var subject = _parameters.Contains(name.Text, StringComparer.Ordinal)
                ? "parameter " + name.Text
                : BareSubject(name.Text, place);
            return Compared(subject, comparator, operand);
        }

        if (QuestTerm(first, leftEnd, comparator, value) is { } quest)
        {
            return quest;
        }

        var isNull = value.Kind == ShadowkeySimkinTokenKind.Identifier &&
                     string.Equals(value.Text, "null", StringComparison.Ordinal);
        if (count == 3 && Spells(first, leftEnd, ["GetOpener", "(", ")"]))
        {
            return isNull && comparator is "=" or "!="
                ? Presence("has an opener", "has no opener", comparator)
                : null;
        }

        if (count == 3 && Spells(first, leftEnd, ["Level", "."]) && IsName(first + 2))
        {
            return Compared("level " + _tokens[first + 2].Text, comparator, operand);
        }

        if (count == 5 && Spells(first, leftEnd, ["GetOpener", "(", ")", "."]) && IsName(first + 4))
        {
            return Compared("opener " + _tokens[first + 4].Text, comparator, operand);
        }

        if (!Spells(first, leftEnd, ["GetPlayer", "(", ")", "."]))
        {
            return null;
        }

        if (count == 5 && IsName(first + 4))
        {
            return Compared("player " + _tokens[first + 4].Text, comparator, operand);
        }

        if (count == 7 && Spells(first + 4, leftEnd, ["GetLevel", "(", ")"]))
        {
            return Compared("player level", comparator, operand);
        }

        if (count == 7 && Spells(first + 4, leftEnd, ["GetGold", "(", ")"]))
        {
            return Compared("player gold", comparator, operand);
        }

        if (count == 8 && Spells(first + 4, leftEnd, ["FindInventory", "("]) &&
            _tokens[first + 6].Kind == ShadowkeySimkinTokenKind.String && _tokens[first + 7].Is(")") && isNull &&
            comparator is "=" or "!=" && OperandText(_tokens[first + 6]) is { } item)
        {
            return Presence("player has item " + item, "player has no item " + item, comparator);
        }

        return null;
    }

    /// <summary>
    ///     A presence atom: "!= null" reads <paramref name="present" />, "= null" <paramref name="absent" />.
    /// </summary>
    private static Term Presence(string present, string absent, string comparator)
    {
        return comparator == "!="
            ? new Term(present, absent, TermJoin.None)
            : new Term(absent, present, TermJoin.None);
    }

    /// <summary>
    ///     C2's quest atom: <c>GetPlayer().QuestAssigned(N)</c>, QuestSolved or QuestCompleted with N a run of digits,
    ///     alone (no comparator) or compared with true or false by = or !=; null for anything else.
    /// </summary>
    private Term? QuestTerm(int first, int end, string? comparator, ShadowkeySimkinToken? value)
    {
        if (end - first != 8 || !Spells(first, end, ["GetPlayer", "(", ")", "."]) || !_tokens[first + 5].Is("(") ||
            !IsDigits(_tokens[first + 6]) || !_tokens[first + 7].Is(")"))
        {
            return null;
        }

        var verb = _tokens[first + 4] switch
        {
            { Kind: ShadowkeySimkinTokenKind.Identifier, Text: "QuestAssigned" } => "assigned",
            { Kind: ShadowkeySimkinTokenKind.Identifier, Text: "QuestSolved" } => "solved",
            { Kind: ShadowkeySimkinTokenKind.Identifier, Text: "QuestCompleted" } => "completed",
            _ => null
        };
        if (verb is null)
        {
            return null;
        }

        bool positive;
        if (comparator is null)
        {
            positive = true;
        }
        else if (value is { } literal && comparator is "=" or "!=" &&
                 (ShadowkeyMenuConditions.IsWord(literal, "true") || ShadowkeyMenuConditions.IsWord(literal, "false")))
        {
            positive = ShadowkeyMenuConditions.IsWord(literal, "true") == (comparator == "=");
        }
        else
        {
            return null;
        }

        var quest = "quest " + _tokens[first + 6].Text + " ";
        return positive
            ? new Term(quest + verb, quest + "not " + verb, TermJoin.None)
            : new Term(quest + "not " + verb, quest + verb, TermJoin.None);
    }

    /// <summary>
    ///     C3: a bare name's subject, its last assignment's literal or <c>random A to B</c> when that assignment is on
    ///     the head's path and no loop around the head assigns the name again; else "NAME (a bare name)".
    /// </summary>
    private string BareSubject(string name, ShadowkeySimkinBlock place)
    {
        var bare = name + " (a bare name)";
        if (place.ParentId < 0 || place.KeywordToken < 0 || !Assignments().TryGetValue(name, out var ordinals))
        {
            return bare;
        }

        // The statements before the head are those whose first token precedes its keyword: one range.
        var before = LowerBound(FirstTokens(), place.KeywordToken);
        var index = LowerBound(ordinals, before) - 1;
        if (index < 0)
        {
            return bare;
        }

        var last = _statements[ordinals[index]];
        if (!IsWithin(place.ParentId, last.BlockId) || AssignedValue(last) is not { } value)
        {
            return bare;
        }

        for (var id = place.Id; id >= 0; id = _blocks[id].ParentId)
        {
            var loop = _blocks[id];
            if (loop.Kind is not (ShadowkeySimkinBlockKind.While or ShadowkeySimkinBlockKind.For
                or ShadowkeySimkinBlockKind.Foreach))
            {
                continue;
            }

            // The statements inside a block are those whose first token lies between its braces: one range.
            var low = LowerBound(FirstTokens(), loop.OpenToken + 1);
            var high = LowerBound(FirstTokens(), loop.CloseToken);
            var inLoop = LowerBound(ordinals, high) - LowerBound(ordinals, low);
            var lastInLoop = last.Ordinal >= low && last.Ordinal < high ? 1 : 0;
            if (inLoop > lastInLoop)
            {
                return bare;
            }
        }

        return value;
    }

    /// <summary>
    ///     What an assigning statement assigns, as C3 prints it: an Assignment of one number or string literal, or a
    ///     call assigned from <c>Random(A, B)</c> with A and B runs of digits; else null.
    /// </summary>
    private string? AssignedValue(ShadowkeySimkinStatement statement)
    {
        var first = statement.FirstToken;
        var end = first + statement.TokenCount;
        if (first < 0 || end > _tokens.Count)
        {
            return null;
        }

        if (end > first && _tokens[end - 1].Is(";"))
        {
            end--;
        }

        if (end - first < 3 || !_tokens[first + 1].Is("="))
        {
            return null;
        }

        if (statement.Kind == ShadowkeySimkinStatementKind.Assignment && end - first == 3 &&
            _tokens[first + 2].Kind is ShadowkeySimkinTokenKind.Number or ShadowkeySimkinTokenKind.String)
        {
            return OperandText(_tokens[first + 2]);
        }

        if (statement.Kind == ShadowkeySimkinStatementKind.Call && end - first == 8 &&
            Spells(first + 2, end, ["Random", "("]) && IsDigits(_tokens[first + 4]) && _tokens[first + 5].Is(",") &&
            IsDigits(_tokens[first + 6]) && _tokens[first + 7].Is(")"))
        {
            return "random " + _tokens[first + 4].Text + " to " + _tokens[first + 6].Text;
        }

        return null;
    }

    /// <summary>
    ///     Per name, the ordinals (ascending) of the statements that assign it: an Assignment whose Target is the name,
    ///     or a Call whose AssignedTo is the name (both compared ordinal). Built once, when first asked.
    /// </summary>
    private Dictionary<string, List<int>> Assignments()
    {
        if (_assignments is not null)
        {
            return _assignments;
        }

        var assignments = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        foreach (var statement in _statements)
        {
            var target = statement.Kind switch
            {
                ShadowkeySimkinStatementKind.Assignment => statement.Target,
                ShadowkeySimkinStatementKind.Call => statement.AssignedTo,
                _ => null
            };
            if (target is null)
            {
                continue;
            }

            if (!assignments.TryGetValue(target, out var list))
            {
                list = [];
                assignments.Add(target, list);
            }

            list.Add(statement.Ordinal);
        }

        _assignments = assignments;
        return assignments;
    }

    /// <summary>The first token of every statement, in statement order (ascending).</summary>
    private int[] FirstTokens()
    {
        if (_firstTokens is not null)
        {
            return _firstTokens;
        }

        var firstTokens = new int[_statements.Count];
        for (var s = 0; s < firstTokens.Length; s++)
        {
            firstTokens[s] = _statements[s].FirstToken;
        }

        _firstTokens = firstTokens;
        return firstTokens;
    }

    /// <summary>Whether <paramref name="block" /> is <paramref name="ancestor" /> or lies inside it.</summary>
    private bool IsWithin(int block, int ancestor)
    {
        for (var id = block; id >= 0; id = _blocks[id].ParentId)
        {
            if (id == ancestor)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>C0: the run without the parentheses that wrap it whole, pair after pair.</summary>
    private (int First, int End) Unwrap(int first, int end)
    {
        while (end - first >= 2 && _tokens[first].Is("(") && _tokens[end - 1].Is(")") && Closes(first, end - 1))
        {
            first++;
            end--;
        }

        return (first, end);
    }

    /// <summary>
    ///     Whether the <c>(</c> at <paramref name="open" /> is matched by the <c>)</c> at <paramref name="close" />.
    /// </summary>
    private bool Closes(int open, int close)
    {
        var depth = 0;
        for (var t = open; t <= close; t++)
        {
            if (_tokens[t].Is("("))
            {
                depth++;
            }
            else if (_tokens[t].Is(")"))
            {
                depth--;
                if (depth == 0)
                {
                    return t == close;
                }
            }
        }

        return false;
    }

    /// <summary>
    ///     Whether the tokens from <paramref name="at" /> spell <paramref name="texts" />, each an identifier or a
    ///     punctuation, exactly.
    /// </summary>
    private bool Spells(int at, int end, ReadOnlySpan<string> texts)
    {
        if (at < 0 || end - at < texts.Length)
        {
            return false;
        }

        for (var i = 0; i < texts.Length; i++)
        {
            var token = _tokens[at + i];
            if (token.Kind is not (ShadowkeySimkinTokenKind.Identifier or ShadowkeySimkinTokenKind.Punctuation) ||
                !string.Equals(token.Text, texts[i], StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    private bool IsName(int index)
    {
        return _tokens[index].Kind == ShadowkeySimkinTokenKind.Identifier;
    }

    /// <summary>A reading and its negation (C5), and what joins its parts at its top level.</summary>
    private readonly record struct Term(string Text, string Negated, TermJoin Join);
}
