using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Travels.Shadowkey;

internal sealed record ShadowkeySavePlayerHeader(string Name, string Level, IReadOnlyList<long> Stats);
internal sealed record ShadowkeySavePlayer(ShadowkeySavePlayerHeader Header, ShadowkeySavedBody Body,
    IReadOnlyList<short> QuickSlots, short EquippedFirst, short EquippedSecond, IReadOnlyList<int> Quests,
    IReadOnlyList<ushort> ReferencedTemplates);
internal sealed record ShadowkeySaveLevelHeader(int Width, int Height, IReadOnlyList<KeyValuePair<string, string>> Variables);
internal sealed record ShadowkeySaveLevel(ShadowkeySaveLevelHeader Header, IReadOnlyList<ShadowkeySavedObject> Objects);
internal sealed record ShadowkeySavedObject(int TemplateId, ShadowkeyEntityDef Template, ShadowkeySavedBody Body);

/// <summary>What the reader keeps of one saved object's records.</summary>
/// <param name="Script">
///     The Entity +0xE2 string: the script file the load reopens as the object's Simkin tree, under a directory from the
///     world (Read: the Entity reader 0x10066cc4 joins the two at 0x10066e54; Emulated: the reload opened those
///     files). It is not a model.
/// </param>
/// <param name="Contents">
///     The container entries in STORED order. The game spawns each and prepends it (Read: Container_read 0x10028be8),
///     so in play they come back reversed: the last stored entry is the first.
/// </param>
internal sealed record ShadowkeySavedBody(string Name, string Script, int X, int Y,
    IReadOnlyList<KeyValuePair<string, string>> Variables, IReadOnlyList<ShadowkeySavedObject> Inventory,
    IReadOnlyList<ShadowkeySavedContainerEntry> Contents);
internal sealed record ShadowkeySavedContainerEntry(short TemplateId, int StoredValue, ushort? ExtraValue);

/// <summary>Reads the player and zone StateFile members written by the retail Shadowkey save code.</summary>
internal static class ShadowkeySaveState
{
    private const int StatsBytes = 70;
    internal const int EquipmentSlotsPerBar = 5;
    private const int MaximumInventoryDepth = 32;

    internal static ShadowkeySavePlayerHeader ReadPlayerHeader(ReadOnlySpan<byte> data)
    {
        var reader = new StateReader(data, ShadowkeySaveArchive.CharacterMember);
        return ReadPlayerHeader(ref reader);
    }

    internal static ShadowkeySavePlayer ReadPlayer(ReadOnlySpan<byte> data, ShadowkeyEntityTable? templates)
    {
        var reader = new StateReader(data, ShadowkeySaveArchive.CharacterMember);
        var header = ReadPlayerHeader(ref reader);
        // The remainder of Camera precedes the inherited Actor body.
        reader.Skip(44);
        var body = ReadActor(ref reader, templates, 0);
        var quickSlots = new short[2 * EquipmentSlotsPerBar];
        for (var i = 0; i < quickSlots.Length; i++) quickSlots[i] = reader.ReadInt16();
        var equippedFirst = reader.ReadInt16();
        var equippedSecond = reader.ReadInt16();
        reader.Skip(20); // Other player state between equipment and the named quest bank.
        var quests = new int[18];
        for (var i = 0; i < quests.Length; i++) quests[i] = reader.ReadInt32();
        var referencedTemplates = new ushort[8];
        for (var i = 0; i < referencedTemplates.Length; i++) referencedTemplates[i] = reader.ReadUInt16();
        reader.ExpectEnd();
        return new(header, body, quickSlots, equippedFirst, equippedSecond, quests, referencedTemplates);
    }

    private static ShadowkeySavePlayerHeader ReadPlayerHeader(ref StateReader reader)
    {
        var name = reader.ReadWide();
        reader.Skip(256 * 4 + sizeof(int)); // Three interleaved byte banks, a fourth bank and one word.
        var stats = ReadStats(ref reader);
        return new(name, reader.ReadNarrow(), stats);
    }

    private static long[] ReadStats(ref StateReader reader)
    {
        var values = new long[32];
        for (var i = 0; i < 22; i++) values[i] = reader.ReadInt16();
        values[22] = reader.ReadInt32();
        values[23] = reader.ReadInt16();
        values[24] = reader.ReadInt32();
        values[25] = reader.ReadInt16();
        values[26] = reader.ReadInt16();
        values[27] = reader.ReadUInt32();
        for (var i = 28; i < values.Length; i++) values[i] = reader.ReadInt16();
        return values;
    }

    internal static ShadowkeySaveLevelHeader ReadLevelHeader(ReadOnlySpan<byte> data, string name)
    {
        var reader = new StateReader(data, name);
        return ReadLevelHeader(ref reader);
    }

    internal static ShadowkeySaveLevel ReadLevel(ReadOnlySpan<byte> data, string name, ShadowkeyEntityTable? templates)
    {
        var reader = new StateReader(data, name);
        var header = ReadLevelHeader(ref reader);
        var objects = new List<ShadowkeySavedObject>();
        while (reader.ReadMarker(0, "zone object"))
        {
            objects.Add(ReadObject(ref reader, reader.ReadInt16(), templates, 0));
        }

        reader.Skip(1); // The final world flag, after the end marker.
        reader.ExpectEnd();
        return new(header, objects);
    }

    private static ShadowkeySaveLevelHeader ReadLevelHeader(ref StateReader reader)
    {
        var width = reader.ReadInt32();
        var height = reader.ReadInt32();
        var mapBytes = (long)width * height >> 3;
        if (width <= 0 || height <= 0 || mapBytes > reader.Remaining)
        {
            throw reader.Invalid($"invalid level dimensions {width} × {height}");
        }

        reader.Skip((int)mapBytes); // DragonStarLevel's saved map bits.
        reader.Skip(10); // Three DragonStarLevel values, then the base Level's first word.
        var variables = ReadVariables(ref reader);
        reader.Skip(7 * sizeof(int));
        var triples = reader.ReadCount(reader.ReadInt16(), 3 * sizeof(short), "level triples");
        reader.Skip(triples * 3 * sizeof(short));
        return new(width, height, variables);
    }

    private static ShadowkeySavedObject ReadObject(ref StateReader reader, int id, ShadowkeyEntityTable? templates, int depth)
    {
        if (depth > MaximumInventoryDepth)
        {
            throw reader.Invalid("inventory nesting exceeds the reader's limit");
        }

        if (id < 0)
        {
            throw reader.Invalid($"negative entity template {id}");
        }

        // A class record has no length or kind tag. An unmatched template cannot be skipped safely.
        if (templates is null || templates.Find((uint)id) is not { } template)
        {
            throw new NotSupportedException($"Template {id} requires the matching Shadowkey entities.txt.");
        }
        var body = template.Kind switch
        {
            1 or 13 => throw reader.Invalid($"template {id} has a kind that the game does not serialize"),
            2 or 7 => ReadNpc(ref reader, templates, depth),
            3 or 6 or 9 or 15 => ReadItem(ref reader, 14),
            4 or 16 => ReadItem(ref reader, 22),
            5 or 14 => ReadItem(ref reader, 15),
            8 or 12 => ReadContainer(ref reader, []),
            10 => ReadActor(ref reader, templates, depth),
            11 => ReadModel(ref reader, [], []),
            _ => ReadEntity(ref reader, [], [])
        };
        return new(id, template, body);
    }

    private static ShadowkeySavedBody ReadNpc(ref StateReader reader, ShadowkeyEntityTable templates, int depth)
    {
        reader.Skip(4 + sizeof(short) + StatsBytes);
        return ReadActor(ref reader, templates, depth);
    }

    private static ShadowkeySavedBody ReadActor(ref StateReader reader, ShadowkeyEntityTable? templates, int depth)
    {
        reader.Skip(17); // Actor fields preceding its carried-object count.
        var count = reader.ReadCount(reader.ReadInt32(), sizeof(int), "inventory objects");
        var inventory = new List<ShadowkeySavedObject>(count);
        for (var i = 0; i < count; i++)
        {
            inventory.Add(ReadObject(ref reader, reader.ReadInt32(), templates, depth + 1));
        }

        return ReadContainer(ref reader, inventory);
    }

    private static ShadowkeySavedBody ReadContainer(ref StateReader reader, IReadOnlyList<ShadowkeySavedObject> inventory)
    {
        reader.Skip(3);
        var count = reader.ReadCount(reader.ReadInt32(), 7, "container entries");
        var contents = new List<ShadowkeySavedContainerEntry>(count);
        for (var i = 0; i < count; i++)
        {
            var id = reader.ReadInt16();
            var value = reader.ReadInt32();
            ushort? extra = reader.ReadMarker(0, "container entry") ? reader.ReadUInt16() : null;
            contents.Add(new(id, value, extra));
        }

        return ReadModel(ref reader, inventory, contents);
    }

    private static ShadowkeySavedBody ReadItem(ref StateReader reader, int prefixBytes)
    {
        reader.Skip(prefixBytes); // The item subclass and its CWeapon fields precede ModelEntity.
        return ReadModel(ref reader, [], []);
    }

    private static ShadowkeySavedBody ReadModel(ref StateReader reader, IReadOnlyList<ShadowkeySavedObject> inventory,
        IReadOnlyList<ShadowkeySavedContainerEntry> contents)
    {
        reader.Skip(30); // ModelEntity's fixed fields before the base Entity payload.
        return ReadEntity(ref reader, inventory, contents);
    }

    private static ShadowkeySavedBody ReadEntity(ref StateReader reader, IReadOnlyList<ShadowkeySavedObject> inventory,
        IReadOnlyList<ShadowkeySavedContainerEntry> contents)
    {
        // +0xC4 (not traced), +0x86 (flags), +0x8C (the solid flag), +0x8E and +0x90 (the footprint's half extents): the
        // last three are models.txt columns 2 to 4 (Read).
        reader.Skip(12);
        var script = reader.ReadNarrow();
        reader.Skip(3);
        var x = reader.ReadInt32();
        var y = reader.ReadInt32();
        reader.Skip(8);
        var name = reader.ReadNarrow();
        reader.Skip(47); // Flags, animation state and timers before the script variables.
        return new(name, script, x, y, ReadVariables(ref reader), inventory, contents);
    }

    private static List<KeyValuePair<string, string>> ReadVariables(ref StateReader reader)
    {
        var variables = new List<KeyValuePair<string, string>>();
        while (reader.ReadMarker(0xFF, "script variable"))
        {
            variables.Add(new(reader.ReadWide(), reader.ReadWide()));
        }

        return variables;
    }

    private ref struct StateReader(ReadOnlySpan<byte> data, string name)
    {
        private static readonly Encoding WideEncoding = new UnicodeEncoding(false, false, true);
        private readonly ReadOnlySpan<byte> _data = data;
        private int _position;

        internal readonly int Remaining => _data.Length - _position;
        internal void Skip(int bytes) => _ = Take(bytes);
        internal short ReadInt16() => BinaryPrimitives.ReadInt16LittleEndian(Take(sizeof(short)));
        internal ushort ReadUInt16() => BinaryPrimitives.ReadUInt16LittleEndian(Take(sizeof(ushort)));
        internal int ReadInt32() => BinaryPrimitives.ReadInt32LittleEndian(Take(sizeof(int)));
        internal uint ReadUInt32() => BinaryPrimitives.ReadUInt32LittleEndian(Take(sizeof(uint)));
        internal string ReadNarrow() => Encoding.Latin1.GetString(Take(ReadInt16()));

        internal string ReadWide()
        {
            var units = ReadInt16();
            try
            {
                return WideEncoding.GetString(Take(units * sizeof(char)));
            }
            catch (DecoderFallbackException error)
            {
                throw new InvalidDataException($"'{name}' has an invalid UTF-16 string ending at byte {_position}.", error);
            }
        }

        internal bool ReadMarker(byte end, string field)
        {
            var value = Take(1)[0];
            return value switch
            {
                1 => true,
                _ when value == end => false,
                _ => throw Invalid($"unexpected {field} marker {value}")
            };
        }

        internal readonly int ReadCount(int count, int minimumBytes, string field) =>
            count < 0 || count > Remaining / minimumBytes ? throw Invalid($"invalid count of {field}: {count}") : count;

        internal readonly void ExpectEnd()
        {
            if (Remaining != 0) throw Invalid($"{Remaining} bytes remain after the final field");
        }

        internal readonly InvalidDataException Invalid(string reason) => new($"'{name}' at byte {_position}: {reason}.");

        private ReadOnlySpan<byte> Take(int length)
        {
            if (length < 0 || length > Remaining) throw Invalid($"cannot read {length} bytes with {Remaining} remaining");
            var value = _data.Slice(_position, length);
            _position += length;
            return value;
        }
    }
}
