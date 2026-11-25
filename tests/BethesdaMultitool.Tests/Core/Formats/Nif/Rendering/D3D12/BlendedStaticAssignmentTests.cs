using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using System.Numerics;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     The hinted assignment of the first pass after a publication against the plain lookup it replaces. One pair
///     of tables runs today's loop (no slot for a draw that is not static, else both acquires) and the other runs
///     <c>BlendedStaticAssignment.Run</c> with the previous list as its source. Outputs, live slots, high
///     water, stamps, free lists, material entries and their versions must come out the same, and stay the same
///     through the frees of the assignments that follow.
/// </summary>
public sealed class BlendedStaticAssignmentTests
{
    private const int FrameSlots = 2;
    private const int Kept = 2;
    private const int Capacity = 1024;

    private static readonly Vector4 BaseAlpha = new(0.5f, 1f, 0f, 0.25f);
    private static readonly Vector4 OtherAlpha = new(0.25f, 1f, 0f, 0f);
    private static readonly Vector4 BaseRender = new(1f, 0f, 2f, 3f);

    public static TheoryData<int> Seeds => [.. Enumerable.Range(1, 40)];

    /// <summary>
    ///     Four lists over 30 cells of 0 to 12 draws: each a random subset of every cell, in a cell order changed by
    ///     adjacent swaps, with a few grass flags flipped, a few draws inserted and one identity twice. Each list is
    ///     hinted from the one before, and the two batch sets' arrays are reused in turn as the renderer reuses
    ///     them, so stale slot-to-index entries are met too.
    /// </summary>
    [Theory]
    [MemberData(nameof(Seeds))]
    public void HintedAssignmentEqualsTheLookupAssignment(int seed)
    {
        var lists = Scenario(new Random(seed), 4);
        var lookup = new Tables();
        var hinted = new Tables();
        var sets = new[] { new Assigned(), new Assigned() };
        TestDraw[]? previousList = null;
        Assigned? previous = null;
        for (var step = 0; step < lists.Length; step++)
        {
            var list = lists[step];
            var expected = Lookup(lookup, list);
            var actual = Hinted(hinted, list, previousList, previous, sets[step % 2]);

            AssertSameOutputs(expected, actual, list.Length);
            Assert.Equal(StaticCount(list), actual.Hinted + actual.LookedUp);
            if (previous is null)
            {
                Assert.Equal(0, actual.Hinted);
            }

            WriteBlocksAndLanes(lookup, expected, list.Length, step);
            WriteBlocksAndLanes(hinted, actual, list.Length, step);
            AssertSameTables(lookup, hinted, (ulong)step + 1);
            previousList = list;
            previous = actual;
        }

        // Assignments without these lists free the same slots and entries in both pairs, and the free lists then
        // hand out the same slots again.
        var lastPass = (ulong)lists.Length;
        for (var empty = 0; empty < Kept; empty++)
        {
            Empty(lookup);
            Empty(hinted);
            AssertSameTables(lookup, hinted, lastPass);
        }

        Assert.Equal(0, hinted.Slots.LiveCount);
        var last = lists[^1];
        AssertSameOutputs(Lookup(lookup, last), Lookup(hinted, last), last.Length);
        AssertSameTables(lookup, hinted, lastPass);
    }

    /// <summary>
    ///     A capture assigns its own list between two live publications: the live set assigned at b is the source
    ///     of the assignment at b + 2, the furthest back the rule allows with two assignments kept.
    /// </summary>
    [Fact]
    public void ACaptureBetweenKeepsTheHintsExact()
    {
        TestDraw[] live = [.. Block(100, 8), .. Block(200, 8)];
        var capture = Block(900, 5);
        var lookup = new Tables();
        var hinted = new Tables();
        var drawn = Hinted(hinted, live, null, null, new Assigned());
        AssertSameOutputs(Lookup(lookup, live), drawn, live.Length);
        AssertSameOutputs(Lookup(lookup, capture), Hinted(hinted, capture, null, null, new Assigned()),
            capture.Length);

        var expected = Lookup(lookup, live);
        var actual = Hinted(hinted, live, live, drawn, new Assigned());

        AssertSameOutputs(expected, actual, live.Length);
        AssertSameTables(lookup, hinted, 1);
        Assert.Equal(16, actual.Hinted);
        Assert.Equal(0, actual.LookedUp);
        Assert.Equal(live.Length + capture.Length, hinted.Slots.LiveCount);
    }

    /// <summary>A moved block costs one lookup (its first draw); the re-sync puts the cursor on its second.</summary>
    [Fact]
    public void ABlockMovedToTheFrontCostsOneLookup()
    {
        var a = Block(100, 8);
        var b = Block(200, 8);
        var c = Block(300, 8);
        TestDraw[] previousList = [.. a, .. b, .. c];
        TestDraw[] next = [.. c, .. a, .. b];
        var lookup = new Tables();
        var hinted = new Tables();
        Lookup(lookup, previousList);
        var drawn = Hinted(hinted, previousList, null, null, new Assigned());

        var expected = Lookup(lookup, next);
        var actual = Hinted(hinted, next, previousList, drawn, new Assigned());

        AssertSameOutputs(expected, actual, next.Length);
        AssertSameTables(lookup, hinted, 1);
        Assert.Equal(2, actual.LookedUp);
        Assert.Equal(22, actual.Hinted);
    }

    [Fact]
    public void DisjointListsLookUpEveryStaticDraw()
    {
        var previousList = Block(100, 10);
        TestDraw[] next = [.. Block(500, 9), .. Block(600, 3, isGrass: true)];
        var lookup = new Tables();
        var hinted = new Tables();
        Lookup(lookup, previousList);
        var drawn = Hinted(hinted, previousList, null, null, new Assigned());

        var expected = Lookup(lookup, next);
        var actual = Hinted(hinted, next, previousList, drawn, new Assigned());

        AssertSameOutputs(expected, actual, next.Length);
        AssertSameTables(lookup, hinted, 1);
        Assert.Equal(0, actual.Hinted);
        Assert.Equal(9, actual.LookedUp);
        Assert.Equal(19, hinted.Slots.LiveCount);
    }

    /// <summary>
    ///     A draw the previous list holds without a slot (an animated submesh, grass) gets none again and moves the
    ///     cursor on, so the static draw after it still hits.
    /// </summary>
    [Fact]
    public void ASameIdentityNonStaticDrawAdvancesWithoutASlot()
    {
        TestDraw[] list =
        [
            .. Block(100, 1), .. Block(200, 1, new TestSubmesh(animated: true)), .. Block(300, 1, isGrass: true),
            .. Block(400, 1),
        ];
        var lookup = new Tables();
        var hinted = new Tables();
        Lookup(lookup, list);
        var drawn = Hinted(hinted, list, null, null, new Assigned());

        var expected = Lookup(lookup, list);
        var actual = Hinted(hinted, list, list, drawn, new Assigned());

        AssertSameOutputs(expected, actual, list.Length);
        AssertSameTables(lookup, hinted, 1);
        Assert.Equal(drawn.Slots[0], actual.Slots[0]);
        Assert.Equal(BlendedStaticConstantSlots.NoSlot, actual.Slots[1]);
        Assert.Equal(BlendedStaticMaterialTable.NoMaterial, actual.Materials[1]);
        Assert.Equal(BlendedStaticConstantSlots.NoSlot, actual.Slots[2]);
        Assert.Equal(BlendedStaticMaterialTable.NoMaterial, actual.Materials[2]);
        Assert.Equal(drawn.Slots[3], actual.Slots[3]);
        Assert.Equal(2, actual.Hinted);
        Assert.Equal(0, actual.LookedUp);
    }

    /// <summary>
    ///     A broken premise built on purpose: the previous set's arrays name slots (and entries), or entries alone,
    ///     that were freed since. Every renew is refused and the draws are looked up, exactly as today's loop.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ARefusedRenewFallsBackToTheLookup(bool slotsFreed)
    {
        var list = Block(100, 6);
        var lookup = new Tables();
        var hinted = new Tables();
        var drawn = Hinted(hinted, list, null, null, new Assigned());
        AssertSameOutputs(Lookup(lookup, list), drawn, list.Length);
        for (var empty = 0; empty < Kept; empty++)
        {
            foreach (var tables in new[] { lookup, hinted })
            {
                if (slotsFreed)
                {
                    tables.Slots.BeginAssignment();
                    tables.Slots.EndAssignment();
                }

                tables.Materials.BeginAssignment();
                tables.Materials.EndAssignment();
            }
        }

        Assert.Equal(slotsFreed ? 0 : list.Length, hinted.Slots.LiveCount);
        Assert.Equal(0, hinted.Materials.Count);

        var expected = Lookup(lookup, list);
        var actual = Hinted(hinted, list, list, drawn, new Assigned());

        AssertSameOutputs(expected, actual, list.Length);
        AssertSameTables(lookup, hinted, 1);
        Assert.Equal(0, actual.Hinted);
        Assert.Equal(list.Length, actual.LookedUp);
    }

    // Today's loop, as BlendedStaticConstants12.AssignSlots ran it before the hint.
    private static Assigned Lookup(Tables tables, TestDraw[] list)
    {
        var draws = new Draws(list);
        var assigned = new Assigned();
        tables.Slots.BeginAssignment();
        tables.Materials.BeginAssignment();
        for (var i = 0; i < draws.Count; i++)
        {
            if (!draws.IsStaticClass(i))
            {
                assigned.Slots[i] = BlendedStaticConstantSlots.NoSlot;
                assigned.Materials[i] = BlendedStaticMaterialTable.NoMaterial;
                continue;
            }

            var identity = draws.Identity(i);
            assigned.Slots[i] = tables.Slots.Acquire(in identity);
            assigned.Materials[i] = tables.Materials.Acquire(draws.Submesh(i), draws.ExternalEmittance(i));
        }

        tables.Slots.EndAssignment();
        tables.Materials.EndAssignment();
        tables.Observe(assigned, list.Length);
        return assigned;
    }

    private static Assigned Hinted(Tables tables, TestDraw[] list, TestDraw[]? previousList, Assigned? previous,
        Assigned target)
    {
        var before = previous is null || previousList is null
            ? BlendedStaticPreviousAssignment.None
            : new BlendedStaticPreviousAssignment(previous.Slots, previous.Materials, previous.IndexBySlot,
                previousList.Length);
        tables.Slots.BeginAssignment();
        tables.Materials.BeginAssignment();
        BlendedStaticAssignment.Run(tables.Slots, tables.Materials, new Draws(list), target.Slots, target.Materials,
            target.IndexBySlot, new Draws(previousList ?? list), in before, out var hinted, out var lookedUp);
        tables.Slots.EndAssignment();
        tables.Materials.EndAssignment();
        target.Hinted = hinted;
        target.LookedUp = lookedUp;
        tables.Observe(target, list.Length);
        return target;
    }

    private static void Empty(Tables tables)
    {
        tables.Slots.BeginAssignment();
        tables.Slots.EndAssignment();
        tables.Materials.BeginAssignment();
        tables.Materials.EndAssignment();
    }

    // What the passes between two assignments do: rewrite some blocks (stamps) and evaluate material lanes, whose
    // values change every second step, so versions move.
    private static void WriteBlocksAndLanes(Tables tables, Assigned assigned, int count, int step)
    {
        var pass = (ulong)step + 1;
        for (var i = 0; i < count; i++)
        {
            var slot = assigned.Slots[i];
            if (slot == BlendedStaticConstantSlots.NoSlot)
            {
                continue;
            }

            if (i % 3 == step % 3)
            {
                tables.Slots.SetStamp(step % FrameSlots, slot, 100 + ((ulong)step * Capacity) + (ulong)i);
            }

            var material = assigned.Materials[i];
            if (!tables.Materials.TryGetEvaluated(material, pass, out _, out _))
            {
                var lanes = new BlendedMaterialPass12.Material
                {
                    NormalIndex = (uint)material,
                    AuxiliaryIndex = (uint)(step / 2),
                };
                tables.Evaluate(material, pass, in lanes);
            }
        }
    }

    private static void AssertSameOutputs(Assigned expected, Assigned actual, int count)
    {
        Assert.Equal(expected.Slots[..count], actual.Slots[..count]);
        Assert.Equal(expected.Materials[..count], actual.Materials[..count]);
    }

    private static void AssertSameTables(Tables expected, Tables actual, ulong pass)
    {
        Assert.Equal(expected.Slots.Assignment, actual.Slots.Assignment);
        Assert.Equal(expected.Slots.LiveCount, actual.Slots.LiveCount);
        Assert.Equal(expected.Slots.HighWater, actual.Slots.HighWater);
        for (var slot = 0; slot < expected.Slots.HighWater; slot++)
        {
            Assert.Equal(expected.Slots.IsLive(slot), actual.Slots.IsLive(slot));
            for (var frameSlot = 0; frameSlot < FrameSlots; frameSlot++)
            {
                Assert.Equal(expected.Slots.Stamp(frameSlot, slot), actual.Slots.Stamp(frameSlot, slot));
            }

            if (expected.Slots.IsLive(slot))
            {
                Assert.Equal(expected.Slots.SourceTranslation(slot), actual.Slots.SourceTranslation(slot));
            }
        }

        Assert.Equal(expected.Materials.Count, actual.Materials.Count);
        Assert.Equal(expected.MaterialBound, actual.MaterialBound);
        for (var material = 0; material < expected.MaterialBound; material++)
        {
            Assert.Equal(MaterialState(expected.Materials, material, pass),
                MaterialState(actual.Materials, material, pass));
        }
    }

    // The table exposes no liveness test for an entry; reading a freed one throws, which is the answer here.
    private static (bool Live, bool Evaluated, ulong Version) MaterialState(BlendedStaticMaterialTable table,
        int material, ulong pass)
    {
        try
        {
            var evaluated = table.TryGetEvaluated(material, pass, out var version, out _);
            return (true, evaluated, version);
        }
        catch (InvalidOperationException)
        {
            return (false, false, 0);
        }
    }

    private static int StaticCount(TestDraw[] list) =>
        list.Count(static draw => !draw.IsGrass && !draw.Submesh.Animated);

    private static TestDraw[][] Scenario(Random random, int listCount)
    {
        var submeshes = new TestSubmesh[24];
        for (var i = 0; i < submeshes.Length; i++)
        {
            // About one submesh in eight animates its constants, so none of its draws is static.
            submeshes[i] = new TestSubmesh(random.Next(8) == 0);
        }

        var reference = 1000u;
        var cells = new List<TestDraw>[30];
        for (var cell = 0; cell < cells.Length; cell++)
        {
            cells[cell] = [];
            var count = random.Next(13);
            for (var i = 0; i < count; i++)
            {
                cells[cell].Add(NewDraw(random, submeshes, cell, reference++));
            }
        }

        var order = Enumerable.Range(0, cells.Length).ToArray();
        var lists = new TestDraw[listCount][];
        for (var list = 0; list < listCount; list++)
        {
            // The camera moves on: cell distances cross, so a few neighbouring blocks change places.
            for (var swap = 0; swap < 6; swap++)
            {
                var at = random.Next(order.Length - 1);
                (order[at], order[at + 1]) = (order[at + 1], order[at]);
            }

            var draws = new List<TestDraw>();
            foreach (var cell in order)
            {
                foreach (var draw in cells[cell])
                {
                    if (random.Next(8) == 0)
                    {
                        continue;
                    }

                    draws.Add(random.Next(25) == 0 ? draw with { IsGrass = !draw.IsGrass } : draw);
                    if (random.Next(30) == 0)
                    {
                        draws.Add(NewDraw(random, submeshes, cell, reference++));
                    }
                }
            }

            if (draws.Count > 0)
            {
                var duplicate = draws[random.Next(draws.Count)];
                draws.Insert(random.Next(draws.Count + 1), duplicate);
            }

            lists[list] = [.. draws];
        }

        return lists;
    }

    private static TestDraw NewDraw(Random random, TestSubmesh[] submeshes, int cell, uint reference)
    {
        var world = Matrix4x4.CreateTranslation(cell * 4096f, reference, random.Next(4) * 16f);
        var submesh = submeshes[random.Next(submeshes.Length)];
        var emittance = random.Next(3) == 0 ? 77u : 0u;
        var alpha = random.Next(4) == 0 ? OtherAlpha : BaseAlpha;
        return new TestDraw(submesh, reference, emittance, world, alpha, BaseRender, random.Next(10) == 0);
    }

    // Static draws, each with its own submesh unless one is given, one after the other.
    private static TestDraw[] Block(uint firstReference, int count, TestSubmesh? submesh = null, bool isGrass = false)
    {
        var block = new TestDraw[count];
        for (var i = 0; i < count; i++)
        {
            var reference = firstReference + (uint)i;
            block[i] = new TestDraw(submesh ?? new TestSubmesh(animated: false), reference, 0u,
                Matrix4x4.CreateTranslation(reference, 0f, 0f), BaseAlpha, BaseRender, isGrass);
        }

        return block;
    }

    private sealed class TestSubmesh(bool animated)
    {
        public bool Animated { get; } = animated;
    }

    private readonly record struct TestDraw(
        TestSubmesh Submesh,
        uint Reference,
        uint Emittance,
        Matrix4x4 World,
        Vector4 Alpha,
        Vector4 Render,
        bool IsGrass);

    // The renderer's list over plain arrays. The static class depends on the submesh object and the grass flag
    // alone, as BlendedStaticConstants12.IsStaticClass does.
    private readonly struct Draws(TestDraw[] draws) : IBlendedStaticDrawList
    {
        private readonly TestDraw[] _draws = draws;

        public int Count => _draws.Length;

        public BlendedStaticDrawIdentity Identity(int index)
        {
            var draw = _draws[index];
            var world = draw.World;
            return new BlendedStaticDrawIdentity(draw.Submesh, draw.Reference, draw.Emittance, in world, draw.Alpha,
                draw.Render);
        }

        public bool IsGrass(int index) => _draws[index].IsGrass;

        public bool IsStaticClass(int index) => !_draws[index].IsGrass && !_draws[index].Submesh.Animated;

        public object Submesh(int index) => _draws[index].Submesh;

        public uint ExternalEmittance(int index) => _draws[index].Emittance;
    }

    // One batch set's assignment arrays, sized for every list and slot these tests make.
    private sealed class Assigned
    {
        public int[] Slots { get; } = new int[Capacity];
        public int[] Materials { get; } = new int[Capacity];
        public int[] IndexBySlot { get; } = new int[Capacity];
        public int Hinted { get; set; }
        public int LookedUp { get; set; }
    }

    private sealed class Tables
    {
        private ulong _sequence;

        public BlendedStaticConstantSlots Slots { get; } = new(FrameSlots, Kept);
        public BlendedStaticMaterialTable Materials { get; } = new(Kept);

        // One more than the highest material entry handed out, so every entry of the table lies below it.
        public int MaterialBound { get; private set; }

        public void Observe(Assigned assigned, int count)
        {
            for (var i = 0; i < count; i++)
            {
                MaterialBound = Math.Max(MaterialBound, assigned.Materials[i] + 1);
            }
        }

        public void Evaluate(int material, ulong pass, in BlendedMaterialPass12.Material lanes) =>
            Materials.Evaluate(material, pass, in lanes, true, ref _sequence);
    }
}
