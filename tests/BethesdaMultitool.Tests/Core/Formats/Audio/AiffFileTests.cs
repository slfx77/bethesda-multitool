using BethesdaMultitool.Core.Formats.Audio;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Audio.ConsoleAudioFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Audio;

/// <summary>
///     <see cref="AiffFile" />, the AIFF reader the Morrowind Xbox discs' one AIFF footstep (FOOT\dirtFOOT\runl2.wav, named
///     .wav) needs, on hand-built files: COMM and SSND read through the IFF chunk walk (big-endian lengths, odd chunks
///     padded), the 80-bit extended rate, and the samples turned from AIFF's big-endian signed order into WAVE's.
/// </summary>
public sealed class AiffFileTests
{
    /// <summary>
    ///     16-bit samples come out little-endian: 0x0102 is 02 01, never 01 02 (the near miss of copying them as stored,
    ///     which reads 513 for 258). The APPL chunk before the sound is odd-length, so a walk that skips the pad byte
    ///     misses the SSND chunk.
    /// </summary>
    [Fact]
    public void Parse_SixteenBitSamples_TurnLittleEndian()
    {
        var aiff = AiffFile.Parse(MonoAiff(), "runl2.wav");

        Assert.Equal([0x02, 0x01, 0xFE, 0xFF, 0xFF, 0x7F, 0x00, 0x80], aiff.Samples);
        Assert.Equal((1, 4, 16, 44_100), (aiff.Channels, aiff.FrameCount, aiff.BitsPerSample, aiff.SampleRate));
        Assert.Equal(44_100d, aiff.DeclaredSampleRate);
        Assert.Equal(["COMM", "APPL", "SSND"], aiff.ChunkTags);
    }

    /// <summary>8-bit AIFF samples are signed and WAVE's unsigned: 0, 127, -128 and -1 become 128, 255, 0 and 127.</summary>
    [Fact]
    public void Parse_EightBitSamples_TurnUnsigned()
    {
        var bytes = Aiff("AIFF", ("COMM", Comm(2, 2, 8, Rate44100())), ("SSND", Ssnd([0x00, 0x7F, 0x80, 0xFF])));

        var aiff = AiffFile.Parse(bytes, "eight.aif");

        Assert.Equal([0x80, 0xFF, 0x00, 0x7F], aiff.Samples);
        Assert.Equal((2, 2, 8), (aiff.Channels, aiff.FrameCount, aiff.BitsPerSample));
    }

    /// <summary>
    ///     The rate is an 80-bit extended number, kept as stored and rounded for the WAVE header: 40 0C AC 46 is 11,025.5 Hz,
    ///     which a WAVE header writes as 11,026.
    /// </summary>
    [Fact]
    public void Parse_AFractionalRate_IsKeptAndRounded()
    {
        byte[] rate = [0x40, 0x0C, 0xAC, 0x46, 0, 0, 0, 0, 0, 0];
        var bytes = Aiff("AIFF", ("COMM", Comm(1, 1, 16, rate)), ("SSND", Ssnd([0x00, 0x01])));

        var aiff = AiffFile.Parse(bytes, "odd-rate.aif");

        Assert.Equal(11_025.5, aiff.DeclaredSampleRate);
        Assert.Equal(11_026, aiff.SampleRate);
    }

    /// <summary>SSND's offset skips that many bytes before the first sample.</summary>
    [Fact]
    public void Parse_TheSoundChunkOffset_IsSkipped()
    {
        var bytes = Aiff("AIFF", ("COMM", Comm(1, 1, 16, Rate44100())), ("SSND", Ssnd([0x12, 0x34], offset: 4)));

        Assert.Equal([0x34, 0x12], AiffFile.Parse(bytes, "offset.aif").Samples);
    }

    /// <summary>A sound chunk that holds fewer frames than COMM declares gives the frames it holds, the declaration kept.</summary>
    [Fact]
    public void Parse_FewerFramesThanDeclared_GivesTheFramesHeld()
    {
        var bytes = Aiff("AIFF", ("COMM", Comm(1, 5, 16, Rate44100())), ("SSND", Ssnd([0x00, 0x01, 0x00, 0x02])));

        var aiff = AiffFile.Parse(bytes, "short.aif");

        Assert.Equal((2, 5L), (aiff.FrameCount, aiff.DeclaredFrameCount));
        Assert.Equal(4, aiff.Samples.Length);
    }

    /// <summary>A 12-bit sample sits left-justified in two bytes, so it is written as 16-bit and declared as 12.</summary>
    [Fact]
    public void Parse_TwelveBitSamples_KeepTheirTwoByteContainer()
    {
        var bytes = Aiff("AIFF", ("COMM", Comm(1, 1, 12, Rate44100())), ("SSND", Ssnd([0x7F, 0xF0])));

        var aiff = AiffFile.Parse(bytes, "twelve.aif");

        Assert.Equal((12, 16), (aiff.DeclaredBitsPerSample, aiff.BitsPerSample));
        Assert.Equal([0xF0, 0x7F], aiff.Samples);
    }

    /// <summary>AIFF-C is recognized as the AIFF family but refused: its samples may be compressed.</summary>
    [Fact]
    public void Parse_AiffC_IsRefused()
    {
        var bytes = Aiff("AIFC", ("COMM", Comm(1, 1, 16, Rate44100())), ("SSND", Ssnd([0x00, 0x01])));

        Assert.True(AiffFile.IsAiff(bytes));
        Assert.Throws<NotSupportedException>(() => AiffFile.Parse(bytes, "compressed.aifc"));
    }

    /// <summary>Not AIFF, no COMM chunk, or no SSND chunk: each refused as malformed.</summary>
    [Fact]
    public void Parse_MissingPieces_AreRefused()
    {
        Assert.False(AiffFile.IsAiff(XboxWave(1, MonoBlock())));
        Assert.Throws<InvalidDataException>(() => AiffFile.Parse(XboxWave(1, MonoBlock()), "riff.wav"));
        Assert.Throws<InvalidDataException>(() =>
            AiffFile.Parse(Aiff("AIFF", ("SSND", Ssnd([0x00, 0x01]))), "nocomm.aif"));
        Assert.Throws<InvalidDataException>(() =>
            AiffFile.Parse(Aiff("AIFF", ("COMM", Comm(1, 1, 16, Rate44100()))), "nosound.aif"));
    }
}
