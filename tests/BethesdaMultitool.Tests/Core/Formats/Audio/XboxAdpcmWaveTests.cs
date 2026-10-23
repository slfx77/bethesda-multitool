using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Audio;
using Slfx77.Multitool.Media.Audio;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Audio.ConsoleAudioFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Audio;

/// <summary>
///     The Xbox IMA ADPCM route (Track I package 9): <see cref="RiffWaveFile.IsXboxAdpcm" /> picks the files and
///     <see cref="XboxAdpcmWave" /> reads and decodes them through Shared (canonical main bab1bf0b), on hand-built blocks
///     whose samples <see cref="ConsoleAudioFixtures" /> works out by hand. Each test names the rival reading it rules
///     out: the PC IMA block of 65 samples, the high nibble first, 64 nibbles after an unused header (one sample early),
///     the 64th nibble used, a stereo block read as two mono halves, the strict container reader.
/// </summary>
public sealed class XboxAdpcmWaveTests
{
    /// <summary>
    ///     One mono block decodes to the 64 hand-computed samples: the header sample, then 63 nibbles low first. The rival
    ///     readings differ at once: high nibble first gives 1000 at frame 1 (nibble 0 at step 7 adds nothing), 64 nibbles
    ///     after an unused header give 1013 at frame 0.
    /// </summary>
    [Fact]
    public void Decode_MonoBlock_IsTheHeaderThenSixtyThreeLowFirstNibbles()
    {
        var wave = XboxAdpcmWave.Read(XboxWave(1, MonoBlock()), "cave.wav", TestContext.Current.CancellationToken);

        var samples = wave.Decode(TestContext.Current.CancellationToken);

        Assert.Equal(MonoSamples(), samples);
        Assert.Equal(1000, samples[0]);
        Assert.Equal(1013, samples[1]);
        Assert.Equal((1, Rate, 1L, 64L), (wave.Channels, wave.SampleRate, wave.BlockCount, wave.FrameCount));
    }

    /// <summary>The 64th nibble feeds no sample: a block whose last high nibble is F decodes as the one whose is 0.</summary>
    [Fact]
    public void Decode_TheSixtyFourthNibbleIsUnused()
    {
        var plain = XboxAdpcmWave.Read(XboxWave(1, MonoBlock()), "a.wav", TestContext.Current.CancellationToken);
        var marked = XboxAdpcmWave.Read(XboxWave(1, MonoBlock(0xF)), "b.wav", TestContext.Current.CancellationToken);

        Assert.Equal(plain.Decode(TestContext.Current.CancellationToken),
            marked.Decode(TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     A block is 64 frames, not the 65 the PC IMA reading (format 0x0011) takes from the same 36 bytes: three blocks
    ///     are 192 frames, each block starting again from its own header.
    /// </summary>
    [Fact]
    public void Decode_ThreeBlocks_AreSixtyFourFramesEach()
    {
        byte[] blocks = [.. MonoBlock(), .. MonoBlock(), .. MonoBlock()];
        var wave = XboxAdpcmWave.Read(XboxWave(1, blocks), "three.wav", TestContext.Current.CancellationToken);

        var samples = wave.Decode(TestContext.Current.CancellationToken);

        short[] expected = [.. MonoSamples(), .. MonoSamples(), .. MonoSamples()];
        Assert.Equal(192, samples.Length);
        Assert.Equal(192L, wave.FrameCount);
        Assert.Equal(expected, samples);
    }

    /// <summary>
    ///     A stereo block interleaves 4-byte words after both headers, and the frames come out interleaved left first.
    ///     The channels differ from frame 0, so a left/right swap fails, and the near miss of reading the block as a
    ///     36-byte left half and a 36-byte right half takes the right header from left data: -500 is not there.
    /// </summary>
    [Fact]
    public void Decode_StereoBlock_InterleavesFourByteWordsAfterBothHeaders()
    {
        var wave = XboxAdpcmWave.Read(XboxWave(2, StereoBlock()), "dagoth.wav", TestContext.Current.CancellationToken);

        var samples = wave.Decode(TestContext.Current.CancellationToken);

        short[] firstFrames = [1000, -500, 1013, -500, 1015, -487];
        Assert.Equal(StereoSamples(), samples);
        Assert.Equal(firstFrames, samples[..6]);
        Assert.Equal((2, 1L, 64L), (wave.Channels, wave.BlockCount, wave.FrameCount));
    }

    /// <summary>
    ///     A data chunk that declares more than the file holds reads as what it holds, the declaration kept beside it
    ///     (46 and 57 retail files). Shared's strict reader refuses the same bytes, which is why the route opts in.
    /// </summary>
    [Fact]
    public async Task Read_AShortDataChunk_KeepsTheDeclarationAndDecodesWhatIsHeld()
    {
        byte[] blocks = [.. MonoBlock(), .. MonoBlock()];
        var riff = XboxWave(1, blocks, declaredData: 108);

        var wave = XboxAdpcmWave.Read(riff, "Hlo_AF120.wav", TestContext.Current.CancellationToken);

        Assert.True(wave.Container.IsDataTruncated);
        Assert.Equal((72L, 108L), (wave.Container.DataLength, wave.Container.DeclaredDataLength));
        Assert.Equal(128, wave.Decode(TestContext.Current.CancellationToken).Length);
        using var stream = new MemoryStream(riff, false);
        await Assert.ThrowsAsync<InvalidWaveContainerException>(() =>
            WaveContainerReader.ReadXboxAdpcmAsync(stream, false, riff.Length, TestContext.Current.CancellationToken));
    }

    /// <summary>Bytes after the last whole block are not decoded, never padded into another block.</summary>
    [Fact]
    public void Read_BytesAfterTheLastWholeBlock_AreLeftUndecoded()
    {
        byte[] blocks = [.. MonoBlock(), .. MonoBlock(), .. new byte[10]];

        var wave = XboxAdpcmWave.Read(XboxWave(1, blocks), "tail.wav", TestContext.Current.CancellationToken);

        Assert.Equal((2L, 72L, 10, 128L),
            (wave.BlockCount, wave.CompleteDataBytes, wave.DroppedPartialBlockBytes, wave.FrameCount));
        Assert.Equal(128, wave.Decode(TestContext.Current.CancellationToken).Length);
    }

    /// <summary>
    ///     The block geometry and the whole-block count are Shared's player's to judge: a stereo file whose blocks are 36
    ///     bytes (a mono block's size) and a file holding 20 data bytes (less than one block) are refused by
    ///     XboxImaAdpcmAudioSource's constructor, whose exception comes back as the inner one, the file named in front.
    ///     A copy of its checks in BMT would throw without that inner exception.
    /// </summary>
    [Fact]
    public void Read_GeometrySharedsPlayerRefuses_IsRefusedWithTheFileName()
    {
        byte[][] refused = [XboxWave(2, StereoBlock(), blockAlign: 36), XboxWave(1, new byte[20])];

        foreach (var riff in refused)
        {
            var refusal = Assert.Throws<InvalidDataException>(() =>
                XboxAdpcmWave.Read(riff, "bad.wav", TestContext.Current.CancellationToken));
            Assert.StartsWith("'bad.wav': ", refusal.Message, StringComparison.Ordinal);
            Assert.IsType<InvalidDataException>(refusal.InnerException);
        }
    }

    /// <summary>A step index above 88 or a reserved byte that is not 0 in any block header is refused before decoding.</summary>
    [Theory]
    [InlineData(2, 89)]
    [InlineData(3, 1)]
    public void Read_AMalformedBlockHeader_IsRefused(int offset, int value)
    {
        var second = MonoBlock();
        second[offset] = (byte)value;
        var riff = XboxWave(1, [.. MonoBlock(), .. second]);

        Assert.Throws<InvalidDataException>(() =>
            XboxAdpcmWave.Read(riff, "bad.wav", TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     The route claims format 0x0069 only. PCM keeps its pass-through, and the PC's IMA ADPCM (0x0011, the near-miss
    ///     reading) is not claimed; <see cref="RiffWaveFile.Parse" /> still refuses 0x0069, so nothing passes it through.
    /// </summary>
    [Fact]
    public void IsXboxAdpcm_ClaimsOnlyFormat0x0069()
    {
        Assert.True(RiffWaveFile.IsXboxAdpcm(XboxWave(1, MonoBlock())));
        Assert.False(RiffWaveFile.IsXboxAdpcm(XboxWave(1, MonoBlock(), formatTag: 0x0011)));
        Assert.False(RiffWaveFile.IsXboxAdpcm(XboxWave(1, MonoBlock(), formatTag: 1)));
        Assert.False(RiffWaveFile.IsXboxAdpcm(MonoAiff()));
        Assert.Throws<NotSupportedException>(() => RiffWaveFile.Parse(XboxWave(1, MonoBlock()), "cave.wav"));
        Assert.Throws<NotSupportedException>(() =>
            XboxAdpcmWave.Read(XboxWave(1, MonoBlock(), formatTag: 0x0011), "ima.wav",
                TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     The playable form is a canonical 16-bit PCM RIFF/WAVE (44-byte header, format 1) at the source's rate and
    ///     channel count, holding the decoded samples little-endian.
    /// </summary>
    [Fact]
    public void DecodeToPcmWave_IsCanonicalSixteenBitPcm()
    {
        var wave = XboxAdpcmWave.Read(XboxWave(2, StereoBlock()), "dagoth.wav", TestContext.Current.CancellationToken);

        var riff = wave.DecodeToPcmWave(TestContext.Current.CancellationToken);

        Assert.Equal(44 + 128 * 2, riff.Length);
        Assert.Equal((ushort)1, BinaryPrimitives.ReadUInt16LittleEndian(riff.AsSpan(20)));
        Assert.Equal((ushort)2, BinaryPrimitives.ReadUInt16LittleEndian(riff.AsSpan(22)));
        Assert.Equal(Rate, BinaryPrimitives.ReadInt32LittleEndian(riff.AsSpan(24)));
        Assert.Equal((ushort)16, BinaryPrimitives.ReadUInt16LittleEndian(riff.AsSpan(34)));
        Assert.Equal(StereoSamples(), PcmSamples(riff));
    }
}
