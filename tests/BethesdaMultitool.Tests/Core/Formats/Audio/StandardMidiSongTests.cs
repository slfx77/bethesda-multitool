using BethesdaMultitool.Core.Media.Music;
using MeltySynth;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Audio;

public sealed class StandardMidiSongTests
{
    private static byte[] OneQuarter() =>
    [
        .. "MThd"u8, 0, 0, 0, 6, 0, 0, 0, 1, 0, 24,
        .. "MTrk"u8, 0, 0, 0, 12,
        0, 0x90, 60, 100, 24, 0x80, 60, 0, 0, 0xFF, 0x2F, 0
    ];

    [Fact]
    public void ReadsDefaultTempoWithoutLoadingASoundFont()
    {
        var song = StandardMidiSong.Read(OneQuarter());
        Assert.Equal(0, song.Format);
        Assert.Equal(1, song.Tracks);
        Assert.Equal(24, song.TicksPerQuarterNote);
        Assert.Equal(TimeSpan.FromSeconds(0.5), song.Duration);
    }

    [Fact]
    public void PreviewRejectsOversizeSoundBeforeLoadingTheSoundFont()
    {
        var song = StandardMidiSong.Read(OneQuarter());
        var bank = new Lazy<SoundFont>(() => throw new InvalidOperationException("Unused SoundFont."));

        Assert.Throws<NotSupportedException>(() => song.RenderPreview(bank, 128 * 1024,
            TestContext.Current.CancellationToken));
        Assert.False(bank.IsValueCreated);
    }

    [Theory]
    [InlineData(9, 2)]     // Independently timed format 2 tracks.
    [InlineData(12, 231)]  // SMPTE timing.
    [InlineData(21, 20)]   // Declared track extends past the input.
    public void RefusesUnsupportedOrTruncatedTracks(int offset, byte value)
    {
        var data = OneQuarter();
        data[offset] = value;
        Assert.Throws<InvalidDataException>(() => StandardMidiSong.Read(data));
    }
}
