using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Fallout.Scripts;

/// <summary>
///     Writes a Fallout script as a STATEMENT listing in BethesdaMultitool's own notation (the games ship byte code
///     only). The header names the file, the GAME and the OPCODE TABLE first, then the counts, the script's
///     <c>SCRIPTS.LST</c> lines, the names' evidence, the values that name another function in each game (both names)
///     and every condition; then the init code and each procedure, one line per statement
///     (<see cref="FalloutScriptStatementReader" />): its offset, indented by the <c>if</c> sides and loops that hold
///     it, and the statement as an expression (<c>giq_option(4, 221, 103, Node002, 50)</c>, a procedure index shown by
///     its name). <c>if</c>, <c>while</c>, jumps, returns and dropped values are lines too. A statement whose arguments
///     the stack did not hold shows "?" and the condition that says why; an opcode whose effect is not settled is
///     written as its raw word.
///     <para>
///         A MESSAGE TEXT is quoted (cut at <see cref="MaximumTextLength" /> characters) only when the script is
///         listed in <c>SCRIPTS.LST</c>, the call's list number names a line of it, and that line's file holds the
///         number; a list that is not the script's own shows that script's name with the text. A script no line
///         names never shows a text: its list numbers name other characters' files (Fallout 2: 941 of 4,591 constant
///         pairs of its 86 unlisted speaking scripts would get one, every one wrong). The listing reports this as
///         the conditions <see cref="FalloutScriptConditionKind.UnlistedScript" />,
///         <see cref="FalloutScriptConditionKind.ListWithoutFile" /> and
///         <see cref="FalloutScriptConditionKind.MessageMissing" /> (<see cref="ContextConditions" />). UTF-8 text with
///         LF line ends; nothing is evaluated.
///     </para>
/// </summary>
internal static class FalloutScriptListing
{
    /// <summary>The most characters of a message text a comment quotes.</summary>
    public const int MaximumTextLength = 70;

    private const string Indent = "  ";

    private const int CommentColumn = 56;

    /// <summary>
    ///     The dialogue and message calls whose arguments name a message list and a message (list, then message, in
    ///     push order: REPORT.md part 5; VERIFY.md V8a), with the place of the list argument; the same values in both
    ///     games.
    /// </summary>
    private static readonly Dictionary<int, int> MessageCalls = new()
    {
        [0x811E] = 0, // gsay_reply (list, msg)
        [0x8120] = 0, // gsay_message (list, msg, reaction)
        [0x811F] = 0, // gsay_option (list, msg, target, reaction)
        [0x8121] = 1, // giq_option (iq, list, msg, target, reaction)
        [0x8105] = 0 // message_str (list, msg)
    };

    /// <summary>The listing of a script.</summary>
    /// <param name="file">The script.</param>
    /// <param name="context">
    ///     The install's list and message files, or <see cref="FalloutScriptListingContext.None" />.
    /// </param>
    /// <param name="highlights">Spans of branch expressions and diagnostics, when requested.</param>
    /// <returns>The listing text.</returns>
    public static string Write(FalloutScriptFile file, FalloutScriptListingContext context,
        List<FalloutListingHighlight>? highlights = null)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(context);
        List<FalloutListingHighlight>? bodySpans = highlights is null ? null : [];
        var writer = new Writer(file, context, bodySpans);
        var body = writer.WriteBody();
        var builder = new StringBuilder();
        writer.WriteHeader(builder, highlights);
        builder.Append('\n');
        if (bodySpans is not null)
        {
            foreach (var span in bodySpans)
            {
                highlights!.Add(span with { Start = span.Start + builder.Length });
            }
        }

        builder.Append(body);
        return builder.ToString();
    }

    /// <summary>
    ///     The conditions a listing adds from the install (an unlisted script, a list with no file, a message its file
    ///     does not hold), each once, in code order.
    /// </summary>
    /// <param name="file">The script.</param>
    /// <param name="context">The install's list and message files.</param>
    /// <returns>The conditions.</returns>
    public static IReadOnlyList<FalloutScriptCondition> ContextConditions(
        FalloutScriptFile file, FalloutScriptListingContext context)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(context);
        var writer = new Writer(file, context);
        writer.WriteBody();
        return writer.Added;
    }

    /// <summary>The listing of a script whose tables could not be located: its header and why.</summary>
    /// <param name="name">The file's name.</param>
    /// <param name="game">The game of its install.</param>
    /// <param name="bytes">Its size.</param>
    /// <param name="error">Why it could not be read.</param>
    /// <returns>The listing text.</returns>
    public static string WriteUnread(string name, BethesdaGame game, int bytes, string error)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(error);
        var table = FalloutScriptOpcodeTable.For(game);
        var builder = new StringBuilder();
        Line(builder, $"; {name}  {FalloutScriptOpcodeTable.GameName(game)}  opcode table: {table.Label}");
        Line(builder, $"; {bytes} bytes; not read: {error}");
        return builder.ToString();
    }

    private readonly record struct ListingComment(string Text, int DiagnosticStart = -1)
    {
        public static implicit operator ListingComment(string text) => new(text);
        public override string ToString() => Text;
    }

    private static string Quote(string text)
    {
        var flat = text.Replace("\r\n", " ", StringComparison.Ordinal).Replace('\n', ' ').Replace('\r', ' ')
            .Replace('\t', ' ');
        return flat.Length <= MaximumTextLength
            ? "\"" + flat + "\""
            : "\"" + flat[..(MaximumTextLength - 3)] + "...\"";
    }

    private static string Pad(string title, string comment)
    {
        return $"{title,-40} ; {comment}";
    }

    private static void Line(StringBuilder builder, string text)
    {
        builder.Append(text).Append('\n');
    }

    /// <summary>One listing being written: its context conditions and its statement count.</summary>
    private sealed class Writer(FalloutScriptFile file, FalloutScriptListingContext context,
        List<FalloutListingHighlight>? bodySpans = null)
    {
        private readonly HashSet<(FalloutScriptConditionKind, int?)> _added = [];
        private readonly string _stem = Path.GetFileNameWithoutExtension(file.Name);

        public List<FalloutScriptCondition> Added { get; } = [];

        public int Statements { get; private set; }

        private bool Listed => context.List?.IsListed(_stem) == true;

        public void WriteHeader(StringBuilder builder, List<FalloutListingHighlight>? highlights)
        {
            Line(builder, $"; {file.Name}  {FalloutScriptOpcodeTable.GameName(file.Game)}  opcode table: "
                          + file.OpcodeTable.Label);
            Line(builder, string.Create(CultureInfo.InvariantCulture,
                $"; {file.Bytes.Length} bytes; {file.Procedures.Count} procedures; ")
                + string.Create(CultureInfo.InvariantCulture, $"{file.Identifiers.Count} identifiers; ")
                + string.Create(CultureInfo.InvariantCulture,
                    $"{file.Strings.Count} strings; {file.Instructions.Count} instructions; {Statements} statements"));
            WriteListLines(builder);
            WriteEvidence(builder);
            var conditions = file.Conditions.Concat(Added).ToList();
            if (conditions.Count == 0)
            {
                Line(builder, "; conditions: none");
                return;
            }

            foreach (var condition in conditions)
            {
                var where = condition.Offset is { } offset ? $" at 0x{offset:X4}" : string.Empty;
                var procedure = condition.Procedure is { } index ? $" in {file.ProcedureName(index)}" : string.Empty;
                const string prefix = "; condition: ";
                var kind = condition.Kind.ToString();
                highlights?.Add(new FalloutListingHighlight(builder.Length + prefix.Length, kind.Length, true));
                Line(builder, $"{prefix}{kind}{where}{procedure}: {condition.Words}");
            }
        }

        public string WriteBody()
        {
            Statements = 0;
            if (context.List is not null && !Listed)
            {
                Add(FalloutScriptConditionKind.UnlistedScript, null, null,
                    "no SCRIPTS.LST line names this script: its own message list is unknown, and a list number it "
                    + "names is another script's, so no message text is shown");
            }

            var builder = new StringBuilder();
            var byOffset = file.Conditions.Where(c => c.Offset is not null).GroupBy(c => c.Offset!.Value)
                .OrderBy(g => g.Key).ToList();
            if (file.CodeStart < file.InitEnd)
            {
                Line(builder, Pad("init", $"0x{file.CodeStart:X4} to 0x{file.InitEnd:X4}"));
                WriteRegion(builder, null, file.CodeStart, file.InitEnd, byOffset);
            }

            foreach (var procedure in file.Procedures)
            {
                var title = $"procedure {procedure.Index} {procedure.Name ?? "(no name)"}";
                if (procedure.SharesBodyWith is { } owner)
                {
                    Line(builder, Pad(title, $"shares the body of procedure {owner} ({file.ProcedureName(owner)})"));
                    continue;
                }

                if (procedure.BodyOffset == 0)
                {
                    Line(builder, Pad(title, "no body (offset 0)"));
                    continue;
                }

                if (!procedure.HasBody)
                {
                    Line(builder, Pad(title, procedure.BodyEnd == 0
                        ? $"the body offset 0x{procedure.BodyOffset:X} is not inside the code"
                        : "an empty body at the end of the file"));
                    continue;
                }

                var instructions = CountIn((int)procedure.BodyOffset, procedure.BodyEnd);
                var traits = new List<string> { $"body 0x{procedure.BodyOffset:X4}, {instructions} instructions" };
                if (procedure.ArgumentCount > 0)
                {
                    traits.Add($"{procedure.ArgumentCount} arguments");
                }

                if (file.OpcodeTable.IsHandlerName(procedure.Name))
                {
                    traits.Add("handler");
                }

                if (procedure.Flags != 0)
                {
                    traits.Add($"flags 0x{procedure.Flags:X}");
                }

                Line(builder, Pad(title, string.Join(", ", traits)));
                WriteRegion(builder, procedure, (int)procedure.BodyOffset, procedure.BodyEnd, byOffset);
            }

            return builder.ToString();
        }

        private void WriteListLines(StringBuilder builder)
        {
            if (context.List is not { } list)
            {
                Line(builder, "; no install: SCRIPTS.LST and the message texts were not read");
                return;
            }

            if (!Listed)
            {
                Line(builder, "; SCRIPTS.LST: no line names this script, so its own message list is unknown");
                return;
            }

            foreach (var entry in list.LinesOf(_stem))
            {
                var locals = entry.LocalVariables is { } count ? $"; local_vars={count}" : string.Empty;
                Line(builder, $"; SCRIPTS.LST line {entry.Line} {entry.Name}: message list {entry.ListNumber} "
                              + $"({entry.Stem}.MSG); {entry.Comment}{locals}");
            }
        }

        private void WriteEvidence(StringBuilder builder)
        {
            var used = new SortedSet<int>();
            foreach (var instruction in file.Instructions)
            {
                if (!instruction.IsPush)
                {
                    used.Add(instruction.Value);
                }
            }

            var counts = new int[4];
            foreach (var value in used)
            {
                if (file.OpcodeTable.Find(value) is { } opcode)
                {
                    counts[(int)opcode.NameEvidence]++;
                }
            }

            Line(builder, $"; opcode names used here: {counts[0]} read in both executables, {counts[1]} in one, "
                          + $"{counts[2]} from documentation pages, {counts[3]} ours");
            var bound = used.Where(FalloutScriptOpcodeTable.GameBoundValues.Contains).ToList();
            if (bound.Count == 0)
            {
                return;
            }

            // Both games' names, so a person sees which table a listing was read with without knowing them.
            var fallout = FalloutScriptOpcodeTable.For(BethesdaGame.Fallout1);
            var fallout2 = FalloutScriptOpcodeTable.For(BethesdaGame.Fallout2);
            var uses = bound.Select(value => string.Create(CultureInfo.InvariantCulture,
                $"{value:X4} {fallout.Find(value)!.Name} in Fallout, {fallout2.Find(value)!.Name} in Fallout 2 ")
                + string.Create(CultureInfo.InvariantCulture,
                    $"({file.Instructions.Count(i => i.Value == value)})"));
            Line(builder, "; values bound to another function in each game, used here: " + string.Join("; ", uses));
        }

        private int CountIn(int start, int end)
        {
            var count = 0;
            var list = file.Instructions;
            for (var i = file.IndexOf(start); i >= 0 && i < list.Count && list[i].Offset < end; i++)
            {
                count++;
            }

            return count;
        }

        private void WriteRegion(
            StringBuilder builder, FalloutScriptProcedure? procedure, int start, int end,
            List<IGrouping<int, FalloutScriptCondition>> byOffset)
        {
            var flow = FalloutScriptFlow.Of(file, procedure);
            var pending = byOffset.Where(g => g.Key >= start && g.Key < end).ToList();
            var shown = 0;
            foreach (var statement in FalloutScriptStatementReader.Read(file, procedure))
            {
                if (statement.IsStatement)
                {
                    Statements++;
                }

                var comments = new List<ListingComment>();
                var text = Text(statement, comments);

                // The conditions of the instructions this line completes (a string operand, a call, the opcode).
                while (shown < pending.Count && pending[shown].Key <= statement.Offset)
                {
                    comments.AddRange(pending[shown].Select(c => new ListingComment("! " + c.Words, 0)));
                    shown++;
                }

                var depth = flow.GuardsOf(statement.Offset).Count + flow.LoopsOf(statement.Offset).Count;
                var line = string.Create(CultureInfo.InvariantCulture,
                    $"{Indent}{statement.Offset:X4}  {new string(' ', 2 * depth)}{text}");
                if (bodySpans is not null)
                {
                    if (statement.Kind is FalloutScriptStatementKind.If or FalloutScriptStatementKind.While)
                    {
                        bodySpans.Add(new FalloutListingHighlight(builder.Length + line.Length - text.Length,
                            text.Length, false));
                    }

                    var column = builder.Length + Math.Max(line.Length, CommentColumn) + " ; ".Length;
                    foreach (var comment in comments)
                    {
                        if (comment.DiagnosticStart >= 0)
                        {
                            bodySpans.Add(new FalloutListingHighlight(column + comment.DiagnosticStart,
                                comment.Text.Length - comment.DiagnosticStart, true));
                        }

                        column += comment.Text.Length + "; ".Length;
                    }
                }

                Line(builder, comments.Count == 0
                    ? line
                    : $"{line.PadRight(CommentColumn)} ; {string.Join("; ", comments)}");
            }

            // A region that stops early (a bad or undefined word): its stop, after the last line.
            for (; shown < pending.Count; shown++)
            {
                foreach (var condition in pending[shown])
                {
                    var prefix = $"{Indent}{pending[shown].Key:X4}  ";
                    var diagnostic = "! " + condition.Words;
                    bodySpans?.Add(new FalloutListingHighlight(builder.Length + prefix.Length,
                        diagnostic.Length, true));
                    Line(builder, prefix + diagnostic);
                }
            }
        }

        private string Text(FalloutScriptStatement statement, List<ListingComment> comments)
        {
            if (statement.Kind == FalloutScriptStatementKind.Opcode
                && MessageCalls.TryGetValue(statement.Value, out var listAt)
                && statement.Arguments.Count > listAt + 1)
            {
                comments.Add(MessageComment(statement.Arguments[listAt], statement.Arguments[listAt + 1],
                    statement.Offset));
            }

            foreach (var argument in statement.Arguments)
            {
                Messages(argument, comments, 0);
            }

            switch (statement.Kind)
            {
                case FalloutScriptStatementKind.If:
                    comments.Insert(0, statement.Target is { } elseTarget ? $"else 0x{elseTarget:X4}" : "else ?");
                    return "if " + Describe(statement.Arguments[0]);
                case FalloutScriptStatementKind.While:
                    comments.Insert(0, statement.Target is { } exit ? $"exit 0x{exit:X4}" : "exit ?");
                    return "while " + Describe(statement.Arguments[0]);
                case FalloutScriptStatementKind.Jump:
                    if (statement.Target is { } target && target < FalloutScriptFile.BootstrapLength)
                    {
                        comments.Insert(0, "in the bootstrap: exit program");
                    }

                    return statement.Target is { } to ? $"jump 0x{to:X4}" : "jump ?";
                case FalloutScriptStatementKind.Return:
                    return statement.Arguments.Count == 0 ? "return" : "return " + Describe(statement.Arguments[0]);
                case FalloutScriptStatementKind.Discard:
                    return "discard " + Describe(statement.Arguments[0]);
                case FalloutScriptStatementKind.Store:
                    return $"variable {Describe(statement.Arguments[1])} = {Describe(statement.Arguments[0])}";
                case FalloutScriptStatementKind.Call:
                    return CallText(statement);
                case FalloutScriptStatementKind.Raw:
                    {
                        comments.Insert(0,
                            new ListingComment("! effect not settled: the stack is not followed past it", 0));
                        var word = file.Instructions[statement.Index].Word;
                        return string.Create(CultureInfo.InvariantCulture,
                            $"{file.OpcodeTable.DisplayName(statement.Value)} (raw word {word:X4})");
                    }

                default:
                    return file.OpcodeTable.DisplayName(statement.Value) + "(" + Arguments(statement) + ")";
            }
        }

        private string CallText(FalloutScriptStatement statement)
        {
            var arguments = string.Join(", ", statement.Arguments.Select(Describe));
            if (statement.Callee is { } callee && callee.TryGetInteger(out var index))
            {
                return $"call {file.ProcedureName(index)}({arguments})";
            }

            return $"call ({(statement.Callee is null ? "?" : Describe(statement.Callee))})({arguments}) "
                   + "chosen at run time";
        }

        /// <summary>An opcode statement's arguments; an option's target procedure is written by its name.</summary>
        private string Arguments(FalloutScriptStatement statement)
        {
            var target = statement.Value switch
            {
                0x811F => 2,
                0x8121 => 3,
                _ => -1
            };
            var parts = new List<string>(statement.Arguments.Count);
            for (var i = 0; i < statement.Arguments.Count; i++)
            {
                var argument = statement.Arguments[i];
                if (FalloutScriptExpression.IsNameArgument(statement.Value, i, statement.Arguments.Count, argument))
                {
                    parts.Add(file.Identifiers.Find(argument.Operand) ?? "(no such name)");
                    continue;
                }

                parts.Add(i == target && argument.TryGetInteger(out var procedure)
                    ? file.ProcedureName(procedure)
                    : Describe(argument));
            }

            return string.Join(", ", parts);
        }

        private string Describe(FalloutScriptExpression expression)
        {
            return expression.Describe(file);
        }

        /// <summary>Adds a comment for each message call inside an expression (bounded depth).</summary>
        private void Messages(FalloutScriptExpression expression, List<ListingComment> comments, int depth)
        {
            if (depth > 16)
            {
                return;
            }

            foreach (var argument in expression.Arguments)
            {
                Messages(argument, comments, depth + 1);
            }

            if (expression.Kind == FalloutScriptExpressionKind.Opcode
                && MessageCalls.TryGetValue(expression.Value, out var listAt)
                && expression.Arguments.Count > listAt + 1)
            {
                comments.Add(MessageComment(expression.Arguments[listAt], expression.Arguments[listAt + 1],
                    file.Instructions[expression.LastIndex].Offset));
            }
        }

        /// <summary>The comment of one (list, message) pair, by the rule of the class remarks.</summary>
        private ListingComment MessageComment(FalloutScriptExpression listValue, FalloutScriptExpression messageValue,
            int at)
        {
            if (!listValue.TryGetInteger(out var list))
            {
                return "list computed: " + Describe(listValue);
            }

            if (messageValue.Kind == FalloutScriptExpressionKind.String)
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"list {list}, the text itself: {Describe(messageValue)}");
            }

            if (!messageValue.TryGetInteger(out var message))
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"list {list}, message computed: {Describe(messageValue)}");
            }

            var head = string.Create(CultureInfo.InvariantCulture, $"list {list} #{message}");
            if (context.List is not { } scripts || context.Messages is null || !Listed)
            {
                return head;
            }

            if (scripts.EntryForList(list) is not { } entry)
            {
                Add(FalloutScriptConditionKind.ListWithoutFile, at, file.ProcedureAt(at),
                    string.Create(CultureInfo.InvariantCulture, $"message list {list} has no SCRIPTS.LST line"));
                return new ListingComment(head + " ! no SCRIPTS.LST line stands for this list", head.Length + 1);
            }

            if (context.Messages(list) is not { } messages)
            {
                Add(FalloutScriptConditionKind.ListWithoutFile, at, file.ProcedureAt(at),
                    string.Create(CultureInfo.InvariantCulture,
                        $"message list {list} ({entry.Stem}.MSG) is not shipped"));
                return new ListingComment($"{head} ! {entry.Stem}.MSG is not shipped", head.Length + 1);
            }

            if (messages.Find(message) is not { } text)
            {
                Add(FalloutScriptConditionKind.MessageMissing, at, file.ProcedureAt(at),
                    string.Create(CultureInfo.InvariantCulture, $"message #{message} is not in {entry.Stem}.MSG"));
                return new ListingComment($"{head} ! not in {entry.Stem}.MSG", head.Length + 1);
            }

            var own = scripts.LinesOf(_stem).Any(l => l.ListNumber == list);
            return own ? $"{head} {Quote(text)}" : $"{head} of {entry.Stem} {Quote(text)}";
        }

        private void Add(FalloutScriptConditionKind kind, int? offset, int? procedure, string words)
        {
            if (_added.Add((kind, offset)))
            {
                Added.Add(new FalloutScriptCondition(kind, offset, procedure, words));
            }
        }
    }
}

/// <summary>A UTF-16 range of the listing occupied by a diagnostic or a branch expression.</summary>
internal readonly record struct FalloutListingHighlight(int Start, int Length, bool Diagnostic);
