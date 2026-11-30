using System.Text;
using BethesdaMultitool.Core.Formats.Fallout;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout;

/// <summary>
///     A message file's entries as stored (F12-SCRIPT-RECORDS: FalloutMessageFile.ReadEntries and FromEntries): every
///     copy of a repeated number in file order with its speech field, and a file read back from its entries looks up
///     as the file does (the last copy of a number).
/// </summary>
public sealed class FalloutMessageFileEntriesTests
{
    private const string Text = "{1}{ a1 }{x}\r\n# a comment\r\n{2}{}{y\r\n wrapped}{1}{}{z}";

    [Fact]
    public void TheEntriesKeepEveryCopyInOrderWithItsSpeechField()
    {
        // Near misses: the entries of the lookup (two, "x" lost), or the speech field kept untrimmed.
        var bytes = Encoding.Latin1.GetBytes(Text);
        var file = FalloutMessageFile.Parse(bytes, "TEST.MSG");

        Assert.Equal(
        [
            new FalloutMessageEntry(1, "a1", "x"),
            new FalloutMessageEntry(2, "", "y\r\n wrapped"),
            new FalloutMessageEntry(1, "", "z")
        ], FalloutMessageFile.ReadEntries(bytes));
        Assert.Equal("z", file.Find(1));
        Assert.Equal(2, file.Count);
        Assert.Equal(1, file.DuplicateIds);
    }

    [Fact]
    public void AFileOfItsEntriesLooksUpAsTheFile()
    {
        // Near miss: a file of entries that keeps the first copy of a number finds "x" for 1.
        var bytes = Encoding.Latin1.GetBytes(Text);
        var file = FalloutMessageFile.Parse(bytes, "TEST.MSG");

        var again = FalloutMessageFile.FromEntries("TEST.MSG", FalloutMessageFile.ReadEntries(bytes));

        Assert.Equal(file.Find(1), again.Find(1));
        Assert.Equal(file.Find(2), again.Find(2));
        Assert.Null(again.Find(3));
        Assert.Equal(file.Count, again.Count);
        Assert.Equal(file.DuplicateIds, again.DuplicateIds);
        Assert.Equal(file.Strings, again.Strings);
    }
}
