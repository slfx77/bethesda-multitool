using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The fields a Shadowkey script record (<c>SSIM</c>) states about BMT's reader (<see cref="ShadowkeySimkinScript" />):
///     <c>Reader</c> (one line), <c>Members</c>, <c>Skipped</c> and <c>ReaderNotes</c>. Every line number is a line by the
///     record rule (<see cref="ShadowkeySimkinLines" />: CR LF, LF and a lone CR each end a line) except in ReaderNotes,
///     which are the reader's own notes verbatim, whose line numbers count LF only (the two differ in 163 retail files).
///     "Kept" is always printed beside the tokens skipped. A kept method's Members line also gives its statements and
///     blocks, or why it is unstructured (<see cref="ShadowkeySimkinStatements" />). The scripts are Latin-1 text, one
///     byte one character; the install's binary files are LITTLE-endian (the N-Gage's ARM), which nothing here reads.
///     See docs/formats/reference/shadowkey.md.
///     <para>
///         Bounds: Members shows at most <see cref="MaximumMemberLines" /> lines, Skipped
///         <see cref="MaximumSkippedLines" /> and ReaderNotes <see cref="MaximumNoteLines" />; a longer list shows its
///         first lines and a last line <c>... and N more</c>.
///     </para>
/// </summary>
internal static class ShadowkeyScriptReaderFields
{
    /// <summary>The most member lines one record shows.</summary>
    public const int MaximumMemberLines = 1024;

    /// <summary>The most skipped-run lines one record shows.</summary>
    public const int MaximumSkippedLines = 256;

    /// <summary>The most reader notes one record shows.</summary>
    public const int MaximumNoteLines = 64;

    private const string ReaderField = "Reader";
    private const string MembersField = "Members";
    private const string SkippedField = "Skipped";
    private const string ReaderNotesField = "ReaderNotes";
    private const string NoMethodRefusal = "the member list holds no method";

    /// <summary>Adds Reader, then Members, Skipped and ReaderNotes when each has a line, in that order.</summary>
    /// <param name="fields">The record's fields.</param>
    /// <param name="parsed">The file as the records parsed it, with one body per kept method.</param>
    /// <param name="cancellationToken">Checked before the fields are written.</param>
    /// <exception cref="ArgumentException"><paramref name="parsed" /> does not hold one body per kept method.</exception>
    public static void Add(Dictionary<string, object?> fields, ShadowkeyParsedScript parsed,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fields);
        ArgumentNullException.ThrowIfNull(parsed);
        cancellationToken.ThrowIfCancellationRequested();
        var script = parsed.Script;
        var lineStarts = parsed.LineStarts;
        if (parsed.Bodies.Count != script.Methods.Count)
        {
            throw new ArgumentException("the parsed script needs one body per kept method", nameof(parsed));
        }

        fields[ReaderField] = ReaderLine(script);
        var members = new List<(ShadowkeySimkinMember Member, ShadowkeySimkinBody? Body)>(script.Members.Count);
        var method = 0;
        foreach (var member in script.Members)
        {
            ShadowkeySimkinBody? body = null;
            if (member.Kind == ShadowkeySimkinMemberKind.Method && method < parsed.Bodies.Count)
            {
                body = parsed.Bodies[method];
                method++;
            }

            members.Add((member, body));
        }

        var memberLines = Lines(members, MaximumMemberLines, item => MemberLine(item.Member, lineStarts, item.Body));
        if (memberLines is not null)
        {
            fields[MembersField] = memberLines;
        }

        if (Lines(script.SkippedRuns, MaximumSkippedLines, run => SkippedLine(run, lineStarts)) is { } skipped)
        {
            fields[SkippedField] = skipped;
        }

        if (Lines(script.Notes, MaximumNoteLines, static note => note) is { } notes)
        {
            fields[ReaderNotesField] = notes;
        }
    }

    /// <summary>The Reader line: what the reader kept, beside the tokens it skipped, or why it did not read the file.</summary>
    /// <param name="script">The reader's parse.</param>
    /// <returns>The line.</returns>
    internal static string ReaderLine(ShadowkeySimkinScript script)
    {
        ArgumentNullException.ThrowIfNull(script);
        if (!script.IsParsed && !string.Equals(script.Refusal, NoMethodRefusal, StringComparison.Ordinal))
        {
            return "not read by BMT's reader: " + script.Refusal;
        }

        var culture = CultureInfo.InvariantCulture;
        var builder = new StringBuilder("BMT's reader: ");
        if (script.IsParsed)
        {
            var methods = script.Methods.Count;
            builder.Append(culture, $"{methods} {Plural(methods, "method", "methods")} kept; ");
        }
        else
        {
            builder.Append("no method kept (the member list holds no method); ");
        }

        var tokens = script.SkippedTokens;
        builder.Append(culture, $"{tokens} {Plural(tokens, "token", "tokens")} skipped");
        var runs = script.SkippedRuns.Count;
        if (runs > 0)
        {
            builder.Append(culture, $" in {runs} {Plural(runs, "run", "runs")}");
        }

        var tolerated = script.Notes.Count(static note =>
            note.StartsWith(ShadowkeySimkinScript.ToleratedPrefix, StringComparison.Ordinal));
        if (tolerated > 0)
        {
            builder.Append(culture, $"; {tolerated} tolerated");
        }

        if (script.Notes.Count > 0)
        {
            builder.Append("; see ReaderNotes (their line numbers count LF only)");
        }

        return builder.ToString();
    }

    /// <summary>
    ///     One Members line: the member's name, its parameters for a method, its line and what the walk made of it; a kept
    ///     method's line ends with its statements and blocks, or with why it is unstructured.
    /// </summary>
    /// <param name="member">The member.</param>
    /// <param name="lineStarts">The line starts of the script's text.</param>
    /// <param name="body">For a kept method, its body (<see cref="ShadowkeySimkinStatements.Read" />); else null.</param>
    /// <returns>The line.</returns>
    internal static string MemberLine(ShadowkeySimkinMember member, int[] lineStarts, ShadowkeySimkinBody? body)
    {
        ArgumentNullException.ThrowIfNull(member);
        ArgumentNullException.ThrowIfNull(lineStarts);
        var culture = CultureInfo.InvariantCulture;
        var line = ShadowkeySimkinLines.LineOf(lineStarts, member.SourceStart);
        var parameters = string.Join(", ", member.Parameters);
        return member.Kind switch
        {
            ShadowkeySimkinMemberKind.Method =>
                string.Create(culture, $"{member.Name}({parameters}), line {line}") + BodySuffix(body),
            ShadowkeySimkinMemberKind.LaterMethod => string.Create(culture,
                $"{member.Name}({parameters}), line {line}: a later member of this name; BMT's reader keeps the first"),
            ShadowkeySimkinMemberKind.MethodWithoutBody => string.Create(culture,
                $"{member.Name}, line {line}: no body; skipped"),
            ShadowkeySimkinMemberKind.Unfinished => string.Create(culture,
                $"{member.Name}, line {line}: its parameters run to the end of its member"),
            _ => string.Create(culture, $"{member.Name}, line {line}: field")
        };
    }

    /// <summary>
    ///     The end of a kept method's Members line: <c>: N statements</c> (<c>: no statement</c> for none), then
    ///     <c>, B blocks</c> when the body holds blocks besides itself; or <c>: unstructured: </c> and the reason; empty
    ///     without a body.
    /// </summary>
    private static string BodySuffix(ShadowkeySimkinBody? body)
    {
        if (body is null)
        {
            return string.Empty;
        }

        if (body.Unstructured is not null)
        {
            return ": unstructured: " + body.Unstructured;
        }

        var culture = CultureInfo.InvariantCulture;
        var builder = new StringBuilder(": ");
        var statements = body.Statements.Count;
        if (statements == 0)
        {
            builder.Append("no statement");
        }
        else
        {
            builder.Append(culture, $"{statements} {Plural(statements, "statement", "statements")}");
        }

        var blocks = body.Blocks.Count - 1;
        if (blocks > 0)
        {
            builder.Append(culture, $", {blocks} {Plural(blocks, "block", "blocks")}");
        }

        return builder.ToString();
    }

    /// <summary>One Skipped line: the run's lines, where the walk was, how many tokens and their preview.</summary>
    /// <param name="run">The skipped run.</param>
    /// <param name="lineStarts">The line starts of the script's text.</param>
    /// <returns>The line.</returns>
    internal static string SkippedLine(ShadowkeySimkinSkippedRun run, int[] lineStarts)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(lineStarts);
        var culture = CultureInfo.InvariantCulture;
        var first = ShadowkeySimkinLines.LineOf(lineStarts, run.SourceStart);
        var last = ShadowkeySimkinLines.LineOf(lineStarts, run.SourceStart + Math.Max(run.SourceLength, 1) - 1);
        var lines = first == last
            ? string.Create(culture, $"line {first}")
            : string.Create(culture, $"lines {first} to {last}");
        var where = run.Kind switch
        {
            ShadowkeySimkinSkipKind.BeforeList => "before the list",
            ShadowkeySimkinSkipKind.MemberLevel when run.AllIdentifiers => "at member level, all names",
            ShadowkeySimkinSkipKind.MemberLevel => "at member level",
            ShadowkeySimkinSkipKind.BetweenBodyAndBracket => "between a body and its ]",
            ShadowkeySimkinSkipKind.MethodWithoutBody => "in a member with no body",
            _ => "after the list"
        };
        var count = run.TokenCount;
        return string.Create(culture, $"{lines}, {where}: {count} {Plural(count, "token", "tokens")}: {run.Preview}");
    }

    /// <summary>The items' lines joined with LF, at most <paramref name="bound" /> and a count of the rest; null when none.</summary>
    private static string? Lines<T>(IReadOnlyList<T> items, int bound, Func<T, string> line)
    {
        if (items.Count == 0)
        {
            return null;
        }

        var shown = Math.Min(items.Count, bound);
        var lines = new List<string>(shown + 1);
        for (var i = 0; i < shown; i++)
        {
            lines.Add(line(items[i]));
        }

        if (items.Count > bound)
        {
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"... and {items.Count - bound} more"));
        }

        return string.Join("\n", lines);
    }

    private static string Plural(int count, string one, string many)
    {
        return count == 1 ? one : many;
    }
}
