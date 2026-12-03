using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     A named QBN record: one of the six sections whose records lead with their own index and carry a symbol-name hash
///     (<see cref="DaggerfallQbnSections.Named" />). The record's bytes are kept whole; fields the game writes at load or
///     run time are exposed as stored and named <c>Runtime...</c>.
/// </summary>
internal abstract class DaggerfallQbnRecord
{
    protected DaggerfallQbnRecord(DaggerfallQbnSection section, int index, ReadOnlyMemory<byte> raw)
    {
        Section = section;
        Index = index;
        Raw = raw;
    }

    /// <summary>The section the record belongs to.</summary>
    public DaggerfallQbnSection Section { get; }

    /// <summary>The record's position in its section (what an operand's index names).</summary>
    public int Index { get; }

    /// <summary>The record's bytes, exactly as stored.</summary>
    public ReadOnlyMemory<byte> Raw { get; }

    /// <summary>The leading u16, which equals <see cref="Index" /> on all 4,521 retail named records.</summary>
    public ushort StoredIndex => BinaryPrimitives.ReadUInt16LittleEndian(Raw.Span);

    /// <summary>The symbol-name hash (<see cref="DaggerfallQbnSymbolHash" />).</summary>
    public uint Hash => BinaryPrimitives.ReadUInt32LittleEndian(Raw.Span[DaggerfallQbnSections.HashOffset(Section)..]);

    protected ushort U16(int offset)
    {
        return BinaryPrimitives.ReadUInt16LittleEndian(Raw.Span[offset..]);
    }

    protected short I16(int offset)
    {
        return BinaryPrimitives.ReadInt16LittleEndian(Raw.Span[offset..]);
    }

    protected uint U32(int offset)
    {
        return BinaryPrimitives.ReadUInt32LittleEndian(Raw.Span[offset..]);
    }

    protected int I32(int offset)
    {
        return BinaryPrimitives.ReadInt32LittleEndian(Raw.Span[offset..]);
    }
}

/// <summary>
///     An item (19 bytes; initialized by <c>sub_32EC8</c>): +2 flags (bit 1 gold; bit 0 undecoded, on 24 retail records;
///     0x80 runtime, cleared by qkey), +3 and +5 two i16 words, +7 hash, +0xB runtime object, +0xF and +0x11 two message ids
///     (0 = none).
/// </summary>
internal sealed class DaggerfallQbnItem : DaggerfallQbnRecord
{
    public DaggerfallQbnItem(int index, ReadOnlyMemory<byte> raw) : base(DaggerfallQbnSection.Item, index, raw)
    {
    }

    /// <summary>The flags byte as stored.</summary>
    public byte Flags => Raw.Span[2];

    /// <summary>Bit 1: the item is gold.</summary>
    public bool IsGold => (Flags & 0x02) != 0;

    /// <summary>Bit 0x80, a runtime bit the symbol lookup clears.</summary>
    public bool RuntimeBit80 => (Flags & 0x80) != 0;

    /// <summary>
    ///     The i16 at +3: for gold the upper bound, otherwise the template group (-1 = random: one of the 25 groups 0
    ///     to 27 but 4, 5 and 11, drawn by <c>rand() % 28</c> until the group has a template list, 0x330D8..0x33105).
    /// </summary>
    public short Word3 => I16(3);

    /// <summary>The i16 at +5: for gold the lower bound, otherwise the template subgroup (-1 = random).</summary>
    public short Word5 => I16(5);

    /// <summary>Gold whose amount depends on the player's level (both words -1; 112 retail items).</summary>
    public bool IsLevelGold => IsGold && Word3 == -1 && Word5 == -1;

    /// <summary>A letter: template group 9, subgroup 5, whose text is <see cref="Message2" />.</summary>
    public bool IsLetter => !IsGold && Word3 == 9 && Word5 == 5;

    /// <summary>The runtime object pointer at +0xB (residue in the file).</summary>
    public uint RuntimeObject => U32(0xB);

    /// <summary>A dialog message id (0 = none).</summary>
    public ushort Message1 => U16(0xF);

    /// <summary>A dialog message id (0 = none); a letter's text.</summary>
    public ushort Message2 => U16(0x11);
}

/// <summary>How an NPC is placed relative to the player.</summary>
internal enum DaggerfallQbnNpcScope
{
    /// <summary>Scope byte 0.</summary>
    Local,

    /// <summary>Any scope byte other than 0 and 0xFF (retail: 1, and one 0x8C).</summary>
    Remote,

    /// <summary>Scope byte 0xFF: the game picks local or remote at random.</summary>
    Random
}

/// <summary>An NPC's sex as the record asks for it.</summary>
internal enum DaggerfallQbnSex
{
    /// <summary>Neither bit set: chosen at random.</summary>
    Random,

    /// <summary>0x200 set (it wins when 0x400 is set too, as on 17 retail NPCs).</summary>
    Female,

    /// <summary>0x400 set without 0x200.</summary>
    Male
}

/// <summary>
///     What an NPC's kind word selects (<c>sub_31B8A</c>; the names its values take:
///     <see cref="DaggerfallQuestReferenceIndex" />).
/// </summary>
internal enum DaggerfallQbnNpcKind
{
    /// <summary>
    ///     Kind &gt;= 0: a people group, a person in a MAPS.BSA building of that type (17 to 20 match each other); 21
    ///     is the questor, special-cased at 0x31BB0.
    /// </summary>
    Group,

    /// <summary>Kind -1: a FACTION.TXT faction id in the value word (94/94 retail match).</summary>
    Faction,

    /// <summary>
    ///     Kind -2: a faction type in the value word (FACTION.TXT's <c>type:</c>; 10 is FALL.EXE's list of knightly
    ///     orders); the game takes a random faction of that type.
    /// </summary>
    FactionType,

    /// <summary>Kind -8: one FACTION.TXT individual in the value word (52/52 retail match).</summary>
    Individual,

    /// <summary>
    ///     Kinds -3..-7 and below -8. -6 is a person in any building but a home (type below 17); -7, -5, -4 and -3 name
    ///     another NPC of the program in the value word and take its opposite sex, its faction, or an enemy or an ally
    ///     of its faction (-4 with the value 10000 a faction whose reputation is below 0). Kinds below -8 are not in
    ///     retail and not decoded.
    /// </summary>
    Other
}

/// <summary>
///     An NPC (20 bytes; <c>sub_31B8A</c>): +2 u16 flags, +4 i16 kind, +6 i16 value, +8 hash, +0xC runtime object, +0x10
///     and +0x12 two message ids (0 = none).
/// </summary>
/// <remarks>
///     Flags: the low byte is the scope (0x322A4..0x322E6); 0x200 female, 0x400 male, 0x200 tested first; 0x100 is a mode
///     bit; the high nibble of byte 3 (0xF000) is cleared at load (0x31BA5) and at run time holds 0x2000 (op 82 mute),
///     0x4000 (op 81) and 0x8000 (hidden from dialog). The file's nibble is daggerfall-unity's "face"; it is exposed raw.
/// </remarks>
internal sealed class DaggerfallQbnNpc : DaggerfallQbnRecord
{
    public DaggerfallQbnNpc(int index, ReadOnlyMemory<byte> raw) : base(DaggerfallQbnSection.Npc, index, raw)
    {
    }

    /// <summary>The flags word as stored.</summary>
    public ushort Flags => U16(2);

    /// <summary>The scope byte (the flags' low byte).</summary>
    public byte ScopeByte => (byte)(Flags & 0xFF);

    /// <summary>The scope the game derives from <see cref="ScopeByte" />.</summary>
    public DaggerfallQbnNpcScope Scope => ScopeByte switch
    {
        0 => DaggerfallQbnNpcScope.Local,
        0xFF => DaggerfallQbnNpcScope.Random,
        _ => DaggerfallQbnNpcScope.Remote
    };

    /// <summary>The sex the game derives from the flags (0x200 tested first).</summary>
    public DaggerfallQbnSex Sex
    {
        get
        {
            if ((Flags & 0x200) != 0)
            {
                return DaggerfallQbnSex.Female;
            }

            return (Flags & 0x400) != 0 ? DaggerfallQbnSex.Male : DaggerfallQbnSex.Random;
        }
    }

    /// <summary>Bit 0x100, a mode bit (not decoded further).</summary>
    public bool ModeBit => (Flags & 0x100) != 0;

    /// <summary>
    ///     The high nibble of byte 3 as stored. The loader clears it; at run time it holds the op 81, op 82 and dialog
    ///     bits. daggerfall-unity reads the file's value as a face.
    /// </summary>
    public int RuntimeNibble => Flags >> 12;

    /// <summary>The kind word as stored.</summary>
    public short Kind => I16(4);

    /// <summary>What <see cref="Kind" /> selects.</summary>
    public DaggerfallQbnNpcKind KindClass => Kind switch
    {
        >= 0 => DaggerfallQbnNpcKind.Group,
        -1 => DaggerfallQbnNpcKind.Faction,
        -2 => DaggerfallQbnNpcKind.FactionType,
        -8 => DaggerfallQbnNpcKind.Individual,
        _ => DaggerfallQbnNpcKind.Other
    };

    /// <summary>The value word: faction id, faction type, individual or another NPC's index, by kind.</summary>
    public short Value => I16(6);

    /// <summary>The runtime object pointer at +0xC.</summary>
    public uint RuntimeObject => U32(0xC);

    /// <summary>A dialog message id (0 = none; daggerfall-unity's "anyInfo").</summary>
    public ushort Message1 => U16(0x10);

    /// <summary>A dialog message id (0 = none; daggerfall-unity's "rumors").</summary>
    public ushort Message2 => U16(0x12);
}

/// <summary>How a place is chosen.</summary>
internal enum DaggerfallQbnPlaceScope
{
    /// <summary>Scope byte 0: a fixed MAPS.BSA location.</summary>
    Permanent,

    /// <summary>Scope byte 1: a building or dungeon near the player.</summary>
    Local,

    /// <summary>Scope byte 2: one elsewhere in the region.</summary>
    Remote,

    /// <summary>Any other byte (none in retail; the game decrements it without a check).</summary>
    Unknown
}

/// <summary>
///     What a non-permanent place's signed word at +8 selects among the candidates of the building or dungeon it picks
///     (<see cref="DaggerfallQbnPlace.Marker" />), read 2026-12-02 in FALL.EXE 1.07
///     (record-labels/classic/DAGGERFALL.md): the dungeon loop at 0x32C00 tests a candidate's word at +2 against 0x4000
///     for 0 and against 0x1000 for 1, takes every candidate for -1, and passes over every candidate for any other
///     value; the building routine's marker gate at 0x33921 accepts either bit for -1, requires 0x1000 for 1, and
///     otherwise 0x4000 set and 0x1000 clear. In the 1.0 CD and the October 1996 demo only the dungeon loop's head and
///     its 0x4000 test were traced (0x320D3 and 0x32122; 0x32224 and 0x32273), not the 0x1000 test or the building
///     gate. The two flags mark TEXTURE.199's quest flats, record 11 ("MARKER / QUEST") and record 18 ("MARKER / QUEST
///     ITEM"). All 258 dynamic places of the 232 retail quest programs hold -1, 0 or 1.
/// </summary>
internal enum DaggerfallQbnPlaceMarker
{
    /// <summary>+8 = 0: a quest marker (candidate flag 0x4000).</summary>
    Quest,

    /// <summary>+8 = 1: a quest item marker (candidate flag 0x1000).</summary>
    QuestItem,

    /// <summary>+8 = -1: any quest marker.</summary>
    Any,

    /// <summary>Any other value (none in retail).</summary>
    Unknown
}

/// <summary>
///     A place (24 bytes; <c>sub_32A05</c>): +2 flags (0 in the file; 0x40 and 0x80 runtime), +3 scope (rewritten at load:
///     0x0A for a permanent place, otherwise decremented), +4 u16, +6 i16, +8 i16 (the marker selector), +0xA two
///     residue bytes (identical across a file's places in 63/63 multi-place files), +0xC hash, +0x10 runtime object,
///     +0x14 and +0x16 message ids.
/// </summary>
internal sealed class DaggerfallQbnPlace : DaggerfallQbnRecord
{
    public DaggerfallQbnPlace(int index, ReadOnlyMemory<byte> raw) : base(DaggerfallQbnSection.Place, index, raw)
    {
    }

    /// <summary>The flags byte as stored (0x40 and 0x80 are runtime bits).</summary>
    public byte RuntimeFlags => Raw.Span[2];

    /// <summary>The scope byte as stored in the file (the game rewrites it at load).</summary>
    public byte ScopeByte => Raw.Span[3];

    /// <summary>The scope the game derives from <see cref="ScopeByte" />.</summary>
    public DaggerfallQbnPlaceScope Scope => ScopeByte switch
    {
        0 => DaggerfallQbnPlaceScope.Permanent,
        1 => DaggerfallQbnPlaceScope.Local,
        2 => DaggerfallQbnPlaceScope.Remote,
        _ => DaggerfallQbnPlaceScope.Unknown
    };

    /// <summary>The u16 at +4: a permanent place's MAPS.BSA location id; otherwise 0 building or 1 dungeon.</summary>
    public ushort Word4 => U16(4);

    /// <summary>The i16 at +6: a permanent place's sub id (read unsigned); otherwise the type (-1 = random).</summary>
    public short Word6 => I16(6);

    /// <summary>
    ///     The i16 at +8: which quest marker a non-permanent place selects (<see cref="Marker" />: 0 a quest marker, 1
    ///     a quest item marker, -1 any quest marker).
    /// </summary>
    public short Word8 => I16(8);

    /// <summary>What <see cref="Word8" /> selects (<see cref="DaggerfallQbnPlaceMarker" />).</summary>
    public DaggerfallQbnPlaceMarker Marker => Word8 switch
    {
        0 => DaggerfallQbnPlaceMarker.Quest,
        1 => DaggerfallQbnPlaceMarker.QuestItem,
        -1 => DaggerfallQbnPlaceMarker.Any,
        _ => DaggerfallQbnPlaceMarker.Unknown
    };

    /// <summary>A permanent place's location id (an exterior's header id, or a dungeon's: exterior id + 1).</summary>
    public ushort LocationId => Word4;

    /// <summary>A permanent place's sub id (retail: 1, 2 or 0xFA01..0xFA0C, on exterior and dungeon places alike).</summary>
    public ushort SubId => (ushort)Word6;

    /// <summary>The object id the game builds for a permanent place: <c>(LocationId &lt;&lt; 16) | SubId</c>.</summary>
    public uint ObjectId => ((uint)LocationId << 16) | SubId;

    /// <summary>A non-permanent place in a dungeon (+4 = 1) rather than a building.</summary>
    public bool IsDungeon => Word4 == 1;

    /// <summary>The two residue bytes at +0xA, never read.</summary>
    public ReadOnlyMemory<byte> Residue => Raw[0xA..0xC];

    /// <summary>The runtime object pointer at +0x10.</summary>
    public uint RuntimeObject => U32(0x10);

    /// <summary>A dialog message id (0 = none).</summary>
    public ushort Message1 => U16(0x14);

    /// <summary>A dialog message id (0 = none).</summary>
    public ushort Message2 => U16(0x16);
}

/// <summary>
///     A clock (33 bytes; <c>sub_2C5ED</c>): +2 u16 flags, +4 kind, +5 and +9 i32 minutes, +0xD and +0x11 runtime start and
///     duration, +0x15 and +0x19 i32 endpoint indices A and B (object pointers at run time), +0x1D hash.
/// </summary>
/// <remarks>
///     Kinds (tables 0x2C636 and 0x2C706, six entries): 0 random between the two minute words, 1 the first word, 2 and 4
///     travel to A, 3 A to B, 5 to A then A to B; travel is x1.5 plus 10,080 minutes for listed endpoint types, and flag
///     0x10 doubles the result. Kinds 2..5 use A, kinds 3 and 5 also B; flags 0x100 and 0x200 make A and B an NPC instead of
///     a place. Kinds 0 and 1 zero A and B at load, so their stored values are residue. Expiry (<c>sub_2C9C2</c>): 0x1 or
///     0x2 set 0x80, else 0x4 toggles it, 0x8 re-arms the clock (without it 0x40 is cleared), and the first state with the
///     clock's hash receives the 0x80 bit. 0x40, 0x80 and 0x400 ("selection done") are runtime bits.
/// </remarks>
internal sealed class DaggerfallQbnClock : DaggerfallQbnRecord
{
    public DaggerfallQbnClock(int index, ReadOnlyMemory<byte> raw) : base(DaggerfallQbnSection.Clock, index, raw)
    {
    }

    /// <summary>The flags word as stored.</summary>
    public ushort Flags => U16(2);

    /// <summary>The kind byte (0..5 are defined).</summary>
    public byte Kind => Raw.Span[4];

    /// <summary>Whether the kind is one of the six the tables define.</summary>
    public bool IsKindKnown => Kind <= 5;

    /// <summary>The first minute word: kind 0's minimum, kind 1's duration.</summary>
    public int Minutes1 => I32(5);

    /// <summary>The second minute word: kind 0's maximum.</summary>
    public int Minutes2 => I32(9);

    /// <summary>Flag 0x10: the duration is doubled.</summary>
    public bool DoublesDuration => (Flags & 0x10) != 0;

    /// <summary>Whether the kind uses endpoint A (kinds 2..5).</summary>
    public bool UsesEndpointA => Kind is >= 2 and <= 5;

    /// <summary>Whether the kind uses endpoint B (kinds 3 and 5).</summary>
    public bool UsesEndpointB => Kind is 3 or 5;

    /// <summary>The section endpoint A indexes: NPCs with flag 0x100, else places.</summary>
    public DaggerfallQbnSection EndpointASection =>
        (Flags & 0x100) != 0 ? DaggerfallQbnSection.Npc : DaggerfallQbnSection.Place;

    /// <summary>The section endpoint B indexes: NPCs with flag 0x200, else places.</summary>
    public DaggerfallQbnSection EndpointBSection =>
        (Flags & 0x200) != 0 ? DaggerfallQbnSection.Npc : DaggerfallQbnSection.Place;

    /// <summary>Endpoint A's index as stored (residue when the kind does not use it).</summary>
    public int EndpointAIndex => I32(0x15);

    /// <summary>Endpoint B's index as stored (residue when the kind does not use it).</summary>
    public int EndpointBIndex => I32(0x19);

    /// <summary>The runtime start time at +0xD.</summary>
    public uint RuntimeStart => U32(0xD);

    /// <summary>The runtime duration at +0x11.</summary>
    public uint RuntimeDuration => U32(0x11);
}

/// <summary>
///     A foe (14 bytes; <c>sub_3323C</c>): +2 a byte (0 on all 393 retail foes), +3 monster id (0x80 and up a class, id &amp;
///     0x7F; below 0x2B a creature), +4 group size spawned per trigger, +5 runtime kill counter, +6 hash, +0xA runtime
///     object.
/// </summary>
internal sealed class DaggerfallQbnFoe : DaggerfallQbnRecord
{
    public DaggerfallQbnFoe(int index, ReadOnlyMemory<byte> raw) : base(DaggerfallQbnSection.Foe, index, raw)
    {
    }

    /// <summary>The byte at +2 as stored.</summary>
    public byte Byte2 => Raw.Span[2];

    /// <summary>The monster id byte as stored.</summary>
    public byte MonsterId => Raw.Span[3];

    /// <summary>Whether the id names a class (0x80 and up) rather than a creature.</summary>
    public bool IsClass => MonsterId >= 0x80;

    /// <summary>The class index (<c>id &amp; 0x7F</c>) of a class foe.</summary>
    public int ClassIndex => MonsterId & 0x7F;

    /// <summary>How many spawn per trigger.</summary>
    public byte GroupSize => Raw.Span[4];

    /// <summary>The runtime kill counter (op 2 compares it).</summary>
    public byte RuntimeKillCount => Raw.Span[5];

    /// <summary>The runtime object pointer at +0xA.</summary>
    public uint RuntimeObject => U32(0xA);
}

/// <summary>
///     A state (8 bytes): +2 global flag, +3 value (a local's value, 0 in the file; a global's variable index, all below 64
///     in retail), +4 hash. A clock's expiry sets the first state carrying the clock's hash.
/// </summary>
internal sealed class DaggerfallQbnState : DaggerfallQbnRecord
{
    public DaggerfallQbnState(int index, ReadOnlyMemory<byte> raw) : base(DaggerfallQbnSection.State, index, raw)
    {
    }

    /// <summary>The global flag byte as stored.</summary>
    public byte GlobalFlag => Raw.Span[2];

    /// <summary>Whether the state is a global variable.</summary>
    public bool IsGlobal => GlobalFlag != 0;

    /// <summary>The value byte: a local's value or a global's variable index.</summary>
    public byte Value => Raw.Span[3];
}

/// <summary>
///     One symbol-table entry (27 bytes): a 20-byte NUL-terminated name (residue after the NUL), +0x14 section, +0x15 i16
///     index, +0x17 runtime pointer. Seven retail files carry a table (142 entries); the quest debugger <c>sub_2B5EF</c>
///     reads it.
/// </summary>
internal sealed class DaggerfallQbnSymbol
{
    /// <summary>The bytes of the name field.</summary>
    public const int NameLength = 20;

    public DaggerfallQbnSymbol(int offset, ReadOnlyMemory<byte> raw)
    {
        Offset = offset;
        Raw = raw;
        var name = raw.Span[..NameLength];
        var end = name.IndexOf((byte)0);
        NameTerminated = end >= 0;
        Name = Encoding.Latin1.GetString(end >= 0 ? name[..end] : name);
    }

    /// <summary>The entry's file offset.</summary>
    public int Offset { get; }

    /// <summary>The entry's 27 bytes as stored.</summary>
    public ReadOnlyMemory<byte> Raw { get; }

    /// <summary>The name up to its NUL (all 20 bytes when there is none).</summary>
    public string Name { get; }

    /// <summary>Whether the name field holds a NUL.</summary>
    public bool NameTerminated { get; }

    /// <summary>The section byte as stored.</summary>
    public byte SectionByte => Raw.Span[0x14];

    /// <summary>The record index as stored.</summary>
    public short RecordIndex => BinaryPrimitives.ReadInt16LittleEndian(Raw.Span[0x15..]);

    /// <summary>The runtime record pointer at +0x17.</summary>
    public uint RuntimePointer => BinaryPrimitives.ReadUInt32LittleEndian(Raw.Span[0x17..]);
}
