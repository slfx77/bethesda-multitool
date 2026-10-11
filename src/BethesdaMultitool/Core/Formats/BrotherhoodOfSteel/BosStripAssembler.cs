namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     One strip triple (a, b, c) of a batch (docs/formats/bos-level-worlds.md section 6.4): copy slot b into slot c,
///     then place the triple's pool vertex into slot a. Each value names output slot (value AND 0x1FF) / NREG, and its
///     bit 15 is the written slot's no-kick flag.
/// </summary>
/// <param name="A">The placed vertex's destination.</param>
/// <param name="B">The copy's source.</param>
/// <param name="C">The copy's destination.</param>
internal readonly record struct BosStripTriple(int A, int B, int C);

/// <summary>
///     One extra-copy qword (x, y, z, w): slot x into slot y and slot z into slot w, both sources read before either
///     destination is written, each destination taking its own bit 15 (spec 6.4).
/// </summary>
/// <param name="X">The first copy's source.</param>
/// <param name="Y">The first copy's destination.</param>
/// <param name="Z">The second copy's source.</param>
/// <param name="W">The second copy's destination.</param>
internal readonly record struct BosStripCopyPair(int X, int Y, int Z, int W);

/// <summary>One output slot after the replay: the pool vertex it holds, its final no-kick flag, and its own UV.</summary>
/// <param name="PoolIndex">The pool vertex (position and normal) in the slot, or <see cref="Undefined" />.</param>
/// <param name="NoKick">Bit 15 of the last value written to the slot (GS ADC): set, the triangle ending here is not drawn.</param>
/// <param name="Uv">The slot's UV (UVs never move with copies), or null when the batch wrote none for it.</param>
internal readonly record struct BosStripSlot(int PoolIndex, bool NoKick, BosVifUv? Uv)
{
    /// <summary>The pool index of a slot nothing defined.</summary>
    public const int Undefined = -1;

    /// <summary>True when the slot holds a pool vertex.</summary>
    public bool IsDefined => PoolIndex != Undefined;
}

/// <summary>A drawn triangle: output slots i - 2, i - 1 and i, in strip order (winding carries no facing, spec 8).</summary>
/// <param name="First">Slot i - 2.</param>
/// <param name="Second">Slot i - 1.</param>
/// <param name="Third">Slot i.</param>
internal readonly record struct BosStripTriangle(int First, int Second, int Third);

/// <summary>The outcome of one batch's slot replay, with the counts a census pins.</summary>
internal sealed class BosStripAssembly
{
    /// <summary>The NLOOP output slots.</summary>
    public required IReadOnlyList<BosStripSlot> Slots { get; init; }

    /// <summary>The drawn triangles that name three defined slots holding three different pool vertices.</summary>
    public required IReadOnlyList<BosStripTriangle> Triangles { get; init; }

    /// <summary>Triangles i (2 &lt;= i &lt; NLOOP) whose slot i ends with its no-kick flag clear.</summary>
    public required int DrawnTriangles { get; init; }

    /// <summary>Drawn triangles whose slots repeat a pool vertex: strip stitches, dropped from <see cref="Triangles" />.</summary>
    public required int IndexRepeatTriangles { get; init; }

    /// <summary>Drawn triangles touching an undefined slot, dropped from <see cref="Triangles" /> (0 on retail).</summary>
    public required int TrianglesWithUndefinedSlots { get; init; }

    /// <summary>Slots no place or copy defined (0 on every retail batch).</summary>
    public required int UndefinedSlots { get; init; }

    /// <summary>Copies between two different slots whose source was undefined (0 on every retail batch).</summary>
    public required int CopiesFromUndefined { get; init; }

    /// <summary>Copies whose source and destination are the same slot: only the flag changes.</summary>
    public required int SelfCopies { get; init; }

    /// <summary>Control values naming a slot at or past NLOOP; their writes are skipped (0 on retail).</summary>
    public required int OutOfRangeValues { get; init; }

    /// <summary>Control values examined: three per triple, the fill entries included, and four per extra copy.</summary>
    public required int ControlValues { get; init; }

    /// <summary>Control values with any of bits 9..14 set (0 on retail).</summary>
    public required int ReservedBitValues { get; init; }

    /// <summary>Slots without a UV (0 on retail).</summary>
    public required int SlotsWithoutUv { get; init; }

    /// <summary>True when every slot is defined, no copy read an undefined slot and every value named a slot.</summary>
    public bool FillsEverySlot => UndefinedSlots == 0 && CopiesFromUndefined == 0 && OutOfRangeValues == 0;
}

/// <summary>
///     Replays a batch's strip the way its VU1 program fills its output slots (docs/formats/bos-level-worlds.md section
///     6.4, read from the microcode at VU1 1411..1434, 1672..1704 and 1435..1461), shared by world packets and object
///     meshes (spec 15.2: "strip rules as 6.4").
///     <list type="number">
///         <item>
///             Output slots 0 .. NLOOP - 1. A control value names slot (value AND 0x1FF) / NREG: NREG times the slot on
///             NREG 3, NREG times the slot plus 1 on NREG 4 (both NREG and NLOOP from the first GIF tag).
///         </item>
///         <item>
///             The triple loop is pipelined two deep: triples 0 and 1 are fill entries that carry no vertex and are
///             skipped, and triple j (j &gt;= 2) carries pool vertex j - 2.
///         </item>
///         <item>
///             Each triple (a, b, c) first copies slot b into slot c (the pool vertex, which stands for the slot's
///             position and colour) with c's bit 15 as slot c's flag, then places its pool vertex into slot a with a's
///             bit 15 as the flag. A self-copy (b and c name one slot) changes only the flag.
///         </item>
///         <item>Then each extra-copy qword copies x into y and z into w, both sources read first.</item>
///         <item>UVs never move: slot i keeps the i-th UV.</item>
///         <item>Triangle i (i &gt;= 2) is slots (i - 2, i - 1, i), drawn when slot i's FINAL flag is clear.</item>
///     </list>
///     Nothing is thrown for a malformed batch: undefined slots, copies from them and values past NLOOP are counted,
///     so a census can pin zero. The run-time clip path can set more flags; a static replay ignores clipping (spec 6.4).
///     <para>
///         ⚑ Measured on every distinct PS2 world batch (scripts/census_strips.py, 2026-10-11): all 64,919 fill every
///         slot with no copy from an undefined slot and no value past NLOOP; no control value sets bits 9..14 (53,139,597
///         triple components and 863,592 extra-copy components counting element references); every fill entry is (3, 0,
///         3) on program 70 and (5, 0, 5) on program 72. In C levels, counting element references, 18,771,862 triangles
///         are drawn and 3,046,280 of them repeat a pool vertex. ⛔ Controls: reading triple j as pool vertex j fills 0
///         of 64,919; dropping every copy fills 5,591; running the fill entries copies undefined slot 0 into slot 1 on
///         every batch.
///     </para>
///     <para>
///         ⚠ The retail data CANNOT tell two of the order rules from their rivals, so only the microcode reading (spec
///         6.4) and the synthetic tests pin them: copy-then-place versus place-then-copy, and both-sources-first versus
///         one copy after the other, give the same slots and flags on all 64,919 batches (no retail triple's a names c
///         while b names another slot, or names b while c names another; no extra copy chains, swaps or shares a
///         destination; scripts/census_strip_orders.py).
///     </para>
/// </summary>
internal static class BosStripAssembler
{
    /// <summary>The control-value bits that name the slot (times NREG).</summary>
    public const int SlotMask = 0x1FF;

    /// <summary>The control-value bit that is the written slot's no-kick flag.</summary>
    public const int NoKickBit = 0x8000;

    /// <summary>Bits 9..14 of a control value, zero on every retail value.</summary>
    public const int ReservedBits = 0x7E00;

    /// <summary>The output slot a control value names under <paramref name="registerCount" /> registers per slot.</summary>
    public static int SlotOf(int value, int registerCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(registerCount);
        return (value & SlotMask) / registerCount;
    }

    /// <summary>Replays <paramref name="batch" />'s strip.</summary>
    public static BosStripAssembly Assemble(BosVifBatch batch)
    {
        ArgumentNullException.ThrowIfNull(batch);
        return Assemble(batch.LoopCount, batch.RegisterCount, batch.Triples, batch.ExtraCopies, batch.SlotUvs);
    }

    /// <summary>
    ///     Replays a strip from its parts: <paramref name="triples" /> holds the two fill entries and then one triple per
    ///     pool vertex; slot i's UV is <paramref name="slotUvs" />[i] (none past its end).
    /// </summary>
    public static BosStripAssembly Assemble(int loopCount, int registerCount, IReadOnlyList<BosStripTriple> triples,
        IReadOnlyList<BosStripCopyPair> extraCopies, IReadOnlyList<BosVifUv?> slotUvs)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(loopCount);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(registerCount);
        ArgumentNullException.ThrowIfNull(triples);
        ArgumentNullException.ThrowIfNull(extraCopies);
        ArgumentNullException.ThrowIfNull(slotUvs);
        if (triples.Count < BosVifBatch.FillTriples)
        {
            throw new ArgumentException("A strip opens with two fill triples.", nameof(triples));
        }

        var replay = new Replay(loopCount, registerCount);
        replay.CountValues(triples, extraCopies);
        for (var j = BosVifBatch.FillTriples; j < triples.Count; j++)
        {
            var triple = triples[j];
            replay.Copy(triple.B, triple.C);
            replay.Place(triple.A, j - BosVifBatch.FillTriples);
        }

        foreach (var pair in extraCopies)
        {
            replay.CopyPair(pair);
        }

        return replay.Finish(slotUvs);
    }

    /// <summary>The slots as the program fills them, and the counts.</summary>
    private sealed class Replay
    {
        private readonly int _registers;
        private readonly int[] _pool;
        private readonly bool[] _noKick;
        private int _copiesFromUndefined;
        private int _selfCopies;
        private int _outOfRange;
        private int _values;
        private int _reserved;

        public Replay(int loops, int registers)
        {
            _registers = registers;
            _pool = new int[loops];
            _noKick = new bool[loops];
            Array.Fill(_pool, BosStripSlot.Undefined);
        }

        public void CountValues(IReadOnlyList<BosStripTriple> triples, IReadOnlyList<BosStripCopyPair> extras)
        {
            foreach (var triple in triples)
            {
                Examine(triple.A);
                Examine(triple.B);
                Examine(triple.C);
            }

            foreach (var pair in extras)
            {
                Examine(pair.X);
                Examine(pair.Y);
                Examine(pair.Z);
                Examine(pair.W);
            }
        }

        public void Copy(int source, int destination)
        {
            var sourceOk = TrySlot(source, out var from);
            var destinationOk = TrySlot(destination, out var to);
            if (sourceOk && destinationOk)
            {
                Write(from, to, _pool[from], destination);
            }
        }

        public void Place(int destination, int vertex)
        {
            if (TrySlot(destination, out var to))
            {
                _pool[to] = vertex;
                _noKick[to] = (destination & NoKickBit) != 0;
            }
        }

        public void CopyPair(BosStripCopyPair pair)
        {
            var xOk = TrySlot(pair.X, out var x);
            var yOk = TrySlot(pair.Y, out var y);
            var zOk = TrySlot(pair.Z, out var z);
            var wOk = TrySlot(pair.W, out var w);

            // Both sources are read before either destination is written.
            var first = xOk ? _pool[x] : BosStripSlot.Undefined;
            var second = zOk ? _pool[z] : BosStripSlot.Undefined;
            if (xOk && yOk)
            {
                Write(x, y, first, pair.Y);
            }

            if (zOk && wOk)
            {
                Write(z, w, second, pair.W);
            }
        }

        public BosStripAssembly Finish(IReadOnlyList<BosVifUv?> slotUvs)
        {
            var slots = new BosStripSlot[_pool.Length];
            var undefined = 0;
            var withoutUv = 0;
            for (var s = 0; s < slots.Length; s++)
            {
                var uv = s < slotUvs.Count ? slotUvs[s] : null;
                undefined += _pool[s] == BosStripSlot.Undefined ? 1 : 0;
                withoutUv += uv is null ? 1 : 0;
                slots[s] = new BosStripSlot(_pool[s], _noKick[s], uv);
            }

            var triangles = new List<BosStripTriangle>();
            var drawn = 0;
            var repeats = 0;
            var touchingUndefined = 0;
            for (var i = 2; i < slots.Length; i++)
            {
                if (_noKick[i])
                {
                    continue;
                }

                drawn++;
                var (p0, p1, p2) = (_pool[i - 2], _pool[i - 1], _pool[i]);
                if (p0 == BosStripSlot.Undefined || p1 == BosStripSlot.Undefined || p2 == BosStripSlot.Undefined)
                {
                    touchingUndefined++;
                }
                else if (p0 == p1 || p1 == p2 || p0 == p2)
                {
                    repeats++;
                }
                else
                {
                    triangles.Add(new BosStripTriangle(i - 2, i - 1, i));
                }
            }

            return new BosStripAssembly
            {
                Slots = slots,
                Triangles = triangles,
                DrawnTriangles = drawn,
                IndexRepeatTriangles = repeats,
                TrianglesWithUndefinedSlots = touchingUndefined,
                UndefinedSlots = undefined,
                CopiesFromUndefined = _copiesFromUndefined,
                SelfCopies = _selfCopies,
                OutOfRangeValues = _outOfRange,
                ControlValues = _values,
                ReservedBitValues = _reserved,
                SlotsWithoutUv = withoutUv
            };
        }

        private void Examine(int value)
        {
            _values++;
            _reserved += (value & ReservedBits) != 0 ? 1 : 0;
        }

        private bool TrySlot(int value, out int slot)
        {
            slot = (value & SlotMask) / _registers;
            if (slot < _pool.Length)
            {
                return true;
            }

            _outOfRange++;
            return false;
        }

        private void Write(int from, int to, int content, int destinationValue)
        {
            if (from == to)
            {
                _selfCopies++;
            }
            else if (content == BosStripSlot.Undefined)
            {
                _copiesFromUndefined++;
            }

            _pool[to] = content;
            _noKick[to] = (destinationValue & NoKickBit) != 0;
        }
    }
}
