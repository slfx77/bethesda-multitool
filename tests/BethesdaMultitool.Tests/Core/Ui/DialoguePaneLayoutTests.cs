using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Ui;

/// <summary>
///     QUEST-DIALOGUE-UI P3-MINIMAL C.2 and C.3 with the fix pass's rulings: the Dialogue tab's picker | conversation |
///     speech columns by MODE (beside, below, absent). The content widths 1,840 and 1,286 are the design's estimates
///     for 1,920 and 1,366 windows with the navigation pane collapsed (ours; a look measures them).
/// </summary>
public sealed class DialoguePaneLayoutTests
{
    /// <summary>
    ///     The voice panel only for Morrowind, Oblivion, Fallout 3, New Vegas or Skyrim WITH a voice source (the
    ///     review's note: a memory dump or a plugin without its data has no empty column). Near miss: the game alone
    ///     deciding. Morrowind since MW-XBOX-VOICE (its voiced INFOs play; HEAD had no panel for it), Oblivion since
    ///     the speech lane's voice panel, Battlespire since BS-DIALOGUE-SPRITE (its talker's clips and voice), Fallout
    ///     Tactics since TAC-SPEAKER-PICTURE (a Windowed row's speaker portrait and voice). Control: Fallout 2, whose
    ///     conversations the tab does not voice, has none.
    /// </summary>
    [Fact]
    public void Speech_needs_the_game_and_a_voice_source()
    {
        Assert.True(DialoguePaneLayout.HasSpeech(BethesdaGame.FalloutNewVegas, hasVoiceSource: true));
        Assert.True(DialoguePaneLayout.HasSpeech(BethesdaGame.Fallout3, hasVoiceSource: true));
        Assert.True(DialoguePaneLayout.HasSpeech(BethesdaGame.Skyrim, hasVoiceSource: true));
        Assert.False(DialoguePaneLayout.HasSpeech(BethesdaGame.FalloutNewVegas, hasVoiceSource: false));
        Assert.True(DialoguePaneLayout.HasSpeech(BethesdaGame.Oblivion, hasVoiceSource: true));
        Assert.False(DialoguePaneLayout.HasSpeech(BethesdaGame.Oblivion, hasVoiceSource: false));
        Assert.True(DialoguePaneLayout.HasSpeech(BethesdaGame.Morrowind, hasVoiceSource: true));
        Assert.False(DialoguePaneLayout.HasSpeech(BethesdaGame.Morrowind, hasVoiceSource: false));
        Assert.True(DialoguePaneLayout.HasSpeech(BethesdaGame.Redguard, hasVoiceSource: true));
        Assert.False(DialoguePaneLayout.HasSpeech(BethesdaGame.Redguard, hasVoiceSource: false));
        Assert.True(DialoguePaneLayout.HasSpeech(BethesdaGame.Battlespire, hasVoiceSource: true));
        Assert.False(DialoguePaneLayout.HasSpeech(BethesdaGame.Battlespire, hasVoiceSource: false));
        Assert.True(DialoguePaneLayout.HasSpeech(BethesdaGame.FalloutTactics, hasVoiceSource: true));
        Assert.False(DialoguePaneLayout.HasSpeech(BethesdaGame.FalloutTactics, hasVoiceSource: false));
        Assert.False(DialoguePaneLayout.HasSpeech(BethesdaGame.Fallout2, hasVoiceSource: true));
        Assert.False(DialoguePaneLayout.HasSpeech(null, hasVoiceSource: true));
    }

    /// <summary>
    ///     The mode: beside at both window sizes, under the conversation below 1,236 (340 + 8 + 520 + 8 + 360: the
    ///     picker keeps its 340 within a mode, look 27's L2), absent without speech. Near miss: the 1,176 threshold of
    ///     the 280 picker, which squeezes the conversation to 460 once the picker is 340.
    /// </summary>
    [Fact]
    public void The_mode_follows_the_width_and_the_speech()
    {
        Assert.Equal(DialogueSpeechMode.Beside, DialoguePaneLayout.Mode(1840, hasContent: true));
        Assert.Equal(DialogueSpeechMode.Beside, DialoguePaneLayout.Mode(1286, hasContent: true));
        Assert.Equal(DialogueSpeechMode.Beside, DialoguePaneLayout.Mode(1236, hasContent: true));
        Assert.Equal(DialogueSpeechMode.Below, DialoguePaneLayout.Mode(1235, hasContent: true));
        Assert.Equal(DialogueSpeechMode.Absent, DialoguePaneLayout.Mode(1840, hasContent: false));
        Assert.Equal(1236, DialoguePaneLayout.SpeechBesideMinimum);
    }

    [Theory]
    [InlineData(1920, true, 450, 560, 450, 560)]
    [InlineData(1240, true, 450, 560, 280, 424)]
    [InlineData(1200, false, 340, 560, 340, 0)]
    [InlineData(1236, true, 340, 360, 340, 360)]
    [InlineData(868, false, 450, 560, 340, 0)]
    [InlineData(808, false, 450, 560, 280, 0)]
    public void Fit_preserves_the_transcript_and_reduces_the_picker_first(double width, bool beside,
        double requestedPicker, double requestedSpeaker, double picker, double speaker)
    {
        Assert.Equal((picker, speaker), DialoguePaneLayout.FitWidths(width, beside, requestedPicker, requestedSpeaker));
    }

    [Theory]
    [InlineData(0, 0.4, 0, 0)]
    [InlineData(32, 0.4, 32, 0)]
    [InlineData(284, 0.4, 48, 0)]
    [InlineData(347, 0.4, 48, 0)]
    [InlineData(348, 0.4, 140, 8)]
    [InlineData(384, 0.4, 153.6, 8)]
    [InlineData(384, 0.9, 176, 8)]
    [InlineData(700, 0.4, 280, 8)]
    [InlineData(700, 0.05, 140, 8)]
    [InlineData(700, 0.9, 420, 8)]
    public void Stacked_host_reserves_transcript_height(double height, double fraction, double speaker, double splitter)
    {
        var result = DialoguePaneLayout.Stack(height, fraction);
        Assert.Equal(speaker, result.Speaker, 8);
        Assert.Equal(splitter, result.Splitter);
    }

    [Fact]
    public void The_transcript_minimum_survives_a_resize_with_dragged_columns()
    {
        for (var width = 808; width <= 2560; width++)
        {
            var beside = DialoguePaneLayout.Mode(width, true) == DialogueSpeechMode.Beside;
            var columns = DialoguePaneLayout.FitWidths(width, beside, beside ? 450 : 340, 560);
            Assert.True(width - columns.Picker - columns.Speaker - (beside ? 16 : 8) >= 520);
            if (width == 1920) Assert.Equal((450d, 560d), columns);
        }
    }
}
