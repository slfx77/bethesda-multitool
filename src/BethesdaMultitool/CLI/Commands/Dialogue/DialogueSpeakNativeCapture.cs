using System.Text.Json;
using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.Core.Media.Audio.Lip;
using BethesdaMultitool.Core.Media.Audio.Dialogue;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Core.Vfs;
#if WINDOWS_GUI
using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
#endif

namespace BethesdaMultitool.CLI.Commands.Dialogue;

/// <summary>The single-time native branch of the existing speech probe; the CPU contract remains independent.</summary>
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
        if (request.Times.Count != 1 || request.Interval.HasValue || !double.IsFinite(request.Times[0]) || request.Times[0] < 0)
        {
            return "--gpu requires exactly one finite, nonnegative --time and no --interval.";
        }
        try
        {
            _ = TimeSpan.FromSeconds(request.Times[0]);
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
#if WINDOWS_GUI
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var directory = Path.GetFullPath(request.Output!);
            var pngPath = Path.Combine(directory, "speech-native.png");
            var jsonPath = Path.Combine(directory, DialogueSpeakCommand.JsonFileName);
            if (File.Exists(pngPath) || File.Exists(jsonPath))
            {
                throw new IOException("Native speech output already exists; choose a fresh output directory.");
            }
            // Keep the general FO3/FNV inspection gate unchanged. The original-FUZ route admits only
            // selected Skyrim full plugins; the prepared baked head supplies the separate LE/SSE discriminator.
            var order = fuz.HasValue
                ? PluginLoadOrder.Create(request.Masters, allowMissingMasters: false, PluginLoadOrder.ReadMasters)
                : PluginLoadOrder.Open(request.Masters, allowMissingMasters: false);
            if (fuz.HasValue && request.Masters.Any(path => GameDetector.DetectFromFile(path).Game != BethesdaGame.Skyrim))
                throw new NotSupportedException("A native FUZ speech sample requires only selected Skyrim full plugins.");
            var selected = await LoadOrderSelectionView.LoadAsync(order, cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            var originalSkyrim = selected.Records.Game == BethesdaGame.Skyrim;
            ValidateSourceProfile(selected.Records.Game, fuz.HasValue, request.HeadSettingsIni is not null);
            var headSettings = request.HeadSettingsIni is { } settingsPath
                ? await FnvSpeechHeadSettings.ReadAsync(settingsPath, cancellationToken).ConfigureAwait(false)
                : null;
            var resolver = NpcAppearanceResolver.Build(order, selected.Index, cancellationToken);
            LoadOrderRecordVersion? infoSource = null;
            if (fuz is { } originalVoice)
                infoSource = ValidateOriginalSkyrimResponse(originalVoice.Candidate, selected, request.NpcFormId!.Value,
                    resolver.GetOriginalSkyrimSpeechVoice(request.NpcFormId.Value, selected), cancellationToken);
            var primary = order.Entries[0].Path;
            var assets = AssetSourceDiscovery.Discover(primary, order.Entries.Select(static entry => entry.Path),
                includeLooseFiles: true, cancellationToken: cancellationToken);
            using var service = NpcBrowserService.TryCreateFromResolver(resolver, primary, assets,
                cancellationToken: cancellationToken) ?? throw new InvalidDataException("The selected actor's mesh sources are unavailable.");
            const long generation = 1;
            var prepared = service.BuildSpeechViewerScene(request.NpcFormId!.Value, generation, request.Policy,
                cancellationToken: cancellationToken, selectedSources: selected) ??
                throw new InvalidDataException("The selected full actor could not be prepared.");
            if (originalSkyrim) prepared.ValidateOriginalSkyrimTimeline(timeline, cancellationToken);
            var playback = ActorSpeechPlayback.Prepare(generation, selected, timeline, prepared,
                request.UpdatesPerSecond, cancellationToken, headSettings);
            if (!originalSkyrim && (prepared.HeadTarget is null || playback.FnvHeadSettings is null))
            {
                throw new InvalidDataException("The selected actor has no admitted witnessed FO3/FNV head target/profile.");
            }
            var position = TimeSpan.FromSeconds(request.Times[0]);
            var frame = playback.Sample(generation, position, cancellationToken);
            // The prepared scene owns its geometry, generated pixels and source plan; native texture reads own
            // their leases. Capture retains that graph through the existing same-thread retirement path.
            var sprite = NpcNativeCapture12.CapturePreparedSpeech(prepared, playback, position, request.Size, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            Directory.CreateDirectory(directory);
            using (var png = new FileStream(pngPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                PngWriter.WriteRgba(sprite.Pixels, sprite.Width, sprite.Height, png);
            }
            using (var report = new FileStream(jsonPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new Utf8JsonWriter(report, new JsonWriterOptions { Indented = true }))
            {
                WriteReport(writer, request, lip, prepared, playback, frame, position,
                    resolver.Sources[request.NpcFormId.Value], infoSource, fuz);
            }
            await output.WriteLineAsync("1 native full-actor sample; JSON " + jsonPath + "; PNG " + pngPath).ConfigureAwait(false);
            return 0;
        }
        catch (OperationCanceledException)
        {
            return DialogueSpeakCommand.CanceledExitCode;
        }
        catch (Exception failure) when (failure is not OutOfMemoryException and not StackOverflowException)
        {
            await error.WriteLineAsync("dialogue speak: " + failure.Message).ConfigureAwait(false);
            return 1;
        }
#else
        cancellationToken.ThrowIfCancellationRequested();
        await error.WriteLineAsync("dialogue speak: --gpu requires the Windows native build; no CPU fallback was rendered.")
            .ConfigureAwait(false);
        return 1;
#endif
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

#if WINDOWS_GUI
    /// <summary>Records only a successfully uploaded, fenced and retired native sample, with explicit profile limits.</summary>
    private static void WriteReport(Utf8JsonWriter writer, DialogueSpeakRequest request,
        (byte[] Bytes, string Locator) lip, ActorSpeechScenePreparation prepared, ActorSpeechPlayback playback,
        ActorSpeechFrame frame, TimeSpan position, LoadOrderRecordVersion npcSource,
        LoadOrderRecordVersion? infoSource, (DialogueAudioCandidate Candidate, byte[] Bytes)? fuz)
    {
        writer.WriteStartObject();
        writer.WriteString("renderer", "native-full-actor");
        writer.WriteString("framing", "portrait of complete actor");
        writer.WriteString("fidelity", "Source-bound static speech sample; studio rendering, not engine image parity or audio playback.");
        writer.WriteString("profile", playback.HeadTrackProfileId);
        writer.WriteString("profileSource", fuz is null
            ? prepared.Scene.Game == BethesdaGame.Fallout3
                ? "Witnessed FO3 PC 1.7.0.4 engine defaults 2.0; selected INI overrides are not reproduced."
                : playback.FnvHeadSettings?.SourcePath is null
                    ? "Witnessed FNV PC engine defaults 2.0; no selected INI input."
                    : "Witnessed FNV PC axis mapping with one explicit INI snapshot; automatic installation precedence is not inferred."
            : "Original Skyrim LE witnessed modifier defaults 2.0 and exact authored morphs; selected INI overrides and head-bone motion are not reproduced.");
        if (playback.FnvHeadSettings is { } headSettings) WriteHeadSettings(writer, headSettings);
        writer.WriteString("lip", lip.Locator);
        writer.WriteString("lipSha256", Convert.ToHexStringLower(SHA256.HashData(lip.Bytes)));
        writer.WriteString("npcFormId", request.NpcFormId!.Value.ToString("X8", CultureInfo.InvariantCulture));
        WriteSource(writer, "npcSource", prepared.HeadTarget?.NpcSource ?? npcSource);
        if (prepared.HeadTarget is { } head)
        {
            WriteSource(writer, "bodyPartSource", head.Source);
            writer.WriteString("headNode", head.NodeName);
        }
        if (fuz is { } voice)
        {
            writer.WriteString("fuz", voice.Candidate.Audio.Source + "::" + voice.Candidate.Audio.Path);
            writer.WriteString("fuzSha256", Convert.ToHexStringLower(SHA256.HashData(voice.Bytes)));
            writer.WriteString("voiceType", voice.Candidate.VoiceType);
            writer.WriteString("originalInfoFormId", voice.Candidate.OriginalInfoFormId.ToString("X8", CultureInfo.InvariantCulture));
            writer.WriteNumber("responseNumber", voice.Candidate.ResponseNumber);
            WriteSource(writer, "infoSource", infoSource!);
            writer.WriteString("speakerSelection", "Explicit tool selection constrained by authored voice and INFO speaker; game dialogue conditions are not evaluated.");
        }
        writer.WriteString("scene", prepared.Scene.SourceLabel);
        writer.WriteString("policy", prepared.Rig.Policy.Name);
        writer.WriteNumber("updatesPerSecond", request.UpdatesPerSecond);
        writer.WriteNumber("audioSeconds", position.TotalSeconds);
        writer.WriteNumber("speechDelaySeconds", playback.SpeechDelay.Value!.Value);
        writer.WriteString("speechDelaySource", playback.SpeechDelay.Winner!.SourceName);
        writer.WriteString("png", "speech-native.png");
        writer.WriteNumber("size", request.Size);
        writer.WriteStartArray("weights");
        foreach (var weight in frame.Weights.Span) { writer.WriteNumberValue(weight); }
        writer.WriteEndArray();
        writer.WriteStartObject("headTransforms");
        writer.WriteBoolean("applied", prepared.HeadTarget is not null);
        writer.WriteBoolean("requestedPoseUploaded", true);
        writer.WriteEndObject();
        writer.WriteStartArray("preparationIssues");
        foreach (var issue in prepared.Issues) { writer.WriteStringValue(issue); }
        writer.WriteEndArray();
        writer.WriteStartArray("unsupportedFacialChannels");
        foreach (var channel in prepared.UnsupportedFacialChannels) { writer.WriteNumberValue(channel); }
        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    /// <summary>Keeps the selected physical record identity rather than a display-only actor label.</summary>
    private static void WriteSource(Utf8JsonWriter writer, string name, LoadOrderRecordVersion source)
    {
        writer.WriteStartObject(name);
        writer.WriteString("path", source.FilePath);
        writer.WriteString("plugin", source.Plugin);
        writer.WriteString("formId", source.LoadOrderFormId.ToString("X8", CultureInfo.InvariantCulture));
        writer.WriteNumber("offset", source.Offset);
        writer.WriteEndObject();
    }
#endif
}
