using System.Text;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Shadowkey;

/// <summary>
///     Synthetic checks of the Shadowkey sound list reader (<c>&lt;zone&gt;_sounds.txt</c>, <c>slot name</c> rows; plain
///     text, no byte order). The retail lists are pinned by ShadowkeyCatalogRecordsRetailTests.
/// </summary>
public sealed class ShadowkeySoundListTests
{
    /// <summary>
    ///     Rows become slots in order; NULL.wav in any case is an empty slot, an .ogg is music, and a name with a folder
    ///     splits into its folder and file name. Catches: a case-sensitive NULL test (row 4 would count as named), a
    ///     music test on ".wav", a folder split on '/' only.
    /// </summary>
    [Fact]
    public void Parse_ReadsTheRowsAsSlots_AndMarksEmptyMusicAndFolderRows()
    {
        var list = ShadowkeySoundList.Parse(
            "0 a.wav\r\n1 NULL.wav\r\n2 Sounds\\Creature\\b.wav\r\n3 explore2.ogg\r\n4 null.WAV\r\n", "x_sounds.txt");

        Assert.Equal([0, 1, 2, 3, 4], list.Slots.Select(static slot => slot.Slot));
        Assert.Equal(3, list.NamedCount);
        Assert.False(list.Slots[0].IsEmpty);
        Assert.True(list.Slots[1].IsEmpty);
        Assert.True(list.Slots[4].IsEmpty);
        Assert.True(list.Slots[3].IsMusic);
        Assert.False(list.Slots[0].IsMusic);
        Assert.Equal("Sounds\\Creature", list.Slots[2].Folder);
        Assert.Equal("b.wav", list.Slots[2].FileName);
        Assert.Null(list.Slots[0].Folder);
        Assert.Equal("a.wav", list.Slots[0].FileName);

        // A forward slash is a folder separator too.
        var slashed = ShadowkeySoundList.Parse("0 Sounds/b.wav\n", "x_sounds.txt");
        Assert.Equal("Sounds\\b.wav", slashed.Slots[0].RelativePath);
        Assert.Equal("Sounds", slashed.Slots[0].Folder);
    }

    /// <summary>
    ///     Blank lines are skipped and fields split on runs of white space (tab and spaces), from bytes as from text.
    ///     Catches: a single-space split, a blank line read as a row.
    /// </summary>
    [Fact]
    public void Parse_SkipsBlankLines_AndSplitsOnRunsOfWhiteSpace()
    {
        var list = ShadowkeySoundList.Parse(Encoding.ASCII.GetBytes("0\ta.wav\n\n  \n1    b.wav\n"), "x_sounds.txt");

        Assert.Equal(2, list.Slots.Count);
        Assert.Equal("a.wav", list.Slots[0].Name);
        Assert.Equal("b.wav", list.Slots[1].Name);
        Assert.Null(list.Find(2));
        Assert.Null(list.Find(-1));
        Assert.Equal("b.wav", list.Find(1)?.Name);
    }

    /// <summary>A row without exactly two fields is refused, naming the file and its line. Catches: a name cut at a space.</summary>
    [Theory]
    [InlineData("0 a.wav\n1\n", "line 2")]
    [InlineData("0 a b.wav\n", "line 1")]
    public void Parse_RefusesARowWithoutTwoFields(string text, string line)
    {
        var error = Assert.Throws<InvalidDataException>(() => ShadowkeySoundList.Parse(text, "x_sounds.txt"));

        Assert.Contains("'x_sounds.txt' " + line, error.Message, StringComparison.Ordinal);
        Assert.Contains("needs 2", error.Message, StringComparison.Ordinal);
    }

    /// <summary>A slot that is not the row's ordinal, or not a number, is refused. Catches: a renumbering reader.</summary>
    [Theory]
    [InlineData("0 a.wav\n2 b.wav\n", "slot 2 breaks the run")]
    [InlineData("0 a.wav\n0 b.wav\n", "slot 0 breaks the run")]
    [InlineData("x a.wav\n", "reads 'x'")]
    [InlineData("-1 a.wav\n", "reads '-1'")]
    public void Parse_RefusesASlotThatIsNotTheRowsOrdinal(string text, string expected)
    {
        var error = Assert.Throws<InvalidDataException>(() => ShadowkeySoundList.Parse(text, "x_sounds.txt"));

        Assert.Contains(expected, error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A list of exactly the bound reads; one row more is refused rather than cut. Control: the bound itself passes,
    ///     so the refusal is the extra row and not the size.
    /// </summary>
    [Fact]
    public void Parse_RefusesMoreRowsThanTheBound()
    {
        var full = new StringBuilder();
        for (var i = 0; i < ShadowkeySoundList.MaximumSlots; i++)
        {
            full.Append(i).Append(" NULL.wav\n");
        }

        Assert.Equal(4096, ShadowkeySoundList.Parse(full.ToString(), "x_sounds.txt").Slots.Count);

        full.Append(ShadowkeySoundList.MaximumSlots).Append(" NULL.wav\n");
        var error = Assert.Throws<InvalidDataException>(() => ShadowkeySoundList.Parse(full.ToString(), "x_sounds.txt"));
        Assert.Contains("refused rather than cut", error.Message, StringComparison.Ordinal);
    }
}
