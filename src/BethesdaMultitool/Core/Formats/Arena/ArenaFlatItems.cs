namespace BethesdaMultitool.Core.Formats.Arena;

/// <summary>
///     The ITEM table of one .INF as the game holds it: DGROUP:C934, 96 bytes initialized to 0xFF, where a <c>*ITEM n</c>
///     line of @FLATS stores the index of the flat that follows it (0000:ED15..ED2A: ITEM[n] = the flat count so far).
///     The level loader converts the MAP1 flats ITEM[32..81] names into entities (25CA:0200) and the FLOR item deletion
///     compares FLOR low bytes with ITEM[32..95] (0000:47D7); both scan the bytes with <c>repne scasb</c>, so an unset
///     entry (0xFF) matches a low byte of 0xFF.
/// </summary>
/// <remarks>
///     <para>
///         Built from BMT's own @FLATS parse (<see cref="ArenaInfFlat.ItemId" />, one decode path): the entry of id n is the
///         index of the last flat that carries id n. Measured 2026-10-09 against the game's own loop emulated on all 93
///         retail .INF files (verifier receipt <c>c2_inf_v107.json</c>): the table is identical on 92 of 93 and every flat
///         count on 93 of 93. The one difference is CRYSTAL3.INF ITEM[56]: the game's tokenizer reads the line
///         <c>Mage', 0</c> as the name <c>Mage',</c> plus a one-character token whose blind two-byte skip runs over the line
///         end, so the next line <c>*ITEM 56</c> is swallowed as modifiers and ITEM[56] stays unset, where BMT's line parser
///         gives it flat 48. No retail CRYSTAL3 level places flat 48, so no drawn or marked flat changes; the scene reports
///         the case (a flat name holding whitespace) instead of reproducing the tokenizer.
///     </para>
///     <para>
///         An id of 96 or more is not kept: the game writes it past the table (no bounds check), into memory this
///         document does not model; no retail .INF declares one.
///     </para>
/// </remarks>
internal sealed class ArenaFlatItems
{
    /// <summary>The table's size: ITEM[0..95].</summary>
    public const int TableSize = 96;

    /// <summary>The value of an id no <c>*ITEM</c> line set.</summary>
    public const byte Unset = 0xFF;

    private readonly byte[] _entries;

    private ArenaFlatItems(byte[] entries)
    {
        _entries = entries;
    }

    /// <summary>A table with every entry unset (a level without an .INF).</summary>
    public static ArenaFlatItems Empty { get; } = new(Filled());

    /// <summary>The 96 entries, ITEM[0] first.</summary>
    public ReadOnlySpan<byte> Entries => _entries;

    /// <summary>Builds the table from a parsed .INF (see the type remarks).</summary>
    /// <param name="inf">The .INF, or null for a level without one.</param>
    /// <returns>The table.</returns>
    public static ArenaFlatItems FromInf(ArenaInfFile? inf)
    {
        if (inf is null)
        {
            return Empty;
        }

        var entries = Filled();
        for (var index = 0; index < inf.Flats.Count; index++)
        {
            if (inf.Flats[index].ItemId is { } id && id is >= 0 and < TableSize)
            {
                // ED2A stores the byte flat counter A86C.
                entries[id] = (byte)index;
            }
        }

        return new ArenaFlatItems(entries);
    }

    /// <summary>Builds a table from explicit entries (96 bytes, 0xFF unset).</summary>
    /// <param name="entries">The entries.</param>
    /// <returns>The table.</returns>
    /// <exception cref="ArgumentException">The entries are not 96 bytes.</exception>
    public static ArenaFlatItems FromEntries(ReadOnlySpan<byte> entries)
    {
        if (entries.Length != TableSize)
        {
            throw new ArgumentException("An ITEM table holds 96 entries.", nameof(entries));
        }

        return new ArenaFlatItems(entries.ToArray());
    }

    /// <summary>Whether the level loader converts a MAP1 flat with this low byte into an entity: one of ITEM[32..81].</summary>
    /// <param name="lowByte">The MAP1 word's low byte.</param>
    /// <returns>True for an entity.</returns>
    public bool IsEntityByte(int lowByte)
    {
        return Contains(ArenaFlatRules.EntityItemFirst, ArenaFlatRules.EntityItemLast, lowByte);
    }

    /// <summary>Whether the FLOR item deletion zeroes a FLOR low byte n: n itself is one of ITEM[32..95].</summary>
    /// <param name="lowByte">The FLOR word's low byte (not 0).</param>
    /// <returns>True when the flat is deleted.</returns>
    public bool DeletesFloorByte(int lowByte)
    {
        return Contains(ArenaFlatRules.FloorDeletionItemFirst, ArenaFlatRules.FloorDeletionItemLast, lowByte);
    }

    /// <summary>The ids whose entry is a byte, in id order.</summary>
    /// <param name="value">The byte (a flat index or a FLOR low byte).</param>
    /// <param name="first">The first id searched.</param>
    /// <param name="last">The last id searched.</param>
    /// <returns>The ids.</returns>
    public IReadOnlyList<int> IdsOf(int value, int first = 0, int last = TableSize - 1)
    {
        var ids = new List<int>();
        for (var id = Math.Max(0, first); id <= Math.Min(last, TableSize - 1); id++)
        {
            if (_entries[id] == (byte)value)
            {
                ids.Add(id);
            }
        }

        return ids;
    }

    private bool Contains(int first, int last, int value)
    {
        return (uint)value <= byte.MaxValue && _entries.AsSpan(first, last - first + 1).Contains((byte)value);
    }

    private static byte[] Filled()
    {
        var entries = new byte[TableSize];
        Array.Fill(entries, Unset);
        return entries;
    }
}
