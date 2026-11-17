using Xunit;

namespace BethesdaMultitool.Tests.App.Accessibility;

/// <summary>
///     The accessible names of the two App row models this test project compiles directly (both hold no UI API). A
///     TreeView row of the record browser takes its UI Automation name from its node's ToString.
/// </summary>
public sealed class AppRowAccessibleNameTests
{
    // The detail separator U+00B7 between spaces, built from its code so no literal non-ASCII character is written.
    private static readonly string Dot = " " + (char)0x00B7 + " ";

    /// <summary>
    ///     The record row read through UI Automation on 2026-11-16 announced "BethesdaMultitool.EsmBrowserNode", the
    ///     default ToString. It must announce its texts as the row shows them, as columns; a record row counts nothing.
    ///     Near miss: the old name-and-detail join ("Frag Mine MineFragProjectile ...") without the comma.
    /// </summary>
    [Fact]
    public void RecordRow_IsNamedByItsDisplayNameAndDetail()
    {
        var node = new EsmBrowserNode
        {
            DisplayName = "Frag Mine",
            Detail = "MineFragProjectile" + Dot + "Used 2",
            NodeType = "Record",
            EditorId = "MineFragProjectile"
        };

        Assert.Equal("Frag Mine, MineFragProjectile" + Dot + "Used 2", node.ToString());
    }

    /// <summary>
    ///     A category row's count sits in its own column, out of its name: the name says the count in words. Near miss:
    ///     the column's bare digits ("Other Records, 29,188") when the words were made.
    /// </summary>
    [Fact]
    public void CategoryRow_IsNamedByItsDisplayNameAndCountWords()
    {
        var node = new EsmBrowserNode
        {
            DisplayName = "Other Records",
            NodeType = "Category",
            Count = 29188,
            CountText = "29,188",
            CountWords = "29,188 records"
        };

        Assert.Equal("Other Records, 29,188 records", node.ToString());
    }

    /// <summary>A row given the digits but no words (none is built so today) still says its count.</summary>
    [Fact]
    public void CountedRowWithoutWords_FallsBackToTheDigits()
    {
        var node = new EsmBrowserNode { DisplayName = "Topics", NodeType = "RecordType", Count = 1, CountText = "1" };

        Assert.Equal("Topics, 1", node.ToString());
    }

    /// <summary>A load order dialog row shows the plugin's file name only, never its folder.</summary>
    [Fact]
    public void LoadOrderRow_IsNamedByItsFileName()
    {
        using var entry = new LoadOrderEntry { FilePath = Path.Combine("Data", "FalloutNV.esm") };

        Assert.Equal("FalloutNV.esm", entry.ToString());
    }
}
