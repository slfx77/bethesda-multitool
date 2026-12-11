using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace BethesdaMultitool;

/// <summary>
///     Helper for showing error dialogs with a "Copy to Clipboard" button.
/// </summary>
internal static class ErrorDialogHelper
{
    /// <summary>
    ///     Shows an error dialog with a "Copy to Clipboard" button.
    /// </summary>
    /// <param name="title">Dialog title</param>
    /// <param name="message">Error message to display</param>
    /// <param name="xamlRoot">XamlRoot for the dialog</param>
    public static async Task ShowErrorAsync(string title, string message, XamlRoot xamlRoot)
    {
        var scrollViewer = new ScrollViewer
        {
            Content = new TextBlock
            {
                Text = message,
                TextWrapping = TextWrapping.Wrap,
                IsTextSelectionEnabled = true
            },
            MaxHeight = 400,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };

        var dialog = new ContentDialog
        {
            Title = title,
            Content = scrollViewer,
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = xamlRoot
        };
        RuntimeLocalization.Set(dialog, ContentDialog.CloseButtonTextProperty, "Button_OK.Content");
        RuntimeLocalization.Set(dialog, ContentDialog.PrimaryButtonTextProperty, "Button_CopyToClipboard.Content");

        var result = await dialog.ShowAsync();

        if (result == ContentDialogResult.Primary) ClipboardHelper.CopyText(message);
    }

    /// <summary>
    ///     Shows a simple dialog without copy functionality.
    /// </summary>
    public static async Task ShowInfoAsync(string title, string message, XamlRoot xamlRoot)
    {
        var dialog = new ContentDialog
        {
            Title = title,
            Content = message,
            XamlRoot = xamlRoot
        };
        RuntimeLocalization.Set(dialog, ContentDialog.CloseButtonTextProperty, "Button_OK.Content");
        await dialog.ShowAsync();
    }
}
