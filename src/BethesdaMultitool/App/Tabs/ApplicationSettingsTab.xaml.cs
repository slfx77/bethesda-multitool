using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.WinUI.Settings;

namespace BethesdaMultitool;

/// <summary>
///     Mounts the common settings page at BMT's existing persistent navigation destination, in the Explore layout of
///     the design: Restore defaults, then the Personalization group (Theme, BMT's Viewer background row
///     <see cref="ViewerBackdropSettingsRow" />, Display language), then the Storage group over the application's one
///     pixel store (<see cref="ApplicationThumbnailStorage.Thumbnails" />, which also clears and turns off the actor tile
///     manifests and the poster descriptions).
/// </summary>
public sealed partial class ApplicationSettingsTab : UserControl, IAsyncDisposable
{
    private SettingsView? _settings;
    private ViewerBackdropSettingsRow? _backdrop;
    /// <summary>Creates only the existing settings host.</summary>
    public ApplicationSettingsTab() => InitializeComponent();
    /// <summary>Connects common preferences and the thumbnail cache to the retained window and its display controller.</summary>
    /// <param name="root">The window's existing theme root.</param>
    internal void InitializePreferences(FrameworkElement? root)
    {
        ArgumentNullException.ThrowIfNull(root);
        if (_settings is not null) return;
        _backdrop = ViewerBackdropSettingsRow.Create(MainWindow.Instance!.Localization);
        _settings = new SettingsView(MainWindow.Instance!.Localization, "BethesdaMultitool", root)
            .UseExploreLayout()
            .AddRestoreDefaults(_backdrop.RestoreAsync)
            .AddAppearance()
            .AddRow(_backdrop.Row)
            .AddLanguage()
            .AddThumbnailCache(ApplicationThumbnailStorage.Thumbnails);
        SharedPreferencesHost.Content = _settings;
        _ = ObserveAsync(_settings.InitializeAsync(), "initialization");
    }
    /// <summary>Measures the thumbnail cache again; the window calls it each time Settings becomes the visible pane.</summary>
    internal void RefreshShown()
    {
        if (_settings is not null) _ = ObserveAsync(_settings.RefreshAsync(), "refresh");
    }
    /// <summary>Drains common preference writes and cache actions before the window releases its controller.</summary>
    /// <returns>Completion of the shared settings lifetime.</returns>
    public async ValueTask DisposeAsync()
    { if (_settings is not null) await _settings.DisposeAsync(); }
    /// <summary>Logs a settings page failure instead of leaving it unobserved; the page keeps its own error text.</summary>
    /// <param name="work">The page's initialization or refresh.</param>
    /// <param name="what">The step named in the log.</param>
    private static async Task ObserveAsync(Task work, string what)
    {
        try
        {
            await work;
        }
        catch (Exception error)
        {
            Logger.Instance.Warn("[Settings] The settings page {0} failed: {1}", what, error.Message);
        }
    }
}
