using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Settings;
using Slfx77.Multitool.WinUI.Browsing;
using Slfx77.Multitool.WinUI.Layout;
using Slfx77.Multitool.WinUI.Localization;

namespace BethesdaMultitool;

/// <summary>
///     The bar above the Assets gallery, its check row and its count line: Shared's <see cref="AssetResultsView" /> with
///     Bethesda's captions, automation names and commands. Details and Thumbnails show the same bar, in the same order.
/// </summary>
/// <remarks>
///     A collaborator of <see cref="AssetBrowserTab" />, which decides what each command does; this type only shows the
///     controls and reports what the person did with them. Use on the UI thread.
/// </remarks>
internal sealed class AssetResultsToolbar : IAsyncDisposable
{
    private readonly BrowserViewSelector _views = new(thumbnailsFirst: true);
    private LocalizationController? _localization;
    private bool _showingVisibleCheck;

    /// <summary>Puts the bar and the results into the layout's gallery pane, before the layout is initialized.</summary>
    /// <param name="layout">The page's columns; their tree is shown and hidden by the bar's first button.</param>
    /// <param name="results">The gallery's host.</param>
    /// <param name="filters">What the Filters button opens.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal AssetResultsToolbar(AssetBrowserLayout layout, FrameworkElement results, UIElement filters)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(results);
        ArgumentNullException.ThrowIfNull(filters);
        // The slot's grid held both only so that the markup could name them; an element has one parent.
        (layout.GalleryContent as Panel)?.Children.Clear();
        layout.GalleryContent = null;
        View = new AssetResultsView(_views, results);
        View.Filter.Flyout = new Flyout { Content = filters };
        View.Shortcuts.Visibility = Visibility.Collapsed;
        View.Recursive.IsChecked = true;
        View.Recursive.IsEnabled = false;
        View.SelectVisible.IsEnabled = false;
        View.SelectFolder.IsEnabled = false;
        View.Sort.Visibility = Visibility.Visible;
        AutomationProperties.SetAutomationId(View, "Assets.Images.Filter");
        AutomationProperties.SetAutomationId(View.ToggleTree, "Assets.Tree.Toggle");
        AutomationProperties.SetAutomationId(View.Filter, "Browser.Filters");
        AutomationProperties.SetAutomationId(View.Search, "Browser.Search");
        AutomationProperties.SetAutomationId(View.Sort, "Assets.Gallery.Sort");
        AutomationProperties.SetAutomationId(View.Recursive, "Assets.Images.Recursive");
        AutomationProperties.SetAutomationId(View.SelectVisible, "Assets.SelectVisible");
        AutomationProperties.SetAutomationId(View.SelectFolder, "Browser.SelectFolderContents");
        AutomationProperties.SetAutomationId(View.Status, "Assets.Images.Status");
        AutomationProperties.SetAutomationId(View.CheckedStatus, "Assets.CheckedCount");
        AutomationProperties.SetLiveSetting(View.Status, AutomationLiveSetting.Polite);
        layout.GalleryContent = View;
        layout.UseTreeToolbarButton(View.ToggleTree);
        View.SelectVisible.Checked += SelectVisible_Toggled;
        View.SelectVisible.Unchecked += SelectVisible_Toggled;
        _views.SettingsFailed += Views_SettingsFailed;
    }

    /// <summary>The bar, the check row, the results and the count line.</summary>
    internal AssetResultsView View { get; }

    /// <summary>The search text.</summary>
    internal string Query
    {
        get => View.Search.Text;
        set => View.Search.Text = value;
    }

    /// <summary>Raised when the person toggles Select visible; the check is not yet applied to any file.</summary>
    internal event EventHandler? SelectVisibleRequested;

    /// <summary>Raised when the chosen view could not be read or written; the view on screen is kept.</summary>
    internal event EventHandler<Exception>? SettingsFailed;

    /// <summary>Captions the controls, live with the window's language.</summary>
    /// <param name="localization">The window's localization owner.</param>
    /// <exception cref="ArgumentNullException">The localization owner is null.</exception>
    internal void Initialize(LocalizationController localization)
    {
        ArgumentNullException.ThrowIfNull(localization);
        _localization = localization;
        BindShared(View.ToggleTree, AutomationProperties.NameProperty, "Layout.Assets.Tree");
        BindShared(View.ToggleTree, ToolTipService.ToolTipProperty, "Layout.Assets.Tree");
        BindShared(View.Search, TextBox.PlaceholderTextProperty, "Browser.Search");
        BindShared(View.Search, AutomationProperties.NameProperty, "Browser.Search");
        BindShared(View.Sort, AutomationProperties.NameProperty, "Browser.Sort");
        BindShared(View.Sort, ToolTipService.ToolTipProperty, "Browser.Sort");
        BindShared(View.SelectFolder, ContentControl.ContentProperty, "Browser.SelectFolderContents");
        BindShared(View.SelectFolder, ToolTipService.ToolTipProperty, "Browser.SelectFolderContentsHelp");
        BindShared(View.SelectFolder, AutomationProperties.HelpTextProperty, "Browser.SelectFolderContentsHelp");
        BindShared(View.Recursive, ToolTipService.ToolTipProperty, "Browser.IncludeSubfoldersHelp");
        localization.Bind(View.Recursive, ContentControl.ContentProperty, "AssetGallery_Recursive.Content");
        localization.Bind(View.SelectVisible, ContentControl.ContentProperty, "AssetExport_SelectAll.Content");
        localization.Language.Changed += Language_Changed;
        Language_Changed(this, EventArgs.Empty);
    }

    /// <summary>Connects the Details and Thumbnails buttons and restores the kept view.</summary>
    /// <param name="gallery">The gallery they switch.</param>
    /// <param name="settings">Where the choice is kept, or null to keep nothing.</param>
    /// <returns>Completion of the read.</returns>
    /// <exception cref="InvalidOperationException">The captions are not connected yet.</exception>
    internal Task InitializeViewsAsync(ThumbnailGallery gallery, BrowserViewSettings? settings) =>
        _views.InitializeAsync(gallery,
            _localization ?? throw new InvalidOperationException("Initialize the bar before its views."), settings);

    /// <summary>Shows what the results' check box says about the shown files.</summary>
    /// <param name="hasFiles">Whether the results show a file that can be extracted.</param>
    /// <param name="state">True when all of them are checked, null when some are, else false.</param>
    internal void ShowVisibleCheck(bool hasFiles, bool? state)
    {
        View.SelectVisible.IsEnabled = hasFiles;
        _showingVisibleCheck = true;
        try
        {
            View.SelectVisible.IsChecked = state;
        }
        finally
        {
            _showingVisibleCheck = false;
        }
    }

    /// <summary>Shows the count line, announced once when its text changes.</summary>
    /// <param name="status">What the results list.</param>
    /// <param name="checkedCount">What is checked for extraction, shown at the line's end; empty for nothing.</param>
    /// <param name="toolTip">The whole line, one part a row; empty for none.</param>
    internal void ShowStatus(string status, string checkedCount, string toolTip)
    {
        ToolTipService.SetToolTip(View.Status, toolTip.Length == 0 ? null : toolTip);
        View.CheckedStatus.Text = checkedCount;
        if (string.Equals(View.Status.Text, status, StringComparison.Ordinal))
        {
            return;
        }

        View.Status.Text = status;
        // A TextBlock's text change raises no live region event by itself.
        var peer = FrameworkElementAutomationPeer.FromElement(View.Status) ??
                   FrameworkElementAutomationPeer.CreatePeerForElement(View.Status);
        peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    /// <summary>Stops following the controls and waits for the last view choice to be written.</summary>
    /// <returns>Completion of the write.</returns>
    public async ValueTask DisposeAsync()
    {
        View.SelectVisible.Checked -= SelectVisible_Toggled;
        View.SelectVisible.Unchecked -= SelectVisible_Toggled;
        if (_localization is { } localization)
        {
            localization.Language.Changed -= Language_Changed;
        }

        try
        {
            await _views.DisposeAsync();
        }
        finally
        {
            _views.SettingsFailed -= Views_SettingsFailed;
        }
    }

    /// <summary>Binds one of Shared's own texts, which Bethesda's catalog does not hold.</summary>
    /// <param name="target">The control.</param>
    /// <param name="property">Its display property.</param>
    /// <param name="key">The text's key in Shared's catalog.</param>
    private void BindShared(DependencyObject target, DependencyProperty property, string key)
    {
        var localization = _localization!;
        localization.Bind(target, property,
            catalog => SharedStrings.Create(catalog.Culture, localization.Language.IsPseudoLocalized).GetString(key));
    }

    /// <summary>Names the Filters button again; it is a plain property and cannot be bound.</summary>
    /// <param name="sender">The display language.</param>
    /// <param name="args">Unused.</param>
    private void Language_Changed(object? sender, EventArgs args)
    {
        if (_localization is { } localization)
        {
            View.FilterLabel = SharedStrings
                .Create(localization.Language.Culture, localization.Language.IsPseudoLocalized)
                .GetString("Browser.Filters");
        }
    }

    /// <summary>Reports the person's click on Select visible, not a state this type shows.</summary>
    /// <param name="sender">The check box.</param>
    /// <param name="args">Unused.</param>
    private void SelectVisible_Toggled(object sender, RoutedEventArgs args)
    {
        if (!_showingVisibleCheck)
        {
            SelectVisibleRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    private void Views_SettingsFailed(object? sender, Exception failure) => SettingsFailed?.Invoke(this, failure);
}
