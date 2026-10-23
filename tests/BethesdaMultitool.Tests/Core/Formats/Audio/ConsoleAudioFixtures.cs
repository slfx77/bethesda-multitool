using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Tests.Core.Formats.Audio;

/// <summary>
///     Hand-built console audio for the synthetic tests (Track I packages 9 and 10): Xbox IMA ADPCM WAVE files, AIFF files
///     and minimal ASF (Windows Media Audio) headers. The ADPCM samples are worked out by hand from the IMA 1992 step and
///     index tables, each step adding ((2n + 1) x step) >> 3 for the nibble's low three bits n and subtracting it when its
///     sign bit is set:
///     <list type="bullet">
///         <item>
///             Mono block: header sample 1000 at step index 0, data bytes 07 9C, then zeros. Nibble 7 (step 7) adds 13:
///             1013, index 8. Nibble 0 (step 16) adds 2: 1015, index 7. Nibble C (step 14) subtracts 15: 1000, index 9.
///             Nibble 9 (step 17) subtracts 6: 994, index 8. Zeros then add 2, 1, 1, 1, 1, 1, 1, 1 down the steps
///             (16, 14, 13, 12, 11, 10, 9, 8) to 1003 at frame 12, and step 7 adds nothing: 1003 to frame 63.
///         </item>
///         <item>
///             Stereo block: the left channel as the mono block; the right header -500 at index 0 with its first data byte
///             70: nibble 0 at step 7 adds nothing (-500), nibble 7 adds 13 (-487, index 8), then zeros climb by 2, 1, 1,
///             1, 1, 1, 1, 1 to -478 at frame 10, where it stays.
///         </item>
///     </list>
/// </summary>
internal static class ConsoleAudioFixtures
{
    /// <summary>The four big-endian samples of <see cref="MonoAiff" />: 0x0102, -2, 32767, -32768.</summary>
    private static readonly byte[] MonoAiffSamples = [0x01, 0x02, 0xFF, 0xFE, 0x7F, 0xFF, 0x80, 0x00];

    /// <summary>The synthetic files' sample rate.</summary>
    public const int Rate = 22_050;

    /// <summary>The ASF fixture's play duration in 100 ns units, Morrowind Title.wma's (116.98 s).</summary>
    public const long PlayDuration = 1_169_800_000;

    /// <summary>The ASF fixture's preroll in milliseconds, Morrowind Title.wma's: with the play duration, 114.38 s.</summary>
    public const long Preroll = 2_600;

    /// <summary>The 64 samples of <see cref="MonoBlock" />.</summary>
    public static short[] MonoSamples() =>
        [1000, 1013, 1015, 1000, 994, 996, 997, 998, 999, 1000, 1001, 1002, .. Enumerable.Repeat((short)1003, 52)];

    /// <summary>The 64 right-channel samples of <see cref="StereoBlock" /> (the left channel's are <see cref="MonoSamples" />).</summary>
    public static short[] RightSamples() =>
        [-500, -500, -487, -485, -484, -483, -482, -481, -480, -479, -478, .. Enumerable.Repeat((short)-478, 53)];

    /// <summary><see cref="MonoSamples" /> and <see cref="RightSamples" /> interleaved, left first.</summary>
    public static short[] StereoSamples()
    {
        var left = MonoSamples();
        var right = RightSamples();
        var samples = new short[128];
        for (var frame = 0; frame < 64; frame++)
        {
            samples[2 * frame] = left[frame];
            samples[2 * frame + 1] = right[frame];
        }

        return samples;
    }

    /// <summary>
    ///     One 36-byte mono block: header 1000 at step index 0, data 07 9C and zeros; the last data byte's high nibble,
    ///     the 64th, which no sample uses, set to <paramref name="unusedNibble" />.
    /// </summary>
    public static byte[] MonoBlock(byte unusedNibble = 0)
    {
        var block = new byte[36];
        BinaryPrimitives.WriteInt16LittleEndian(block, 1000);
        block[4] = 0x07;
        block[5] = 0x9C;
        block[35] = (byte)(unusedNibble << 4);
        return block;
    }

    /// <summary>
    ///     One 72-byte stereo block: both 4-byte headers, then 4-byte words alternating left and right. The left words are
    ///     the mono block's data (07 9C 00 00, then zeros), the right's first word 70 00 00 00.
    /// </summary>
    public static byte[] StereoBlock()
    {
        var block = new byte[72];
        BinaryPrimitives.WriteInt16LittleEndian(block, 1000);
        BinaryPrimitives.WriteInt16LittleEndian(block.AsSpan(4), -500);
        block[8] = 0x07;
        block[9] = 0x9C;
        block[12] = 0x70;
        return block;
    }

    /// <summary>
    ///     An Xbox ADPCM RIFF/WAVE as the Morrowind Xbox discs lay one out: a 20-byte fmt chunk (tag 0x0069, 4 bits,
    ///     cbSize 2, 64 samples a block) and the data chunk. <paramref name="declaredData" /> may state more data than
    ///     the file holds, as 46 and 57 retail files do; the RIFF length then counts the declared data, as theirs does.
    /// </summary>
    public static byte[] XboxWave(int channels, byte[] blocks, int? declaredData = null, int? blockAlign = null,
        int formatTag = 0x0069)
    {
        var align = blockAlign ?? 36 * channels;
        var declared = declaredData ?? blocks.Length;
        var wave = new byte[48 + blocks.Length];
        "RIFF"u8.CopyTo(wave);
        BinaryPrimitives.WriteInt32LittleEndian(wave.AsSpan(4), 40 + declared + (declared & 1));
        "WAVE"u8.CopyTo(wave.AsSpan(8));
        "fmt "u8.CopyTo(wave.AsSpan(12));
        BinaryPrimitives.WriteInt32LittleEndian(wave.AsSpan(16), 20);
        BinaryPrimitives.WriteUInt16LittleEndian(wave.AsSpan(20), (ushort)formatTag);
        BinaryPrimitives.WriteUInt16LittleEndian(wave.AsSpan(22), (ushort)channels);
        BinaryPrimitives.WriteInt32LittleEndian(wave.AsSpan(24), Rate);
        BinaryPrimitives.WriteInt32LittleEndian(wave.AsSpan(28), Rate * align / 64);
        BinaryPrimitives.WriteUInt16LittleEndian(wave.AsSpan(32), (ushort)align);
        BinaryPrimitives.WriteUInt16LittleEndian(wave.AsSpan(34), 4);
        BinaryPrimitives.WriteUInt16LittleEndian(wave.AsSpan(36), 2);
        BinaryPrimitives.WriteUInt16LittleEndian(wave.AsSpan(38), 64);
        "data"u8.CopyTo(wave.AsSpan(40));
        BinaryPrimitives.WriteInt32LittleEndian(wave.AsSpan(44), declared);
        blocks.CopyTo(wave, 48);
        return wave;
    }

    /// <summary>The 16-bit samples of a canonical 44-byte-header PCM RIFF/WAVE, as a WavWriter output holds them.</summary>
    public static short[] PcmSamples(byte[] riff)
    {
        var samples = new short[(riff.Length - 44) / 2];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = BinaryPrimitives.ReadInt16LittleEndian(riff.AsSpan(44 + 2 * i));
        }

        return samples;
    }

    /// <summary>An AIFF (or, with <paramref name="formType" /> AIFC, AIFF-C) FORM of the given chunks, padded as IFF pads.</summary>
    public static byte[] Aiff(string formType, params (string Tag, byte[] Body)[] chunks)
    {
        var body = new List<byte>();
        body.AddRange(Encoding.ASCII.GetBytes(formType));
        foreach (var (tag, content) in chunks)
        {
            var length = new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(length, content.Length);
            body.AddRange(Encoding.ASCII.GetBytes(tag));
            body.AddRange(length);
            body.AddRange(content);
            if ((content.Length & 1) != 0)
            {
                body.Add(0);
            }
        }

        var form = new byte[8 + body.Count];
        "FORM"u8.CopyTo(form);
        BinaryPrimitives.WriteInt32BigEndian(form.AsSpan(4), body.Count);
        body.CopyTo(form, 8);
        return form;
    }

    /// <summary>A COMM body: channels, frames, sample width, then the 80-bit extended rate bytes as given.</summary>
    public static byte[] Comm(short channels, uint frames, short bits, byte[] rate)
    {
        var body = new byte[18];
        BinaryPrimitives.WriteInt16BigEndian(body, channels);
        BinaryPrimitives.WriteUInt32BigEndian(body.AsSpan(2), frames);
        BinaryPrimitives.WriteInt16BigEndian(body.AsSpan(6), bits);
        rate.CopyTo(body, 8);
        return body;
    }

    /// <summary>An SSND body: the offset to the first sample, block size 0, the offset's filler, then the samples.</summary>
    public static byte[] Ssnd(byte[] samples, int offset = 0)
    {
        var body = new byte[8 + offset + samples.Length];
        BinaryPrimitives.WriteInt32BigEndian(body, offset);
        samples.CopyTo(body, 8 + offset);
        return body;
    }

    /// <summary>44,100 Hz as an 80-bit extended number: exponent 0x400E, mantissa AC44 then zeros.</summary>
    public static byte[] Rate44100() => [0x40, 0x0E, 0xAC, 0x44, 0, 0, 0, 0, 0, 0];

    /// <summary>
    ///     A mono 16-bit AIFF of four big-endian samples, 0x0102, -2, 32767 and -32768, at 44,100 Hz, its sound chunk
    ///     after an odd-length APPL chunk and its pad byte.
    /// </summary>
    public static byte[] MonoAiff() => Aiff("AIFF",
        ("COMM", Comm(1, 4, 16, Rate44100())),
        ("APPL", "abc"u8.ToArray()),
        ("SSND", Ssnd(MonoAiffSamples)));

    /// <summary>The ASF header object's GUID as stored (75B22630-668E-11CF-A6D9-00AA0062CE6C).</summary>
    public static byte[] AsfHeaderId() =>
        [0x30, 0x26, 0xB2, 0x75, 0x8E, 0x66, 0xCF, 0x11, 0xA6, 0xD9, 0x00, 0xAA, 0x00, 0x62, 0xCE, 0x6C];

    /// <summary>
    ///     A minimal ASF file Shared's AsfAudioContainerReader admits: a header object (reserved bytes 1 and 2) holding
    ///     the file properties (one packet, Morrowind Title.wma's play duration and preroll), optionally a stream
    ///     properties object of another stream type first, then an audio stream's properties with a WAVEFORMATEX of
    ///     <paramref name="formatTag" />, stereo, 44,100 Hz, 16,000 bytes a second, block align 5,945, 16 bits; then a
    ///     data object of one 64-byte packet.
    /// </summary>
    public static byte[] Asf(int formatTag = 0x0161, bool otherStreamFirst = false)
    {
        var fileId = Enumerable.Repeat((byte)0x11, 16).ToArray();
        var file = new byte[104];
        FilePropertiesId().CopyTo(file, 0);
        BinaryPrimitives.WriteUInt64LittleEndian(file.AsSpan(16), 104);
        fileId.CopyTo(file, 24);
        BinaryPrimitives.WriteUInt64LittleEndian(file.AsSpan(56), 1);
        BinaryPrimitives.WriteUInt64LittleEndian(file.AsSpan(64), PlayDuration);
        BinaryPrimitives.WriteUInt64LittleEndian(file.AsSpan(80), Preroll);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(88), 2);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(92), 64);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(96), 64);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(100), 128_000);

        var other = new byte[78];
        StreamPropertiesId().CopyTo(other, 0);
        BinaryPrimitives.WriteUInt64LittleEndian(other.AsSpan(16), 78);
        BinaryPrimitives.WriteUInt16LittleEndian(other.AsSpan(72), 2);

        var audio = new byte[96];
        StreamPropertiesId().CopyTo(audio, 0);
        BinaryPrimitives.WriteUInt64LittleEndian(audio.AsSpan(16), 96);
        AudioMediaId().CopyTo(audio, 24);
        BinaryPrimitives.WriteUInt32LittleEndian(audio.AsSpan(64), 18);
        BinaryPrimitives.WriteUInt16LittleEndian(audio.AsSpan(72), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(audio.AsSpan(78), (ushort)formatTag);
        BinaryPrimitives.WriteUInt16LittleEndian(audio.AsSpan(80), 2);
        BinaryPrimitives.WriteUInt32LittleEndian(audio.AsSpan(82), 44_100);
        BinaryPrimitives.WriteUInt32LittleEndian(audio.AsSpan(86), 16_000);
        BinaryPrimitives.WriteUInt16LittleEndian(audio.AsSpan(90), 5_945);
        BinaryPrimitives.WriteUInt16LittleEndian(audio.AsSpan(92), 16);

        byte[] objects = [.. file, .. audio];
        if (otherStreamFirst)
        {
            objects = [.. file, .. other, .. audio];
        }

        var header = new byte[30];
        AsfHeaderId().CopyTo(header, 0);
        BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(16), (ulong)(30 + objects.Length));
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(24), otherStreamFirst ? 3U : 2U);
        header[28] = 1;
        header[29] = 2;

        var data = new byte[50 + 64];
        DataObjectId().CopyTo(data, 0);
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(16), (ulong)data.Length);
        fileId.CopyTo(data, 24);
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(40), 1);
        data[48] = 1;
        data[49] = 1;
        return [.. header, .. objects, .. data];
    }

    /// <summary>The stream properties object's GUID as stored (B7DC0791-A9B7-11CF-8EE6-00C00C205365).</summary>
    private static byte[] StreamPropertiesId() =>
        [0x91, 0x07, 0xDC, 0xB7, 0xB7, 0xA9, 0xCF, 0x11, 0x8E, 0xE6, 0x00, 0xC0, 0x0C, 0x20, 0x53, 0x65];

    /// <summary>The file properties object's GUID as stored (8CABDCA1-A947-11CF-8EE4-00C00C205365).</summary>
    private static byte[] FilePropertiesId() =>
        [0xA1, 0xDC, 0xAB, 0x8C, 0x47, 0xA9, 0xCF, 0x11, 0x8E, 0xE4, 0x00, 0xC0, 0x0C, 0x20, 0x53, 0x65];

    /// <summary>The audio media stream type as stored (F8699E40-5B4D-11CF-A8FD-00805F5C442B).</summary>
    private static byte[] AudioMediaId() =>
        [0x40, 0x9E, 0x69, 0xF8, 0x4D, 0x5B, 0xCF, 0x11, 0xA8, 0xFD, 0x00, 0x80, 0x5F, 0x5C, 0x44, 0x2B];

    /// <summary>The data object's GUID as stored (75B22636-668E-11CF-A6D9-00AA0062CE6C).</summary>
    private static byte[] DataObjectId() =>
        [0x36, 0x26, 0xB2, 0x75, 0x8E, 0x66, 0xCF, 0x11, 0xA6, 0xD9, 0x00, 0xAA, 0x00, 0x62, 0xCE, 0x6C];
}
