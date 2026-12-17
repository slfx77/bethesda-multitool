using System.Diagnostics.CodeAnalysis;

namespace BethesdaMultitool.Core.Media.Audio.Dialogue;

/// <summary>
///     What the Dialogue audio box's Find audio button searches since the owner's answer of 2026-12-08 ("The voice
///     types should be detected automatically. The plugins should be a dropdown or flyout with a list of checkboxes
///     as we already have that list from the load order."): the voice folders of the plugins checked in the Plugins
///     list, for the voice types the line's speaker establishes, instead of one typed plugin and one typed voice type.
/// </summary>
internal static class DialogueAudioSearch
{
    private static readonly string[] PluginExtensions = [".esm", ".esp", ".esl"];

    /// <summary>
    ///     The Plugins list: the load order's plugin file names in their order, each once (case ignored), with the
    ///     line's owner (the plugin that adds the INFO, whose folder the game reads the voice from) first when the
    ///     load order does not hold it. Names that are not a plugin file name (an opened capture, a path) are left
    ///     out.
    /// </summary>
    /// <param name="loadOrder">The load order's plugin file names.</param>
    /// <param name="owner">The INFO's owner plugin, when its header names one.</param>
    internal static IReadOnlyList<string> PluginChoices(IReadOnlyList<string> loadOrder, string? owner)
    {
        ArgumentNullException.ThrowIfNull(loadOrder);
        var choices = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (IsPluginName(owner) && !loadOrder.Contains(owner, StringComparer.OrdinalIgnoreCase))
        {
            choices.Add(owner);
            seen.Add(owner);
        }

        foreach (var name in loadOrder)
        {
            if (IsPluginName(name) && seen.Add(name))
            {
                choices.Add(name);
            }
        }

        return choices;
    }

    /// <summary>
    ///     Finds one original response's voice files in the checked plugins' folders (the owner's first, then the
    ///     list's order; within a folder by path, then source).
    ///     <para>
    ///         The line's files: the game reads a line's voice only from the folder of the plugin that adds it, so
    ///         when the owner is known they are its folder's files; a file with the same local INFO id in another
    ///         plugin's folder belongs to another line. Without an owner (a capture) every folder's file counts. When
    ///         the checked folders hold none of the line's files, the other plugins' files are listed instead, and
    ///         none is chosen (<see cref="DialogueAudioSearchResult.OtherPluginsOnly" />).
    ///     </para>
    ///     <para>
    ///         Voice types: only the voice types given are kept, every voice type when none is given. When the voice
    ///         types given hold none of the line's files but another voice does, every voice of the line is listed
    ///         instead, and none is chosen (<see cref="DialogueAudioSearchResult.VoiceFallback" />): the speaker rule
    ///         is ours, and the Voice type box that could correct it is gone.
    ///     </para>
    ///     <para>
    ///         Oblivion Remastered's altvoice and beggar copies of a voice given (race/sex/altvoice) follow its own
    ///         files and are never chosen: which NPC the remaster gives them is not read.
    ///     </para>
    ///     One file is chosen without asking only when it is the line's only file in the voice types given.
    /// </summary>
    /// <param name="index">The source's voice index.</param>
    /// <param name="originalInfo">The original INFO FormID (its plugin-local 24 bits are what a file name holds).</param>
    /// <param name="response">The original response number.</param>
    /// <param name="plugins">The checked plugins.</param>
    /// <param name="voiceTypes">The voice types the speaker establishes; empty for any.</param>
    /// <param name="owner">The INFO's owner plugin, or null when unknown.</param>
    internal static DialogueAudioSearchResult Find(DialogueAudioIndex index, uint originalInfo, byte response,
        IReadOnlyList<string> plugins, IReadOnlyCollection<string> voiceTypes, string? owner)
    {
        ArgumentNullException.ThrowIfNull(index);
        ArgumentNullException.ThrowIfNull(plugins);
        ArgumentNullException.ThrowIfNull(voiceTypes);
        var searched = plugins.Where(IsFolderName).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(plugin => IsOwner(plugin, owner) ? 0 : 1).ToArray();
        var line = new List<DialogueAudioCandidate>();
        var others = new List<DialogueAudioCandidate>();
        foreach (var plugin in searched)
        {
            var found = index.Resolve(new DialogueAudioIdentity(plugin, originalInfo, response)).Candidates;
            (owner is null || IsOwner(plugin, owner) ? line : others).AddRange(found);
        }

        bool Spoken(DialogueAudioCandidate candidate) => voiceTypes.Count == 0 ||
            voiceTypes.Contains(candidate.VoiceType, StringComparer.OrdinalIgnoreCase);

        bool Copy(DialogueAudioCandidate candidate) => voiceTypes.Count > 0 && voiceTypes.Any(voice =>
            candidate.VoiceType.StartsWith(voice + "/", StringComparison.OrdinalIgnoreCase));

        var spoken = line.FindAll(Spoken);
        var copies = line.FindAll(Copy);
        if (spoken.Count + copies.Count > 0)
        {
            return new DialogueAudioSearchResult([.. spoken, .. copies], spoken.Count == 1 ? 0 : -1, false, false);
        }

        if (line.Count > 0)
        {
            return new DialogueAudioSearchResult(line, -1, true, false);
        }

        var elsewhere = others.FindAll(Spoken);
        return new DialogueAudioSearchResult(elsewhere, -1, false, elsewhere.Count > 0);
    }

    /// <summary>Whether a plugin is the line's owner (case ignored); false when the owner is unknown.</summary>
    private static bool IsOwner(string plugin, string? owner) =>
        owner is not null && string.Equals(plugin, owner, StringComparison.OrdinalIgnoreCase);

    /// <summary>A plugin file name: no folder, and the .esm, .esp or .esl extension.</summary>
    private static bool IsPluginName([NotNullWhen(true)] string? name) => IsFolderName(name) &&
        PluginExtensions.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase);

    /// <summary>A name the voice index can look up: not blank and without a folder separator.</summary>
    private static bool IsFolderName([NotNullWhen(true)] string? name) =>
        !string.IsNullOrWhiteSpace(name) && name.IndexOfAny(['/', '\\']) < 0;
}
