using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     The dialogue audio surface is bounded by its host where the host has a height of its own, where it cannot run
///     headless (App/** is compiled by no test). Look 90 of November 24 (Oblivion, MS14ReturnHome): beside the
///     conversation, the speech pane had the tab's height, yet the surface's ScrollViewer kept a fixed MaxHeight of
///     440, and the expanded source details were cut off at their third row (Voice type). The 440 DIP came with the
///     stacked strip under the conversation, whose Auto row is sized to its content and so bounds nothing.
/// </summary>
public sealed class DialogueAudioHeightSourceContractTests
{
    /// <summary>
    ///     The surface keeps one ScrollViewer whose bound the host sets: none beside the conversation, 440 DIP under
    ///     it. Near miss: the literal MaxHeight = 440 left on the ScrollViewer the layout returns.
    /// </summary>
    [Fact]
    public void TheSurfacesBoundIsTheHostsChoice()
    {
        var layout = SourceContract.ReadAppSource("DialogueAudioControl.Layout.cs");
        SourceContract.AssertContainsIgnoringWhitespace("internal const double StackedMaxHeight = 440;", layout);
        Assert.DoesNotContain("MaxHeight = 440,", layout, StringComparison.Ordinal);
        SourceContract.AssertContainsIgnoringWhitespace(
            "private readonly ScrollViewer _playbackScroller = new() { MaxHeight = StackedMaxHeight,", layout);

        var create = SourceContract.Extract(layout, "private ScrollViewer CreatePlaybackLayout()",
            "private void ShowSourceDetails(");
        SourceContract.AssertOrderIgnoringWhitespace(create, "body.Children.Add(_speechHost);",
            "body.Children.Add(_preview);", "body.Children.Add(_sourceDetails);",
            "_playbackScroller.Content = body;", "return _playbackScroller;");

        var bound = SourceContract.Extract(layout, "internal void SetHostBoundsHeight(bool hostBoundsHeight)",
            "private void ShowSourceDetails(");
        SourceContract.AssertContainsIgnoringWhitespace(
            "_playbackScroller.MaxHeight = hostBoundsHeight ? double.PositiveInfinity : StackedMaxHeight;", bound);
    }

    /// <summary>
    ///     The tab sets the bound whenever it moves the speech host: beside the conversation (row 0, a star row) the
    ///     pane bounds the surface; under it (row 1, an Auto row) the surface keeps its own.
    /// </summary>
    [Fact]
    public void TheTabSetsTheBoundWithTheSpeechHostsPlace()
    {
        var viewer = SourceContract.ReadAppSource("SingleFileTab.DialogueViewer.cs");
        var apply = SourceContract.Extract(viewer, "private void ApplyDialoguePaneLayout()",
            "private void UpdateDialogueSpeechHost()");
        SourceContract.AssertOrderIgnoringWhitespace(apply,
            "var beside = columns.SpeechBeside;",
            "Grid.SetRow(DialogueSpeechHost, columns.SpeechBeside ? 0 : 1);",
            "DialogueAudioPanel.SetHostBoundsHeight(beside);",
            "UpdateDialogueSpeechHost();");

        var xaml = SourceContract.ReadAppSource("SingleFileTab.xaml");
        var rows = SourceContract.Extract(xaml, "<Grid x:Name=\"DialogueTabRoot\"", "</Grid.RowDefinitions>");
        SourceContract.AssertOrderIgnoringWhitespace(rows, "<RowDefinition Height=\"*\" />",
            "<RowDefinition Height=\"Auto\" />");
    }
}
