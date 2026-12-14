using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Script.Conditions;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Actors.Dialogue;

/// <summary>
///     The voice types a dialogue response is heard in, read from who can say it, so the Dialogue audio box finds the
///     line's voice files with no typed voice type (owner, 2026-12-08: "The voice types should be detected
///     automatically."). Each is a VTYP EditorID, the name of a voice folder under sound/voice/&lt;plugin&gt;/. An
///     empty list establishes none, and Find audio then keeps every voice folder's file.
///     <para>
///         Fallout 3 and New Vegas: the INFO's own ANAM speaker when the INFO has no GetIsID or GetIsVoiceType
///         condition (parsed or not). Otherwise the condition groups (<see cref="ConditionGroups.Split" />: OR joins an item to the next, the groups are joined
///         by AND) whose every member is GetIsID or GetIsVoiceType, run on the Subject (the speaker, by
///         <see cref="ConditionRunOn.Of" />) and read positively: such a group allows the voices of its actors and its
///         voice types, and the line allows the voices every such group allows. A group with any other member allows
///         any voice. An actor's voice is the VTCK of the record that supplies its Use Traits group
///         (<see cref="ActorTemplateResolver" />: its own, or the actor its template chain ends at; New Vegas copies
///         the voice under Use Traits for an NPC_ and a CREA alike, NewVegasNewGameConditionRules.GroupOf; Fallout 3:
///         ours), and an NPC_ that stores none takes its race's default voice for its sex, as
///         <see cref="FalloutDialogueSpeakers" /> chooses actors for a voice. An actor or voice type whose name cannot
///         be read (a leveled or missing template, a missing record or VTYP), or groups that allow no voice in common,
///         establish nothing. When the groups establish voices, a differing ANAM speaker's voice joins them (see
///         <see cref="Anam" />).
///     </para>
///     <para>
///         The rule is ours and is not checked against the engine, so Find audio lists every voice of the line when
///         these voice types hold none of its files (DialogueAudioSearchResult.VoiceFallback).
///     </para>
///     <para>
///         Skyrim: the INFO's GetIsVoiceType voice, else its speaker's VTCK (the Dialogue tab's rule before this
///         class). Every other game: none (Oblivion's race and sex folders are not read from its records).
///     </para>
/// </summary>
internal static class DialogueVoiceTypes
{
    /// <summary>The voice types the response can be heard in, in name order; empty when none is established.</summary>
    /// <param name="records">The records the INFO and its actors come from (a selected load order or one file).</param>
    /// <param name="info">The selected INFO.</param>
    /// <param name="cancellationToken">Cancels the condition walk.</param>
    internal static IReadOnlyList<string> Resolve(RecordCollection records, DialogueRecord info,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(info);
        cancellationToken.ThrowIfCancellationRequested();
        return records.Game switch
        {
            BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas => Fallout(records, info, cancellationToken),
            BethesdaGame.Skyrim => Skyrim(records, info),
            _ => []
        };
    }

    private static IReadOnlyList<string> Fallout(RecordCollection records, DialogueRecord info,
        CancellationToken cancellationToken)
    {
        var table = ConditionFunctionTable.For(records.Game);
        var actors = new FalloutActorVoices(records);
        var named = Anam(info, table) is { } speaker ? actors.Voice(speaker) : null;
        var testsSpeaker = info.Conditions.Select(condition => condition.FunctionIndex).Concat(info.ConditionFunctions)
            .Any(function => table.GetName(function) is "GetIsID" or "GetIsVoiceType");
        if (!testsSpeaker)
        {
            return named is { } spoken ? [spoken] : [];
        }

        HashSet<string>? allowed = null;
        foreach (var (start, count) in ConditionGroups.Split(info.Conditions))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (GroupVoices(info.Conditions, start, count, table, actors, records.Game) is not { } group)
            {
                continue;
            }

            if (allowed is null)
            {
                allowed = group;
            }
            else
            {
                allowed.IntersectWith(group);
            }
        }

        if (allowed is not { Count: > 0 })
        {
            // The conditions establish no voice: any voice, not the ANAM's alone (New Vegas's Tops Promoter line:
            // GetIsID of a spawn point drawn from a leveled list, its file in another voice than its ANAM's).
            return [];
        }
        if (named is { } joined)
        {
            allowed.Add(joined);
        }
        return allowed.Order(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    /// <summary>
    ///     The ANAM speaker: the record-local speaker when no GetIsID condition names it (the parse fills that field with
    ///     the ANAM, else with the first GetIsID's actor). The game's line chooser never tests ANAM
    ///     (NewVegasNewGameConditionRules), but a line's file is filed under the ANAM actor's voice: of New Vegas's lines
    ///     whose one required GetIsID character and differing ANAM actor have different voices, 192 hold their files in
    ///     the ANAM actor's voice only and none in the GetIsID actor's only (FalloutNV.esm and Voices1, December 14,
    ///     2026; 167 of them are ending slides the narrator reads). So beside the INFO's own speaker test its voice is one
    ///     more voice the line's file can be in. Null without one.
    /// </summary>
    private static uint? Anam(DialogueRecord info, ConditionFunctionTable table)
    {
        if (info.LocalAttribution?.SpeakerFormId is not { } local || local == 0)
        {
            return null;
        }

        return info.Conditions.Any(condition => condition.Parameter1 == local &&
            table.GetName(condition.FunctionIndex) is "GetIsID") ? null : local;
    }

    /// <summary>The voices one OR group allows, or null when it allows any voice or names one that cannot be read.</summary>
    private static HashSet<string>? GroupVoices(IReadOnlyList<DialogueCondition> conditions, int start, int count,
        ConditionFunctionTable table, FalloutActorVoices actors, BethesdaGame game)
    {
        var voices = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = start; index < start + count; index++)
        {
            var condition = conditions[index];
            if (!IsPositiveSubjectTest(condition, game))
            {
                return null;
            }

            var voice = table.GetName(condition.FunctionIndex) switch
            {
                "GetIsID" => actors.Voice(condition.Parameter1),
                "GetIsVoiceType" => actors.VoiceName(condition.Parameter1),
                _ => null
            };
            if (voice is null)
            {
                return null;
            }

            voices.Add(voice);
        }

        return voices;
    }

    /// <summary>
    ///     A yes-or-no test of the speaker that reads "is": run on the Subject by the shared rule
    ///     (<see cref="ConditionRunOn.Of" />, which reads type bit 0x02 as Run On Target in the 20-byte layout of
    ///     both games, as <see cref="ConditionGroups.LoneSubjectGetIsId" /> does), a stored FormID parameter, and a
    ///     numeric comparison <see cref="ConditionPhrases.Polarity" /> reads as true.
    /// </summary>
    private static bool IsPositiveSubjectTest(DialogueCondition condition, BethesdaGame game) =>
        ConditionRunOn.Of(condition, game) == ConditionRunOn.Subject && condition.Parameter1 != 0 &&
        condition.Parameter1String is null && ConditionPhrases.Polarity(condition) == true;

    private static IReadOnlyList<string> Skyrim(RecordCollection records, DialogueRecord info)
    {
        var voiceId = info.SpeakerVoiceTypeFormId ??
                      records.Npcs.FirstOrDefault(npc => npc.FormId == info.SpeakerFormId)?.VoiceType;
        var voice = voiceId is { } id ? records.VoiceTypes.FirstOrDefault(item => item.FormId == id)?.EditorId : null;
        return string.IsNullOrWhiteSpace(voice) ? [] : [voice];
    }

    /// <summary>Reads Fallout 3 and New Vegas actors' voices, walking a template chain only when an actor has one.</summary>
    private sealed class FalloutActorVoices(RecordCollection records)
    {
        private ActorTemplateResolver? _templates;

        private ActorTemplateResolver Templates => _templates ??= new ActorTemplateResolver(records);

        /// <summary>The voice of an NPC_ or CREA, or null when it cannot be read.</summary>
        internal string? Voice(uint actor)
        {
            if (records.Npcs.LastOrDefault(npc => npc.FormId == actor) is { } npc)
            {
                return NpcVoice(npc);
            }

            return records.Creatures.LastOrDefault(creature => creature.FormId == actor) is { } creature
                ? CreatureVoice(creature)
                : null;
        }

        /// <summary>A VTYP's EditorID, or null when the record or its name is missing.</summary>
        internal string? VoiceName(uint? voiceType)
        {
            if (voiceType is not { } id || id == 0)
            {
                return null;
            }

            var name = records.VoiceTypes.LastOrDefault(voice => voice.FormId == id)?.EditorId;
            return string.IsNullOrWhiteSpace(name) ? null : name;
        }

        private string? NpcVoice(NpcRecord npc)
        {
            var supplier = npc;
            if (npc.Template is > 0)
            {
                var traits = Templates.Resolve(npc.FormId, false, ActorTemplateGroup.UseTraits);
                if (!traits.IsResolved || traits.SourceActor is not { } source ||
                    records.Npcs.LastOrDefault(record => record.FormId == source) is not { } inherited)
                {
                    return null;
                }

                supplier = inherited;
            }

            var voice = supplier.VoiceType;
            if (voice is null or 0 && supplier.Stats is { } stats && supplier.Race is { } raceId &&
                records.Races.LastOrDefault(race => race.FormId == raceId) is { } race)
            {
                voice = (stats.Flags & 1) != 0 ? race.FemaleVoiceFormId : race.MaleVoiceFormId;
            }

            return VoiceName(voice);
        }

        private string? CreatureVoice(CreatureRecord creature)
        {
            var supplier = creature;
            if (creature.Template is > 0)
            {
                var traits = Templates.Resolve(creature.FormId, true, ActorTemplateGroup.UseTraits);
                if (!traits.IsResolved || traits.SourceActor is not { } source ||
                    records.Creatures.LastOrDefault(record => record.FormId == source) is not { } inherited)
                {
                    return null;
                }

                supplier = inherited;
            }

            return VoiceName(supplier.VoiceType);
        }
    }
}
