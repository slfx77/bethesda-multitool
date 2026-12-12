using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     The dialogue audio surface is bounded by its host where the host has a height of its own, where it cannot run
///     headless (App/** is compiled by no test). Look 90 of November 24 (Oblivion, MS14ReturnHome): beside the
///     conversation, the speech pane had the tab's height, yet the surface's ScrollViewer kept a fixed MaxHeight of
///     440, and the expanded source details were cut off at their third row (Voice type). The 440 DIP came with the
///     stacked strip under the conversation, whose Auto row is sized to its content and so bounds nothing.
/// </summary>
public sealed class DialogueAudioHeightSourceContractTests
{
    /// <summary>
    ///     The surface keeps one ScrollViewer whose bound the host sets: none beside the conversation, 440 DIP under
    ///     it. Near miss: the literal MaxHeight = 440 left on the ScrollViewer the layout returns.
    /// </summary>
    [Fact]
    public void TheSurfacesBoundIsTheHostsChoice()
    {
        var layout = SourceContract.ReadAppSource("DialogueAudioControl.Layout.cs");
        SourceContract.AssertContainsIgnoringWhitespace("internal const double StackedMaxHeight = 440;", layout);
        Assert.DoesNotContain("MaxHeight = 440,", layout, StringComparison.Ordinal);
        SourceContract.AssertContainsIgnoringWhitespace(
            "private readonly ScrollViewer _playbackScroller = new() { MaxHeight = StackedMaxHeight,", layout);

        var create = SourceContract.Extract(layout, "private ScrollViewer CreatePlaybackLayout()",
            "private void ShowSourceDetails(");
        SourceContract.AssertOrderIgnoringWhitespace(create, "body.Children.Add(_speechHost);",
            "body.Children.Add(_preview);", "body.Children.Add(_sourceDetails);",
            "_playbackScroller.Content = body;", "return _playbackScroller;");

        var bound = SourceContract.Extract(layout, "internal void SetHostBoundsHeight(bool hostBoundsHeight)",
            "private void ShowSourceDetails(");
        SourceContract.AssertContainsIgnoringWhitespace(
            "_playbackScroller.MaxHeight = hostBoundsHeight ? double.PositiveInfinity : StackedMaxHeight;", bound);
    }

    /// <summary>
    ///     The classic expander takes its top anchor before loading and releases it on every response reset, and each
    ///     route names its voice source, so the fields shown are those of Core's table (DialogueAudioFieldsTests) and
    ///     no route hides or empties a field by itself. Near miss: the Morrowind route left on the plugin layout, with
    ///     an empty Original plugin and Voice type (both replaced by the Plugins list on 2026-12-08). A plugin voice
    ///     line's box fills its pane by an explicit Stretch. Near miss: the value cleared, which restores the stock
    ///     Expander style's Center, so a maximized window showed the box mid-pane (look of 2026-12-09).
    /// </summary>
    [Fact]
    public void TheClassicAnchorFollowsTheSelectedLine()
    {
        var control = SourceContract.ReadAppSource("DialogueAudioControl.cs");
        var reset = SourceContract.Extract(control, "internal void ResetResponse()", "internal async Task ShowPictureLineAsync(");
        SourceContract.AssertContainsIgnoringWhitespace("SetLineLayout(Core.Ui.DialogueVoiceSource.PluginVoiceFile);", reset);
        var picture = SourceContract.Extract(control, "internal async Task ShowPictureLineAsync(", "internal async Task ShowResponseAsync(");
        SourceContract.AssertOrderIgnoringWhitespace(picture, "ResetResponse();",
            "SetLineLayout(Core.Ui.DialogueVoiceSource.ClassicLine);", "await TrackMetadataAsync(() => load(request.Token))");
        var stored = SourceContract.Extract(control, "internal async Task ShowVoiceLineAsync(string storedPath)",
            "var generation = _generation;");
        SourceContract.AssertOrderIgnoringWhitespace(stored, "ResetResponse();",
            "SetLineLayout(Core.Ui.DialogueVoiceSource.StoredPath);");
        var layout = SourceContract.ReadAppSource("DialogueAudioControl.Layout.cs");
        var mode = SourceContract.Extract(layout, "private void SetLineLayout(Core.Ui.DialogueVoiceSource source)",
            "private void ShowSourceDetails(");
        SourceContract.AssertOrderIgnoringWhitespace(mode, "var fields = Core.Ui.DialogueAudioFields.For(source);",
            "if (fields.AnchoredTop)", "_expander.VerticalAlignment = VerticalAlignment.Top;",
            "else", "_expander.VerticalAlignment = VerticalAlignment.Stretch;",
            "var pluginLookup = ShownWhen(fields.PluginLookup);", "_plugins.View.Visibility = pluginLookup;",
            "_resolve.Visibility = pluginLookup;", "_speakers.Visibility = ShownWhen(fields.SpeakerChoice);");
        Assert.DoesNotContain("BethesdaGame.", mode, StringComparison.Ordinal);
        Assert.DoesNotContain("ClearValue(", mode, StringComparison.Ordinal);
        Assert.Equal(2, SourceContract.CountOccurrences(layout + control, "_expander.VerticalAlignment ="));
        // The box's content fills it, so a box that fills a maximized pane starts at its top. Near miss: Control's
        // default Center content alignment, which the stock Expander style keeps (look of 2026-12-09).
        var expander = SourceContract.Extract(control, "_expander = new Expander", "};");
        SourceContract.AssertContainsIgnoringWhitespace("VerticalContentAlignment = VerticalAlignment.Stretch", expander);
    }

    /// <summary>
    ///     The waveform's place above the transport is held while the shared control collapses the waveform (no player
    ///     yet) and while it shows only its caption (the sound not yet decoded), so the transport stays put when the
    ///     waveform is drawn. Near miss: the transport moving down 82 px with the speaker picture (look of 2026-12-09).
    /// </summary>
    [Fact]
    public void TheWaveformPlaceIsHeldAboveTheTransport()
    {
        var layout = SourceContract.ReadAppSource("DialogueAudioControl.Layout.cs");
        SourceContract.AssertContainsIgnoringWhitespace("private const double WaveformPlace = 116;", layout);
        var create = SourceContract.Extract(layout, "private ScrollViewer CreatePlaybackLayout()", "var body =");
        SourceContract.AssertOrderIgnoringWhitespace(create, "_preview.AudioWaveform.MinHeight = WaveformPlace;",
            "_preview.AudioWaveform.RegisterPropertyChangedCallback(UIElement.VisibilityProperty,",
            "HoldWaveformPlace();");
        var hold = SourceContract.Extract(layout, "private void HoldWaveformPlace()", ";");
        SourceContract.AssertContainsIgnoringWhitespace(
            "_preview.AudioWaveform.Visibility == Visibility.Visible ? 0 : WaveformPlace", hold + ";");
    }

    /// <summary>A failed first bitmap retires its presenter and exposes its own status before voice preparation.</summary>
    [Fact]
    public void AClassicPortraitAndVoiceCanFailIndependently()
    {
        var control = SourceContract.ReadAppSource("DialogueAudioControl.cs");
        var line = SourceContract.Extract(control, "internal async Task ShowPictureLineAsync(",
            "internal async Task ShowResponseAsync(");
        SourceContract.AssertOrderIgnoringWhitespace(line,
            "SetClassicMediaStatus(_classicVoiceStatus, UnavailableReason(line.Recording.State));",
            "SetClassicMediaStatus(_classicPictureStatus, UnavailableReason(line.Visual.State));",
            "SetClassicMediaDetails(_status, line.Recording.State,", "SetClassicMediaDetails(_speechStatus, line.Visual.State,");
        var portrait = SourceContract.Extract(line, "_picturePresenter.Set(line.Picture, ReadPicturePosition);",
            "if (line.Voice.IsEmpty || line.VoiceName is not { } voiceName) return;");
        SourceContract.AssertOrderIgnoringWhitespace(portrait, "catch (Exception pictureError)", "_picturePresenter.Set(null);",
            "SetClassicMediaStatus(_classicPictureStatus, pictureFailure.ReasonKey);",
            "SetClassicMediaDetails(_speechStatus, pictureFailure,", "ShowSourceDetails();");
        Assert.DoesNotContain("return;", portrait, StringComparison.Ordinal);
        var audio = SourceContract.Extract(line, "await _nativeSession.ReplaceAsync(", "finally");
        SourceContract.AssertOrderIgnoringWhitespace(audio, "catch (Exception error)",
            "SetClassicMediaStatus(_classicVoiceStatus,", "RuntimeLocalization.SetRaw(_status,",
            "_status.Visibility = Visibility.Visible;", "ShowSourceDetails();");
        Assert.DoesNotContain("_picturePresenter.Set(", audio, StringComparison.Ordinal);
        var playerFailure = SourceContract.Extract(control, "private void Player_Failed(", "public void Dispose()");
        SourceContract.AssertOrderIgnoringWhitespace(playerFailure,
            "if (_voiceSource == Core.Ui.DialogueVoiceSource.ClassicLine)",
            "SetClassicMediaStatus(_classicVoiceStatus,", "else", "ReleaseSpeechPicture();");

        var layout = SourceContract.ReadAppSource("DialogueAudioControl.Layout.cs");
        SourceContract.AssertOrderIgnoringWhitespace(layout, "body.Children.Add(_classicVoiceStatus);",
            "body.Children.Add(_classicPictureStatus);", "body.Children.Add(_preview);", "body.Children.Add(_sourceDetails);");
    }

    /// <summary>
    ///     The tab sets the bound whenever it moves the speech host: beside the conversation (row 0, a star row) the
    ///     pane bounds the surface; under it (row 1, an Auto row) the surface keeps its own.
    /// </summary>
    [Fact]
    public void TheTabSetsTheBoundWithTheSpeechHostsPlace()
    {
        var viewer = SourceContract.ReadAppSource("SingleFileTab.DialogueViewer.cs");
        var apply = SourceContract.Extract(viewer, "private void ApplyDialoguePaneLayout()",
            "private void UpdateDialogueSpeechHost()");
        SourceContract.AssertOrderIgnoringWhitespace(apply,
            "var beside = columns.SpeechBeside;",
            "Grid.SetRow(DialogueSpeechHost, columns.SpeechBeside ? 0 : 1);",
            "DialogueAudioPanel.SetHostBoundsHeight(beside);",
            "UpdateDialogueSpeechHost();");

        var xaml = SourceContract.ReadAppSource("SingleFileTab.xaml");
        var rows = SourceContract.Extract(xaml, "<Grid x:Name=\"DialogueTabRoot\"", "</Grid.RowDefinitions>");
        SourceContract.AssertOrderIgnoringWhitespace(rows, "<RowDefinition Height=\"*\" />",
            "<RowDefinition Height=\"Auto\" />");
    }
}
