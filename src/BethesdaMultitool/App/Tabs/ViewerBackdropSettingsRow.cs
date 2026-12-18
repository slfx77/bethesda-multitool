using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml.Media.Imaging;
using Slfx77.Multitool.WinUI.Localization;
using Slfx77.Multitool.WinUI.Settings;
using Windows.Storage.Pickers;
using Windows.UI;
using WinRT.Interop;

namespace BethesdaMultitool;

/// <summary>
///     The Viewer background row of the Settings page's Personalization group, between Theme and Display language, on
///     Shared's <see cref="BackgroundPicker" />: a color (the picker, six hexadecimal digits, or one of eight named
///     colors) or an image (chosen with the file picker and copied into the app's folder), over the app's one
///     <see cref="ViewerBackdropState" />. Each choice saves at once and every live model preview follows it. Default
///     restores the navy and keeps the chosen image available. A missing or unreadable image shows one sentence under
///     the controls; the previews then show the navy. The stage beside the controls shows the color or the image.
/// </summary>
internal sealed class ViewerBackdropSettingsRow
{
    /// <summary>The row's stable automation identifier; the picker's controls' identifiers start with it.</summary>
    internal const string AutomationId = "Settings.ViewerBackdrop";

    private const int StagePixels = 256;

    // The design's eight named colors (Shared's Gallery sample, design-claude, December 18); the first is the default.
    private static readonly (string Key, uint Rgb)[] Named =
    [
        ("ViewerBackdrop_SwatchNavy", ViewerBackdrop.NavyRgb), ("ViewerBackdrop_SwatchTeal", 0x008080),
        ("ViewerBackdrop_SwatchJade", 0x258869), ("ViewerBackdrop_SwatchCyan", 0x0775D6),
        ("ViewerBackdrop_SwatchPurple", 0x5865A3), ("ViewerBackdrop_SwatchAmber", 0xFFB642),
        ("ViewerBackdrop_SwatchGreen", 0x0D2B1E), ("ViewerBackdrop_SwatchTan", 0xBFA57E)
    ];

    private readonly ViewerBackdropSettingsStore _store;
    private readonly BackgroundPicker _picker;
    private bool _showing;
    private bool _retired;
    private bool _picking;
    private string? _messageKey;
    private Task _lastSave = Task.CompletedTask;

    private ViewerBackdropSettingsRow(LocalizationController localization, ViewerBackdropSettingsStore store)
    {
        _store = store;
        _picker = new BackgroundPicker(localization, AutomationId, ToColor(ViewerBackdrop.NavyRgb), null,
            [.. Named.Select(named => new BackgroundSwatch(Strings.Get(named.Key), ToColor(named.Rgb)))])
        {
            IsEnabled = false
        };
        _picker.ColorChanged += OnColorChanged;
        _picker.KindChanged += OnKindChanged;
        _picker.BrowseRequested += (_, _) => _ = ChooseImageAsync();
        Row = new SettingsRow(localization, AutomationId + ".Row", "",
            catalog => catalog.GetString("ViewerBackdrop_Title"),
            catalog => catalog.GetString("ViewerBackdrop_Description"), _picker)
        {
            Initialize = InitializeAsync,
            Refresh = _ => RefreshAsync(),
            Retire = RetireAsync
        };
    }

    /// <summary>The row the Settings page adds to its Personalization group.</summary>
    internal SettingsRow Row { get; }

    /// <summary>Creates the row over <see cref="ViewerBackdropState.Store" />; its controls stay disabled until loaded.</summary>
    /// <param name="localization">The window's display language.</param>
    /// <returns>The row and its logic.</returns>
    internal static ViewerBackdropSettingsRow Create(LocalizationController localization)
    {
        ArgumentNullException.ThrowIfNull(localization);
        return new ViewerBackdropSettingsRow(localization, ViewerBackdropState.Store);
    }

    /// <summary>Restore defaults' part: the navy color, keeping any chosen image available, as Default does.</summary>
    /// <returns>The save.</returns>
    internal Task RestoreAsync()
    {
        if (_retired)
        {
            return Task.CompletedTask;
        }

        SaveColor(ViewerBackdrop.NavyRgb);
        Show();
        return _lastSave;
    }

    /// <summary>Waits for the store's one load, then shows the setting and enables the controls.</summary>
    /// <param name="cancellationToken">The page's lifetime.</param>
    private async Task InitializeAsync(CancellationToken cancellationToken)
    {
        await _store.Ready.WaitAsync(cancellationToken);
        if (_retired)
        {
            return;
        }

        ViewerBackdropState.Changed += OnStateChanged;
        Show();
        _picker.IsEnabled = true;
    }

    /// <summary>Shows the setting again each time Settings becomes the visible destination.</summary>
    private Task RefreshAsync()
    {
        if (!_retired && _picker.IsEnabled)
        {
            Show();
        }

        return Task.CompletedTask;
    }

    /// <summary>Stops following the state and waits for the last save.</summary>
    private async ValueTask RetireAsync()
    {
        _retired = true;
        ViewerBackdropState.Changed -= OnStateChanged;
        await _lastSave;
    }

    private void OnStateChanged(object? sender, EventArgs e)
    {
        if (!_retired)
        {
            ShowLine();
        }
    }

    /// <summary>Shows the stored setting without saving anything back.</summary>
    private void Show()
    {
        var value = _store.Current;
        _showing = true;
        try
        {
            if (value.Kind == ViewerBackdropKind.Image && value.ImageFileName is { } file)
            {
                var image = new BitmapImage { DecodePixelWidth = StagePixels };
                try
                {
                    image.UriSource = new Uri(Path.Combine(ViewerBackdropSettingsStore.ImageFolder(), file));
                }
                catch (UriFormatException error)
                {
                    Logger.Instance.Warn("[Settings] Viewer background: the image's path is not usable: {0}", error.Message);
                }

                _picker.Show(image, value.ImageName ?? file);
            }
            else
            {
                _picker.Show(ToColor(value.DisplayedRgb));
            }
        }
        finally
        {
            _showing = false;
        }

        _messageKey = null;
        ShowLine();
    }

    /// <summary>
    ///     The line under the controls: a refusal or failure kept until the next choice, else why the image kind
    ///     shows the navy, else the chosen image's name.
    /// </summary>
    private void ShowLine()
    {
        var value = _store.Current;
        var key = _messageKey ?? ViewerBackdropState.Problem switch
        {
            ViewerBackdropImageProblem.None => null,
            ViewerBackdropImageProblem.TooLarge => "ViewerBackdrop_ProblemTooLarge",
            ViewerBackdropImageProblem.DrawFailed => "ViewerBackdrop_ProblemDrawFailed",
            _ => "ViewerBackdrop_ProblemUnreadable"
        };
        if (key is not null)
        {
            _picker.ShowMessage(Strings.Get(key));
        }
        else if (value.Kind == ViewerBackdropKind.Image)
        {
            _picker.ShowMessage(value.ImageName ?? string.Empty);
        }
        else
        {
            _picker.ShowMessage(string.Empty);
        }
    }

    private void ShowMessage(string key)
    {
        _messageKey = key;
        ShowLine();
    }

    private void OnColorChanged(object? sender, Color color)
    {
        if (_showing || _picking)
        {
            return;
        }

        _messageKey = null;
        SaveColor(((uint)color.R << 16) | ((uint)color.G << 8) | color.B);
    }

    private void OnKindChanged(object? sender, EventArgs e)
    {
        if (_showing || _picking)
        {
            return;
        }

        _messageKey = null;
        var current = _store.Current;
        if (!_picker.UsesImage)
        {
            SaveColor(current.DisplayedRgb);
            Show();
        }
        else if (current.ImageFileName is null)
        {
            // The image kind needs an image first: the picker opens, and a cancel shows the stored kind again.
            _ = ChooseImageAsync();
        }
        else
        {
            Save(current with { Kind = ViewerBackdropKind.Image });
            Show();
        }
    }

    private void SaveColor(uint rgb)
    {
        var current = _store.Current;
        if (current.Kind == ViewerBackdropKind.Color && current.Rgb == rgb)
        {
            return;
        }

        Save(current with { Kind = ViewerBackdropKind.Color, Rgb = rgb });
    }

    private async Task ChooseImageAsync()
    {
        if (_picking)
        {
            return;
        }

        _picking = true;
        try
        {
            var picker = new FileOpenPicker
            {
                SuggestedStartLocation = PickerLocationId.PicturesLibrary,
                ViewMode = PickerViewMode.Thumbnail
            };
            foreach (var extension in ViewerBackdropImageRules.Extensions)
            {
                picker.FileTypeFilter.Add(extension);
            }

            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(FalloutApp.Current.MainWindow));
            var file = await picker.PickSingleFileAsync();
            if (file is null || _retired)
            {
                return;
            }

            var (storedName, problem) = await ViewerBackdropState.AdoptImageAsync(file.Path);
            if (_retired)
            {
                return;
            }

            if (storedName is null)
            {
                _messageKey = problem == ViewerBackdropImageProblem.TooLarge
                    ? "ViewerBackdrop_ChosenTooLarge"
                    : "ViewerBackdrop_ChosenUnreadable";
                return;
            }

            var name = file.Name.Length > ViewerBackdropSettingsStore.MaxImageNameLength
                ? file.Name[..ViewerBackdropSettingsStore.MaxImageNameLength]
                : file.Name;
            var chosen = _store.Current with
            {
                Kind = ViewerBackdropKind.Image,
                ImageFileName = storedName,
                ImageName = name
            };
            _messageKey = null;
            _lastSave = FinishImageSaveAsync(_store.SaveAsync(chosen), storedName);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            Logger.Instance.Warn("[Settings] Viewer background: choosing an image failed: {0}", error.Message);
            _messageKey = "ViewerBackdrop_ChosenUnreadable";
        }
        finally
        {
            _picking = false;
            if (!_retired)
            {
                var kept = _messageKey;
                Show();
                if (kept is not null)
                {
                    ShowMessage(kept);
                }
            }
        }
    }

    /// <summary>Saves; the previews follow at once (the store raises its change before it writes).</summary>
    private void Save(ViewerBackdrop value)
    {
        _lastSave = ReportSaveAsync(_store.SaveAsync(value));
    }

    private async Task ReportSaveAsync(Task<bool> save)
    {
        if (!await save && !_retired)
        {
            ShowMessage("ViewerBackdrop_NotSaved");
        }
    }

    /// <summary>Once the new image's name is written, deletes the earlier copies; a failed write keeps them.</summary>
    private async Task FinishImageSaveAsync(Task<bool> save, string keep)
    {
        if (await save)
        {
            await ViewerBackdropState.RemoveOtherCopiesAsync(keep);
        }
        else if (!_retired)
        {
            ShowMessage("ViewerBackdrop_NotSaved");
        }
    }

    private static Color ToColor(uint rgb) =>
        Color.FromArgb(0xFF, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
}
