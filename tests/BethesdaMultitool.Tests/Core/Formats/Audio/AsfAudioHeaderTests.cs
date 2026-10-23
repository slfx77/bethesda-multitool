using BethesdaMultitool.Core.Formats.Audio;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Audio.ConsoleAudioFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Audio;

/// <summary>
///     <see cref="AsfAudioHeader" /> (Track I package 10), on a minimal ASF file Shared's AsfAudioContainerReader admits:
///     the audio stream's WAVEFORMATEX from the header, the duration and length from Shared.
/// </summary>
public sealed class AsfAudioHeaderTests
{
    /// <summary>
    ///     The stream reads as Morrowind Title.wma's does: WMA version 2 (0x0161), stereo, 44,100 Hz, 16,000 bytes a
    ///     second (128,000 bits), block align 5,945, 16 bits, and 114.38 s of play duration less preroll.
    /// </summary>
    [Fact]
    public void Read_ReportsTheAudioStreamAndTheDuration()
    {
        var bytes = Asf();

        var asf = AsfAudioHeader.Read(bytes, "Morrowind Title.wma", TestContext.Current.CancellationToken);

        Assert.Equal((0x0161, 2, 44_100L), (asf.FormatTag, asf.Channels, asf.SampleRate));
        Assert.Equal((16_000L, 128_000L), (asf.AverageBytesPerSecond, asf.BitRate));
        Assert.Equal((5_945, 16), (asf.BlockAlign, asf.BitsPerSample));
        Assert.NotNull(asf.DurationSeconds);
        Assert.Equal(114.38, asf.DurationSeconds.GetValueOrDefault(), 9);
        Assert.Equal(bytes.LongLength, asf.TotalLength);
    }

    /// <summary>
    ///     The format comes from the first audio stream properties object, not the first stream properties object: here a
    ///     stream of another type comes first, with no type-specific data, so reading a WAVEFORMATEX from it would read the
    ///     next object's header as one.
    /// </summary>
    [Fact]
    public void Read_SkipsAStreamOfAnotherType()
    {
        var asf = AsfAudioHeader.Read(Asf(otherStreamFirst: true), "two.wma", TestContext.Current.CancellationToken);

        Assert.Equal((0x0161, 2, 44_100L), (asf.FormatTag, asf.Channels, asf.SampleRate));
    }

    /// <summary>
    ///     Bytes Shared does not admit are refused: the same file with the header's second reserved byte 1 instead of 2,
    ///     and with its data object cut off.
    /// </summary>
    [Fact]
    public void Read_BytesSharedDoesNotAdmit_AreRefused()
    {
        var reserved = Asf();
        reserved[29] = 1;
        var cut = Asf()[..^20];

        Assert.Throws<InvalidDataException>(() =>
            AsfAudioHeader.Read(reserved, "reserved.wma", TestContext.Current.CancellationToken));
        Assert.Throws<InvalidDataException>(() =>
            AsfAudioHeader.Read(cut, "cut.wma", TestContext.Current.CancellationToken));
    }

    /// <summary>An ASF file opens with the header object's GUID; a RIFF file, an AIFF file and the data object's GUID do not.</summary>
    [Fact]
    public void IsAsf_TakesOnlyTheHeaderObjectGuid()
    {
        var dataObjectFirst = Asf();
        dataObjectFirst[0] = 0x36;

        Assert.True(AsfAudioHeader.IsAsf(Asf()));
        Assert.False(AsfAudioHeader.IsAsf(dataObjectFirst));
        Assert.False(AsfAudioHeader.IsAsf(XboxWave(1, MonoBlock())));
        Assert.False(AsfAudioHeader.IsAsf(MonoAiff()));
    }
}
