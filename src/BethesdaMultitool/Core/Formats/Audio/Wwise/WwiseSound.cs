using System.Buffers.Binary;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Audio.Wwise;

/// <summary>
///     One Wwise media file (<c>.wem</c>), which is how Starfield stores every sound and voice line: a RIFF WAVE whose
///     format tag is Wwise's own, Vorbis (0xFFFF) or 16-bit PCM (0xFFFE).
///     <para>
///         Measured December 15, 2026 over the 382,013 <c>.wem</c> files of Starfield's archives, without an exception:
///         362,085 are Vorbis (66-byte <c>fmt </c> chunk) and 19,928 PCM (24-byte), mono or stereo, at 11,025, 32,000,
///         44,100 or 48,000 Hz. The RIFF length is the file's, and the <c>data</c> chunk is the last. After a
///         <c>WAVEFORMATEX</c> the Vorbis format chunk holds, little-endian from byte 24: the frame count (u32), the
///         loop's two byte offsets in the data (u32 each) and the frames to drop at its two ends (u16 each), the seek
///         table's length (u32), the first audio packet's offset (u32), the largest packet's length (u16), the frames
///         to drop from the last packet (u16), two decoder memory sizes (u32 each), a number that stands for the setup
///         header (u32), and the two block sizes as powers of two (a byte each, 8 and 11).
///     </para>
///     <para>
///         The Vorbis data is a seek table, the setup packet, then the audio packets to the end, each packet after its
///         length (u16); every file's frame count is what its packets' block sizes add up to, less the frames to drop.
///         The table, the loop and the <c>smpl</c>, <c>cue </c>, <c>LIST</c>, <c>JUNK</c> and <c>akd </c> chunks some
///         files carry are not read: a sound plays once, from its start to its end.
///     </para>
/// </summary>
internal sealed class WwiseSound
{
    /// <summary>Wwise's format tag for Vorbis.</summary>
    public const int VorbisFormatTag = 0xFFFF;

    /// <summary>Wwise's format tag for PCM, which a standard file uses for an extensible format of 40 bytes.</summary>
    public const int PcmFormatTag = 0xFFFE;

    private const int RiffHeaderLength = 12;
    private const int ChunkHeaderLength = 8;
    private const int VorbisFormatLength = 66;
    private const int PcmFormatLength = 24;
    private const int PacketLengthLength = 2;

    private readonly byte[] _bytes;
    private readonly int _dataOffset;
    private readonly int _dataLength;

    private WwiseSound(byte[] bytes, string name, ReadOnlySpan<byte> format, int dataOffset, int dataLength)
    {
        _bytes = bytes;
        _dataOffset = dataOffset;
        _dataLength = dataLength;
        Name = name;
        IsVorbis = BinaryPrimitives.ReadUInt16LittleEndian(format) == VorbisFormatTag;
        Channels = BinaryPrimitives.ReadUInt16LittleEndian(format[2..]);
        SampleRate = BinaryPrimitives.ReadInt32LittleEndian(format[4..]);
        if (IsVorbis)
        {
            FrameCount = BinaryPrimitives.ReadUInt32LittleEndian(format[24..]);
            SetupOffset = BinaryPrimitives.ReadUInt32LittleEndian(format[40..]);
            FirstPacketOffset = BinaryPrimitives.ReadUInt32LittleEndian(format[44..]);
            FramesToDrop = BinaryPrimitives.ReadUInt16LittleEndian(format[50..]);
            ShortBlockPower = format[64];
            LongBlockPower = format[65];
        }
        else
        {
            FrameCount = dataLength / (2 * Math.Max(Channels, 1));
        }
    }

    /// <summary>The file's name, for messages.</summary>
    public string Name { get; }

    /// <summary>True for Vorbis, false for PCM.</summary>
    public bool IsVorbis { get; }

    /// <summary>Channels.</summary>
    public int Channels { get; }

    /// <summary>Frames per second.</summary>
    public int SampleRate { get; }

    /// <summary>Sample frames, as a Vorbis file states them and a PCM file's data holds them.</summary>
    public long FrameCount { get; }

    /// <summary>Seconds of sound.</summary>
    public double DurationSeconds => (double)FrameCount / SampleRate;

    /// <summary>Bytes of 16-bit PCM the sound decodes to.</summary>
    public long PcmLength => FrameCount * Channels * sizeof(short);

    /// <summary>The audio data: the samples of a PCM file, the packets of a Vorbis one.</summary>
    public ReadOnlySpan<byte> Data => _bytes.AsSpan(_dataOffset, _dataLength);

    /// <summary>Where the setup packet's length lies in <see cref="Data" />: after the seek table.</summary>
    public long SetupOffset { get; }

    /// <summary>Where the first audio packet's length lies in <see cref="Data" />.</summary>
    public long FirstPacketOffset { get; }

    /// <summary>Frames the last packet gives past the sound's end.</summary>
    public int FramesToDrop { get; }

    /// <summary>The short block's size as a power of two.</summary>
    public int ShortBlockPower { get; }

    /// <summary>The long block's size as a power of two.</summary>
    public int LongBlockPower { get; }

    /// <summary>
    ///     True when the bytes open as a Wwise file does: a RIFF WAVE whose <c>fmt </c> chunk comes first and has one
    ///     of Wwise's two tags at its length. A standard file with tag 0xFFFE has a 40-byte chunk and is not claimed.
    /// </summary>
    public static bool IsWwise(ReadOnlySpan<byte> bytes)
    {
        if (!RiffWaveFile.IsRiffWave(bytes) || bytes.Length < RiffHeaderLength + ChunkHeaderLength + sizeof(ushort) ||
            !bytes[RiffHeaderLength..].StartsWith("fmt "u8))
        {
            return false;
        }

        var length = BinaryPrimitives.ReadUInt32LittleEndian(bytes[(RiffHeaderLength + 4)..]);
        var tag = BinaryPrimitives.ReadUInt16LittleEndian(bytes[(RiffHeaderLength + ChunkHeaderLength)..]);
        return (tag, length) is (VorbisFormatTag, VorbisFormatLength) or (PcmFormatTag, PcmFormatLength);
    }

    /// <summary>Reads a file's chunks.</summary>
    /// <param name="bytes">The whole file; kept, not copied.</param>
    /// <param name="name">Its name, for messages.</param>
    /// <exception cref="InvalidDataException">The bytes are not a whole Wwise sound; the message says why.</exception>
    public static WwiseSound Read(byte[] bytes, string name)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(name);
        if (!IsWwise(bytes))
        {
            throw new InvalidDataException($"'{name}' is not a Wwise sound.");
        }

        long position = RiffHeaderLength;
        while (position + ChunkHeaderLength <= bytes.Length)
        {
            var chunk = bytes.AsSpan((int)position);
            var length = BinaryPrimitives.ReadUInt32LittleEndian(chunk[4..]);
            if (position + ChunkHeaderLength + length > bytes.Length)
            {
                break;
            }

            if (chunk.StartsWith("data"u8))
            {
                var format = bytes.AsSpan(RiffHeaderLength + ChunkHeaderLength);
                var sound = new WwiseSound(bytes, name, format, (int)position + ChunkHeaderLength, (int)length);
                sound.Check(BinaryPrimitives.ReadUInt16LittleEndian(format[14..]));
                return sound;
            }

            position += ChunkHeaderLength + length + (length & 1);
        }

        throw new InvalidDataException($"'{name}' has no whole data chunk.");
    }

    /// <summary>The setup packet of a Vorbis sound.</summary>
    public ReadOnlySpan<byte> SetupPacket()
    {
        var setup = PacketAt(SetupOffset, out var next);
        return next == FirstPacketOffset
            ? setup
            : throw new InvalidDataException(
                $"'{Name}' has a setup packet that does not end at the first audio packet.");
    }

    /// <summary>The packet whose length lies at <paramref name="offset" /> in <see cref="Data" />.</summary>
    /// <param name="offset">Where the packet's length is.</param>
    /// <param name="next">Where the next packet's is.</param>
    /// <exception cref="InvalidDataException">The packet is empty or runs past the data.</exception>
    public ReadOnlySpan<byte> PacketAt(long offset, out long next)
    {
        var data = Data;
        if (offset + PacketLengthLength <= data.Length)
        {
            var length = BinaryPrimitives.ReadUInt16LittleEndian(data[(int)offset..]);
            next = offset + PacketLengthLength + length;
            if (length > 0 && next <= data.Length)
            {
                return data.Slice((int)offset + PacketLengthLength, length);
            }
        }

        throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
            $"'{Name}' has no whole packet at byte {offset:N0} of its data."));
    }

    /// <summary>Refuses a header no sound can have.</summary>
    private void Check(int bitsPerSample)
    {
        if (Channels is < 1 or > 8 || SampleRate <= 0 || FrameCount == 0)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"'{Name}' states {Channels} channels, {SampleRate} Hz and {FrameCount} frames."));
        }

        if (IsVorbis)
        {
            if (ShortBlockPower < 6 || LongBlockPower < ShortBlockPower || LongBlockPower > 13)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"'{Name}' states Vorbis blocks of 2^{ShortBlockPower} and 2^{LongBlockPower} samples."));
            }
        }
        else if (bitsPerSample != 16 || _dataLength % (Channels * sizeof(short)) != 0)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"'{Name}' holds {_dataLength:N0} bytes of {bitsPerSample}-bit PCM for {Channels} channels, " +
                $"which are no whole 16-bit frames."));
        }
    }
}
