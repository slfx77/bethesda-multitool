using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Media.Audio.Dialogue;
using BethesdaMultitool.Core.Semantic.LoadOrder;

namespace BethesdaMultitool;

/// <summary>Display choices from the actual response voice, without treating a generic voice as actor identity.</summary>
/// <param name="Speakers">Only actors compatible with the selected original audio candidate.</param>
/// <param name="DeclaredSpeaker">An unambiguous compatible attribution from the selected INFO.</param>
internal sealed record DialogueFalloutSpeakerChoices(IReadOnlyList<DialogueSpeakerOption> Speakers, uint? DeclaredSpeaker)
{
    /// <summary>Resolves and sorts metadata on the caller's source-owned worker.</summary>
    internal static DialogueFalloutSpeakerChoices Resolve(LoadOrderSelectionView selection,
        DialogueAudioCandidate candidate, DialogueRecord info, string unnamed, CancellationToken cancellationToken)
    {
        var resolved = FalloutDialogueSpeakers.Resolve(selection, candidate, info, cancellationToken);
        var speakers = resolved.Candidates.Select(npc => new DialogueSpeakerOption(npc.FormId,
                $"{npc.FullName ?? npc.EditorId ?? unnamed} [{npc.FormId:X8}]"))
            .OrderBy(speaker => speaker.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToArray();
        cancellationToken.ThrowIfCancellationRequested();
        return new DialogueFalloutSpeakerChoices(speakers, resolved.DeclaredSpeaker);
    }

    /// <summary>Keeps a compatible explicit choice; otherwise only a record attribution may select automatically.</summary>
    internal DialogueSpeakerOption? Select(uint? explicitSpeaker) =>
        Speakers.FirstOrDefault(speaker => speaker.FormId == explicitSpeaker) ??
        Speakers.FirstOrDefault(speaker => speaker.FormId == DeclaredSpeaker);
}
