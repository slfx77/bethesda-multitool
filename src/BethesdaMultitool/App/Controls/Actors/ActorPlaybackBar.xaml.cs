using BethesdaMultitool.Core.Actors.Preview;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace BethesdaMultitool;

/// <summary>
///     The Actors view's playback bar (see the XAML). It holds no playback state: every control reads the attached
///     <see cref="IActorPlaybackModel" /> on its <see cref="IActorPlaybackModel.Changed" /> event, and every user action
///     calls the model, which raises the event again. Writes made while the bar copies the model into its controls are
///     not handed back to it.
/// </summary>
public sealed partial class ActorPlaybackBar : UserControl
{
    private const string PlayGlyph = "\uE768";
    private const string PauseGlyph = "\uE769";
    private IActorPlaybackModel? _model;
    private bool _synchronizing;

    /// <summary>Creates the bar with nothing attached.</summary>
    public ActorPlaybackBar()
    {
        InitializeComponent();
        Loaded += (_, _) => Synchronize();
    }

    /// <summary>Attaches a model (or none), detaching the previous one.</summary>
    /// <param name="model">The model, or null.</param>
    internal void Attach(IActorPlaybackModel? model)
    {
        if (ReferenceEquals(model, _model))
        {
            return;
        }

        if (_model is not null)
        {
            _model.Changed -= Model_Changed;
        }

        _model = model;
        if (model is not null)
        {
            model.Changed += Model_Changed;
        }

        Synchronize();
    }

    private void Model_Changed(object? sender, EventArgs e)
    {
        if (ReferenceEquals(sender, _model))
        {
            Synchronize();
        }
    }

    /// <summary>Copies the model into the controls.</summary>
    private void Synchronize()
    {
        var model = _model;
        _synchronizing = true;
        try
        {
            var clips = model?.ClipLabels ?? [];
            if (!ItemsMatch(ClipComboBox, clips))
            {
                ClipComboBox.ItemsSource = clips.ToArray();
            }

            ClipComboBox.SelectedIndex = model?.SelectedClip ?? -1;
            ClipComboBox.IsEnabled = clips.Count > 0;

            var directions = model?.DirectionLabels ?? [];
            DirectionPanel.Visibility = directions.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (!ItemsMatch(DirectionComboBox, directions))
            {
                DirectionComboBox.ItemsSource = directions.ToArray();
            }

            DirectionComboBox.SelectedIndex = directions.Count > 0 ? model!.SelectedDirection : -1;
            TurnLeftButton.IsEnabled = directions.Count > 1;
            TurnRightButton.IsEnabled = directions.Count > 1;

            var count = model?.FrameCount ?? 0;
            var playing = model?.IsPlaying == true;
            PlayPauseButton.IsEnabled = model?.CanPlay == true;
            PlayPauseIcon.Glyph = playing ? PauseGlyph : PlayGlyph;
            AutomationProperties.SetName(PlayPauseButton,
                Strings.Get(playing ? "Viewer_PauseAnimation" : "Viewer_PlayAnimation"));
            LoopButton.IsEnabled = PlayPauseButton.IsEnabled;
            LoopButton.IsChecked = model?.IsLooping ?? true;
            StepBackButton.IsEnabled = count > 1;
            StepForwardButton.IsEnabled = count > 1;
            Timeline.IsEnabled = count > 1;
            Timeline.Maximum = Math.Max(count - 1, 1);
            Timeline.Value = model?.Frame ?? 0;

            if (count > 0)
            {
                var (frame, total) = (model!.Frame + 1, count);
                RuntimeLocalization.Bind(FrameText, TextBlock.TextProperty,
                    catalog => catalog.Format("Viewer_ActorFrame", frame, total));
            }
            else
            {
                RuntimeLocalization.SetRaw(FrameText, TextBlock.TextProperty, string.Empty);
            }

            SynchronizeStatus(model);
        }
        finally
        {
            _synchronizing = false;
        }
    }

    /// <summary>
    ///     The status line: the model's stated reason, else the shown frames' source and their rate in the Assets pane's
    ///     words (where it comes from), with the stored action frame when the file stores one above 0.
    /// </summary>
    private void SynchronizeStatus(IActorPlaybackModel? model)
    {
        if (model is null)
        {
            RuntimeLocalization.SetText(StatusText, "Viewer_NoAnimationLoaded");
            return;
        }

        if (model.Status is { } status)
        {
            RuntimeLocalization.SetRaw(StatusText, TextBlock.TextProperty, status);
            return;
        }

        if (model.Rate is not { } rate || model.Source is not { } source)
        {
            RuntimeLocalization.SetText(StatusText, "Viewer_ActorClipLoading");
            return;
        }

        var action = model.ActionFrame;
        RuntimeLocalization.Bind(StatusText, TextBlock.TextProperty, catalog => action is > 0
            ? catalog.Format("Viewer_ActorStatusAction", source, SpritePlaybackText.RateWords(catalog, rate), action)
            : catalog.Format("Viewer_ActorStatus", source, SpritePlaybackText.RateWords(catalog, rate)));
    }

    private void ClipComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_synchronizing && ClipComboBox.SelectedIndex >= 0)
        {
            _model?.SelectClip(ClipComboBox.SelectedIndex);
        }
    }

    private void DirectionComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_synchronizing && DirectionComboBox.SelectedIndex >= 0)
        {
            _model?.SelectDirection(DirectionComboBox.SelectedIndex);
        }
    }

    private void TurnLeftButton_Click(object sender, RoutedEventArgs e) => _model?.Turn(-1);

    private void TurnRightButton_Click(object sender, RoutedEventArgs e) => _model?.Turn(1);

    private void PlayPauseButton_Click(object sender, RoutedEventArgs e)
    {
        if (_model is { } model)
        {
            model.SetPlaying(!model.IsPlaying);
        }
    }

    private void LoopButton_Changed(object sender, RoutedEventArgs e)
    {
        if (!_synchronizing)
        {
            _model?.SetLooping(LoopButton.IsChecked == true);
        }
    }

    private void StepBackButton_Click(object sender, RoutedEventArgs e) => _model?.Step(-1);

    private void StepForwardButton_Click(object sender, RoutedEventArgs e) => _model?.Step(1);

    private void Timeline_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (!_synchronizing)
        {
            _model?.Seek((int)Math.Round(e.NewValue));
        }
    }

    private static bool ItemsMatch(ComboBox comboBox, IReadOnlyList<string> labels)
    {
        if (comboBox.Items.Count != labels.Count)
        {
            return false;
        }

        for (var index = 0; index < labels.Count; index++)
        {
            if (!string.Equals(comboBox.Items[index]?.ToString(), labels[index], StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }
}
