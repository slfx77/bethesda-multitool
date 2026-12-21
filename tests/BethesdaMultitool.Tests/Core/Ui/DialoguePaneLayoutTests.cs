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

    /// <summary>Speech stays beside the conversation when all three minimum widths and both one-DIP dividers fit.</summary>
    [Fact]
    public void The_mode_follows_the_width_and_the_speech()
    {
        Assert.Equal(DialogueSpeechMode.Beside, DialoguePaneLayout.Mode(1840, hasSpeech: true));
        Assert.Equal(DialogueSpeechMode.Beside, DialoguePaneLayout.Mode(1286, hasSpeech: true));
        Assert.Equal(DialogueSpeechMode.Beside, DialoguePaneLayout.Mode(1222, hasSpeech: true));
        Assert.Equal(DialogueSpeechMode.Beside, DialoguePaneLayout.Mode(1186, hasSpeech: true));
        Assert.Equal(DialogueSpeechMode.Beside, DialoguePaneLayout.Mode(1102, hasSpeech: true));
        Assert.Equal(DialogueSpeechMode.Below, DialoguePaneLayout.Mode(1101, hasSpeech: true));
        Assert.Equal(DialogueSpeechMode.Absent, DialoguePaneLayout.Mode(1840, hasSpeech: false));
        Assert.Equal(1102, DialoguePaneLayout.SpeechBesideMinimum);
        Assert.Equal(1222, DialoguePaneLayout.FullColumnsMinimum);
    }

    /// <summary>The picker and speech pane share the shortfall while beside. The main column reserves the fitted picker, divider and conversation minimum.</summary>
    [Fact]
    public void The_columns_of_each_mode()
    {
        Assert.Equal(new DialoguePaneColumns(DialogueSpeechMode.Beside, 340, 360, 861),
            DialoguePaneLayout.For(DialogueSpeechMode.Beside, 1840));
        Assert.Equal(new DialoguePaneColumns(DialogueSpeechMode.Beside, 340, 360, 861),
            DialoguePaneLayout.For(DialogueSpeechMode.Beside, 1222));
        Assert.Equal(new DialoguePaneColumns(DialogueSpeechMode.Beside, 322, 342, 843),
            DialoguePaneLayout.For(DialogueSpeechMode.Beside, 1186));
        Assert.Equal(new DialoguePaneColumns(DialogueSpeechMode.Beside, 280, 300, 801),
            DialoguePaneLayout.For(DialogueSpeechMode.Beside, 1102));
        Assert.Equal(new DialoguePaneColumns(DialogueSpeechMode.Below, 340, 0, 0),
            DialoguePaneLayout.For(DialogueSpeechMode.Below, 1000));
        Assert.Equal(new DialoguePaneColumns(DialogueSpeechMode.Absent, 340, 0, 0),
            DialoguePaneLayout.For(DialogueSpeechMode.Absent, 1840));
    }

    [Fact]
    public void Lines_keeps_the_inspector_beside_at_snapped_width_and_compacts_below_its_minimum()
    {
        const double minimum = DialoguePaneLayout.LinesConversationMinimum;
        Assert.Equal(380, minimum);
        Assert.Equal(DialogueSpeechMode.Beside, DialoguePaneLayout.Mode(1040, true, minimum));
        Assert.Equal(DialogueSpeechMode.Beside, DialoguePaneLayout.Mode(962, true, minimum));
        Assert.Equal(DialogueSpeechMode.Below, DialoguePaneLayout.Mode(961, true, minimum));
        Assert.Equal(DialogueSpeechMode.Below, DialoguePaneLayout.Mode(853, true, minimum));
        Assert.Equal(DialogueSpeechMode.Below, DialoguePaneLayout.Mode(1040, true));
        Assert.Equal(new DialoguePaneColumns(DialogueSpeechMode.Beside, 319, 339, 700),
            DialoguePaneLayout.For(DialogueSpeechMode.Beside, 1040, minimum));
        Assert.Equal(new DialoguePaneColumns(DialogueSpeechMode.Beside, 280, 300, 661),
            DialoguePaneLayout.For(DialogueSpeechMode.Beside, 962, minimum));
        var dragged = DialogueBesideWidths.Start(1840, minimum).At(1840, 340, 480, minimum);
        var narrow = dragged.At(1040, dragged.Picker, dragged.Speech, minimum);
        Assert.Equal(480, narrow.WantedSpeech);
        Assert.Equal(dragged, narrow.At(1840, narrow.Picker, narrow.Speech, minimum));
    }

    /// <summary>At widths that fit the default picker and minimum conversation, each mode preserves its pane minimums.</summary>
    [Fact]
    public void The_minimums_hold_at_every_width()
    {
        for (var width = 861; width <= 2560; width++)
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

    /// <summary>Fitting shares the shortfall in proportion to each pane's available reduction and stops at its minimum.</summary>
    [Theory]
    [InlineData(340, 360, 1222, 340, 360)]
    [InlineData(340, 360, 1186, 322, 342)]
    [InlineData(340, 360, 1000, 280, 300)]
    [InlineData(500, 360, 1256, 401, 333)]
    [InlineData(280, 300, 1102, 280, 300)]
    public void Fit_narrows_by_each_columns_room(double picker, double speech, double contentWidth,
        double expectedPicker, double expectedSpeech)
    {
        var (fittedPicker, fittedSpeech) = DialoguePaneLayout.Fit(picker, speech, contentWidth);

        Assert.Equal(expectedPicker, fittedPicker, 9);
        Assert.Equal(expectedSpeech, fittedSpeech, 9);
    }

    /// <summary>A dragged speech width survives a temporary reduction and is restored when it fits again.</summary>
    [Fact]
    public void Beside_widths_follow_the_width_and_keep_a_drag()
    {
        var start = DialogueBesideWidths.Start(1186);
        Assert.Equal(new DialogueBesideWidths(340, 360, 322, 342), start);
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
        Assert.Equal(301, narrow.Picker, 9);
        Assert.Equal(363, narrow.Speech, 9);
        Assert.Equal(new DialogueBesideWidths(340, 480, 340, 480), narrow.At(1840, narrow.Picker, narrow.Speech));
    }

    /// <summary>Float rounding during layout preserves the desired widths. A real 0.2-DIP drag updates them.</summary>
    [Fact]
    public void Beside_widths_survive_a_float_read_back()
    {
        static double ReadBack(double width) => (float)width;

        var narrow = DialogueBesideWidths.Start(1250).At(1185.6, 340, 360);
        Assert.Equal(321.8, narrow.Picker, 9);
        Assert.Equal(341.8, narrow.Speech, 9);
        Assert.NotEqual(narrow.Picker, ReadBack(narrow.Picker));
        var next = narrow.At(1186.4, ReadBack(narrow.Picker), ReadBack(narrow.Speech));
        Assert.Equal(340, next.WantedPicker);
        Assert.Equal(360, next.WantedSpeech);
        Assert.Equal(322.2, next.Picker, 9);
        Assert.Equal(new DialogueBesideWidths(340, 360, 340, 360),
            next.At(1840, ReadBack(next.Picker), ReadBack(next.Speech)));

        var dragged = DialogueBesideWidths.Start(1840).At(1840, 400, 360);
        Assert.Equal(new DialogueBesideWidths(400, 360, 400, 360), dragged);
        var first = dragged.At(1186, ReadBack(dragged.Picker), ReadBack(dragged.Speech));
        Assert.Equal(336, first.Picker, 9);
        Assert.Equal(328, first.Speech, 9);
        Assert.Equal(new DialogueBesideWidths(400, 360, 400, 360),
            first.At(1840, ReadBack(first.Picker), ReadBack(first.Speech)));

        Assert.Equal(340.2, DialogueBesideWidths.Start(1840).At(1840, 340.2, 360).WantedPicker);
        Assert.True(DialoguePaneLayout.SameWidth(ReadBack(321.8), 321.8));
        Assert.False(DialoguePaneLayout.SameWidth(340.2, 340));
    }

    /// <summary>The main column reserves the current picker width, divider and conversation minimum.</summary>
    [Theory]
    [InlineData(340, 861)]
    [InlineData(322, 843)]
    [InlineData(280, 801)]
    [InlineData(380, 901)]
    public void The_main_minimum_follows_the_picker(double picker, double expected)
    {
        Assert.Equal(expected, DialoguePaneLayout.MainMinimum(picker), 9);
    }

    /// <summary>The seven-row maximum includes six fixed gaps and retains the one-row floor and card limit.</summary>
    [Theory]
    [InlineData(1000, 1, 310)]
    [InlineData(500, 1, 200)]
    [InlineData(50, 1, 40)]
    [InlineData(1000, 1.5, 400)]
    [InlineData(2000, 2, 590)]
    public void ChoicesMaxHeight(double cardHeight, double textScale, double expected)
    {
        Assert.Equal(expected, DialoguePaneLayout.ChoicesMaxHeight(cardHeight, textScale), 9);
    }
}
