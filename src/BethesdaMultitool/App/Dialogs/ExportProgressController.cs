using System.Globalization;
using BethesdaMultitool.Core.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Localization;
using Windows.Foundation;

namespace BethesdaMultitool;

/// <summary>
///     A minimal modal progress dialog for the (potentially expensive, tiled) map export. Built in
///     code so it adds no XAML/accessibility-ratchet surface; Cancel uses the ContentDialog's own
///     close button. <see cref="Report" /> must be called on the UI thread — feed it via an
///     <see cref="IProgress{T}" /> created on the UI thread so background callers marshal automatically.
/// </summary>
internal sealed class ExportProgressController
{
    private readonly ProgressBar _bar;
    private readonly IStringCatalog _captions;
    private readonly ContentDialog _dialog;
    private readonly TextBlock _status;

    internal ExportProgressController(XamlRoot xamlRoot)
    {
        // Standalone profilers route through the same export code without a Bethesda main window.
        _captions = MainWindow.Instance?.DisplayLanguage.Catalog
            ?? ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
        _status = new TextBlock { Text = _captions.GetString("MapExportProgress_Preparing"), TextWrapping = TextWrapping.Wrap };
        _bar = new ProgressBar { Minimum = 0, Maximum = 1, Value = 0, Width = 340, IsIndeterminate = true };

        _dialog = new ContentDialog
        {
            Title = _captions.GetString("MapExportProgress_Title"),
            Content = new StackPanel { Spacing = 12, Children = { _status, _bar } },
            CloseButtonText = _captions.GetString("Button_Cancel.Content"),
            XamlRoot = xamlRoot
        };
        _dialog.CloseButtonClick += (_, _) => Cts.Cancel();
    }

    internal CancellationTokenSource Cts { get; } = new();

    internal IAsyncOperation<ContentDialogResult> ShowAsync() => _dialog.ShowAsync();

    internal void Complete() => _dialog.Hide();

    /// <summary>UI-thread progress update. <paramref name="total" /> ≤ 0 shows an indeterminate bar.</summary>
    internal void Report(string phaseKey, int current, int total)
    {
        var phase = _captions.GetString(phaseKey);
        _status.Text = total > 0 ? _captions.Format("MapExportProgress_WithCount", phase, current, total) : phase;
        if (total > 0)
        {
            _bar.IsIndeterminate = false;
            _bar.Maximum = total;
            _bar.Value = Math.Clamp(current, 0, total);
        }
        else
        {
            _bar.IsIndeterminate = true;
        }
    }
}
