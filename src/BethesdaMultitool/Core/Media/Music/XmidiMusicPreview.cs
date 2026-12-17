using System.Globalization;
using BethesdaMultitool.Core.Formats.Audio;

namespace BethesdaMultitool.Core.Media.Music;

/// <summary>A rendered song: the playable RIFF, what the driver played and what was rendered.</summary>
/// <param name="Riff">The canonical 16-bit stereo WAV.</param>
/// <param name="Playback">What the driver sends.</param>
/// <param name="Render">What was rendered and measured.</param>
/// <param name="ClippedSamples">Samples clipped to 16 bits.</param>
internal sealed record XmidiGmPreview(byte[] Riff, XmidiPlayback Playback, GmRender Render, long ClippedSamples);

/// <summary>
///     One of Arena's songs (<c>.XMI</c>, its General MIDI arrangement) rendered for listening: every message Arena's
///     own driver sends (<see cref="XmidiPlayer" />), once through (the song to its loop's end), on the General MIDI
///     bank Daggerfall's songs play on, at the same fixed level and timing (<see cref="GmRenderer" />; both games'
///     sequencers run at 120 ticks a second). Ahead of the song goes the volume ACD.EXE sets before it starts one:
///     controller 7 at 127 on each of the 16 channels (v1.07, 0x2FB61 in the unpacked program). The player's
///     volume setting, sent after the start, is not applied. The <c>.XFM</c> arrangement of the same songs is written
///     for an FM sound card and is not played here.
/// </summary>
internal static class XmidiMusicPreview
{
    /// <summary>The longest song rendered; the longest of the games runs 251 seconds.</summary>
    internal const int MaximumSeconds = 15 * 60;

    private const int MidiChannels = 16;
    private const byte VolumeController = 7;
    private const byte StartVolume = 127;

    /// <summary>Renders one song of an XMIDI file.</summary>
    /// <param name="file">The file.</param>
    /// <param name="sequence">The song's position in it; Arena's files hold one.</param>
    /// <param name="renderer">The General MIDI renderer.</param>
    /// <param name="cancellationToken">Cancels the render.</param>
    /// <returns>The song.</returns>
    /// <exception cref="NotSupportedException">The song is longer than <see cref="MaximumSeconds" />.</exception>
    public static XmidiGmPreview Render(XmidiFile file, int sequence, GmRenderer renderer,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(renderer);
        ArgumentOutOfRangeException.ThrowIfNegative(sequence);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(sequence, file.Sequences.Count);
        cancellationToken.ThrowIfCancellationRequested();
        var events = file.Sequences[sequence].ReadEvents(file.Name);
        var playback = XmidiPlayer.Play(events, XmidiLoopExport.Once, file.Name);
        if (playback.EndSeconds > MaximumSeconds)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"'{file.Name}' runs {playback.EndSeconds:F0} seconds, more than the {MaximumSeconds} rendered."));
        }

        using var stream = new MemoryStream();
        var writer = new MusicWaveWriter(stream, MusicSampleFormat.Pcm16);
        var render = renderer.Render(MessagesOf(playback), playback.EndTick, writer, cancellationToken);
        writer.Complete();
        return new XmidiGmPreview(stream.ToArray(), playback, render, writer.ClippedSamples);
    }

    /// <summary>
    ///     What the synthesizer receives, in order: the volumes ACD.EXE sets, then the driver's channel messages. The
    ///     texts a conversion to MIDI keeps (tempo, loop controllers) and system exclusive data, which no Arena song
    ///     holds, are left out.
    /// </summary>
    /// <param name="playback">What the driver plays.</param>
    /// <returns>The messages.</returns>
    internal static List<HmiPlayedMessage> MessagesOf(XmidiPlayback playback)
    {
        ArgumentNullException.ThrowIfNull(playback);
        var messages = new List<HmiPlayedMessage>(MidiChannels + playback.Items.Count);
        for (var channel = 0; channel < MidiChannels; channel++)
        {
            messages.Add(new HmiPlayedMessage(0, HmiPlayer.InitPhase, channel, 0,
                [(byte)(0xB0 | channel), VolumeController, StartVolume]));
        }

        foreach (var item in playback.Items)
        {
            if (item.Bytes[0] < 0xF0)
            {
                messages.Add(new HmiPlayedMessage(item.Tick, HmiPlayer.TrackPhase, messages.Count, 0, item.Bytes));
            }
        }

        return messages;
    }
}
