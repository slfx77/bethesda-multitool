using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Xngine.Bsa;

/// <summary>
///     TES Arena's GLOBAL.BSA container — the oldest "BSA" and nothing like the Gamebryo one:
///     a u16 LE entry count at offset 0, all file payloads concatenated immediately after, and the
///     directory at END of file as count × 18-byte entries (12-byte NUL-padded 8.3 DOS name,
///     u16 compression flag — 0 in every retail entry — u32 LE size). Entry offsets are implicit:
///     a running sum from offset 2 in directory order. Layout ported from OpenTESArena
///     <c>components/archives/bsaarchive.cpp</c> (MIT) and verified against the retail file
///     (2,441 entries).
/// </summary>
internal static class ArenaBsaParser
{
    private const int EntrySize = 18;
    private const int NameBytes = 12;

    /// <summary>
    ///     Exact-arithmetic content probe: the trailing directory's sizes must sum, together with
    ///     the 2-byte header and the directory itself, to EXACTLY the physical file length, and
    ///     every directory name must be a plausible NUL-padded DOS name. Weak-magic discipline —
    ///     Arena BSA has no magic at all, so nothing less than exact tiling may claim a file.
    /// </summary>
    public static bool TryProbe(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            return TryReadEntries(stream) is not null;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Parses the container, throwing <see cref="InvalidDataException" /> when it does not tile.</summary>
    public static ArenaBsaArchive Parse(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return TryReadEntries(stream) is { } entries
            ? new ArenaBsaArchive(stream.Name, entries)
            : throw new InvalidDataException(
                $"'{Path.GetFileName(path)}' is not an Arena BSA: the trailing directory does not tile the file.");
    }

    /// <summary>
    ///     Parses a container held in memory, by the same exact-tiling gate as <see cref="TryProbe" />: an archive read
    ///     out of another container, such as the GLOBAL.BSA at the root of the Arena CD's image, which no path names. The
    ///     archive keeps <paramref name="bytes" /> (<see cref="ArenaBsaArchive.Data" />) and its entries' offsets index
    ///     them.
    /// </summary>
    /// <param name="bytes">The whole container.</param>
    /// <param name="name">What the archive is called in messages (<see cref="ArenaBsaArchive.FilePath" />).</param>
    /// <returns>The archive, or null when the trailing directory does not tile the bytes.</returns>
    public static ArenaBsaArchive? TryParse(byte[] bytes, string name)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(name);
        using var stream = new MemoryStream(bytes, false);
        return TryReadEntries(stream) is { } entries ? new ArenaBsaArchive(name, entries, bytes) : null;
    }

    /// <summary>The directory in on-disk order, or null when it does not tile the stream (see <see cref="TryProbe" />).</summary>
    private static List<ArenaBsaEntry>? TryReadEntries(Stream stream)
    {
        var fileLength = stream.Length;
        if (fileLength < 2 + EntrySize)
        {
            return null;
        }

        Span<byte> countBytes = stackalloc byte[2];
        stream.Position = 0;
        stream.ReadExactly(countBytes);
        int count = BinaryPrimitives.ReadUInt16LittleEndian(countBytes);
        if (count == 0)
        {
            return null;
        }

        var directoryLength = (long)count * EntrySize;
        var directoryOffset = fileLength - directoryLength;
        if (directoryOffset < 2)
        {
            return null;
        }

        var directory = new byte[directoryLength];
        stream.Position = directoryOffset;
        stream.ReadExactly(directory);

        var entries = new List<ArenaBsaEntry>(count);
        long runningOffset = 2;
        for (var i = 0; i < count; i++)
        {
            var entry = directory.AsSpan(i * EntrySize, EntrySize);
            var name = ReadDosName(entry[..NameBytes]);
            if (name is null)
            {
                return null;
            }

            var flag = BinaryPrimitives.ReadUInt16LittleEndian(entry.Slice(NameBytes, 2));
            var size = BinaryPrimitives.ReadUInt32LittleEndian(entry.Slice(NameBytes + 2, 4));
            if (size > int.MaxValue)
            {
                // An entry's size is an int, so a directory naming a larger one describes no Arena BSA: it tiles
                // nothing rather than overflowing (arbitrary bytes reach this gate when an archive is probed in memory).
                return null;
            }

            entries.Add(new ArenaBsaEntry(name, runningOffset, (int)size, flag));
            runningOffset += size;
        }

        // The exact-tiling gate: payloads (running sum) must end precisely where the directory starts.
        return runningOffset == directoryOffset ? entries : null;
    }

    /// <summary>
    ///     A directory name must be 1..12 printable-ASCII bytes followed only by NUL padding —
    ///     anything else disqualifies the whole probe (this is half the weak-magic defense).
    /// </summary>
    private static string? ReadDosName(ReadOnlySpan<byte> raw)
    {
        var length = raw.IndexOf((byte)0);
        if (length < 0)
        {
            length = raw.Length;
        }

        if (length == 0)
        {
            return null;
        }

        for (var i = 0; i < length; i++)
        {
            if (raw[i] < 0x20 || raw[i] > 0x7E)
            {
                return null;
            }
        }

        for (var i = length; i < raw.Length; i++)
        {
            if (raw[i] != 0)
            {
                return null;
            }
        }

        return Encoding.ASCII.GetString(raw[..length]);
    }
}

/// <summary>
///     A parsed Arena BSA: the source path plus its directory in on-disk order, and the container's bytes when it was
///     parsed from memory (<see cref="ArenaBsaParser.TryParse" />).
/// </summary>
internal sealed class ArenaBsaArchive
{
    public ArenaBsaArchive(string filePath, IReadOnlyList<ArenaBsaEntry> entries, byte[]? data = null)
    {
        FilePath = filePath;
        Entries = entries;
        Data = data;
    }

    /// <summary>The file the archive was parsed from, or the name an in-memory container is reported under.</summary>
    public string FilePath { get; }

    public IReadOnlyList<ArenaBsaEntry> Entries { get; }

    /// <summary>
    ///     The whole container when it was parsed from memory, which its entries' offsets index; null when it was parsed from
    ///     <see cref="FilePath" />, which is then where its entries are read.
    /// </summary>
    public byte[]? Data { get; }
}

/// <summary>
///     One Arena BSA directory entry. <paramref name="Flag" /> is the u16 compression field — 0 in
///     every retail entry; extraction rejects non-zero rather than guessing at a codec no shipped
///     file uses.
/// </summary>
internal readonly record struct ArenaBsaEntry(string Name, long Offset, int Size, ushort Flag);
