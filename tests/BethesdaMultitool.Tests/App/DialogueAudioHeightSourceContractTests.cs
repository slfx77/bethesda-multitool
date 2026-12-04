using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>WinUI wiring for selected speaker slots, compact controls and focus restoration.</summary>
public sealed class DialogueAudioHeightSourceContractTests
{
    [Fact]
    public void Portrait_voice_and_diagnostics_have_separate_slots()
    {
        var layout = SourceContract.ReadAppSource("DialogueAudioControl.Layout.cs");
        SourceContract.AssertOrderIgnoringWhitespace(layout, "portrait.Children.Add(_picturePresenter.View);",
            "portrait.Children.Add(_speechHost);", "portrait.Children.Add(_portraitReason);",
            "body.Children.Add(_portraitFrame);", "_playbackSlot.Children.Add(_preview);",
            "Grid.SetRow(_playbackSlot, 1);", "Grid.SetRow(detailsScroller, 2);");
        Assert.Contains("_preview.IsEnabled = CanPlay;", layout, StringComparison.Ordinal);
        Assert.DoesNotContain("StackedMaxHeight", layout, StringComparison.Ordinal);
    }

    [Fact]
    public void Compact_play_uses_the_existing_loaded_player()
    {
        var layout = SourceContract.ReadAppSource("SingleFileTab.DialogueLayout.cs");
        Assert.Contains("DialogueFullSpeaker.Height = strip ? 0 : double.NaN;", layout, StringComparison.Ordinal);
        Assert.DoesNotContain("DialogueFullSpeaker.Visibility =", layout, StringComparison.Ordinal);
        Assert.Contains("DialogueCompactPlay.IsEnabled = DialogueAudioPanel.CanPlay;", layout, StringComparison.Ordinal);
        Assert.Contains("DialogueAudioPanel.TogglePlayback()", layout, StringComparison.Ordinal);
        var xaml = SourceContract.ReadAppSource("SingleFileTab.xaml");
        Assert.Equal(2, xaml.Split("<local:DialogueAudioControl ", StringSplitOptions.None).Length);
    }

    /// <summary>A failed first bitmap retires its presenter and exposes its own status before voice preparation.</summary>
    [Fact]
    public void AClassicPortraitAndVoiceCanFailIndependently()
    {
        var control = SourceContract.ReadAppSource("DialogueAudioControl.cs");
        var line = SourceContract.Extract(control, "internal async Task ShowPictureLineAsync(",
            "internal async Task ShowResponseAsync(");
        var portrait = SourceContract.Extract(line, "_picturePresenter.Set(line.Picture, ReadPicturePosition);",
            "if (line.Voice.IsEmpty) return;");
        SourceContract.AssertOrderIgnoringWhitespace(portrait, "catch (Exception pictureError)", "_picturePresenter.Set(null);",
            "RuntimeLocalization.Set(_speechStatus,", "_speechStatus.Visibility = Visibility.Visible;", "ShowSourceDetails();");
        Assert.DoesNotContain("return;", portrait, StringComparison.Ordinal);
        var audio = SourceContract.Extract(line, "await _nativeSession.ReplaceAsync(", "finally");
        SourceContract.AssertOrderIgnoringWhitespace(audio, "catch (Exception error)", "RuntimeLocalization.SetRaw(_status,",
            "_status.Visibility = Visibility.Visible;", "ShowSourceDetails();");
        Assert.DoesNotContain("_picturePresenter.Set(", audio, StringComparison.Ordinal);
    }

    [Fact]
    public void ClassicMediaPublishesLocalizedChannelReasonsForTheCurrentRequest()
    {
        var viewer = SourceContract.ReadAppSource("SingleFileTab.DialogueViewer.cs");
        Assert.Contains("ShowPictureLineAsync(shown.PrepareAsync)", viewer, StringComparison.Ordinal);
        var control = SourceContract.ReadAppSource("DialogueAudioControl.cs");
        var line = SourceContract.Extract(control, "internal async Task ShowPictureLineAsync(", "private static void SetChannelDetails");
        SourceContract.AssertOrderIgnoringWhitespace(line, "await TrackMetadataAsync", "generation != _generation",
            "_classicVoiceReason = line.Recording.State.ReasonKey;", "RuntimeLocalization.SetText(_portraitReason, line.Visual.State.ReasonKey);",
            "SetChannelDetails(_status, line.Recording.State,", "SetChannelDetails(_speechStatus, line.Visual.State,",
            "UpdateMediaAvailability();", "_picturePresenter.Set(line.Picture,", "await _nativeSession.ReplaceAsync(");
        var compact = SourceContract.ReadAppSource("SingleFileTab.DialogueLayout.cs");
        Assert.Contains("DialogueCompactPlay, AutomationProperties.HelpTextProperty, DialogueAudioPanel.PlaybackReasonKey", compact,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Both_layouts_use_one_speaker_host_and_the_picker_spans_the_stacked_rows()
    {
        var layout = SourceContract.ReadAppSource("SingleFileTab.DialogueLayout.cs");
        SourceContract.AssertOrderIgnoringWhitespace(layout, "Grid.SetColumn(DialogueSpeechHost, _speakerOverlay ? 0 : beside ? 4 : 2);",
            "Grid.SetRow(DialogueSpeechHost, below && !_speakerOverlay ? 2 : 0);");
        var xaml = SourceContract.ReadAppSource("SingleFileTab.xaml");
        SourceContract.AssertContainsIgnoringWhitespace("x:Name=\"DialoguePickerRegion\" Grid.Column=\"0\" Grid.RowSpan=\"3\"", xaml);
        SourceContract.AssertOrderIgnoringWhitespace(xaml, "DialogueSpeakerHeading", "DialogueSpeakerTitle", "DialogueSpeakerRecord",
            "DialogueSpeechEmptyText", "DialogueAudioPanel", "DialogueCompactTitle", "DialogueCompactPlay", "DialogueCompactExpand");
    }

    [Fact]
    public void New_selection_retires_media_and_shows_its_heading_before_preparation()
    {
        var viewer = SourceContract.ReadAppSource("SingleFileTab.DialogueViewer.cs");
        SourceContract.AssertOrderIgnoringWhitespace(viewer, "ShowDialogueSpeakerSelection(selectedIndex);",
            "PreviewDialogueSelection(_selectedResponseNode?.Info);");
        var control = SourceContract.ReadAppSource("DialogueAudioControl.cs");
        SourceContract.AssertOrderIgnoringWhitespace(control, "_card = card;", "ResetMedia();",
            "Visibility = _card is null ? Visibility.Collapsed : Visibility.Visible;");
    }
}
