using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Daggerfall;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>Which program's MAPDITEM layout a <see cref="DaggerfallDungeonRecord" /> came from.</summary>
internal enum DaggerfallDungeonRecordLayout
{
    /// <summary>A MAPS.BSA record: a 17-byte dungeon header and a fixed 32-slot block table.</summary>
    Retail,

    /// <summary>
    ///     A 1995 demo's loose MAPDITEM.nnn record (<see cref="Daggerfall1995RegionTables" />): a 10-byte dungeon
    ///     header and exactly its block count of 4-byte blocks, its N blocks numbered by the startMap counter and its
    ///     rows laid toward -Z (<see cref="DaggerfallDungeonRecord.TryFromDemo1995" />).
    /// </summary>
    Demo1995
}

/// <summary>
///     One dungeon record of a <c>MAPDITEM.nnn</c> entry of MAPS.BSA, as the dungeon source serves it (cut-2 SCENE-3D plan,
///     slice S3): exactly the record's own bytes, from its door count to the end of its fixed block table.
/// </summary>
/// <remarks>
///     <para>
///         Layout (the one <see cref="DaggerfallMapsFile" /> reads, measured on all 4,232 retail dungeons): a u32 door
///         count; six bytes per door (undecoded building links); a 112-byte location header whose int32s at +7 and +15 are
///         the dungeon's X and Z as stored, whose u32 at +31 is the dungeon
///         root object's serial (FALL.EXE's object header +0x1F; its high word, the u16 at +33, is the dungeon's own location
///         id) and whose 32 bytes at +71 are its NUL-terminated name; a 17-byte dungeon header whose
///         u16 at +10 is the used block count; then a FIXED 32-slot block table of four-byte slots (i8 X, i8 Z, u16 bits:
///         block number = bits &amp; 0x3FF, start flag = bits &amp; 0x400, family index = bits &gt;&gt; 11), of which the
///         first block-count slots are used. A record is therefore exactly 4 + 6 x doors + 257 bytes; the retail maximum
///         is 423 (27 doors) and the unused slots are zero on every retail dungeon.
///     </para>
///     <para>
///         The parse is exact: a length that differs from the doors' arithmetic, a block count above 32, a used slot
///         whose family index names no letter of <see cref="DaggerfallDungeonBlockName.Letters" />, or an empty name is
///         refused. Non-zero unused slots are kept and reported, never interpreted.
///     </para>
///     <para>
///         A 1995 demo's dungeon (<see cref="TryFromDemo1995" />, DF95-REGION-TABLES) is carried in the same type so
///         the retail pipeline places it: its own bytes (<see cref="DungeonHeaderLength" /> 10,
///         <see cref="SlotCapacity" /> its block count, <see cref="SourceOffset" /> its MAPDITEM offset), its name
///         FALL.EXE's, and each block's grid cell the stored (x, -z), because FALL.EXE 1995 offsets a block by -2,048 z
///         where retail adds +2,048 z.
///     </para>
/// </remarks>
internal sealed class DaggerfallDungeonRecord
{
    /// <summary>The fixed bytes after the doors: the 112-byte header, the 17-byte dungeon header and the 32 slots.</summary>
    public const int FixedTailBytes = HeaderBytes + DungeonHeaderBytes + Slots * SlotBytes;

    /// <summary>Bytes per door entry.</summary>
    public const int DoorBytes = 6;

    /// <summary>The location header's length.</summary>
    public const int HeaderBytes = 112;

    /// <summary>The dungeon header's length.</summary>
    public const int DungeonHeaderBytes = 17;

    /// <summary>The block table's slot count, used or not.</summary>
    public const int Slots = DaggerfallMapsFile.DungeonBlockSlots;

    /// <summary>Bytes per block slot.</summary>
    public const int SlotBytes = 4;

    /// <summary>The most doors a record may declare (the record then stays below 64 KiB; the retail maximum is 27).</summary>
    public const int MaximumDoors = 8192;

    private const int NameOffset = 71;
    private const int NameBytes = 32;
    private const int OriginXOffset = 7;
    private const int OriginZOffset = 15;
    private const int RootSerialOffset = 31;
    private const int LocationIdOffset = 33;
    private const int BlockCountOffset = 10;

    private DaggerfallDungeonRecord(byte[] bytes, int doorCount, uint rootSerial, ushort locationId, string name,
        int blockCount, IReadOnlyList<DaggerfallDungeonBlock> blocks, int nonZeroUnusedSlots,
        DaggerfallDungeonRecordLayout layout, int dungeonHeaderLength, int slotCapacity, int sourceOffset)
    {
        Layout = layout;
        DungeonHeaderLength = dungeonHeaderLength;
        SlotCapacity = slotCapacity;
        SourceOffset = sourceOffset;
        Bytes = bytes;
        DoorCount = doorCount;
        RootSerial = rootSerial;
        LocationId = locationId;
        Name = name;
        BlockCount = blockCount;
        Blocks = blocks;
        NonZeroUnusedSlots = nonZeroUnusedSlots;
        Sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    /// <summary>The layout the record came from.</summary>
    public DaggerfallDungeonRecordLayout Layout { get; }

    /// <summary>The dungeon header's length: 17 for a retail record, 10 for a 1995 demo's.</summary>
    public int DungeonHeaderLength { get; }

    /// <summary>The block table's slots, used or not: 32 in a retail record, the block count in a 1995 one.</summary>
    public int SlotCapacity { get; }

    /// <summary>
    ///     Where <see cref="Bytes" /> starts in the item the record is read from: 0 for a retail record (the MAPS.BSA
    ///     dungeon container serves each record as its own entry), the record's MAPDITEM offset for a 1995 demo's (12).
    /// </summary>
    public int SourceOffset { get; }

    /// <summary>The record's bytes.</summary>
    public byte[] Bytes { get; }

    /// <summary>The lowercase SHA-256 of <see cref="Bytes" />.</summary>
    public string Sha256 { get; }

    /// <summary>The door entries the record carries (kept raw).</summary>
    public int DoorCount { get; }

    /// <summary>
    ///     The dungeon root object's serial, the location header's u32 at +31 (FALL.EXE's object header +0x1F): the base every
    ///     object serial of the dungeon adds a counter to (<see cref="DaggerfallDungeonSerials" />; Privateer's Hold
    ///     0xC3820001).
    /// </summary>
    public uint RootSerial { get; }

    /// <summary>The location header's own location id (the high word of <see cref="RootSerial" />).</summary>
    public ushort LocationId { get; }

    /// <summary>
    ///     The location header's X, its int32 at +7, as stored: the engine position FALL.EXE reads CLIMATE.PAK at for the
    ///     dungeon's texture table (B5; Privateer's Hold 3,590,144).
    /// </summary>
    public int OriginX => BinaryPrimitives.ReadInt32LittleEndian(Bytes.AsSpan(HeaderOffset + OriginXOffset));

    /// <summary>The location header's Z, its int32 at +15, as stored (Privateer's Hold 11,187,969).</summary>
    public int OriginZ => BinaryPrimitives.ReadInt32LittleEndian(Bytes.AsSpan(HeaderOffset + OriginZOffset));

    /// <summary>The dungeon's name from its location header.</summary>
    public string Name { get; }

    /// <summary>The used block count the dungeon header declares.</summary>
    public int BlockCount { get; }

    /// <summary>The used slots, in table order.</summary>
    public IReadOnlyList<DaggerfallDungeonBlock> Blocks { get; }

    /// <summary>Unused slots that are not all zero (none on retail).</summary>
    public int NonZeroUnusedSlots { get; }

    /// <summary>The offset of the location header.</summary>
    public int HeaderOffset => 4 + DoorCount * DoorBytes;

    /// <summary>The offset of the dungeon header.</summary>
    public int DungeonHeaderOffset => HeaderOffset + HeaderBytes;

    /// <summary>The offset of the block table.</summary>
    public int SlotsOffset => DungeonHeaderOffset + DungeonHeaderLength;

    /// <summary>The exact length of a record with <paramref name="doorCount" /> doors.</summary>
    /// <param name="doorCount">The door count.</param>
    /// <returns>4 + 6 x doors + 257.</returns>
    public static long LengthFor(long doorCount)
    {
        return 4 + doorCount * DoorBytes + FixedTailBytes;
    }

    /// <summary>Parses one record (see the type remarks).</summary>
    /// <param name="bytes">The record's bytes, exactly.</param>
    /// <param name="record">The record, or null.</param>
    /// <param name="reason">Why the bytes are not one record, or null.</param>
    /// <returns>True for a record.</returns>
    public static bool TryParse(byte[] bytes, [NotNullWhen(true)] out DaggerfallDungeonRecord? record,
        [NotNullWhen(false)] out string? reason)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        record = null;
        var culture = CultureInfo.InvariantCulture;
        if (bytes.Length < LengthFor(0))
        {
            reason = string.Create(culture, $"{bytes.Length} bytes is shorter than a dungeon record ({LengthFor(0)})");
            return false;
        }

        var doors = BinaryPrimitives.ReadUInt32LittleEndian(bytes);
        if (doors > MaximumDoors || LengthFor(doors) != bytes.Length)
        {
            reason = string.Create(culture,
                $"{doors} doors make a {LengthFor(doors)}-byte record, not the {bytes.Length} bytes given");
            return false;
        }

        var header = 4 + (int)doors * DoorBytes;
        var name = ReadName(bytes.AsSpan(header + NameOffset, NameBytes));
        if (name is null)
        {
            reason = "the location header's name is empty or not printable text";
            return false;
        }

        var dungeonHeader = header + HeaderBytes;
        var count = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(dungeonHeader + BlockCountOffset));
        if (count > Slots)
        {
            reason = string.Create(culture, $"the dungeon header declares {count} blocks in a {Slots}-slot table");
            return false;
        }

        var slots = dungeonHeader + DungeonHeaderBytes;
        var blocks = new DaggerfallDungeonBlock[count];
        for (var k = 0; k < count; k++)
        {
            var slot = bytes.AsSpan(slots + k * SlotBytes, SlotBytes);
            var bits = BinaryPrimitives.ReadUInt16LittleEndian(slot[2..]);
            var index = (byte)(bits >> 11);
            if (index >= DaggerfallDungeonBlockName.Letters.Length)
            {
                reason = string.Create(culture,
                    $"slot {k} names block family {index}, outside the {DaggerfallDungeonBlockName.Letters.Length} letters");
                return false;
            }

            blocks[k] = new DaggerfallDungeonBlock((sbyte)slot[0], (sbyte)slot[1], (ushort)(bits & 0x3FF), index,
                (bits & 0x400) != 0);
        }

        var nonZero = 0;
        for (var k = (int)count; k < Slots; k++)
        {
            if (bytes.AsSpan(slots + k * SlotBytes, SlotBytes).IndexOfAnyExcept((byte)0) >= 0)
            {
                nonZero++;
            }
        }

        record = new DaggerfallDungeonRecord(bytes, (int)doors,
            BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(header + RootSerialOffset)),
            BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(header + LocationIdOffset)), name, count, blocks,
            nonZero, DaggerfallDungeonRecordLayout.Retail, DungeonHeaderBytes, Slots, 0);
        reason = null;
        return true;
    }

    /// <summary>
    ///     Carries a 1995 demo's MAPDITEM dungeon (<see cref="Daggerfall1995Dungeon" />) into the retail record so the
    ///     retail pipeline places it: <see cref="Bytes" /> the record's own bytes (its door count to its last block; X
    ///     at header +7 and Z at +15 sit where retail's do), <see cref="Name" /> FALL.EXE's
    ///     (<see cref="Daggerfall1995RegionTables.DungeonName" />), <see cref="RootSerial" /> the header's u32 at +31,
    ///     <see cref="LocationId" /> its u16 at +33, and each block the cell (x, -z) with its letter index kept as
    ///     stored: for N, W, L and B the "NWLAB" index equals the <see cref="DaggerfallDungeonBlockName.Letters" />
    ///     index, so <see cref="DaggerfallDungeonBlockName.Resolve(DaggerfallDungeonBlock)" /> writes exactly the 1995
    ///     name. The z is negated because FALL.EXE 1995 offsets a block by +2,048 x and -2,048 z (its object parser,
    ///     0x64F8F, and the quarters at 0x64C92..0x64CF3; 1995-11-9 0x650C9 and 0x6555A the same) where retail adds
    ///     +2,048 z, so the retail cell (x, -z) puts every object where the 1995 program puts it relative to the
    ///     dungeon's origin.
    /// </summary>
    /// <param name="dungeon">The 1995 dungeon.</param>
    /// <param name="record">The record, or null.</param>
    /// <param name="reason">
    ///     Why the dungeon cannot be carried, or null: an A block (letter index 3, where the retail letters hold S), a
    ///     letter index of 5 to 7, a block at stored z -128 (no negation in a signed byte), or a block whose 1995 name
    ///     the retail namer would not write.
    /// </param>
    /// <returns>True for a record.</returns>
    public static bool TryFromDemo1995(Daggerfall1995Dungeon dungeon,
        [NotNullWhen(true)] out DaggerfallDungeonRecord? record, [NotNullWhen(false)] out string? reason)
    {
        ArgumentNullException.ThrowIfNull(dungeon);
        record = null;
        var culture = CultureInfo.InvariantCulture;
        var blocks = new DaggerfallDungeonBlock[dungeon.Blocks.Count];
        for (var k = 0; k < blocks.Length; k++)
        {
            var stored = dungeon.Blocks[k];
            var index = stored.LetterIndex;
            if (index >= Daggerfall1995RegionTables.RdbLetters.Length)
            {
                reason = string.Create(culture,
                    $"slot {k} names letter index {index}, past FALL.EXE 1995's five letters " +
                    $"{Daggerfall1995RegionTables.RdbLetters}");
                return false;
            }

            if (Daggerfall1995RegionTables.RdbLetters[index] != DaggerfallDungeonBlockName.Letters[index])
            {
                reason = string.Create(culture,
                    $"slot {k} is an {Daggerfall1995RegionTables.RdbLetters[index]} block (letter index {index}), " +
                    $"which the retail letters {DaggerfallDungeonBlockName.Letters} name " +
                    $"{DaggerfallDungeonBlockName.Letters[index]}");
                return false;
            }

            if (stored.Z == sbyte.MinValue)
            {
                reason = string.Create(culture,
                    $"slot {k} sits at stored z -128, whose retail cell (x, 128) a signed byte cannot hold");
                return false;
            }

            var block = new DaggerfallDungeonBlock(stored.X, (sbyte)-stored.Z, (ushort)stored.Number, (byte)index,
                stored.StartFlag);
            var retailName = DaggerfallDungeonBlockName.Resolve(block);
            if (!string.Equals(retailName, stored.Name.Name, StringComparison.Ordinal))
            {
                reason = string.Create(culture,
                    $"slot {k}'s 1995 name {stored.Name.Name ?? "(none)"} is not the retail namer's " +
                    $"{retailName ?? "(none)"}");
                return false;
            }

            blocks[k] = block;
        }

        record = new DaggerfallDungeonRecord(dungeon.RecordBytes.ToArray(), dungeon.DoorCount, dungeon.Header.Serial,
            dungeon.Header.LocationId, Daggerfall1995RegionTables.DungeonName, blocks.Length, blocks, 0,
            DaggerfallDungeonRecordLayout.Demo1995, Daggerfall1995RegionTables.DungeonHeaderBytes, blocks.Length,
            dungeon.RecordOffset);
        reason = null;
        return true;
    }

    /// <summary>A NUL-terminated name of printable Latin-1 text, read to its first NUL, or null when empty or not text.</summary>
    private static string? ReadName(ReadOnlySpan<byte> raw)
    {
        var end = raw.IndexOf((byte)0);
        var text = end < 0 ? raw : raw[..end];
        if (text.IsEmpty)
        {
            return null;
        }

        foreach (var value in text)
        {
            if (value is < 0x20 or 0x7F)
            {
                return null;
            }
        }

        return Encoding.Latin1.GetString(text);
    }
}
