using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Plugin;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Media.Audio.Dialogue;
using BethesdaMultitool.Core.Semantic.LoadOrder;

namespace BethesdaMultitool.Core.Actors.Dialogue;

/// <summary>Voice-compatible manual choices and an independently established mandatory INFO speaker.</summary>
/// <param name="Candidates">Selected physical NPC records; a shared voice never establishes the speaker.</param>
/// <param name="DeclaredSpeaker">A compatible actor declared locally by INFO, or null without a compatible declaration.</param>
internal sealed record FalloutDialogueSpeakers(IReadOnlyList<NpcRecord> Candidates, uint? DeclaredSpeaker)
{
    /// <summary>Matches one original response to selected FO3/FNV actors without evaluating quest conditions.</summary>
    /// <param name="selection">The completed physical winner view that owns the INFO and actors.</param>
    /// <param name="candidate">The exact audio candidate chosen by the voice browser.</param>
    /// <param name="info">The INFO object from that selected view, not a captured or copied attribution.</param>
    /// <param name="cancellationToken">Cancels actor enumeration.</param>
    /// <returns>Compatible actors, restricted to a mandatory declared speaker when present; empty on an unproved identity.</returns>
    /// <remarks>Builds lookup tables once, then follows the existing bounded traits chain for each actor.</remarks>
    internal static FalloutDialogueSpeakers Resolve(LoadOrderSelectionView selection, DialogueAudioCandidate candidate,
        DialogueRecord info, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(info);
        cancellationToken.ThrowIfCancellationRequested();
        var records = selection.Records;
        var identity = ActorSourceIdentity.FromSelectedView(selection);
        if (records.Game is not (BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas) ||
            !records.Dialogues.Any(record => ReferenceEquals(record, info)) ||
            !IsWinner(identity, info.FormId, "INFO", info.Offset) ||
            !MatchesResponse(selection, candidate, info, cancellationToken))
        {
            return new([], null);
        }

        var declared = MandatorySpeaker(info);
        var npcs = records.Npcs.ToDictionary(record => record.FormId);
        var races = records.Races.ToDictionary(record => record.FormId);
        var voices = records.VoiceTypes.ToDictionary(record => record.FormId);
        ActorTemplateResolver? templates = null;
        List<NpcRecord> choices = [];
        foreach (var npc in records.Npcs)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (declared is { } speaker && npc.FormId != speaker ||
                !IsWinner(identity, npc.FormId, "NPC_", npc.Offset))
            {
                continue;
            }
            if (npc.Stats is null && npc.Template is > 0)
            {
                continue;
            }
            var effective = npc;
            if (((npc.Stats?.TemplateFlags ?? 0) & (ushort)ActorTemplateGroup.UseTraits) != 0)
            {
                templates ??= new ActorTemplateResolver(records, identity);
                var traits = templates.Resolve(npc.FormId, false, ActorTemplateGroup.UseTraits);
                if (!traits.IsResolved || traits.SourceActor is not { } sourceActor ||
                    !npcs.TryGetValue(sourceActor, out effective) ||
                    traits.Chain.Any(hop => !npcs.TryGetValue(hop.FormId, out var member) ||
                        !IsWinner(identity, member.FormId, "NPC_", member.Offset)))
                {
                    continue;
                }
            }
            var voiceId = effective.VoiceType;
            if (voiceId is null or 0 && effective.Stats is { } stats && effective.Race is { } raceId &&
                races.TryGetValue(raceId, out var race) && IsWinner(identity, raceId, "RACE", race.Offset))
            {
                voiceId = (stats.Flags & 1) != 0 ? race.FemaleVoiceFormId : race.MaleVoiceFormId;
            }
            if (voiceId is { } id && voices.TryGetValue(id, out var voice) &&
                IsWinner(identity, id, "VTYP", voice.Offset) && !string.IsNullOrWhiteSpace(voice.EditorId) &&
                string.Equals(voice.EditorId, candidate.VoiceType, StringComparison.OrdinalIgnoreCase))
            {
                choices.Add(npc);
            }
        }
        return new(choices.AsReadOnly(), choices.Count == 0 ? null : declared);
    }

    /// <summary>Requires the defining plugin's voice directory, physical INFO local ID and one authored response slot.</summary>
    private static bool MatchesResponse(LoadOrderSelectionView selection, DialogueAudioCandidate candidate,
        DialogueRecord info, CancellationToken cancellationToken)
    {
        var origin = LoadOrderAudioOrigin.Resolve(info, selection.Index, null, false);
        var owner = selection.Order.GetOwner(info.FormId);
        return origin.UsePluginHeader && origin.RecordPath is not null && !string.IsNullOrWhiteSpace(owner) &&
            info.AudioSourceResponseNumbers.Count == 0 && !string.IsNullOrWhiteSpace(candidate.VoiceType) &&
            string.Equals(owner, candidate.Plugin, StringComparison.OrdinalIgnoreCase) &&
            (origin.InfoFormId & 0x00FFFFFF) == (candidate.OriginalInfoFormId & 0x00FFFFFF) &&
            info.Responses.Count(response => response.ResponseNumber == candidate.ResponseNumber) == 1 &&
            DialogueAudioIndex.Create([candidate.Audio], cancellationToken).Entries.Any(parsed =>
                string.Equals(parsed.Plugin, candidate.Plugin, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(parsed.VoiceType, candidate.VoiceType, StringComparison.OrdinalIgnoreCase) &&
                parsed.OriginalInfoFormId == candidate.OriginalInfoFormId &&
                parsed.ResponseNumber == candidate.ResponseNumber);
    }

    /// <summary>Ignores inherited topic/capture labels and both ends of every OR chain.</summary>
    private static uint? MandatorySpeaker(DialogueRecord info)
    {
        var local = info.LocalAttribution?.SpeakerFormId;
        if (!info.ConditionFunctions.Contains(DialogueSpeakerBinding.GetIsIdFunctionIndex) &&
            !info.Conditions.Any(condition => condition.FunctionIndex == DialogueSpeakerBinding.GetIsIdFunctionIndex))
        {
            // Without GetIsID, this plugin-local field can only have come from ANAM.
            return local is > 0 ? local : null;
        }
        List<DialogueCondition> mandatory = [];
        for (var index = 0; index < info.Conditions.Count; index++)
        {
            var condition = info.Conditions[index];
            if (!condition.IsOr && (index == 0 || !info.Conditions[index - 1].IsOr) &&
                condition.Parameter1String is null && DialogueSpeakerBinding.IsPositiveSubjectGetIsId(condition))
            {
                mandatory.Add(condition);
            }
        }
        return mandatory.Count == 0 ? null : DialogueSpeakerBinding.GetExactSpeaker(info with
        {
            SpeakerFormId = local, Conditions = mandatory
        });
    }

    /// <summary>Rejects unparsed, deleted, ambiguous, type-conflicted or clamped physical records.</summary>
    private static bool IsWinner(ActorSourceIdentity identity, uint id, string signature, long offset) =>
        identity.ResolveWinningRecord?.Invoke(id) is { } winner && winner.Signature == signature && winner.Offset == offset;
}
