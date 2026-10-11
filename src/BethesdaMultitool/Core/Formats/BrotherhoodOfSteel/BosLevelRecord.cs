using System.Buffers.Binary;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>One of the ten asset slots of a <see cref="BosLevelRecord" />.</summary>
/// <param name="Index">Slot number, 0 to 9.</param>
/// <param name="Offset">Byte offset of the slot inside the record (<c>+0x30</c> + 4 x index).</param>
/// <param name="Type">
///     The class-8 type table entry for the slot (<see cref="BosLevelRecord.SlotTypes" />): 5 world, 6 placement
///     list, 7 script, 2 texture, -1 voice directory, 9 never looked up.
/// </param>
/// <param name="Tag">The stored value: an asset hash for every looked-up type, a raw value for type 9.</param>
internal readonly record struct BosLevelSlot(int Index, int Offset, int Type, uint Tag)
{
    /// <summary>
    ///     False for type 9: the engine never looks those slots up and keeps the raw stored value (spec 2.2 [corr]).
    ///     Types 6 and -1 ARE looked up; they merely get no fix-up.
    /// </summary>
    public bool IsLookedUp => Type != BosLevelRecord.NeverLookedUpType;

    /// <summary>True when the slot stores zero, which no lookup is made for.</summary>
    public bool IsEmpty => Tag == 0;
}

/// <summary>A resident clump a slot is searched in: its tree path and its parsed header and table.</summary>
/// <param name="Path">The path the clump was opened from, for messages and for reading a section later.</param>
/// <param name="Clump">The clump, opened with <see cref="BosClumpFile.TryOpen" /> or parsed from bytes.</param>
internal sealed record BosResidentClump(string Path, BosClumpFile Clump);

/// <summary>Where one slot's tag was found among the resident clumps.</summary>
/// <param name="Slot">The slot.</param>
/// <param name="ClumpPath">The first resident clump in load order holding the tag, or null.</param>
/// <param name="Section">That clump's section for the tag; default when <paramref name="ClumpPath" /> is null.</param>
/// <param name="Homes">
///     How many of the searched clumps hold the tag. 0 or 1 on every retail level of both discs; more than one is
///     reported rather than refused, because the first in load order is still the one the search returns.
/// </param>
internal readonly record struct BosLevelSlotResolution(BosLevelSlot Slot, string? ClumpPath, BosClumpSection Section,
    int Homes)
{
    /// <summary>True when a looked-up, non-empty slot named a section.</summary>
    public bool IsResolved => ClumpPath is not null;
}

/// <summary>
///     The level record of Fallout: Brotherhood of Steel: the one class-8 record of a level's <c>.DDF</c>
///     (docs/formats/bos-level-worlds.md section 2). The engine name-hashes the level's long name and finds this record
///     by it (spec 1.5).
///     <para>
///         ⚑ Layout used here, each part as the spec states it: <c>480 + 4N</c> bytes with N at <c>+0x138</c> and N
///         trailing name hashes from <c>+480</c> (spec 2.1 [C][M]; measured here: 54 of 54 records on each disc are
///         exactly that long, and all 198 tail entries over the 36 tailed levels name a class-2 or class-3 record of the
///         same <c>.DDF</c>); ten asset slots at <c>+0x30..+0x54</c> typed by the class-8 table
///         <c>5, 6, 2, 7, -1, 9, 9, 2, 2, 2</c> (spec 2.2 [C]); the water-simulation buffer count at <c>+0xBC</c>
///         (spec 2.3 [C]).
///     </para>
///     <para>
///         ⚠ Kept RAW, as the plan's ground rule 2 asks: <c>+0xC0..+0xFB</c> (<see cref="WaterAndLight" />: the
///         directional-light colour bytes at <c>+0xC0..+0xC2</c>, the water parameters at <c>+0xC4..+0xF4</c>, whose
///         tint fields are settled only for the Xbox, and the fall height at <c>+0xF8</c>, whose type the spec does not
///         state); the sound tags at <c>+0x190..+0x1D0</c> (<see cref="SoundTags" />, both ends read as inclusive dword
///         offsets, 17 tags); the tail list, whose purpose is not established [U]; and every other byte of the fixed
///         part through <see cref="Fixed" />. <c>+0x13C..+0x13F</c> is a runtime pointer slot (the one place ALL.DDF's
///         copy differs).
///     </para>
/// </summary>
internal sealed class BosLevelRecord
{
    /// <summary>The DDF class code of a level record.</summary>
    public const uint LevelClass = 8;

    /// <summary>Bytes before the tail list.</summary>
    public const int FixedLength = 480;

    /// <summary>Offset of slot 0.</summary>
    public const int SlotTableOffset = 0x30;

    /// <summary>Asset slots.</summary>
    public const int SlotCount = 10;

    /// <summary>Offset of N, the tail list's entry count.</summary>
    public const int TailCountOffset = 0x138;

    /// <summary>Offset of the water-simulation buffer count (0x12B0 bytes each, spec 2.3).</summary>
    public const int WaterBufferCountOffset = 0xBC;

    /// <summary>Start of the raw light and water block.</summary>
    public const int WaterAndLightOffset = 0xC0;

    /// <summary>Bytes in the raw light and water block, <c>+0xC0</c> through the fall-height dword at <c>+0xF8</c>.</summary>
    public const int WaterAndLightLength = 0x3C;

    /// <summary>Offset of the first sound tag.</summary>
    public const int SoundTagsOffset = 0x190;

    /// <summary>Sound-tag dwords from <c>+0x190</c> to <c>+0x1D0</c> inclusive.</summary>
    public const int SoundTagCount = 17;

    /// <summary>Slot type the engine never looks up.</summary>
    public const int NeverLookedUpType = 9;

    /// <summary>Slot 0, type 5: the world section, in <c>&lt;code&gt;.CLP</c> on every retail level.</summary>
    public const int WorldSlot = 0;

    /// <summary>Slot 1, type 6: the placement list.</summary>
    public const int PlacementSlot = 1;

    /// <summary>Slot 3, type 7: the level script.</summary>
    public const int ScriptSlot = 3;

    /// <summary>Slot 4, type -1: the voice directory.</summary>
    public const int VoiceDirectorySlot = 4;

    /// <summary>Slot 7, type 2: the 64 x 64 water texture.</summary>
    public const int WaterTextureSlot = 7;

    private static readonly int[] SlotTypeTable = [5, 6, 2, 7, -1, 9, 9, 2, 2, 2];

    private BosLevelRecord(uint key, byte[] fixedPart, IReadOnlyList<BosLevelSlot> slots, IReadOnlyList<uint> tail,
        IReadOnlyList<uint> soundTags)
    {
        Key = key;
        Fixed = fixedPart;
        Slots = slots;
        Tail = tail;
        SoundTags = soundTags;
    }

    /// <summary>The class-8 type table (PS2 VA <c>0x201308</c>, Xbox VA <c>0x000E5BB4</c>), indexed by slot.</summary>
    public static IReadOnlyList<int> SlotTypes => SlotTypeTable;

    /// <summary>The record's key (its echo at <c>+4</c>): the name hash of the level's long name.</summary>
    public uint Key { get; }

    /// <summary>The 480-byte fixed part, raw.</summary>
    public ReadOnlyMemory<byte> Fixed { get; }

    /// <summary>Record length: 480 + 4 x <see cref="Tail" /> count.</summary>
    public int Length => FixedLength + 4 * Tail.Count;

    /// <summary>The ten asset slots, in slot order.</summary>
    public IReadOnlyList<BosLevelSlot> Slots { get; }

    /// <summary>The N trailing name hashes (purpose not established, spec 2.1 [U]); empty on 18 of 54 levels.</summary>
    public IReadOnlyList<uint> Tail { get; }

    /// <summary>The u32 at <c>+0xBC</c>: water-simulation buffers to allocate (0 on 26 of 54 PS2 levels).</summary>
    public uint WaterBufferCount => BinaryPrimitives.ReadUInt32LittleEndian(Fixed.Span[WaterBufferCountOffset..]);

    /// <summary><c>+0xC0..+0xFB</c>, raw (see the class remarks for what the spec says each part is).</summary>
    public ReadOnlyMemory<byte> WaterAndLight => Fixed.Slice(WaterAndLightOffset, WaterAndLightLength);

    /// <summary>The 17 dwords at <c>+0x190..+0x1D0</c>, raw.</summary>
    public IReadOnlyList<uint> SoundTags { get; }

    /// <summary>Parses a class-8 payload, throwing <see cref="InvalidDataException" /> when it does not fit.</summary>
    public static BosLevelRecord Parse(ReadOnlySpan<byte> payload, string name)
    {
        if (!TryParse(payload, name, out var record, out var error))
        {
            throw new InvalidDataException(error);
        }

        return record;
    }

    /// <summary>
    ///     Parses a class-8 payload (the bytes <see cref="BosDataFile.Read" /> returns for the record), reporting why
    ///     rather than throwing.
    /// </summary>
    public static bool TryParse(ReadOnlySpan<byte> payload, string name, out BosLevelRecord record, out string error)
    {
        record = null!;
        if (payload.Length < FixedLength)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"{name}: {payload.Length} bytes is shorter than the {FixedLength}-byte level record.");
            return false;
        }

        var type = BinaryPrimitives.ReadUInt32LittleEndian(payload);
        if (type != LevelClass)
        {
            error = string.Create(CultureInfo.InvariantCulture, $"{name}: class {type} is not a level record (class 8).");
            return false;
        }

        // N at +0x138, and the record is exactly 480 + 4N bytes on every retail level of both discs.
        var tailCount = BinaryPrimitives.ReadUInt32LittleEndian(payload[TailCountOffset..]);
        if (FixedLength + 4 * (long)tailCount != payload.Length)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"{name}: the record is {payload.Length} bytes, not 480 + 4 x {tailCount}.");
            return false;
        }

        var slots = new BosLevelSlot[SlotCount];
        for (var i = 0; i < SlotCount; i++)
        {
            var at = SlotTableOffset + 4 * i;
            slots[i] = new BosLevelSlot(i, at, SlotTypeTable[i], BinaryPrimitives.ReadUInt32LittleEndian(payload[at..]));
        }

        var tail = new uint[tailCount];
        for (var i = 0; i < tail.Length; i++)
        {
            tail[i] = BinaryPrimitives.ReadUInt32LittleEndian(payload[(FixedLength + 4 * i)..]);
        }

        var soundTags = new uint[SoundTagCount];
        for (var i = 0; i < soundTags.Length; i++)
        {
            soundTags[i] = BinaryPrimitives.ReadUInt32LittleEndian(payload[(SoundTagsOffset + 4 * i)..]);
        }

        record = new BosLevelRecord(BinaryPrimitives.ReadUInt32LittleEndian(payload[4..]),
            payload[..FixedLength].ToArray(), slots, tail, soundTags);
        error = string.Empty;
        return true;
    }

    /// <summary>
    ///     Searches each looked-up, non-empty slot's tag across <paramref name="residents" />, which the caller orders
    ///     as the engine loads them (spec 1.4), and returns the first clump holding it. Type-9 slots are never searched,
    ///     even when a clump happens to hold a section with that tag.
    /// </summary>
    public IReadOnlyList<BosLevelSlotResolution> ResolveSlots(IReadOnlyList<BosResidentClump> residents)
    {
        ArgumentNullException.ThrowIfNull(residents);
        var resolved = new BosLevelSlotResolution[Slots.Count];
        for (var i = 0; i < Slots.Count; i++)
        {
            resolved[i] = Resolve(Slots[i], residents);
        }

        return resolved;
    }

    /// <summary>One slot's resolution; see <see cref="ResolveSlots" />.</summary>
    public static BosLevelSlotResolution Resolve(BosLevelSlot slot, IReadOnlyList<BosResidentClump> residents)
    {
        ArgumentNullException.ThrowIfNull(residents);
        if (!slot.IsLookedUp || slot.IsEmpty)
        {
            return new BosLevelSlotResolution(slot, null, default, 0);
        }

        string? home = null;
        BosClumpSection found = default;
        var homes = 0;
        foreach (var resident in residents)
        {
            if (!resident.Clump.TryFind(slot.Tag, out var section))
            {
                continue;
            }

            homes++;
            if (home is null)
            {
                home = resident.Path;
                found = section;
            }
        }

        return new BosLevelSlotResolution(slot, home, found, homes);
    }
}
