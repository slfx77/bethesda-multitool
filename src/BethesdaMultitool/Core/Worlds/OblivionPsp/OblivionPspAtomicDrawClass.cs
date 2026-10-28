using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>Which render callback draws a placed atomic (<see cref="OblivionPspAtomicDrawClass" />).</summary>
internal enum OblivionPspAtomicDrawKind
{
    /// <summary>No 0xA06, or b with bit 31 set: the atomic's default callback, in place, inherited cull and blend.</summary>
    DefaultCallback,

    /// <summary>b = 0, not deferred: drawn in the world pass, depth writes on, zone fog on.</summary>
    InPlace,

    /// <summary>
    ///     b = 0 with a deferral reason, or 1 &lt;= b &lt;= 0xFFFF: pushed to the deferred list, drawn after the world.
    /// </summary>
    Deferred,

    /// <summary>0x10000 &lt;= b &lt;= 0x7FFFFFFF: in place through the blend table (unused in retail).</summary>
    InPlaceTable,

    /// <summary>An 0xA07 index of 0 or more: a particle emitter, whose mesh is never drawn.</summary>
    Emitter
}

/// <summary>The cull state a placed atomic draws with.</summary>
internal enum OblivionPspAtomicCull
{
    /// <summary>The state the world pass leaves (Assumed back faces, as the world rule).</summary>
    Inherited,

    /// <summary>CULLNONE: two-sided.</summary>
    None,

    /// <summary>CULLBACK.</summary>
    Back
}

/// <summary>Why a b = 0 atomic is deferred, or that a non-zero b defers it.</summary>
internal enum OblivionPspDeferralReason
{
    /// <summary>Not deferred.</summary>
    None,

    /// <summary>The geometry's 0xA03 word is non-zero (0x1578BC).</summary>
    GeometryDefer,

    /// <summary>A material of the geometry has alpha below 255 (0x1578F0).</summary>
    MaterialAlpha,

    /// <summary>b is 1 to 0xFFFF (0x1580C8: always deferred).</summary>
    BlendWord
}

/// <summary>
///     How Bethesda's atomic plugin 0xA06 draws a placed atomic: the render callback its stream read installs, the cull
///     state, the deferral and the blend table entry.
/// </summary>
/// <remarks>
///     <para>
///         <b>Read and emulated</b> (2007-1-31; placed-objects verifier VERDICT.txt claim 16, correction C3 and section 5.4;
///         the same four-way choice read in 2006-6-9 0x137FFC and 2007-4-27 0x1D765C). The read 0x158438 takes a (+0x20) and
///         b (+0x24): b = 0 and a &lt;= 0 installs 0x157D20, b = 0 and a &gt; 0 installs 0x157EB4 (both defer when the
///         geometry's 0xA03 is non-zero or a material alpha is below 255, else draw in place, CULLBACK at 0x157DB8 left set or
///         CULLNONE at 0x157F48 restored); 1 &lt;= b &lt;= 0xFFFF installs 0x1580C8 (always deferred); b &gt;= 0x10000 with
///         bit 31 clear installs 0x157F8C (in place through the table); b with bit 31 set leaves the default callback (the
///         <c>blez</c> at 0x158504). An 0xA07 index of 0 or more then installs an emitter callback that never reaches the mesh
///         (0x165978: 0x157958 or 0x157950), so it wins.
///     </para>
///     <para>
///         <b>Deferred</b> atomics are flushed after the world pass with depth writes OFF (0x1581A4), fog off, in reverse push
///         order (the sort hook 0x15811C is empty), CULLNONE iff a != 0, through the table 0x2E38B0 by b (b outside 0..6 reads
///         entry 0): 1 SRCALPHA / INVSRCALPHA, 2 SRCALPHA / ONE (additive), 3 SRCALPHA / ONE then 0x227050(4, 0), 4 CULLBACK
///         and ONE / ZERO (opaque), 5 and 6 libgu blends (entry 6 also sets ZWRITEENABLE; both unused in retail); entries 1 to
///         4 set their state and draw without restoring it. What each entry draws, per build family, is
///         <see cref="OblivionPspBlendTableRules" /> (psp-zone-export): entries 2, 3 and 5 emit ALPHA(ADD, SRC_ALPHA, FIX)
///         with DFIX 0xFFFFFF and are drawn with Shared's additive blend; the June 2006 build's entry 0 sets SRCALPHA /
///         INVSRCALPHA itself and its entry 3 subtracts (REVERSE_SUBTRACT).
///     </para>
///     <para>
///         ⚠ <b>Entry 0 sets NO blend</b> (read 2026-10-19 with the verifier's tool: 0x1586AC only calls the draw 0x157AC0,
///         which sets no render state). Per item the flush sets only the cull (0x158210..0x158244), runs the UV update
///         (0x158248) and calls the entry (0x15828C); it saves the blend before its loop (0x158168, 0x15817C), restores it
///         only after (0x158314..0x15838C) and then forces SRCALPHA / INVSRCALPHA (0x158390..0x1583B4). So a table-0 item
///         draws with the SRC / DEST blend the previously flushed item left, an additive one's included, and the first item
///         of a flush with the state the flush began under; which item precedes it follows the frame's push order and
///         cannot be stated statically (<see cref="InheritsFlushBlend" />). VERDICT 5.4's "blend table 0 = inherited
///         SRCALPHA / INVSRCALPHA" can describe that first item only (when the flush begins under the state the previous
///         flush forced).
///     </para>
/// </remarks>
/// <param name="Kind">The callback.</param>
/// <param name="Cull">The cull state.</param>
/// <param name="Reason">Why it is deferred.</param>
/// <param name="BlendTable">The blend table entry (deferred and in-place-table atomics), else null (inherited).</param>
internal readonly record struct OblivionPspAtomicDrawClass(
    OblivionPspAtomicDrawKind Kind,
    OblivionPspAtomicCull Cull,
    OblivionPspDeferralReason Reason,
    int? BlendTable)
{
    /// <summary>The entry that sets no blend (the previously flushed item's stands), also read for b outside 0..6.</summary>
    public const int InheritedTable = 0;

    /// <summary>SRCALPHA / INVSRCALPHA.</summary>
    public const int AlphaTable = 1;

    /// <summary>SRCALPHA / ONE: additive.</summary>
    public const int AdditiveTable = 2;

    /// <summary>SRCALPHA / ONE, then a GU call (0x227050(4, 0)).</summary>
    public const int AdditiveThenGuTable = 3;

    /// <summary>CULLBACK and ONE / ZERO: opaque.</summary>
    public const int OpaqueTable = 4;

    /// <summary>
    ///     DFIX 0xFFFFFF and ALPHA(ADD, SRC_ALPHA, FIX) through the GU for its draw (0x158858; emulated from the harness
    ///     state): additive; no retail atomic uses it.
    /// </summary>
    public const int AdditiveFixTable = 5;

    /// <summary>The two-pass fade (0x1588C0; its fade branch is Open); no retail atomic uses it.</summary>
    public const int FadeTable = 6;

    /// <summary>The highest table entry.</summary>
    public const int HighestTable = 6;

    /// <summary>The first b of the in-place-table class.</summary>
    public const int InPlaceTableFirst = 0x10000;

    /// <summary>Whether the atomic's mesh is drawn (every class but the emitter).</summary>
    public bool DrawsMesh => Kind != OblivionPspAtomicDrawKind.Emitter;

    /// <summary>Whether the atomic is drawn after the world pass with depth writes off.</summary>
    public bool IsDeferred => Kind == OblivionPspAtomicDrawKind.Deferred;

    /// <summary>
    ///     Whether its stored table entry is 2 or 3, the entries that blend additively in every build but June 2006's entry 3
    ///     (which subtracts). The STORED class: what is drawn is <see cref="OblivionPspBlendTableRules.IsAdditive" />.
    /// </summary>
    public bool IsAdditive => BlendTable is AdditiveTable or AdditiveThenGuTable;

    /// <summary>
    ///     Whether it is deferred through table entry 0, which sets no blend: it draws with the blend the previously flushed
    ///     item left (see the type remarks), which the frame's push order decides.
    /// </summary>
    public bool InheritsFlushBlend => Kind == OblivionPspAtomicDrawKind.Deferred && BlendTable is InheritedTable;

    /// <summary>The class of an atomic (see the type remarks).</summary>
    /// <param name="draw">The 0xA06 words, or null without the plugin.</param>
    /// <param name="emitterIndex">The 0xA07 word, or null without the plugin.</param>
    /// <param name="geometryDefer">The geometry's 0xA03 word, or null without the plugin.</param>
    /// <param name="materialAlphaBelowOpaque">Whether a material of the geometry has alpha below 255.</param>
    /// <returns>The class.</returns>
    public static OblivionPspAtomicDrawClass Of(OblivionPspAtomicDrawWords? draw, int? emitterIndex, uint? geometryDefer,
        bool materialAlphaBelowOpaque)
    {
        if (emitterIndex is >= 0)
        {
            return new OblivionPspAtomicDrawClass(OblivionPspAtomicDrawKind.Emitter, OblivionPspAtomicCull.Inherited,
                OblivionPspDeferralReason.None, null);
        }

        if (draw is not { } words || words.B < 0)
        {
            return new OblivionPspAtomicDrawClass(OblivionPspAtomicDrawKind.DefaultCallback,
                OblivionPspAtomicCull.Inherited, OblivionPspDeferralReason.None, null);
        }

        if (words.B == 0)
        {
            var reason = DeferralOf(geometryDefer, materialAlphaBelowOpaque);
            if (reason != OblivionPspDeferralReason.None)
            {
                return new OblivionPspAtomicDrawClass(OblivionPspAtomicDrawKind.Deferred, NoneIfNonZero(words.A),
                    reason, InheritedTable);
            }

            var cull = words.A > 0 ? OblivionPspAtomicCull.None : OblivionPspAtomicCull.Back;
            return new OblivionPspAtomicDrawClass(OblivionPspAtomicDrawKind.InPlace, cull,
                OblivionPspDeferralReason.None, null);
        }

        if (words.B < InPlaceTableFirst)
        {
            var table = Table(words.B);
            return new OblivionPspAtomicDrawClass(OblivionPspAtomicDrawKind.Deferred, TableCull(table, words.A),
                OblivionPspDeferralReason.BlendWord, table);
        }

        var inPlace = Table(words.B & 0xFFFF);
        return new OblivionPspAtomicDrawClass(OblivionPspAtomicDrawKind.InPlaceTable, TableCull(inPlace, words.A),
            OblivionPspDeferralReason.None, inPlace);
    }

    /// <summary>The table entry a word selects: itself from 0 to 6, else the inherited entry 0.</summary>
    /// <param name="index">The word.</param>
    /// <returns>The entry.</returns>
    public static int Table(int index)
    {
        return index is >= InheritedTable and <= HighestTable ? index : InheritedTable;
    }

    private static OblivionPspDeferralReason DeferralOf(uint? geometryDefer, bool materialAlphaBelowOpaque)
    {
        if (geometryDefer is { } defer && defer != 0)
        {
            return OblivionPspDeferralReason.GeometryDefer;
        }

        return materialAlphaBelowOpaque ? OblivionPspDeferralReason.MaterialAlpha : OblivionPspDeferralReason.None;
    }

    /// <summary>The flush's cull: CULLNONE iff a != 0; entry 4 then sets CULLBACK itself.</summary>
    private static OblivionPspAtomicCull TableCull(int table, int a)
    {
        return table == OpaqueTable ? OblivionPspAtomicCull.Back : NoneIfNonZero(a);
    }

    private static OblivionPspAtomicCull NoneIfNonZero(int a)
    {
        return a != 0 ? OblivionPspAtomicCull.None : OblivionPspAtomicCull.Back;
    }
}
