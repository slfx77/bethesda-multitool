using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView;

/// <summary>
///     A script record's text rows (ScriptTextEntries, R2-1): its source, its decompiled text and its compiled bytes
///     are code at their source; the source and decompiled text whole, the hex capped as an inline block (N2), 16
///     bytes a line as the record panel always drew it.
/// </summary>
public sealed class ScriptTextEntriesTests
{
    /// <summary>
    ///     A SCPT's one-line source is code (the line-break rule alone would have drawn it as plain text) and its own
    ///     text, shown whole. Near miss: the same text read from another record keeps the inline cap's kind.
    /// </summary>
    [Fact]
    public void A_script_records_one_line_source_is_code_shown_whole()
    {
        var item = ScriptTextEntries.TextItem("scn VES34VaultQuestScript", isRecordSource: true);

        Assert.True(item.IsCode);
        Assert.Equal("", item.Name);
        Assert.Equal(CodeBlockKind.RecordSource, item.CodeKind);
        Assert.Equal(CodeBlockKind.Inline, ScriptTextEntries.TextItem("set x to 1", isRecordSource: false).CodeKind);
    }

    /// <summary>
    ///     A source of 300 lines from the record itself is not capped (the plan of its item never scrolls).
    /// </summary>
    [Fact]
    public void A_script_records_source_of_three_hundred_lines_is_not_capped()
    {
        var text = string.Join("\n", Enumerable.Range(1, 300).Select(line => $"set x to {line}"));
        var item = ScriptTextEntries.TextItem(text, isRecordSource: true);

        var plan = CodeBlockPlan.For(item.Value, item.CodeKind);

        Assert.Equal(300, plan.LineCount);
        Assert.False(plan.Scrolls);
    }

    /// <summary>
    ///     17 compiled bytes give two hex lines, 16 and 1, upper case: code of the inline kind (capped). Near miss: 16
    ///     bytes give one line, marked code all the same.
    /// </summary>
    [Fact]
    public void Compiled_bytes_are_hex_code_sixteen_a_line()
    {
        var bytes = Enumerable.Range(0, 17).Select(value => (byte)(value * 15)).ToArray();

        var item = ScriptTextEntries.CompiledItem(bytes);

        Assert.True(item.IsCode);
        Assert.Equal(CodeBlockKind.Inline, item.CodeKind);
        Assert.Equal("00 0F 1E 2D 3C 4B 5A 69 78 87 96 A5 B4 C3 D2 E1\nF0", item.Value);
        var oneLine = ScriptTextEntries.CompiledItem(bytes[..16]);
        Assert.DoesNotContain('\n', oneLine.Value);
        Assert.True(oneLine.IsCode);
    }
}
