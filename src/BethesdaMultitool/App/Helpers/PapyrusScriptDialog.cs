using BethesdaMultitool.Core.Formats.Papyrus;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool;

/// <summary>
///     The Papyrus view (VMAD-PAPYRUS design D10): one modal dialog for the Archive Browser's View Papyrus and the
///     records panel's script and fragment links, built from a <see cref="PapyrusScriptView" /> (Core decides what it
///     holds, <see cref="PapyrusScriptViewer" />). A view with source shows its stated line above a tab set:
///     "Fragment" (the named function alone, selected) when a fragment was asked for and found, then "Source" and
///     "VM listing", each a read-only text box in the app's code face (the Archive Browser's dialog, moved here). Any
///     other view is its stated line in a dialog of its own. Every caption is a PapyrusView_* resource read through the
///     catalog the caller passes; the dialog takes the caller's theme.
/// </summary>
internal static class PapyrusScriptDialog
{
    /// <summary>The automation id of the stated line, the one text of the dialog that is not a caption.</summary>
    private const string StatusAutomationId = "Papyrus.Status";

    /// <summary>Shows <paramref name="view" /> and waits until the dialog is closed.</summary>
    internal static async Task ShowAsync(XamlRoot root, ElementTheme theme, PapyrusScriptView view,
        IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(strings);
        var dialog = new ContentDialog
        {
            XamlRoot = root,
            RequestedTheme = theme,
            CloseButtonText = strings.GetString(Keys.Close),
            DefaultButton = ContentDialogButton.Close
        };
        // WinUI caps a ContentDialog at ContentDialogMaxWidth (548) and does not scroll it sideways, which would cut
        // the 760-pixel code views on the right (their scrollbar included): this dialog alone may be wider.
        dialog.Resources["ContentDialogMaxWidth"] = 960d;
        if (view.FullSource is { } fullSource)
        {
            dialog.Title = strings.Format(Keys.Title, view.VirtualPath ?? "");
            dialog.Content = Body(view, fullSource, strings);
        }
        else
        {
            dialog.Title = strings.GetString(Keys.ErrorTitle);
            dialog.Content = StatusText(view.Message);
        }

        await dialog.ShowAsync();
    }

    private static StackPanel Body(PapyrusScriptView view, string fullSource, IStringCatalog strings)
    {
        var tabs = new TabView
        {
            IsAddTabButtonVisible = false,
            MinWidth = 760,
            // A fixed height, not a minimum: inside the vertical StackPanel a minimum lets the code view grow to its
            // whole text, and its own scroll viewer then has nothing to scroll.
            Height = 520,
            TabWidthMode = TabViewWidthMode.SizeToContent
        };
        if (view.FunctionSource is { } function)
        {
            AddTab(tabs, strings.GetString(Keys.FunctionTab), function, strings.GetString(Keys.FunctionName));
        }

        AddTab(tabs, strings.GetString(Keys.SourceTab), fullSource, strings.GetString(Keys.SourceName));
        AddTab(tabs, strings.GetString(Keys.ListingTab), view.Listing ?? "", strings.GetString(Keys.ListingName));
        tabs.SelectedIndex = 0;

        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(StatusText(view.Message));
        panel.Children.Add(tabs);
        return panel;
    }

    private static void AddTab(TabView tabs, string header, string text, string automationName)
    {
        tabs.TabItems.Add(new TabViewItem
        {
            Header = header,
            IsClosable = false,
            Content = CodeView(text, automationName)
        });
    }

    /// <summary>The stated line: wrapping and selectable, named by its own text.</summary>
    private static TextBlock StatusText(string message)
    {
        var text = new TextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true
        };
        AutomationProperties.SetAutomationId(text, StatusAutomationId);
        return text;
    }

    /// <summary>A read-only, unwrapped text box in the app's code face (App.xaml AppCodeFontFamily).</summary>
    private static TextBox CodeView(string text, string automationName)
    {
        // AcceptsReturn before Text: a TextBox that is still single-line when its Text is set keeps only the first
        // line (the look of November 30, 2026 showed "Function Fragment_5()" alone in the Fragment tab and the
        // ScriptName line alone in the Source tab).
        var view = new TextBox
        {
            AcceptsReturn = true,
            IsReadOnly = true,
            TextWrapping = TextWrapping.NoWrap,
            FontFamily = CodeBlockView.CodeFontFamily,
            FontSize = 13,
            Text = text
        };
        AutomationProperties.SetName(view, automationName);
        ScrollViewer.SetHorizontalScrollBarVisibility(view, ScrollBarVisibility.Auto);
        ScrollViewer.SetVerticalScrollBarVisibility(view, ScrollBarVisibility.Auto);
        return view;
    }

    private static class Keys
    {
        internal const string Title = "PapyrusView_Title";
        internal const string ErrorTitle = "PapyrusView_ErrorTitle";
        internal const string Close = "PapyrusView_Close";
        internal const string FunctionTab = "PapyrusView_FunctionTab";
        internal const string SourceTab = "PapyrusView_SourceTab";
        internal const string ListingTab = "PapyrusView_ListingTab";
        internal const string FunctionName = "PapyrusView_FunctionName";
        internal const string SourceName = "PapyrusView_SourceName";
        internal const string ListingName = "PapyrusView_ListingName";
    }
}
