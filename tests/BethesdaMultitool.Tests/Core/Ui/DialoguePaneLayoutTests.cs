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
        Assert.Equal(DialogueSpeechMode.Beside, DialoguePaneLayout.Mode(1840, hasSpeech: true));
        Assert.Equal(DialogueSpeechMode.Beside, DialoguePaneLayout.Mode(1286, hasSpeech: true));
        Assert.Equal(DialogueSpeechMode.Beside, DialoguePaneLayout.Mode(1236, hasSpeech: true));
        Assert.Equal(DialogueSpeechMode.Below, DialoguePaneLayout.Mode(1235, hasSpeech: true));
        Assert.Equal(DialogueSpeechMode.Absent, DialoguePaneLayout.Mode(1840, hasSpeech: false));
        Assert.Equal(1236, DialoguePaneLayout.SpeechBesideMinimum);
    }

    /// <summary>
    ///     The columns of each mode: beside, the picker 340, the speech column 360 and the main column's minimum 808
    ///     (picker minimum, splitter and conversation minimum: the speech splitter cannot squeeze the conversation,
    ///     S1); below and absent, no speech column and no minimum. Near miss: no minimum on the main column.
    /// </summary>
    [Fact]
    public void The_columns_of_each_mode()
    {
        Assert.Equal(new DialoguePaneColumns(DialogueSpeechMode.Beside, 340, 360, 808),
            DialoguePaneLayout.For(DialogueSpeechMode.Beside));
        Assert.Equal(new DialoguePaneColumns(DialogueSpeechMode.Below, 340, 0, 0),
            DialoguePaneLayout.For(DialogueSpeechMode.Below));
        Assert.Equal(new DialoguePaneColumns(DialogueSpeechMode.Absent, 340, 0, 0),
            DialoguePaneLayout.For(DialogueSpeechMode.Absent));
    }

    /// <summary>
    ///     At every width from 868 (picker, splitter, conversation minimum) to 2,560 the applied mode keeps every
    ///     minimum: the default columns fit (picker 340, conversation at least 520, speech 360 when beside), and
    ///     beside, the main column's minimum plus a splitter and the speech column's least width fit too.
    /// </summary>
    [Fact]
    public void The_minimums_hold_at_every_width()
    {
        for (var width = 868; width <= 2560; width++)
        {
            var columns = DialoguePaneLayout.For(DialoguePaneLayout.Mode(width, hasSpeech: true));
            var conversation = width - columns.Picker - DialoguePaneLayout.SplitterWidth -
                               (columns.SpeechBeside ? DialoguePaneLayout.SplitterWidth + columns.Speech : 0);
            Assert.InRange(conversation, DialoguePaneLayout.ConversationMinimum, double.MaxValue);
            if (columns.SpeechBeside)
            {
                Assert.InRange(columns.MainMinimum + DialoguePaneLayout.SplitterWidth +
                               DialoguePaneLayout.SpeechMinimum, 0, width);
            }
        }
    }

    /// <summary>
    ///     CHOICES-STEPPER M5: the Choices list's height bound is seven rows of 40 epx times the text scale (280 at
    ///     100 percent), at most 40 percent of the conversation card, at least one row; past it the list scrolls.
    ///     Near misses: no one-row floor (20 on a 50 epx card), a 50 percent share (250 on a 500 epx card, 420 at a
    ///     scale of 1.5 on a 1,000 epx card), or a row height that ignores the text scale (280 at scale 2).
    /// </summary>
    [Theory]
    [InlineData(1000, 1, 280)]
    [InlineData(500, 1, 200)]
    [InlineData(50, 1, 40)]
    [InlineData(1000, 1.5, 400)]
    [InlineData(2000, 2, 560)]
    public void ChoicesMaxHeight(double cardHeight, double textScale, double expected)
    {
        Assert.Equal(expected, DialoguePaneLayout.ChoicesMaxHeight(cardHeight, textScale), 9);
    }
}
