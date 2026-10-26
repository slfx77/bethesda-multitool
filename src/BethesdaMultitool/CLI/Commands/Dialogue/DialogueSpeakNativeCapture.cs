using BethesdaMultitool.Core.Media.Audio.Lip;
#if WINDOWS_GUI
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;
#endif

namespace BethesdaMultitool.CLI.Commands.Dialogue;

/// <summary>The single-time native branch of the existing speech probe; the CPU contract remains independent.</summary>
internal static class DialogueSpeakNativeCapture
{
    /// <summary>Refuses combinations that cannot describe one complete source-bound native actor.</summary>
    internal static string? Validate(DialogueSpeakRequest request)
    {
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

    /// <summary>Reuses selected-source preparation and the existing native owner without opening a window.</summary>
    internal static async Task<int> RunAsync(DialogueSpeakRequest request, (byte[] Bytes, string Locator) lip,
        LipTimeline timeline, TextWriter output, TextWriter error, CancellationToken cancellationToken)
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
            var order = PluginLoadOrder.Open(request.Masters, allowMissingMasters: false);
            var selected = await LoadOrderSelectionView.LoadAsync(order, cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            if (selected.Records.Game != BethesdaGame.FalloutNewVegas)
            {
                throw new NotSupportedException("Native head speech currently requires selected FNV PC plugin sources.");
            }
            var resolver = NpcAppearanceResolver.Build(order, selected.Index, cancellationToken);
            var primary = order.Entries[0].Path;
            var assets = AssetSourceDiscovery.Discover(primary, order.Entries.Select(static entry => entry.Path),
                includeLooseFiles: true, cancellationToken: cancellationToken);
            using var service = NpcBrowserService.TryCreateFromResolver(resolver, primary, assets,
                cancellationToken: cancellationToken) ?? throw new InvalidDataException("The selected actor's mesh sources are unavailable.");
            const long generation = 1;
            var prepared = service.BuildSpeechViewerScene(request.NpcFormId!.Value, generation, request.Policy,
                cancellationToken: cancellationToken, selectedSources: selected) ??
                throw new InvalidDataException("The selected full actor could not be prepared.");
            var playback = ActorSpeechPlayback.Prepare(generation, selected, timeline, prepared,
                request.UpdatesPerSecond, cancellationToken);
            if (prepared.HeadTarget is null || playback.HeadTrackProfileId != FnvPcSpeechHeadMotion.ProfileId)
            {
                throw new InvalidDataException("The selected actor has no admitted witnessed FNV head target/profile.");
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
                WriteReport(writer, request, lip, prepared, playback, frame, position);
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

#if WINDOWS_GUI
    /// <summary>Records only a successfully uploaded, fenced and retired native sample, with explicit profile limits.</summary>
    private static void WriteReport(Utf8JsonWriter writer, DialogueSpeakRequest request,
        (byte[] Bytes, string Locator) lip, ActorSpeechScenePreparation prepared, ActorSpeechPlayback playback,
        ActorSpeechFrame frame, TimeSpan position)
    {
        writer.WriteStartObject();
        writer.WriteString("renderer", "native-full-actor");
        writer.WriteString("framing", "portrait of complete actor");
        writer.WriteString("fidelity", "Source-bound static speech sample; studio rendering, not engine image parity or audio playback.");
        writer.WriteString("profile", playback.HeadTrackProfileId);
        writer.WriteString("profileSource", "Witnessed FNV PC engine defaults 2.0; selected INI values are not established.");
        writer.WriteString("lip", lip.Locator);
        writer.WriteString("lipSha256", Convert.ToHexStringLower(SHA256.HashData(lip.Bytes)));
        writer.WriteString("npcFormId", request.NpcFormId!.Value.ToString("X8", CultureInfo.InvariantCulture));
        WriteSource(writer, "npcSource", prepared.HeadTarget!.NpcSource);
        WriteSource(writer, "bodyPartSource", prepared.HeadTarget.Source);
        writer.WriteString("headNode", prepared.HeadTarget.NodeName);
        writer.WriteString("scene", prepared.Scene.SourceLabel);
        writer.WriteString("policy", request.Policy.ToString());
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
        writer.WriteBoolean("applied", true);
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
