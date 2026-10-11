using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Synthetic vectors for <see cref="BosStripAssembler" /> (implementation plan S2; docs/formats/bos-level-worlds.md
///     section 6.4). Every rule is pinned by a strip the rule's rival reads differently, and the rival's outcome is
///     written out beside it. Values are NREG 3 (slot s is 3 s) unless a test says otherwise; bit 15 (0x8000) is the
///     no-kick flag.
/// </summary>
public sealed class BosStripAssemblerTests
{
    private const int NoKick = 0x8000;

    private static readonly BosStripTriple RetailFill = new(3, 0, 3);

    [Fact]
    public void Assemble_SkipsTheTwoFillTriples()
    {
        var strip = Assemble(3, Real([0, 0, 0], [3, 3, 3], [6, 6, 6]));

        Assert.True(strip.FillsEverySlot);
        Assert.Equal([0, 1, 2], strip.Slots.Select(s => s.PoolIndex));
        Assert.Equal(0, strip.CopiesFromUndefined);
        Assert.Equal(3, strip.SelfCopies);

        // Whatever the fill entries hold (here flags set and other slots named), nothing changes: they are skipped.
        BosStripTriple[] odd =
        [
            new(NoKick | 6, 3, NoKick | 6), new(NoKick | 3, 6, 0), .. Real([0, 0, 0], [3, 3, 3], [6, 6, 6]).Skip(2)
        ];
        var mutated = BosStripAssembler.Assemble(3, 3, odd, [], Uvs(3));
        Assert.Equal(strip.Slots, mutated.Slots);
        Assert.Equal(strip.Triangles, mutated.Triangles);
        Assert.Equal((strip.CopiesFromUndefined, strip.SelfCopies), (mutated.CopiesFromUndefined, mutated.SelfCopies));

        // ⛔ Counterfactual, replayed inline: running the two retail fills (3, 0, 3) as triples would copy slot 0
        // into slot 1 before anything defined slot 0, twice: two copies from an undefined slot, where the replay
        // reports none.
        var defined = new bool[3];
        var undefinedCopies = 0;
        foreach (var fill in new[] { RetailFill, RetailFill })
        {
            var from = BosStripAssembler.SlotOf(fill.B, 3);
            var to = BosStripAssembler.SlotOf(fill.C, 3);
            undefinedCopies += from != to && !defined[from] ? 1 : 0;
        }

        Assert.Equal(2, undefinedCopies);
        Assert.NotEqual(undefinedCopies, strip.CopiesFromUndefined);
    }

    [Fact]
    public void Assemble_TripleJCarriesPoolVertexJMinus2()
    {
        var real = Real([0, 0, 0], [3, 3, 3], [6, 6, 6], [9, 9, 9]);
        var strip = Assemble(4, real);

        Assert.Equal([0, 1, 2, 3], strip.Slots.Select(s => s.PoolIndex));
        Assert.Equal([(0, 1, 2), (1, 2, 3)], PoolTriangles(strip));

        // ⛔ Counterfactual: reading triple j as pool vertex j (here by letting the fills carry vertices 0 and 1) puts
        // vertices 2 to 5 in the slots, a different triangle set naming vertices 4 and 5, which a 4-vertex pool lacks.
        var vertexJ = BosStripAssembler.Assemble(4, 3, [RetailFill, RetailFill, .. real], [], Uvs(4));
        Assert.Equal([2, 3, 4, 5], vertexJ.Slots.Select(s => s.PoolIndex));
        Assert.Equal([(2, 3, 4), (3, 4, 5)], PoolTriangles(vertexJ));
        Assert.NotEqual(PoolTriangles(strip), PoolTriangles(vertexJ));
    }

    [Fact]
    public void Assemble_CopiesBeforeItPlacesSoATripleWhoseANamesCEndsWithItsVertex()
    {
        // Triple 3 (pool vertex 1) = (3, 0, 3 | no-kick): copy slot 0 into slot 1 flagged, THEN place vertex 1 in slot
        // 1 unflagged. Slot 1 ends as vertex 1, flag clear.
        var strip = Assemble(3, Real([0, 0, 0], [3, 0, NoKick | 3], [6, 6, 6]));

        Assert.Equal(new BosStripSlot(1, false, new BosVifUv(17, 34)), strip.Slots[1]);
        Assert.Equal([(0, 1, 2)], PoolTriangles(strip));

        // ⛔ Counterfactual: placing first and copying after would leave slot 1 = vertex 0 (the copy) with the copy's
        // flag set, so triangle (0, 1, 2) would repeat vertex 0 and be dropped: no triangle at all.
        var placeThenCopy = new BosStripSlot(0, true, new BosVifUv(17, 34));
        Assert.NotEqual(placeThenCopy, strip.Slots[1]);
        Assert.Single(strip.Triangles);
    }

    [Fact]
    public void Assemble_ASelfCopyChangesOnlyTheFlag()
    {
        // Triple 5 (vertex 3) = (9, 6, 6 | no-kick): slot 2 copied onto itself with the flag set, then vertex 3 placed.
        var strip = Assemble(4, Real([0, 0, 0], [3, 3, 3], [6, 6, 6], [9, 6, NoKick | 6]));

        Assert.Equal((2, true), (strip.Slots[2].PoolIndex, strip.Slots[2].NoKick));
        Assert.Equal(4, strip.SelfCopies);
        Assert.Equal(0, strip.CopiesFromUndefined);

        // Slot 2's flag now stops triangle 2; triangle 3 (slots 1, 2, 3) is drawn.
        Assert.Equal(1, strip.DrawnTriangles);
        Assert.Equal([new BosStripTriangle(1, 2, 3)], strip.Triangles);

        // ⛔ Counterfactual: a reader that skipped self-copies would keep slot 2 unflagged and draw both triangles.
        var withoutSelfCopy = Assemble(4, Real([0, 0, 0], [3, 3, 3], [6, 6, 6], [9, 6, 6]));
        Assert.Equal(2, withoutSelfCopy.DrawnTriangles);
        Assert.NotEqual(withoutSelfCopy.Triangles, strip.Triangles);
    }

    [Fact]
    public void Assemble_ReadsBothSourcesOfAnExtraCopyBeforeWritingEither()
    {
        // The extra copy (0, 3, 3, 0) is a swap pair: slot 0 into slot 1 and slot 1 into slot 0.
        var strip = BosStripAssembler.Assemble(3, 3, Real([0, 0, 0], [3, 3, 3], [6, 6, 6]),
            [new BosStripCopyPair(0, 3, 3, 0)], Uvs(3));

        Assert.Equal([1, 0, 2], strip.Slots.Select(s => s.PoolIndex));
        Assert.Equal([(1, 0, 2)], PoolTriangles(strip));

        // ⛔ Counterfactual: one copy after the other copies slot 0 into slot 1, then that copy back into slot 0, so
        // both hold vertex 0 and the only triangle repeats it.
        var sequential = new[] { 0, 0, 2 };
        Assert.NotEqual(sequential, strip.Slots.Select(s => s.PoolIndex));
        Assert.Equal(0, strip.IndexRepeatTriangles);
    }

    [Fact]
    public void Assemble_LeavesEveryUvOnItsSlotWhenAVertexIsCopied()
    {
        // The extra copy (0, 9, 0, 0) puts vertex 0 into slot 3; slot 3 keeps the fourth UV, not vertex 0's slot's.
        var strip = BosStripAssembler.Assemble(4, 3, Real([0, 0, 0], [3, 3, 3], [6, 6, 6]),
            [new BosStripCopyPair(0, 9, 0, 0)], Uvs(4));

        Assert.Equal(new BosStripSlot(0, false, new BosVifUv(49, 98)), strip.Slots[3]);
        Assert.Equal([(0, 1, 2), (1, 2, 0)], PoolTriangles(strip));

        // ⛔ Counterfactual: a UV that travelled with its vertex would be slot 0's (1, 2).
        Assert.NotEqual(strip.Slots[0].Uv, strip.Slots[3].Uv);
        Assert.Equal(0, strip.SlotsWithoutUv);
    }

    [Fact]
    public void Assemble_DrawsTriangleIByTheLastFlagWrittenToSlotIAlone()
    {
        // Slot 1 is placed flagged. Slot 3's FIRST write is the flagged place of vertex 3 (its triple self-copies slot
        // 2), and its LAST is the extra copy's unflagged self-copy (9, 9, 6, 6). Final flags: 0 clear, 1 set, 2 clear,
        // 3 clear.
        var strip = BosStripAssembler.Assemble(4, 3,
            Real([0, 0, 0], [NoKick | 3, 3, 3], [6, 6, 6], [NoKick | 9, 6, 6]),
            [new BosStripCopyPair(9, 9, 6, 6)], Uvs(4));

        Assert.Equal([false, true, false, false], strip.Slots.Select(s => s.NoKick));
        Assert.Equal([new BosStripTriangle(0, 1, 2), new BosStripTriangle(1, 2, 3)], strip.Triangles);

        // ⛔ Counterfactuals, written out: the first flag written to each slot is clear, clear, clear, SET, so a
        // first-flag reading draws triangle 2 only; testing all three slots' final flags draws neither, since both
        // triangles touch slot 1. The replay draws both.
        bool[] firstFlags = [false, false, false, true];
        var drawnByFirstFlags = Enumerable.Range(2, 2).Count(i => !firstFlags[i]);
        var drawnByAllThree = Enumerable.Range(2, 2).Count(i =>
            !strip.Slots[i - 2].NoKick && !strip.Slots[i - 1].NoKick && !strip.Slots[i].NoKick);
        Assert.Equal((1, 0, 2), (drawnByFirstFlags, drawnByAllThree, strip.DrawnTriangles));
    }

    [Fact]
    public void Assemble_CountsAndDropsTrianglesThatRepeatAPoolVertex()
    {
        // Slots hold vertices 0, 1, 2, 2, 1, 0 (extra copies (6, 9, 3, 12) and (0, 15, 0, 0)): the strip turns back
        // on itself through two stitch triangles.
        var strip = BosStripAssembler.Assemble(6, 3, Real([0, 0, 0], [3, 3, 3], [6, 6, 6]),
            [new BosStripCopyPair(6, 9, 3, 12), new BosStripCopyPair(0, 15, 0, 0)], Uvs(6));

        Assert.Equal([0, 1, 2, 2, 1, 0], strip.Slots.Select(s => s.PoolIndex));
        Assert.Equal((4, 2), (strip.DrawnTriangles, strip.IndexRepeatTriangles));
        Assert.Equal([new BosStripTriangle(0, 1, 2), new BosStripTriangle(3, 4, 5)], strip.Triangles);

        // ⛔ Counterfactual: keeping the stitches would add slots (1, 2, 3) and (2, 3, 4), whose pool vertices
        // (1, 2, 2) and (2, 2, 1) are degenerate: four triangles instead of two.
        Assert.Equal(strip.DrawnTriangles - strip.IndexRepeatTriangles, strip.Triangles.Count);
        Assert.DoesNotContain(new BosStripTriangle(1, 2, 3), strip.Triangles);
    }

    [Fact]
    public void Assemble_CountsUndefinedSlotsOutOfRangeAndReservedBitsInsteadOfThrowing()
    {
        // Two vertices fill slots 0 and 1; the extra copy reads undefined slot 2 into slot 3; the last value names slot
        // 0x1F0 / 3 = 165, past NLOOP 4; another sets bit 9 (0x203 still names slot 1).
        var strip = BosStripAssembler.Assemble(4, 3,
            [RetailFill, RetailFill, new(0, 0, 0), new(0x203, 3, 3)],
            [new BosStripCopyPair(6, 9, 0x1F0, 0)], Uvs(4));

        Assert.False(strip.FillsEverySlot);
        Assert.Equal([0, 1, BosStripSlot.Undefined, BosStripSlot.Undefined], strip.Slots.Select(s => s.PoolIndex));
        Assert.Equal((2, 1, 1, 1), (strip.UndefinedSlots, strip.CopiesFromUndefined, strip.OutOfRangeValues,
            strip.ReservedBitValues));
        Assert.Equal((2, 2, 0), (strip.DrawnTriangles, strip.TrianglesWithUndefinedSlots, strip.Triangles.Count));
        Assert.Equal(4 * 3 + 4, strip.ControlValues);

        // A missing UV is counted too.
        var noUv = BosStripAssembler.Assemble(3, 3, Real([0, 0, 0], [3, 3, 3], [6, 6, 6]), [], Uvs(2));
        Assert.Equal(1, noUv.SlotsWithoutUv);
        Assert.Null(noUv.Slots[2].Uv);
    }

    [Fact]
    public void SlotOf_DividesByTheTagsNregSo4kPlus1NamesSlotK()
    {
        Assert.All(Enumerable.Range(0, 83), k => Assert.Equal(k, BosStripAssembler.SlotOf(4 * k + 1, 4)));
        Assert.All(Enumerable.Range(0, 83), k => Assert.Equal(k, BosStripAssembler.SlotOf(3 * k, 3)));

        // ⛔ Counterfactual: dividing NREG 4 values by 3 agrees only on slots 0 and 1.
        Assert.Equal(2, Enumerable.Range(0, 83).Count(k => BosStripAssembler.SlotOf(4 * k + 1, 3) == k));

        // Bit 15 and bits 9..14 never take part in the slot.
        Assert.Equal(5, BosStripAssembler.SlotOf(NoKick | 0x7E00 | 15, 3));
    }

    /// <summary>The retail fill entries followed by one triple per pool vertex.</summary>
    private static BosStripTriple[] Real(params int[][] triples)
    {
        return [RetailFill, RetailFill, .. triples.Select(t => new BosStripTriple(t[0], t[1], t[2]))];
    }

    /// <summary>Slot s's UV is (16 s + 1, 32 s + 2), as <see cref="BosVifPacketBuilder" /> writes by default.</summary>
    private static BosVifUv?[] Uvs(int count)
    {
        return [.. Enumerable.Range(0, count).Select(s => (BosVifUv?)new BosVifUv(16 * s + 1, 32 * s + 2))];
    }

    private static BosStripAssembly Assemble(int loopCount, IReadOnlyList<BosStripTriple> triples)
    {
        return BosStripAssembler.Assemble(loopCount, 3, triples, [], Uvs(loopCount));
    }

    private static List<(int, int, int)> PoolTriangles(BosStripAssembly strip)
    {
        var drawn = new List<(int, int, int)>();
        for (var i = 2; i < strip.Slots.Count; i++)
        {
            if (!strip.Slots[i].NoKick)
            {
                drawn.Add((strip.Slots[i - 2].PoolIndex, strip.Slots[i - 1].PoolIndex, strip.Slots[i].PoolIndex));
            }
        }

        return drawn;
    }
}
