// SPDX-License-Identifier: 0BSD

using System.Text.Json;
using BethesdaMultitool.Core.Formats.Audio;

namespace BethesdaMultitool.Core.Media.Music;

/// <summary>Prepared OPL2 work; source/player/driver refusals precede any MIDI or WAV publication.</summary>
internal sealed record HmiFmPlan(HmiRenderRequest Request, HmiSelection Selection, HmiPlayback Playback,
    FmDriverPlan Driver, bool NativeRate);

/// <summary>FM PCM and its measurements, for the existing native audio session.</summary>
internal sealed record HmiFmPreview(byte[] Riff, HmiFmPlan Plan, FmRender Render, long ClippedSamples);

/// <summary>Published FM audio and its deterministic source/driver/timing receipt.</summary>
internal sealed record HmiFmExport(string WavePath, string ReceiptPath, FmRender Render);

internal static partial class HmiMusicExport
{
    public const string FmWaveSuffix = ".fm.wav";

    /// <summary>Plans the verified A002 OPL2 profile; A009/OPL3 and invented busy-driver behavior are unsupported.</summary>
    public static HmiFmPlan PlanFm(HmiFile song, HmiRenderRequest request, FmRenderer renderer,
        bool nativeRate = false, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(song);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(renderer);
        cancellationToken.ThrowIfCancellationRequested();
        if (request.Device != HmiDriverImage.FmDeviceId)
            throw new NotSupportedException("The FM renderer supports the verified A002 OPL2 driver only, not OPL3 or General MIDI.");
        if (request.Loop.Mode == HmiLoopMode.Stream) throw new InvalidOperationException(StreamRefusal);
        if (song.TimerRateHz != GmRenderer.TicksPerSecond)
            throw new NotSupportedException("The FM renderer supports the original 120 Hz HMI player only.");
        var selection = song.Select(request.Device);
        if (selection.Tracks.Count == 0) throw new InvalidOperationException($"{song.Name}: no track plays on A002.");
        var playback = HmiPlayer.Play(song, selection, request.MasterVolume, request.Loop);
        FmRenderer.ValidateEndTick(playback.EndTick);
        var rate = nativeRate ? FmRenderer.NativeRate : FmRenderer.DefaultRate;
        var seconds = OplWriteTiming.CaptureE.WriteMilliseconds(playback.EndTick, 0) / 1000;
        if (Math.Ceiling(seconds * rate) + Math.Ceiling(10 * rate) > MusicWaveWriter.MaximumFrames(request.Format))
            throw new NotSupportedException("The FM render including its release tail exceeds the WAV size limit.");
        return new HmiFmPlan(request, selection, playback, renderer.Prepare(playback, cancellationToken), nativeRate);
    }

    /// <summary>Creates a bounded native-preview RIFF at the default 44.1 kHz rate.</summary>
    public static HmiFmPreview RenderFmPreview(HmiFile song, FmRenderer renderer,
        CancellationToken cancellationToken = default)
    {
        var request = new HmiRenderRequest((ushort)HmiDriverImage.FmDeviceId, HmiPlayer.DefaultMasterVolume,
            HmiLoopExport.Once, MusicSampleFormat.Pcm16);
        var plan = PlanFm(song, request, renderer, cancellationToken: cancellationToken);
        // Preview materialization is bounded separately from the streaming export's RIFF limit.
        if (OplWriteTiming.CaptureE.WriteMilliseconds(plan.Playback.EndTick, 0) / 1000 + 10 > 15 * 60)
            throw new NotSupportedException("An FM preview is limited to fifteen minutes including its release tail; export streams longer spans.");
        using var stream = new MemoryStream();
        var writer = new MusicWaveWriter(stream, request.Format);
        var render = renderer.Render(plan.Playback, plan.Driver, false, writer, cancellationToken);
        writer.Complete();
        return new HmiFmPreview(stream.ToArray(), plan, render, writer.ClippedSamples);
    }

    /// <summary>Uses the existing retained sibling-stage publication, input guard and explicit cleanup contract.</summary>
    public static HmiFmExport WriteFm(HmiMusicSource source, HmiFmPlan plan, FmRenderer renderer,
        string outputDirectory, bool overwrite, Action<string>? validateOutput, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(renderer);
        var wavePath = Path.Combine(outputDirectory, Stem(source.Song) + FmWaveSuffix);
        var receiptPath = Path.Combine(outputDirectory, Stem(source.Song) + ReceiptSuffix);
        validateOutput?.Invoke(wavePath);
        validateOutput?.Invoke(receiptPath);
        if (!overwrite) { RefuseExisting(wavePath); RefuseExisting(receiptPath); }
        FmRender? rendered = null;
        MusicWaveWriter? writer = null;
        Publish(wavePath, (stream, token) =>
        {
            writer = new MusicWaveWriter(stream, plan.Request.Format,
                plan.NativeRate ? FmRenderer.NativeWaveRate : FmRenderer.DefaultRate);
            rendered = renderer.Render(plan.Playback, plan.Driver, plan.NativeRate, writer, token);
            writer.Complete();
            return Task.CompletedTask;
        }, overwrite, cancellationToken, () => validateOutput?.Invoke(wavePath));
        var receipt = FmReceipt(source, plan, rendered!, writer!.ClippedSamples, Path.GetFileName(wavePath), renderer.Install);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(receipt, MusicRenderReceiptJsonContext.Default.FmMusicRenderReceipt);
        Publish(receiptPath, async (stream, token) =>
        {
            await stream.WriteAsync(bytes, token).ConfigureAwait(false);
            await stream.WriteAsync("\n"u8.ToArray(), token).ConfigureAwait(false);
        }, overwrite, cancellationToken, () => validateOutput?.Invoke(receiptPath));
        return new HmiFmExport(wavePath, receiptPath, rendered!);
    }

    private static FmMusicRenderReceipt FmReceipt(HmiMusicSource source, HmiFmPlan plan, FmRender render,
        long clipped, string waveFile, HmiOpl2DriverInstall install)
    {
        var device = DaggerfallSongDevices.Classify(source.Song.Name);
        return new FmMusicRenderReceipt("bmt-fm-render/1",
            new MusicRenderInput { Source = source.Source, Entry = source.Entry, SongSha256 = source.SongSha256,
                ContainerSha256 = source.ContainerSha256 },
            new MusicRenderSong { Name = source.Song.Name, DeviceType = "A002", DeviceClass = device.Class.ToString(),
                DeviceClassEvidence = device.Evidence.ToString().ToLowerInvariant(),
                DeviceClassSites = [.. device.Sites.Select(static site => site.ToString())], Counterparts = device.Counterparts,
                RenderedOnItsDevice = device.Class switch
                {
                    DaggerfallSongDeviceClass.Fm => true,
                    DaggerfallSongDeviceClass.GeneralMidi => false,
                    _ => null
                },
                Note = device.Class == DaggerfallSongDeviceClass.GeneralMidi ? "explicit FM rendering of the General MIDI arrangement" : null },
            new FmPlaybackReceipt(plan.Request.MasterVolume, plan.Playback.Loop.ToString(), plan.Playback.Loop.Passes,
                plan.Playback.EndTick, plan.Playback.LoopApplied, plan.Playback.Jumps, HmiPlayer.InitAssumption),
            new FmRendererReceipt("ymfm YM3812", "81aec25", Runtime, FmRenderer.Clock, FmRenderer.NativeRate,
                FmRenderer.Gain, "chip's own FM level; no DOSBox mixer gain, normalization or limiter",
                OplWriteTiming.Scope, plan.NativeRate ? "native chip samples; WAV labels 49,716 Hz" :
                    "64-tap Blackman-windowed sinc, anti-alias cutoff min(1, output/input); exact clock/72 input, 44,100 Hz output",
                install.Image.Sha256, install.Melodic.Sha256, install.Drum.Sha256,
                render.RegisterWrites, render.SpacedWrites, render.Overruns.LargestBurst,
                [.. Enum.GetValues<HmiOpl2DriverLogKey>().Select(key =>
                    new FmDriverCount(key.ToString(), HmiOpl2DriverLog.Describe(key), render.DriverLog.Count(key), render.DriverLog.Details(key)))],
                "A002 OPL2 only; rhythm/OPL3 and bursts longer than one timer period unsupported; capture-E timing is not a real-hardware measurement; independent listening acceptance remains open",
                install.DriverContainerSha256),
            new FmOutputReceipt(waveFile, plan.Request.Format.ToString().ToLowerInvariant(), render.SampleRate, 2,
                "dual mono", render.Frames, render.SongFrames, render.Frames - render.SongFrames,
                render.TailEnd.ToString().ToLowerInvariant(), TailRule, render.PeakDbfs, render.RmsDbfs,
                clipped, render.SamplesBeyondFullScale));
    }
}

internal sealed record FmMusicRenderReceipt(string Schema, MusicRenderInput Input, MusicRenderSong Song,
    FmPlaybackReceipt Playback, FmRendererReceipt Renderer, FmOutputReceipt Output);
internal sealed record FmPlaybackReceipt(int MasterVolume, string Loop, int Passes, long StopTick,
    bool LoopApplied, int Jumps, string InitAssumption);
internal sealed record FmDriverCount(string Key, string Rule, int Count, IReadOnlyDictionary<string, int> Details);
internal sealed record FmRendererReceipt(string Synthesizer, string Version, string Runtime, int Clock,
    double ExactChipRate, double MasterGain, string MasterGainProvenance, string Timing, string Resampling,
    string DriverImageSha256, string MelodicSha256, string DrumSha256, int RegisterWrites, int SpacedWrites,
    int LargestBurst, IReadOnlyList<FmDriverCount> DriverLog, string Limitations,
    string? DriverContainerSha256, bool Normalized = false);
internal sealed record FmOutputReceipt(string File, string Format, int SampleRate, int Channels,
    string ChannelLayout, long Frames, long SongFrames, long TailFrames, string TailEnd, string TailRule,
    double? PeakDbfs, double? RmsDbfs, long ClippedSamples, long SamplesBeyondFullScale);
