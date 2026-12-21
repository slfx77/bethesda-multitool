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
    internal static DialogueBesideWidths Start(double contentWidth,
        double conversationMinimum = DialoguePaneLayout.ConversationMinimum) =>
        Wanting(DialoguePaneLayout.PickerWidth, DialoguePaneLayout.SpeechWidth, contentWidth, conversationMinimum);

    /// <summary>
    ///     The widths at <paramref name="contentWidth" /> within the beside mode. A column whose width now
    ///     (<paramref name="picker" />, <paramref name="speech" />, as read back from the column) is not the one these
    ///     widths showed (<see cref="DialoguePaneLayout.SameWidth" />) was dragged by a person, and its width is the
    ///     wanted one from then on.
    /// </summary>
    internal DialogueBesideWidths At(double contentWidth, double picker, double speech,
        double conversationMinimum = DialoguePaneLayout.ConversationMinimum) =>
        Wanting(DialoguePaneLayout.SameWidth(picker, Picker) ? WantedPicker : picker,
            DialoguePaneLayout.SameWidth(speech, Speech) ? WantedSpeech : speech, contentWidth, conversationMinimum);

    private static DialogueBesideWidths Wanting(double picker, double speech, double contentWidth,
        double conversationMinimum)
    {
        var (shownPicker, shownSpeech) = DialoguePaneLayout.Fit(picker, speech, contentWidth, conversationMinimum);
        return new DialogueBesideWidths(picker, speech, shownPicker, shownSpeech);
    }
}

/// <summary>
///     The Dialogue tab uses a 340-DIP picker and an optional 360-DIP speech pane. One-DIP dividers separate adjacent
///     panes. In the side-by-side layout, <see cref="Fit" /> narrows the picker and inspector to keep a 520-DIP
///     Play conversation or a 380-DIP Lines table. The inspector moves below when the pane minimums and both dividers no longer
///     fit, and the conversation can wrap within the narrower view. <see cref="DialogueBesideWidths" /> retains drag
///     widths as the window resizes within the side-by-side mode.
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

    internal const double SplitterWidth = 1;
    internal const double ConversationMinimum = 520;
    // The sortable Lines table can scroll horizontally while keeping a useful inspector alongside it.
    internal const double LinesConversationMinimum = 380;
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

    /// <summary>The content width from which the picker and speech pane fit at their default widths.</summary>
    internal const double FullColumnsMinimum =
        PickerWidth + SplitterWidth + ConversationMinimum + SplitterWidth + SpeechWidth;

    /// <summary>
    ///     The content width under which the speech panel moves under the conversation, where the picker and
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

    /// <summary>The space between adjacent reply rows.</summary>
    internal const double ChoiceGap = 5;

    /// <summary>The Choices rows shown before the list scrolls: seven.</summary>
    internal const int ChoicesVisibleRows = 7;

    /// <summary>The largest share of the conversation card the Choices list takes: 40 percent.</summary>
    internal const double ChoicesCardShare = 0.4;

    /// <summary>
    ///     The Choices list's height bound includes the gaps between up to seven scaled reply rows. It takes at most
    ///     40 percent of the conversation card, at least one row. Past it the list scrolls, never "Show N more".
    /// </summary>
    /// <param name="cardHeight">The conversation card's height in epx.</param>
    /// <param name="textScale">The system text scale (1 at 100 percent).</param>
    /// <returns>The list's MaxHeight in epx.</returns>
    internal static double ChoicesMaxHeight(double cardHeight, double textScale) =>
        Math.Max(ChoiceRowHeight * textScale,
            Math.Min(ChoicesVisibleRows * ChoiceRowHeight * textScale + (ChoicesVisibleRows - 1) * ChoiceGap,
                cardHeight * ChoicesCardShare));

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

    /// <summary>The layout for the speech or Lines inspector at <paramref name="contentWidth" />.</summary>
    internal static DialogueSpeechMode Mode(double contentWidth, bool hasSpeech,
        double conversationMinimum = ConversationMinimum)
    {
        if (!hasSpeech)
        {
            return DialogueSpeechMode.Absent;
        }

        var minimum = PickerMinimum + SplitterWidth + conversationMinimum + SplitterWidth + SpeechMinimum;
        return contentWidth >= minimum ? DialogueSpeechMode.Beside : DialogueSpeechMode.Below;
    }

    /// <summary>
    ///     The columns of a mode at <paramref name="contentWidth" />: beside, the picker and the speech column the
    ///     layout's 340 and 360 fitted to the width (<see cref="DialogueBesideWidths.Start" />) and the main column's
    ///     minimum for that picker (<see cref="MainMinimum" />); under the conversation or absent, the picker 340, no
    ///     speech column and no minimum.
    /// </summary>
    internal static DialoguePaneColumns For(DialogueSpeechMode mode, double contentWidth,
        double conversationMinimum = ConversationMinimum)
    {
        if (mode != DialogueSpeechMode.Beside)
        {
            return new DialoguePaneColumns(mode, PickerWidth, 0, 0);
        }

        var widths = DialogueBesideWidths.Start(contentWidth, conversationMinimum);
        return new DialoguePaneColumns(mode, widths.Picker, widths.Speech, MainMinimum(widths.Picker, conversationMinimum));
    }

    /// <summary>
    ///     The least width of the column that holds the picker and the conversation while the speech panel is beside
    ///     them: the picker's current width, its divider and the active conversation minimum. This keeps the conversation
    ///     at its minimum even when the user drags the speech divider.
    /// </summary>
    /// <param name="picker">The picker's width now.</param>
    /// <param name="conversationMinimum">The active Play or Lines minimum.</param>
    /// <returns>The main column's MinWidth.</returns>
    internal static double MainMinimum(double picker, double conversationMinimum = ConversationMinimum) =>
        picker + SplitterWidth + conversationMinimum;

    /// <summary>
    ///     Whether a column's width read back (<paramref name="shown" />) is still the width set
    ///     (<paramref name="set" />), within <see cref="WidthTolerance" />; else a person dragged the column.
    /// </summary>
    internal static bool SameWidth(double shown, double set) => Math.Abs(shown - set) <= WidthTolerance;

    /// <summary>
    ///     The picker's and the speech column's widths beside a conversation of at least the active minimum in
    ///     <paramref name="contentWidth" />: the wanted widths while they fit, else both narrowed by the excess, each
    ///     in proportion to its room above its least width (so the defaults 340 and 360, with 60 each, give up the
    ///     same), never under the least widths.
    /// </summary>
    /// <param name="picker">The picker's wanted width.</param>
    /// <param name="speech">The speech column's wanted width.</param>
    /// <param name="contentWidth">The tab's content width.</param>
    /// <param name="conversationMinimum">The active Play or Lines minimum.</param>
    /// <returns>The widths to show.</returns>
    internal static (double Picker, double Speech) Fit(double picker, double speech, double contentWidth,
        double conversationMinimum = ConversationMinimum)
    {
        var excess = picker + SplitterWidth + conversationMinimum + SplitterWidth + speech - contentWidth;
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
