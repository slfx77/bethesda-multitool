using System.Buffers.Binary;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     Daggerfall's <c>REGFLAT.BIN</c>: one 131-byte record per climate index (FALL.EXE loads it with sub_1FE74), each an
///     i16 nature TEXTURE archive at +0 and the 129-byte nature table at +2 that the wilderness scenery pass reads, byte +2
///     the density (claims surface-11 and surface-12, read and emulated, verified 2026-10-27). Retail: 10 records, 1,310
///     bytes, SHA-256 181706bd...4addaa; archives 503, 503, 510, 500, 502, 501, 504, 504, 508 for the climate indices 0 to 8,
///     stored densities 5, 5, 99, 70, 70, 40, 50, 50, 40.
/// </summary>
/// <remarks>
///     sub_88A68 clamps the record's density byte to 50 in the record itself (0x88A76..0x88A9A) and then copies record
///     bytes +2 to +130 to the table at 0xC2BB8 (0x88AA1..0x88ACB); <see cref="NatureTable" /> returns that copy. The table:
///     byte 0 the density, then four rows of 32 bytes for the height bands (height &amp; 0xE0), entry k of a row the bound
///     below which a draw places nature record k - 1 (0xFF: none).
/// </remarks>
internal sealed class DaggerfallRegFlatFile
{
    /// <summary>The file name.</summary>
    public const string FileName = "REGFLAT.BIN";

    /// <summary>Bytes in one record.</summary>
    public const int RecordLength = 131;

    /// <summary>The density sub_88A68 clamps a record to.</summary>
    public const int DensityLimit = 50;

    /// <summary>The records FALL.EXE indexes: the climate indices 0 to 8.</summary>
    public const int MinimumRecords = 9;

    /// <summary>The evidence of the file's use.</summary>
    public const string Evidence =
        "read and emulated from FALL.EXE 1.07 and the 1.0 CD (claims surface-11, surface-12, verified 2026-10-27; 720 of " +
        "720 emulated states): sub_88A68 clamps record c's byte +2 to 50, copies bytes +2..+130 to 0xC2BB8 and takes the " +
        "nature archive from the record's i16 at +0 (+1 in winter); near miss: the density unclamped agrees on 432 of 720";

    private readonly byte[] _bytes;

    private DaggerfallRegFlatFile(string name, byte[] bytes)
    {
        Name = name;
        _bytes = bytes;
    }

    /// <summary>Logical file name.</summary>
    public string Name { get; }

    /// <summary>The records in the file.</summary>
    public int RecordCount => _bytes.Length / RecordLength;

    /// <summary>Whether a name is the nature table file.</summary>
    /// <param name="fileName">A file name.</param>
    /// <returns>True for REGFLAT.BIN, ignoring case.</returns>
    public static bool IsRegFlatFileName(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        return fileName.Equals(FileName, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Parses the file: a whole number of 131-byte records, at least nine.</summary>
    /// <param name="bytes">The file's bytes (copied).</param>
    /// <param name="name">The file name, for messages.</param>
    /// <returns>The file.</returns>
    /// <exception cref="InvalidDataException">The length is not a whole number of at least nine records.</exception>
    public static DaggerfallRegFlatFile Parse(ReadOnlySpan<byte> bytes, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (bytes.Length % RecordLength != 0 || bytes.Length / RecordLength < MinimumRecords)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"'{name}' is {bytes.Length} bytes; REGFLAT.BIN holds a whole number of at least {MinimumRecords} records of {RecordLength} bytes."));
        }

        return new DaggerfallRegFlatFile(name, bytes.ToArray());
    }

    /// <summary>A record's nature TEXTURE archive, its i16 at +0 (sub_88A68 adds 1 in winter).</summary>
    /// <param name="index">The record, a climate index.</param>
    /// <returns>The archive.</returns>
    public short NatureArchive(int index)
    {
        return BinaryPrimitives.ReadInt16LittleEndian(Record(index));
    }

    /// <summary>A record's density byte as stored, before sub_88A68's clamp.</summary>
    /// <param name="index">The record.</param>
    /// <returns>The byte.</returns>
    public byte StoredDensity(int index)
    {
        return Record(index)[2];
    }

    /// <summary>
    ///     The 129-byte nature table sub_88A68 copies for a record: bytes +2 to +130 with byte 0 (the density) clamped to 50.
    /// </summary>
    /// <param name="index">The record, a climate index.</param>
    /// <returns>A new copy of the table.</returns>
    public byte[] NatureTable(int index)
    {
        var table = Record(index)[2..].ToArray();
        if (table[0] > DensityLimit)
        {
            table[0] = DensityLimit;
        }

        return table;
    }

    private ReadOnlySpan<byte> Record(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, RecordCount);
        return _bytes.AsSpan(index * RecordLength, RecordLength);
    }
}
