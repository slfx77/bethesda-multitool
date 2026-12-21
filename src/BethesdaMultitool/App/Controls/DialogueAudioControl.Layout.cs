using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace BethesdaMultitool;

/// <summary>Shows the speaker above the full-width audio transport and keeps source details available.</summary>
public sealed partial class DialogueAudioControl
{
    /// <summary>
    ///     The playback and details surface's height under the conversation, where the host row is sized to its content
    ///     and bounds nothing: the surface scrolls past this height there (<see cref="SetHostBoundsHeight" />).
    /// </summary>
    internal const double StackedMaxHeight = 440;

    /// <summary>
    ///     The shared waveform's height for a sound of one to three channels: its 96 DIP plot, 4 DIP spacing and one
    ///     caption line (116 DIP measured on the host, look of 2026-12-09).
    /// </summary>
    private const double WaveformPlace = 116;

    private readonly Expander _sourceDetails = new()
    {
        HorizontalAlignment = HorizontalAlignment.Stretch,
        HorizontalContentAlignment = HorizontalAlignment.Stretch
    };
    private readonly ScrollViewer _playbackScroller = new()
    {
        MaxHeight = StackedMaxHeight,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
    };
    private readonly TextBlock _classicVoiceStatus = new() { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
    private readonly TextBlock _classicPictureStatus = new() { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
    private readonly Grid _recordingRow = new() { ColumnSpacing = 8 };
    private Core.Ui.DialogueVoiceSource _voiceSource;

    /// <summary>Arranges the existing controls without changing their owners, clocks or source selection.</summary>
    /// <returns>The bounded, keyboard-scrollable playback and details surface.</returns>
    private ScrollViewer CreatePlaybackLayout()
    {
        InitializeSpeechControls();
        // The playback rows start at the Speaker preview row's left edge. The SDK's compact transport keeps 12 px
        // on each side (MediaTransportControlsMargin) and a least width of 296 (MediaTransportControlsMinWidth), so
        // in this panel it sat 12 px in and its Stop button was cut off at the right; the shared waveform insets
        // itself by the same 12 px to match it. The 12 px above and below stay: the audio strip's 72 px count them.
        _preview.TransportControls.Margin = new Thickness(0, 12, 0, 12);
        _preview.TransportControls.MinWidth = 0;
        _preview.AudioWaveform.Margin = new Thickness(-12, 0, -12, 0);
        // The waveform's place above the transport is held from the row's selection. The shared control collapses the
        // waveform until a player opens and then shows only its caption until the sound is decoded, so the transport
        // moved down twice, the second time by 82 px together with the speaker picture (look of 2026-12-09).
        _preview.AudioWaveform.MinHeight = WaveformPlace;
        _preview.AudioWaveform.RegisterPropertyChangedCallback(UIElement.VisibilityProperty,
            (_, _) => HoldWaveformPlace());
        HoldWaveformPlace();
        var body = new StackPanel { Spacing = 8 };
        AutomationProperties.SetAutomationId(_classicVoiceStatus, "DialogueAudio.ClassicVoiceStatus");
        AutomationProperties.SetAutomationId(_classicPictureStatus, "DialogueAudio.ClassicPictureStatus");
        body.Children.Add(_picturePresenter.View);
        body.Children.Add(_speechHost);
        body.Children.Add(_classicVoiceStatus);
        body.Children.Add(_classicPictureStatus);
        body.Children.Add(_preview);
        body.Children.Add(_speakers);

        // Source details: the Plugins list followed by the recording selector and refresh action (owner, 2026-12-08: the voice
        // types are the speaker's, the plugins are checked in a list of the load order, and the head-motion INI and
        // Inspect LIP tools are gone).
        var details = new StackPanel { Spacing = 8 };
        details.Children.Add(_identityText);
        details.Children.Add(_plugins.View);
        _recordingRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _recordingRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _recordingRow.Children.Add(_matches);
        Grid.SetColumn(_resolve, 1);
        _recordingRow.Children.Add(_resolve);
        details.Children.Add(_recordingRow);
        details.Children.Add(_selectionStatus);
        details.Children.Add(_missingRecording);
        details.Children.Add(_status);
        details.Children.Add(_speechStatus);
        _sourceDetails.Content = details;
        AutomationProperties.SetAutomationId(_sourceDetails, "DialogueAudio.SourceDetails");
        RuntimeLocalization.Set(_sourceDetails, Expander.HeaderProperty, "DialogueAudio_SourceDetails");
        RuntimeLocalization.Set(_sourceDetails, AutomationProperties.NameProperty, "DialogueAudio_SourceDetails");

        body.Children.Add(_sourceDetails);
        _playbackScroller.Content = body;
        return _playbackScroller;
    }

    /// <summary>Stands in for the waveform's height above the transport while the shared control has it collapsed.</summary>
    private void HoldWaveformPlace() => _preview.Margin = new Thickness(0,
        _preview.AudioWaveform.Visibility == Visibility.Visible ? 0 : WaveformPlace, 0, 0);

    /// <summary>
    ///     Bounds the surface's height only where its host does not. Beside the conversation the speech pane has the
    ///     tab's height and bounds the surface itself, and the fixed 440 DIP cut the expanded source details off at
    ///     their third row there (Oblivion's MS14ReturnHome, look 90 of November 24): every row shows now, and the
    ///     surface scrolls only past the pane's height. Under the conversation the host row is sized to its content, so
    ///     the 440 DIP stay.
    /// </summary>
    /// <param name="hostBoundsHeight">True beside the conversation, false under it.</param>
    internal void SetHostBoundsHeight(bool hostBoundsHeight)
    {
        _playbackScroller.MaxHeight = hostBoundsHeight ? double.PositiveInfinity : StackedMaxHeight;
    }

    /// <summary>
    ///     Shows the fields the line's voice source has, as Core's <see cref="Core.Ui.DialogueAudioFields" /> lists
    ///     them for every game, anchors a classic line's box at the top and lets a plugin voice line's box fill its
    ///     pane.
    /// </summary>
    /// <param name="source">How the selected line's voice is found.</param>
    private void SetLineLayout(Core.Ui.DialogueVoiceSource source)
    {
        _voiceSource = source;
        _classicVoiceStatus.Visibility = Visibility.Collapsed;
        _classicPictureStatus.Visibility = Visibility.Collapsed;
        var fields = Core.Ui.DialogueAudioFields.For(source);
        if (fields.AnchoredTop)
        {
            _expander.VerticalAlignment = VerticalAlignment.Top;
        }
        else
        {
            // Filling is Stretch, set here. Clearing the value restored the stock Expander style's Center, so in a
            // maximized window the box floated mid-pane (look of 2026-12-09 at 2560 x 1392: 228 px above, 227 below).
            _expander.VerticalAlignment = VerticalAlignment.Stretch;
        }

        var pluginLookup = ShownWhen(fields.PluginLookup);
        _plugins.View.Visibility = pluginLookup;
        _recordingRow.Visibility = pluginLookup;
        _resolve.Visibility = pluginLookup;
        _matches.Visibility = pluginLookup;
        _speakers.Visibility = ShownWhen(fields.SpeakerChoice);
        _speechStatus.Visibility = ShownWhen(fields.SpeechStatus);
        _identityText.Visibility = ShownWhen(fields.Identity);
        _status.Visibility = Visibility.Visible;
    }

    private static Visibility ShownWhen(bool shown)
    {
        return shown ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Exposes required source corrections or errors without moving keyboard focus.</summary>
    private void ShowSourceDetails()
    {
        if (!_disposed)
        {
            _sourceDetails.IsExpanded = true;
        }
    }
}
