using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Slfx77.Multitool.WinUI.Settings;
using Windows.Storage.Pickers;
using Windows.UI;
using WinRT.Interop;

namespace BethesdaMultitool;

/// <summary>
///     The Viewer background card on the Settings page, right after Appearance (package VIEWER-BACKDROP-SETTING): the
///     app's navy, a color (the platform ColorPicker in a flyout, or six hexadecimal digits typed or pasted) or an
///     image (chosen with the file picker and copied into the app's folder), over the app's one
///     <see cref="ViewerBackdropState" />. Each choice saves at once and every live model preview follows it. Choosing
///     the navy is the reset; the color and image chosen before are kept for when they are chosen again. A missing or
///     unreadable image shows one warning sentence; the previews then show the navy.
/// </summary>
public sealed partial class ViewerBackdropSettingsCard : UserControl
{
    /// <summary>The card's stable automation identifier; its controls' identifiers start with it.</summary>
    internal const string SectionAutomationId = "Settings.ViewerBackdrop";

    private ViewerBackdropSettingsStore? _store;
    private bool _showing;
    private bool _retired;
    private bool _picking;
    private string? _programmaticHex;
    private Task _lastSave = Task.CompletedTask;

    /// <summary>Creates the rows; every control stays disabled until the saved setting is shown.</summary>
    public ViewerBackdropSettingsCard() => InitializeComponent();

    /// <summary>The section the Settings page shows: the header, one description line, this card.</summary>
    /// <returns>A new section over <see cref="ViewerBackdropState.Store" />.</returns>
    internal static SettingsSection CreateSection()
    {
        var card = new ViewerBackdropSettingsCard { _store = ViewerBackdropState.Store };
        var header = new TextBlock();
        RuntimeLocalization.SetText(header, "ViewerBackdrop_Title");
        var description = new TextBlock();
        RuntimeLocalization.SetText(description, "ViewerBackdrop_Description");
        return new SettingsSection(SectionAutomationId, header, card)
        {
            Description = description,
            Initialize = card.InitializeAsync,
            Refresh = _ => card.RefreshAsync(),
            Retire = card.RetireAsync
        };
    }

    /// <summary>Waits for the store's one load, then shows the setting and enables the controls.</summary>
    /// <param name="cancellationToken">The page's lifetime.</param>
    private async Task InitializeAsync(CancellationToken cancellationToken)
    {
        await _store!.Ready.WaitAsync(cancellationToken);
        if (_retired)
        {
            return;
        }

        ViewerBackdropState.Changed += OnStateChanged;
        Show();
        SetControlsEnabled(true);
    }

    /// <summary>Shows the setting again each time Settings becomes the visible destination.</summary>
    private Task RefreshAsync()
    {
        if (!_retired && NavyRadio.IsEnabled)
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
            ShowProblem();
        }
    }

    private void SetControlsEnabled(bool enabled)
    {
        NavyRadio.IsEnabled = enabled;
        ColorRadio.IsEnabled = enabled;
        ImageRadio.IsEnabled = enabled;
        ColorButton.IsEnabled = enabled;
        HexBox.IsEnabled = enabled;
        ChooseImageButton.IsEnabled = enabled;
    }

    /// <summary>Shows the stored setting without saving anything back.</summary>
    private void Show()
    {
        var value = _store!.Current;
        _showing = true;
        try
        {
            NavyRadio.IsChecked = value.Kind == ViewerBackdropKind.Navy;
            ColorRadio.IsChecked = value.Kind == ViewerBackdropKind.Color;
            ImageRadio.IsChecked = value.Kind == ViewerBackdropKind.Image;
            var color = ToColor(value.Rgb);
            ColorSwatch.Background = new SolidColorBrush(color);
            ColorPickerControl.Color = color;
            SetHexText(ViewerBackdrop.ToHex(value.Rgb));
            RuntimeLocalization.Set(
                ColorButton, AutomationProperties.NameProperty, "ViewerBackdrop_ColorButtonName",
                ViewerBackdrop.ToHex(value.Rgb));
            if (value.ImageFileName is null)
            {
                RuntimeLocalization.SetText(ImageNameText, "ViewerBackdrop_NoImage");
            }
            else
            {
                RuntimeLocalization.SetRaw(ImageNameText, TextBlock.TextProperty, value.ImageName ?? string.Empty);
            }
        }
        finally
        {
            _showing = false;
        }

        ShowProblem();
    }

    /// <summary>The warning bar: open only while the image kind shows the navy, with one sentence for why.</summary>
    private void ShowProblem()
    {
        var key = ViewerBackdropState.Problem switch
        {
            ViewerBackdropImageProblem.None => null,
            ViewerBackdropImageProblem.TooLarge => "ViewerBackdrop_ProblemTooLarge",
            ViewerBackdropImageProblem.DrawFailed => "ViewerBackdrop_ProblemDrawFailed",
            _ => "ViewerBackdrop_ProblemUnreadable"
        };
        ShowMessage(key);
    }

    private void ShowMessage(string? key)
    {
        if (key is null)
        {
            ProblemBar.IsOpen = false;
            return;
        }

        RuntimeLocalization.Set(ProblemBar, InfoBar.MessageProperty, key);
        ProblemBar.IsOpen = true;
    }

    private void KindRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (_showing || _picking)
        {
            return;
        }

        var current = _store!.Current;
        if (ReferenceEquals(sender, NavyRadio))
        {
            Save(current with { Kind = ViewerBackdropKind.Navy });
        }
        else if (ReferenceEquals(sender, ColorRadio))
        {
            Save(current with { Kind = ViewerBackdropKind.Color });
        }
        else if (current.ImageFileName is null)
        {
            // The image kind needs an image first: the picker opens, and a cancel shows the stored kind again.
            _ = ChooseImageAsync();
        }
        else
        {
            Save(current with { Kind = ViewerBackdropKind.Image });
        }
    }

    private void ColorFlyout_Closed(object sender, object e)
    {
        var picked = ColorPickerControl.Color;
        var rgb = ((uint)picked.R << 16) | ((uint)picked.G << 8) | picked.B;
        // Opening the picker and closing it without a change changes nothing.
        if (rgb != _store!.Current.Rgb)
        {
            SaveColor(rgb);
        }
    }

    /// <summary>
    ///     A typed or pasted color (fix list M1): WinUI raises this AFTER the code that set the text returned, so
    ///     the card's own text arrives here too; ViewerBackdrop.ShouldSaveTypedColor ignores it, the stored color typed
    ///     again and any partial text. A valid value clears the refusal line.
    /// </summary>
    private void HexBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_showing)
        {
            return;
        }

        // The refusal line clears on the next valid value the person enters (not on the card's own text).
        if (!string.Equals(HexBox.Text, _programmaticHex, StringComparison.Ordinal) &&
            ViewerBackdrop.TryParseHex(HexBox.Text, out _))
        {
            ShowProblem();
        }

        if (ViewerBackdrop.ShouldSaveTypedColor(HexBox.Text, _store!.Current.Rgb, _programmaticHex, out var rgb))
        {
            SaveColor(rgb);
        }
    }

    private void HexBox_LostFocus(object sender, RoutedEventArgs e)
    {
        // A value that is not six digits is not taken: one line says so (fix list S4), the stored color comes back.
        if (!string.Equals(HexBox.Text, _programmaticHex, StringComparison.Ordinal) &&
            !ViewerBackdrop.TryParseHex(HexBox.Text, out _))
        {
            ShowMessage("ViewerBackdrop_HexRefused");
        }

        SetHexText(ViewerBackdrop.ToHex(_store!.Current.Rgb));
    }

    /// <summary>Puts a text into the hex box and remembers it: its late TextChanged is not typing.</summary>
    private void SetHexText(string text)
    {
        _programmaticHex = text;
        _showing = true;
        try
        {
            HexBox.Text = text;
        }
        finally
        {
            _showing = false;
        }
    }

    private void ChooseImageButton_Click(object sender, RoutedEventArgs e)
    {
        _ = ChooseImageAsync();
    }

    private void SaveColor(uint rgb)
    {
        var current = _store!.Current;
        if (current.Kind == ViewerBackdropKind.Color && current.Rgb == rgb)
        {
            return;
        }

        Save(current with { Kind = ViewerBackdropKind.Color, Rgb = rgb });
        Show();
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
                ShowMessage(problem == ViewerBackdropImageProblem.TooLarge
                    ? "ViewerBackdrop_ChosenTooLarge"
                    : "ViewerBackdrop_ChosenUnreadable");
                return;
            }

            var name = file.Name.Length > ViewerBackdropSettingsStore.MaxImageNameLength
                ? file.Name[..ViewerBackdropSettingsStore.MaxImageNameLength]
                : file.Name;
            var chosen = _store!.Current with
            {
                Kind = ViewerBackdropKind.Image,
                ImageFileName = storedName,
                ImageName = name
            };
            var save = _store.SaveAsync(chosen);
            _lastSave = FinishImageSaveAsync(save, storedName);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            Logger.Instance.Warn("[Settings] Viewer background: choosing an image failed: {0}", error.Message);
            ShowMessage("ViewerBackdrop_ChosenUnreadable");
        }
        finally
        {
            _picking = false;
            if (!_retired)
            {
                Show();
            }
        }
    }

    /// <summary>Saves; the previews follow at once (the store raises its change before it writes).</summary>
    private void Save(ViewerBackdrop value)
    {
        _lastSave = ReportSaveAsync(_store!.SaveAsync(value));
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
