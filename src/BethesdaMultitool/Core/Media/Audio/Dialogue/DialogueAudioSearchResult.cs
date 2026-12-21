namespace BethesdaMultitool.Core.Media.Audio.Dialogue;

/// <summary>The voice files a Find audio search found, the one chosen without asking, and what the list holds.</summary>
/// <param name="Candidates">The files, the owner's folder first (<see cref="DialogueAudioSearch.Find" />).</param>
/// <param name="Selected">
///     The index of the file chosen without asking (the line's only file in the speaker's voice types), or -1 when one
///     has to be picked from the list.
/// </param>
/// <param name="VoiceFallback">
///     The speaker's voice types hold none of the line's files, so the list holds every voice of the line instead.
/// </param>
/// <param name="OtherPluginsOnly">
///     The owner's folder holds none of the line's files (or is not checked), so the list holds the files with the
///     same local INFO id in other plugins' folders: other lines' files, never chosen without asking.
/// </param>
internal sealed record DialogueAudioSearchResult(IReadOnlyList<DialogueAudioCandidate> Candidates, int Selected,
    bool VoiceFallback, bool OtherPluginsOnly)
{
    /// <summary>Retains the user's exact source when it remains in a refreshed result.</summary>
    internal int SelectionFor(DialogueAudioCandidate? userChoice)
    {
        if (userChoice is null) return Selected;
        for (var i = 0; i < Candidates.Count; i++)
        {
            if (Candidates[i].Audio == userChoice.Audio) return i;
        }
        // An excluded manual choice is not replaced by a different automatic choice.
        return -1;
    }

    /// <summary>
    ///     The status line's resource key: no file; other plugins' files only; every voice listed because the
    ///     speaker's has none; one file chosen; or several to pick from. Resolved needs a chosen file. Its arguments
    ///     are the file count, the owner plugin and the speaker's voice types.
    /// </summary>
    internal string StatusKey => Candidates.Count == 0 ? "DialogueAudio_Missing"
        : OtherPluginsOnly ? "DialogueAudio_OtherPluginOnly"
        : VoiceFallback ? "DialogueAudio_VoiceNotFound"
        : Selected >= 0 ? "DialogueAudio_Resolved"
        : "DialogueAudio_Ambiguous";
}
