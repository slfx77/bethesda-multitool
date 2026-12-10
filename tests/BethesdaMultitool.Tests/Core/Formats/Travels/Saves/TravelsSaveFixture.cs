using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Saves;

/// <summary>
///     Writes synthetic Travels save stores from the written specification's widths (big-endian Java data
///     streams), with distinct values in every field so that a shifted read cannot land on the expected one.
/// </summary>
internal static class TravelsSaveFixture
{
    /// <summary>The character's name: two non-ASCII letters, so the UTF form's byte length differs from its length.</summary>
    public const string Name = "Åsa Nø";

    /// <summary>The store name the game would give the save.</summary>
    public const string StoreName = "es_gamestate4711";

    /// <summary>Record 1, Stormhold's layout: 340 + the name's UTF byte length.</summary>
    public static byte[] StormholdCharacter(string name = Name, int nameLengthAdjust = 0)
    {
        var bytes = new List<byte>();
        var utf = Encoding.UTF8.GetBytes(name);
        WriteInt16(bytes, utf.Length + nameLengthAdjust);
        bytes.AddRange(utf);
        WriteInt16(bytes, 3); // class
        WriteInt16(bytes, 2); // race
        short[] stats = [4, 120, 55, 60, 21, 30, 44, 50, 1, 7];
        foreach (var stat in stats)
        {
            WriteInt16(bytes, stat);
        }

        bytes.Add(0x11); // open byte (+24)
        WriteInt32(bytes, 0x01020304); // open int (+25)
        for (var attribute = 0; attribute < 8; attribute++)
        {
            WriteInt16(bytes, 30 + attribute);
            WriteInt16(bytes, attribute == 2 ? 2 : 0);
        }

        WriteInt16(bytes, 5); // magicka multiplier
        WriteInt16(bytes, 0x0B0B); // class column 11 (open)
        WriteInt16(bytes, 0x0C0C); // class column 12 (open)
        for (var skill = 0; skill < 14; skill++)
        {
            WriteInt16(bytes, skill + 1);
            WriteInt16(bytes, 40 + skill);
            WriteInt16(bytes, skill == 13 ? 9 : 0);
        }

        bytes.Add(2); // inventory count
        for (var slot = 0; slot < 24; slot++)
        {
            // Item 1 equipped (stored negative), item 2, and a stale item 9 past the count.
            bytes.Add(slot switch { 0 => 0xFF, 1 => 2, 2 => 9, _ => 0 });
        }

        for (var slot = 0; slot < 24; slot++)
        {
            // (serial << 16) | value: a +3 bonus, a scroll of spell 2, a stale value.
            WriteInt32(bytes, slot switch { 0 => (61 << 16) | 3, 1 => (62 << 16) | 2, 2 => 1, _ => 0 });
        }

        bytes.AddRange([1, 0, 2, 0, 0, 0, 0]); // equipment
        WriteInt32(bytes, 0b10); // spell mask: the second spell
        bytes.Add(2); // readied spell
        WriteInt16(bytes, 13); // gift points
        WriteInt16(bytes, 0x0303); // open (+286)
        WriteInt16(bytes, 1); // Warden visits announced
        bytes.Add(0x0C); // ailments 3 and 4
        WriteInt16(bytes, 0x0404); // ailment 4's time left (set)
        WriteInt16(bytes, 0x0505); // ailment 5's time left (not set)
        WriteInt16(bytes, 0x0606); // ailment 7's time left (not set)
        bytes.Add(1); // open boolean (+297)
        bytes.AddRange([3, 12, 7, 2]); // place: map 3, (12, 7), east
        bytes.AddRange([5, 4, 6, 4]); // remembered: map 5, (4, 6), west
        for (var spell = 0; spell < 25; spell++)
        {
            bytes.Add((byte)(spell == 1 ? 8 : 0));
        }

        WriteInt16(bytes, 77); // targeted monster serial
        WriteInt16(bytes, 0x0707); // open (+333)
        bytes.AddRange([1, 0, 1]); // two rating-bonus booleans and an open one
        return [.. bytes];
    }

    /// <summary>Record 111, Stormhold's layout (57 bytes).</summary>
    public static byte[] StormholdCamp()
    {
        var bytes = new List<byte>();
        WriteInt16(bytes, 90); // item serial counter
        WriteInt16(bytes, 80); // monster serial counter
        bytes.AddRange([1, 1, 0, 1, 1, 1, 0]); // present
        bytes.AddRange([1, 0, 0, 0, 0, 1, 0]); // per-person flags (open)
        for (var i = 0; i < 4; i++)
        {
            WriteInt16(bytes, 0x100 + i); // open
        }

        for (var i = 0; i < 4; i++)
        {
            WriteInt16(bytes, 10 * (i + 1)); // shown numbers
        }

        for (var i = 0; i < 4; i++)
        {
            WriteInt16(bytes, 0x200 + i); // open
        }

        bytes.AddRange([1, 2, 3, 4, 5, 6, 7, 8]); // open bytes
        bytes.Add(2); // Warden visits
        bytes.Add(1); // Warden in the camp
        WriteInt16(bytes, 250); // person 4's number (Beneca; people count from 0)
        WriteInt16(bytes, 75); // person 5's number (Helga)
        bytes.Add(1); // person 5's notice (Helga)
        return [.. bytes];
    }

    public static Dictionary<int, byte[]> DawnstarRecords(byte[]? last = null)
    {
        var endOfName = 2 + Encoding.UTF8.GetByteCount(Name);
        var shared = StormholdCharacter();
        var character = new List<byte>(shared[..(endOfName + 286)]);
        WriteInt16(character, 4); // Eustacia's rumor stage
        character.AddRange(shared[(endOfName + 290)..(endOfName + 333)]); // ailments through target
        WriteInt16(character, 123); // Sanctuary armor bonus
        character.AddRange([1, 0, 1, 0x38]); // runes, ward and packed traitor byte
        character.AddRange([0x80, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1]);
        return StormholdRecords([.. character], last ?? DawnstarTown());
    }

    public static byte[] DawnstarTown()
    {
        var bytes = new List<byte>();
        WriteInt16(bytes, 123);
        WriteInt16(bytes, 456);
        bytes.AddRange([1, 0, 1, 0, 1, 0, 1, 0, 1]); // greeting flags
        for (var index = 0; index < 4; index++)
        {
            WriteInt16(bytes, index + 1); // attempts
        }

        for (var index = 0; index < 4; index++)
        {
            WriteInt16(bytes, 7 + 2 * index); // points
        }

        bytes.AddRange([1, 0, 1, 0]); // Befriend used
        bytes.AddRange([0, 1, 2, 0]); // Threaten result
        bytes.Add(1); // death response pending
        return [.. bytes];
    }

    /// <summary>All 111 records: one monster on map 3, one chest on map 5, one bag in the camp, the rest empty.</summary>
    public static Dictionary<int, byte[]> StormholdRecords(byte[]? character = null, byte[]? last = null)
    {
        var records = new Dictionary<int, byte[]> { [1] = character ?? StormholdCharacter() };
        for (var record = 2; record <= 37; record++)
        {
            records[record] = record == 3 ? Table(Monster()) : Table();
        }

        for (var record = 38; record <= 73; record++)
        {
            records[record] = record == 38 + 3 ? Table(Chest()) : Table();
        }

        for (var record = 74; record <= 110; record++)
        {
            records[record] = record == 74 ? Table(Bag()) : Table();
        }

        records[111] = last ?? StormholdCamp();
        return records;
    }

    /// <summary>One 28-byte monster: serial 77, type 2, 18 hit points, cell (20, 21), map 3.</summary>
    public static byte[] Monster()
    {
        var bytes = new List<byte>();
        WriteInt16(bytes, 77);
        bytes.AddRange([2, 18, 20, 21, 0, 3, 0, 0]);
        bytes.AddRange(new byte[8]); // time
        bytes.AddRange(new byte[10]);
        return [.. bytes];
    }

    /// <summary>One opened 8-byte chest at (6, 9): lock tier 2, level 5, item 2, serial 300, value 3.</summary>
    public static byte[] Chest() => [6, 9, 2, 2 * 64 + 5, 2, 0x01, 0x2C, 3];

    /// <summary>One 7-byte bag at (11, 4) the player dropped: item 1, serial 301, value 2.</summary>
    public static byte[] Bag() => [11, 4, 1, 0x01, 0x2D, 2, 3];

    /// <summary>A counted table of entries.</summary>
    public static byte[] Table(params byte[][] entries)
    {
        var bytes = new List<byte>();
        WriteInt32(bytes, entries.Length);
        foreach (var entry in entries)
        {
            bytes.AddRange(entry);
        }

        return [.. bytes];
    }

    /// <summary>Writes a FreeJ2ME-Plus store: <c>&lt;base&gt;.rms</c> and one <c>&lt;base&gt;.&lt;id&gt;</c> per record.</summary>
    public static string WriteFreeJ2me(string folder, string baseName, string storeName, long lastModified,
        IReadOnlyDictionary<int, byte[]> records, string owner = "The Elder Scrolls")
    {
        Directory.CreateDirectory(folder);
        var ids = string.Join(", ", records.Keys.Order().Select(id => id.ToString(CultureInfo.InvariantCulture)));
        var json = $$"""
            {
              "rmsVersion": "1.0.0",
              "lastModified": {{lastModified.ToString(CultureInfo.InvariantCulture)}},
              "recordName": "{{storeName}}",
              "baseName": "{{baseName}}",
              "ownerName": "{{owner}}",
              "ids": [{{ids}}]
            }
            """;
        var metadata = Path.Combine(folder, baseName + ".rms");
        File.WriteAllText(metadata, json);
        foreach (var (id, bytes) in records)
        {
            File.WriteAllBytes(Path.Combine(folder, baseName + "." + id.ToString(CultureInfo.InvariantCulture)), bytes);
        }

        return metadata;
    }

    private static void WriteInt16(List<byte> bytes, int value)
    {
        Span<byte> buffer = stackalloc byte[2];
        BinaryPrimitives.WriteInt16BigEndian(buffer, checked((short)value));
        bytes.AddRange(buffer.ToArray());
    }

    private static void WriteInt32(List<byte> bytes, int value)
    {
        Span<byte> buffer = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(buffer, value);
        bytes.AddRange(buffer.ToArray());
    }
}
