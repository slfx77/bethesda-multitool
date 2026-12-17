using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Media.Music;
using BethesdaMultitool.Tests.Core.Formats.Audio;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Music;

/// <summary>
///     An Arena song rendered for listening (<see cref="XmidiMusicPreview" />), on synthetic streams
///     (<see cref="XmidiTestFiles" />) and the test's own sound bank (<see cref="SoundFontTestBank" />): what the
///     synthesizer is sent, how long the sound runs, and what is refused.
/// </summary>
public sealed class XmidiMusicPreviewTests
{
    private static readonly MeltySynthGmRenderer Renderer = new(SoundFontTestBank.Bank());

    /// <summary>
    ///     Full volume on the 16 channels goes first, then the driver's channel messages in its order. The loop
    ///     controllers (CC 116 and 117), which the driver handles itself and a MIDI file keeps as text, are not sent.
    ///     Near miss: without the volumes a song that sets none would play at the synthesizer's 100.
    /// </summary>
    [Fact]
    public void Messages_AreTheVolumesThenTheDriversOwn()
    {
        var playback = XmidiTestFiles.Play(XmidiLoopExport.Once, XmidiTestFiles.For(0), XmidiTestFiles.Note(60, 100),
            XmidiTestFiles.Delay(100), XmidiTestFiles.Note(64, 20), XmidiTestFiles.Delay(40), XmidiTestFiles.Next(127),
            XmidiTestFiles.EndOfTrack);

        var sent = XmidiMusicPreview.MessagesOf(playback)
            .Select(static message => XmidiTestFiles.Describe(message.Tick, message.Bytes)).ToList();

        Assert.Equal(["0:B0077F", "0:B1077F", "0:B2077F", "0:B3077F", "0:B4077F", "0:B5077F", "0:B6077F", "0:B7077F",
            "0:B8077F", "0:B9077F", "0:BA077F", "0:BB077F", "0:BC077F", "0:BD077F", "0:BE077F", "0:BF077F"],
            sent[..16]);
        Assert.Equal(XmidiTestFiles.ChannelMessages(playback), sent[16..]);
        Assert.Contains(XmidiTestFiles.On(0, 60), sent);
        Assert.Contains(XmidiTestFiles.On(100, 64), sent);
        Assert.Contains(playback.Items, static item => item.Bytes[0] == 0xFF);
        Assert.DoesNotContain(sent, static message => message.Contains(":FF", StringComparison.Ordinal));
    }

    /// <summary>
    ///     A song of 240 ticks is two seconds and its tail: 44,100 Hz, 16 bits, two channels, sound in the first
    ///     second. Two renders write the same bytes.
    /// </summary>
    [Fact]
    public void Render_IsAWaveOfTheSong()
    {
        var file = XmidiFile.Parse(XmidiTestFiles.Stream(XmidiTestFiles.Note(60, 100), XmidiTestFiles.Delay(120),
            XmidiTestFiles.Delay(120), XmidiTestFiles.EndOfTrack), "SONG.XMI");

        var song = XmidiMusicPreview.Render(file, 0, Renderer, TestContext.Current.CancellationToken);
        var again = XmidiMusicPreview.Render(file, 0, Renderer, TestContext.Current.CancellationToken);

        Assert.Equal(240, song.Playback.EndTick);
        Assert.Equal(88_200, song.Render.SongFrames);
        Assert.Equal(44 + (4 * song.Render.Frames), song.Riff.Length);
        Assert.Equal((44_100, 16, 2), (BinaryPrimitives.ReadInt32LittleEndian(song.Riff.AsSpan(24)),
            BinaryPrimitives.ReadInt16LittleEndian(song.Riff.AsSpan(34)),
            BinaryPrimitives.ReadInt16LittleEndian(song.Riff.AsSpan(22))));
        Assert.True(song.Riff.AsSpan(44, 44_100).IndexOfAnyExcept((byte)0) >= 0);
        Assert.Equal(song.Riff, again.Riff);
    }

    /// <summary>
    ///     A song over the bound (here 108,077 ticks, 15 minutes and a little) and a song the file lacks are refused.
    /// </summary>
    [Fact]
    public void Render_RefusesWhatItCannotPlay()
    {
        var token = TestContext.Current.CancellationToken;
        var endless = XmidiFile.Parse(XmidiTestFiles.Stream(
            [.. Enumerable.Repeat(XmidiTestFiles.Delay(127), 851), XmidiTestFiles.EndOfTrack]), "LONG.XMI");

        var refusal = Assert.Throws<NotSupportedException>(() =>
            XmidiMusicPreview.Render(endless, 0, Renderer, token));
        Assert.Contains("'LONG.XMI' runs 901 seconds", refusal.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentOutOfRangeException>(() => XmidiMusicPreview.Render(endless, 1, Renderer, token));
    }
}
