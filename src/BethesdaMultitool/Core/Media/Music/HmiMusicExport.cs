using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using BethesdaMultitool.Core.Formats.Audio;
using Slfx77.Multitool.Core.Operations;

namespace BethesdaMultitool.Core.Media.Music;

/// <summary>A song to play, with what identifies its bytes for a receipt.</summary>
/// <param name="Song">The decoded song.</param>
/// <param name="Source">The file it was read from: a loose song, or its archive.</param>
/// <param name="Entry">The archive entry, or null for a loose song.</param>
/// <param name="SongSha256">The song's SHA-256.</param>
/// <param name="ContainerSha256">The archive's SHA-256, or null when there is none or it was not hashed.</param>
internal sealed record HmiMusicSource(HmiFile Song, string Source, string? Entry, string SongSha256,
    string? ContainerSha256)
{
    /// <summary>Decodes a song and hashes its bytes.</summary>
    /// <param name="bytes">The song's bytes.</param>
    /// <param name="songName">The song's file name.</param>
    /// <param name="source">The file it was read from.</param>
    /// <param name="entry">The archive entry, or null.</param>
    /// <param name="containerSha256">The archive's SHA-256, or null.</param>
    /// <returns>The source.</returns>
    /// <exception cref="InvalidDataException">The bytes are not an HMI song the decoder accepts.</exception>
    public static HmiMusicSource FromBytes(byte[] bytes, string songName, string source, string? entry,
        string? containerSha256)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        return new HmiMusicSource(HmiFile.Parse(bytes, songName), source, entry,
            Convert.ToHexStringLower(SHA256.HashData(bytes)), containerSha256);
    }

    /// <summary>
    ///     A file's SHA-256, lower-case hex, read as a stream: an archive (or a disc image holding one) can be far
    ///     larger than a song, so it is never read into memory whole. The CLI and the Assets pane hash a song's
    ///     archive with it.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <returns>The hash.</returns>
    public static string Sha256OfFile(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        using var stream = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }
}

/// <summary>How a song is rendered.</summary>
/// <param name="Device">The driver type whose tracks play (a General MIDI one: A000, A001 or A008).</param>
/// <param name="MasterVolume">FALL.EXE's music master volume, 0 to 128.</param>
/// <param name="Loop">Once or passes:K (a stream is the .mid's only).</param>
/// <param name="Format">The WAV's sample format.</param>
internal sealed record HmiRenderRequest(ushort Device, int MasterVolume, HmiLoopExport Loop, MusicSampleFormat Format)
{
    /// <summary>The Assets preview's render: A000, master volume 127, once through, 16-bit PCM.</summary>
    public static HmiRenderRequest Preview { get; } = new(HmiFile.DefaultDevice, HmiPlayer.DefaultMasterVolume,
        HmiLoopExport.Once, MusicSampleFormat.Pcm16);
}

/// <summary>
///     A render planned and checked (<see cref="HmiMusicExport.Plan" />): every refusal a render can meet has been met
///     before it, so nothing is written for a request that cannot render.
/// </summary>
/// <param name="Request">Device, master volume, loop and format.</param>
/// <param name="Selection">The tracks the device plays.</param>
/// <param name="Playback">What FALL.EXE's player sent.</param>
internal sealed record HmiRenderPlan(HmiRenderRequest Request, HmiSelection Selection, HmiPlayback Playback);

/// <summary>A song played and rendered on General MIDI.</summary>
/// <param name="Selection">The tracks the device plays.</param>
/// <param name="Playback">What FALL.EXE's player sent.</param>
/// <param name="Device">The device class FALL.EXE's tables give the song.</param>
/// <param name="Render">What the renderer produced and measured.</param>
internal sealed record HmiGmRendering(HmiSelection Selection, HmiPlayback Playback, DaggerfallSongDevice Device,
    GmRender Render)
{
    /// <summary>
    ///     Whether General MIDI is the song's own device: true for a General MIDI song, false for an FM song, null for a
    ///     song FALL.EXE's tables do not name.
    /// </summary>
    public bool? OnItsDevice => Device.Class switch
    {
        DaggerfallSongDeviceClass.GeneralMidi => true,
        DaggerfallSongDeviceClass.Fm => false,
        _ => null
    };
}

/// <summary>A .mid written to disk.</summary>
/// <param name="Path">The file.</param>
/// <param name="Conversion">The conversion.</param>
internal sealed record HmiMidiExport(string Path, HmiMidiConversion Conversion);

/// <summary>A General MIDI render written to disk with its receipt.</summary>
/// <param name="WavePath">The WAV file.</param>
/// <param name="ReceiptPath">The receipt.</param>
/// <param name="Rendering">The play and the render.</param>
/// <param name="Receipt">The receipt's content.</param>
internal sealed record HmiGmExport(string WavePath, string ReceiptPath, HmiGmRendering Rendering,
    MusicRenderReceipt Receipt);

/// <summary>A General MIDI render held in memory as a canonical 16-bit PCM RIFF, for the preview.</summary>
/// <param name="Riff">The file.</param>
/// <param name="Rendering">The play and the render.</param>
/// <param name="ClippedSamples">Samples clipped to 16 bits.</param>
internal sealed record HmiGmPreview(byte[] Riff, HmiGmRendering Rendering, long ClippedSamples);

/// <summary>
///     A Daggerfall song's exports, one service for the CLI (<c>audio decode</c>) and the Assets pane: the .mid
///     (<see cref="HmiMidiConverter" />) and the General MIDI render (<see cref="GmRenderer" />) with its receipt
///     (TestOutput/quiet-music-investigation-20261020/DESIGN.md section 3, S2; owner decision D2: every export takes the
///     loop count). A render plays what a General MIDI driver receives (A000, A001 or A008): the tracks it selects, the
///     playback HmiPlayer sends from the music-start state at the request's master volume, over the request's span
///     (once, the default, or passes:K; a stream is the .mid's only), through the renderer. It is planned first
///     (<see cref="Plan" />), so a request that cannot render is refused before any file is opened. An FM song renders
///     only when asked, and its receipt says General MIDI is not the game's device for it. Files are
///     <c>&lt;stem&gt;.mid</c>, <c>&lt;stem&gt;.gm.wav</c> and <c>&lt;stem&gt;.render.json</c>.
/// </summary>
internal static partial class HmiMusicExport
{
    /// <summary>The render's suffix.</summary>
    public const string WaveSuffix = ".gm.wav";

    /// <summary>The receipt's suffix.</summary>
    public const string ReceiptSuffix = ".render.json";

    /// <summary>The .mid's suffix.</summary>
    public const string MidiSuffix = ".mid";

    /// <summary>Why a render refuses <c>--loop stream</c>.</summary>
    public const string StreamRefusal = "stream applies to the .mid only; a render plays once (the default) or passes:K";

    /// <summary>What a receipt and the CLI say of an FM song rendered on General MIDI.</summary>
    public const string NotTheGameDevice = "not the game's device for this song";

    /// <summary>What a receipt says of a song FALL.EXE's tables do not name.</summary>
    public const string UnclassifiedNote = "named in none of FALL.EXE's song tables: rendered on General MIDI";

    /// <summary>
    ///     What <c>audio info</c> says of a song FALL.EXE's tables do not name: it renders nothing itself.
    /// </summary>
    public const string UnclassifiedInfo = "named in none of FALL.EXE's song tables (a render plays it on General MIDI)";

    /// <summary>What a receipt says of a song without a global loop: it plays to its end whatever the count.</summary>
    public const string NoLoopNote = "no global loop: played to the end of track";

    /// <summary>The release tail's rule, as a receipt states it.</summary>
    public const string TailRule = "rendered until 0.5 s in a row stays below -90 dBFS in both channels, or for 10 s";

    /// <summary>How a tick becomes a frame, as a receipt states it.</summary>
    public const string TimingRule =
        "a message at tick t of the 120 Hz timer belongs at frame round(t x 367.5), half up, and takes effect at the first 64-frame block starting at or after it (up to 63 frames late)";

    /// <summary>
    ///     The runtime that rendered, as a receipt states it: a render's bytes are the same for one build on one
    ///     platform, whose math library the synthesizer's arithmetic comes from.
    /// </summary>
    public static string Runtime { get; } =
        RuntimeInformation.FrameworkDescription + " " + RuntimeInformation.RuntimeIdentifier;

    /// <summary>Whether <paramref name="device" /> is a General MIDI driver type: A000, A001 or A008.</summary>
    /// <param name="device">The driver type.</param>
    /// <returns>True for the three General MIDI types.</returns>
    public static bool IsGeneralMidiDevice(ushort device)
    {
        return device is 0xA000 or 0xA001 or 0xA008;
    }

    /// <summary>A song's output stem: its file name without the extension.</summary>
    /// <param name="song">The song.</param>
    /// <returns>The stem.</returns>
    public static string Stem(HmiFile song)
    {
        ArgumentNullException.ThrowIfNull(song);
        return Path.GetFileNameWithoutExtension(song.Name);
    }

    /// <summary>
    ///     Plans a render: the playback a General MIDI render consumes, checked against everything a render refuses,
    ///     before anything is written. Refused: the stored stream (the .mid's only), a device that is not a General
    ///     MIDI type, a timer that is not 120 Hz, a song with no track on the device, what the player refuses
    ///     (<see cref="HmiPlayer.Play" />), and a span whose WAV, with its longest tail, would pass the format's
    ///     size.
    /// </summary>
    /// <param name="song">The song.</param>
    /// <param name="request">Device, master volume, loop and format.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="InvalidOperationException">
    ///     The loop is a stream, the device is not a General MIDI type, or no track plays on it.
    /// </exception>
    /// <exception cref="NotSupportedException">
    ///     The timer is not 120 Hz, the player refuses the song, or the render would not fit the WAV format.
    /// </exception>
    public static HmiRenderPlan Plan(HmiFile song, HmiRenderRequest request)
    {
        ArgumentNullException.ThrowIfNull(song);
        ArgumentNullException.ThrowIfNull(request);
        if (request.Loop.Mode == HmiLoopMode.Stream)
        {
            throw new InvalidOperationException(StreamRefusal);
        }

        if (!IsGeneralMidiDevice(request.Device))
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                $"A General MIDI render plays what a General MIDI driver receives: device {request.Device:X4} is not one (A000, A001 or A008)."));
        }

        if (song.TimerRateHz != GmRenderer.TicksPerSecond)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"{song.Name} declares a {song.TimerRateHz} Hz timer; a render maps the {GmRenderer.TicksPerSecond} Hz timer every shipped song declares."));
        }

        var selection = song.Select(request.Device);
        if (selection.Tracks.Count == 0)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                $"{song.Name}: no track plays on device {request.Device:X4}."));
        }

        var playback = HmiPlayer.Play(song, selection, request.MasterVolume, request.Loop);
        var frames = GmRenderer.TicksToFrames(playback.EndTick) + GmRenderer.MaximumTailFrames;
        var limit = MusicWaveWriter.MaximumFrames(request.Format);
        if (frames > limit)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"{song.Name}: the render at {request.Loop} would run {frames / (double)GmRenderer.SampleRate:F0} s with its longest tail, more than a {FormatName(request.Format)} WAV holds ({limit / (double)GmRenderer.SampleRate:F0} s)."));
        }

        return new HmiRenderPlan(request, selection, playback);
    }

    /// <summary>
    ///     The most passes of <paramref name="song" />'s global loop an export can take, up to
    ///     <see cref="HmiLoopExport.MaximumPasses" />: the most the player's output bounds hold
    ///     (<see cref="HmiPlayer.MostPasses" />) and, for a render in <paramref name="format" />, the most whose span
    ///     with its longest tail fits the WAV. A song without a global loop takes 1: its count does not apply.
    /// </summary>
    /// <param name="song">The song.</param>
    /// <param name="device">The driver type whose tracks play.</param>
    /// <param name="masterVolume">The master volume, 0 to 128.</param>
    /// <param name="format">The render's sample format, or null for the .mid alone.</param>
    /// <returns>The count; 0 when not even one pass fits.</returns>
    public static int MostPasses(HmiFile song, ushort device, int masterVolume, MusicSampleFormat? format)
    {
        ArgumentNullException.ThrowIfNull(song);
        var selection = song.Select(device);
        if (selection.Loop is not { } loop)
        {
            return 1;
        }

        var most = HmiPlayer.MostPasses(song, selection, masterVolume);
        if (format is not { } wave)
        {
            return most;
        }

        // Pass p stops at the FE 15 tick E + (p - 1)(E - S).
        var limit = MusicWaveWriter.MaximumFrames(wave) - GmRenderer.MaximumTailFrames;
        var length = loop.EndTick - loop.StartTick;
        var fits = 0;
        while (fits < most && GmRenderer.TicksToFrames(loop.EndTick + (fits * length)) <= limit)
        {
            fits++;
        }

        return fits;
    }

    /// <summary>Plays <paramref name="song" /> as <paramref name="request" /> asks and renders it into <paramref name="sink" />.</summary>
    /// <param name="song">The song.</param>
    /// <param name="request">Device, master volume, loop and format.</param>
    /// <param name="renderer">The General MIDI renderer.</param>
    /// <param name="sink">Receives the frames.</param>
    /// <param name="cancellationToken">Cancels the render.</param>
    /// <returns>The play and the render.</returns>
    /// <exception cref="InvalidOperationException">See <see cref="Plan" />.</exception>
    /// <exception cref="NotSupportedException">See <see cref="Plan" />.</exception>
    public static HmiGmRendering Render(HmiFile song, HmiRenderRequest request, GmRenderer renderer,
        IGmRenderSink sink, CancellationToken cancellationToken = default)
    {
        return Render(song, Plan(song, request), renderer, sink, cancellationToken);
    }

    /// <summary>Renders a planned play of <paramref name="song" /> into <paramref name="sink" />.</summary>
    /// <param name="song">The song the plan was made for.</param>
    /// <param name="plan">The plan (<see cref="Plan" />).</param>
    /// <param name="renderer">The General MIDI renderer.</param>
    /// <param name="sink">Receives the frames.</param>
    /// <param name="cancellationToken">Cancels the render.</param>
    /// <returns>The play and the render.</returns>
    public static HmiGmRendering Render(HmiFile song, HmiRenderPlan plan, GmRenderer renderer, IGmRenderSink sink,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(song);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(renderer);
        ArgumentNullException.ThrowIfNull(sink);
        var render = renderer.Render(plan.Playback.Messages, plan.Playback.EndTick, sink, cancellationToken);
        return new HmiGmRendering(plan.Selection, plan.Playback, DaggerfallSongDevices.Classify(song.Name), render);
    }

    /// <summary>Renders the Assets preview: A000, master volume 127, once through, 16-bit PCM in memory.</summary>
    /// <param name="song">The song.</param>
    /// <param name="renderer">The General MIDI renderer.</param>
    /// <param name="cancellationToken">Cancels the render.</param>
    /// <returns>The RIFF and what was rendered.</returns>
    public static HmiGmPreview RenderPreview(HmiFile song, GmRenderer renderer,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(song);
        ArgumentNullException.ThrowIfNull(renderer);
        var plan = Plan(song, HmiRenderRequest.Preview);
        using var stream = new MemoryStream();
        var writer = new MusicWaveWriter(stream, MusicSampleFormat.Pcm16);
        var rendering = Render(song, plan, renderer, writer, cancellationToken);
        writer.Complete();
        return new HmiGmPreview(stream.ToArray(), rendering, writer.ClippedSamples);
    }

    /// <summary>Writes <c>&lt;stem&gt;.mid</c> (<see cref="HmiMidiConverter.Convert" />).</summary>
    /// <param name="song">The song.</param>
    /// <param name="device">The driver type whose tracks play.</param>
    /// <param name="masterVolume">The master volume, 0 to 127: a .mid cannot hold the data bytes of 128.</param>
    /// <param name="loop">Once, passes:K or stream.</param>
    /// <param name="outputDirectory">The folder.</param>
    /// <param name="overwrite">Whether an existing file is replaced.</param>
    /// <param name="cancellationToken">Cancels before conversion, staging and final publication.</param>
    /// <returns>The file and the conversion.</returns>
    /// <exception cref="IOException">The file exists and <paramref name="overwrite" /> is false.</exception>
    public static HmiMidiExport WriteMidi(HmiFile song, ushort device, int masterVolume, HmiLoopExport loop,
        string outputDirectory, bool overwrite, CancellationToken cancellationToken = default) =>
        WriteMidi(song, device, masterVolume, loop, outputDirectory, overwrite, null, cancellationToken);

    /// <summary>Writes <c>&lt;stem&gt;.mid</c> (<see cref="HmiMidiConverter.Convert" />).</summary>
    /// <param name="song">The song.</param>
    /// <param name="device">The driver type whose tracks play.</param>
    /// <param name="masterVolume">The master volume, 0 to 127: a .mid cannot hold the data bytes of 128.</param>
    /// <param name="loop">Once, passes:K or stream.</param>
    /// <param name="outputDirectory">The folder.</param>
    /// <param name="overwrite">Whether an existing file is replaced.</param>
    /// <param name="validateOutput">Checks the actual planned path before generation and again before installation.</param>
    /// <param name="cancellationToken">Cancels before conversion, staging and final publication.</param>
    /// <returns>The file and the conversion.</returns>
    /// <exception cref="IOException">The file exists and <paramref name="overwrite" /> is false.</exception>
    public static HmiMidiExport WriteMidi(HmiFile song, ushort device, int masterVolume, HmiLoopExport loop,
        string outputDirectory, bool overwrite, Action<string>? validateOutput,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(outputDirectory);
        cancellationToken.ThrowIfCancellationRequested();
        var path = Path.Combine(outputDirectory, Stem(song) + MidiSuffix);
        validateOutput?.Invoke(path);
        if (!overwrite)
        {
            RefuseExisting(path);
        }

        var conversion = HmiMidiConverter.Convert(song, device, masterVolume, loop);
        Publish(path,
            (stream, token) => stream.WriteAsync(conversion.Bytes, token).AsTask(),
            overwrite, cancellationToken, () => validateOutput?.Invoke(path));
        return new HmiMidiExport(path, conversion);
    }

    /// <summary>
    ///     Renders <paramref name="source" /> on General MIDI and writes <c>&lt;stem&gt;.gm.wav</c> and
    ///     <c>&lt;stem&gt;.render.json</c>: planned first (<see cref="Plan" />), so a request that cannot render is
    ///     refused before any file is opened.
    /// </summary>
    /// <param name="source">The song and its identity.</param>
    /// <param name="request">Device, master volume, loop and format.</param>
    /// <param name="renderer">The General MIDI renderer.</param>
    /// <param name="outputDirectory">The folder.</param>
    /// <param name="overwrite">Whether existing files are replaced.</param>
    /// <param name="cancellationToken">Cancels the render.</param>
    /// <returns>The files, the render and the receipt.</returns>
    /// <exception cref="IOException">A file exists and <paramref name="overwrite" /> is false.</exception>
    public static HmiGmExport WriteGeneralMidi(HmiMusicSource source, HmiRenderRequest request, GmRenderer renderer,
        string outputDirectory, bool overwrite, CancellationToken cancellationToken = default) =>
        WriteGeneralMidi(source, request, renderer, outputDirectory, overwrite, null, cancellationToken);

    /// <summary>
    ///     Renders <paramref name="source" /> on General MIDI and writes <c>&lt;stem&gt;.gm.wav</c> and
    ///     <c>&lt;stem&gt;.render.json</c>: planned first (<see cref="Plan" />), so a request that cannot render is
    ///     refused before any file is opened.
    /// </summary>
    /// <param name="source">The song and its identity.</param>
    /// <param name="request">Device, master volume, loop and format.</param>
    /// <param name="renderer">The General MIDI renderer.</param>
    /// <param name="outputDirectory">The folder.</param>
    /// <param name="overwrite">Whether existing files are replaced.</param>
    /// <param name="validateOutput">Checks each actual planned path before generation and again before installation.</param>
    /// <param name="cancellationToken">Cancels the render.</param>
    /// <returns>The files, the render and the receipt.</returns>
    /// <exception cref="IOException">A file exists and <paramref name="overwrite" /> is false.</exception>
    public static HmiGmExport WriteGeneralMidi(HmiMusicSource source, HmiRenderRequest request, GmRenderer renderer,
        string outputDirectory, bool overwrite, Action<string>? validateOutput,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        return WriteGeneralMidi(source, Plan(source.Song, request), renderer, outputDirectory, overwrite,
            validateOutput, cancellationToken);
    }

    /// <summary>
    ///     Writes a planned render of <paramref name="source" /> through its owned Shared sibling stage, then
    ///     <c>&lt;stem&gt;.render.json</c>. Each complete output publishes independently; failed stage retirement stays
    ///     explicit, and unrelated old fixed-name partial files are untouched.
    /// </summary>
    /// <param name="source">The song and its identity.</param>
    /// <param name="plan">The plan of <paramref name="source" />'s song (<see cref="Plan" />).</param>
    /// <param name="renderer">The General MIDI renderer.</param>
    /// <param name="outputDirectory">The folder.</param>
    /// <param name="overwrite">Whether existing files are replaced.</param>
    /// <param name="cancellationToken">Cancels the render.</param>
    /// <returns>The files, the render and the receipt.</returns>
    /// <exception cref="IOException">A file exists and <paramref name="overwrite" /> is false.</exception>
    public static HmiGmExport WriteGeneralMidi(HmiMusicSource source, HmiRenderPlan plan, GmRenderer renderer,
        string outputDirectory, bool overwrite, CancellationToken cancellationToken = default) =>
        WriteGeneralMidi(source, plan, renderer, outputDirectory, overwrite, null, cancellationToken);

    /// <summary>
    ///     Writes a planned render of <paramref name="source" /> through its owned Shared sibling stage, then
    ///     <c>&lt;stem&gt;.render.json</c>. Each complete output publishes independently; failed stage retirement stays
    ///     explicit, and unrelated old fixed-name partial files are untouched.
    /// </summary>
    /// <param name="source">The song and its identity.</param>
    /// <param name="plan">The plan of <paramref name="source" />'s song (<see cref="Plan" />).</param>
    /// <param name="renderer">The General MIDI renderer.</param>
    /// <param name="outputDirectory">The folder.</param>
    /// <param name="overwrite">Whether existing files are replaced.</param>
    /// <param name="validateOutput">Checks each actual planned path before generation and again before installation.</param>
    /// <param name="cancellationToken">Cancels the render.</param>
    /// <returns>The files, the render and the receipt.</returns>
    /// <exception cref="IOException">A file exists and <paramref name="overwrite" /> is false.</exception>
    public static HmiGmExport WriteGeneralMidi(HmiMusicSource source, HmiRenderPlan plan, GmRenderer renderer,
        string outputDirectory, bool overwrite, Action<string>? validateOutput,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(renderer);
        ArgumentNullException.ThrowIfNull(outputDirectory);
        var stem = Stem(source.Song);
        var wavePath = Path.Combine(outputDirectory, stem + WaveSuffix);
        var receiptPath = Path.Combine(outputDirectory, stem + ReceiptSuffix);
        validateOutput?.Invoke(wavePath);
        validateOutput?.Invoke(receiptPath);
        if (!overwrite)
        {
            RefuseExisting(wavePath);
            RefuseExisting(receiptPath);
        }

        HmiGmRendering? rendering = null;
        MusicWaveWriter? writer = null;
        Publish(wavePath, (stream, token) =>
        {
            writer = new MusicWaveWriter(stream, plan.Request.Format);
            rendering = Render(source.Song, plan, renderer, writer, token);
            writer.Complete();
            return Task.CompletedTask;
        }, overwrite, cancellationToken, () => validateOutput?.Invoke(wavePath));

        var receipt = Receipt(source, plan.Request, renderer.Description, rendering!, Path.GetFileName(wavePath),
            writer!.ClippedSamples);
        var receiptBytes = Serialize(receipt);
        Publish(receiptPath,
            (stream, token) => stream.WriteAsync(receiptBytes, token).AsTask(),
            overwrite, cancellationToken, () => validateOutput?.Invoke(receiptPath));
        return new HmiGmExport(wavePath, receiptPath, rendering!, receipt);
    }

    /// <summary>
    ///     What a receipt says of the loop choice on a song without a global loop: it plays to its end, and a pass
    ///     count does not apply (owner decision D2); null for a song with one.
    /// </summary>
    /// <param name="loop">The loop choice.</param>
    /// <param name="selection">The tracks that played.</param>
    /// <returns>The note, or null.</returns>
    public static string? LoopNote(HmiLoopExport loop, HmiSelection selection)
    {
        ArgumentNullException.ThrowIfNull(loop);
        ArgumentNullException.ThrowIfNull(selection);
        if (selection.Loop is not null)
        {
            return null;
        }

        return loop.Mode == HmiLoopMode.Passes
            ? string.Create(CultureInfo.InvariantCulture, $"{NoLoopNote}; {loop} does not apply")
            : NoLoopNote;
    }

    /// <summary>The receipt of a render.</summary>
    /// <param name="source">The song and its identity.</param>
    /// <param name="request">Device, master volume, loop and format.</param>
    /// <param name="renderer">The renderer's description.</param>
    /// <param name="rendering">The play and the render.</param>
    /// <param name="waveFile">The WAV's file name.</param>
    /// <param name="clippedSamples">Samples the 16-bit writer clipped (0 for float).</param>
    /// <returns>The receipt.</returns>
    public static MusicRenderReceipt Receipt(HmiMusicSource source, HmiRenderRequest request,
        GmRendererDescription renderer, HmiGmRendering rendering, string waveFile, long clippedSamples)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(renderer);
        ArgumentNullException.ThrowIfNull(rendering);
        var song = source.Song;
        var playback = rendering.Playback;
        var render = rendering.Render;
        var device = rendering.Device;
        var loop = rendering.Selection.Loop;
        var pcm = request.Format == MusicSampleFormat.Pcm16;
        return new MusicRenderReceipt
        {
            Schema = MusicRenderReceipt.CurrentSchema,
            Input = new MusicRenderInput
            {
                Source = source.Source, Entry = source.Entry, SongSha256 = source.SongSha256,
                ContainerSha256 = source.ContainerSha256
            },
            Song = new MusicRenderSong
            {
                Name = song.Name,
                DeviceType = request.Device.ToString("X4", CultureInfo.InvariantCulture),
                DeviceClass = device.Class.ToString(),
                DeviceClassEvidence = device.Evidence.ToString().ToLowerInvariant(),
                DeviceClassSites = [.. device.Sites.Select(static s => s.ToString())],
                Counterparts = device.Counterparts,
                RenderedOnItsDevice = rendering.OnItsDevice,
                Note = rendering.OnItsDevice switch
                {
                    true => null,
                    false => NotTheGameDevice,
                    _ => UnclassifiedNote
                }
            },
            Playback = new MusicRenderPlayback
            {
                MasterVolume = request.MasterVolume,
                Loop = playback.Loop.ToString(),
                Passes = playback.Loop.Passes,
                LoopStartTick = loop?.StartTick,
                LoopEndTick = loop?.EndTick,
                StopTick = playback.EndTick,
                StopSeconds = Math.Round(song.TicksToSeconds(playback.EndTick), 6),
                Stop = playback.Stop.ToString(),
                LoopApplied = playback.LoopApplied,
                LoopNote = LoopNote(playback.Loop, rendering.Selection),
                Jumps = playback.Jumps,
                JumpRules = playback.Loop.Mode == HmiLoopMode.Passes ? HmiLoopExport.JumpRuleStatus : null,
                InitMessages = playback.InitMessages,
                InitAssumption = HmiPlayer.InitAssumption,
                NoteOns = playback.NoteOns,
                NotesCutAtStop = playback.ReleasesAtStop,
                Messages = playback.Messages.Count
            },
            DeviceStage = new MusicRenderDeviceStage
            {
                Rule = GmDeviceStage.Rule, MessagesDropped = render.MessagesDropped, Dropped = render.Dropped
            },
            Renderer = new MusicRenderRenderer
            {
                Synthesizer = renderer.Synthesizer,
                Version = renderer.Version,
                Runtime = Runtime,
                SampleRate = GmRenderer.SampleRate,
                BlockFrames = GmRenderer.BlockFrames,
                MaximumPolyphony = renderer.MaximumPolyphony,
                ReverbAndChorus = renderer.ReverbAndChorus,
                MasterGain = renderer.MasterGain,
                MasterGainDb = renderer.MasterGainDb,
                MasterGainProvenance = renderer.MasterGainProvenance,
                Timing = TimingRule,
                Limitations = renderer.Limitations,
                Bank = renderer.Bank,
                Normalized = false,
                MessagesSent = render.MessagesSent,
                MessagesIgnored = render.MessagesIgnored,
                Ignored = render.Ignored,
                RestruckNotes = render.RestruckNotes
            },
            Output = new MusicRenderOutput
            {
                File = waveFile,
                Format = pcm ? "pcm16" : "float32",
                Quantization = pcm
                    ? "16-bit PCM: round(sample x 32,768), half to even, no dither, clipped to the 16-bit range and counted"
                    : "32-bit IEEE float: the samples as rendered, nothing clipped",
                SampleRate = GmRenderer.SampleRate,
                Channels = GmRenderer.Channels,
                Frames = render.Frames,
                Seconds = Math.Round(render.Seconds, 6),
                SongFrames = render.SongFrames,
                TailFrames = render.TailFrames,
                TailSeconds = Math.Round(render.TailSeconds, 6),
                TailEnd = render.TailEnd.ToString().ToLowerInvariant(),
                TailRule = TailRule,
                PeakDbfs = Rounded(render.PeakDbfs),
                RmsDbfs = Rounded(render.RmsDbfs),
                ClippedSamples = clippedSamples,
                SamplesBeyondFullScale = render.SamplesBeyondFullScale,
                PolyphonyPeak = render.PolyphonyPeak,
                PolyphonyLimitReached = render.PolyphonyLimitReached
            }
        };
    }

    /// <summary>A receipt as its file holds it: indented JSON with line feeds and a final newline.</summary>
    /// <param name="receipt">The receipt.</param>
    /// <returns>The UTF-8 bytes.</returns>
    public static byte[] Serialize(MusicRenderReceipt receipt)
    {
        ArgumentNullException.ThrowIfNull(receipt);
        return [.. JsonSerializer.SerializeToUtf8Bytes(receipt, MusicRenderReceiptJsonContext.Default.MusicRenderReceipt), (byte)'\n'];
    }

    /// <summary>A sample format as a refusal names it.</summary>
    private static string FormatName(MusicSampleFormat format)
    {
        return format == MusicSampleFormat.Pcm16 ? "16-bit PCM" : "32-bit float";
    }

    private static double? Rounded(double? value)
    {
        return value is { } v ? Math.Round(v, 3) : null;
    }

    private static void RefuseExisting(string path)
    {
        if (File.Exists(path))
        {
            throw new IOException(path + " already exists; choose another folder or allow replacing existing outputs.");
        }
    }

    /// <summary>Protects an identified original source entry without changing existing output names.</summary>
    /// <param name="inputPath">The absolute loose-file or container path captured by the owning caller.</param>
    /// <param name="outputPath">The actual computed output path supplied by this export service.</param>
    /// <exception cref="InvalidOperationException">The source identity is unavailable or the output would replace it.</exception>
    /// <remarks>Compares full paths using host case rules. It does not claim hardlink identity or hostile-race protection.</remarks>
    internal static void RefuseInputReplacement(string inputPath, string outputPath)
    {
        if (!Path.IsPathFullyQualified(inputPath))
            throw new InvalidOperationException("A music export requires its original absolute input path.");
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (string.Equals(Path.GetFullPath(inputPath), Path.GetFullPath(outputPath), comparison))
            throw new InvalidOperationException("A music export cannot replace its original input; choose another output folder.");
    }

    /// <summary>Uses Shared staging while preserving this synchronous service's worker-thread contract.</summary>
    /// <param name="destination">The complete output file.</param>
    /// <param name="write">Finishes its complete payload without retaining the borrowed staging stream.</param>
    /// <param name="overwrite">Whether final installation may replace an existing file.</param>
    /// <param name="cancellationToken">Cancels generation and the final prepublication boundary.</param>
    /// <param name="validateBeforePublish">Rechecks the actual final path after Shared closes its owned stage.</param>
    private static void Publish(string destination, Func<Stream, CancellationToken, Task> write, bool overwrite,
        CancellationToken cancellationToken, Action? validateBeforePublish = null)
    {
        Task<StagedStreamExportResult> Start() => StagedStreamExport.WriteGeneratedAsync(destination, write,
            StagedStreamPublicationPolicy.Move, overwrite, validateBeforePublish, cancellationToken);
        // Shared retirement yields before releasing its stage. A synchronous caller with a dispatcher/test
        // context must not block that same context; GUI exports already run on a worker and take the direct path.
        // Dispatch must run even after cancellation so retirement is not stranded. Start retains the original
        // token for Shared generation/publication; None controls only scheduling onto the default scheduler.
        var publication = SynchronizationContext.Current is null && TaskScheduler.Current == TaskScheduler.Default
            ? Start() : Task.Run(Start, CancellationToken.None);
        publication.GetAwaiter().GetResult();
    }
}
