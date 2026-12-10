using System.Globalization;
using System.Runtime.InteropServices;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Concurrency;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Papyrus;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool;

/// <summary>
///     The preview pane's Papyrus surface (<see cref="AssetPreviewSurface.Papyrus" />): a compiled script's stated line
///     ("Scripts\X.pex from Skyrim - Misc.bsa", or why it was not read), its decompiled source in a read-only box in the
///     app's code face, and Open Papyrus view, which shows the same view in the Papyrus window with its Source and VM
///     listing tabs (<see cref="PapyrusScriptDialog" />, the window the Data tab's script links open).
///     <para>
///         A collaborator of <see cref="AssetBrowserTab" />, which creates it with its four named controls once the
///         markup is loaded and shows it for every selection: any other surface retires it. The script is read off the
///         window's thread (<see cref="AssetPapyrusPreviewSource" />) through the tab's latest-only preview runner, under
///         the source's lease, with this surface's own job, as the Fallout text surfaces are; a result for a node no
///         longer previewed is dropped. The stated line names files inside the opened source only
///         (<see cref="SourcePathDisplay" />, look 111's D6), and the log keeps a failure's line whole. Its one status
///         setter is <see cref="SetPapyrusStatus" />. Use on the UI thread.
///     </para>
/// </summary>
internal sealed class AssetPapyrusPreview : IDisposable
{
    /// <summary>The line shown while the script is read: "Reading {0}…".</summary>
    private const string ReadingKey = "AssetPreview_ReadingPapyrus";

    private readonly LatestOnlyJob _load = new();
    private readonly Func<LatestOnlyJob, Func<CancellationToken, PapyrusScriptView>, Action<PapyrusScriptView>, Task> _run;
    private readonly Func<AssetNode, AssetBrowseSession, bool> _isPreviewed;
    private PapyrusScriptView? _view;

    /// <summary>Shows nothing until <see cref="Show" />.</summary>
    /// <param name="run">
    ///     The tab's preview runner: runs the read with the job off the window's thread under the source's lease, and
    ///     applies its result only while that source is still the tab's.
    /// </param>
    /// <param name="isPreviewed">Whether a node of a source is still the one the pane previews.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal AssetPapyrusPreview(
        Func<LatestOnlyJob, Func<CancellationToken, PapyrusScriptView>, Action<PapyrusScriptView>, Task> run,
        Func<AssetNode, AssetBrowseSession, bool> isPreviewed)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(isPreviewed);
        _run = run;
        _isPreviewed = isPreviewed;
    }

    // The pane's named controls, each under its name in AssetBrowserTab.xaml and required at creation.
    internal required Grid PapyrusPanel { get; init; }
    internal required TextBlock PapyrusStatusText { get; init; }
    internal required TextBox PapyrusSourceText { get; init; }
    internal required Button OpenPapyrusButton { get; init; }

    /// <summary>
    ///     Retires the surface, then shows it for a <see cref="AssetPreviewSurface.Papyrus" /> node: the reading line at
    ///     once, the script when its read returns.
    /// </summary>
    /// <param name="session">The tab's open source, or null when none is open.</param>
    /// <param name="node">The previewed node.</param>
    /// <param name="surface">Its routed surface.</param>
    /// <returns>False only for a Papyrus node with no open source, which then has no preview.</returns>
    internal bool Show(AssetBrowseSession? session, AssetNode node, AssetPreviewSurface surface)
    {
        ArgumentNullException.ThrowIfNull(node);
        Hide();
        if (surface != AssetPreviewSurface.Papyrus)
        {
            return true;
        }

        if (session is null)
        {
            return false;
        }

        var strings = Catalog();
        var name = node.Name;
        PapyrusPanel.Visibility = Visibility.Visible;
        SetPapyrusStatus(catalog => catalog.Format(ReadingKey, name));
        _ = _run(_load, token => AssetPapyrusPreviewSource.Load(session, node, strings, token), view =>
        {
            if (_isPreviewed(node, session))
            {
                Present(view, session);
            }
        });
        return true;
    }

    /// <summary>Cancels a pending read and collapses the surface, its line, source and button emptied.</summary>
    internal void Hide()
    {
        _load.Cancel();
        _view = null;
        PapyrusSourceText.Text = string.Empty;
        OpenPapyrusButton.IsEnabled = false;
        SetPapyrusStatus(static _ => string.Empty);
        PapyrusPanel.Visibility = Visibility.Collapsed;
    }

    /// <summary>
    ///     Open Papyrus view: shows the loaded view in the Papyrus window and waits until it is closed. Another dialog
    ///     already open on the window (WinUI shows one at a time) leaves it unshown, logged, and the next click tries
    ///     again.
    /// </summary>
    /// <returns>Completion after the window closed.</returns>
    internal async Task OpenAsync()
    {
        if (_view is not { FullSource: not null } view || OpenPapyrusButton.XamlRoot is not { } root)
        {
            return;
        }

        OpenPapyrusButton.IsEnabled = false;
        try
        {
            await PapyrusScriptDialog.ShowAsync(root, OpenPapyrusButton.ActualTheme, view, Catalog());
        }
        catch (Exception error) when (error is COMException or InvalidOperationException)
        {
            Logger.Instance.Warn("[AssetBrowser] Papyrus view not shown: {0}", error.Message);
        }
        finally
        {
            OpenPapyrusButton.IsEnabled = ReferenceEquals(_view, view);
        }
    }

    /// <inheritdoc />
    public void Dispose() => _load.Dispose();

    /// <summary>
    ///     Shows a read script: its stated line named inside the opened source, its source, and the button when it parsed.
    /// </summary>
    /// <param name="view">The view the read returned.</param>
    /// <param name="session">The source it was read from.</param>
    private void Present(PapyrusScriptView view, AssetBrowseSession session)
    {
        var stated = SourcePathDisplay.Shorten(view.Message, session.SourcePath);
        if (view.FullSource is null)
        {
            // The pane shows the reason named inside the source; the log keeps it whole.
            Logger.Instance.Info("[AssetBrowser] Papyrus preview of {0}: {1}", view.VirtualPath ?? string.Empty,
                view.Message);
        }

        _view = view with { Message = stated };
        SetPapyrusStatus(_ => stated);
        PapyrusSourceText.Text = view.FullSource ?? string.Empty;
        OpenPapyrusButton.IsEnabled = view.FullSource is not null;
    }

    /// <summary>The surface's one status setter: its stated line, written again when the display language changes.</summary>
    /// <param name="render">The line from the display catalog.</param>
    private void SetPapyrusStatus(Func<IStringCatalog, string> render) =>
        RuntimeLocalization.Bind(PapyrusStatusText, TextBlock.TextProperty, render);

    /// <summary>The catalog of the view and the window: the display language's, else the UI culture's.</summary>
    private static IStringCatalog Catalog() =>
        MainWindow.Instance?.DisplayLanguage.Catalog ?? ApplicationStrings.Create(CultureInfo.CurrentUICulture);
}
