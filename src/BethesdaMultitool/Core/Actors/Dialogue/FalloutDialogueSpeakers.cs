using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Plugin;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Media.Audio.Dialogue;
using BethesdaMultitool.Core.Semantic.LoadOrder;

namespace BethesdaMultitool.Core.Actors.Dialogue;

/// <summary>Voice-compatible manual choices and an independently established mandatory INFO speaker.</summary>
/// <param name="Candidates">Selected physical NPC records; a shared voice never establishes the speaker.</param>
/// <param name="DeclaredSpeaker">
///     The one compatible actor among those the INFO itself declares (its mandatory GetIsID subject, a spawn point drawn
///     whole from a leveled list standing for that list's actors, and a differing local ANAM speaker); otherwise null.
/// </param>
internal sealed record FalloutDialogueSpeakers(IReadOnlyList<NpcRecord> Candidates, uint? DeclaredSpeaker)
{
    private const int MaximumListDepth = 16;

    /// <summary>
    ///     The template groups that decide what a spawned actor looks like: face, race, hair and voice (traits), what it
    ///     wears (inventory) and its skeleton (model and animation).
    /// </summary>
    private static readonly ActorTemplateGroup[] LookGroups =
        [ActorTemplateGroup.UseTraits, ActorTemplateGroup.UseInventory, ActorTemplateGroup.UseModelAnimation];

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

        var npcs = records.Npcs.ToDictionary(record => record.FormId);
        var races = records.Races.ToDictionary(record => record.FormId);
        var voices = records.VoiceTypes.ToDictionary(record => record.FormId);
        var templates = new Lazy<ActorTemplateResolver>(() => new ActorTemplateResolver(records, identity),
            LazyThreadSafetyMode.None);
        // A declared spawn point drawn whole from a leveled list (New Vegas's Tops Promoter: GetIsID of
        // VStreetTopsPromoterSpawnPoint02, whose traits, inventory and model come from VarStreetTopsPromoter02): the
        // game draws one of the list's actors, so those actors are the choices, and the voice file tells them apart.
        HashSet<uint>? allowed = null;
        if (DeclaredActors(info) is { } declared)
        {
            allowed = [];
            foreach (var id in declared)
            {
                if (SpawnedActors(id, records, npcs, identity, templates.Value) is { } spawned)
                {
                    allowed.UnionWith(spawned);
                }
                else
                {
                    allowed.Add(id);
                }
            }
        }
        List<NpcRecord> choices = [];
        foreach (var npc in records.Npcs)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (allowed?.Contains(npc.FormId) == false || !IsWinner(identity, npc.FormId, "NPC_", npc.Offset))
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
                var traits = templates.Value.Resolve(npc.FormId, false, ActorTemplateGroup.UseTraits);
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
        // Only a declaration chooses; then the line's voice must leave exactly one of the declared actors.
        uint? chosen = null;
        if (allowed is not null && choices.Count == 1)
        {
            chosen = choices[0].FormId;
        }
        return new(choices.AsReadOnly(), chosen);
    }

    /// <summary>
    ///     The actors a declared spawn point can be drawn as: when its traits, inventory and model all come from one
    ///     leveled NPC list, that list's actors (nested lists followed), each a physical winner; otherwise null, and the
    ///     declared actor itself is the only choice.
    /// </summary>
    private static HashSet<uint>? SpawnedActors(uint declared, RecordCollection records,
        Dictionary<uint, NpcRecord> npcs, ActorSourceIdentity identity, ActorTemplateResolver templates)
    {
        if (!npcs.TryGetValue(declared, out var spawn) || spawn.Template is not > 0 ||
            !IsWinner(identity, declared, "NPC_", spawn.Offset))
        {
            return null;
        }

        uint? listId = null;
        foreach (var group in LookGroups)
        {
            var look = templates.Resolve(declared, false, group);
            if (look.Status != "LeveledTemplate" || look.UnresolvedFormId is not { } id || listId is { } first && first != id ||
                look.Chain.Any(hop => !npcs.TryGetValue(hop.FormId, out var member) ||
                    !IsWinner(identity, member.FormId, "NPC_", member.Offset)))
            {
                return null;
            }

            listId = id;
        }

        var lists = records.LeveledLists.Where(list => list.ListType == "LVLN")
            .GroupBy(list => list.FormId).ToDictionary(group => group.Key, group => group.Last());
        var actors = new HashSet<uint>();
        var seen = new HashSet<uint>();
        var pending = new Queue<(uint Id, int Depth)>([(listId!.Value, 0)]);
        while (pending.TryDequeue(out var item))
        {
            if (item.Depth >= MaximumListDepth || !seen.Add(item.Id) || !lists.TryGetValue(item.Id, out var list) ||
                !IsWinner(identity, item.Id, "LVLN", list.Offset))
            {
                continue;
            }

            foreach (var entry in list.Entries)
            {
                if (npcs.ContainsKey(entry.FormId)) actors.Add(entry.FormId);
                else pending.Enqueue((entry.FormId, item.Depth + 1));
            }
        }

        return actors;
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

    /// <summary>
    ///     The actors the INFO itself declares: the subject of its mandatory GetIsID and, when its local ANAM names another
    ///     actor, that actor too. The game's line chooser never tests ANAM, but a line's file is filed under the ANAM
    ///     actor's voice: of New Vegas's lines whose one required GetIsID character and differing ANAM actor have
    ///     different voices, 192 hold their files in the ANAM actor's voice only, none in the GetIsID actor's only, and 2
    ///     have none (FalloutNV.esm and Voices1, December 14, 2026). 167 of the 192 are ending slides the narrator reads,
    ///     filed under the slide subject's voice, so the ANAM actor is not always the voice heard. The Tops Promoter line
    ///     is the other way round (ANAM VStreetTopsPromoter02, its file in its spawn point's list actor's voice), so the
    ///     line's voice file tells the declared actors apart.
    ///     Ignores inherited topic/capture labels and both ends of every OR chain; null when nothing is declared.
    /// </summary>
    private static uint[]? DeclaredActors(DialogueRecord info)
    {
        var local = info.LocalAttribution?.SpeakerFormId is { } speaker and > 0 ? speaker : (uint?)null;
        if (!info.ConditionFunctions.Contains(DialogueSpeakerBinding.GetIsIdFunctionIndex) &&
            !info.Conditions.Any(condition => condition.FunctionIndex == DialogueSpeakerBinding.GetIsIdFunctionIndex))
        {
            // Without GetIsID, this plugin-local field can only have come from ANAM.
            return local is { } anam ? [anam] : null;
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
        if (mandatory.Count == 0)
        {
            return null;
        }
        var subject = DialogueSpeakerBinding.GetExactSpeaker(info with { SpeakerFormId = null, Conditions = mandatory });
        if (subject is not { } required)
        {
            return null;
        }
        // The parser keeps ANAM here, else the first GetIsID: a local speaker that no GetIsID names is a stored ANAM.
        return local is { } named && named != required && !info.Conditions.Any(condition =>
            condition.FunctionIndex == DialogueSpeakerBinding.GetIsIdFunctionIndex && condition.Parameter1 == named)
            ? [required, named]
            : [required];
    }

    /// <summary>Rejects unparsed, deleted, ambiguous, type-conflicted or clamped physical records.</summary>
    private static bool IsWinner(ActorSourceIdentity identity, uint id, string signature, long offset) =>
        identity.ResolveWinningRecord?.Invoke(id) is { } winner && winner.Signature == signature && winner.Offset == offset;
}
