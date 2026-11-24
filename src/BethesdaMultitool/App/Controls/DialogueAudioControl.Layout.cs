using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace BethesdaMultitool;

/// <summary>Keeps playback beside the actor while secondary source details remain available.</summary>
public sealed partial class DialogueAudioControl
{
    /// <summary>
    ///     The playback and details surface's height under the conversation, where the host row is sized to its content
    ///     and bounds nothing: the surface scrolls past this height there (<see cref="SetHostBoundsHeight" />).
    /// </summary>
    internal const double StackedMaxHeight = 440;

    private readonly Grid _playbackLayout = new() { RowSpacing = 8 };
    private readonly StackPanel _playbackControls = new() { Spacing = 8 };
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
    private long _speechVisibilityCallback;
    private bool _playbackSideBySide;

    /// <summary>Arranges the existing controls without changing their owners, clocks or source selection.</summary>
    /// <returns>The bounded, keyboard-scrollable playback and details surface.</returns>
    private ScrollViewer CreatePlaybackLayout()
    {
        InitializeSpeechControls(_playbackControls);
        _playbackControls.Children.Remove(_speechHost);
        _playbackControls.Children.Remove(_speechStatus);
        _playbackControls.Children.Insert(0, _preview);
        _playbackLayout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _playbackLayout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0) });
        _playbackLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _playbackLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _playbackLayout.Children.Add(_playbackControls);
        Grid.SetRow(_speechHost, 1);
        _speechHost.VerticalAlignment = VerticalAlignment.Top;
        _playbackLayout.Children.Add(_speechHost);
        _playbackLayout.SizeChanged += PlaybackLayout_SizeChanged;
        _speechVisibilityCallback = _speechHost.RegisterPropertyChangedCallback(VisibilityProperty,
            (_, _) => UpdatePlaybackLayout());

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

        var body = new StackPanel { Spacing = 8 };
        body.Children.Add(_playbackLayout);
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

    /// <summary>Reflows within the measured viewport rather than imposing a minimum pane width.</summary>
    private void PlaybackLayout_SizeChanged(object sender, SizeChangedEventArgs args) => UpdatePlaybackLayout();

    /// <summary>Uses two useful columns when available and a reachable stack in narrower panes.</summary>
    private void UpdatePlaybackLayout()
    {
        // Two 320-DIP regions plus their gap keep the existing portrait height and native transport useful.
        var sideBySide = _speechHost.Visibility == Visibility.Visible && _playbackLayout.ActualWidth >= 652;
        if (sideBySide == _playbackSideBySide)
        {
            return;
        }
        _playbackSideBySide = sideBySide;
        _playbackLayout.ColumnDefinitions[1].Width = sideBySide
            ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        _playbackLayout.ColumnSpacing = sideBySide ? 12 : 0;
        _playbackLayout.RowSpacing = sideBySide ? 0 : 8;
        Grid.SetColumn(_speechHost, sideBySide ? 1 : 0);
        Grid.SetRow(_speechHost, sideBySide ? 0 : 1);
    }

    /// <summary>Exposes required source corrections or errors without moving keyboard focus.</summary>
    private void ShowSourceDetails()
    {
        if (!_disposed)
        {
            _sourceDetails.IsExpanded = true;
        }
    }

    /// <summary>Removes only layout observers; the existing speech owner retires the actor surface.</summary>
    private void DetachPlaybackLayout()
    {
        _playbackLayout.SizeChanged -= PlaybackLayout_SizeChanged;
        _speechHost.UnregisterPropertyChangedCallback(VisibilityProperty, _speechVisibilityCallback);
    }
}
