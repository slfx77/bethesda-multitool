using System.Text;
using BethesdaMultitool.Core.Formats.Audio;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Audio;

/// <summary>
///     Vectors for RIFF/WAVE passthrough, shaped after Battlespire's SPIRE.SND measured
///     2026-09-06: 370 entries, all PCM 8-bit mono, and NINE that over-declare their RIFF length
///     by one byte.
/// </summary>
public sealed class RiffWaveFileTests
{
    /// <summary>Builds a minimal PCM wave; <paramref name="declaredBias" /> perturbs the RIFF length.</summary>
    private static byte[] Wave(int sampleRate = 11025, int bits = 8, int channels = 1, int samples = 4,
        int declaredBias = 0, int formatTag = 1)
    {
        var riff = new byte[44 + samples];
        "RIFF"u8.CopyTo(riff);
        BitConverter.GetBytes(riff.Length - 8 + declaredBias).CopyTo(riff, 4);
        "WAVE"u8.CopyTo(riff.AsSpan(8));
        "fmt "u8.CopyTo(riff.AsSpan(12));
        BitConverter.GetBytes(16).CopyTo(riff, 16);
        BitConverter.GetBytes((ushort)formatTag).CopyTo(riff, 20);
        BitConverter.GetBytes((ushort)channels).CopyTo(riff, 22);
        BitConverter.GetBytes(sampleRate).CopyTo(riff, 24);
        BitConverter.GetBytes(sampleRate * channels * bits / 8).CopyTo(riff, 28);
        BitConverter.GetBytes((ushort)(channels * bits / 8)).CopyTo(riff, 32);
        BitConverter.GetBytes((ushort)bits).CopyTo(riff, 34);
        "data"u8.CopyTo(riff.AsSpan(36));
        BitConverter.GetBytes(samples).CopyTo(riff, 40);
        return riff;
    }

    [Fact]
    public void IsRiffWave_RecognisesTheSignatureAndRejectsOthers()
    {
        Assert.True(RiffWaveFile.IsRiffWave(Wave()));
        Assert.False(RiffWaveFile.IsRiffWave("Creative Voice File"u8.ToArray()));
        Assert.False(RiffWaveFile.IsRiffWave([1, 2, 3]));
    }

    [Fact]
    public void Parse_ReadsTheFormatChunk()
    {
        var wave = RiffWaveFile.Parse(Wave(32000), "89");

        Assert.Equal((32000, 8, 1), (wave.SampleRate, wave.BitsPerSample, wave.Channels));
        Assert.Equal("89", wave.Name);
    }

    [Fact]
    public void Parse_RepairsALengthThatOverDeclaresByThePadByte()
    {
        // ⚠ The measured case: 9 of SPIRE.SND's 370 declare one byte more than is present, because
        // RIFF pads odd chunks and the archive stores the unpadded bytes. A strict reader rejects
        // exactly those nine; the audio in them is complete.
        var wave = RiffWaveFile.Parse(Wave(declaredBias: 1), "18");

        var declared = BitConverter.ToUInt32(wave.Riff, 4);
        Assert.Equal((uint)(wave.Riff.Length - RiffWaveFile.HeaderLength), declared);
    }

    [Fact]
    public void Parse_RepairsALengthThatUnderDeclares()
    {
        var wave = RiffWaveFile.Parse(Wave(declaredBias: -4), "x");

        Assert.Equal((uint)(wave.Riff.Length - RiffWaveFile.HeaderLength), BitConverter.ToUInt32(wave.Riff, 4));
    }

    [Fact]
    public void Parse_LeavesAWellFormedFileByteIdentical()
    {
        var original = Wave();
        var wave = RiffWaveFile.Parse(original, "ok");

        Assert.Equal(original, wave.Riff);
    }

    [Fact]
    public void Parse_RejectsANonPcmFormat()
    {
        // Passthrough is only honest for PCM; a compressed payload needs a decoder, not a copy.
        Assert.Throws<NotSupportedException>(() => RiffWaveFile.Parse(Wave(formatTag: 17), "adpcm"));
    }

    [Fact]
    public void Parse_RejectsBytesThatAreNotRiff()
    {
        Assert.Throws<InvalidDataException>(() => RiffWaveFile.Parse("not a wave!!"u8.ToArray(), "bad"));
    }

    [Fact]
    public void Parse_WithNoFormatChunk_Throws()
    {
        var riff = Wave();
        "junk"u8.CopyTo(riff.AsSpan(12)); // blank out the fmt tag

        Assert.Throws<InvalidDataException>(() => RiffWaveFile.Parse(riff, "nofmt"));
    }

    [Fact]
    public void DurationSeconds_FollowsTheFormat()
    {
        var wave = RiffWaveFile.Parse(Wave(8, 8, 1, 16), "d");

        Assert.Equal(2.0, wave.DurationSeconds, 3);
    }

    /// <summary>A RIFF/WAVE file of the given chunks in order, its RIFF length perturbed by <paramref name="declaredBias" />.</summary>
    private static byte[] WaveOf(int declaredBias, params (string Tag, byte[] Body)[] chunks)
    {
        var bytes = new List<byte>();
        bytes.AddRange("RIFF"u8.ToArray());
        bytes.AddRange(new byte[4]);
        bytes.AddRange("WAVE"u8.ToArray());
        foreach (var (tag, body) in chunks)
        {
            bytes.AddRange(Encoding.ASCII.GetBytes(tag));
            bytes.AddRange(BitConverter.GetBytes(body.Length));
            bytes.AddRange(body);
        }

        var riff = bytes.ToArray();
        BitConverter.GetBytes(riff.Length - 8 + declaredBias).CopyTo(riff, 4);
        return riff;
    }

    /// <summary>
    ///     A PCM fmt chunk body: 16 bytes, or 18 with a zero cbSize as 114 of SPIRE.SND's entries carry. The block
    ///     align is channels x bits / 8 unless <paramref name="blockAlign" /> states another; the byte rate follows it.
    /// </summary>
    private static byte[] FmtBody(int sampleRate, int bits, int channels, bool extended = false, int? blockAlign = null)
    {
        var align = blockAlign ?? channels * bits / 8;
        var body = new byte[extended ? 18 : 16];
        BitConverter.GetBytes((ushort)1).CopyTo(body, 0);
        BitConverter.GetBytes((ushort)channels).CopyTo(body, 2);
        BitConverter.GetBytes(sampleRate).CopyTo(body, 4);
        BitConverter.GetBytes(sampleRate * align).CopyTo(body, 8);
        BitConverter.GetBytes((ushort)align).CopyTo(body, 12);
        BitConverter.GetBytes((ushort)bits).CopyTo(body, 14);
        return body;
    }

    /// <summary>
    ///     The audio is the data chunk, not the file less a 44-byte header: 345 of SPIRE.SND's 370 entries carry a LIST
    ///     chunk after it and 114 an 18-byte fmt chunk before it. 16 frames at 8 Hz are 2 s; the old reading counted the
    ///     2 extra fmt bytes and the 18-byte LIST chunk as audio, 4.5 s.
    /// </summary>
    [Fact]
    public void DurationSeconds_CountsTheDataChunkNotTheChunksAroundIt()
    {
        var wave = RiffWaveFile.Parse(
            WaveOf(0, ("fmt ", FmtBody(8, 8, 1, extended: true)), ("data", new byte[16]), ("LIST", new byte[10])), "102");

        Assert.Equal(16, wave.DataLength);
        Assert.Equal(16, wave.FrameCount);
        Assert.Equal(2.0, wave.DurationSeconds, 9);
        Assert.Equal(["fmt ", "data", "LIST"], wave.ChunkTags);
    }

    /// <summary>
    ///     A frame is as many bytes as the fmt chunk's block align says: 16 data bytes are 16 / block align frames,
    ///     1.0 s at each row's rate. The first row's block align, 2, is neither size a reader could derive from the
    ///     format instead: channels x bits / 8 (the reading until 2026-10-14) and (bits + 7) / 8 x channels are both 1
    ///     for mono 8-bit, which makes 16 frames and 2.0 s. The second row is stereo 16-bit, whose block align is the
    ///     derived 4.
    /// </summary>
    [Theory]
    [InlineData(8, 8, 1, 2, 8)]
    [InlineData(4, 16, 2, 4, 4)]
    public void FrameCount_FollowsTheBlockAlign(int sampleRate, int bits, int channels, int blockAlign, int frames)
    {
        var format = FmtBody(sampleRate, bits, channels, blockAlign: blockAlign);
        var wave = RiffWaveFile.Parse(WaveOf(0, ("fmt ", format), ("data", new byte[16])), "s");

        Assert.Equal(blockAlign, wave.BlockAlign);
        Assert.Equal(frames, wave.FrameCount);
        Assert.Equal(1.0, wave.DurationSeconds, 9);
    }

    /// <summary>A data chunk that declares more than the file holds counts what the file holds.</summary>
    [Fact]
    public void DataLength_IsWhatTheFileHoldsOfTheDataChunk()
    {
        var riff = WaveOf(0, ("fmt ", FmtBody(8, 8, 1)), ("data", new byte[16]));
        BitConverter.GetBytes(100).CopyTo(riff, 40);

        Assert.Equal(16, RiffWaveFile.Parse(riff, "cut").DataLength);
    }

    /// <summary>The RIFF length the file declares stays readable after the copy is corrected (SPIRE.SND's nine).</summary>
    [Fact]
    public void Parse_KeepsTheDeclaredLengthBesideTheCorrectedOne()
    {
        var wave = RiffWaveFile.Parse(Wave(declaredBias: 1), "18");

        Assert.Equal((uint)(wave.Riff.Length - RiffWaveFile.HeaderLength + 1), wave.DeclaredLength);
        Assert.Equal((uint)(wave.Riff.Length - RiffWaveFile.HeaderLength), BitConverter.ToUInt32(wave.Riff, 4));
    }

    /// <summary>
    ///     A chunk after the data whose length runs past the file ends the walk: the length is unsigned, so 0xFFFFFF00
    ///     runs past the file. Read as a signed int it would step 256 bytes back from the chunk's body, before the file
    ///     start, and the read there would throw. A length such as 0xFFFFFFF8 would instead step back onto the same
    ///     chunk, and that regression would hang the test rather than fail it.
    /// </summary>
    [Fact]
    public void Parse_AChunkRunningPastTheFile_EndsTheWalk()
    {
        var riff = WaveOf(0, ("fmt ", FmtBody(8, 8, 1)), ("data", new byte[16]), ("junk", new byte[4]));
        BitConverter.GetBytes(0xFFFFFF00u).CopyTo(riff, 64);

        var wave = RiffWaveFile.Parse(riff, "junk");

        Assert.Equal(16, wave.DataLength);
        Assert.Equal(["fmt ", "data", "junk"], wave.ChunkTags);
    }

    /// <summary>
    ///     The audio begins where the walk found the data chunk: byte 44 after a 16-byte fmt chunk, 46 after an 18-byte
    ///     one (59 of Van Buren's 113 Sounds.grp sounds, measured 2026-12-14), 62 behind a 10-byte LIST chunk placed
    ///     before it; 0 without a data chunk. Near miss: a fixed 44, which after an 18-byte fmt chunk hands the player two
    ///     bytes of the data chunk's length field as audio and drops the last two bytes of samples.
    /// </summary>
    [Fact]
    public void DataOffset_IsWhereTheDataChunksAudioBegins()
    {
        var plain = WaveOf(0, ("fmt ", FmtBody(8, 8, 1)), ("data", new byte[4]));
        var extended = WaveOf(0, ("fmt ", FmtBody(8, 8, 1, extended: true)), ("data", new byte[4]));
        var listFirst = WaveOf(0, ("fmt ", FmtBody(8, 8, 1)), ("LIST", new byte[10]), ("data", new byte[4]));
        var noData = WaveOf(0, ("fmt ", FmtBody(8, 8, 1)));

        Assert.Equal((44, 46, 62, 0), (RiffWaveFile.Parse(plain, "a").DataOffset,
            RiffWaveFile.Parse(extended, "b").DataOffset, RiffWaveFile.Parse(listFirst, "c").DataOffset,
            RiffWaveFile.Parse(noData, "d").DataOffset));
        Assert.Equal("data", Encoding.ASCII.GetString(listFirst, 54, 4));
    }

    /// <summary>
    ///     A head names PCM when its first fmt chunk, reached within the head, declares format 1: the asset tree's 80-byte
    ///     sniff head of a plain wave does. A compressed format does not, nor a RIFF that is not WAVE, nor a fmt chunk
    ///     behind a chunk that carries it past the head's end, though the whole file is PCM.
    /// </summary>
    [Fact]
    public void IsPcm_ReadsTheFirstFmtChunkWithinTheHead()
    {
        var late = WaveOf(0, ("bext", new byte[96]), ("fmt ", FmtBody(8, 8, 1)), ("data", new byte[4]));

        Assert.True(RiffWaveFile.IsPcm(Wave()));
        Assert.False(RiffWaveFile.IsPcm(Wave(formatTag: 0x11)));
        Assert.False(RiffWaveFile.IsPcm(Encoding.ASCII.GetBytes("RIFF\0\0\0\0AVI fmt \u0010\0\0\0\u0001\0")));
        Assert.False(RiffWaveFile.IsPcm(late.AsSpan(0, 80)));
        Assert.True(RiffWaveFile.IsPcm(late));
    }
}
