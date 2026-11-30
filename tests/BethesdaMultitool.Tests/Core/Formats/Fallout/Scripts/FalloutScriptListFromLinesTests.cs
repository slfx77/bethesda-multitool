using System.Text;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout.Scripts;

/// <summary>
///     SCRIPTS.LST read back from lines kept apart (F12-SCRIPT-RECORDS: FalloutScriptList.FromLines and
///     FalloutScriptListEntry.Text): each line at its place reads as the file's, a place no line is given for is a
///     blank line, and the text of a line is kept as stored, its CR removed.
/// </summary>
public sealed class FalloutScriptListFromLinesTests
{
    private const string File =
        "Alpha.int ; first one # local_vars=1\r\n" +
        "\r\n" +
        "Beta.ssl ; third line # local_ vars=3 map_init\r\n";

    [Fact]
    public void LinesAtTheirPlacesReadAsTheFile()
    {
        // Line 1 is blank in the file and given by no record: both lists hold a blank entry there, so list 2 names no
        // script in either. Near miss: lines appended in order would put Beta at line 1 (list 2).
        var file = FalloutScriptList.Parse(Encoding.Latin1.GetBytes(File));

        var lines = FalloutScriptList.FromLines(
            [(2, "Beta.ssl ; third line # local_ vars=3 map_init"), (0, "Alpha.int ; first one # local_vars=1")]);

        Assert.Equal(file.Entries, lines.Entries);
        Assert.Null(lines.EntryForList(2));
        Assert.Equal("Beta", lines.EntryForList(3)!.Stem);
        Assert.Equal(3, lines.EntryForList(3)!.LocalVariables);
        Assert.True(lines.EntryForList(3)!.MapInit);
        Assert.Equal("Alpha.int ; first one # local_vars=1", file.Entries[0].Text);
    }

    [Fact]
    public void TwoLinesForOnePlaceAreRefused()
    {
        Assert.Throws<ArgumentException>(() => FalloutScriptList.FromLines([(0, "A.int"), (0, "B.int")]));
    }
}
