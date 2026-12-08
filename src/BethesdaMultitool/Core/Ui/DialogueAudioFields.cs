namespace BethesdaMultitool.Core.Ui;

/// <summary>What a game stores to find a dialogue line's voice, as the Dialogue audio box is asked to show it.</summary>
internal enum DialogueVoiceSource
{
    /// <summary>
    ///     A voice file found by plugin, INFO, response number and voice type (Oblivion, Fallout 3, New Vegas, Skyrim).
    /// </summary>
    PluginVoiceFile,

    /// <summary>
    ///     A sound path the record itself stores (Morrowind): no plugin folder, no voice type, and the path of the
    ///     file found is the one line its details hold.
    /// </summary>
    StoredPath,

    /// <summary>
    ///     A line whose speaker picture and sound the game's own adapter supplies (Battlespire, Fallout Tactics,
    ///     Redguard): no plugin, no voice type, no speaker to choose.
    /// </summary>
    ClassicLine
}

/// <summary>
///     The fields the Dialogue audio box shows for a line: only those the line's voice source has. The one table for
///     every game, so no view asks which game it is. Before it, the box built every field for every line and a route
///     only emptied the ones it could not fill: Fallout Tactics showed an empty Original plugin and Voice type (owner,
///     2026-12-07), and Morrowind still did.
/// </summary>
/// <param name="PluginLookup">
///     The Plugins list (the load order's plugins, each with a check box), Find audio and the matching voice sources.
///     The voice type comes from the speaker, so there is no voice type input (owner, 2026-12-08).
/// </param>
/// <param name="SpeakerChoice">The Speaker preview list.</param>
/// <param name="SpeechStatus">The speech status line, from the start (a route may still show it for a failure).</param>
/// <param name="Identity">The line's identity text, from the start (a route may still show it once it has one).</param>
/// <param name="AnchoredTop">Whether the box keeps to the top of its pane instead of filling it.</param>
internal readonly record struct DialogueAudioFields(bool PluginLookup, bool SpeakerChoice, bool SpeechStatus,
    bool Identity, bool AnchoredTop)
{
    /// <summary>The fields of a line whose voice is found the way <paramref name="source" /> says.</summary>
    /// <param name="source">The line's voice source.</param>
    /// <returns>The fields to show.</returns>
    internal static DialogueAudioFields For(DialogueVoiceSource source)
    {
        return source switch
        {
            DialogueVoiceSource.PluginVoiceFile => new DialogueAudioFields(true, true, true, true, false),
            // A box as short as a classic line's: centered in its pane it floated mid-height (build 16, December 7).
            DialogueVoiceSource.StoredPath => new DialogueAudioFields(false, false, false, false, true),
            DialogueVoiceSource.ClassicLine => new DialogueAudioFields(false, false, false, false, true),
            _ => throw new ArgumentOutOfRangeException(nameof(source), source, null)
        };
    }
}
