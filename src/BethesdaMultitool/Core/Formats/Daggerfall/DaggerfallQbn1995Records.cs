using System.Buffers.Binary;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>A record of a 1995 QBN, in its original section order.</summary>
internal abstract class DaggerfallQbn1995Record(int index, ReadOnlyMemory<byte> raw)
{
    public int Index { get; } = index;
    public ReadOnlyMemory<byte> Raw { get; } = raw;

    protected short I16(int offset) => BinaryPrimitives.ReadInt16LittleEndian(Raw.Span[offset..]);
    protected ushort U16(int offset) => BinaryPrimitives.ReadUInt16LittleEndian(Raw.Span[offset..]);
    protected int I32(int offset) => BinaryPrimitives.ReadInt32LittleEndian(Raw.Span[offset..]);
    protected uint U32(int offset) => BinaryPrimitives.ReadUInt32LittleEndian(Raw.Span[offset..]);
}

/// <summary>The items, NPCs, places, topics, clocks and states carry a section-local index and a 32-bit key.</summary>
internal abstract class DaggerfallQbn1995NamedRecord(int index, ReadOnlyMemory<byte> raw)
    : DaggerfallQbn1995Record(index, raw)
{
    public ushort StoredIndex => U16(0);
    public abstract uint Key { get; }
}

/// <summary>October 0x62AD5 uses flag bit 0 to select between gold bounds and item template group/subgroup.</summary>
internal sealed class DaggerfallQbn1995Item(int index, ReadOnlyMemory<byte> raw)
    : DaggerfallQbn1995NamedRecord(index, raw)
{
    public ushort Flags => U16(2);
    public bool IsGold => (Flags & 1) != 0;
    public int GroupOrGoldHigh => I32(4);
    public int SubgroupOrGoldLow => I32(8);
    public override uint Key => U32(0xC);
    public uint RuntimeObject => U32(0x10);
}

/// <summary>October 0x33148 skips NPCs with flag 0x100. Scope 0 is local, 0xFF random, others remote.</summary>
internal sealed class DaggerfallQbn1995Npc(int index, ReadOnlyMemory<byte> raw)
    : DaggerfallQbn1995NamedRecord(index, raw)
{
    public ushort Flags => U16(2);
    public byte ScopeByte => Raw.Span[2];
    public short Word4 => I16(4);
    public short Word6 => I16(6);
    public override uint Key => U32(8);
    public uint RuntimeObject => U32(0xC);
}

/// <summary>For a fixed place (scope 0), the loader builds the location from the signed values at +6 and +0xA.</summary>
internal sealed class DaggerfallQbn1995Place(int index, ReadOnlyMemory<byte> raw)
    : DaggerfallQbn1995NamedRecord(index, raw)
{
    public ushort Word2 => U16(2);
    public short Scope => I16(4);
    public int Word6 => I32(6);
    public short WordA => I16(0xA);
    public ushort WordC => U16(0xC);
    public ushort WordE => U16(0xE);
    public override uint Key => U32(0x10);
    public uint RuntimeLocation => U32(0x14);
}

/// <summary>A dialog title uses a QRC id when nonnegative, otherwise the name of the indexed item, NPC or place.</summary>
internal sealed class DaggerfallQbn1995Topic(int index, ReadOnlyMemory<byte> raw)
    : DaggerfallQbn1995NamedRecord(index, raw)
{
    public ushort Flags => U16(2);
    public ushort NamedSection => U16(4);
    public short NamedIndex => I16(6);
    public int TitleId => I32(8);
    public int? QrcTitleId => TitleId >= 0 ? unchecked((ushort)TitleId) : null;
    public override uint Key => U32(0xC);
}

/// <summary>A clock's expiration writes bit 0 of the first state with the clock's key (October 0x607C5).</summary>
internal sealed class DaggerfallQbn1995Clock(int index, ReadOnlyMemory<byte> raw)
    : DaggerfallQbn1995NamedRecord(index, raw)
{
    public ushort Flags => U16(2);
    public byte Kind => Raw.Span[4];
    public int Minutes1 => I32(5);
    public int Minutes2 => I32(9);
    public int RuntimeStart => I32(0xD);
    public int RuntimeDuration => I32(0x11);

    /// <summary>October 0x60928 sign-extends this word before calling the kind-2 duration function.</summary>
    public short Kind2Argument => I16(0x15);
    public override uint Key => U32(0x17);
}

/// <summary>
///     Section 7 as read by opcodes 9 and 22. The two demos have no populated foe section. The whole 18-byte
///     record remains available alongside the words identified by the verified read of October 0x62763.
/// </summary>
internal sealed class DaggerfallQbn1995Foe(int index, ReadOnlyMemory<byte> raw)
    : DaggerfallQbn1995Record(index, raw)
{
    public ushort Flags => U16(2);
    public short Section2Index => I16(4);
    public short Count => I16(6);
}

/// <summary>Bit 0 of the stored value is the state bit written by events, clock expiration and state writers.</summary>
internal sealed class DaggerfallQbn1995State(int index, ReadOnlyMemory<byte> raw)
    : DaggerfallQbn1995NamedRecord(index, raw)
{
    public ushort Value => U16(2);
    public override uint Key => U32(4);
}
