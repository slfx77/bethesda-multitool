using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     The Papyrus dialog's code view sets AcceptsReturn before Text. A WinUI TextBox that is still single-line when
///     its Text is set keeps only the first line, so the Fragment and Source tabs showed one line each (look 104 of
///     November 30, 2026). A source pin, because the behavior is WinUI's and cannot run headless; the near miss runs
///     the same rule on the defect's order and must fail.
/// </summary>
public sealed class PapyrusCodeViewSourceContractTests
{
    [Fact]
    public void TheCodeViewTurnsOnAcceptsReturnBeforeItSetsText()
    {
        var source = SourceContract.ReadAppSource("PapyrusScriptDialog.cs");
        var codeView = CodeViewBody(source);

        Assert.True(AcceptsReturnPrecedesText(codeView), codeView);

        // Near miss: the defect's order (Text first) fails the same rule.
        const string defect = "var view = new TextBox { Text = text, IsReadOnly = true, AcceptsReturn = true };";
        Assert.False(AcceptsReturnPrecedesText(defect));
    }

    private static string CodeViewBody(string source)
    {
        var start = source.IndexOf("private static TextBox CodeView(", StringComparison.Ordinal);
        Assert.True(start >= 0, "CodeView not found in PapyrusScriptDialog.cs");
        var end = source.IndexOf("return view;", start, StringComparison.Ordinal);
        Assert.True(end > start, "CodeView's return not found");
        return source[start..end];
    }

    private static bool AcceptsReturnPrecedesText(string body)
    {
        var accepts = body.IndexOf("AcceptsReturn = true", StringComparison.Ordinal);
        var text = body.IndexOf("Text = text", StringComparison.Ordinal);
        return accepts >= 0 && text >= 0 && accepts < text;
    }
}
