using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>One MAGIC.DEF record: its name and the byte that sorts it into item group 4 or 5.</summary>
/// <param name="Index">The record's position in the file.</param>
/// <param name="Name">The 32-byte name to its first NUL ("Silent %it", "The Mehrunes Razor").</param>
/// <param name="Selector">The byte at +0x20: 0 for a record item group 4 counts, any other value for group 5's.</param>
internal sealed record DaggerfallMagicItem(int Index, string Name, byte Selector)
{
    /// <summary>Whether item group 5 (the artifacts) counts the record rather than group 4.</summary>
    public bool IsArtifact => Selector != 0;
}

/// <summary>
///     ARENA2's MAGIC.DEF as FALL.EXE loads it (0x60FD1): a u32 record count, then 62-byte records, each a 32-byte name
///     at +0, the byte at +0x20 that sorts it and the base item's group and subgroup at +0x21 and +0x22 (not read
///     here). A quest item of group 4 is the subgroup-th record whose +0x20 is 0 (<c>sub_60430</c>), one of group 5 the
///     subgroup-th whose +0x20 is not 0 (<c>sub_6077F</c>, 0x607F0..0x6082A); each copies the record's name over its
///     base item's. Retail, the same file on the 1.0 CD, the 1997 CD and Steam: 3,662 bytes, 59 records, 36 for group 4
///     and 23 artifacts.
/// </summary>
internal sealed class DaggerfallMagicDef
{
    /// <summary>The file's name in ARENA2.</summary>
    public const string FileName = "MAGIC.DEF";

    /// <summary>The bytes of one record.</summary>
    public const int RecordLength = 62;

    /// <summary>The bytes of a record's name field.</summary>
    public const int NameLength = 32;

    /// <summary>Where a record's sorting byte sits.</summary>
    public const int SelectorOffset = 0x20;

    private const int CountLength = 4;

    private DaggerfallMagicDef(IReadOnlyList<DaggerfallMagicItem> records)
    {
        Records = records;
        Regular = [.. records.Where(record => !record.IsArtifact)];
        Artifacts = [.. records.Where(record => record.IsArtifact)];
    }

    /// <summary>Every record, in file order.</summary>
    public IReadOnlyList<DaggerfallMagicItem> Records { get; }

    /// <summary>The records item group 4 counts (+0x20 is 0), in file order.</summary>
    public IReadOnlyList<DaggerfallMagicItem> Regular { get; }

    /// <summary>The records item group 5 counts (+0x20 is not 0), the artifacts, in file order.</summary>
    public IReadOnlyList<DaggerfallMagicItem> Artifacts { get; }

    /// <summary>Reads the file at <paramref name="path" />.</summary>
    /// <exception cref="InvalidDataException">The count does not fit the file.</exception>
    public static DaggerfallMagicDef Open(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return Parse(File.ReadAllBytes(path));
    }

    /// <summary>Reads the file's bytes: the count, then that many records.</summary>
    /// <exception cref="InvalidDataException">The count does not fit the file.</exception>
    public static DaggerfallMagicDef Parse(ReadOnlySpan<byte> bytes)
    {
        var culture = CultureInfo.InvariantCulture;
        if (bytes.Length < CountLength)
        {
            throw new InvalidDataException(string.Create(culture,
                $"it is {bytes.Length} byte(s), too short for its record count"));
        }

        var count = BinaryPrimitives.ReadUInt32LittleEndian(bytes);
        var room = (bytes.Length - CountLength) / RecordLength;
        if (count > (uint)room)
        {
            throw new InvalidDataException(string.Create(culture,
                $"it declares {count} records of {RecordLength} bytes, and the {bytes.Length - CountLength} bytes " +
                $"after the count hold {room}"));
        }

        var records = new DaggerfallMagicItem[(int)count];
        for (var i = 0; i < records.Length; i++)
        {
            var record = bytes.Slice(CountLength + i * RecordLength, RecordLength);
            var name = record[..NameLength];
            var end = name.IndexOf((byte)0);
            records[i] = new DaggerfallMagicItem(i, Encoding.Latin1.GetString(end >= 0 ? name[..end] : name),
                record[SelectorOffset]);
        }

        return new DaggerfallMagicDef(records);
    }
}
