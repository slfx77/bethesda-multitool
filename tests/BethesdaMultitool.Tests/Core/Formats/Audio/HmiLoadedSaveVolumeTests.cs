using BethesdaMultitool.Core.Formats.Audio;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Audio;

/// <summary>
///     Slice S2b (TestOutput/quiet-music-investigation-20261020/DESIGN.md section 3): after a saved game loads with its
///     music slider never moved, FALL.EXE's master volume is 128 (<see cref="HmiPlayer.LoadedSaveMasterVolume" />), and
///     the player sends what the engine sends: a CC 7 of 127 scales to 128 (127 x 128 / 127), and so does a drum note of
///     velocity 127 while the drum volume is 128, each a data byte of 0x80. A standard MIDI file cannot hold that byte,
///     so the .mid writer refuses 128; a General MIDI render plays it through its device stage (GmDeviceStage).
/// </summary>
public sealed class HmiLoadedSaveVolumeTests
{
    /// <summary>
    ///     Channel 0: its claim, CC 7 127 and a note of velocity 100. The drum track: its claim (nothing sent), CC 7 127
    ///     (sent on channel 9) and drum notes of velocity 127 and 64.
    /// </summary>
    private static HmiFile Song()
    {
        byte[] melody = [0x00, 0xB0, 0x69, 0x01, 0x00, 0xB0, 0x07, 0x7F, 0x00, 0x90, 0x3C, 0x64, 0x0A, 0x14, 0xFF, 0x2F, 0x00];
        byte[] drums =
        [
            0x00, 0xB0, 0x69, 0x01, 0x00, 0xB0, 0x07, 0x7F, 0x00, 0x99, 0x24, 0x7F, 0x00, 0x00, 0x99, 0x26, 0x40, 0x00,
            0x14, 0xFF, 0x2F, 0x00
        ];
        return HmiFile.Parse(HmiSongFixture.Build(
        [
            new HmiSongFixture.Track { Channel = 0, Events = melody },
            new HmiSongFixture.Track { Channel = 9, Events = drums, DrumNotes = [0x24, 0x26] }
        ]), "LOUD.HMI");
    }

    /// <summary>The track messages the player sends at <paramref name="masterVolume" />, as hex.</summary>
    private static string[] Sent(int masterVolume)
    {
        var song = Song();
        var playback = HmiPlayer.Play(song, song.Select(HmiFile.DefaultDevice), masterVolume);
        return [.. playback.Messages.Where(static m => m.Phase == HmiPlayer.TrackPhase).Select(static m => Convert.ToHexString(m.Bytes))];
    }

    /// <summary>
    ///     At 128 the two CC 7 of 127 go out as 0x80 (channel 0 and the drum channel) and so does the drum note of
    ///     velocity 127; the drum note of 64 plays at 64 (64 x 128 / 127, truncating), the melody note unscaled. At 126
    ///     every value stays below 128. Near miss: a player that clamps to the MIDI range sends 7F where the engine sends
    ///     80.
    /// </summary>
    [Theory]
    [InlineData(128, "B00780", "B90780", "992480", "992640")]
    [InlineData(127, "B0077F", "B9077F", "99247F", "992640")]
    [InlineData(126, "B0077E", "B9077E", "99247E", "99263F")]
    public void LoadedSaveVolume_SendsTheEnginesDataBytes(int masterVolume, string volume, string drumVolume,
        string loudDrum, string softDrum)
    {
        string[] expected = ["B07900", volume, "903C64", drumVolume, loudDrum, softDrum];

        var sent = Sent(masterVolume);

        Assert.Equal(expected, sent);
        Assert.Equal(masterVolume == HmiPlayer.LoadedSaveMasterVolume ? 3 : 0,
            sent.Count(static m => Convert.FromHexString(m).AsSpan(1).Contains((byte)0x80)));
    }

    /// <summary>The player takes 0 to 128 and refuses 129; the .mid writer takes 0 to 127 and refuses 128 by name.</summary>
    [Fact]
    public void MasterVolume_PlayerTakes128_TheMidWriterRefusesIt()
    {
        var song = Song();

        Assert.Throws<ArgumentOutOfRangeException>(() => HmiPlayer.Play(song, song.Select(HmiFile.DefaultDevice), 129));
        var refusal = Assert.Throws<ArgumentOutOfRangeException>(() =>
            HmiMidiConverter.Convert(song, HmiFile.DefaultDevice, HmiPlayer.LoadedSaveMasterVolume));
        Assert.Contains("cannot hold the data bytes of 128", refusal.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentOutOfRangeException>(() => song.ToStandardMidi(masterVolume: HmiPlayer.LoadedSaveMasterVolume));
        Assert.NotEmpty(song.ToStandardMidi(masterVolume: HmiPlayer.DefaultMasterVolume));
    }
}
