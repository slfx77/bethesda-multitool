using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

public sealed class BlendedStaticMaterialTableTests
{
    [Fact]
    public void MaterialIsOneHundredBytesSoEveryByteComparedIsALane()
    {
        Assert.Equal(100, Unsafe.SizeOf<BlendedMaterialPass12.Material>());
    }

    [Fact]
    public void ANewEntryHasVersionZeroAndIsNotEvaluated()
    {
        var table = new BlendedStaticMaterialTable();
        table.BeginAssignment();
        var material = table.Acquire(new object(), 0);
        table.EndAssignment();

        Assert.False(table.TryGetEvaluated(material, 1, out var version, out _));
        Assert.Equal(0ul, version);
        Assert.Equal(1, table.Count);
    }

    [Fact]
    public void SameSubmeshAndEmittanceShareAnEntryAndEitherDifferenceDoesNot()
    {
        var table = new BlendedStaticMaterialTable();
        var submesh = new object();
        table.BeginAssignment();
        var first = table.Acquire(submesh, 5);
        Assert.Equal(first, table.Acquire(submesh, 5));
        var otherEmittance = table.Acquire(submesh, 6);
        var otherSubmesh = table.Acquire(new object(), 5);
        table.EndAssignment();

        Assert.NotEqual(first, otherEmittance);
        Assert.NotEqual(first, otherSubmesh);
        Assert.NotEqual(otherEmittance, otherSubmesh);
        Assert.Equal(3, table.Count);
    }

    [Fact]
    public void VersionChangesExactlyWhenTheLanesChangeByOneBit()
    {
        var table = new BlendedStaticMaterialTable();
        table.BeginAssignment();
        var material = table.Acquire(new object(), 0);
        table.EndAssignment();
        var lanes = Lanes();
        ulong sequence = 10;
        ulong pass = 1;

        var version = table.Evaluate(material, pass, in lanes, true, ref sequence);
        Assert.Equal(11ul, version);
        Assert.Equal(11ul, sequence);

        var same = Lanes();
        Assert.Equal(version, table.Evaluate(material, ++pass, in same, true, ref sequence));
        Assert.Equal(11ul, sequence);

        for (var offset = 0; offset < 100; offset++)
        {
            var changed = Lanes();
            MemoryMarshal.AsBytes(new Span<BlendedMaterialPass12.Material>(ref changed))[offset] ^= 1;
            var before = sequence;
            var changedVersion = table.Evaluate(material, ++pass, in changed, true, ref sequence);
            Assert.Equal(before + 1, sequence);
            Assert.Equal(sequence, changedVersion);

            var restored = Lanes();
            var restoredVersion = table.Evaluate(material, ++pass, in restored, true, ref sequence);
            Assert.Equal(before + 2, restoredVersion);
            Assert.Equal(restoredVersion, table.Evaluate(material, ++pass, in restored, false, ref sequence));
        }
    }

    [Fact]
    public void NegativeZeroIsALaneChange()
    {
        var table = new BlendedStaticMaterialTable();
        table.BeginAssignment();
        var material = table.Acquire(new object(), 0);
        table.EndAssignment();
        ulong sequence = 0;
        var lanes = Lanes();
        lanes.EffectTint = new Vector4(0f, 1f, 1f, 1f);
        var first = table.Evaluate(material, 1, in lanes, true, ref sequence);
        lanes.EffectTint = new Vector4(-0f, 1f, 1f, 1f);

        Assert.NotEqual(first, table.Evaluate(material, 2, in lanes, true, ref sequence));
    }

    [Fact]
    public void EvaluationIsRememberedPerPassSerial()
    {
        var table = new BlendedStaticMaterialTable();
        table.BeginAssignment();
        var material = table.Acquire(new object(), 0);
        table.EndAssignment();
        ulong sequence = 0;
        var lanes = Lanes();

        var version = table.Evaluate(material, 7, in lanes, true, ref sequence);

        Assert.True(table.TryGetEvaluated(material, 7, out var stored, out var eligible));
        Assert.Equal(version, stored);
        Assert.True(eligible);
        Assert.False(table.TryGetEvaluated(material, 8, out _, out _));

        table.Evaluate(material, 8, in lanes, false, ref sequence);
        Assert.True(table.TryGetEvaluated(material, 8, out stored, out eligible));
        Assert.Equal(version, stored);
        Assert.False(eligible);
        Assert.False(table.TryGetEvaluated(material, 7, out _, out _));
    }

    [Fact]
    public void PassSerialZeroIsNotMistakenForAnEvaluation()
    {
        var table = new BlendedStaticMaterialTable();
        table.BeginAssignment();
        var material = table.Acquire(new object(), 0);
        table.EndAssignment();

        Assert.False(table.TryGetEvaluated(material, 0, out _, out _));
    }

    /// <summary>
    ///     With two assignments kept, an entry and its version survive one assignment that does not acquire it,
    ///     so the blocks written under that version stay current when the live view's batch returns.
    /// </summary>
    [Fact]
    public void WithTwoAssignmentsKeptAnEntryOutlivesOneAssignmentThatDoesNotAcquireIt()
    {
        var table = new BlendedStaticMaterialTable(assignmentsKept: 2);
        var liveView = new object();
        table.BeginAssignment();
        var entry = table.Acquire(liveView, 0);
        table.EndAssignment();
        ulong sequence = 0;
        var lanes = Lanes();
        var version = table.Evaluate(entry, 1, in lanes, true, ref sequence);

        table.BeginAssignment();
        table.Acquire(new object(), 0);
        table.EndAssignment();

        table.BeginAssignment();
        Assert.Equal(entry, table.Acquire(liveView, 0));
        table.EndAssignment();
        Assert.Equal(version, table.Evaluate(entry, 2, in lanes, true, ref sequence));

        table.BeginAssignment();
        table.EndAssignment();
        table.BeginAssignment();
        table.EndAssignment();
        Assert.Equal(0, table.Count);
    }

    [Fact]
    public void AFreedIndexReturnsAtVersionZeroAndNotEvaluated()
    {
        var table = new BlendedStaticMaterialTable();
        var kept = new object();
        table.BeginAssignment();
        table.Acquire(kept, 0);
        var dropped = table.Acquire(new object(), 0);
        table.EndAssignment();
        ulong sequence = 0;
        var lanes = Lanes();
        table.Evaluate(dropped, 3, in lanes, true, ref sequence);

        table.BeginAssignment();
        table.Acquire(kept, 0);
        table.EndAssignment();
        Assert.Equal(1, table.Count);
        Assert.Throws<InvalidOperationException>(() => table.TryGetEvaluated(dropped, 3, out _, out _));

        table.BeginAssignment();
        table.Acquire(kept, 0);
        var reused = table.Acquire(new object(), 0);
        table.EndAssignment();

        Assert.Equal(dropped, reused);
        Assert.False(table.TryGetEvaluated(reused, 3, out var version, out _));
        Assert.Equal(0ul, version);
        Assert.Equal(sequence + 1, table.Evaluate(reused, 3, in lanes, true, ref sequence));
    }

    [Fact]
    public void EndAssignmentDropsTheSubmeshOfAFreedEntry()
    {
        var table = new BlendedStaticMaterialTable();
        var weak = AcquireUnreferencedSubmesh(table);

        table.BeginAssignment();
        table.EndAssignment();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.False(weak.IsAlive);
        Assert.Equal(0, table.Count);
    }

    [Fact]
    public void ClearFreesEveryEntry()
    {
        var table = new BlendedStaticMaterialTable();
        var submesh = new object();
        table.BeginAssignment();
        var material = table.Acquire(submesh, 0);
        table.Acquire(new object(), 0);
        table.EndAssignment();
        ulong sequence = 0;
        var lanes = Lanes();
        table.Evaluate(material, 1, in lanes, true, ref sequence);

        table.Clear();

        Assert.Equal(0, table.Count);
        table.BeginAssignment();
        var again = table.Acquire(submesh, 0);
        table.EndAssignment();
        Assert.Equal(0, again);
        Assert.False(table.TryGetEvaluated(again, 1, out var version, out _));
        Assert.Equal(0ul, version);
    }

    [Fact]
    public void GrowthKeepsEveryEntry()
    {
        var table = new BlendedStaticMaterialTable();
        var submeshes = new object[500];
        var materials = new int[submeshes.Length];
        ulong sequence = 0;
        table.BeginAssignment();
        for (var i = 0; i < submeshes.Length; i++)
        {
            submeshes[i] = new object();
            materials[i] = table.Acquire(submeshes[i], (uint)i);
            var lanes = Lanes();
            lanes.NormalIndex = (uint)i;
            table.Evaluate(materials[i], 1, in lanes, true, ref sequence);
        }
        table.EndAssignment();

        Assert.Equal(submeshes.Length, table.Count);
        table.BeginAssignment();
        for (var i = 0; i < submeshes.Length; i++)
        {
            Assert.Equal(materials[i], table.Acquire(submeshes[i], (uint)i));
            Assert.True(table.TryGetEvaluated(materials[i], 1, out var version, out _));
            Assert.Equal((ulong)i + 1, version);
        }
        table.EndAssignment();
    }

    /// <summary>
    ///     A staged build reserves by beginning an assignment that it never ends. Begun assignments free no entry,
    ///     their acquisitions count for the next commit, and the committed entry keeps its version throughout.
    /// </summary>
    [Fact]
    public void AnAssignmentThatIsNeverEndedFreesNoEntry()
    {
        var table = new BlendedStaticMaterialTable(assignmentsKept: 2);
        var committed = new object();
        var entry = Commit(table, committed)[0];
        ulong sequence = 0;
        var lanes = Lanes();
        var version = table.Evaluate(entry, 1, in lanes, true, ref sequence);

        table.BeginAssignment();
        table.Acquire(new object(), 0);
        table.BeginAssignment();
        table.Acquire(new object(), 0);

        Assert.Equal(3, table.Count);
        Assert.True(table.TryGetEvaluated(entry, 1, out var stored, out _));
        Assert.Equal(version, stored);

        // Near miss: an assignment counted at its begin would make the first abandoned entry two commits old here.
        Commit(table, committed);
        Assert.Equal(3, table.Count);
        Assert.True(table.TryGetEvaluated(entry, 1, out stored, out _));
        Assert.Equal(version, stored);
    }

    [Fact]
    public void AnEntryOfAnAbandonedAssignmentIsFreedAtTheThirdCommitWithoutIt()
    {
        var table = new BlendedStaticMaterialTable(assignmentsKept: 2);
        var kept = new object();
        Commit(table, kept);

        table.BeginAssignment();
        var abandoned = table.Acquire(new object(), 7);
        ulong sequence = 0;
        var lanes = Lanes();
        var version = table.Evaluate(abandoned, 1, in lanes, true, ref sequence);

        Commit(table, kept);
        Assert.True(table.TryGetEvaluated(abandoned, 1, out var stored, out _));
        Assert.Equal(version, stored);
        Commit(table, kept);
        Assert.True(table.TryGetEvaluated(abandoned, 1, out stored, out _));
        Assert.Equal(version, stored);
        Commit(table, kept);

        Assert.Equal(1, table.Count);
        Assert.Throws<InvalidOperationException>(() => table.TryGetEvaluated(abandoned, 1, out _, out _));
    }

    // One committed assignment of these submeshes at external emittance 0, in order; returns their entries.
    private static int[] Commit(BlendedStaticMaterialTable table, params object[] submeshes)
    {
        table.BeginAssignment();
        var acquired = submeshes.Select(submesh => table.Acquire(submesh, 0)).ToArray();
        table.EndAssignment();
        return acquired;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference AcquireUnreferencedSubmesh(BlendedStaticMaterialTable table)
    {
        var submesh = new object();
        table.BeginAssignment();
        table.Acquire(submesh, 0);
        table.EndAssignment();
        return new WeakReference(submesh);
    }

    private static BlendedMaterialPass12.Material Lanes() => new()
    {
        TextureState = new Vector4(1f, 0f, 0.5f, 0.25f),
        Specular = new Vector4(0.1f, 0.2f, 0.3f, 0f),
        EffectTint = new Vector4(1f, 1f, 1f, 1f),
        EffectFalloff = new Vector4(0f, 1f, 0f, 1f),
        EnvMap = new Vector4(0.5f, 0.5f, 0.5f, 0f),
        UvOffset = new Vector2(0.125f, 0.375f),
        NormalIndex = 3,
        AuxiliaryIndex = 4,
        GradientIndex = 5,
    };
}
