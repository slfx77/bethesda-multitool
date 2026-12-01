using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Fallout.Scripts;

/// <summary>
///     <c>SCRIPTS\SCRIPTS.LST</c>, the list every script number of the game points into: one line per script,
///     <c>name.int ; comment # tags</c> (960 Fallout lines, 1,303 Fallout 2 lines; a comment may itself hold a
///     <c>;</c>). THE LIST RULE: a script's message list number n is line n - 1 (0-based), whose stem names
///     <c>TEXT\ENGLISH\DIALOG\&lt;stem&gt;.MSG</c> (FALLOUTW 0x494934 <c>lea ebx,[eax-1]</c> with 0x492c14; FALLOUT2
///     0x4a60b4 with 0x4a449c). The data agree: Killian is line 46, list 47; ACNagor line 220, list 221; the named text
///     exists under line n - 1 for 98.9% of listed scripts in both games, against 42.6% (Fallout) and 30.1% (Fallout 2)
///     for line n and 42.4% and 43.0% for line n - 2 (VERIFY.md V8c).
///     <para>
///         Three Fallout lines name <c>.SSL</c> files (MVAirloc, MVBShelf, MVSctShf), so a script is matched by its
///         STEM, ignoring case, and those three count as listed; 14 Fallout and 15 Fallout 2 names stand on two lines,
///         so a script can have more than one list number (<see cref="LinesOf" /> gives every one). A script no line
///         names (68 Fallout, 195 Fallout 2 files) is not listed: its own message list is unknown.
///     </para>
///     <para>
///         The <c>local_vars=</c> tag is read with spaces allowed inside it: 959 of 960 Fallout lines carry it where
///         a search for the exact text <c>local_vars=</c> finds 957, because two lines spell it <c>local_ vars=</c>.
///     </para>
///     <para>
///         A line is read as Latin-1, one character per byte, so its name, stem and tags stay as stored (they are
///         keys); its comment, the one part a person reads (the Dialogue view's quest names, the script listing's
///         header), is trimmed of ASCII white space and decoded as the games' font draws text
///         (<see cref="FalloutText" />). No line of either game's list holds a byte from 0x80 or a tab in the six
///         installs measured (F12-TEXT-GLYPHS measure/g7), so every shipped comment reads as it did.
///     </para>
/// </summary>
internal sealed class FalloutScriptList
{
    /// <summary>The list's path in the game's data.</summary>
    public const string Path = @"SCRIPTS\SCRIPTS.LST";

    /// <summary>Where a list's message file lives.</summary>
    public const string DialogDirectory = @"TEXT\ENGLISH\DIALOG";

    /// <summary>The white space a comment is trimmed of: ASCII's (0x85 and 0xA0 are not white space here).</summary>
    private static readonly char[] AsciiWhiteSpace = [' ', '\t', '\n', '\v', '\f', '\r'];

    private readonly Dictionary<string, List<FalloutScriptListEntry>> _byStem;

    private FalloutScriptList(IReadOnlyList<FalloutScriptListEntry> entries)
    {
        Entries = entries;
        _byStem = new Dictionary<string, List<FalloutScriptListEntry>>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            if (!_byStem.TryGetValue(entry.Stem, out var lines))
            {
                lines = [];
                _byStem[entry.Stem] = lines;
            }

            lines.Add(entry);
        }
    }

    /// <summary>Every line, in order (a blank line keeps its place as an entry with an empty name).</summary>
    public IReadOnlyList<FalloutScriptListEntry> Entries { get; }

    /// <summary>The lines that name a script stem, in line order; empty when none does.</summary>
    /// <param name="stem">A script's file stem (<c>KILLIAN</c>).</param>
    /// <returns>The lines.</returns>
    public IReadOnlyList<FalloutScriptListEntry> LinesOf(string stem)
    {
        ArgumentNullException.ThrowIfNull(stem);
        return _byStem.TryGetValue(stem, out var lines) ? lines : [];
    }

    /// <summary>Whether a line names the script stem (a .SSL line counts by its stem).</summary>
    /// <param name="stem">A script's file stem.</param>
    /// <returns>True for a listed script.</returns>
    public bool IsListed(string stem)
    {
        ArgumentNullException.ThrowIfNull(stem);
        return _byStem.ContainsKey(stem);
    }

    /// <summary>The line message list <paramref name="listNumber" /> stands for (line n - 1), or null.</summary>
    /// <param name="listNumber">A message list number, 1-based.</param>
    /// <returns>The line, or null when the list has no such line or the line names no script.</returns>
    public FalloutScriptListEntry? EntryForList(int listNumber)
    {
        var line = listNumber - 1;
        return line >= 0 && line < Entries.Count && Entries[line].Stem.Length > 0 ? Entries[line] : null;
    }

    /// <summary>The message file of list <paramref name="listNumber" />, or null when no line stands for it.</summary>
    /// <param name="listNumber">A message list number, 1-based.</param>
    /// <returns>The path, <c>TEXT\ENGLISH\DIALOG\&lt;stem&gt;.MSG</c>.</returns>
    public string? MessageFileFor(int listNumber)
    {
        return EntryForList(listNumber) is { } entry ? DialogDirectory + "\\" + entry.Stem + ".MSG" : null;
    }

    /// <summary>Parses the list; it never fails (an unreadable line is kept with what it has).</summary>
    /// <param name="bytes">The file.</param>
    /// <returns>The list.</returns>
    public static FalloutScriptList Parse(ReadOnlySpan<byte> bytes)
    {
        var text = Encoding.Latin1.GetString(bytes);
        var lines = text.Split('\n');
        var count = lines.Length > 0 && lines[^1].Trim().Length == 0 ? lines.Length - 1 : lines.Length;
        var entries = new List<FalloutScriptListEntry>(count);
        for (var i = 0; i < count; i++)
        {
            entries.Add(ParseLine(i, lines[i].TrimEnd('\r')));
        }

        return new FalloutScriptList(entries);
    }

    /// <summary>
    ///     The list of given lines, each at its 0-based place and read as <see cref="Parse" /> reads it; a place no
    ///     line is given for is a blank line (it names no script, as a blank line of the file does). The script records
    ///     keep every line that names a script (<see cref="FalloutScriptListEntry.Text" />), so the list read back from
    ///     them answers <see cref="LinesOf" />, <see cref="IsListed" />, <see cref="EntryForList" /> and
    ///     <see cref="MessageFileFor" /> as the file does.
    /// </summary>
    /// <param name="lines">The lines as stored (their CR removed), each with its 0-based place.</param>
    /// <returns>The list.</returns>
    /// <exception cref="ArgumentException">Two lines are given for one place, or a place is negative.</exception>
    public static FalloutScriptList FromLines(IEnumerable<(int Line, string Text)> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var byLine = new SortedDictionary<int, string>();
        foreach (var (line, text) in lines)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(line);
            ArgumentNullException.ThrowIfNull(text);
            if (!byLine.TryAdd(line, text))
            {
                throw new ArgumentException($"SCRIPTS.LST line {line} is given twice.", nameof(lines));
            }
        }

        var count = byLine.Count == 0 ? 0 : byLine.Keys.Last() + 1;
        var entries = new List<FalloutScriptListEntry>(count);
        for (var i = 0; i < count; i++)
        {
            entries.Add(ParseLine(i, byLine.GetValueOrDefault(i, string.Empty)));
        }

        return new FalloutScriptList(entries);
    }

    private static FalloutScriptListEntry ParseLine(int index, string line)
    {
        var semicolon = line.IndexOf(';', StringComparison.Ordinal);
        var name = (semicolon < 0 ? line : line[..semicolon]).Trim();
        var rest = semicolon < 0 ? string.Empty : line[(semicolon + 1)..];
        var hash = rest.IndexOf('#', StringComparison.Ordinal);
        var comment = FalloutText.DecodeLatin1((hash < 0 ? rest : rest[..hash]).Trim(AsciiWhiteSpace));
        var tags = hash < 0 ? string.Empty : rest[hash..];
        var localVariables = ReadLocalVariables(tags);
        var dot = name.LastIndexOf('.');
        var stem = dot > 0 ? name[..dot] : name;
        var mapInit = tags.Contains("map_init", StringComparison.OrdinalIgnoreCase);
        return new FalloutScriptListEntry(index, name, stem, comment, localVariables, mapInit) { Text = line };
    }

    /// <summary>The count of a <c>local_vars=N</c> tag (spaces allowed around its parts), or null.</summary>
    private static int? ReadLocalVariables(string tags)
    {
        var at = tags.IndexOf("local_", StringComparison.OrdinalIgnoreCase);
        if (at < 0)
        {
            return null;
        }

        var rest = tags[(at + "local_".Length)..].TrimStart();
        if (!rest.StartsWith("vars", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        rest = rest[4..].TrimStart();
        if (!rest.StartsWith('='))
        {
            return null;
        }

        rest = rest[1..].TrimStart();
        var digits = 0;
        while (digits < rest.Length && (char.IsAsciiDigit(rest[digits]) || (digits == 0 && rest[0] == '-')))
        {
            digits++;
        }

        return int.TryParse(rest.AsSpan(0, digits), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture,
            out var count)
            ? count
            : null;
    }
}
