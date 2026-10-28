namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>What one entry of the deferred blend table 0x2E38B0 does to the frame buffer.</summary>
internal enum OblivionPspTableBlend
{
    /// <summary>Sets no blend: the previously flushed item's SRC / DEST stands (re-blend-2).</summary>
    Inherited,

    /// <summary>SRCALPHA / INVSRCALPHA: an alpha blend.</summary>
    Alpha,

    /// <summary>ALPHA(ADD, SRC_ALPHA, FIX) with DFIX 0xFFFFFF: out = src x As + dst, an additive glow.</summary>
    Additive,

    /// <summary>ALPHA(REVERSE_SUBTRACT, SRC_ALPHA, FIX): out = dst - src x As (the June 2006 build's entry 3 only).</summary>
    Subtractive,

    /// <summary>ONE / ZERO with CULLBACK: opaque.</summary>
    Opaque,

    /// <summary>Entry 6's two-pass fade (its fade branch is not reached in the emulation; Open).</summary>
    Fade
}

/// <summary>
///     The rule that turns a deferred (or in-place-table) atomic's blend table entry into what the game's flush draws, per
///     build family: the standard compile (2006-11-21, 2007-1-11, 2007-1-31, 2007-2-1, 2007-4-27, and a pack the persistent
///     stream table does not recognize) and the June 2006 compile (2006-6-9).
/// </summary>
/// <remarks>
///     <para>
///         <b>Standard</b> (psp-zone-export, investigator re-blend/REPORT.txt and binding verifier verify/VERDICT.txt; the
///         2007-1-31 EBOOT's addresses; the driver state needs PSP type-A relocation against segment 1, so its words sit at
///         0x34F670, not the unrelocated 0x4C338, V-1). The table holds 7 entries, then 0xFFFFFFFF, and a b outside 0..6
///         reads entry 0 (re-blend-1). Entry 0 (0x1586AC) only draws: it inherits the previous blend (re-blend-2, Read and
///         Emulated). Entry 1 (0x1586C8): SRCALPHA / INVSRCALPHA (re-blend-3). Entry 2 (0x158724): SRCBLEND 5, DESTBLEND 2,
///         which the GU emitter 0x22634C lowers through its factor table 0x2EB000 and fix table 0x2EB030 to
///         ALPHA(ADD, SRC_ALPHA, FIX) with DFIX 0xFFFFFF (re-blend-4, Read and Emulated: ONE / ONE is refuted by the
///         source nibble 2, a plain alpha blend by DESTBLEND 2). Entry 3 (0x158780): entry 2, then 0x227050(4, 0), which
///         stores the blend EQUATION word (driver +0x14C, 0x34F7BC) back to ADD with no dirty bit and no GE word, so it shows
///         only at the next blend change (re-blend-5, -6, -8). Entry 4 (0x1587E8): CULLBACK and ONE / ZERO. Entry 5
///         (0x158858): DFIX 0xFFFFFF and ALPHA(ADD, SRC_ALPHA, FIX) for its draw (re-blend-9, emulated from the harness
///         state only; whether it draws ADD over an equation a subtractive particle left is not emulated). Entry 6
///         (0x1588C0): a two-pass fade whose fade branch was not reached (Open). Retail atomics use entries 0 to 3 only
///         (re-blend-14). In 2006-11-21, 2007-1-11 and 2007-2-1 entries 0 to 5 are masked-identical to 2007-1-31's
///         (re-blend-15, Read); in 2007-4-27 only entries 1, 2 and 3 were read (they set the same render states, and its
///         entry 3 calls 0x2A731C(4, 0), whose option 4 also sets dirty 0x200, V-3), so its entries 0, 4, 5 and 6 are
///         Assumed to be the standard ones (2007-4-27 holds 95 b = 0 atomics, none through 4 to 6).
///     </para>
///     <para>
///         <b>June 2006</b> (2006-6-9, another compile; re-blend-16, Read): entry 0 sets ALPHA(ADD, SRC_ALPHA,
///         INV_SRC_ALPHA) itself (0x138270), entry 2 is ADD SRC_ALPHA / FIX (0x1383E0), entry 3 is REVERSE_SUBTRACT
///         (dst - src x As, 0x138434) and leaves 2 at +0x14C; entries 1, 4, 5 and 6 were not read separately and keep the
///         standard reading (1 Alpha, 4 Opaque) or today's alpha blend (5, 6). Retail 2006-6-9 has no table-3 atomic and
///         its table-0 atomics lower to the same alpha blend either way, so this column changes only diagnostics and native
///         rows on retail, never a drawn material (review R-23).
///     </para>
///     <para>
///         The family is decided by the pack's persistent-stream row (<see cref="OblivionPspPersistentStreamTable" />,
///         which recognizes a pack by its directory SHA-256): the row "2006-6-9" selects June 2006, every other row and an
///         unrecognized pack (no row) the standard column (Assumed for an unrecognized pack).
///     </para>
/// </remarks>
internal sealed class OblivionPspBlendTableRules
{
    /// <summary>The persistent-stream row that names the June 2006 build.</summary>
    public const string June2006Build = "2006-6-9";

    private readonly OblivionPspTableBlend[] _entries;

    private OblivionPspBlendTableRules(string family, OblivionPspTableBlend[] entries)
    {
        Family = family;
        _entries = entries;
    }

    /// <summary>
    ///     The standard compile's table: 0 inherited, 1 alpha, 2 and 3 additive, 4 opaque, 5 additive, 6 the fade.
    /// </summary>
    public static OblivionPspBlendTableRules Standard { get; } = new("standard",
    [
        OblivionPspTableBlend.Inherited, OblivionPspTableBlend.Alpha, OblivionPspTableBlend.Additive,
        OblivionPspTableBlend.Additive, OblivionPspTableBlend.Opaque, OblivionPspTableBlend.Additive,
        OblivionPspTableBlend.Fade
    ]);

    /// <summary>
    ///     The June 2006 compile's table: 0 alpha (set explicitly), 1 alpha, 2 additive, 3 subtractive, 4 opaque, 5 and 6
    ///     alpha (not read).
    /// </summary>
    public static OblivionPspBlendTableRules June2006 { get; } = new("2006-6-9",
    [
        OblivionPspTableBlend.Alpha, OblivionPspTableBlend.Alpha, OblivionPspTableBlend.Additive,
        OblivionPspTableBlend.Subtractive, OblivionPspTableBlend.Opaque, OblivionPspTableBlend.Alpha,
        OblivionPspTableBlend.Alpha
    ]);

    /// <summary>The family's name: <c>standard</c> or <c>2006-6-9</c>.</summary>
    public string Family { get; }

    /// <summary>The rule of a pack: June 2006 for its row, the standard rule for any other row or none.</summary>
    /// <param name="list">The pack's persistent-stream row, or null for a pack the table does not recognize.</param>
    /// <returns>The rule.</returns>
    public static OblivionPspBlendTableRules For(OblivionPspPersistentStreamList? list)
    {
        return string.Equals(list?.Build, June2006Build, StringComparison.Ordinal) ? June2006 : Standard;
    }

    /// <summary>What a table entry draws; an index outside 0..6 reads entry 0 (re-blend-1).</summary>
    /// <param name="table">The table entry.</param>
    /// <returns>What the entry draws.</returns>
    public OblivionPspTableBlend Blend(int table)
    {
        return _entries[OblivionPspAtomicDrawClass.Table(table)];
    }

    /// <summary>
    ///     What an atomic's table entry draws, or null when the atomic does not take its blend from the table: in place,
    ///     the default callback, an emitter, and an in-place-table atomic through entry 0, which keeps the world pass's
    ///     state and so the world's alpha classes (review R-7).
    /// </summary>
    /// <param name="draw">The atomic's draw class.</param>
    /// <returns>What the flush (or the in-place callback 0x157F8C) draws, or null.</returns>
    public OblivionPspTableBlend? Of(OblivionPspAtomicDrawClass draw)
    {
        if (draw.BlendTable is not { } table)
        {
            return null;
        }

        return draw.Kind switch
        {
            OblivionPspAtomicDrawKind.Deferred => Blend(table),
            OblivionPspAtomicDrawKind.InPlaceTable when table != OblivionPspAtomicDrawClass.InheritedTable => Blend(table),
            _ => null
        };
    }

    /// <summary>Whether the game draws the atomic additively (SRCALPHA / ONE): the population the views draw Additive.</summary>
    /// <param name="draw">The atomic's draw class.</param>
    /// <returns>True for an additive table entry.</returns>
    public bool IsAdditive(OblivionPspAtomicDrawClass draw)
    {
        return Of(draw) == OblivionPspTableBlend.Additive;
    }

    /// <summary>Whether the game subtracts the atomic from the frame (the June 2006 build's entry 3).</summary>
    /// <param name="draw">The atomic's draw class.</param>
    /// <returns>True for a subtractive table entry.</returns>
    public bool IsSubtractive(OblivionPspAtomicDrawClass draw)
    {
        return Of(draw) == OblivionPspTableBlend.Subtractive;
    }

    /// <summary>
    ///     Whether a deferred atomic draws with the blend the previously flushed item left (entry 0 of the standard
    ///     compile; never in June 2006, whose entry 0 sets its own).
    /// </summary>
    /// <param name="draw">The atomic's draw class.</param>
    /// <returns>True for an inherited flush blend.</returns>
    public bool InheritsFlushBlend(OblivionPspAtomicDrawClass draw)
    {
        return draw.Kind == OblivionPspAtomicDrawKind.Deferred && Of(draw) == OblivionPspTableBlend.Inherited;
    }
}
