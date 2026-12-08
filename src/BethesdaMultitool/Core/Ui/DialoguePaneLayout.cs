using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Ui;

/// <summary>Where the Dialogue tab's speech panel is: absent, beside the conversation, or under it.</summary>
internal enum DialogueSpeechMode
{
    Absent,
    Beside,
    Below
}

/// <summary>
///     The Dialogue tab's columns in a speech mode: the picker's width, the speech column's width (0 when it is not
///     beside the conversation), and the least width of the column that holds the picker and the conversation (so a
///     dragged speech splitter cannot push the conversation under its minimum).
/// </summary>
internal readonly record struct DialoguePaneColumns(DialogueSpeechMode Mode, double Picker, double Speech,
    double MainMinimum)
{
    /// <summary>Whether the speech panel is beside the conversation.</summary>
    internal bool SpeechBeside => Mode == DialogueSpeechMode.Beside;

    /// <summary>Whether the speech panel exists at all (beside, or under the conversation).</summary>
    internal bool SpeechShown => Mode != DialogueSpeechMode.Absent;
}

/// <summary>
///     The Dialogue tab's three panes (QUEST-DIALOGUE-UI P3-MINIMAL C.2, C.3; the widths are ours; look 27's L2 widened
///     the picker for its names): picker 340 (at least 280), splitter 8, conversation the rest (at least 520), splitter
///     8, speech 360 (300 to 560). The speech panel exists only for a game the tab plays voice for, with a voice source
///     attached (<see cref="HasSpeech" />); below a content width of 1,236 (340 + 8 + 520 + 8 + 360: the picker keeps
///     its 340, since the columns change only with the mode) it moves under the conversation ("reposition", the
///     lightest responsive technique). The App applies the columns only when the MODE changes, never on a width change
///     within a mode, so a person's drag of a splitter is kept.
/// </summary>
internal static class DialoguePaneLayout
{
    internal const double PickerWidth = 340;
    internal const double PickerMinimum = 280;
    internal const double SplitterWidth = 8;
    internal const double ConversationMinimum = 520;
    internal const double SpeechWidth = 360;
    internal const double SpeechMinimum = 300;
    internal const double SpeechMaximum = 560;

    /// <summary>The content width under which the speech panel moves under the conversation: 1,236.</summary>
    internal const double SpeechBesideMinimum =
        PickerWidth + SplitterWidth + ConversationMinimum + SplitterWidth + SpeechWidth;

    /// <summary>One row of the Choices list at text scale 1: a list row's 40 epx minimum.</summary>
    internal const double ChoiceRowHeight = 40;

    /// <summary>The Choices rows shown before the list scrolls: seven.</summary>
    internal const int ChoicesVisibleRows = 7;

    /// <summary>The largest share of the conversation card the Choices list takes: 40 percent.</summary>
    internal const double ChoicesCardShare = 0.4;

    /// <summary>
    ///     The Choices list's height bound (M5 of CHOICES-STEPPER): seven rows of 40 epx times the text scale, at most
    ///     40 percent of the conversation card, at least one row. Past it the list scrolls, never "Show N more".
    /// </summary>
    /// <param name="cardHeight">The conversation card's height in epx.</param>
    /// <param name="textScale">The system text scale (1 at 100 percent).</param>
    /// <returns>The list's MaxHeight in epx.</returns>
    internal static double ChoicesMaxHeight(double cardHeight, double textScale) =>
        Math.Max(ChoiceRowHeight * textScale,
            Math.Min(ChoicesVisibleRows * ChoiceRowHeight * textScale, cardHeight * ChoicesCardShare));

    /// <summary>
    ///     Whether the tab has a speech panel: Morrowind, Oblivion, Fallout 3, New Vegas or Skyrim (the games whose
    ///     responses the tab plays; Morrowind's voiced INFOs since MW-XBOX-VOICE, through MorrowindVoiceLine, on the PC
    ///     and on both Xbox discs; Oblivion's since the speech lane's voice panel), or Battlespire (its talker's talk
    ///     screen clips and the step's voice in the speaker box since BS-DIALOGUE-SPRITE, BattlespireDialogueSpeaker),
    ///     or Fallout Tactics (a Windowed row's speaker portrait and voice as the speech window shows them since
    ///     TAC-SPEAKER-PICTURE, TacticsDialogueSpeaker), or Redguard (its selected RTXT voice and map actor),
    ///     and a voice source attached to the tab (the Explore source the
    ///     player reads); else none, so a memory dump or a plugin opened without its data has no empty speech column.
    /// </summary>
    internal static bool HasSpeech(BethesdaGame? game, bool hasVoiceSource) =>
        hasVoiceSource && game is BethesdaGame.Morrowind or BethesdaGame.Oblivion or BethesdaGame.Fallout3
            or BethesdaGame.FalloutNewVegas or BethesdaGame.Skyrim or BethesdaGame.Battlespire
            or BethesdaGame.FalloutTactics or BethesdaGame.Redguard;

    /// <summary>The speech mode at <paramref name="contentWidth" />.</summary>
    internal static DialogueSpeechMode Mode(double contentWidth, bool hasSpeech)
    {
        if (!hasSpeech)
        {
            return DialogueSpeechMode.Absent;
        }

        return contentWidth >= SpeechBesideMinimum ? DialogueSpeechMode.Beside : DialogueSpeechMode.Below;
    }

    /// <summary>
    ///     The columns of a mode: the picker 340, the speech column 360 when beside, and the main column's minimum
    ///     (picker minimum, splitter and conversation minimum) when beside, else 0.
    /// </summary>
    internal static DialoguePaneColumns For(DialogueSpeechMode mode)
    {
        var beside = mode == DialogueSpeechMode.Beside;
        return new DialoguePaneColumns(mode, PickerWidth, beside ? SpeechWidth : 0,
            beside ? PickerMinimum + SplitterWidth + ConversationMinimum : 0);
    }
}
