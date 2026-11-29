using System.Text;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     Journal member texts for the Oblivion PSP journal tests, typed from the measurement of the retail member
///     (<c>TestOutput/mobile-20261111/PSP-ITEMS/measure/out-i4/i4-2007-4-27.txt</c>: the attribute names at lines 122, 132,
///     142, 172 and 182, the child order at line 408), never from the production layout.
/// </summary>
internal static class OblivionPspJournalFixtures
{
    /// <summary>
    ///     Two entries, LF line breaks, no indentation. Lines: 1 the root, 2 entry 0 (lines 3 to 7 its fields), 8 its end,
    ///     9 entry 1 (lines 10 to 14), 15 its end, 16 the root's end. Bytes by line: 14, 14, 22, 24, 28, 18, 19, 15, then
    ///     14, 22, 24, 22, 18, 19, 15, then 14 (no final line break): 302.
    /// </summary>
    public const string Sample =
        "<JOURNALDATA>\n" +
        "<JOURNALITEM>\n" +
        "<ITEMNAME name=\"AB\"/>\n" +
        "<ITEMDESC string=\"d1\"/>\n" +
        "<ICONTEX texture=\"ICON_X\"/>\n" +
        "<TYPE type=\"t1\"/>\n" +
        "<STYLE type=\"s1\"/>\n" +
        "</JOURNALITEM>\n" +
        "<JOURNALITEM>\n" +
        "<ITEMNAME name=\"ZZ\"/>\n" +
        "<ITEMDESC string=\"d2\"/>\n" +
        "<ICONTEX texture=\"\"/>\n" +
        "<TYPE type=\"t2\"/>\n" +
        "<STYLE type=\"s2\"/>\n" +
        "</JOURNALITEM>\n" +
        "</JOURNALDATA>";

    /// <summary>The length of <see cref="Sample" /> in bytes, counted by hand in its summary.</summary>
    public const int SampleBytes = 302;

    /// <summary>A member of the entries given, each written whole by the caller.</summary>
    public static string Document(params string[] entries)
    {
        return "<JOURNALDATA>\n" + string.Concat(entries) + "</JOURNALDATA>";
    }

    /// <summary><see cref="Sample" /> with one text replaced, ordinally; the text must occur.</summary>
    public static string SampleWith(string oldText, string newText)
    {
        if (!Sample.Contains(oldText, StringComparison.Ordinal))
        {
            throw new ArgumentException("The sample does not hold '" + oldText + "'.", nameof(oldText));
        }

        return ReplaceFirst(Sample, oldText, newText);
    }

    /// <summary>The ASCII bytes of a text.</summary>
    public static byte[] Bytes(string text)
    {
        return Encoding.ASCII.GetBytes(text);
    }

    private static string ReplaceFirst(string text, string oldText, string newText)
    {
        var at = text.IndexOf(oldText, StringComparison.Ordinal);
        return string.Concat(text.AsSpan(0, at), newText, text.AsSpan(at + oldText.Length));
    }
}
