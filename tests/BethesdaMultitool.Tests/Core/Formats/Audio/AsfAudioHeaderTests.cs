using System.Buffers.Binary;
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

    /// <summary>Unsigned non-PCM declarations retain their full range without claiming decoder availability.</summary>
    [Fact]
    public void Read_PreservesUnsignedFieldsAndZeroSampleWidth()
    {
        var bytes = Asf();
        const int audioObject = 30 + 104;
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(audioObject + 72), 0x8081);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(audioObject + 78), ushort.MaxValue);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(audioObject + 80), ushort.MaxValue);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(audioObject + 82), uint.MaxValue);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(audioObject + 86), uint.MaxValue);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(audioObject + 90), ushort.MaxValue);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(audioObject + 92), 0);

        var asf = AsfAudioHeader.Read(bytes, "unsigned.wma", TestContext.Current.CancellationToken);

        Assert.Equal(((int)ushort.MaxValue, (int)ushort.MaxValue), (asf.FormatTag, asf.Channels));
        Assert.Equal(((long)uint.MaxValue, (long)uint.MaxValue), (asf.SampleRate, asf.AverageBytesPerSecond));
        Assert.Equal((long)uint.MaxValue * 8, asf.BitRate);
        Assert.Equal(((int)ushort.MaxValue, 0), (asf.BlockAlign, asf.BitsPerSample));
        Assert.Equal(bytes.LongLength, asf.TotalLength);
    }

    /// <summary>The first audio declaration wins over a duplicate identity and leaves private extension bytes opaque.</summary>
    [Fact]
    public void Read_FirstAudioDeclarationWinsWithOpaqueCodecExtension()
    {
        var bytes = Asf(otherStreamFirst: true);
        const int firstAudioOffset = 30 + 104 + 78;
        const int audioObjectBytes = 96;
        var first = bytes.AsSpan(firstAudioOffset, audioObjectBytes).ToArray();
        var later = first.ToArray();
        BinaryPrimitives.WriteUInt64LittleEndian(first.AsSpan(16), audioObjectBytes + 4);
        BinaryPrimitives.WriteUInt32LittleEndian(first.AsSpan(64), 22);
        BinaryPrimitives.WriteUInt16LittleEndian(first.AsSpan(72), 0x8009);
        BinaryPrimitives.WriteUInt16LittleEndian(first.AsSpan(94), 4);
        BinaryPrimitives.WriteUInt16LittleEndian(later.AsSpan(72), 9);
        BinaryPrimitives.WriteUInt16LittleEndian(later.AsSpan(78), 0x0160);
        BinaryPrimitives.WriteUInt16LittleEndian(later.AsSpan(80), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(later.AsSpan(82), 22_050);
        BinaryPrimitives.WriteUInt32LittleEndian(later.AsSpan(86), 4_000);
        BinaryPrimitives.WriteUInt16LittleEndian(later.AsSpan(90), 1_024);
        BinaryPrimitives.WriteUInt16LittleEndian(later.AsSpan(92), 0);
        byte[] extended =
        [
            .. bytes.AsSpan(0, firstAudioOffset), .. first, 0xCC, 0xDD, 0xEE, 0xFF, .. later,
            .. bytes.AsSpan(firstAudioOffset + audioObjectBytes)
        ];
        BinaryPrimitives.WriteUInt64LittleEndian(extended.AsSpan(16), firstAudioOffset + 2 * audioObjectBytes + 4);
        BinaryPrimitives.WriteUInt32LittleEndian(extended.AsSpan(24), 4);

        var asf = AsfAudioHeader.Read(extended, "two-audio.wma", TestContext.Current.CancellationToken);

        Assert.Equal((0x0161, 2, 44_100L), (asf.FormatTag, asf.Channels, asf.SampleRate));
        Assert.Equal((16_000L, 128_000L), (asf.AverageBytesPerSecond, asf.BitRate));
        Assert.Equal((5_945, 16), (asf.BlockAlign, asf.BitsPerSample));
        Assert.Equal(114.38, asf.DurationSeconds.GetValueOrDefault(), 9);
        Assert.Equal(extended.LongLength, asf.TotalLength);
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
