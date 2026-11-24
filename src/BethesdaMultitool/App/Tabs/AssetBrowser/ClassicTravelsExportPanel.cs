using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Worlds.Travels;
using BethesdaMultitool.Localization;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.WinUI.Worlds;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace BethesdaMultitool;

/// <summary>
///     The Export panel Explore &gt; Maps shows in the side panel for a Stormhold or Dawnstar map (the owner's ruling of
///     November 24, 2026: "Yes, add GUI export"): the map's 3D model as GLB or as a Blender package, its floor plan as
///     PNG, and in 3D the view area of the game's screen at the place the game screen panel shows, each written by the
///     command line's own route (<see cref="TravelsExportActions" />), so the app and the CLI write the same files.
/// </summary>
/// <remarks>
///     Built in code with no XAML, as <see cref="ClassicGameScreenPanel" /> is: a heading with its level, a help line,
///     four buttons whose accessible names are their texts, and a status line that is a polite live region, all set in
///     code and read again when the display language changes. A model is saved through a file dialog, the pictures
///     into a folder the user picks. One export runs at a time, off the UI thread; the buttons are disabled while it
///     runs, and closing the entry cancels it. The layout entry offers the floor plan only. Use on the UI thread.
/// </remarks>
internal sealed partial class ClassicTravelsExportPanel : UserControl, IDisposable
{
    private readonly Button _blender;
    private readonly Button _floorPlan;
    private readonly Button _glb;
    private readonly TextBlock _header;
    private readonly TextBlock _help;
    private readonly Func<TravelsScreenPlace?> _place;
    private readonly Button _screen;
    private readonly TextBlock _status;

    /// <summary>Whether an export runs.</summary>
    private bool _busy;

    /// <summary>Canceled when the entry changes or the panel is disposed.</summary>
    private CancellationTokenSource _cancellation = new();

    private bool _disposed;

    /// <summary>The open entry's identity, or null.</summary>
    private string? _entryId;

    /// <summary>The install: the JAR, or the folder it was unpacked into.</summary>
    private string? _input;

    /// <summary>Whether the panel listens for display language changes (between Loaded and Unloaded).</summary>
    private bool _listening;

    /// <summary>The view the panel belongs to.</summary>
    private WorldViewerMode _mode;

    /// <summary>Builds the heading, the help line, the four buttons and the status line; nothing runs until a click.</summary>
    /// <param name="place">The place the game screen panel shows (map, cell and facing), or null when it shows none.</param>
    internal ClassicTravelsExportPanel(Func<TravelsScreenPlace?> place)
    {
        ArgumentNullException.ThrowIfNull(place);
        _place = place;
        _header = new TextBlock { FontWeight = FontWeights.SemiBold };
        AutomationProperties.SetHeadingLevel(_header, AutomationHeadingLevel.Level3);
        AutomationProperties.SetAutomationId(_header, "Explore.Maps.Export.Heading");
        _help = new TextBlock { TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetAutomationId(_help, "Explore.Maps.Export.Help");
        _glb = NewButton("Explore.Maps.Export.Glb", GlbClicked);
        _blender = NewButton("Explore.Maps.Export.Blender", BlenderClicked);
        _floorPlan = NewButton("Explore.Maps.Export.FloorPlan", FloorPlanClicked);
        _screen = NewButton("Explore.Maps.Export.Screen", ScreenClicked);
        _status = new TextBlock { TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetAutomationId(_status, "Explore.Maps.Export.Status");
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        var body = new StackPanel { Spacing = 8, Margin = new Thickness(0, 12, 0, 0) };
        body.Children.Add(_header);
        body.Children.Add(_help);
        body.Children.Add(_glb);
        body.Children.Add(_blender);
        body.Children.Add(_floorPlan);
        body.Children.Add(_screen);
        body.Children.Add(_status);
        Content = body;
        Loaded += PanelLoaded;
        Unloaded += PanelUnloaded;
        RefreshTexts();
        UpdateButtons();
    }

    /// <summary>Shows an entry: a new entry cancels a running export and clears the status line.</summary>
    /// <param name="input">The install: the JAR, or the folder it was unpacked into.</param>
    /// <param name="entryId">The entry's identity.</param>
    /// <param name="mode">The view the panel belongs to (the game screen is offered in 3D only).</param>
    internal void Show(string input, string entryId, WorldViewerMode mode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(input);
        ArgumentException.ThrowIfNullOrWhiteSpace(entryId);
        if (!string.Equals(_input, input, StringComparison.Ordinal) ||
            !string.Equals(_entryId, entryId, StringComparison.Ordinal))
        {
            Cancel();
            _status.Text = string.Empty;
        }

        _input = input;
        _entryId = entryId;
        _mode = mode;
        UpdateButtons();
    }

    /// <summary>Cancels a running export and stops listening; once.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _cancellation.Cancel();
        _cancellation.Dispose();
        if (_listening)
        {
            _listening = false;
            Strings.Display.Changed -= DisplayLanguageChanged;
        }
    }

    private static Button NewButton(string automationId, RoutedEventHandler clicked)
    {
        var button = new Button { HorizontalAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetAutomationId(button, automationId);
        button.Click += clicked;
        return button;
    }

    private async void GlbClicked(object sender, RoutedEventArgs args)
    {
        await SaveModelAsync(TravelsExportActions.GlbFormat, "ClassicMapExport_GlbFileType");
    }

    private async void BlenderClicked(object sender, RoutedEventArgs args)
    {
        await SaveModelAsync(TravelsExportActions.BlenderFormat, "ClassicMapExport_BlenderFileType");
    }

    private async void FloorPlanClicked(object sender, RoutedEventArgs args)
    {
        if (_input is not { } input || _entryId is not { } entryId || await PickFolderAsync() is not { } folder)
        {
            return;
        }

        await RunAsync(token => Task.Run(() => TravelsExportActions.FloorPlan(input, entryId, folder, token), token));
    }

    private async void ScreenClicked(object sender, RoutedEventArgs args)
    {
        if (_input is not { } input || _place() is not { } place)
        {
            _status.Text = Strings.Get("ClassicMapExport_NoPlace");
            return;
        }

        if (await PickFolderAsync() is not { } folder)
        {
            return;
        }

        await RunAsync(token => Task.Run(() => TravelsExportActions.Screen(input, place, folder, token), token));
    }

    /// <summary>Asks for the model's file and writes it.</summary>
    private async Task SaveModelAsync(string format, string fileTypeKey)
    {
        if (_busy || _input is not { } input || _entryId is not { } entryId ||
            !TravelsExportActions.OffersModel(entryId))
        {
            return;
        }

        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = Path.GetFileNameWithoutExtension(TravelsExportActions.SuggestedName(entryId, format))
        };
        picker.FileTypeChoices.Add(Strings.Get(fileTypeKey), ["." + format]);
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(FalloutApp.Current.MainWindow));
        var file = await picker.PickSaveFileAsync();
        if (file is null || _disposed)
        {
            return;
        }

        var path = file.Path;
        await RunAsync(token => TravelsExportActions.ModelAsync(input, entryId, path, format, null, token));
    }

    /// <summary>Asks for a folder, or null when the user cancels.</summary>
    private static async Task<string?> PickFolderAsync()
    {
        var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.PicturesLibrary };
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(FalloutApp.Current.MainWindow));
        var folder = await picker.PickSingleFolderAsync();
        return folder?.Path;
    }

    /// <summary>Runs one export with the buttons disabled and states its outcome.</summary>
    private async Task RunAsync(Func<CancellationToken, Task<TravelsExportOutcome>> export)
    {
        if (_busy || _disposed)
        {
            return;
        }

        _busy = true;
        UpdateButtons();
        _status.Text = Strings.Get("ClassicMapExport_Working");
        var token = _cancellation.Token;
        try
        {
            var outcome = await export(token);
            if (_disposed || token.IsCancellationRequested)
            {
                return;
            }

            _status.Text = outcome.Succeeded
                ? Strings.GetFormat("ClassicMapExport_Wrote",
                    string.Join(", ", outcome.Written.Select(static path => Path.GetFileName(path))))
                : Strings.GetFormat("ClassicMapExport_Failed", outcome.Refusal ?? string.Empty);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // The entry changed or the panel went: the next entry's status line starts empty.
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            Logger.Instance.Warn("[Maps] The export failed: {0}", failure.Message);
            if (!_disposed)
            {
                _status.Text = Strings.GetFormat("ClassicMapExport_Failed", failure.Message);
            }
        }
        finally
        {
            _busy = false;
            if (!_disposed)
            {
                UpdateButtons();
            }
        }
    }

    /// <summary>Cancels a running export and makes a new token for the next.</summary>
    private void Cancel()
    {
        _cancellation.Cancel();
        _cancellation.Dispose();
        _cancellation = new CancellationTokenSource();
    }

    /// <summary>Shows the model and game screen buttons for a map, the screen in 3D only, all disabled while busy.</summary>
    private void UpdateButtons()
    {
        var map = TravelsExportActions.OffersModel(_entryId);
        _glb.Visibility = map ? Visibility.Visible : Visibility.Collapsed;
        _blender.Visibility = map ? Visibility.Visible : Visibility.Collapsed;
        _screen.Visibility = map && _mode == WorldViewerMode.Scene3D ? Visibility.Visible : Visibility.Collapsed;
        var ready = !_busy && _input is not null;
        _glb.IsEnabled = ready;
        _blender.IsEnabled = ready;
        _floorPlan.IsEnabled = ready;
        _screen.IsEnabled = ready;
    }

    private void PanelLoaded(object sender, RoutedEventArgs args)
    {
        if (_disposed)
        {
            return;
        }

        if (!_listening)
        {
            _listening = true;
            Strings.Display.Changed += DisplayLanguageChanged;
        }

        RefreshTexts();
    }

    private void PanelUnloaded(object sender, RoutedEventArgs args)
    {
        if (!_listening)
        {
            return;
        }

        _listening = false;
        Strings.Display.Changed -= DisplayLanguageChanged;
    }

    /// <summary>Fills the heading, the help line and the buttons in the display language.</summary>
    private void RefreshTexts()
    {
        if (_disposed)
        {
            return;
        }

        _header.Text = Strings.Get("ClassicMapExport_Heading");
        _help.Text = Strings.Get("ClassicMapExport_Help");
        Label(_glb, "ClassicMapExport_Glb");
        Label(_blender, "ClassicMapExport_Blender");
        Label(_floorPlan, "ClassicMapExport_FloorPlan");
        Label(_screen, "ClassicMapExport_Screen");
    }

    private static void Label(Button button, string key)
    {
        var text = Strings.Get(key);
        button.Content = text;
        AutomationProperties.SetName(button, text);
    }

    /// <summary>Reads the texts again in the new display language (raised on the UI thread).</summary>
    private void DisplayLanguageChanged(object? sender, EventArgs args)
    {
        RefreshTexts();
    }
}
