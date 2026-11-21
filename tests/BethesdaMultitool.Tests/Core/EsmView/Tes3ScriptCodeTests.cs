using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Ui;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Tes3.Tes3Bytes;
using static BethesdaMultitool.Tests.Core.Formats.Tes3.Tes3PluginBytes;

namespace BethesdaMultitool.Tests.Core.EsmView;

/// <summary>
///     Morrowind's scripts in Records > Fields (R2-1 fix pass M1): a SCPT has no Morrowind view, so its rows are its
///     decoded tree's, and the tree's "Script Source" leaf (SCTX) is now code, shown whole; an INFO's view shows its
///     result script as a code block and the tree's "Result" leaf (BNAM), the same script, is left out under it, so
///     the script shows once. Each plugin goes through the real loader (Tes3PluginBytes).
/// </summary>
public sealed class Tes3ScriptCodeTests
{
    private const string Source = "Begin fixture_script\r\nset x to 1\r\nEnd";
    private const string Result = "Journal \"A1_1_FindSpymaster\" 10";

    /// <summary>
    ///     The SCPT's "Script Source" row is code of the record-source kind (whole), its text as stored. Near miss: the
    ///     script header's "Name" leaf beside it, also a text, stays plain.
    /// </summary>
    [Fact]
    public async Task A_morrowind_scripts_source_is_a_code_block_shown_whole()
    {
        var (records, resolver) = await LoadAsync(Record("SCPT", ("SCHD", Schd("fixture_script")),
            ("SCTX", Z(Source))));

        var rows = Tes3RecordPropertyAdapter.Convert(Nth(records, "SCPT", 0), records, resolver);

        var source = Assert.Single(rows, row => row.Name == "Script Source");
        Assert.True(source.IsCode);
        Assert.Equal(CodeBlockKind.RecordSource, source.CodeKind);
        Assert.Equal(Source, source.Value);
        var header = Assert.Single(rows, row => row.Name == "Script Header");
        Assert.All(header.SubItems!, item => Assert.False(item.IsCode));
        Assert.Contains(header.SubItems!, item => item.Value == "fixture_script");
    }

    /// <summary>
    ///     The INFO's result script shows once: as the view's code block "Result (stored source)"; the tree's "Result"
    ///     leaf with the same text is left out. Near miss: the response's text stays plain in both the view and the
    ///     decoded fields, which the adapter intentionally retains below the view.
    /// </summary>
    [Fact]
    public async Task A_morrowind_responses_result_script_shows_once_as_code()
    {
        var (records, resolver) = await LoadAsync(
            Record("DIAL", ("NAME", Z("fixture topic")), ("DATA", new byte[1])),
            Record("INFO",
                ("INAM", Z("1001")),
                ("PNAM", Z("")),
                ("NNAM", Z("")),
                ("DATA", new byte[12]),
                ("NAME", Z("A response.")),
                ("BNAM", Z(Result))));

        var rows = Tes3RecordPropertyAdapter.Convert(Nth(records, "INFO", 0), records, resolver);

        var code = Assert.Single(rows, row => row.Value == Result);
        Assert.True(code.IsCode);
        Assert.Equal("Result (stored source)", code.Name);
        Assert.Collection(rows.Where(row => row.Value == "A response."),
            row =>
            {
                Assert.Equal("Response", row.Category);
                Assert.False(row.IsCode);
            },
            row =>
            {
                Assert.Equal("Fields", row.Category);
                Assert.False(row.IsCode);
            });
    }

    /// <summary>
    ///     Which decoded leaves are code: a SCPT's SCTX (whole) and a Morrowind INFO's BNAM (inline). Near misses: an
    ///     NPC's BNAM (its head), an INFO's BNAM outside Morrowind, a SCPT's SCHD.
    /// </summary>
    [Fact]
    public void Only_script_leaves_are_code()
    {
        Assert.Equal(CodeBlockKind.RecordSource, DecodedTreePropertyAdapter.CodeKindOf("SCPT", "SCTX", true));
        Assert.Equal(CodeBlockKind.RecordSource, DecodedTreePropertyAdapter.CodeKindOf("SCPT", "SCTX", false));
        Assert.Equal(CodeBlockKind.Inline, DecodedTreePropertyAdapter.CodeKindOf("INFO", "BNAM", true));
        Assert.Null(DecodedTreePropertyAdapter.CodeKindOf("NPC_", "BNAM", true));
        Assert.Null(DecodedTreePropertyAdapter.CodeKindOf("INFO", "BNAM", false));
        Assert.Null(DecodedTreePropertyAdapter.CodeKindOf("SCPT", "SCHD", true));
    }
}
