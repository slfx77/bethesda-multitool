using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace BethesdaMultitool;

public sealed partial class SingleFileTab
{
    private DialogueSpeechMode _dialogueMode;
    private double _besidePicker = DialoguePaneLayout.PickerWidth;
    private double _belowPicker = DialoguePaneLayout.PickerWidth;
    private double _speakerWidth = DialoguePaneLayout.SpeechWidth;
    private readonly Windows.UI.ViewManagement.UISettings _dialogueTextScale = new();
    private double _speakerFraction = 0.4;
    private bool _applyingDialogueLayout;
    private bool _dialogueLayoutAttached;
    private bool _speakerOverlay;
    private bool _speakerFolded;
    private Control? _speakerReturnTarget;

    private void DialogueTabRoot_SizeChanged(object sender, SizeChangedEventArgs args) => ApplyDialoguePaneLayout();

    private void AttachDialogueLayout()
    {
        if (_dialogueLayoutAttached) return;
        _dialogueLayoutAttached = true;
        DialoguePickerColumn.RegisterPropertyChangedCallback(ColumnDefinition.WidthProperty, DialogueSplitterChanged);
        DialogueSpeechColumn.RegisterPropertyChangedCallback(ColumnDefinition.WidthProperty, DialogueSplitterChanged);
        DialogueSpeakerRow.RegisterPropertyChangedCallback(RowDefinition.HeightProperty, DialogueSplitterChanged);
        DialogueAudioPanel.RegisterPropertyChangedCallback(VisibilityProperty, (_, _) => UpdateDialogueSpeechHost());
        DialogueAudioPanel.PlaybackAvailabilityChanged += (_, _) => UpdateCompactPlayback();
        RuntimeLocalization.SetText(DialogueCompactTitle, "Dialogue_Speech_Empty.Text");
        UpdateCompactPlayback();
        Loaded += (_, _) =>
        {
            _dialogueTextScale.TextScaleFactorChanged -= DialogueTextScaleChanged;
            _dialogueTextScale.TextScaleFactorChanged += DialogueTextScaleChanged;
        };
        Unloaded += (_, _) => _dialogueTextScale.TextScaleFactorChanged -= DialogueTextScaleChanged;
        if (IsLoaded) _dialogueTextScale.TextScaleFactorChanged += DialogueTextScaleChanged;
    }

    private void DialogueTextScaleChanged(Windows.UI.ViewManagement.UISettings sender, object args) =>
        DispatcherQueue.TryEnqueue(ApplyDialoguePaneLayout);

    // Toolkit writes a pixel width/height for the non-star track, for pointer and keyboard drags alike.
    private void DialogueSplitterChanged(DependencyObject track, DependencyProperty property)
    {
        if (_applyingDialogueLayout || _dialogueMode == DialogueSpeechMode.Absent) return;
        if (track == DialoguePickerColumn && DialoguePickerColumn.Width.IsAbsolute)
        {
            if (_dialogueMode == DialogueSpeechMode.Beside) _besidePicker = DialoguePickerColumn.Width.Value;
            else _belowPicker = DialoguePickerColumn.Width.Value;
        }
        else if (track == DialogueSpeechColumn && _dialogueMode == DialogueSpeechMode.Beside &&
                 DialogueSpeechColumn.Width.IsAbsolute)
        {
            _speakerWidth = DialogueSpeechColumn.Width.Value;
        }
        else if (track == DialogueSpeakerRow && _dialogueMode == DialogueSpeechMode.Below &&
                 DialogueSpeakerRow.Height.IsAbsolute && DialogueHeight > 0)
        {
            _speakerFraction = DialogueSpeakerRow.Height.Value / DialogueHeight;
        }
        else return;
        ApplyDialoguePaneLayout();
    }

    private double DialogueHeight => Math.Max(0, DialogueTabRoot.ActualHeight - DialogueTabRoot.Padding.Top -
                                                 DialogueTabRoot.Padding.Bottom);

    private void ApplyDialoguePaneLayout()
    {
        if (DialogueAudioPanel is null || _applyingDialogueLayout) return;
        AttachDialogueLayout();
        _applyingDialogueLayout = true;
        try
        {
            var width = DialogueTabRoot.ActualWidth;
            _dialogueMode = DialoguePaneLayout.Mode(width, DialogueViewerContent.Visibility == Visibility.Visible);
            var beside = _dialogueMode == DialogueSpeechMode.Beside;
            var below = _dialogueMode == DialogueSpeechMode.Below;
            var (picker, speaker) = DialoguePaneLayout.FitWidths(width, beside,
                beside ? _besidePicker : _belowPicker, _speakerWidth);
            DialogueTranscriptColumn.MinWidth = beside ? DialoguePaneLayout.ConversationMinimum :
                Math.Clamp(width - picker - DialoguePaneLayout.SplitterWidth, 0, DialoguePaneLayout.ConversationMinimum);
            DialoguePickerColumn.Width = new GridLength(picker);
            DialogueSpeechColumn.MinWidth = beside ? DialoguePaneLayout.SpeechMinimum : 0;
            DialogueSpeechColumn.MaxWidth = beside ? DialoguePaneLayout.SpeechMaximum : double.PositiveInfinity;
            DialogueSpeechColumn.Width = new GridLength(speaker);
            DialogueSpeechSplitterColumn.Width = new GridLength(beside ? DialoguePaneLayout.SplitterWidth : 0);
            var (height, splitter) = below ? DialoguePaneLayout.Stack(DialogueHeight, _speakerFraction) : (0, 0);
            DialogueTranscriptRow.MinHeight = below && splitter > 0 ? 200 : 0;
            DialogueSpeakerRow.MinHeight = below && splitter > 0 ? 140 : 0;
            DialogueSpeakerRow.MaxHeight = below && splitter > 0 ? Math.Min(0.6 * DialogueHeight, DialogueHeight - 208) :
                double.PositiveInfinity;
            DialogueSpeakerRow.Height = new GridLength(height);
            DialogueSplitRow.Height = new GridLength(splitter);
            _speakerFolded = below && height < DialoguePaneLayout.CompactBodyMinimum * _dialogueTextScale.TextScaleFactor;
            var restore = _speakerOverlay && !_speakerFolded;
            if (!_speakerFolded) _speakerOverlay = false;
            var strip = _speakerFolded && !_speakerOverlay;
            Grid.SetColumn(DialogueSpeechHost, _speakerOverlay ? 0 : beside ? 4 : 2);
            Grid.SetColumnSpan(DialogueSpeechHost, _speakerOverlay ? 5 : 1);
            Grid.SetRow(DialogueSpeechHost, below && !_speakerOverlay ? 2 : 0);
            Grid.SetRowSpan(DialogueSpeechHost, _speakerOverlay ? 3 : 1);
            DialogueSpeechSplitter.Visibility = beside ? Visibility.Visible : Visibility.Collapsed;
            DialogueStackSplitter.Visibility = splitter > 0 && !_speakerOverlay ? Visibility.Visible : Visibility.Collapsed;
            DialoguePickerRegion.Visibility = DialogueTranscriptRegion.Visibility = DialoguePickerSplitter.Visibility =
                _speakerOverlay ? Visibility.Collapsed : Visibility.Visible;
            // NativeMediaSession.Play requires a visible ancestry, including while the compact button owns input.
            DialogueFullSpeaker.Height = strip ? 0 : double.NaN;
            DialogueFullSpeaker.Opacity = strip ? 0 : 1;
            DialogueFullSpeaker.IsEnabled = !strip;
            DialogueFullSpeaker.IsHitTestVisible = !strip;
            DialogueFullSpeaker.IsTabStop = !strip;
            DialogueCompactStrip.Visibility = strip ? Visibility.Visible : Visibility.Collapsed;
            DialogueOverlayClose.Visibility = _speakerOverlay ? Visibility.Visible : Visibility.Collapsed;
            var scrollSurface = _speakerOverlay || beside && DialogueHeight < 620 * _dialogueTextScale.TextScaleFactor;
            DialogueExpandedScroll.VerticalScrollMode = scrollSurface ? ScrollMode.Enabled : ScrollMode.Disabled;
            DialogueExpandedScroll.VerticalScrollBarVisibility = scrollSurface ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
            DialogueAudioPanel.SetSpeakerLayout(strip, below);
            UpdateDialogueSpeechHost();
            if (restore && _dialogueMode != DialogueSpeechMode.Absent) RestoreSpeakerFocus();
            if (_dialogueMode == DialogueSpeechMode.Absent) _speakerReturnTarget = null;
        }
        finally
        {
            _applyingDialogueLayout = false;
        }
    }

    private void UpdateDialogueSpeechHost()
    {
        DialogueSpeechHost.Visibility = _dialogueMode == DialogueSpeechMode.Absent ? Visibility.Collapsed : Visibility.Visible;
        DialogueSpeechEmptyText.Visibility = DialogueAudioPanel.Visibility == Visibility.Visible ?
            Visibility.Collapsed : Visibility.Visible;
    }

    private void UpdateCompactPlayback()
    {
        var label = DialogueAudioPanel.IsPlaying ? "Dialogue_SpeakerPause" : "Dialogue_SpeakerPlay";
        RuntimeLocalization.Set(DialogueCompactPlay, ContentControl.ContentProperty, label);
        RuntimeLocalization.Set(DialogueCompactPlay, AutomationProperties.NameProperty, label);
        DialogueCompactPlay.IsEnabled = DialogueAudioPanel.CanPlay;
        if (DialogueAudioPanel.CanPlay)
            RuntimeLocalization.SetRaw(DialogueCompactPlay, AutomationProperties.HelpTextProperty, string.Empty);
        else
            RuntimeLocalization.Set(DialogueCompactPlay, AutomationProperties.HelpTextProperty, DialogueAudioPanel.PlaybackReasonKey);
    }

    private static bool WithinDialogueRegion(DependencyObject? element, UIElement region)
    {
        for (; element is not null; element = VisualTreeHelper.GetParent(element))
            if (ReferenceEquals(element, region)) return true;
        return false;
    }

    private void FocusDialoguePicker()
    {
        if (DialoguePickerTree.SelectedNode is { } selected && DialoguePickerTree.ContainerFromNode(selected) is Control item &&
            item.Focus(FocusState.Keyboard)) return;
        DialogueSearchBox.Focus(FocusState.Keyboard);
    }

    private void FocusDialogueTranscript()
    {
        var row = DialogueConversationList.SelectedIndex >= 0 ?
            DialogueConversationList.ContainerFromIndex(DialogueConversationList.SelectedIndex) as Control : null;
        (row ?? DialogueConversationList).Focus(FocusState.Keyboard);
    }

    private void RestoreSpeakerFocus()
    {
        var target = _speakerReturnTarget;
        _speakerReturnTarget = null;
        if (target is not null && target.XamlRoot == XamlRoot && target.IsEnabled &&
            target.Visibility == Visibility.Visible && target.Focus(FocusState.Keyboard)) return;
        FocusDialogueTranscript();
    }

    private void FocusDialogueSpeaker(Control? origin)
    {
        if (_speakerFolded && !_speakerOverlay)
        {
            _speakerReturnTarget = origin;
            _speakerOverlay = true;
            ApplyDialoguePaneLayout();
        }
        if (DialogueAudioPanel.FocusPlayback()) return;
        if (FocusManager.FindFirstFocusableElement(DialogueFullSpeaker) is Control enabled &&
            enabled.Focus(FocusState.Keyboard)) return;
        DialogueFullSpeaker.Focus(FocusState.Programmatic);
    }

    private void CloseDialogueOverlay()
    {
        _speakerOverlay = false;
        ApplyDialoguePaneLayout();
        RestoreSpeakerFocus();
    }

    private void DialogueRegion_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        var focused = FocusManager.GetFocusedElement(XamlRoot) as DependencyObject;
        var reverse = sender.Modifiers.HasFlag(VirtualKeyModifiers.Shift);
        if (_speakerOverlay || WithinDialogueRegion(focused, DialogueSpeechHost))
        {
            if (_speakerOverlay)
            {
                // Region navigation leaves Speaker for its neighbour. Escape and Close return to the opener.
                _speakerReturnTarget = null;
                _speakerOverlay = false;
                ApplyDialoguePaneLayout();
            }
            if (reverse) FocusDialogueTranscript();
            else FocusDialoguePicker();
        }
        else if (WithinDialogueRegion(focused, DialoguePickerRegion))
        {
            if (reverse) FocusDialogueSpeaker(focused as Control);
            else FocusDialogueTranscript();
        }
        else if (reverse) FocusDialoguePicker();
        else FocusDialogueSpeaker(focused as Control);
        args.Handled = true;
    }

    private void DialoguePlayback_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args) =>
        args.Handled = DialogueAudioPanel.TogglePlayback();

    private void DialogueOverlayEscape_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (!_speakerOverlay) return;
        CloseDialogueOverlay();
        args.Handled = true;
    }

    private void DialogueCompactExpand_Click(object sender, RoutedEventArgs args) => FocusDialogueSpeaker(DialogueCompactExpand);
    private void DialogueCompactPlay_Click(object sender, RoutedEventArgs args) => DialogueAudioPanel.TogglePlayback();
    private void DialogueOverlayClose_Click(object sender, RoutedEventArgs args) => CloseDialogueOverlay();
}
