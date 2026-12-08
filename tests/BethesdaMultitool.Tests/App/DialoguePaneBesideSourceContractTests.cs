using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     The Dialogue audio panel stays beside the conversation in the app's first window (owner, 2026-12-08, option
///     "beside" of the Dialogue audio card: the topic list and the panel narrow first), where it cannot run headless
///     (App/** is compiled by no test). The widths themselves are tested for real in DialoguePaneLayoutTests.
/// </summary>
public sealed class DialoguePaneBesideSourceContractTests
{
    /// <summary>
    ///     Each side's frame of a resizable window at 100 percent scale: a 4 px sizing frame and 4 px padded border,
    ///     which AppWindow.Resize counts and the client area does not.
    /// </summary>
    private const double WindowFrame = 8;

    /// <summary>
    ///     The first window's tab is beside: MainWindow sizes the window 1,450 by 900; the shell's navigation view is
    ///     Auto and open, so at that width (over its 1,008 threshold) it shows its 224 pane; Explore's shell has 12 px
    ///     side margins; an Explore document has no padding and no tool options column (its width and its 220 minimum
    ///     both 0); the Dialogue tab root pads only its top. That leaves 1,450 - 16 - 224 - 24 = 1,186 at 100 percent
    ///     scale: under the old 1,236, at least the new 1,116, with the picker 315, the speech panel 335 and the
    ///     conversation its 520, and the main column's least width 843, so the speech splitter cannot widen the panel
    ///     there. Near misses: any of these widths changed without the layout checked again; the tool options column's
    ///     220 minimum left in place, which would make the tab about 966 and put the panel under the conversation.
    /// </summary>
    [Fact]
    public void The_first_window_keeps_the_panel_beside()
    {
        SourceContract.AssertContainsIgnoringWhitespace("appWindow.Resize(new SizeInt32(1450, 900));",
            SourceContract.ReadAppSource("MainWindow.xaml.cs"));
        var shell = SourceContract.ReadSource("shared", "Multitool.Shared", "src", "Slfx77.Multitool.WinUI", "Shell",
            "ApplicationShell.xaml");
        SourceContract.AssertContainsIgnoringWhitespace("PaneDisplayMode=\"Auto\" IsPaneOpen=\"True\"", shell);
        SourceContract.AssertContainsIgnoringWhitespace("OpenPaneLength=\"224\"", shell);
        SourceContract.AssertContainsIgnoringWhitespace(
            "<shared:ExploreShell x:Name=\"WorkspaceShell\" Margin=\"12,8,12,8\">",
            SourceContract.ReadAppSource("ExploreTab.xaml"));
        var explore = SourceContract.ReadAppSource("SingleFileTab.Explore.cs");
        SourceContract.AssertContainsIgnoringWhitespace("DocumentLayout.Padding = new Thickness(recovery ? 16 : 0);",
            explore);
        SourceContract.AssertContainsIgnoringWhitespace("ToolOptionsColumn.MinWidth = recovery ? 220 : 0;", explore);
        SourceContract.AssertContainsIgnoringWhitespace(
            "ToolOptionsColumn.Width = new GridLength(recovery ? 280 : 0);", explore);
        SourceContract.AssertContainsIgnoringWhitespace(
            "ToolOptionsSplitterColumn.Width = new GridLength(recovery ? 8 : 0);", explore);
        SourceContract.AssertContainsIgnoringWhitespace("<Grid x:Name=\"DialogueTabRoot\" Padding=\"0,16,0,0\"",
            SourceContract.ReadAppSource("SingleFileTab.xaml"));

        var tab = 1450 - 2 * WindowFrame - 224 - 2 * 12;
        Assert.Equal(1186, tab);
        Assert.True(tab < DialoguePaneLayout.FullColumnsMinimum);
        Assert.Equal(DialogueSpeechMode.Beside, DialoguePaneLayout.Mode(tab, hasSpeech: true));
        var columns = DialoguePaneLayout.For(DialogueSpeechMode.Beside, tab);
        Assert.Equal(315, columns.Picker, 9);
        Assert.Equal(335, columns.Speech, 9);
        Assert.Equal(DialoguePaneLayout.ConversationMinimum,
            tab - columns.Picker - columns.Speech - 2 * DialoguePaneLayout.SplitterWidth, 9);
        Assert.Equal(843, columns.MainMinimum, 9);
        Assert.Equal(tab, columns.MainMinimum + DialoguePaneLayout.SplitterWidth + columns.Speech, 9);
    }

    /// <summary>
    ///     ApplyDialoguePaneLayout applies the columns when the mode changes, starting the beside widths from the
    ///     layout's (DialogueBesideWidths.Start), and within the beside mode refits only the picker's and the speech
    ///     column's widths from the widths they have now (FitDialogueBesideColumns), setting a column only when its
    ///     width changes by more than the tolerance (DialoguePaneLayout.SameWidth: WinUI reads a width back as a 32-bit
    ///     float). While beside, the main column's least width follows the picker's width, fitted or dragged
    ///     (HoldDialogueConversationMinimum, on every change of the picker's width and after each refit). Near misses:
    ///     the old early return within a mode, which kept 340 and 360 on a tab narrowed from 1,236 to 1,186 and cut
    ///     the conversation to 470; exact equality with the width read back, which took a fitted 314.8 for a drag and
    ///     kept it for good; the picker's least width as the main column's minimum, which let the speech splitter cut
    ///     the conversation by 35 in the first window.
    /// </summary>
    [Fact]
    public void Beside_columns_are_refit_within_the_mode()
    {
        var viewer = SourceContract.ReadAppSource("SingleFileTab.DialogueViewer.cs");
        var apply = SourceContract.Extract(viewer, "private void ApplyDialoguePaneLayout()",
            "private void FitDialogueBesideColumns(double width)");
        SourceContract.AssertOrderIgnoringWhitespace(apply,
            "if (!_dialogueSpeechWatched)",
            "DialoguePickerColumn.RegisterPropertyChangedCallback(ColumnDefinition.WidthProperty,",
            "(_, _) => HoldDialogueConversationMinimum());",
            "var width = DialogueTabHost.ActualWidth;",
            "var mode = DialoguePaneLayout.Mode(width, hasSpeech);",
            "if (_dialogueAppliedColumns?.Mode == mode)",
            "if (mode == DialogueSpeechMode.Beside)",
            "FitDialogueBesideColumns(width);",
            "return;",
            "var columns = DialoguePaneLayout.For(mode, width);",
            "_dialogueAppliedColumns = columns;",
            "if (columns.SpeechBeside)",
            "_dialogueBesideWidths = DialogueBesideWidths.Start(width);",
            "DialoguePickerColumn.Width = new GridLength(columns.Picker);",
            "DialogueMainColumn.MinWidth = columns.MainMinimum;",
            "DialogueSpeechColumn.MinWidth = beside ? DialoguePaneLayout.SpeechMinimum : 0;",
            "DialogueSpeechColumn.Width = new GridLength(columns.Speech);");

        var fit = SourceContract.Extract(viewer, "private void FitDialogueBesideColumns(double width)",
            "private void HoldDialogueConversationMinimum()");
        SourceContract.AssertOrderIgnoringWhitespace(fit,
            "var widths = _dialogueBesideWidths.At(width, DialoguePickerColumn.Width.Value," +
            " DialogueSpeechColumn.Width.Value);",
            "_dialogueBesideWidths = widths;",
            "if (!DialoguePaneLayout.SameWidth(DialoguePickerColumn.Width.Value, widths.Picker))",
            "DialoguePickerColumn.Width = new GridLength(widths.Picker);",
            "if (!DialoguePaneLayout.SameWidth(DialogueSpeechColumn.Width.Value, widths.Speech))",
            "DialogueSpeechColumn.Width = new GridLength(widths.Speech);",
            "HoldDialogueConversationMinimum();");
        Assert.DoesNotContain("!= widths.", fit, StringComparison.Ordinal);
        Assert.DoesNotContain("Grid.SetRow", fit, StringComparison.Ordinal);
        Assert.DoesNotContain("SetHostBoundsHeight", fit, StringComparison.Ordinal);

        var hold = SourceContract.Extract(viewer, "private void HoldDialogueConversationMinimum()",
            "private void UpdateDialogueSpeechHost()");
        SourceContract.AssertOrderIgnoringWhitespace(hold,
            "if (_dialogueAppliedColumns?.SpeechBeside != true)",
            "return;",
            "var minimum = DialoguePaneLayout.MainMinimum(DialoguePickerColumn.Width.Value);",
            "if (!DialoguePaneLayout.SameWidth(DialogueMainColumn.MinWidth, minimum))",
            "DialogueMainColumn.MinWidth = minimum;");
        Assert.DoesNotContain("PickerMinimum", hold, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The layout fits to the tab's width, read from a host around the tab's root: the root cannot be laid out
    ///     narrower than its columns' least widths, so its own width stays at their sum when the tab narrows past it
    ///     and its SizeChanged stops. Near miss, seen in update 141's look (2026-12-08): the root's own SizeChanged and
    ///     ActualWidth, which kept a maximized window's 340 and 360 after the window was restored, so the root stayed
    ///     1,236 wide in a 1,186 tab and the panel's right 50 px fell outside the window.
    /// </summary>
    [Fact]
    public void The_layout_reads_the_hosts_width()
    {
        var xaml = SourceContract.ReadAppSource("SingleFileTab.xaml");
        SourceContract.AssertOrderIgnoringWhitespace(xaml,
            "<controls:TabViewItem x:Name=\"DialogueViewerTab\"",
            "<Grid x:Name=\"DialogueTabHost\" SizeChanged=\"DialogueTabHost_SizeChanged\">",
            "<Grid x:Name=\"DialogueTabRoot\" Padding=\"0,16,0,0\">");
        var host = SourceContract.Extract(xaml, "<Grid x:Name=\"DialogueTabHost\"", "<Grid x:Name=\"DialogueTabRoot\"");
        Assert.DoesNotContain("MinWidth", host, StringComparison.Ordinal);
        Assert.DoesNotContain("Padding", host, StringComparison.Ordinal);
        Assert.DoesNotContain("ColumnDefinition", host, StringComparison.Ordinal);
        Assert.DoesNotContain("DialogueTabRoot_SizeChanged", xaml, StringComparison.Ordinal);

        var viewer = SourceContract.ReadAppSource("SingleFileTab.DialogueViewer.cs");
        SourceContract.AssertContainsIgnoringWhitespace(
            "private void DialogueTabHost_SizeChanged(object sender, SizeChangedEventArgs e) =>" +
            " ApplyDialoguePaneLayout();", viewer);
        Assert.DoesNotContain("DialogueTabRoot.ActualWidth", viewer, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The XAML's picker and conversation columns carry the layout's widths: the picker 340 with its least 280 (the
    ///     width a drag and the beside layout both stop at), the conversation its least 520. Near miss: a XAML
    ///     MinWidth above PickerMinimum, which would hold the picker wider than the layout fitted it and cut the
    ///     conversation again.
    /// </summary>
    [Fact]
    public void The_xaml_columns_carry_the_layouts_widths()
    {
        var xaml = SourceContract.ReadAppSource("SingleFileTab.xaml");
        var columns = SourceContract.Extract(xaml, "<Grid x:Name=\"DialogueViewerContent\"",
            "</Grid.ColumnDefinitions>");
        SourceContract.AssertOrderIgnoringWhitespace(columns,
            FormattableString.Invariant(
                $"<ColumnDefinition x:Name=\"DialoguePickerColumn\" Width=\"{DialoguePaneLayout.PickerWidth}\"") +
            FormattableString.Invariant($" MinWidth=\"{DialoguePaneLayout.PickerMinimum}\" />"),
            FormattableString.Invariant($"<ColumnDefinition Width=\"{DialoguePaneLayout.SplitterWidth}\" />"),
            FormattableString.Invariant(
                $"<ColumnDefinition Width=\"*\" MinWidth=\"{DialoguePaneLayout.ConversationMinimum}\" />"));
    }
}
