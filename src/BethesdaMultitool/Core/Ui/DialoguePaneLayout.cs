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
///     The picker's and the speech column's widths while the speech panel is beside the conversation. The wanted
///     widths are the layout's 340 and 360 until a person drags a splitter, then the dragged width; the shown widths
///     are the wanted ones narrowed by <see cref="DialoguePaneLayout.Fit" /> while the conversation would be under its
///     520. So a dragged width is kept while the tab is wide enough for it, and a column the layout narrowed grows back
///     to its wanted width when the tab widens again. A column counts as dragged only when its width is off the shown
///     one by more than <see cref="DialoguePaneLayout.WidthTolerance" />: WinUI keeps a column's width as a 32-bit
///     float, so a fitted 314.8 reads back as 314.79998779296875, which is still the width shown.
/// </summary>
/// <param name="WantedPicker">The picker's width before fitting: 340, or the width a person dragged it to.</param>
/// <param name="WantedSpeech">The speech column's width before fitting: 360, or the width it was dragged to.</param>
/// <param name="Picker">The picker's width shown.</param>
/// <param name="Speech">The speech column's width shown.</param>
internal readonly record struct DialogueBesideWidths(double WantedPicker, double WantedSpeech, double Picker,
    double Speech)
{
    /// <summary>The widths on entering the beside mode at <paramref name="contentWidth" />: the layout's.</summary>
    internal static DialogueBesideWidths Start(double contentWidth) =>
        Wanting(DialoguePaneLayout.PickerWidth, DialoguePaneLayout.SpeechWidth, contentWidth);

    /// <summary>
    ///     The widths at <paramref name="contentWidth" /> within the beside mode. A column whose width now
    ///     (<paramref name="picker" />, <paramref name="speech" />, as read back from the column) is not the one these
    ///     widths showed (<see cref="DialoguePaneLayout.SameWidth" />) was dragged by a person, and its width is the
    ///     wanted one from then on.
    /// </summary>
    internal DialogueBesideWidths At(double contentWidth, double picker, double speech) =>
        Wanting(DialoguePaneLayout.SameWidth(picker, Picker) ? WantedPicker : picker,
            DialoguePaneLayout.SameWidth(speech, Speech) ? WantedSpeech : speech, contentWidth);

    private static DialogueBesideWidths Wanting(double picker, double speech, double contentWidth)
    {
        var (shownPicker, shownSpeech) = DialoguePaneLayout.Fit(picker, speech, contentWidth);
        return new DialogueBesideWidths(picker, speech, shownPicker, shownSpeech);
    }
}

/// <summary>
///     The Dialogue tab's three panes (QUEST-DIALOGUE-UI P3-MINIMAL C.2, C.3; the widths are ours; look 27's L2 widened
///     the picker for its names): picker 340 (at least 280), splitter 8, conversation the rest (at least 520), splitter
///     8, speech 360 (300 to 560). The speech panel exists only for a game the tab plays voice for, with a voice source
///     attached (<see cref="HasSpeech" />). Beside the conversation, a content width under 1,236
///     (340 + 8 + 520 + 8 + 360) narrows the picker and the speech panel first, down to their least widths
///     (<see cref="Fit" />), so the conversation keeps its 520; only under 1,116 (280 + 8 + 520 + 8 + 300) does the
///     panel move under the conversation ("reposition", the lightest responsive technique). The owner chose this
///     ("beside", 2026-12-08): the app's first window is 1,450 wide (MainWindow), which leaves the tab about 1,186 at
///     100 percent scale (1,450 less the window's two 8 px frames, the open navigation pane's 224 and Explore's two
///     12 px margins), where the panel went under the conversation at the old 1,236 and stays beside it now (picker
///     315, speech 335). The App applies the columns when the MODE changes; within the beside mode it refits only the
///     picker and the speech column to the width (<see cref="DialogueBesideWidths" />, which keeps a dragged width
///     while it fits) and holds the main column's least width at the picker's width now (<see cref="MainMinimum" />);
///     within the other modes nothing changes, so a person's drag of a splitter is kept.
/// </summary>
internal static class DialoguePaneLayout
{
    internal const double PickerWidth = 340;

    /// <summary>
    ///     The picker's least width, which a drag and the beside layout both stop at (its MinWidth in
    ///     SingleFileTab.xaml). At 280 every fixed part of its card stays whole: the search box, the "Browse by" label
    ///     with its 120 px drop-down, the Show Editor ID box, a topic row's kind word ("Conversation", 69 px in
    ///     Caption text) and the 56 px count column. Only names trim, and show whole in their tooltip, as they do at
    ///     340: a quest row keeps about 138 px for its name (280 less the card's borders and padding, the tree's and
    ///     the row's right margins, the 40 px chevron, the name's margin and the count column), a topic row with its
    ///     kind word about 57 (16 px deeper, a 28 px chevron without its glyph, and the word with its margin). Names
    ///     trim at every width the layout uses: of New Vegas's 1,865 topics that show a kind word, 4 percent show
    ///     their name whole at 280, 10 at 300, 20 at the first window's 315 and 38 at 340.
    /// </summary>
    internal const double PickerMinimum = 280;

    internal const double SplitterWidth = 8;
    internal const double ConversationMinimum = 520;
    internal const double SpeechWidth = 360;

    /// <summary>
    ///     The speech panel's least width, which a drag and the beside layout both stop at (the speech column's
    ///     MinWidth beside the conversation). Inside its card's padding the speaker drop-down, the waveform, the
    ///     compact transport and Source details stretch or wrap to it, and the speaker's 320 px tall view keeps a
    ///     portrait shape: 248 by 320 (300 less the card's two 1 px borders and 8 px padding, and less the panel's
    ///     Expander's two 1 px content borders and 16 px content padding, WinUI's ExpanderContentPadding).
    /// </summary>
    internal const double SpeechMinimum = 300;

    internal const double SpeechMaximum = 560;

    /// <summary>The content width from which the picker and the speech panel have all of 340 and 360: 1,236.</summary>
    internal const double FullColumnsMinimum =
        PickerWidth + SplitterWidth + ConversationMinimum + SplitterWidth + SpeechWidth;

    /// <summary>
    ///     The content width under which the speech panel moves under the conversation: 1,116, where the picker and
    ///     the speech panel are at their least widths beside a 520 conversation.
    /// </summary>
    internal const double SpeechBesideMinimum =
        PickerMinimum + SplitterWidth + ConversationMinimum + SplitterWidth + SpeechMinimum;

    /// <summary>
    ///     How far a column's width read back may be from the width set and still be that width: 0.01. WinUI keeps
    ///     a column's width as a 32-bit float, off by at most 0.00006 below 2,048; a person's drag moves a column by
    ///     at least one physical pixel, 0.2 at 500 percent scale.
    /// </summary>
    internal const double WidthTolerance = 0.01;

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

    /// <summary>The speech mode at <paramref name="contentWidth" />: beside from 1,116, else under it.</summary>
    internal static DialogueSpeechMode Mode(double contentWidth, bool hasSpeech)
    {
        if (!hasSpeech)
        {
            return DialogueSpeechMode.Absent;
        }

        return contentWidth >= SpeechBesideMinimum ? DialogueSpeechMode.Beside : DialogueSpeechMode.Below;
    }

    /// <summary>
    ///     The columns of a mode at <paramref name="contentWidth" />: beside, the picker and the speech column the
    ///     layout's 340 and 360 fitted to the width (<see cref="DialogueBesideWidths.Start" />) and the main column's
    ///     minimum for that picker (<see cref="MainMinimum" />); under the conversation or absent, the picker 340, no
    ///     speech column and no minimum.
    /// </summary>
    internal static DialoguePaneColumns For(DialogueSpeechMode mode, double contentWidth)
    {
        if (mode != DialogueSpeechMode.Beside)
        {
            return new DialoguePaneColumns(mode, PickerWidth, 0, 0);
        }

        var widths = DialogueBesideWidths.Start(contentWidth);
        return new DialoguePaneColumns(mode, widths.Picker, widths.Speech, MainMinimum(widths.Picker));
    }

    /// <summary>
    ///     The least width of the column that holds the picker and the conversation while the speech panel is beside
    ///     them: the picker's width now, its splitter and the conversation's 520 (843 for the first window's 315). So
    ///     the speech splitter cannot push the conversation under its 520, whatever width the layout fitted the picker
    ///     to or a person dragged it to. Near miss: the picker's least width in its place (808), which let the panel
    ///     widen by 35 in the first window and cut the conversation's right edge by 35.
    /// </summary>
    /// <param name="picker">The picker's width now.</param>
    /// <returns>The main column's MinWidth.</returns>
    internal static double MainMinimum(double picker) => picker + SplitterWidth + ConversationMinimum;

    /// <summary>
    ///     Whether a column's width read back (<paramref name="shown" />) is still the width set
    ///     (<paramref name="set" />), within <see cref="WidthTolerance" />; else a person dragged the column.
    /// </summary>
    internal static bool SameWidth(double shown, double set) => Math.Abs(shown - set) <= WidthTolerance;

    /// <summary>
    ///     The picker's and the speech column's widths beside a conversation of at least 520 in
    ///     <paramref name="contentWidth" />: the wanted widths while they fit, else both narrowed by the excess, each
    ///     in proportion to its room above its least width (so the defaults 340 and 360, with 60 each, give up the
    ///     same), never under the least widths.
    /// </summary>
    /// <param name="picker">The picker's wanted width.</param>
    /// <param name="speech">The speech column's wanted width.</param>
    /// <param name="contentWidth">The tab's content width.</param>
    /// <returns>The widths to show.</returns>
    internal static (double Picker, double Speech) Fit(double picker, double speech, double contentWidth)
    {
        var excess = picker + SplitterWidth + ConversationMinimum + SplitterWidth + speech - contentWidth;
        var pickerRoom = Math.Max(0, picker - PickerMinimum);
        var speechRoom = Math.Max(0, speech - SpeechMinimum);
        var room = pickerRoom + speechRoom;
        if (excess <= 0 || room <= 0)
        {
            return (picker, speech);
        }

        var share = Math.Min(1, excess / room);
        return (picker - pickerRoom * share, speech - speechRoom * share);
    }
}
