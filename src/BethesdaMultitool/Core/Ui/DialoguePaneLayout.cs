using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Ui;

/// <summary>Where the Dialogue tab's speech panel is: absent, beside the conversation, or under it.</summary>
internal enum DialogueSpeechMode
{
    Absent,
    Beside,
    Below
}

/// <summary>Responsive sizing for the Dialogue picker, transcript and speaker.</summary>
internal static class DialoguePaneLayout
{
    internal const double CompactBodyMinimum = 280;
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

    /// <summary>
    ///     Whether the tab has a media route: Morrowind, Oblivion, Fallout 3, New Vegas or Skyrim (the games whose
    ///     responses the tab plays; Morrowind's voiced INFOs since MW-XBOX-VOICE, through MorrowindVoiceLine, on the PC
    ///     and on both Xbox discs; Oblivion's since the speech lane's voice panel), or Battlespire (its talker's talk
    ///     screen clips and the step's voice in the speaker box since BS-DIALOGUE-SPRITE, BattlespireDialogueSpeaker),
    ///     or Fallout Tactics (a Windowed row's speaker portrait and voice as the speech window shows them since
    ///     TAC-SPEAKER-PICTURE, TacticsDialogueSpeaker), or Redguard (its selected RTXT voice and map actor),
    ///     and a voice source attached to the tab (the Explore source the
    ///     player reads). The speaker heading remains available for a dump or a plugin opened without its data.
    /// </summary>
    internal static bool HasSpeech(BethesdaGame? game, bool hasVoiceSource) =>
        hasVoiceSource && game is BethesdaGame.Morrowind or BethesdaGame.Oblivion or BethesdaGame.Fallout3
            or BethesdaGame.FalloutNewVegas or BethesdaGame.Skyrim or BethesdaGame.Battlespire
            or BethesdaGame.FalloutTactics or BethesdaGame.Redguard;

    /// <summary>The speech mode at <paramref name="contentWidth" />.</summary>
    internal static DialogueSpeechMode Mode(double contentWidth, bool hasContent)
    {
        if (!hasContent)
        {
            return DialogueSpeechMode.Absent;
        }

        return contentWidth >= SpeechBesideMinimum ? DialogueSpeechMode.Beside : DialogueSpeechMode.Below;
    }

    /// <summary>Fit requested widths, giving back picker space before speaker space.</summary>
    internal static (double Picker, double Speaker) FitWidths(double width, bool beside,
        double pickerRequest, double speakerRequest)
    {
        var picker = Math.Max(PickerMinimum, pickerRequest);
        var speaker = beside ? Math.Clamp(speakerRequest, SpeechMinimum, SpeechMaximum) : 0;
        var budget = width - ConversationMinimum - (beside ? 2 : 1) * SplitterWidth;
        picker = Math.Max(PickerMinimum, Math.Min(picker, budget - speaker));
        if (beside) speaker = Math.Max(SpeechMinimum, Math.Min(speaker, budget - picker));
        return (picker, speaker);
    }

    /// <summary>Retain 200 DIP for the transcript. Shorter windows get the compact speaker strip.</summary>
    internal static (double Speaker, double Splitter) Stack(double height, double fraction)
    {
        if (height < 348) return (Math.Min(48, Math.Max(0, height)), 0);
        return (Math.Clamp(fraction * height, 140, Math.Min(0.6 * height, height - 208)), SplitterWidth);
    }
}
