using System.Globalization;
using System.IO.MemoryMappedFiles;
using BethesdaMultitool.Core.Compression;
using BethesdaMultitool.Core.Formats.Xngine.Bsa;

namespace BethesdaMultitool.Core.Formats.Archives;

/// <summary>
///     The Daggerfall / Battlespire / Redguard BSA behind the backend seam. Immutable after open
///     (the <see cref="IArchiveBackend.MarkShared" /> default no-op is honest); reads go through
///     one long-lived memory-mapped accessor whose positioned reads are safe for unsynchronised
///     concurrent use, per the <c>Core/Vfs</c> contract.
///     <para>
///         Repeated record ids (cut-1c plan decision D6, slice 8): a numbered archive lists the
///         k-th LATER record of an id (k counted from 1 in directory order) as
///         <c>&lt;id&gt;~&lt;k&gt;</c>, and the first record keeps the bare id. Retail
///         ARCH3D.BSA repeats 10 object ids over 24 records (id 5090 six times, at indices 5007,
///         8903, 9787, 9824, 9826 and 10238, so those list as 5090, 5090~1 ... 5090~5), and
///         DAGGER.SND repeats sound id 220 once (indices 300 and 376). Every record therefore has
///         its own path: <c>mesh convert ARCH3D.BSA --all</c> plans without an output collision,
///         the 14 later records that last-wins path lookup used to shadow can be addressed, and
///         the bare id names the FIRST record, the one <c>DaggerfallArch3DFile.IndexOf</c> and the
///         game's own lookup take. The names are stable (a pure function of the directory order,
///         computed once at open) and reversible (<see cref="TryParseNumberedName" />). A numbered
///         directory's names are canonical decimal ids, which never contain <c>~</c>, so a
///         suffixed name can never equal a real one.
///     </para>
///     <para>
///         A named archive keeps its directory names unchanged: none of the 11 distinct retail
///         named XnGine archives (39 copies across the Steam installs and the staged builds)
///         repeats a name, and a real named entry may itself contain <c>~</c> (3D.BSA's
///         <c>CYLIND~1.3D</c>, a DOS short name), so a suffix there could collide with a real
///         entry (receipt <c>TestOutput/cut1c-slice8-20261003/receipts/measure_slice8_archives.json</c>,
///         2026-10-03).
///     </para>
/// </summary>
internal sealed class XnGineBsaBackend : IBoundedArchiveBackend
{
    /// <summary>The separator between a repeated record id and its occurrence ordinal (D6): <c>5090~1</c>.</summary>
    public const char DuplicateSeparator = '~';

    /// <summary>The <see cref="FormatName" /> of a numbered archive (Daggerfall's DAGGER.SND and ARCH3D.BSA).</summary>
    public const string NumberedFormatName = "BSA (XnGine, numbered)";

    private readonly MemoryMappedViewAccessor? _accessor;
    private readonly XnGineBsaArchive _archive;
    private readonly byte[]? _bytes;
    private readonly MemoryMappedFile? _mmf;
    private readonly string[] _names;

    public XnGineBsaBackend(XnGineBsaArchive archive)
    {
        _archive = archive;
        _names = ListedNames(archive);
        _mmf = MemoryMappedFile.CreateFromFile(
            archive.FilePath, FileMode.Open, null, 0, MemoryMappedFileAccess.Read);
        _accessor = _mmf.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
    }

    /// <summary>
    ///     An archive held in memory (<see cref="XnGineBsaParser.TryParse" />): reads copy from the array.
    /// </summary>
    /// <param name="archive">The directory parsed from <paramref name="bytes" />.</param>
    /// <param name="bytes">The whole archive, which the backend keeps and never changes.</param>
    public XnGineBsaBackend(XnGineBsaArchive archive, byte[] bytes)
    {
        _archive = archive;
        _names = ListedNames(archive);
        _bytes = bytes;
    }

    public string FormatName => _archive.IsNumbered ? NumberedFormatName : "BSA (XnGine)";

    public string PlatformLabel => "DOS";

    public int TotalFiles => _archive.Entries.Count;

    /// <summary>
    ///     Every entry in directory order under its listed name: the directory name, or for a later
    ///     record of a repeated id in a numbered archive its D6 name (see the type remarks). The
    ///     format record is the directory entry itself, so extraction and the container facts are
    ///     unaffected by the listed name.
    /// </summary>
    public IReadOnlyList<ArchiveEntry> ListFiles()
    {
        var list = new List<ArchiveEntry>(_archive.Entries.Count);
        for (var index = 0; index < _archive.Entries.Count; index++)
        {
            var entry = _archive.Entries[index];
            var name = _names[index];
            var ext = Path.GetExtension(name);
            list.Add(new ArchiveEntry(
                name,
                string.Empty,
                name,
                string.IsNullOrEmpty(ext) ? string.Empty : ext.ToLowerInvariant(),
                entry.Size,
                entry.Offset,
                entry.Compressed,
                entry));
        }

        return list;
    }

    public byte[] Extract(ArchiveEntry entry)
    {
        return ExtractBounded(entry, int.MaxValue);
    }

    /// <inheritdoc />
    byte[] IBoundedArchiveBackend.ExtractBounded(ArchiveEntry entry, int maximumBytes)
    {
        return ExtractBounded(entry, maximumBytes);
    }

    /// <summary>Bounds stored and decoded allocation before reading or expanding a record.</summary>
    /// <param name="entry">The indexed record.</param>
    /// <param name="maximumBytes">The limit for each stored or decoded form.</param>
    /// <returns>The bounded decoded payload.</returns>
    internal byte[] ExtractBounded(ArchiveEntry entry, int maximumBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumBytes);
        if (entry.Record is not XnGineBsaEntry record)
        {
            throw new InvalidOperationException("ArchiveReader entry has an unrecognized record type.");
        }

        if (record.Size > maximumBytes)
        {
            throw new InvalidDataException("XnGine BSA stored record exceeds the allocation bound.");
        }

        var bytes = new byte[record.Size];
        if (record.Size == 0)
        {
            return bytes;
        }

        if (_bytes is not null)
        {
            if (record.Offset < 0 || record.Offset + record.Size > _bytes.Length)
            {
                throw new InvalidDataException(
                    $"XnGine BSA entry '{record.Name}' lies outside the {_bytes.Length}-byte archive.");
            }

            _bytes.AsSpan((int)record.Offset, record.Size).CopyTo(bytes);
        }
        else
        {
            var read = _accessor!.ReadArray(record.Offset, bytes, 0, record.Size);
            if (read != record.Size)
            {
                throw new InvalidDataException(
                    $"XnGine BSA entry '{record.Name}' is truncated: read {read} of {record.Size} bytes.");
            }
        }

        // Battlespire's per-entry compression. The archive stores no decompressed size, so the
        // codec is input-driven and returns whatever the stream yields.
        return record.Compressed ? LzssCodec.DecompressBattlespire(bytes, maximumBytes) : bytes;
    }

    public void Dispose()
    {
        _accessor?.Dispose();
        _mmf?.Dispose();
    }

    /// <summary>
    ///     The listed name of the k-th later record of a numbered id (D6): the id itself for the
    ///     first record (<paramref name="occurrence" /> 0), else <c>&lt;id&gt;~&lt;k&gt;</c>.
    /// </summary>
    /// <param name="recordName">The directory's name for the record (a numbered archive's decimal id).</param>
    /// <param name="occurrence">How many earlier records of the directory carry the same id.</param>
    /// <exception cref="ArgumentOutOfRangeException">The occurrence is negative.</exception>
    internal static string DuplicateName(string recordName, int occurrence)
    {
        ArgumentNullException.ThrowIfNull(recordName);
        ArgumentOutOfRangeException.ThrowIfNegative(occurrence);
        return occurrence == 0
            ? recordName
            : string.Create(CultureInfo.InvariantCulture, $"{recordName}{DuplicateSeparator}{occurrence}");
    }

    /// <summary>
    ///     Reverses <see cref="DuplicateName" /> for a numbered archive's listed name: a canonical decimal
    ///     u32 id is occurrence 0, and <c>&lt;id&gt;~&lt;k&gt;</c> with a canonical decimal k of at
    ///     least 1 is the k-th later record of that id. Anything else (a named entry such as
    ///     <c>CYLIND~1.3D</c>, a leading zero, <c>~0</c>, an empty part) is not a numbered name.
    /// </summary>
    /// <param name="listedName">The name an entry is listed under.</param>
    /// <param name="recordName">The directory's id text, or empty when the name is not numbered.</param>
    /// <param name="occurrence">The occurrence ordinal, or 0 when the name is not numbered.</param>
    /// <returns>True for a numbered archive's listed name.</returns>
    internal static bool TryParseNumberedName(string listedName, out string recordName, out int occurrence)
    {
        ArgumentNullException.ThrowIfNull(listedName);
        recordName = string.Empty;
        occurrence = 0;
        var separator = listedName.IndexOf(DuplicateSeparator, StringComparison.Ordinal);
        var id = separator < 0 ? listedName : listedName[..separator];
        if (!IsCanonical(id, out var idValue) || idValue > uint.MaxValue)
        {
            return false;
        }

        var ordinal = 0L;
        if (separator >= 0 && (!IsCanonical(listedName[(separator + 1)..], out ordinal) || ordinal is < 1 or > int.MaxValue))
        {
            return false;
        }

        recordName = id;
        occurrence = (int)ordinal;
        return true;
    }

    /// <summary>
    ///     The listed name of every directory entry: unchanged for a named archive; for a numbered one
    ///     each record's id with the D6 suffix of its occurrence (see the type remarks).
    /// </summary>
    private static string[] ListedNames(XnGineBsaArchive archive)
    {
        var names = new string[archive.Entries.Count];
        if (!archive.IsNumbered)
        {
            for (var index = 0; index < names.Length; index++)
            {
                names[index] = archive.Entries[index].Name;
            }

            return names;
        }

        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var index = 0; index < names.Length; index++)
        {
            var name = archive.Entries[index].Name;
            var occurrence = seen.TryGetValue(name, out var earlier) ? earlier + 1 : 0;
            seen[name] = occurrence;
            names[index] = DuplicateName(name, occurrence);
        }

        return names;
    }

    /// <summary>
    ///     True when the text is a canonical decimal number of at most ten digits: ASCII digits only and
    ///     no leading zero (except "0" itself), the form <see cref="uint.ToString()" /> writes.
    /// </summary>
    private static bool IsCanonical(string text, out long value)
    {
        value = 0;
        if (text.Length is 0 or > 10 || (text.Length > 1 && text[0] == '0'))
        {
            return false;
        }

        foreach (var character in text)
        {
            if (!char.IsAsciiDigit(character))
            {
                return false;
            }

            value = (value * 10) + (character - '0');
        }

        return true;
    }
}
