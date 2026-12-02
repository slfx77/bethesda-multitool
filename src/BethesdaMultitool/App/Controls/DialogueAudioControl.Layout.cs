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

    /// <summary>Arranges the existing controls without changing their owners, clocks or source selection.</summary>
    /// <returns>The bounded, keyboard-scrollable playback and details surface.</returns>
    private ScrollViewer CreatePlaybackLayout()
    {
        InitializeSpeechControls();
        var body = new StackPanel { Spacing = 8 };
        body.Children.Add(_picturePresenter.View);
        body.Children.Add(_speechHost);
        body.Children.Add(_preview);
        body.Children.Add(_speakers);

        var details = new StackPanel { Spacing = 8 };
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

        body.Children.Add(_sourceDetails);
        _playbackScroller.Content = body;
        return _playbackScroller;
    }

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

    /// <summary>Exposes required source corrections or errors without moving keyboard focus.</summary>
    private void ShowSourceDetails()
    {
        if (!_disposed)
        {
            _sourceDetails.IsExpanded = true;
        }
    }
}
