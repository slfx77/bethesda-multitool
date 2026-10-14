using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Synthetic checks of the wearer meshes' hardpoint tables (BoS level plan, slice S9c) on
///     <see cref="BosMeshHardpointFixture" />: an asymmetric frame read as H = [X | Y | Z | T] COLUMNS (its transpose
///     differs) on both consoles, the all-zero entry, a bone outside 0..63, the 32-entry extent, the Xbox locator
///     <c>+0xA5</c> against the decoy bytes <c>+0xA4</c> and <c>+0xA6</c>, and the refusals of both readers. Expected
///     values are written out from the reports (TestOutput/bos-anm-re-20261013, bos-xbox-hardpoints-re-20261013 and
///     their verifications), never read back from the code under test.
/// </summary>
public sealed class BosMeshHardpointTests
{
    private const double Tolerance = 1e-12;

    /// <summary>The fixture's PS2 table offset: the first qword after a one-submesh offset table (0x28 + 8).</summary>
    private const int Ps2Table = 48;

    /// <summary>
    ///     ⚑ Entry 0 (bone 1, X (0, 1, 0), Y (-1, 0, 0), Z (0, 0, 1), T (2, 3, 4)): H's rows are (0, -1, 0, 2), (1, 0, 0, 3),
    ///     (0, 0, 1, 4), so (1, 0, 0) lands at (2, 4, 4) and (0, 3, 1) at (-1, 3, 5). ⛔ The transpose (X, Y, Z as rows) would
    ///     put (1, 0, 0) at (2, 2, 4). Entry 1 is all zero (IsEmpty); entry 2's bone 70 lies outside the 64 palette bones
    ///     and takes the identity; entry 3 would end past the first submesh.
    /// </summary>
    [Fact]
    public void TryRead_ReadsTheFrameAsColumns()
    {
        var mesh = Mesh(BosMeshHardpointFixture.Turned, BosMeshHardpointFixture.Empty,
            BosMeshHardpointFixture.Entry(70, (1, 0, 0), (0, 1, 0), (0, 0, 1), (5, 0, 0)));

        Assert.True(BosMeshHardpoint.TryRead(mesh, 0, out var turned, out var error), error);
        AssertTurned(turned);

        Assert.True(BosMeshHardpoint.TryRead(mesh, 1, out var empty, out error), error);
        Assert.True(empty.IsEmpty);
        Assert.True(BosMeshHardpoint.TryRead(mesh, 2, out var outside, out error), error);
        Assert.Equal((70, true), (outside.Bone, outside.UsesIdentity));
        Assert.False(BosMeshHardpoint.TryRead(mesh, 3, out _, out error));
        Assert.Contains("hardpoint 3 at 204 does not end before the first submesh at 208", error, StringComparison.Ordinal);
    }

    /// <summary>⛔ A mesh whose <c>+0x22</c> is 0 holds no table (0 x 16 lies inside its 48-byte header).</summary>
    [Fact]
    public void TryRead_RefusesAMeshWithoutATable()
    {
        Assert.False(BosMeshHardpoint.TryRead(Plain(), 0, out _, out var error));
        Assert.Contains("holds no hardpoint table (+0x22 x 16 = 0 lies inside the 48-byte header)", error,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     ⛔ The 32-entry extent on the PS2: a table of 34 entries whose first submesh lies at 1,824, past the table plus
    ///     33 x 0x34 (1,764), so S9c's first bound ("the entry must end before the first submesh") would have accepted
    ///     index 32; the cap refuses it and still reads index 31.
    /// </summary>
    [Fact]
    public void TryRead_Ps2RefusesIndex32()
    {
        var mesh = Mesh(Enumerable.Repeat(BosMeshHardpointFixture.Turned, 34).ToArray());
        Assert.True(BosPs2Mesh.TryReadLayout(mesh, mesh.Length, out var offsets, out var error), error);
        Assert.Equal(1824, offsets[0]);
        Assert.True(Ps2Table + 33 * BosMeshHardpoint.EntryLength <= offsets[0]);

        Assert.True(BosMeshHardpoint.TryRead(mesh, 31, out var last, out error), error);
        Assert.Equal(31, last.Index);
        Assert.False(BosMeshHardpoint.TryRead(mesh, 32, out _, out error));
        Assert.Contains("hardpoint index 32 is past the 32-entry table (0..31; both consoles sign-extend +0x13, so " +
                        "0x80..0xFE would index backwards)", error, StringComparison.Ordinal);
    }

    /// <summary>
    ///     ⚑ The Xbox table at <c>16 x +0xA5</c> (256 here) holds the same entries as the PS2 twin and decodes them the
    ///     same way: entry 0 read as COLUMNS (the transpose differs), entry 1 empty, entry 2 on the identity; read through
    ///     the platform overload it is the same record, and equal to the PS2 reader's record of the same bytes.
    /// </summary>
    [Fact]
    public void TryReadXbox_ReadsTheFrameAsColumns()
    {
        byte[][] entries =
        [
            BosMeshHardpointFixture.Turned, BosMeshHardpointFixture.Empty,
            BosMeshHardpointFixture.Entry(70, (1, 0, 0), (0, 1, 0), (0, 0, 1), (5, 0, 0))
        ];
        var xbox = BosMeshHardpointFixture.XboxWearer(entries);

        Assert.True(BosMeshHardpoint.TryReadXbox(xbox, 0, out var turned, out var error), error);
        AssertTurned(turned);
        Assert.True(BosMeshHardpoint.TryReadXbox(xbox, 1, out var empty, out error), error);
        Assert.True(empty.IsEmpty);
        Assert.True(BosMeshHardpoint.TryReadXbox(xbox, 2, out var outside, out error), error);
        Assert.Equal((70, true), (outside.Bone, outside.UsesIdentity));

        Assert.True(BosMeshHardpoint.TryRead(BosPlatform.Xbox, xbox, 0, out var dispatched, out error), error);
        Assert.Equal(turned, dispatched);
        Assert.True(BosMeshHardpoint.TryRead(BosPlatform.Ps2, Mesh(entries), 0, out var twin, out error), error);
        Assert.Equal(twin, turned);
    }

    /// <summary>
    ///     ⚑ The locator control as a unit test: decoy 32-entry tables at <c>16 x +0xA4</c> (256, bones 9 and 9) and
    ///     <c>16 x +0xA6</c> (3,840, bones 7 and 7) beside the real one at <c>16 x +0xA5</c> (2,048, bones 1 and 2). Only
    ///     the real one is read (the shipped code: +0xA5 on 64 of 64 runs, the decoys on 0).
    /// </summary>
    [Fact]
    public void TryReadXbox_ReadsTheTableAtA5NotA4OrA6()
    {
        var real = new[]
        {
            BosMeshHardpointFixture.Turned,
            BosMeshHardpointFixture.Entry(2, (1, 0, 0), (0, 1, 0), (0, 0, 1), (6, 7, 8))
        };
        var decoyA4 = new[]
        {
            BosMeshHardpointFixture.Entry(9, (1, 0, 0), (0, 1, 0), (0, 0, 1), (90, 0, 0)),
            BosMeshHardpointFixture.Entry(9, (1, 0, 0), (0, 1, 0), (0, 0, 1), (91, 0, 0))
        };
        var decoyA6 = new[]
        {
            BosMeshHardpointFixture.Entry(7, (1, 0, 0), (0, 1, 0), (0, 0, 1), (70, 0, 0)),
            BosMeshHardpointFixture.Entry(7, (1, 0, 0), (0, 1, 0), (0, 0, 1), (71, 0, 0))
        };
        var section = BosMeshHardpointFixture.XboxWearer(real, 0x80, minimumIndexBuffer: 0xF0 * 16 + 32 * 0x34);
        section = BosMeshHardpointFixture.WithXboxTable(section, BosXboxMesh.VariantTableQwordOffset, 0x10, decoyA4);
        section = BosMeshHardpointFixture.WithXboxTable(section, 0xA6, 0xF0, decoyA6);

        Assert.True(BosMeshHardpoint.TryReadXbox(section, 0, out var first, out var error), error);
        Assert.True(BosMeshHardpoint.TryReadXbox(section, 1, out var second, out error), error);
        Assert.Equal((1, 2), (first.Bone, second.Bone));
        Assert.Equal((2f, 3f, 4f), first.T);
        Assert.Equal((6f, 7f, 8f), second.T);
    }

    /// <summary>
    ///     ⛔ The Xbox refusals: <c>+0xA5</c> = 0 (no table); index 32 (past the 32-entry table) and 0xFE (sign-extended by
    ///     the game, so it would index backwards); a table at 176, before the segment table's end at 0xBC = 188; a shadow
    ///     header at the table + 0x600 = 1,792, inside the 32-entry table (256 to 1,920); and an index buffer at 1,800,
    ///     inside it too.
    /// </summary>
    [Fact]
    public void TryReadXbox_RefusesNoTableAnIndexPastTheTableAndAMisplacedTable()
    {
        var wearer = BosMeshHardpointFixture.XboxWearer([BosMeshHardpointFixture.Turned]);
        Assert.Equal(1936, wearer.Length);

        AssertRefused(BosMeshHardpointFixture.WithByte(wearer, BosXboxMesh.HardpointTableQwordOffset, 0), 0,
            "the mesh holds no hardpoint table (+0xA5 is 0)");
        AssertRefused(wearer, 32, "hardpoint index 32 is past the 32-entry table");
        AssertRefused(wearer, 0xFE, "hardpoint index 254 is past the 32-entry table (0..31; both consoles " +
                                    "sign-extend +0x13, so 0x80..0xFE would index backwards)");
        AssertRefused(BosMeshHardpointFixture.WithByte(wearer, BosXboxMesh.HardpointTableQwordOffset, 0x0B), 0,
            "the hardpoint table at 176 (+0xA5 x 16) starts before the segment table's end " +
            BosMeshHardpointFixture.XboxSegmentTableEnd);
        AssertRefused(BosMeshHardpointFixture.XboxWearer([BosMeshHardpointFixture.Turned], shadowSlot: (256 + 0x600) / 16),
            0, "the 32-entry hardpoint table at 256 ends at 1920, past the shadow header at +0xA7 x 16 (1792)");

        var shortBuffer = wearer.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(shortBuffer.AsSpan(BosXboxMesh.IndexBufferPointerOffset), 1800);
        AssertRefused(shortBuffer, 0, "the 32-entry hardpoint table at 256 ends at 1920, past the index buffer at +0x1C (1800)");
    }

    /// <summary>A one-triangle program-66 mesh whose vertices all take bone slot 0.</summary>
    internal static byte[] Plain()
    {
        var builder = new BosVifPacketBuilder();
        BosPs2MeshFixture.ObjectBatch(builder, BosPs2MeshFixture.Triangle(0), BosPs2MeshFixture.OpenRun(0));
        return BosPs2MeshFixture.Section([builder.Build()]);
    }

    private static byte[] Mesh(params byte[][] entries)
    {
        return BosMeshHardpointFixture.WithHardpoints(Plain(), entries);
    }

    private static void AssertTurned(BosMeshHardpoint turned)
    {
        Assert.Equal((0, 1, false, false), (turned.Index, turned.Bone, turned.IsEmpty, turned.UsesIdentity));
        var frame = turned.Frame;
        Assert.Equal((0.0, -1.0, 0.0, 2.0), (frame.R00, frame.R01, frame.R02, frame.T0));
        Assert.Equal((1.0, 0.0, 0.0, 3.0), (frame.R10, frame.R11, frame.R12, frame.T1));
        AssertPoint((2, 4, 4), frame.TransformPoint(1, 0, 0));
        AssertPoint((-1, 3, 5), frame.TransformPoint(0, 3, 1));
        var transpose = frame with
        {
            R01 = frame.R10, R02 = frame.R20, R10 = frame.R01, R12 = frame.R21, R20 = frame.R02, R21 = frame.R12
        };
        AssertPoint((2, 2, 4), transpose.TransformPoint(1, 0, 0));
    }

    private static void AssertRefused(byte[] section, int index, string reason)
    {
        Assert.False(BosMeshHardpoint.TryReadXbox(section, index, out _, out var error));
        Assert.Contains(reason, error, StringComparison.Ordinal);
    }

    private static void AssertPoint((double X, double Y, double Z) expected, (double X, double Y, double Z) actual)
    {
        Assert.Equal(expected.X, actual.X, Tolerance);
        Assert.Equal(expected.Y, actual.Y, Tolerance);
        Assert.Equal(expected.Z, actual.Z, Tolerance);
    }
}
