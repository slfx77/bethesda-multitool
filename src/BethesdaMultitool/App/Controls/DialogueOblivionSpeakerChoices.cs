using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Media.Audio.Dialogue;

namespace BethesdaMultitool;

/// <summary>Oblivion speaker choices for one original voice file: the actors whose voice race and sex fit it.</summary>
/// <param name="Speakers">Only actors of the opened plugin whose voice folder is the file's race/sex folder.</param>
/// <param name="DeclaredSpeaker">The INFO's mandatory speaker when that actor fits the file (OblivionDialogueSpeakers).</param>
internal sealed record DialogueOblivionSpeakerChoices(IReadOnlyList<DialogueSpeakerOption> Speakers, uint? DeclaredSpeaker)
{
    /// <summary>Reads the plugin's actors and resolves the choices on the caller's worker.</summary>
    /// <param name="records">The session's Oblivion records.</param>
    /// <param name="candidate">The exact voice file the audio panel opened.</param>
    /// <param name="info">The selected INFO from the same records.</param>
    /// <param name="ownerPlugin">The INFO's owning plugin from its header, or null.</param>
    /// <param name="unnamed">The label of an actor with neither FULL nor EDID.</param>
    /// <param name="cancellationToken">Cancels the record walk.</param>
    internal static DialogueOblivionSpeakerChoices Resolve(RecordCollection records, DialogueAudioCandidate candidate,
        DialogueRecord info, string? ownerPlugin, string unnamed, CancellationToken cancellationToken)
    {
        var resolved = OblivionDialogueSpeakers.Resolve(OblivionVoiceActors.Read(records, cancellationToken), candidate,
            info, ownerPlugin, cancellationToken);
        var speakers = resolved.Candidates.Select(actor => new DialogueSpeakerOption(actor.FormId,
                $"{actor.Name ?? actor.EditorId ?? unnamed} [{actor.FormId:X8}]"))
            .OrderBy(speaker => speaker.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToArray();
        cancellationToken.ThrowIfCancellationRequested();
        return new DialogueOblivionSpeakerChoices(speakers, resolved.DeclaredSpeaker);
    }

    /// <summary>Keeps a fitting explicit choice; otherwise only the INFO's declared speaker is selected automatically.</summary>
    internal DialogueSpeakerOption? Select(uint? explicitSpeaker) =>
        Speakers.FirstOrDefault(speaker => speaker.FormId == explicitSpeaker) ??
        Speakers.FirstOrDefault(speaker => speaker.FormId == DeclaredSpeaker);
}
