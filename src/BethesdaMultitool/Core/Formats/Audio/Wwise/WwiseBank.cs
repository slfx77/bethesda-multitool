using System.Buffers.Binary;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Audio.Wwise;

/// <summary>
///     A Wwise sound bank (<c>.bnk</c>): a run of chunks, each a four-byte tag, a little-endian u32 length and that
///     many bytes, which fill the file exactly. <c>BKHD</c> comes first; its first u32 is the bank's version. A bank
///     that embeds media lists them in <c>DIDX</c>, 12 bytes each (the medium's id, its offset into the payload of the
///     <c>DATA</c> chunk and its length, u32 each), and holds them in <c>DATA</c>. The other chunks (the sound objects
///     and events of <c>HIRC</c>; <c>INIT</c>, <c>STMG</c>, <c>ENVS</c>, <c>PLAT</c>) are not read.
///     <para>
///         Measured December 17, 2026 over the 38 banks of Starfield's archives (SF-BANKS oracle/banks.py), every one
///         of version 140: 5 embed 372 media, no id twice in a bank. The 194 in the two copies of bank 2858723854 are
///         Wwise Vorbis sounds (<see cref="WwiseSound" />); the 178 in the other three are reverb plugin data, which is
///         no RIFF file and no sound.
///     </para>
/// </summary>
internal sealed class WwiseBank
{
    /// <summary>A chunk's tag and length.</summary>
    public const int ChunkHeaderLength = 8;

    /// <summary>One medium's entry in <c>DIDX</c>.</summary>
    public const int MediaEntryLength = 12;

    private WwiseBank(uint version, IReadOnlyList<WwiseBankMedium> media)
    {
        Version = version;
        Media = media;
    }

    /// <summary>The first u32 of <c>BKHD</c>.</summary>
    public uint Version { get; }

    /// <summary>The embedded media in the order <c>DIDX</c> lists them; empty for a bank that embeds none.</summary>
    public IReadOnlyList<WwiseBankMedium> Media { get; }

    /// <summary>Whether bytes open with a bank's <c>BKHD</c> chunk.</summary>
    /// <param name="head">The file's first bytes.</param>
    /// <returns>True when the first chunk is <c>BKHD</c>.</returns>
    public static bool IsBank(ReadOnlySpan<byte> head)
    {
        return head.Length >= ChunkHeaderLength && head.StartsWith("BKHD"u8);
    }

    /// <summary>
    ///     Whether a bank's first bytes show embedded media: the chunk after <c>BKHD</c> is <c>DIDX</c>, as in every
    ///     Starfield bank that embeds any (<c>BKHD</c> is 24 or 28 bytes long there, so the tag sits at 32 or 36).
    /// </summary>
    /// <param name="head">The file's first bytes, at least to the second chunk's tag.</param>
    /// <returns>True for a bank whose second chunk is the media index.</returns>
    public static bool HasMedia(ReadOnlySpan<byte> head)
    {
        if (!IsBank(head))
        {
            return false;
        }

        var next = ChunkHeaderLength + (long)BinaryPrimitives.ReadUInt32LittleEndian(head[4..]);
        return next + 4 <= head.Length && head.Slice((int)next, 4).SequenceEqual("DIDX"u8);
    }

    /// <summary>Reads a bank.</summary>
    /// <param name="bytes">The whole file.</param>
    /// <param name="name">Its name, for messages.</param>
    /// <returns>The bank.</returns>
    /// <exception cref="InvalidDataException">
    ///     The chunks do not fill the file, or a medium lies outside <c>DATA</c>.
    /// </exception>
    public static WwiseBank Parse(ReadOnlyMemory<byte> bytes, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var span = bytes.Span;
        if (!IsBank(span))
        {
            throw new InvalidDataException($"'{name}' is not a Wwise sound bank.");
        }

        if (span.Length < ChunkHeaderLength + 4 || BinaryPrimitives.ReadUInt32LittleEndian(span[4..]) < 4)
        {
            throw new InvalidDataException($"'{name}' has a bank header too short for its version.");
        }

        var version = BinaryPrimitives.ReadUInt32LittleEndian(span[ChunkHeaderLength..]);
        ReadOnlyMemory<byte>? index = null;
        ReadOnlyMemory<byte>? data = null;
        long dataStart = 0;
        long offset = 0;
        while (offset < span.Length)
        {
            if (offset + ChunkHeaderLength > span.Length)
            {
                throw new InvalidDataException(Text($"'{name}' ends inside a chunk header at byte {offset}."));
            }

            var tag = span.Slice((int)offset, 4);
            var length = BinaryPrimitives.ReadUInt32LittleEndian(span[((int)offset + 4)..]);
            var start = offset + ChunkHeaderLength;
            if (start + length > span.Length)
            {
                throw new InvalidDataException(Text(
                    $"'{name}': the chunk at byte {offset} runs past the end of the file."));
            }

            var payload = bytes.Slice((int)start, (int)length);
            if (tag.SequenceEqual("DIDX"u8))
            {
                index = index is null
                    ? payload
                    : throw new InvalidDataException($"'{name}' has two media indexes.");
            }
            else if (tag.SequenceEqual("DATA"u8))
            {
                data = data is null ? payload : throw new InvalidDataException($"'{name}' has two media chunks.");
                dataStart = start;
            }

            offset = start + length;
        }

        return new WwiseBank(version, ReadMedia(name, index, data, dataStart));
    }

    private static List<WwiseBankMedium> ReadMedia(string name, ReadOnlyMemory<byte>? index,
        ReadOnlyMemory<byte>? data, long dataStart)
    {
        var media = new List<WwiseBankMedium>();
        if (index is not { } entries)
        {
            return media;
        }

        if (entries.Length % MediaEntryLength != 0)
        {
            throw new InvalidDataException(Text(
                $"'{name}': its media index of {entries.Length} bytes is not a whole number of entries."));
        }

        if (data is not { } payload)
        {
            throw new InvalidDataException($"'{name}' lists media but holds no media chunk.");
        }

        for (var i = 0; i < entries.Length / MediaEntryLength; i++)
        {
            var entry = entries.Span[(i * MediaEntryLength)..];
            var id = BinaryPrimitives.ReadUInt32LittleEndian(entry);
            var at = BinaryPrimitives.ReadUInt32LittleEndian(entry[4..]);
            var length = BinaryPrimitives.ReadUInt32LittleEndian(entry[8..]);
            if ((long)at + length > payload.Length)
            {
                throw new InvalidDataException(Text(
                    $"'{name}': medium {id} runs past the end of the media chunk."));
            }

            media.Add(new WwiseBankMedium(i, id, dataStart + at, payload.Slice((int)at, (int)length)));
        }

        return media;
    }

    private static string Text(FormattableString text)
    {
        return text.ToString(CultureInfo.InvariantCulture);
    }
}

/// <summary>One medium a bank embeds.</summary>
/// <param name="Index">Its position in the bank's media index.</param>
/// <param name="Id">The id Wwise gives it, also the stem of a loose <c>.wem</c>.</param>
/// <param name="FileOffset">Where its bytes start in the bank file.</param>
/// <param name="Bytes">Its bytes: a Wwise sound (<see cref="WwiseSound" />) or a plugin's data.</param>
internal sealed record WwiseBankMedium(int Index, uint Id, long FileOffset, ReadOnlyMemory<byte> Bytes)
{
    /// <summary>The name it is listed and written under, <c>&lt;id&gt;.wem</c> as Wwise names its media.</summary>
    public string FileName => Id.ToString(CultureInfo.InvariantCulture) + ".wem";
}
