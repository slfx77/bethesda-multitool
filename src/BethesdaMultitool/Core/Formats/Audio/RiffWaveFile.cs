using System.Buffers.Binary;
using System.Text;
using Slfx77.Multitool.Media.Audio;

namespace BethesdaMultitool.Core.Formats.Audio;

/// <summary>
///     A RIFF/WAVE file that some classic archives store verbatim, so it needs surfacing rather
///     than decoding.
///     <para>
///         Battlespire's <c>SPIRE.SND</c> is the first user: measured 2026-09-06, all 370 entries
///         are RIFF/WAVE with format tag 1 (PCM), 8-bit mono, at 11,025 Hz (280), 32,000 Hz (89)
///         and one at 8,114 Hz.
///     </para>
///     <para>
///         ⚠ <b>Nine of the 370 declare a RIFF length one byte LARGER than the data present.</b>
///         RIFF pads odd-sized chunks to even length, and the archive stores the unpadded bytes, so
///         the declared size counts a pad byte that was never written. A strict reader rejects
///         exactly those nine. They are accepted here and the declared length is corrected on
///         output — the audio itself is complete, and refusing a file over a trailing pad would
///         lose real content for a bookkeeping mismatch.
///     </para>
///     <para>
///         The audio is the <c>data</c> chunk, wherever it sits and whatever follows it. Measured 2026-10-14 over the
///         same 370: the samples start at byte 44 on 256 and at byte 46 on 114 (an 18-byte <c>fmt </c>), and 345 carry a
///         <c>LIST</c> chunk after it (68 a <c>fact</c> chunk too). Until 2026-10-14 the duration was read as the file
///         less a 44-byte header, which counts those chunks as audio: 519.408 s in all where the data chunks hold
///         517.510 s, the figure the Battlespire board records.
///     </para>
///     <para>
///         Xbox IMA ADPCM (format 0x0069, the Morrowind Xbox discs' effects and voices) is decoded, never passed through:
///         <see cref="IsXboxAdpcm" /> sends it to <see cref="XboxAdpcmWave" />, Shared's decoder, before this reader is
///         asked, and <see cref="Parse" /> refuses it like any other compressed format. So is Microsoft IMA ADPCM
///         (format 0x0011, every sound of the New Vegas PlayStation 3 disc): <see cref="IsImaAdpcm" /> sends it to
///         <see cref="ImaAdpcmWave" />, which FFmpeg decodes.
///     </para>
/// </summary>
internal sealed class RiffWaveFile
{
    /// <summary>Bytes of RIFF header before the declared payload begins.</summary>
    public const int HeaderLength = 8;

    /// <summary>The PCM format tag; anything else here is compressed and not passthrough-able.</summary>
    public const int PcmFormatTag = 1;

    /// <summary>The Xbox IMA ADPCM format tag, Shared's <see cref="XboxImaAdpcm.FormatTag" />: decoded, not passed through.</summary>
    public const int XboxAdpcmFormatTag = XboxImaAdpcm.FormatTag;

    /// <summary>The Microsoft IMA ADPCM format tag: decoded through FFmpeg (<see cref="ImaAdpcmWave" />), not passed through.</summary>
    public const int ImaAdpcmFormatTag = 0x0011;

    private RiffWaveFile(string name, Layout layout, uint declaredLength, byte[] riff)
    {
        Name = name;
        SampleRate = layout.SampleRate;
        BitsPerSample = layout.BitsPerSample;
        Channels = layout.Channels;
        BlockAlign = layout.BlockAlign;
        DataOffset = layout.DataOffset;
        DataLength = layout.DataLength;
        ChunkTags = layout.ChunkTags;
        DeclaredLength = declaredLength;
        Riff = riff;
    }

    /// <summary>Source name, for messages.</summary>
    public string Name { get; }

    public int SampleRate { get; }

    public int BitsPerSample { get; }

    public int Channels { get; }

    /// <summary>Bytes per sample frame, as the <c>fmt </c> chunk states it.</summary>
    public int BlockAlign { get; }

    /// <summary>
    ///     Where the audio of the first <c>data</c> chunk begins in <see cref="Riff" />: byte 44 after a 16-byte
    ///     <c>fmt </c> chunk, 46 after an 18-byte one, later when other chunks come first; 0 without a data chunk.
    /// </summary>
    public int DataOffset { get; }

    /// <summary>
    ///     Bytes of audio: the <c>data</c> chunk's declared length, or what the file holds of it when that is less; 0
    ///     without a data chunk.
    /// </summary>
    public int DataLength { get; }

    /// <summary>The chunk tags after <c>WAVE</c>, in file order, as four characters each (<c>fmt </c>, <c>data</c>, ...).</summary>
    public IReadOnlyList<string> ChunkTags { get; }

    /// <summary>The RIFF length as the file declares it, before <see cref="Riff" /> corrects it.</summary>
    public uint DeclaredLength { get; }

    /// <summary>The file's bytes with the RIFF length corrected if it over-declared.</summary>
    public byte[] Riff { get; }

    /// <summary>Whole sample frames in the data chunk.</summary>
    public int FrameCount => BlockAlign == 0 ? 0 : DataLength / BlockAlign;

    /// <summary>Seconds of audio, from the data chunk and the format.</summary>
    public double DurationSeconds => SampleRate == 0 ? 0 : (double)FrameCount / SampleRate;

    /// <summary>True when the bytes open with a RIFF/WAVE signature.</summary>
    public static bool IsRiffWave(ReadOnlySpan<byte> bytes)
    {
        return bytes.Length >= 12
               && bytes[..4].SequenceEqual("RIFF"u8)
               && bytes.Slice(8, 4).SequenceEqual("WAVE"u8);
    }

    /// <summary>
    ///     True when the bytes are RIFF/WAVE and their first <c>fmt </c> chunk declares Xbox IMA ADPCM: the route
    ///     <c>audio decode</c>, <c>audio info</c> and the Assets pane take to <see cref="XboxAdpcmWave" /> before they ask
    ///     <see cref="Parse" />. Bytes whose first fmt chunk cannot be reached are not claimed.
    /// </summary>
    public static bool IsXboxAdpcm(ReadOnlySpan<byte> bytes)
    {
        return IsRiffWave(bytes) && FirstFormatTag(bytes) == XboxAdpcmFormatTag;
    }

    /// <summary>
    ///     True when the bytes are RIFF/WAVE and their first <c>fmt </c> chunk declares Microsoft IMA ADPCM: the route
    ///     <c>audio decode</c>, <c>audio info</c> and the Assets pane take to <see cref="ImaAdpcmWave" />. Bytes whose
    ///     first fmt chunk cannot be reached are not claimed.
    /// </summary>
    public static bool IsImaAdpcm(ReadOnlySpan<byte> bytes)
    {
        return IsRiffWave(bytes) && FirstFormatTag(bytes) == ImaAdpcmFormatTag;
    }

    /// <summary>
    ///     True when the bytes are RIFF/WAVE and their first <c>fmt </c> chunk, reached within them, declares PCM: the
    ///     format <see cref="Parse" /> accepts, judged from a head as short as the asset tree's 80-byte sniff. Bytes whose
    ///     first fmt chunk cannot be reached are not claimed.
    /// </summary>
    public static bool IsPcm(ReadOnlySpan<byte> bytes)
    {
        return IsRiffWave(bytes) && FirstFormatTag(bytes) == PcmFormatTag;
    }

    /// <summary>Reads the format and data chunks and normalises the declared length.</summary>
    public static RiffWaveFile Parse(ReadOnlySpan<byte> bytes, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!IsRiffWave(bytes))
        {
            throw new InvalidDataException($"'{name}' is not a RIFF/WAVE file.");
        }

        var layout = ReadLayout(bytes, name);
        if (layout.FormatTag != PcmFormatTag)
        {
            throw new NotSupportedException(
                $"'{name}' declares WAVE format {layout.FormatTag}; only PCM ({PcmFormatTag}) passes through.");
        }

        var riff = bytes.ToArray();
        var declared = BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..]);
        var actual = (uint)(riff.Length - HeaderLength);
        if (declared != actual)
        {
            // Over-declaring by the odd-length pad is the measured case; under-declaring would mean
            // trailing data this does not understand, so both are corrected to what is present.
            BinaryPrimitives.WriteUInt32LittleEndian(riff.AsSpan(4), actual);
        }

        return new RiffWaveFile(name, layout, declared, riff);
    }

    /// <summary>
    ///     Walks the chunks after <c>WAVE</c>: the first <c>fmt </c> chunk gives the format, the first <c>data</c> chunk
    ///     the audio's length. A chunk whose declared length runs past the file ends the walk; a data chunk's length is
    ///     what the file holds of it.
    /// </summary>
    private static Layout ReadLayout(ReadOnlySpan<byte> bytes, string name)
    {
        var format = default((int FormatTag, int Channels, int SampleRate, int BlockAlign, int BitsPerSample));
        var hasFormat = false;
        var dataOffset = 0;
        int? dataLength = null;
        var tags = new List<string>();
        long position = 12;
        while (position + 8 <= bytes.Length)
        {
            var at = (int)position;
            var tag = bytes.Slice(at, 4);
            var length = BinaryPrimitives.ReadUInt32LittleEndian(bytes[(at + 4)..]);
            var body = at + 8;
            tags.Add(Encoding.Latin1.GetString(tag));
            if (!hasFormat && tag.SequenceEqual("fmt "u8))
            {
                if (body + 16 > bytes.Length)
                {
                    throw new InvalidDataException($"'{name}' has a truncated fmt chunk.");
                }

                var chunk = bytes.Slice(body, 16);
                format = (
                    BinaryPrimitives.ReadUInt16LittleEndian(chunk),
                    BinaryPrimitives.ReadUInt16LittleEndian(chunk[2..]),
                    (int)BinaryPrimitives.ReadUInt32LittleEndian(chunk[4..]),
                    BinaryPrimitives.ReadUInt16LittleEndian(chunk[12..]),
                    BinaryPrimitives.ReadUInt16LittleEndian(chunk[14..]));
                hasFormat = true;
            }
            else if (dataLength is null && tag.SequenceEqual("data"u8))
            {
                dataOffset = body;
                dataLength = (int)Math.Min(length, (uint)(bytes.Length - body));
            }

            // The length is unsigned: read as an int, a huge one would step back and the walk would never end.
            position = body + (long)length + (length & 1);
        }

        if (!hasFormat)
        {
            throw new InvalidDataException($"'{name}' has no fmt chunk.");
        }

        return new Layout(format.FormatTag, format.Channels, format.SampleRate, format.BlockAlign, format.BitsPerSample,
            dataOffset, dataLength ?? 0, tags);
    }

    /// <summary>The format tag of the first <c>fmt </c> chunk, walking as <see cref="ReadLayout" /> does; null without one.</summary>
    private static int? FirstFormatTag(ReadOnlySpan<byte> bytes)
    {
        long position = 12;
        while (position + 8 <= bytes.Length)
        {
            var at = (int)position;
            var length = BinaryPrimitives.ReadUInt32LittleEndian(bytes[(at + 4)..]);
            if (bytes.Slice(at, 4).SequenceEqual("fmt "u8))
            {
                return at + 10 <= bytes.Length ? BinaryPrimitives.ReadUInt16LittleEndian(bytes[(at + 8)..]) : null;
            }

            position = at + 8 + length + (length & 1);
        }

        return null;
    }

    /// <summary>
    ///     What the chunk walk read: the <c>fmt </c> fields, where the data chunk's audio begins and its length, and every
    ///     chunk's tag.
    /// </summary>
    private readonly record struct Layout(
        int FormatTag,
        int Channels,
        int SampleRate,
        int BlockAlign,
        int BitsPerSample,
        int DataOffset,
        int DataLength,
        IReadOnlyList<string> ChunkTags);
}
