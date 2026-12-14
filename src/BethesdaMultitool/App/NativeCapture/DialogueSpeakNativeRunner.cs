using System.Text.Json;
using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.Core.Media.Audio.Lip;
using BethesdaMultitool.Core.Media.Audio.Dialogue;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Core.Vfs;
using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using static BethesdaMultitool.CLI.Commands.Dialogue.DialogueSpeakNativeCapture;

namespace BethesdaMultitool.CLI.Commands.Dialogue;

/// <summary>
///     The native branch of <c>dialogue speak --gpu</c> (CORE-SPLIT): the text that was
///     <see cref="DialogueSpeakNativeCapture.RunAsync" />'s <c>#if WINDOWS_GUI</c> branch and its report writers,
///     moved whole into the Windows executable, which reaches it through <c>IWindowsNativeCapture</c>.
/// </summary>
internal static class DialogueSpeakNativeRunner
{
    /// <summary>The PNG of a single --time capture.</summary>
    private const string SinglePng = "speech-native.png";

    /// <summary>The prefix of a sequence's numbered PNGs, speech-native-00000.png onward in sample order.</summary>
    private const string SequencePngPrefix = "speech-native-";

    /// <summary>One captured sample: its audio position, the channel weights it was posed with, and its PNG.</summary>
    private sealed record NativeSpeechSample(TimeSpan Position, float[] Weights, string Png);

    /// <summary>Reuses selected-source preparation and the existing native owner without opening a window.</summary>
    internal static async Task<int> RunAsync(DialogueSpeakRequest request, (byte[] Bytes, string Locator) lip,
        LipTimeline timeline, TextWriter output, TextWriter error, CancellationToken cancellationToken,
        (DialogueAudioCandidate Candidate, byte[] Bytes)? fuz = null)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var directory = Path.GetFullPath(request.Output!);
            var sequence = request.Interval.HasValue || request.Times.Count > 1;
            var pngPath = Path.Combine(directory, SinglePng);
            var jsonPath = Path.Combine(directory, DialogueSpeakCommand.JsonFileName);
            if (File.Exists(pngPath) || File.Exists(jsonPath) ||
                Directory.Exists(directory) && Directory.EnumerateFiles(directory, SequencePngPrefix + "*.png").Any())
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
            // Every time is computed from the request alone (explicit values, or step * interval to the end of the
            // queue, the CPU probe's rule), never accumulated from the previous frame.
            double[] times = sequence
                ? DialogueSpeakCommand.SampleTimes(request, playback.Schedule)
                : [request.Times[0]];
            if (times.Length > DialogueSpeakCommand.MaximumSamples)
            {
                throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                    $"{times.Length} samples exceed the {DialogueSpeakCommand.MaximumSamples}-sample bound."));
            }

            var samples = new List<NativeSpeechSample>(times.Length);
            for (var index = 0; index < times.Length; index++)
            {
                var position = TimeSpan.FromSeconds(times[index]);
                var frame = playback.Sample(generation, position, cancellationToken);
                // The prepared scene owns its geometry, generated pixels and source plan; native texture reads own
                // their leases. Capture retains that graph through the existing same-thread retirement path. Each
                // frame is one complete capture at its own audio time, exactly as a single --time capture would be.
                var sprite = NpcNativeCapture12.CapturePreparedSpeech(prepared, playback, position, request.Size,
                    cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                Directory.CreateDirectory(directory);
                var png = sequence
                    ? SequencePngPrefix + index.ToString("D5", CultureInfo.InvariantCulture) + ".png"
                    : SinglePng;
                using (var file = new FileStream(Path.Combine(directory, png), FileMode.CreateNew, FileAccess.Write,
                           FileShare.None))
                {
                    PngWriter.WriteRgba(sprite.Pixels, sprite.Width, sprite.Height, file);
                }

                samples.Add(new NativeSpeechSample(position, frame.Weights.ToArray(), png));
            }

            using (var report = new FileStream(jsonPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new Utf8JsonWriter(report, new JsonWriterOptions { Indented = true }))
            {
                WriteReport(writer, request, lip, prepared, playback, samples, sequence,
                    resolver.Sources[request.NpcFormId.Value], infoSource, fuz);
            }
            await output.WriteLineAsync(sequence
                ? string.Create(CultureInfo.InvariantCulture,
                    $"{samples.Count} native full-actor samples; JSON {jsonPath}; PNGs {Path.Combine(directory, SequencePngPrefix)}*.png")
                : "1 native full-actor sample; JSON " + jsonPath + "; PNG " + pngPath).ConfigureAwait(false);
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
    }

    /// <summary>Records only a successfully uploaded, fenced and retired native sample, with explicit profile limits.</summary>
    private static void WriteReport(Utf8JsonWriter writer, DialogueSpeakRequest request,
        (byte[] Bytes, string Locator) lip, ActorSpeechScenePreparation prepared, ActorSpeechPlayback playback,
        IReadOnlyList<NativeSpeechSample> samples, bool sequence, LoadOrderRecordVersion npcSource,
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
        if (!sequence)
        {
            writer.WriteNumber("audioSeconds", samples[0].Position.TotalSeconds);
        }
        writer.WriteNumber("speechDelaySeconds", playback.SpeechDelay.Value!.Value);
        writer.WriteString("speechDelaySource", playback.SpeechDelay.Winner!.SourceName);
        if (sequence)
        {
            // Each frame's own audio time, so a clip muxes the PNGs against the voice without guessing.
            writer.WriteNumber("size", request.Size);
            if (request.Interval is { } interval) writer.WriteNumber("intervalSeconds", interval);
            writer.WriteStartArray("frames");
            foreach (var sample in samples)
            {
                writer.WriteStartObject();
                writer.WriteString("png", sample.Png);
                writer.WriteNumber("audioSeconds", sample.Position.TotalSeconds);
                writer.WriteStartArray("weights");
                foreach (var weight in sample.Weights) { writer.WriteNumberValue(weight); }
                writer.WriteEndArray();
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
        }
        else
        {
            writer.WriteString("png", samples[0].Png);
            writer.WriteNumber("size", request.Size);
            writer.WriteStartArray("weights");
            foreach (var weight in samples[0].Weights) { writer.WriteNumberValue(weight); }
            writer.WriteEndArray();
        }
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
}
