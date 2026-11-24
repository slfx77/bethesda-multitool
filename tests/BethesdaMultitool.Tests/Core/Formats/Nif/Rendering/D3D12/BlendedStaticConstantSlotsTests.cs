using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

public sealed class BlendedStaticConstantSlotsTests
{
    private static readonly Matrix4x4 BaseWorld = new(
        1f, 2f, 3f, 4f,
        5f, 6f, 7f, 8f,
        9f, 10f, 11f, 12f,
        13f, 14f, 15f, 16f);

    private static readonly Vector4 BaseAlpha = new(0.5f, 1f, 0f, 0.25f);
    private static readonly Vector4 BaseRender = new(1f, 0f, 2f, 3f);

    [Fact]
    public void SlotSurvivesASecondAssignmentWithTheSameIdentity()
    {
        var slots = new BlendedStaticConstantSlots(2);
        var submesh = new object();

        slots.BeginAssignment();
        var slot = slots.Acquire(Identity(submesh));
        slots.SetStamp(0, slot, 5);
        slots.SetStamp(1, slot, 6);
        slots.EndAssignment();

        slots.BeginAssignment();
        Assert.Equal(slot, slots.Acquire(Identity(submesh)));
        slots.EndAssignment();

        Assert.True(slots.IsLive(slot));
        Assert.Equal(5ul, slots.Stamp(0, slot));
        Assert.Equal(6ul, slots.Stamp(1, slot));
        Assert.Equal(1, slots.LiveCount);
        Assert.Equal(1, slots.HighWater);
        Assert.Equal(new Vector3(13f, 14f, 15f), slots.SourceTranslation(slot));
    }

    /// <summary>
    ///     A capture publishes its own batch between two frames of the live view. With two assignments kept, the
    ///     live view's slot and its stamps survive that one assignment, and go after a second one without it.
    /// </summary>
    [Fact]
    public void WithTwoAssignmentsKeptASlotOutlivesOneAssignmentThatDoesNotAcquireIt()
    {
        var slots = new BlendedStaticConstantSlots(2, assignmentsKept: 2);
        var liveView = new object();
        var capture = new object();

        slots.BeginAssignment();
        var slot = slots.Acquire(Identity(liveView));
        slots.SetStamp(0, slot, 5);
        slots.EndAssignment();

        slots.BeginAssignment();
        slots.Acquire(Identity(capture));
        slots.EndAssignment();

        Assert.True(slots.IsLive(slot));
        Assert.Equal(5ul, slots.Stamp(0, slot));

        slots.BeginAssignment();
        Assert.Equal(slot, slots.Acquire(Identity(liveView)));
        slots.EndAssignment();
        Assert.Equal(5ul, slots.Stamp(0, slot));

        slots.BeginAssignment();
        slots.EndAssignment();
        Assert.True(slots.IsLive(slot));
        slots.BeginAssignment();
        slots.EndAssignment();
        Assert.False(slots.IsLive(slot));
        Assert.Equal(0, slots.LiveCount);
    }

    [Fact]
    public void IdentityNotAcquiredIsFreedAndItsSlotReturnsWithZeroStampsInEveryFrameSlot()
    {
        var slots = new BlendedStaticConstantSlots(2);
        var kept = new object();
        var dropped = new object();

        slots.BeginAssignment();
        var keptSlot = slots.Acquire(Identity(kept));
        var droppedSlot = slots.Acquire(Identity(dropped));
        slots.SetStamp(0, droppedSlot, 7);
        slots.SetStamp(1, droppedSlot, 8);
        slots.EndAssignment();

        slots.BeginAssignment();
        Assert.Equal(keptSlot, slots.Acquire(Identity(kept)));
        slots.EndAssignment();

        Assert.False(slots.IsLive(droppedSlot));
        Assert.Equal(1, slots.LiveCount);
        Assert.Equal(2, slots.HighWater);

        slots.BeginAssignment();
        slots.Acquire(Identity(kept));
        var reused = slots.Acquire(Identity(new object()));
        slots.EndAssignment();

        Assert.Equal(droppedSlot, reused);
        Assert.Equal(0ul, slots.Stamp(0, reused));
        Assert.Equal(0ul, slots.Stamp(1, reused));
        Assert.Equal(2, slots.HighWater);
    }

    [Fact]
    public void ReacquiringAFreedIdentityStartsClean()
    {
        var slots = new BlendedStaticConstantSlots(2);
        var submesh = new object();

        slots.BeginAssignment();
        var slot = slots.Acquire(Identity(submesh));
        slots.SetStamp(0, slot, 3);
        slots.EndAssignment();
        slots.BeginAssignment();
        slots.EndAssignment();

        Assert.Equal(0, slots.LiveCount);
        Assert.Equal(1, slots.HighWater);

        slots.BeginAssignment();
        var again = slots.Acquire(Identity(submesh));
        slots.EndAssignment();

        Assert.Equal(0ul, slots.Stamp(0, again));
        Assert.Equal(0ul, slots.Stamp(1, again));
    }

    [Fact]
    public void EndAssignmentDropsTheSubmeshOfAFreedSlot()
    {
        var slots = new BlendedStaticConstantSlots(2);
        var weak = AcquireUnreferencedSubmesh(slots);

        slots.BeginAssignment();
        slots.EndAssignment();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.False(weak.IsAlive);
    }

    [Fact]
    public void IdentitiesThatDifferInOneBitOfAnyNumberGetDifferentSlots()
    {
        var slots = new BlendedStaticConstantSlots(2);
        var submesh = new object();
        var identities = new List<BlendedStaticDrawIdentity>
        {
            Identity(submesh),
            Identity(new object()),
            Identity(submesh, placedReference: 101),
            Identity(submesh, externalEmittance: 201),
        };
        for (var element = 0; element < 16; element++)
        {
            var world = BaseWorld;
            FlipLowBit(MemoryMarshal.Cast<Matrix4x4, float>(new Span<Matrix4x4>(ref world)), element);
            identities.Add(Identity(submesh, world: world));
        }
        for (var lane = 0; lane < 4; lane++)
        {
            var alpha = BaseAlpha;
            FlipLowBit(MemoryMarshal.Cast<Vector4, float>(new Span<Vector4>(ref alpha)), lane);
            identities.Add(Identity(submesh, alpha: alpha));
            var render = BaseRender;
            FlipLowBit(MemoryMarshal.Cast<Vector4, float>(new Span<Vector4>(ref render)), lane);
            identities.Add(Identity(submesh, render: render));
        }

        slots.BeginAssignment();
        var assigned = identities.Select(identity => slots.Acquire(identity)).ToArray();
        slots.EndAssignment();

        Assert.Equal(identities.Count, assigned.Distinct().Count());
        Assert.Equal(identities.Count, slots.LiveCount);
        for (var i = 1; i < identities.Count; i++)
        {
            Assert.NotEqual(identities[0], identities[i]);
        }
    }

    [Fact]
    public void NegativeZeroAndPositiveZeroAreDifferentIdentities()
    {
        var submesh = new object();
        var positive = Identity(submesh, alpha: new Vector4(0f, 1f, 1f, 1f));
        var negative = Identity(submesh, alpha: new Vector4(-0f, 1f, 1f, 1f));

        Assert.NotEqual(positive, negative);
        var slots = new BlendedStaticConstantSlots(2);
        slots.BeginAssignment();
        Assert.NotEqual(slots.Acquire(positive), slots.Acquire(negative));
        slots.EndAssignment();
    }

    [Fact]
    public void EqualIdentitiesShareOneSlotIncludingEqualNaNs()
    {
        var submesh = new object();
        var world = BaseWorld;
        world.M12 = float.NaN;
        var first = Identity(submesh, world: world, render: new Vector4(float.NaN, 0f, 0f, 0f));
        var second = Identity(submesh, world: world, render: new Vector4(float.NaN, 0f, 0f, 0f));

        Assert.Equal(first, second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
        Assert.True(first.Equals((object)second));

        var slots = new BlendedStaticConstantSlots(2);
        slots.BeginAssignment();
        var slot = slots.Acquire(first);
        Assert.Equal(slot, slots.Acquire(second));
        slots.EndAssignment();
        Assert.Equal(1, slots.LiveCount);
        Assert.Equal(1, slots.HighWater);
    }

    [Fact]
    public void ForgetFrameSlotZeroesOneFrameSlotOnly()
    {
        var slots = new BlendedStaticConstantSlots(2);
        slots.BeginAssignment();
        var first = slots.Acquire(Identity(new object()));
        var second = slots.Acquire(Identity(new object()));
        slots.EndAssignment();
        slots.SetStamp(0, first, 1);
        slots.SetStamp(0, second, 2);
        slots.SetStamp(1, first, 3);
        slots.SetStamp(1, second, 4);

        slots.ForgetFrameSlot(1);

        Assert.Equal(1ul, slots.Stamp(0, first));
        Assert.Equal(2ul, slots.Stamp(0, second));
        Assert.Equal(0ul, slots.Stamp(1, first));
        Assert.Equal(0ul, slots.Stamp(1, second));
        Assert.True(slots.IsLive(first));
        Assert.True(slots.IsLive(second));
    }

    [Fact]
    public void ClearFreesEverythingAndResetsHighWaterAndStamps()
    {
        var slots = new BlendedStaticConstantSlots(2);
        var submesh = new object();
        slots.BeginAssignment();
        var slot = slots.Acquire(Identity(submesh));
        slots.Acquire(Identity(new object()));
        slots.EndAssignment();
        slots.SetStamp(0, slot, 9);
        slots.SetStamp(1, slot, 10);

        slots.Clear();

        Assert.Equal(0, slots.HighWater);
        Assert.Equal(0, slots.LiveCount);
        Assert.False(slots.IsLive(slot));

        slots.BeginAssignment();
        var again = slots.Acquire(Identity(submesh));
        slots.EndAssignment();
        Assert.Equal(0, again);
        Assert.Equal(1, slots.HighWater);
        Assert.Equal(0ul, slots.Stamp(0, again));
        Assert.Equal(0ul, slots.Stamp(1, again));
    }

    [Fact]
    public void HighWaterNeverShrinksOutsideClear()
    {
        var slots = new BlendedStaticConstantSlots(2);
        slots.BeginAssignment();
        for (var i = 0; i < 5; i++)
        {
            slots.Acquire(Identity(new object()));
        }
        slots.EndAssignment();
        slots.BeginAssignment();
        slots.EndAssignment();

        Assert.Equal(0, slots.LiveCount);
        Assert.Equal(5, slots.HighWater);
    }

    [Fact]
    public void GrowthKeepsEveryStampAndTranslation()
    {
        var slots = new BlendedStaticConstantSlots(2);
        var assigned = new int[1000];
        slots.BeginAssignment();
        for (var i = 0; i < assigned.Length; i++)
        {
            var world = Matrix4x4.CreateTranslation(i, -i, 2 * i);
            assigned[i] = slots.Acquire(Identity(new object(), world: world));
            slots.SetStamp(i % 2, assigned[i], (ulong)i + 1);
        }
        slots.EndAssignment();

        Assert.Equal(assigned.Length, slots.HighWater);
        for (var i = 0; i < assigned.Length; i++)
        {
            Assert.Equal((ulong)i + 1, slots.Stamp(i % 2, assigned[i]));
            Assert.Equal(0ul, slots.Stamp(1 - (i % 2), assigned[i]));
            Assert.Equal(new Vector3(i, -i, 2 * i), slots.SourceTranslation(assigned[i]));
        }
    }

    [Fact]
    public void NoSlotIsNeverLive()
    {
        var slots = new BlendedStaticConstantSlots(2);
        Assert.False(slots.IsLive(BlendedStaticConstantSlots.NoSlot));
        Assert.False(slots.IsLive(0));
        Assert.Throws<InvalidOperationException>(() => slots.SetStamp(0, 0, 1));
    }

    /// <summary>
    ///     A staged build reserves by beginning an assignment that it never ends. Begun assignments free nothing,
    ///     and their acquisitions count for the next commit, so that commit frees none of them either.
    /// </summary>
    [Fact]
    public void AnAssignmentThatIsNeverEndedFreesNothing()
    {
        var slots = new BlendedStaticConstantSlots(2, assignmentsKept: 2);
        var committed = new object();
        var a = Commit(slots, committed)[0];
        slots.SetStamp(0, a, 5);
        slots.SetStamp(1, a, 6);

        slots.BeginAssignment();
        var b = slots.Acquire(Identity(new object()));
        slots.BeginAssignment();
        var c = slots.Acquire(Identity(new object()));

        Assert.True(slots.IsLive(a));
        Assert.True(slots.IsLive(b));
        Assert.True(slots.IsLive(c));
        Assert.Equal(3, slots.LiveCount);
        Assert.Equal(5ul, slots.Stamp(0, a));
        Assert.Equal(6ul, slots.Stamp(1, a));

        // Near miss: an assignment counted at its begin would make b two commits old here and free it.
        Commit(slots, committed);
        Assert.True(slots.IsLive(b));
        Assert.True(slots.IsLive(c));
        Assert.Equal(3, slots.LiveCount);
    }

    [Fact]
    public void ASlotOfTheCommittedSetSurvivesAnyNumberOfAbandonedAssignments()
    {
        var slots = new BlendedStaticConstantSlots(2, assignmentsKept: 2);
        var first = new object();
        var second = new object();
        var committed = Commit(slots, first, second);
        slots.SetStamp(0, committed[0], 7);
        slots.SetStamp(1, committed[1], 8);

        for (var abandoned = 0; abandoned < 5; abandoned++)
        {
            slots.BeginAssignment();
            slots.Acquire(Identity(new object()));
        }

        Assert.True(slots.IsLive(committed[0]));
        Assert.True(slots.IsLive(committed[1]));
        Assert.Equal(7ul, slots.Stamp(0, committed[0]));
        Assert.Equal(8ul, slots.Stamp(1, committed[1]));

        // The five abandoned acquisitions all count for this commit, so none is old enough to go.
        Assert.Equal(committed, Commit(slots, first, second));
        Assert.Equal(7, slots.LiveCount);
        Assert.Equal(7ul, slots.Stamp(0, committed[0]));
        Assert.Equal(8ul, slots.Stamp(1, committed[1]));
    }

    /// <summary>
    ///     An abandoned acquisition is kept as if the next commit had acquired it: it survives that commit and the
    ///     one after, and the ordinary rule frees it at the third commit that does not acquire it.
    /// </summary>
    [Fact]
    public void AnAbandonedAcquisitionCountsAsTheNextCommits()
    {
        var slots = new BlendedStaticConstantSlots(2, assignmentsKept: 2);
        var kept = new object();
        Commit(slots, kept);

        slots.BeginAssignment();
        var x = slots.Acquire(Identity(new object()));
        slots.SetStamp(0, x, 9);

        Commit(slots, kept);
        Assert.True(slots.IsLive(x));
        Commit(slots, kept);
        Assert.True(slots.IsLive(x));
        Assert.Equal(9ul, slots.Stamp(0, x));
        Commit(slots, kept);
        Assert.False(slots.IsLive(x));
        Assert.Equal(0ul, slots.Stamp(0, x));
        Assert.Equal(0ul, slots.Stamp(1, x));
        Assert.Equal(1, slots.LiveCount);
    }

    /// <summary>
    ///     Sequence B of the design: the live set is committed, a staged build of the live view reserves and is
    ///     abandoned, a capture commits its own set. The abandoned reservation is not an assignment, so the live
    ///     set keeps every slot and stamp across the capture's commit, exactly as with no staged build at all.
    /// </summary>
    [Fact]
    public void ACaptureAfterAnAbandonedStagedAssignmentKeepsTheLiveSetForOneMoreCommit()
    {
        var slots = new BlendedStaticConstantSlots(2, assignmentsKept: 2);
        var l = new object();
        var k = new object();
        var live = Commit(slots, l, k);
        slots.SetStamp(0, live[0], 5);
        slots.SetStamp(0, live[1], 6);

        slots.BeginAssignment();
        slots.Acquire(Identity(l));
        slots.Acquire(Identity(new object()));
        Commit(slots, new object());

        Assert.True(slots.IsLive(live[0]));
        Assert.True(slots.IsLive(live[1]));
        Assert.Equal(5ul, slots.Stamp(0, live[0]));
        Assert.Equal(6ul, slots.Stamp(0, live[1]));

        Assert.Equal(live, Commit(slots, l, k));
        Assert.Equal(5ul, slots.Stamp(0, live[0]));
        Assert.Equal(6ul, slots.Stamp(0, live[1]));

        Commit(slots);
        Assert.True(slots.IsLive(live[0]));
        Assert.True(slots.IsLive(live[1]));
        Commit(slots);
        Assert.False(slots.IsLive(live[0]));
        Assert.False(slots.IsLive(live[1]));
        Assert.Equal(0, slots.LiveCount);
    }

    /// <summary>
    ///     A reservation may take a slot from the free list, which holds only slots freed by earlier commits; no
    ///     slot is freed between a reservation and its commit, so a later assignment never gets the same slot.
    /// </summary>
    [Fact]
    public void AReservationOfAFreedSlotIsNeverHandedOutBeforeItsCommit()
    {
        var slots = new BlendedStaticConstantSlots(2, assignmentsKept: 2);
        var a = Commit(slots, new object())[0];
        slots.SetStamp(0, a, 4);
        slots.SetStamp(1, a, 5);
        Commit(slots);
        Commit(slots);
        Assert.False(slots.IsLive(a));

        slots.BeginAssignment();
        var y = slots.Acquire(Identity(new object()));
        Assert.Equal(a, y);
        Assert.Equal(0ul, slots.Stamp(0, y));
        Assert.Equal(0ul, slots.Stamp(1, y));

        slots.BeginAssignment();
        var z = slots.Acquire(Identity(new object()));
        slots.EndAssignment();

        Assert.NotEqual(y, z);
        Assert.True(slots.IsLive(y));
        Assert.True(slots.IsLive(z));
        Assert.Equal(2, slots.HighWater);
    }

    // One committed assignment of these submeshes, in order; returns their slots.
    private static int[] Commit(BlendedStaticConstantSlots slots, params object[] submeshes)
    {
        slots.BeginAssignment();
        var acquired = submeshes.Select(submesh => slots.Acquire(Identity(submesh))).ToArray();
        slots.EndAssignment();
        return acquired;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference AcquireUnreferencedSubmesh(BlendedStaticConstantSlots slots)
    {
        var submesh = new object();
        slots.BeginAssignment();
        slots.Acquire(Identity(submesh));
        slots.EndAssignment();
        return new WeakReference(submesh);
    }

    private static void FlipLowBit(Span<float> values, int index) =>
        values[index] = BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(values[index]) ^ 1);

    private static BlendedStaticDrawIdentity Identity(object submesh, uint placedReference = 100,
        uint externalEmittance = 200, Matrix4x4? world = null, Vector4? alpha = null, Vector4? render = null)
    {
        var sourceWorld = world ?? BaseWorld;
        return new BlendedStaticDrawIdentity(submesh, placedReference, externalEmittance, in sourceWorld,
            alpha ?? BaseAlpha, render ?? BaseRender);
    }
}
