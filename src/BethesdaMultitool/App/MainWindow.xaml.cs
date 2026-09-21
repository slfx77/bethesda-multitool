using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.WinUI.Localization;
using Slfx77.Multitool.WinUI.Settings;
using Slfx77.Multitool.WinUI.Direct3D12;
using Slfx77.Multitool.WinUI.Workflows;
using Windows.Graphics;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using BethesdaMultitool.Localization;

namespace BethesdaMultitool;

/// <summary>
///     Main application window with NavigationView sidebar.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable",
    Justification = "WinUI owns the window lifetime. AppWindow.Closing awaits DisposeWindowOwnersAsync and retains " +
                    "graphics, chrome and HWND when native retirement fails; a separate IDisposable path would bypass that barrier.")]
public sealed partial class MainWindow : Window
{
    private Slfx77.Multitool.WinUI.Shell.WindowChrome? _windowChrome;
    private Task? _shutdownTask;
    private Direct3D12Graphics? _nativeGraphics;
    private bool _isClosing;
    private readonly Dictionary<string, SolidColorBrush> _captionShortcutBrushes = new(StringComparer.Ordinal);
    private bool _captionShortcutLayoutPending;

    /// <summary>The shared navigation owning implemented application destinations.</summary>
    private NavigationView NavView => ApplicationFrame.Navigation;
    /// <summary>The shared Explore parent of this application's supported views.</summary>
    private NavigationViewItem ExploreNavigationItem => ApplicationFrame.ExploreNavigationItem;
    /// <summary>The shared status display for the application's current operation.</summary>
    private TextBlock GlobalStatusTextBlock => ApplicationFrame.StatusElement;


    /// <summary>The display language owned by this window.</summary>
    public DisplayLanguage DisplayLanguage { get; } = new(BethesdaMultitool.Localization.MrtStringCatalog.Create);
    /// <summary>The common binding owner for this window's retained controls.</summary>
    public LocalizationController Localization { get; }

    public MainWindow()
    {
        Instance = this;
        Localization = new LocalizationController(DisplayLanguage, BethesdaMultitool.Core.Localization.EnglishResources.All.Keys);
        try
        {
            // GuiEntryPoint.ConfigureDiagnostics opens the per-process GUI log BEFORE
            // Application.Start, so by the time this constructor runs a file sink is normally
            // already live (and crashes during app construction were captured). This is only a
            // FALLBACK for a host that created the window without going through GuiEntryPoint.
            // It must not reopen when a sink exists: SetLogFile disposes the active writer, and
            // an unconditional reopen here would break the "open before Application.Start"
            // crash-capture guarantee. Same per-process path + forced timestamps as the entry
            // path — a shared, timestamp-less log cannot be matched to a WER fault time.
            try
            {
                if (!BethesdaMultitool.Core.Diagnostics.Logger.Instance.HasLogFile)
                {
                    var logOverride = BethesdaMultitool.Core.EnvironmentVariables.Get(
                        BethesdaMultitool.Core.EnvironmentVariables.Diagnostics.GuiLogFile);
                    var logPath = string.IsNullOrWhiteSpace(logOverride)
                        ? Path.Combine(Path.GetTempPath(), $"BethesdaMultitool-gui-{Environment.ProcessId}.log")
                        : Path.GetFullPath(logOverride);
                    BethesdaMultitool.Core.Diagnostics.Logger.Instance.IncludeTimestamp = true;
                    BethesdaMultitool.Core.Diagnostics.Logger.Instance.SetLogFile(logPath);
                }
            }
            catch
            {
                // File-logging is a diagnostics-only convenience; never fail startup over it.
            }

            Console.WriteLine("[MainWindow] Constructor starting...");
            InitializeComponent();
            // Bind attached properties directly: the pinned UID vocabulary does not include
            // the namespace-qualified AutomationProperties.HelpText resource suffix.
            Localization.Bind(HelpShortcutsButton, Microsoft.UI.Xaml.Automation.AutomationProperties.NameProperty,
                "HelpShortcuts.[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name");
            Localization.Bind(HelpShortcutsButton, Microsoft.UI.Xaml.Automation.AutomationProperties.HelpTextProperty,
                "HelpShortcuts.[using:Microsoft.UI.Xaml.Automation]AutomationProperties.HelpText");
            Localization.Bind(HelpShortcutsButton, ToolTipService.ToolTipProperty,
                "HelpShortcuts.[using:Microsoft.UI.Xaml.Controls]ToolTipService.ToolTip");
        ApplicationFrame.BindLocalization(Localization);
        NavView.SelectionChanged += NavView_SelectionChanged;
        ApplicationFrame.SettingsNavigationItem.Tag = "Settings";
        ExploreNavigationItem.Tag = "Explore";
            Slfx77.Multitool.WinUI.Localization.Localization.SetContext((FrameworkElement)Content, Localization);
            RecoveryFileTabContent.ConfigureWorkspaceHost(recovery: true);
            var nativeWindow = new WindowWorkflowServices(this, Localization,
                SetStatus, SetLocalizedStatus, ReportNativeWorkflowFailure);
            _nativeGraphics = new Direct3D12Graphics();
            ExploreTabContent.EnableShadowkeyPreview(_nativeGraphics, nativeWindow);
            InitializeExploreNavigation();
            Strings.Display.Changed += OnDisplayLanguageChanged;
            SettingsTabContent.InitializePreferences(Content as FrameworkElement);
            Closed += MainWindow_Closed;
            AppWindow.Closing += MainWindow_Closing;
            Console.WriteLine("[MainWindow] InitializeComponent complete");

            // Memory budget hygiene: periodic CPU-cache budget checks (FALLOUT_MEMORY_BUDGET_MB,
            // default 3 GB) + aggressive trims under real GC pressure. No-op when
            // FALLOUT_MEMORY_DISABLE=1.
            BethesdaMultitool.Core.Diagnostics.MemoryBudgetCoordinator.Instance.Start();

            // Set minimum window size
            var appWindow = AppWindow;
            appWindow.Resize(new SizeInt32(1450, 900));

            // Center the window
            var displayArea = DisplayArea.GetFromWindowId(
                appWindow.Id, DisplayAreaFallback.Nearest);
            if (displayArea != null)
            {
                var centeredPosition = new PointInt32(
                    (displayArea.WorkArea.Width - appWindow.Size.Width) / 2,
                    (displayArea.WorkArea.Height - appWindow.Size.Height) / 2);
                appWindow.Move(centeredPosition);
            }

            _windowChrome = new Slfx77.Multitool.WinUI.Shell.WindowChrome(this, ApplicationFrame);
            ApplicationFrame.TitleBar.LayoutUpdated += CaptionShortcut_LayoutUpdated;
            ApplicationFrame.ActualThemeChanged += CaptionShortcut_ThemeChanged;
            UpdateCaptionShortcutColors();
            Console.WriteLine("[MainWindow] Constructor complete");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[CRASH] MainWindow constructor failed: {ex}");
            FalloutApp.PrintInnerExceptions(ex);
            throw;
        }
    }

    public static MainWindow? Instance { get; private set; }

    /// <summary>Keeps the native tree mounted until its asynchronous owners finish teardown.</summary>
    /// <param name="sender">The native window receiving a system close request.</param>
    /// <param name="args">The cancelable close request.</param>
    private void MainWindow_Closing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        args.Cancel = true;
        if (_isClosing)
        {
            return;
        }
        _isClosing = true;
        ApplicationFrame.IsEnabled = false;
        _shutdownTask = DisposeWindowOwnersAsync();
        _ = CompleteCloseAsync(_shutdownTask);
    }

    /// <summary>Closes the window once cleanup completes and the original close notification has returned.</summary>
    /// <param name="shutdown">The single retained owner-cleanup operation.</param>
    private async Task CompleteCloseAsync(Task shutdown)
    {
        // Even synchronous cleanup must not destroy the window inside its canceled Closing event.
        await Task.Yield();
        try { await shutdown; }
        catch (Exception exception) { Logger.Instance.Warn("[MainWindow] Teardown failed: {0}", exception); }
        if (_nativeGraphics is not null)
        {
            // Shared retains the same faulted retirement task. There is no supported release retry:
            // retain the native prerequisites and disabled tree instead of recreating or closing them.
            SetLocalizedStatus("ShadowkeyNative_CloseBlocked.Text");
            return;
        }
        try { Close(); }
        catch (Exception exception) { Logger.Instance.Warn("[MainWindow] Final close failed: {0}", exception); }
    }

    /// <summary>Observes the existing cleanup task, with one fallback for direct programmatic closure.</summary>
    /// <param name="sender">The closing native window.</param>
    /// <param name="args">The native close notification.</param>
    private async void MainWindow_Closed(object sender, WindowEventArgs args)
    {
        Closed -= MainWindow_Closed;
        AppWindow.Closing -= MainWindow_Closing;
        _isClosing = true;
        try { await (_shutdownTask ??= DisposeWindowOwnersAsync()); }
        catch (Exception exception) { Logger.Instance.Warn("[MainWindow] Teardown failed: {0}", exception); }
    }

    /// <summary>Attempts every owner cleanup while releasing preview leases before their source owner.</summary>
    /// <returns>Completion after all owners have been visited and collected failures have been logged.</returns>
    private async Task DisposeWindowOwnersAsync()
    {
        List<Exception> failures = [];
        try { await SettingsTabContent.DisposeAsync(); }
        catch (Exception exception) { failures.Add(exception); }
        try { await ExploreTabContent.DisposeAsync(); }
        catch (Exception exception) { failures.Add(exception); }
        if (_nativeGraphics is { } graphics)
        {
            try
            {
                if (!ExploreTabContent.NativeResourcesRetired)
                    throw new InvalidOperationException("Native scene retirement is incomplete; its window resources remain retained.");
                graphics.Dispose();
                _nativeGraphics = null;
            }
            catch (Exception exception)
            {
                failures.Add(exception);
                throw new AggregateException("Native scene teardown failed; window closure remains blocked.", failures);
            }
        }
        Strings.Display.Changed -= OnDisplayLanguageChanged;
        ApplicationFrame.TitleBar.LayoutUpdated -= CaptionShortcut_LayoutUpdated;
        ApplicationFrame.ActualThemeChanged -= CaptionShortcut_ThemeChanged;
        try { _windowChrome?.Dispose(); }
        catch (Exception exception) { failures.Add(exception); }
        try { Localization.Dispose(); }
        catch (Exception exception) { failures.Add(exception); }
        foreach (var exception in failures)
        {
            Logger.Instance.Warn("[MainWindow] Teardown failed: {0}", exception);
        }
    }

    /// <summary>Logs native failures while the exact source owner controls its own visible status.</summary>
    /// <param name="workflow">The shared workflow reporting the failure.</param>
    /// <param name="exception">The original preparation, presentation or capture error.</param>
    private static void ReportNativeWorkflowFailure(string workflow, Exception exception)
    {
        Logger.Instance.Warn("[{0}] {1}", workflow, exception);
    }

    /// <summary>Refreshes text on persistent viewers without reopening sources or changing navigation.</summary>
    /// <param name="sender">The display-language service.</param>
    /// <param name="args">The applied language notification.</param>
    private void OnDisplayLanguageChanged(object? sender, EventArgs args)
    {
        Title = Strings.Get("AppTitle.Text");
        ApplicationFrame.Title = Title;
        ExploreTabContent.RefreshLocalization();
        RecoveryFileTabContent.RefreshLocalization();
        NifConverterTabContent.RefreshLocalization();
    }

    /// <summary>Publishes a keyed global status that can be reformatted without rerunning its operation.</summary>
    /// <param name="key">The UI resource identifier.</param>
    /// <param name="arguments">Immutable status arguments.</param>
    internal void SetLocalizedStatus(string key, params object?[] arguments)
        => RuntimeLocalization.SetText(GlobalStatusTextBlock, key, arguments);

    // ── Global keyboard shortcuts ──

    /// <summary>Matches the shortcut to the native caption geometry after layout or display-scale changes.</summary>
    /// <param name="sender">The title bar completing layout.</param>
    /// <param name="args">The layout notification.</param>
    private void CaptionShortcut_LayoutUpdated(object? sender, object args)
    {
        if (_isClosing || ApplicationFrame.TitleBar.XamlRoot is not { } root) return;
        var titleBar = AppWindow.TitleBar;
        var layoutChanged = UpdateCaptionInsets(root.RasterizationScale);
        // This window retains the three standard system buttons. Insets are physical pixels; XAML uses DIPs.
        var width = Math.Max(titleBar.LeftInset, titleBar.RightInset) / (3 * root.RasterizationScale);
        var height = titleBar.Height / root.RasterizationScale;
        if (width > 0 && (!double.IsFinite(HelpShortcutsButton.Width) || Math.Abs(HelpShortcutsButton.Width - width) > 0.01))
        {
            HelpShortcutsButton.Width = width;
            layoutChanged = true;
        }
        if (height > 0 && (!double.IsFinite(HelpShortcutsButton.Height) || Math.Abs(HelpShortcutsButton.Height - height) > 0.01))
        {
            HelpShortcutsButton.Height = height;
            layoutChanged = true;
        }
        if (layoutChanged)
            _captionShortcutLayoutPending = true;
        else if (_captionShortcutLayoutPending)
        {
            _captionShortcutLayoutPending = false;
            // Refresh the passthrough rectangles only after the relocated header has been arranged.
            if (ApplicationFrame.TitleBar is TitleBar control) control.RecomputeDragRegions();
            var bounds = HelpShortcutsButton.TransformToVisual(null).TransformBounds(
                new Windows.Foundation.Rect(0, 0, HelpShortcutsButton.ActualWidth, HelpShortcutsButton.ActualHeight));
            Logger.Instance.Debug("[TitleBar] Arranged shortcut: left={0:F2}, right={1:F2}, native content bounds={2:F2}..{3:F2}, scale={4:F2}.",
                bounds.Left, bounds.Right, titleBar.LeftInset / root.RasterizationScale,
                root.Size.Width - titleBar.RightInset / root.RasterizationScale, root.RasterizationScale);
        }
    }

    /// <summary>Refreshes the pinned TitleBar template's reserved system-button space after native metrics change.</summary>
    /// <param name="scale">The current physical-pixel to XAML scale.</param>
    /// <returns>Whether padding changed and needs another layout pass.</returns>
    private bool UpdateCaptionInsets(double scale)
    {
        var control = ApplicationFrame.TitleBar;
        // WindowChrome can select Tall after the template's initial inset calculation.
        // Keep the actual reservation current; the optional drag spacer is not caption padding.
        if (VisualTreeHelper.GetChildrenCount(control) != 1
            || VisualTreeHelper.GetChild(control, 0) is not Grid { Name: "PART_LayoutRoot" } layout
            || layout.FindName("LeftPaddingColumn") is not ColumnDefinition left
            || layout.FindName("RightPaddingColumn") is not ColumnDefinition right
            || !layout.ColumnDefinitions.Contains(left) || !layout.ColumnDefinitions.Contains(right)) return false;

        var native = AppWindow.TitleBar;
        var rtl = control.FlowDirection == FlowDirection.RightToLeft;
        var leftWidth = (rtl ? native.RightInset : native.LeftInset) / scale;
        var rightWidth = (rtl ? native.LeftInset : native.RightInset) / scale;
        if (Math.Abs(left.Width.Value - leftWidth) <= 0.01 && Math.Abs(right.Width.Value - rightWidth) <= 0.01)
            return false;

        Logger.Instance.Debug("[TitleBar] Refresh caption padding: left={0:F2}->{1:F2}, right={2:F2}->{3:F2}, scale={4:F2}.",
            left.Width.Value, leftWidth, right.Width.Value, rightWidth, scale);
        left.Width = new GridLength(leftWidth);
        right.Width = new GridLength(rightWidth);
        return true;
    }

    /// <summary>Reuses the caption colors already selected by the shared window chrome for the new theme.</summary>
    /// <param name="sender">The shell whose theme changed.</param>
    /// <param name="args">The theme notification.</param>
    private void CaptionShortcut_ThemeChanged(FrameworkElement sender, object args) => UpdateCaptionShortcutColors();

    /// <summary>Applies the native neutral caption hover and press colors to the standard accessible button template.</summary>
    private void UpdateCaptionShortcutColors()
    {
        var titleBar = AppWindow.TitleBar;
        SetCaptionShortcutBrush("ButtonForeground", titleBar.ButtonForegroundColor);
        SetCaptionShortcutBrush("ButtonForegroundPointerOver", titleBar.ButtonHoverForegroundColor);
        SetCaptionShortcutBrush("ButtonForegroundPressed", titleBar.ButtonPressedForegroundColor);
        SetCaptionShortcutBrush("ButtonBackgroundPointerOver", titleBar.ButtonHoverBackgroundColor);
        SetCaptionShortcutBrush("ButtonBackgroundPressed", titleBar.ButtonPressedBackgroundColor);
    }

    /// <summary>Updates a retained brush so theme changes also reach an already loaded button template.</summary>
    /// <param name="key">The standard Button theme-resource key.</param>
    /// <param name="color">The color supplied by the shared native window chrome.</param>
    private void SetCaptionShortcutBrush(string key, Windows.UI.Color? color)
    {
        if (color is not { } value) return;
        // Resource lookup may return a protected framework brush. Mutate only brushes this window created.
        if (_captionShortcutBrushes.TryGetValue(key, out var brush))
            brush.Color = value;
        else
        {
            brush = new SolidColorBrush(value);
            _captionShortcutBrushes.Add(key, brush);
            HelpShortcutsButton.Resources[key] = brush;
        }
    }

    private async void F1_ShortcutsDialog_Invoked(
        Microsoft.UI.Xaml.Input.KeyboardAccelerator sender,
        Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        await ShowShortcutsDialogAsync();
    }

    // The title-bar "?" button — the discoverable twin of the F1 accelerator.
    private async void HelpShortcuts_Click(object sender, RoutedEventArgs e) =>
        await ShowShortcutsDialogAsync();

    private async Task ShowShortcutsDialogAsync()
    {
        if (_isClosing)
        {
            return;
        }
        var dialog = new KeyboardShortcutsDialog
        {
            XamlRoot = Content.XamlRoot,
            RequestedTheme = ((FrameworkElement)Content).ActualTheme
        };
        try
        {
            await dialog.ShowAsync();
        }
        catch
        {
            // ContentDialog.ShowAsync can throw if another dialog is already open
            // (WinUI 3 enforces at most one ContentDialog per XamlRoot). Swallow so
            // the request doesn't crash the app — user can try again after closing.
        }
    }

    // ── Title bar navigation buttons ──

    private void NavBack_Click(object sender, RoutedEventArgs e)
    {
        ExploreTabContent.Records.UnifiedBack_Click(sender, e);
    }

    private void NavForward_Click(object sender, RoutedEventArgs e)
    {
        ExploreTabContent.Records.UnifiedForward_Click(sender, e);
    }

    internal void SetNavButtonStates(bool backEnabled, bool forwardEnabled)
    {
        NavBackButton.IsEnabled = backEnabled;
        NavForwardButton.IsEnabled = forwardEnabled;
    }

    private void UpdateNavButtonVisibility(string? tag)
    {
        NavButtonPanel.Visibility = tag == "Explore" ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Mounts shared views once in the sidebar and follows view changes only while Explore is active.</summary>
    private void InitializeExploreNavigation()
    {
        foreach (var item in ExploreTabContent.NavigationItems) ExploreNavigationItem.MenuItems.Add(item);
        ExploreTabContent.SelectedViewChanged += OnExploreViewChanged;
        NavView.SelectedItem = ExploreTabContent.SelectedNavigationItem;
    }

    /// <summary>Reflects record/map links and source-driven view changes without leaving an active recovery workflow.</summary>
    private void OnExploreViewChanged(object? sender, string view)
    {
        if (_isClosing)
        {
            return;
        }
        if (ExploreTabContent.Visibility != Visibility.Visible) return;
        ExploreNavigationItem.IsExpanded = true;
        if (!ReferenceEquals(NavView.SelectedItem, ExploreTabContent.SelectedNavigationItem))
            NavView.SelectedItem = ExploreTabContent.SelectedNavigationItem;
    }

    /// <summary>Selects a sidebar view while retaining all existing workspace and recovery instances.</summary>
    private void NavView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (_isClosing)
        {
            return;
        }
        if (args.SelectedItem is NavigationViewItem selectedItem)
        {
            var tag = ExploreTabContent.TrySelectNavigation(selectedItem) ? "Explore" : selectedItem.Tag?.ToString();

            // Hide all content
            ExploreTabContent.Visibility = Visibility.Collapsed;
            RecoveryFileTabContent.Visibility = Visibility.Collapsed;
            BatchModeTabContent.Visibility = Visibility.Collapsed;
            NifConverterTabContent.Visibility = Visibility.Collapsed;
            DdxConverterTabContent.Visibility = Visibility.Collapsed;
            BsaExtractorTabContent.Visibility = Visibility.Collapsed;
            RepackerTabContent.Visibility = Visibility.Collapsed;
            DmpToEsmConverterTabContent.Visibility = Visibility.Collapsed;
            DiagnosticsTabContent.Visibility = Visibility.Collapsed;
            SettingsTabContent.Visibility = Visibility.Collapsed;

            // Clear status bar when switching tabs
            SetStatus("");

            // Show/hide title bar nav buttons based on active tab
            UpdateNavButtonVisibility(tag);

            // Show selected content
            switch (tag)
            {
                case "Explore":
                    ExploreTabContent.Visibility = Visibility.Visible;
                    break;
                case "RecoveryFile":
                    RecoveryFileTabContent.Visibility = Visibility.Visible;
                    break;
                case "BatchMode":
                    BatchModeTabContent.Visibility = Visibility.Visible;
                    break;
                case "NifConverter":
                    NifConverterTabContent.Visibility = Visibility.Visible;
                    break;
                case "DdxConverter":
                    DdxConverterTabContent.Visibility = Visibility.Visible;
                    break;
                case "BsaExtractor":
                    BsaExtractorTabContent.Visibility = Visibility.Visible;
                    break;
                case "Repacker":
                    RepackerTabContent.Visibility = Visibility.Visible;
                    break;
                case "DmpToEsmConverter":
                    DmpToEsmConverterTabContent.Visibility = Visibility.Visible;
                    break;
                case "Diagnostics":
                    DiagnosticsTabContent.Visibility = Visibility.Visible;
                    break;
                case "Settings":
                    SettingsTabContent.Visibility = Visibility.Visible;
                    break;
            }

            ExploreTabContent.SetPresentationActive(tag == "Explore");
            Console.WriteLine($"[MainWindow] Navigated to: {tag}");
        }
    }

    /// <summary>
    ///     Updates the global status bar text.
    /// </summary>
    public void SetStatus(string message)
    {
        RuntimeLocalization.SetRaw(GlobalStatusTextBlock, TextBlock.TextProperty, message);
    }
}
