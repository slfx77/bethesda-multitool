using System.Text.Json;
using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.Core.Media.Audio.Lip;
using BethesdaMultitool.Core.Media.Audio.Dialogue;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.CLI.Commands.Dialogue;

/// <summary>
///     The native branch of the existing speech probe: one sample at one --time, or a frame sequence at several
///     --time values or every --interval step; the CPU contract remains independent.
/// </summary>
internal static class DialogueSpeakNativeCapture
{
    /// <summary>Refuses combinations that cannot describe one complete source-bound native actor.</summary>
    internal static string? Validate(DialogueSpeakRequest request)
    {
        if (request.HeadSettingsIni is not null && (string.IsNullOrWhiteSpace(request.HeadSettingsIni) ||
            !request.Gpu || DialogueAudioPayload.IsFuz(request.Lip)))
        {
            return CliText.Get("Cli_DialogueSpeak_HeadSettingsUsage");
        }
        if (!string.IsNullOrWhiteSpace(request.Lip) && DialogueAudioPayload.IsFuz(request.Lip) &&
            (!request.Gpu || string.IsNullOrWhiteSpace(request.Source)))
        {
            return "A FUZ speech input requires --gpu and its catalog path inside --source.";
        }
        if (!request.Gpu)
        {
            return request.NpcFormId.HasValue ? "--npc requires --gpu." : null;
        }
        if (request.NpcFormId is null or 0)
        {
            return "--gpu requires one nonzero --npc FormID.";
        }
        if (request.Masters.Count == 0 || request.SpeechDelaySeconds.HasValue)
        {
            return "--gpu requires ordered --master sources, without --speech-delay.";
        }
        if (request.Parts.Count != 0 || request.Meshes is not null)
        {
            return "--gpu composes the selected full actor; --part, --human-parts and --meshes are unsupported.";
        }
        // One --time keeps the single sample; several --time values or an --interval render a frame sequence of the
        // same prepared actor, each posed at its own exact audio time. The general checks below require one of them.
        if (request.Times.Any(static time => !double.IsFinite(time) || time < 0))
        {
            return "--gpu requires finite, nonnegative --time values.";
        }
        try
        {
            foreach (var time in request.Times)
            {
                _ = TimeSpan.FromSeconds(time);
            }
        }
        catch (OverflowException)
        {
            return "--gpu --time exceeds the supported audio-position range.";
        }
        return string.IsNullOrWhiteSpace(request.Output) ? "--gpu requires --output." : null;
    }

    /// <summary>Admits the selected game's native speech input before settings IO; only FNV accepts an explicit INI.</summary>
    /// <param name="game">The game identified by the loaded original plugin selection.</param>
    /// <param name="hasFuz">Whether the input is an original cataloged Skyrim FUZ.</param>
    /// <param name="hasHeadSettings">Whether the caller explicitly selected an INI snapshot.</param>
    /// <exception cref="NotSupportedException">The game, voice container or settings source is outside the witnessed route.</exception>
    internal static void ValidateSourceProfile(BethesdaGame game, bool hasFuz, bool hasHeadSettings)
    {
        if (game is not (BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas or BethesdaGame.Skyrim) ||
            (game == BethesdaGame.Skyrim) != hasFuz)
        {
            throw new NotSupportedException("Native speech requires FO3/FNV PC sources with a LIP, or original Skyrim sources with a cataloged FUZ.");
        }
        if (hasHeadSettings && game != BethesdaGame.FalloutNewVegas)
        {
            throw new NotSupportedException("Explicit head-settings INI snapshots are supported only for the witnessed FNV PC profile.");
        }
    }

    /// <summary>Reads the exact cataloged FUZ and its own embedded grid; another voice or LIP is never substituted.</summary>
    internal static (DialogueAudioCandidate Candidate, byte[] Bytes, byte[] LipBytes, LipTimeline Timeline) ReadFuz(
        IGameFileSystem source, string path, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        cancellationToken.ThrowIfCancellationRequested();
        var candidates = DialogueAudioIndex.Create(source.EnumerateFiles("sound/voice/"), cancellationToken).Entries
            .Where(candidate => DialogueAudioPayload.IsFuz(candidate.Audio.Path) &&
                string.Equals(candidate.Audio.Path.Replace('\\', '/'), path.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase))
            .Take(2).ToArray();
        if (candidates.Length != 1)
            throw new NotSupportedException("The FUZ path must identify one original cataloged voice response.");
        var candidate = candidates[0];
        var read = source.TryReadAllBytesBounded(candidate.Audio.Path, DialogueAudioPayload.ReadLimit(candidate.Audio.Path))
            ?? throw new InvalidDataException("The selected FUZ is missing or exceeds its read limit.");
        cancellationToken.ThrowIfCancellationRequested();
        var payload = DialogueAudioPayload.Create(candidate.Audio, read, cancellationToken);
        var (timeline, error) = payload.ReadEmbeddedLip(cancellationToken);
        if (timeline is null)
            throw new NotSupportedException(error ?? "The selected FUZ has no embedded speech timeline.");
        return (candidate, read.Data, payload.Container!.Lip.ToArray(), timeline);
    }

    /// <summary>Joins the voice's plugin-local identity to one winning original INFO, its response and explicit actor.</summary>
    internal static LoadOrderRecordVersion ValidateOriginalSkyrimResponse(DialogueAudioCandidate candidate,
        LoadOrderSelectionView selected, uint speaker, string actorVoice, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (selected.Records.Game != BethesdaGame.Skyrim || selected.Order.MissingMasters.Count != 0)
            throw new NotSupportedException("A native FUZ speech sample requires complete selected original Skyrim sources.");
        var identities = selected.Index.Records.Values.Where(entry =>
                string.Equals(entry.OwnerPlugin, candidate.Plugin, StringComparison.OrdinalIgnoreCase) &&
                (entry.LoadOrderFormId & 0x00FFFFFF) == (candidate.OriginalInfoFormId & 0x00FFFFFF))
            .Take(2).ToArray();
        if (identities.Length != 1)
            throw new NotSupportedException("The FUZ has no unique supported winning INFO in the selected plugin namespace.");
        var identity = identities[0];
        if (identity.DeletedByWinner || identity.TypeConflict || identity.HasAmbiguousWinningRecords ||
            identity.Winner.WasClamped || identity.Winner.Signature != "INFO")
            throw new NotSupportedException("The FUZ has no unique supported winning INFO in the selected plugin namespace.");
        var infos = selected.Records.Dialogues.Where(info => info.FormId == identity.LoadOrderFormId).Take(2).ToArray();
        if (infos.Length != 1)
            throw new NotSupportedException("The selected winning INFO has no unique decoded dialogue response.");
        var info = infos[0];
        var origin = LoadOrderAudioOrigin.Resolve(info, selected.Index, null, true);
        if (!origin.UsePluginHeader || origin.RecordPath is null ||
            (origin.InfoFormId & 0x00FFFFFF) != (candidate.OriginalInfoFormId & 0x00FFFFFF) ||
            info.Responses.Select((response, index) => index < info.AudioSourceResponseNumbers.Count
                ? info.AudioSourceResponseNumbers[index] : response.ResponseNumber)
                .Count(number => number == candidate.ResponseNumber) != 1)
            throw new NotSupportedException("The selected INFO does not own that original response number.");
        ActorSpeechScenePreparation.ValidateOriginalSkyrimVoice(candidate,
            new DialogueAudioIdentity(identity.OwnerPlugin!, origin.InfoFormId, candidate.ResponseNumber),
            speaker, info.SpeakerFormId is > 0 ? info.SpeakerFormId : null, actorVoice);
        return identity.Winner;
    }

    /// <summary>Reuses selected-source preparation and the existing native owner without opening a window.</summary>
    internal static async Task<int> RunAsync(DialogueSpeakRequest request, (byte[] Bytes, string Locator) lip,
        LipTimeline timeline, TextWriter output, TextWriter error, CancellationToken cancellationToken,
        (DialogueAudioCandidate Candidate, byte[] Bytes)? fuz = null)
    {
        if (WindowsNativeCapture.Backend is { } native)
        {
            return await native.DialogueSpeakAsync(request, lip, timeline, output, error, fuz, cancellationToken)
                .ConfigureAwait(false);
        }

        cancellationToken.ThrowIfCancellationRequested();
        await error.WriteLineAsync("dialogue speak: --gpu requires the Windows native build; no CPU fallback was rendered.")
            .ConfigureAwait(false);
        return 1;
    }

    /// <summary>Records the exact immutable values used, independently of renderer availability or translated captions.</summary>
    internal static void WriteHeadSettings(Utf8JsonWriter writer, FnvSpeechHeadSettings settings)
    {
        writer.WriteStartObject("headSettings");
        writer.WriteString("source", settings.SourcePath is null ? "engine-defaults" : "explicit-ini");
        writer.WriteString("path", settings.SourcePath);
        writer.WriteString("sha256", settings.SourceSha256);
        writer.WriteNumber("pitch", settings.Pitch);
        writer.WriteNumber("roll", settings.Roll);
        writer.WriteNumber("yaw", settings.Yaw);
        writer.WriteString("precedence", "No automatic installation precedence is inferred.");
        writer.WriteEndObject();
    }
}
