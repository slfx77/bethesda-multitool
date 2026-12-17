using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Xngine.Bsa;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     The place a Daggerfall save was made in, named from the install's <c>MAPS.BSA</c> as FALL.EXE 1.07 loads the
///     save.
/// </summary>
/// <remarks>
///     <para>
///         <see cref="DaggerfallSaveTreeHeader.PlaceIndex" /> is the current place record's own index. Every MAPPITEM
///         and MAPDITEM record's header holds its index in its table at +0x1B (19,483 of 19,483 in the retail MAPS.BSA,
///         all of both 1996 demos'), FALL.EXE copies the header's first 0x37 bytes into the save tree's location record
///         when it loads a place (0x86B0B), and the save writer (0x7A72E) writes that record's +0x1B word.
///     </para>
///     <para>
///         The save loader (0x7A983) reads SAVEVARS.DAT's region byte (0x173A,
///         <see cref="DaggerfallSaveVars.CurrentRegionIndex" />) and passes it, the word and the environment byte to
///         0x876AD. A dungeon (environment 3) loads MAPDITEM.nnn's entry at the index (0x86794, then 0x1E0C6: a u32
///         count, then eight bytes an entry, a u32 offset first). The outside and a building (1 and 2) take
///         MAPTABLE.nnn's entry, the index MAPNAMES.nnn and MAPPITEM.nnn share (0x1E3D3: as many u32 offsets as there
///         are names). 0xFFFF is no place: the wilderness.
///     </para>
///     <para>
///         A record is a u32 door count, six bytes a door, then the 0x77-byte header FALL.EXE reads (0x1DFCD); the
///         place's name is the header's 32 bytes at +0x47, where the game's current-location pointer (0x195BDC) points.
///     </para>
/// </remarks>
internal static class DaggerfallSavePlace
{
    /// <summary>The header word of a save made in no place.</summary>
    public const ushort NoPlace = 0xFFFF;

    private const int HeaderLength = 0x77;
    private const int NameOffset = 0x47;
    private const int NameLength = 32;
    private const int DoorLength = 6;
    private const int DungeonEntryLength = 8;
    private const int MaximumEntryBytes = 16 * 1024 * 1024;

    /// <summary>Names a save's place from an install's MAPS.BSA.</summary>
    /// <param name="mapsArchivePath">The install's MAPS.BSA.</param>
    /// <param name="region">The save's region (<see cref="DaggerfallSaveVars.CurrentRegionIndex" />).</param>
    /// <param name="index">The save tree header's <see cref="DaggerfallSaveTreeHeader.PlaceIndex" />.</param>
    /// <param name="environment">The save tree header's environment.</param>
    /// <returns>
    ///     The place's name; null for no place, an environment other than 1 to 3, or a region, index or record the
    ///     archive does not hold.
    /// </returns>
    /// <exception cref="InvalidDataException">
    ///     The archive is not a named XnGine BSA, or a region entry is compressed or too large.
    /// </exception>
    public static string? TryName(string mapsArchivePath, int region, int index,
        DaggerfallSaveEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(mapsArchivePath);
        var dungeon = environment == DaggerfallSaveEnvironment.Dungeon;
        if (index is < 0 or >= NoPlace || region is < 0 or >= DaggerfallMapsFile.RegionCount ||
            (!dungeon && environment is not (DaggerfallSaveEnvironment.Outside or DaggerfallSaveEnvironment.Building)))
        {
            return null;
        }

        var archive = XnGineBsaParser.Parse(mapsArchivePath);
        if (archive.IsNumbered)
        {
            throw new InvalidDataException($"'{mapsArchivePath}' is a numbered BSA; MAPS.BSA names its entries.");
        }

        var suffix = region.ToString("D3", CultureInfo.InvariantCulture);
        using var stream = File.OpenRead(mapsArchivePath);
        if (dungeon)
        {
            var dungeons = Read(stream, archive, "MAPDITEM." + suffix);
            if (dungeons is null || dungeons.Length < 4)
            {
                return null;
            }

            var count = BinaryPrimitives.ReadUInt32LittleEndian(dungeons);
            var table = 4 + (long)count * DungeonEntryLength;
            return index >= count || table > dungeons.Length
                ? null
                : NameAt(dungeons, table + BinaryPrimitives.ReadUInt32LittleEndian(
                    dungeons.AsSpan(4 + index * DungeonEntryLength)));
        }

        var names = Read(stream, archive, "MAPNAMES." + suffix);
        var places = Read(stream, archive, "MAPPITEM." + suffix);
        if (names is null || places is null || names.Length < 4)
        {
            return null;
        }

        var placeCount = BinaryPrimitives.ReadUInt32LittleEndian(names);
        var offsets = 4 * (long)placeCount;
        return index >= placeCount || offsets > places.Length
            ? null
            : NameAt(places, offsets + BinaryPrimitives.ReadUInt32LittleEndian(places.AsSpan(4 * index)));
    }

    private static byte[]? Read(FileStream stream, XnGineBsaArchive archive, string name)
    {
        var at = -1;
        for (var i = 0; i < archive.Entries.Count && at < 0; i++)
        {
            at = archive.Entries[i].Name.Equals(name, StringComparison.OrdinalIgnoreCase) ? i : -1;
        }

        if (at < 0)
        {
            return null;
        }

        var entry = archive.Entries[at];
        if (entry.Compressed || entry.Size > MaximumEntryBytes)
        {
            throw new InvalidDataException(
                $"MAPS.BSA's {name} is " +
                (entry.Compressed ? "compressed." : $"larger than {MaximumEntryBytes} bytes."));
        }

        var bytes = new byte[entry.Size];
        stream.Position = entry.Offset;
        stream.ReadExactly(bytes);
        return bytes;
    }

    private static string? NameAt(byte[] records, long start)
    {
        if (start > records.Length - 4)
        {
            return null;
        }

        var doors = BinaryPrimitives.ReadUInt32LittleEndian(records.AsSpan((int)start));
        var header = start + 4 + (long)doors * DoorLength;
        if (header > records.Length - HeaderLength)
        {
            return null;
        }

        var name = records.AsSpan((int)header + NameOffset, NameLength);
        var end = name.IndexOf((byte)0);
        return Encoding.Latin1.GetString(end < 0 ? name : name[..end]);
    }
}
