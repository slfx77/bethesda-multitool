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
    ///     The mode (owner, 2026-12-08, "beside"): beside at both window sizes and at the app's first window, whose tab
    ///     is about 1,186 at 100 percent scale (1,450 less two 8 px window frames, the open navigation pane's 224 and
    ///     Explore's two 12 px margins), under the conversation only below 1,116 (280 + 8 + 520 + 8 + 300: the picker
    ///     and the speech panel at their least widths), absent without speech. Near miss: the old 1,236
    ///     (340 + 8 + 520 + 8 + 360), which put the panel under the conversation in the first window.
    /// </summary>
    [Fact]
    public void The_mode_follows_the_width_and_the_speech()
    {
        Assert.Equal(DialogueSpeechMode.Beside, DialoguePaneLayout.Mode(1840, hasSpeech: true));
        Assert.Equal(DialogueSpeechMode.Beside, DialoguePaneLayout.Mode(1286, hasSpeech: true));
        Assert.Equal(DialogueSpeechMode.Beside, DialoguePaneLayout.Mode(1236, hasSpeech: true));
        Assert.Equal(DialogueSpeechMode.Beside, DialoguePaneLayout.Mode(1186, hasSpeech: true));
        Assert.Equal(DialogueSpeechMode.Beside, DialoguePaneLayout.Mode(1116, hasSpeech: true));
        Assert.Equal(DialogueSpeechMode.Below, DialoguePaneLayout.Mode(1115, hasSpeech: true));
        Assert.Equal(DialogueSpeechMode.Absent, DialoguePaneLayout.Mode(1840, hasSpeech: false));
        Assert.Equal(1116, DialoguePaneLayout.SpeechBesideMinimum);
        Assert.Equal(1236, DialoguePaneLayout.FullColumnsMinimum);
    }

    /// <summary>
    ///     The columns of each mode: beside, the picker and the speech column 340 and 360 from a tab of 1,236, 315 and
    ///     335 in the first window's 1,186 (the 50 px short shared, as each has 60 above its least width), 280 and
    ///     300 at 1,116, and the main column's minimum the picker's width, a splitter and the conversation's 520 (868,
    ///     843, 808: the speech splitter cannot squeeze the conversation, S1); below and absent, no speech column and
    ///     no minimum. Near misses: the full 340 and 360 at 1,186 (the conversation at 470), the picker alone giving up
    ///     the 50, and the picker's least width in the minimum (808 at 1,186, where the panel could then widen by 35
    ///     and cut the conversation to 485).
    /// </summary>
    [Fact]
    public void The_columns_of_each_mode()
    {
        Assert.Equal(new DialoguePaneColumns(DialogueSpeechMode.Beside, 340, 360, 868),
            DialoguePaneLayout.For(DialogueSpeechMode.Beside, 1840));
        Assert.Equal(new DialoguePaneColumns(DialogueSpeechMode.Beside, 340, 360, 868),
            DialoguePaneLayout.For(DialogueSpeechMode.Beside, 1236));
        Assert.Equal(new DialoguePaneColumns(DialogueSpeechMode.Beside, 315, 335, 843),
            DialoguePaneLayout.For(DialogueSpeechMode.Beside, 1186));
        Assert.Equal(new DialoguePaneColumns(DialogueSpeechMode.Beside, 280, 300, 808),
            DialoguePaneLayout.For(DialogueSpeechMode.Beside, 1116));
        Assert.Equal(new DialoguePaneColumns(DialogueSpeechMode.Below, 340, 0, 0),
            DialoguePaneLayout.For(DialogueSpeechMode.Below, 1000));
        Assert.Equal(new DialoguePaneColumns(DialogueSpeechMode.Absent, 340, 0, 0),
            DialoguePaneLayout.For(DialogueSpeechMode.Absent, 1840));
    }

    /// <summary>
    ///     At every width from 868 (picker, splitter, conversation minimum) to 2,560 the applied mode keeps every
    ///     minimum: the conversation at least 520; beside, the picker within 280 to 340 and the speech column within
    ///     300 to 360, the conversation exactly 520 wherever they are narrowed (1,116 to 1,236), and the main column's
    ///     minimum is the picker's width, a splitter and 520, which with a splitter and the speech column shown fits
    ///     the width (exactly, where they are narrowed, so the speech splitter cannot widen the panel there).
    /// </summary>
    [Fact]
    public void The_minimums_hold_at_every_width()
    {
        for (var width = 868; width <= 2560; width++)
        {
            var columns = DialoguePaneLayout.For(DialoguePaneLayout.Mode(width, hasSpeech: true), width);
            var conversation = width - columns.Picker - DialoguePaneLayout.SplitterWidth -
                               (columns.SpeechBeside ? DialoguePaneLayout.SplitterWidth + columns.Speech : 0);
            Assert.InRange(conversation, DialoguePaneLayout.ConversationMinimum - 1e-9, double.MaxValue);
            if (columns.SpeechBeside)
            {
                Assert.InRange(columns.Picker, DialoguePaneLayout.PickerMinimum, DialoguePaneLayout.PickerWidth);
                Assert.InRange(columns.Speech, DialoguePaneLayout.SpeechMinimum, DialoguePaneLayout.SpeechWidth);
                Assert.Equal(DialoguePaneLayout.MainMinimum(columns.Picker), columns.MainMinimum);
                var mainAndSpeech = columns.MainMinimum + DialoguePaneLayout.SplitterWidth + columns.Speech;
                Assert.InRange(mainAndSpeech, 0, width + 1e-9);
                if (width < DialoguePaneLayout.FullColumnsMinimum)
                {
                    Assert.Equal(DialoguePaneLayout.ConversationMinimum, conversation, 9);
                    Assert.Equal(width, mainAndSpeech, 9);
                }
            }
        }
    }

    /// <summary>
    ///     Fit: wanted widths that leave the conversation its 520 stay; else the excess comes off each in proportion
    ///     to its room above its least width, never past it. Near misses: an even split of a dragged 500 picker's
    ///     140 excess at 1,256 (70 each would take the speech column to 290, under its 300; by room the picker gives
    ///     up 110 and the speech column 30), and narrowing past the least widths at a width that is no longer beside.
    /// </summary>
    [Theory]
    [InlineData(340, 360, 1236, 340, 360)]
    [InlineData(340, 360, 1186, 315, 335)]
    [InlineData(340, 360, 1000, 280, 300)]
    [InlineData(500, 360, 1256, 390, 330)]
    [InlineData(280, 300, 1116, 280, 300)]
    public void Fit_narrows_by_each_columns_room(double picker, double speech, double contentWidth,
        double expectedPicker, double expectedSpeech)
    {
        var (fittedPicker, fittedSpeech) = DialoguePaneLayout.Fit(picker, speech, contentWidth);

        Assert.Equal(expectedPicker, fittedPicker, 9);
        Assert.Equal(expectedSpeech, fittedSpeech, 9);
    }

    /// <summary>
    ///     Within the beside mode the widths follow the tab's width from what a person did: entered at the first
    ///     window's 1,186, the picker and the speech panel show 315 and 335; widened to 1,840 they grow back to 340
    ///     and 360; a speech column dragged to 480 there is the wanted one and is kept at 1,840, and narrowed to 1,186
    ///     it and the picker give up the 170 excess by their room of 180 and 60 (speech 480 to 352.5, picker 340 to
    ///     297.5), and widened again the drag's 480 comes back. Near misses: a width change that resets a drag to 360,
    ///     and a narrowed column that stays narrow when the tab widens.
    /// </summary>
    [Fact]
    public void Beside_widths_follow_the_width_and_keep_a_drag()
    {
        var start = DialogueBesideWidths.Start(1186);
        Assert.Equal(new DialogueBesideWidths(340, 360, 315, 335), start);
        Assert.Equal(DialoguePaneLayout.For(DialogueSpeechMode.Beside, 1186).Picker, start.Picker);
        Assert.Equal(DialoguePaneLayout.For(DialogueSpeechMode.Beside, 1186).Speech, start.Speech);

        // Nothing dragged: the same width keeps the same widths; a wider tab gives back the layout's.
        Assert.Equal(start, start.At(1186, start.Picker, start.Speech));
        var wide = start.At(1840, start.Picker, start.Speech);
        Assert.Equal(new DialogueBesideWidths(340, 360, 340, 360), wide);

        // The speech splitter dragged to 480: kept while it fits, narrowed with the picker when it does not.
        var dragged = wide.At(1840, wide.Picker, 480);
        Assert.Equal(new DialogueBesideWidths(340, 480, 340, 480), dragged);
        var narrow = dragged.At(1186, dragged.Picker, dragged.Speech);
        Assert.Equal(340, narrow.WantedPicker);
        Assert.Equal(480, narrow.WantedSpeech);
        Assert.Equal(297.5, narrow.Picker, 9);
        Assert.Equal(352.5, narrow.Speech, 9);
        Assert.Equal(new DialogueBesideWidths(340, 480, 340, 480), narrow.At(1840, narrow.Picker, narrow.Speech));
    }

    /// <summary>
    ///     WinUI keeps a column's width as a 32-bit float, so the App reads back the fitted width rounded to a float;
    ///     that is still the width shown, not a drag. At 125 percent scale (tab widths in 0.8 steps) a tab narrowed
    ///     from 1,250 to 1,185.6 shows 314.8 and 334.8, read back as 314.79998779296875 and 334.79998779296875, and
    ///     widened to 1,186.4 and then 1,840 it gives back 340 and 360. At 100 percent a picker dragged to 400 at
    ///     1,840 and narrowed to the first window's 1,186 shows 326.67 and 323.33 (the 110 excess by rooms of 120 and
    ///     60), and widened again gives back the drag's 400 and the panel's 360. A drag of one physical pixel at 500
    ///     percent scale (0.2) is still a drag. Near miss: exact equality with the width read back, which took the
    ///     float for a drag and kept the columns at 314.8 and 334.8, and the picker at 326.67, for good.
    /// </summary>
    [Fact]
    public void Beside_widths_survive_a_float_read_back()
    {
        static double ReadBack(double width) => (float)width;

        var narrow = DialogueBesideWidths.Start(1250).At(1185.6, 340, 360);
        Assert.Equal(314.8, narrow.Picker, 9);
        Assert.Equal(334.8, narrow.Speech, 9);
        Assert.NotEqual(narrow.Picker, ReadBack(narrow.Picker));
        var next = narrow.At(1186.4, ReadBack(narrow.Picker), ReadBack(narrow.Speech));
        Assert.Equal(340, next.WantedPicker);
        Assert.Equal(360, next.WantedSpeech);
        Assert.Equal(315.2, next.Picker, 9);
        Assert.Equal(new DialogueBesideWidths(340, 360, 340, 360),
            next.At(1840, ReadBack(next.Picker), ReadBack(next.Speech)));

        var dragged = DialogueBesideWidths.Start(1840).At(1840, 400, 360);
        Assert.Equal(new DialogueBesideWidths(400, 360, 400, 360), dragged);
        var first = dragged.At(1186, ReadBack(dragged.Picker), ReadBack(dragged.Speech));
        Assert.Equal(980 / 3.0, first.Picker, 9);
        Assert.Equal(970 / 3.0, first.Speech, 9);
        Assert.Equal(new DialogueBesideWidths(400, 360, 400, 360),
            first.At(1840, ReadBack(first.Picker), ReadBack(first.Speech)));

        Assert.Equal(340.2, DialogueBesideWidths.Start(1840).At(1840, 340.2, 360).WantedPicker);
        Assert.True(DialoguePaneLayout.SameWidth(ReadBack(314.8), 314.8));
        Assert.False(DialoguePaneLayout.SameWidth(340.2, 340));
    }

    /// <summary>
    ///     The main column's least width beside the panel is the picker's width now, its splitter and the
    ///     conversation's 520: 868 at 340, 843 at the first window's 315, 808 at 280, and 908 for a picker dragged to
    ///     380. Near miss: the picker's least width in its place (808 whatever the picker), which let the speech
    ///     splitter cut the conversation by the picker's width over 280.
    /// </summary>
    [Theory]
    [InlineData(340, 868)]
    [InlineData(315, 843)]
    [InlineData(280, 808)]
    [InlineData(380, 908)]
    public void The_main_minimum_follows_the_picker(double picker, double expected)
    {
        Assert.Equal(expected, DialoguePaneLayout.MainMinimum(picker), 9);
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
