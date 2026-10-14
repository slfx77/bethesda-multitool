using System.Buffers.Binary;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>One animation set of an actor record, as the file stores it.</summary>
/// <param name="Index">The set's index (its position in the walk).</param>
/// <param name="Stance">The u32 stance id the set answers (0x00180240 maps stance ids to sets).</param>
/// <param name="Offset">The file offset of the stance word (set 0: <c>+0x218</c>).</param>
/// <param name="Slots">The 68 slot tags (type 4, .anm; 0 = empty), slot 0 at <see cref="Offset" /> + 4.</param>
/// <param name="ExtraCount">The count c of 16-byte entries after the slots (not decoded).</param>
internal sealed record BosActorAnimationSet(int Index, uint Stance, int Offset, IReadOnlyList<uint> Slots, int ExtraCount);

/// <summary>
///     The animation sets of a class-0 (actor) record of a level <c>.DDF</c> (TestOutput/bos-anm-re-20261013 section 3.1,
///     the verifier's section 4, binding), walked in the FILE layout, which is not the memory layout.
/// </summary>
/// <remarks>
///     <para>
///         Read [C: the loaders 0x0012F288 and 0x00130160]: the file's first 0xB8 + 0x160 = 0x218 bytes are copied
///         verbatim; then, per set (count at <c>+0x160</c>): a u32 stance id into memory <c>+0x214 + 0x11C k</c>, 68 u32
///         slot tags (0x110 bytes) into <c>+0x218 + 0x11C k</c>, a u32 count c, and c x 16 bytes into a buffer whose pointer
///         the set keeps. So set 0's slot 0 is FILE <c>+0x21C</c> (0x001803C8 reads memory <c>+0x218 + 0x11C set +
///         4 slot</c>) and set k + 1 starts 0x118 + 16c after set k. After the sets come three tables counted at
///         <c>+0x1FC</c>, <c>+0x204</c> and <c>+0x20C</c>, 8 bytes per entry. 0x0012F878 resolves the 68 slots as type 4.
///     </para>
///     <para>
///         ⚑ Measured: the walk ends exactly at the record's end on 376 of 376 distinct placed PS2 actor records and
///         363 of 363 Xbox; set 0's slot 0 read at <c>+0x21C</c> parses as an .anm on 376 of 376, while S9b's exploratory
///         <c>+0x218</c> (the stance word) does on 0. ⛔ The memory stride read off the file (set k at
///         <c>+0x214 + 0x11C k</c>) ends at the record end on 221 of 376 (a tiling check, which only the slot-0 parse
///         discriminates). All 10,923 PS2 slot tags parse as .anm in the level clump; on the Xbox 10,682 of 10,684 (the
///         two misses: NPC_armpit slot 55, 77EC6684, in BAR and t_gaz).
///     </para>
///     <para>
///         The stance map (0x00180240, run for a record whose <c>+0x08</c> carries 0x200): eight signed bytes start at
///         -1; for every set in order, map[stance id] = the set's index, so the LAST set with a stance id wins and an
///         unanswered stance reads -1 (the game would then read "set -1"). ⚠ The store is not bounded: a stance id of 8 or
///         more writes past the eight bytes; no retail set carries one (ids 0..7), and this map ignores it
///         (<see cref="FindStancesOutsideMap" />).
///     </para>
/// </remarks>
internal sealed class BosActorAnimationSets
{
    /// <summary>Offset of the i32 set count.</summary>
    public const int SetCountOffset = 0x160;

    /// <summary>The file offset of set 0's stance word (the end of the verbatim copy).</summary>
    public const int FirstSetOffset = 0x218;

    /// <summary>Slot tags per set.</summary>
    public const int SlotsPerSet = 68;

    /// <summary>Bytes of a set before its extras: stance, 68 slots, count.</summary>
    public const int SetFixedLength = 4 + 4 * SlotsPerSet + 4;

    /// <summary>Bytes per extra entry.</summary>
    public const int ExtraEntryLength = 16;

    /// <summary>Bytes per entry of the three trailing tables.</summary>
    public const int TableEntryLength = 8;

    /// <summary>Entries of the stance map (0x00180240: eight signed bytes from <c>+0x1C4</c> of the skeleton).</summary>
    public const int StanceMapLength = 8;

    /// <summary>The memory stride of a set (stance, 68 slots, count, extras pointer), the rival file reading.</summary>
    public const int MemorySetStride = 0x11C;

    /// <summary>Offsets of the three i32 table counts (8 bytes per entry, after the sets).</summary>
    public static IReadOnlyList<int> TableCountOffsets { get; } = [0x1FC, 0x204, 0x20C];

    private BosActorAnimationSets(IReadOnlyList<BosActorAnimationSet> sets, IReadOnlyList<int> tableCounts, int end)
    {
        Sets = sets;
        TableCounts = tableCounts;
        End = end;
    }

    /// <summary>The sets, in file order.</summary>
    public IReadOnlyList<BosActorAnimationSet> Sets { get; }

    /// <summary>The three trailing tables' entry counts (<c>+0x1FC</c>, <c>+0x204</c>, <c>+0x20C</c>).</summary>
    public IReadOnlyList<int> TableCounts { get; }

    /// <summary>Where the walk ends: the record's length on every record that reads.</summary>
    public int End { get; }

    /// <summary>The indices of sets whose stance id is 8 or more (the map leaves them out; none on retail).</summary>
    /// <returns>The set indices, in set order.</returns>
    public IReadOnlyList<int> FindStancesOutsideMap() =>
        Sets.Where(static set => set.Stance >= StanceMapLength).Select(static set => set.Index).ToArray();

    /// <summary>
    ///     Walks the sets of an actor record (see the type remarks): the set count, each set's 0x118 bytes plus its
    ///     extras, then the three tables; refused unless the walk ends exactly at the record's end.
    /// </summary>
    /// <param name="record">The record's payload.</param>
    /// <param name="sets">The sets, on success.</param>
    /// <param name="error">Why not.</param>
    /// <returns>True when the walk reads.</returns>
    public static bool TryRead(ReadOnlySpan<byte> record, out BosActorAnimationSets sets, out string error)
    {
        var culture = CultureInfo.InvariantCulture;
        sets = null!;
        if (record.Length < FirstSetOffset)
        {
            error = string.Create(culture,
                $"the {record.Length}-byte record ends before the first animation set at +0x{FirstSetOffset:X}");
            return false;
        }

        var count = BinaryPrimitives.ReadInt32LittleEndian(record[SetCountOffset..]);
        if (count < 0)
        {
            error = string.Create(culture, $"the set count {count} at +0x{SetCountOffset:X} is negative");
            return false;
        }

        var list = new List<BosActorAnimationSet>();
        long at = FirstSetOffset;
        for (var k = 0; k < count; k++)
        {
            if (at + SetFixedLength > record.Length)
            {
                error = string.Create(culture,
                    $"set {k} of {count} at {at} runs past the {record.Length}-byte record");
                return false;
            }

            var start = (int)at;
            var slots = new uint[SlotsPerSet];
            for (var s = 0; s < SlotsPerSet; s++)
            {
                slots[s] = BinaryPrimitives.ReadUInt32LittleEndian(record[(start + 4 + 4 * s)..]);
            }

            var extras = BinaryPrimitives.ReadInt32LittleEndian(record[(start + SetFixedLength - 4)..]);
            if (extras < 0 || at + SetFixedLength + (long)ExtraEntryLength * extras > record.Length)
            {
                error = string.Create(culture,
                    $"set {k}'s {extras} extra entries do not fit the {record.Length}-byte record");
                return false;
            }

            list.Add(new BosActorAnimationSet(k, BinaryPrimitives.ReadUInt32LittleEndian(record[start..]), start, slots,
                extras));
            at += SetFixedLength + (long)ExtraEntryLength * extras;
        }

        var tables = new int[TableCountOffsets.Count];
        for (var t = 0; t < tables.Length; t++)
        {
            tables[t] = BinaryPrimitives.ReadInt32LittleEndian(record[TableCountOffsets[t]..]);
            if (tables[t] < 0)
            {
                error = string.Create(culture,
                    $"the table count {tables[t]} at +0x{TableCountOffsets[t]:X} is negative");
                return false;
            }

            at += (long)TableEntryLength * tables[t];
        }

        if (at != record.Length)
        {
            error = string.Create(culture,
                $"the walk of {count} set(s) and the three tables ends at {at}, not at the record's end {record.Length}");
            return false;
        }

        sets = new BosActorAnimationSets(list, tables, (int)at);
        error = string.Empty;
        return true;
    }

    /// <summary>The stance map as 0x00180240 builds it (see the type remarks): -1 for an unanswered stance.</summary>
    /// <returns>Eight set indices.</returns>
    public int[] StanceMap()
    {
        var map = Enumerable.Repeat(-1, StanceMapLength).ToArray();
        foreach (var set in Sets)
        {
            if (set.Stance < StanceMapLength)
            {
                map[set.Stance] = set.Index;
            }
        }

        return map;
    }

    /// <summary>
    ///     The set a stance plays from (0x001803C8 reads the map at the actor's signed stance byte), or -1 when the stance
    ///     has no set or lies outside the map's eight entries.
    /// </summary>
    /// <param name="stance">The stance (the stance weapon record's signed byte at <c>+0x100</c>, else 0).</param>
    /// <returns>The set index, or -1.</returns>
    public int SetFor(int stance)
    {
        return stance is >= 0 and < StanceMapLength ? StanceMap()[stance] : -1;
    }
}
