using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace BethesdaMultitool;

/// <summary>Shows the speaker above the full-width audio transport and keeps source details available.</summary>
public sealed partial class DialogueAudioControl
{
    private Core.EsmView.Dialogue.DialogueSpeakerCard? _card;
    private bool _folded;
    private readonly Border _portraitFrame = new() { Height = 320 };
    private readonly Grid _playbackSlot = new();
    private readonly TextBlock _portraitReason = new() { HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _audioReason = new() { HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Top, TextWrapping = TextWrapping.Wrap };
    private readonly Expander _sourceDetails = new()
    {
        HorizontalAlignment = HorizontalAlignment.Stretch,
        HorizontalContentAlignment = HorizontalAlignment.Stretch
    };

    internal event EventHandler? PlaybackAvailabilityChanged;
    internal bool CanPlay => !_disposed && _nativeSession.Player is not null && _audioFailureGeneration != _generation;
    private string? _classicVoiceReason;
    private string _emptyPortraitKey = "DialogueAudio_NoPortrait";
    internal string PlaybackReasonKey => _audioFailureGeneration == _generation ? "DialogueAudio_RecordingFailed"
        : _classicVoiceReason ?? "DialogueAudio_NoRecording";
    internal bool IsPlaying => CanPlay && _nativeSession.Player?.PlaybackSession.PlaybackState ==
        Windows.Media.Playback.MediaPlaybackState.Playing;

    internal bool TogglePlayback()
    {
        if (!CanPlay) return false;
        if (IsPlaying) _nativeSession.Pause();
        else _nativeSession.Play();
        return true;
    }

    internal bool FocusPlayback() => CanPlay &&
        Microsoft.UI.Xaml.Input.FocusManager.FindFirstFocusableElement(_preview) is Control control &&
        control.Focus(FocusState.Keyboard);

    private void UpdateMediaAvailability()
    {
        if (_disposed) return;
        _audioReason.Visibility = CanPlay ? Visibility.Collapsed : Visibility.Visible;
        _preview.IsEnabled = CanPlay;
        // The native waveform collapses when no player is attached. Keep the transport's reserved top edge.
        _preview.Margin = CanPlay ? new Thickness(0) : new Thickness(0, _preview.AudioWaveform.Height, 0, 0);
        if (CanPlay)
        {
            RuntimeLocalization.SetRaw(_preview, AutomationProperties.HelpTextProperty, string.Empty);
            RuntimeLocalization.SetRaw(_preview.TransportControls, AutomationProperties.HelpTextProperty, string.Empty);
        }
        else
        {
            var key = PlaybackReasonKey;
            RuntimeLocalization.SetText(_audioReason, key);
            RuntimeLocalization.Set(_preview, AutomationProperties.HelpTextProperty, key);
            RuntimeLocalization.Set(_preview.TransportControls, AutomationProperties.HelpTextProperty, key);
        }
        PlaybackAvailabilityChanged?.Invoke(this, EventArgs.Empty);
    }

    private void UpdatePortraitReason()
    {
        _portraitReason.Visibility = _picturePresenter.View.Visibility == Visibility.Visible ||
            _speechHost.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
    }

    internal void SetSpeakerLayout(bool folded, bool stacked)
    {
        _folded = folded;
        _portraitFrame.Height = stacked ? 120 : 320;
        _preview.AudioWaveform.Height = stacked ? 22 : 128;
        _playbackSlot.Height = _preview.AudioWaveform.Height + 76;
        UpdateMediaAvailability();
        UpdateSpeechPresentation();
    }

    private Grid CreatePlaybackLayout()
    {
        InitializeSpeechControls();
        _preview.AudioWaveform.Height = 128;
        _playbackSlot.Height = 204;
        var body = new Grid { RowSpacing = 4 };
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition());
        var portrait = new Grid();
        _picturePresenter.View.ClearValue(HeightProperty);
        portrait.Children.Add(_picturePresenter.View);
        portrait.Children.Add(_speechHost);
        portrait.Children.Add(_portraitReason);
        _portraitFrame.Style = DialogueTreeRenderer.TextStyle("MultitoolCardBorderStyle");
        _portraitFrame.Padding = new Thickness(0);
        _portraitFrame.Child = portrait;
        AutomationProperties.SetAutomationId(_portraitFrame, "DialogueAudio.PortraitFrame");
        RuntimeLocalization.Set(_portraitReason, TextBlock.TextProperty, "DialogueAudio_NoPortrait");
        _picturePresenter.View.RegisterPropertyChangedCallback(VisibilityProperty, (_, _) => UpdatePortraitReason());
        _speechHost.RegisterPropertyChangedCallback(VisibilityProperty, (_, _) => UpdatePortraitReason());
        body.Children.Add(_portraitFrame);
        RuntimeLocalization.Set(_audioReason, TextBlock.TextProperty, "DialogueAudio_NoRecording");
        _playbackSlot.Children.Add(_preview);
        _playbackSlot.Children.Add(_audioReason);
        Grid.SetRow(_playbackSlot, 1);
        body.Children.Add(_playbackSlot);

        var details = new StackPanel { Spacing = 8 };
        details.Children.Add(_speakers);
        details.Children.Add(_identityText);
        details.Children.Add(_plugin);
        details.Children.Add(_voice);
        details.Children.Add(_resolve);
        details.Children.Add(_matches);
        InitializeSpeechHeadSettingsControls(details);
        details.Children.Add(_inspectLip);
        details.Children.Add(_status);
        details.Children.Add(_speechStatus);
        _sourceDetails.Content = details;
        AutomationProperties.SetAutomationId(_sourceDetails, "DialogueAudio.SourceDetails");
        RuntimeLocalization.Set(_sourceDetails, Expander.HeaderProperty, "DialogueAudio_SourceDetails");
        RuntimeLocalization.Set(_sourceDetails, AutomationProperties.NameProperty, "DialogueAudio_SourceDetails");

        var detailsScroller = new ScrollViewer { Content = _sourceDetails,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Grid.SetRow(detailsScroller, 2);
        body.Children.Add(detailsScroller);
        UpdatePortraitReason();
        UpdateMediaAvailability();
        return body;
    }

    /// <summary>Shows only fields supported by the selected route.</summary>
    private void SetClassicLineLayout(bool classic)
    {
        var pluginFields = classic ? Visibility.Collapsed : Visibility.Visible;
        _plugin.Visibility = pluginFields;
        _voice.Visibility = pluginFields;
        _resolve.Visibility = pluginFields;
        _matches.Visibility = pluginFields;
        _inspectLip.Visibility = pluginFields;
        _speakers.Visibility = pluginFields;
        _speechStatus.Visibility = pluginFields;
        _identityText.Visibility = classic ? Visibility.Collapsed : Visibility.Visible;
        _status.Visibility = Visibility.Visible;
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
