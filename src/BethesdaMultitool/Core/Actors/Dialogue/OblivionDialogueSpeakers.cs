using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Plugin;
using BethesdaMultitool.Core.Media.Audio.Dialogue;

namespace BethesdaMultitool.Core.Actors.Dialogue;

/// <summary>Oblivion actors whose voice fits one original voice file, and the INFO's one mandatory declared speaker.</summary>
/// <param name="Candidates">Actors whose voice race and sex give the file's race/sex folder, restricted to the
/// declared speaker when the INFO declares one.</param>
/// <param name="DeclaredSpeaker">The declared speaker when that actor is a candidate; otherwise null.</param>
/// <remarks>
///     <para>
///         The declared speaker is OUR reading of the INFO's conditions, not read from Oblivion.exe: one GetIsID
///         (function 72) that every evaluation must pass, on the subject, true for the actor and false for any other.
///         A condition with the Or flag (type 0x01), or after one, belongs to an OR chain and declares nothing (both
///         ends, as <see cref="FalloutDialogueSpeakers" /> reads them). Type 0x02 is xEdit's "Run on target" for
///         Oblivion: 1,170 of the 2,424 such GetIsID conditions in Oblivion.esm name the Player, the dialogue's
///         target, so they never name the speaker. The shared positive test (<see cref="DialogueSpeakerBinding" />)
///         refuses a global comparison (0x04), a negative or unprovable comparison and nonzero bytes 20 to 23 (7
///         GetIsID conditions of Oblivion.esm store 1 there; their meaning is not known, so they declare nothing).
///         Two different such speakers contradict each other and declare nothing.
///     </para>
///     <para>
///         ⚠ <see cref="DialogueRecord.SpeakerFormId" /> is not used: OblivionDialogueExtractor takes the first
///         positive GetIsID there, OR-chain and target ones included. Of the 19,182 voiced INFOs of Oblivion.esm it
///         differs from this reading on 324 and names someone where this reading names nobody on 642 (measured,
///         TestOutput/foundation-actors-20261130/oblivion-voice-speaker/evidence/records). The extractor also skips
///         the older 20-byte CTDT conditions (45 INFOs of Oblivion.esm, 72 conditions): such an INFO has no
///         conditions here, so it declares no speaker and offers every voice-compatible actor.
///     </para>
///     <para>
///         Measured on Oblivion.esm read as the extractor reads it: 13,909 of 19,278 INFOs declare one speaker by
///         this rule (13,908 of them an NPC_ of the master) and 1 declares two different ones; of the 13,874 voiced
///         ones with an NPC_ speaker, 13,872 have a voice file under that actor's folder
///         (<see cref="OblivionVoiceActors" />).
///     </para>
/// </remarks>
internal sealed record OblivionDialogueSpeakers(IReadOnlyList<OblivionVoiceActors.Actor> Candidates, uint? DeclaredSpeaker)
{
    /// <summary>Oblivion's CTDA type flag "Run on target" (xEdit's name; measured above, not read in Oblivion.exe).</summary>
    internal const byte RunOnTargetFlag = 0x02;

    /// <summary>Matches one original Oblivion response's voice file to actors of the same plugin's records.</summary>
    /// <param name="voices">The plugin's NPC_ and RACE facts.</param>
    /// <param name="candidate">The exact voice file the audio panel opened.</param>
    /// <param name="info">The INFO the response belongs to, from the same records.</param>
    /// <param name="ownerPlugin">The INFO's owning plugin from its header (the voice folder's plugin), or null.</param>
    /// <param name="cancellationToken">Cancels the actor walk.</param>
    /// <returns>Compatible actors and the declared speaker; empty when the file is not this response's.</returns>
    internal static OblivionDialogueSpeakers Resolve(OblivionVoiceActors voices, DialogueAudioCandidate candidate,
        DialogueRecord info, string? ownerPlugin, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(voices);
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(info);
        cancellationToken.ThrowIfCancellationRequested();
        if (!MatchesResponse(candidate, info, ownerPlugin) ||
            !TryParseVoice(candidate.VoiceType, out var folder, out var female))
        {
            return new OblivionDialogueSpeakers([], null);
        }

        var declared = MandatorySpeaker(info);
        List<OblivionVoiceActors.Actor> choices = [];
        foreach (var actor in voices.Actors)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (declared is { } speaker && actor.FormId != speaker)
            {
                continue;
            }

            if (actor.IsFemale == female &&
                string.Equals(voices.VoiceFolder(actor), folder, StringComparison.OrdinalIgnoreCase))
            {
                choices.Add(actor);
            }
        }

        return new OblivionDialogueSpeakers(choices.AsReadOnly(), choices.Count == 0 ? null : declared);
    }

    /// <summary>The INFO's one mandatory subject GetIsID speaker, or null when none or several are declared.</summary>
    internal static uint? MandatorySpeaker(DialogueRecord info)
    {
        ArgumentNullException.ThrowIfNull(info);
        uint? speaker = null;
        for (var index = 0; index < info.Conditions.Count; index++)
        {
            var condition = info.Conditions[index];
            if (condition.IsOr || (index > 0 && info.Conditions[index - 1].IsOr) || !IsPositiveSubjectGetIsId(condition))
            {
                continue;
            }

            if (speaker is { } earlier && earlier != condition.Parameter1)
            {
                return null;
            }

            speaker = condition.Parameter1;
        }

        return speaker;
    }

    /// <summary>The shared positive subject test, also refusing Oblivion's Run on target flag and a string operand.</summary>
    internal static bool IsPositiveSubjectGetIsId(DialogueCondition condition) =>
        (condition.Type & RunOnTargetFlag) == 0 && condition.Parameter1String is null &&
        DialogueSpeakerBinding.IsPositiveSubjectGetIsId(condition);

    /// <summary>The file must be this INFO's: the header's owning plugin, the 24-bit INFO and one stored response.</summary>
    internal static bool MatchesResponse(DialogueAudioCandidate candidate, DialogueRecord info, string? ownerPlugin) =>
        !string.IsNullOrWhiteSpace(ownerPlugin) &&
        string.Equals(candidate.Plugin, ownerPlugin, StringComparison.OrdinalIgnoreCase) &&
        (candidate.OriginalInfoFormId & 0x00FFFFFF) == (info.FormId & 0x00FFFFFF) &&
        info.Responses.Count(response => response.ResponseNumber == candidate.ResponseNumber) == 1;

    /// <summary>Splits Oblivion's "race/sex" voice identity (DialogueAudioIndex); anything else is refused.</summary>
    internal static bool TryParseVoice(string voiceType, out string race, out bool female)
    {
        race = string.Empty;
        female = false;
        var separator = voiceType.IndexOf('/');
        if (separator <= 0 || separator != voiceType.LastIndexOf('/'))
        {
            return false;
        }

        var sex = voiceType[(separator + 1)..];
        if (!sex.Equals("m", StringComparison.OrdinalIgnoreCase) && !sex.Equals("f", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        race = voiceType[..separator];
        female = sex.Equals("f", StringComparison.OrdinalIgnoreCase);
        return !string.IsNullOrWhiteSpace(race);
    }
}
