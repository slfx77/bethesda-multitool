using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>One section of a Redguard save: its tag, where its payload starts and its stored length.</summary>
/// <param name="Tag">The four-character tag.</param>
/// <param name="Offset">The payload's offset in the file.</param>
/// <param name="Length">The payload's length.</param>
internal sealed record RedguardSaveSection(string Tag, int Offset, int Length);

/// <summary>
///     One item record of the save's <c>SVIT</c> section: the fields RG.EXE's item writer stores, record k being
///     <c>ITEM.INI</c> item k.
/// </summary>
/// <param name="Index">The item's index, its <c>ITEM.INI</c> <c>[x]</c>.</param>
/// <param name="Hidden">The <c>hide[x]</c> byte, as play left it.</param>
/// <param name="Total">The <c>total[x]</c> count, as play left it.</param>
/// <param name="PlayerMaximum">The <c>player_max[x]</c> count, as play left it.</param>
/// <param name="PlayerTotal">How many the player holds (<c>player_total[x]</c>, as play left it).</param>
internal sealed record RedguardSaveItem(int Index, byte Hidden, int Total, int PlayerMaximum, int PlayerTotal);

/// <summary>
///     One object of the save's <c>SMOB</c> section, read from the object itself as RG.EXE's object writer (0x9D101)
///     copies it (0x9D1CF). Positions are in world units x 256: OpenPlayer (0x877A8) shifts the start position left 8
///     into <c>+0x9A</c>, <c>+0x9E</c> and <c>+0xA2</c> and copies it to <c>+0xBE</c>. Angles are 2,048 a turn: 0x82FC2
///     masks each to 0x7FF into <c>+0xEF</c>, <c>+0xF3</c> and <c>+0xF7</c>, the second the heading, and copies them to
///     <c>+0x113</c>.
/// </summary>
/// <param name="Id">
///     The object's id: <see cref="PlayerId" /> the player, <see cref="SecondPlayerId" /> the second object OpenPlayer
///     opens, 0 one the loader makes anew, otherwise the map object's slot + 3 (0x82E53), by which the loader finds it
///     (0x9E145).
/// </param>
/// <param name="Position">Where the object is (<c>+0x9A</c>).</param>
/// <param name="Start">Where it started (<c>+0xBE</c>).</param>
/// <param name="Angles">Its three angles (<c>+0xEF</c>).</param>
/// <param name="StartAngles">Its angles when it started (<c>+0x113</c>).</param>
internal sealed record RedguardSaveObject(
    int Id,
    RedguardRgmVector Position,
    RedguardRgmVector Start,
    RedguardRgmVector Angles,
    RedguardRgmVector StartAngles)
{
    /// <summary>The player's id: OpenPlayer (0x87713) opens the player as CYRUS, then a second object.</summary>
    public const int PlayerId = -2;

    /// <summary>The name OpenPlayer opens the player with.</summary>
    public const string PlayerName = "CYRUS";

    /// <summary>The id of the second object OpenPlayer opens, hidden (its byte <c>+0x207</c> set).</summary>
    public const int SecondPlayerId = -3;

    /// <summary>The name OpenPlayer opens the second object with.</summary>
    public const string SecondPlayerName = "GREMLIN";

    /// <summary>Angle units in a whole turn.</summary>
    public const int AnglesPerTurn = 2048;
}

/// <summary>
///     A Redguard save game, <c>SAVEGAME\SAVEGAME.nnn\SAVEGAME.SAV</c>, read as RG.EXE writes it (SaveGameINT at
///     0x992A0 in the 2026-8-31 Steam RG.EXE; read with our own LE loader, which applies its 51,570 fixups, and
///     capstone, on December 14, 2026).
///     <para>
///         The file is a run of sections, each a four-character tag and a BIG-endian u32 payload length (0xB2B74
///         writes it over a placeholder once the payload is out), closed by the bare tag <c>END </c> with no length.
///         The values inside are LITTLE-endian (0xB2EC4). The writer's order: <c>SVGM</c> header, <c>THMB</c>
///         thumbnail (0xC000 bytes), <c>SCRN</c> "voodoo screen data" (0x4B000 bytes), <c>SVGF</c> global flags,
///         the objects and map (<c>SMGR</c>, <c>SMOB</c>, <c>SMRP</c>, <c>SMCO</c>, <c>SMSH</c>, <c>SVCM</c>,
///         <c>SMFM</c>, 0x9C566), <c>SVRG</c> the map's RGM locals, <c>SVGV</c> game variables, <c>SVG2</c> real
///         variables, <c>SVIT</c> items (0x9ACAF), <c>SVCB</c> combat, <c>SVMV</c> movie and <c>SVMD</c> menu data.
///     </para>
///     <para>
///         Read here: the header (0x993C2..0x99496: the EXE's four-byte version, the map version major and minor,
///         the 128-byte save name, the world number, then 128 more bytes); the global flags (0x995D8..0x9962E: a
///         count n, n values, n type bytes; the loader 0x48B30 makes flag i the i-th line of <c>SOUP386.DEF</c>'s
///         <c>[flags]</c> section, type 0 bool, 1 flipflop, 2 counter, 3 number); the items (0x9ACAF: 22 bytes a
///         record, then the selected item's index or -1); the number of the map's RGM locals (four bytes each);
///         and the objects (<c>SMOB</c>, 0x9D101: per object a little-endian length of what follows, the id, a word,
///         a byte, then the <see cref="ObjectLength" />-byte object and the parts it owns; see
///         <see cref="RedguardSaveObject" />).
///         The loader (0x99AB7..0x99C25) checks the version, compares the map version ("Map V%d.%d") and logs the
///         world number "from savegame". The map state beside the objects (<c>SMGR</c>, <c>SMRP</c>, <c>SMCO</c>,
///         <c>SMSH</c>, <c>SVCM</c>, <c>SMFM</c>) is <see cref="Map" />; the other sections are listed by tag and
///         length only.
///     </para>
///     <para>
///         The two pictures (read December 17, 2026) are palette indices, row by row from the top: <c>THMB</c> is the
///         256 x 192 thumbnail the save and load menus show beside the slot (0x9B3A4 reads it with the save's name),
///         <c>SCRN</c> the 640 x 480 screen as it was, which the loader draws back (0x99BAB). The game takes both from
///         the frame on screen (0x9BDF2 scales it to 640 x 480 from another size, 0x9F0B8 to 256 x 192), then 0x9BF41
///         replaces every index 0 to 15 by the nearest entry outside 0 to 15 in the live palette (weights 3, 4 and 2
///         on the squared red, green and blue differences), so they are drawn in the palette of the save's world.
///     </para>
/// </summary>
internal sealed class RedguardSaveGame
{
    /// <summary>The save's file name inside its slot folder.</summary>
    public const string FileName = "SAVEGAME.SAV";

    /// <summary>The header's length as RG.EXE writes it: 4 + 4 + 4 + 128 + 4 + 128.</summary>
    public const int HeaderLength = 272;

    /// <summary>The bytes of one item record: two bytes and five little-endian words.</summary>
    public const int ItemRecordLength = 22;

    /// <summary>The bytes of one object as the object writer copies it (0x9D1CF).</summary>
    public const int ObjectLength = 0x2DE;

    /// <summary>The <c>THMB</c> thumbnail's width in pixels (256 x 192 = 0xC000 bytes).</summary>
    public const int ThumbnailWidth = 256;

    /// <summary>The <c>THMB</c> thumbnail's height in pixels.</summary>
    public const int ThumbnailHeight = 192;

    /// <summary>The <c>SCRN</c> screen's width in pixels (640 x 480 = 0x4B000 bytes).</summary>
    public const int ScreenWidth = 640;

    /// <summary>The <c>SCRN</c> screen's height in pixels.</summary>
    public const int ScreenHeight = 480;

    private const int NameOffset = 12;
    private const int NameLength = 128;
    private const int WorldOffset = 140;

    // An SMOB record's id, word and byte before the object (0x9D121..0x9D1BD), and the object's fields read.
    private const int ObjectPrefixLength = 9;
    private const int PositionOffset = 0x9A;
    private const int StartOffset = 0xBE;
    private const int AnglesOffset = 0xEF;
    private const int StartAnglesOffset = 0x113;

    private RedguardSaveGame(
        IReadOnlyList<RedguardSaveSection> sections, string version, int mapVersionMajor, int mapVersionMinor,
        string name, int world, IReadOnlyList<int> flagValues, IReadOnlyList<byte> flagTypes,
        IReadOnlyList<RedguardSaveItem>? items, int? selectedItem, int? mapLocals)
    {
        Sections = sections;
        Version = version;
        MapVersionMajor = mapVersionMajor;
        MapVersionMinor = mapVersionMinor;
        Name = name;
        World = world;
        FlagValues = flagValues;
        FlagTypes = flagTypes;
        Items = items;
        SelectedItem = selectedItem;
        MapLocals = mapLocals;
    }

    /// <summary>Every section in file order, <c>END </c> excluded.</summary>
    public IReadOnlyList<RedguardSaveSection> Sections { get; }

    /// <summary>The version of the RG.EXE that wrote the save ("1.31"), compared on load.</summary>
    public string Version { get; }

    /// <summary>The map version's major number, compared on load.</summary>
    public int MapVersionMajor { get; }

    /// <summary>The map version's minor number, compared on load.</summary>
    public int MapVersionMinor { get; }

    /// <summary>The save's name, as the save menu shows it.</summary>
    public string Name { get; }

    /// <summary>The world the save was made in: its <c>WORLD.INI</c> <c>[n]</c>.</summary>
    public int World { get; }

    /// <summary>The global flags' values, flag i being the i-th <c>[flags]</c> line of <c>SOUP386.DEF</c>.</summary>
    public IReadOnlyList<int> FlagValues { get; }

    /// <summary>The global flags' type bytes: 0 bool, 1 flipflop, 2 counter, 3 number.</summary>
    public IReadOnlyList<byte> FlagTypes { get; }

    /// <summary>The item records, record k being item k; null when the save has no <c>SVIT</c> section.</summary>
    public IReadOnlyList<RedguardSaveItem>? Items { get; }

    /// <summary>The selected item's index, -1 for none; null when the save has no <c>SVIT</c> section.</summary>
    public int? SelectedItem { get; }

    /// <summary>How many RGM locals the map stored; null when the save has no <c>SVRG</c> section.</summary>
    public int? MapLocals { get; }

    /// <summary>The objects in the order the save holds them; null when the save has no <c>SMOB</c> section.</summary>
    public IReadOnlyList<RedguardSaveObject>? Objects { get; private init; }

    /// <summary>
    ///     The <c>THMB</c> thumbnail, <see cref="ThumbnailWidth" /> x <see cref="ThumbnailHeight" /> palette indices;
    ///     null when the save holds none of that size.
    /// </summary>
    public byte[]? Thumbnail { get; private init; }

    /// <summary>
    ///     The <c>SCRN</c> screen, <see cref="ScreenWidth" /> x <see cref="ScreenHeight" /> palette indices; null
    ///     when the save holds none of that size.
    /// </summary>
    public byte[]? Screen { get; private init; }

    /// <summary>
    ///     The map state PutSaveMap writes beside the objects (<see cref="RedguardSaveMap" />); each part is null when
    ///     the save holds no section for it.
    /// </summary>
    public RedguardSaveMap Map { get; private init; } = new(null, null, null, null, null, null, null, null);

    /// <summary>True when the bytes begin as a Redguard save does, with the <c>SVGM</c> header tag.</summary>
    /// <param name="prefix">The file's first bytes.</param>
    /// <returns>Whether the header tag is there.</returns>
    public static bool HasSignature(ReadOnlySpan<byte> prefix) => prefix.StartsWith("SVGM"u8);

    /// <summary>Reads a save.</summary>
    /// <param name="data">The whole file.</param>
    /// <param name="name">The file's name, for messages.</param>
    /// <returns>The save.</returns>
    /// <exception cref="InvalidDataException">
    ///     The sections do not tile the file, or a read section breaks its shape.
    /// </exception>
    public static RedguardSaveGame Parse(ReadOnlySpan<byte> data, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var sections = new List<RedguardSaveSection>();
        var offset = 0;
        while (true)
        {
            if (data.Length - offset < 4)
            {
                throw new InvalidDataException($"Redguard save '{name}' ends at {offset} without its END tag.");
            }

            var tag = data.Slice(offset, 4);
            if (tag.SequenceEqual("END "u8))
            {
                if (offset + 4 != data.Length)
                {
                    throw new InvalidDataException(
                        $"Redguard save '{name}' has {data.Length - offset - 4} bytes after its END tag.");
                }

                break;
            }

            foreach (var character in tag)
            {
                if (character is < 0x20 or > 0x7E)
                {
                    throw new InvalidDataException($"Redguard save '{name}' has no section tag at {offset}.");
                }
            }

            if (data.Length - offset < 8)
            {
                throw new InvalidDataException($"Redguard save '{name}' ends inside the section head at {offset}.");
            }

            var length = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(offset + 4, 4));
            if (length > (uint)(data.Length - offset - 8))
            {
                throw new InvalidDataException(
                    $"Redguard save '{name}': section {Encoding.ASCII.GetString(tag)} at {offset} runs past the file.");
            }

            sections.Add(new RedguardSaveSection(Encoding.ASCII.GetString(tag), offset + 8, (int)length));
            offset += 8 + (int)length;
        }

        if (sections.Count == 0 || sections[0].Tag != "SVGM")
        {
            throw new InvalidDataException($"Redguard save '{name}' does not begin with its SVGM header.");
        }

        var header = Payload(data, sections[0]);
        if (header.Length < HeaderLength)
        {
            throw new InvalidDataException(
                $"Redguard save '{name}': the SVGM header holds {header.Length} bytes, not {HeaderLength}.");
        }

        var version = Text(header[..4]);
        var mapMajor = BinaryPrimitives.ReadInt32LittleEndian(header[4..]);
        var mapMinor = BinaryPrimitives.ReadInt32LittleEndian(header[8..]);
        var saveName = Text(header.Slice(NameOffset, NameLength));
        var world = BinaryPrimitives.ReadInt32LittleEndian(header[WorldOffset..]);

        int[] flagValues = [];
        byte[] flagTypes = [];
        if (Find(sections, "SVGF") is { } flags)
        {
            var payload = Payload(data, flags);
            var count = payload.Length >= 4 ? BinaryPrimitives.ReadUInt32LittleEndian(payload) : uint.MaxValue;
            if (count > int.MaxValue / 5 || payload.Length != 4 + (5 * (long)count))
            {
                throw new InvalidDataException(
                    $"Redguard save '{name}': SVGF holds {payload.Length} bytes, not 4 + 5 x its flag count.");
            }

            flagValues = new int[count];
            for (var i = 0; i < flagValues.Length; i++)
            {
                flagValues[i] = BinaryPrimitives.ReadInt32LittleEndian(payload[(4 + (4 * i))..]);
            }

            flagTypes = payload.Slice(4 + (4 * (int)count), (int)count).ToArray();
        }

        List<RedguardSaveItem>? items = null;
        int? selected = null;
        if (Find(sections, "SVIT") is { } itemSection)
        {
            var payload = Payload(data, itemSection);
            if (payload.Length < 4 || (payload.Length - 4) % ItemRecordLength != 0)
            {
                throw new InvalidDataException(
                    $"Redguard save '{name}': SVIT holds {payload.Length} bytes, not 22 x n + 4.");
            }

            var count = (payload.Length - 4) / ItemRecordLength;
            items = new List<RedguardSaveItem>(count);
            for (var k = 0; k < count; k++)
            {
                var record = payload.Slice(k * ItemRecordLength, ItemRecordLength);
                // record[1] is the item's byte at +0x89 and +14 and +18 its words at +0x36 and +0x8A: not named.
                items.Add(new RedguardSaveItem(k, record[0], BinaryPrimitives.ReadInt32LittleEndian(record[2..]),
                    BinaryPrimitives.ReadInt32LittleEndian(record[6..]),
                    BinaryPrimitives.ReadInt32LittleEndian(record[10..])));
            }

            selected = BinaryPrimitives.ReadInt32LittleEndian(payload[(count * ItemRecordLength)..]);
        }

        int? locals = null;
        if (Find(sections, "SVRG") is { } localSection)
        {
            if (localSection.Length % 4 != 0)
            {
                throw new InvalidDataException(
                    $"Redguard save '{name}': SVRG holds {localSection.Length} bytes, not a whole number of locals.");
            }

            locals = localSection.Length / 4;
        }

        return new RedguardSaveGame(sections, version, mapMajor, mapMinor, saveName, world, flagValues, flagTypes,
            items, selected, locals)
        {
            Thumbnail = Picture(data, sections, "THMB", ThumbnailWidth * ThumbnailHeight),
            Screen = Picture(data, sections, "SCRN", ScreenWidth * ScreenHeight),
            Objects = Find(sections, "SMOB") is { } objects ? ReadObjects(Payload(data, objects), name) : null,
            Map = RedguardSaveMap.Read(data, sections, name)
        };
    }

    /// <summary>The <c>SMOB</c> records, each a little-endian length and that many bytes, tiling the section.</summary>
    private static List<RedguardSaveObject> ReadObjects(ReadOnlySpan<byte> payload, string name)
    {
        var objects = new List<RedguardSaveObject>();
        var offset = 0;
        while (offset < payload.Length)
        {
            var length = payload.Length - offset >= 4
                ? BinaryPrimitives.ReadUInt32LittleEndian(payload[offset..])
                : 0u;
            if (length < ObjectPrefixLength + ObjectLength || length > (uint)(payload.Length - offset - 4))
            {
                throw new InvalidDataException(
                    $"Redguard save '{name}': the SMOB record at {offset} does not hold a whole object.");
            }

            var record = payload.Slice(offset + 4, (int)length);
            var body = record.Slice(ObjectPrefixLength, ObjectLength);
            objects.Add(new RedguardSaveObject(BinaryPrimitives.ReadInt32LittleEndian(record),
                Vector(body[PositionOffset..]), Vector(body[StartOffset..]), Vector(body[AnglesOffset..]),
                Vector(body[StartAnglesOffset..])));
            offset += 4 + (int)length;
        }

        return objects;
    }

    private static RedguardRgmVector Vector(ReadOnlySpan<byte> bytes) =>
        new(BinaryPrimitives.ReadInt32LittleEndian(bytes), BinaryPrimitives.ReadInt32LittleEndian(bytes[4..]),
            BinaryPrimitives.ReadInt32LittleEndian(bytes[8..]));

    /// <summary>A picture section's indices, or null when the save has no such section of that length.</summary>
    private static byte[]? Picture(ReadOnlySpan<byte> data, List<RedguardSaveSection> sections, string tag,
        int length) =>
        Find(sections, tag) is { } section && section.Length == length
            ? Payload(data, section).ToArray()
            : null;

    private static RedguardSaveSection? Find(List<RedguardSaveSection> sections, string tag) =>
        sections.Find(section => section.Tag == tag);

    private static ReadOnlySpan<byte> Payload(ReadOnlySpan<byte> data, RedguardSaveSection section) =>
        data.Slice(section.Offset, section.Length);

    private static string Text(ReadOnlySpan<byte> bytes)
    {
        var end = bytes.IndexOf((byte)0);
        return Encoding.Latin1.GetString(end < 0 ? bytes : bytes[..end]);
    }
}
