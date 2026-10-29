using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Tests.Helpers;
using Xunit;
using static BethesdaMultitool.Tests.Helpers.RedguardAnimationTestData;

namespace BethesdaMultitool.Tests.Core.Formats.Redguard;

/// <summary>
///     A Redguard map's animation table and each actor's rest frame (RG-3DC R8; RG.EXE 0x9225D, 0x912C4, 0x1A0D7 and
///     0x1A434, verifier C6): RAGR group 0's first kind-0 entry, after the kind-3 steps a fresh state consumes, names a flat
///     index into the frame table built one item per RAAN frame in RAAN order. Every fixture is written by
///     <see cref="RedguardAnimationTestData" /> and every expected frame is worked out by hand; each rule has the near miss
///     that must fail.
/// </summary>
public sealed class RedguardRgmAnimationsTests
{
    /// <summary>
    ///     AVIK owns two RAAN meshes, avika001 (4 frames) and avika002 (3 frames), so the flat table is (0, 0..3) then
    ///     (1, 0..2). Its first RAGR record is group 1, whose first entry names flat 0; group 0 comes second: a step (kind 3,
    ///     value 99), then the frame entry flat 5 = avika002 frame 1. Near misses: the first STORED record (group 1) gives
    ///     avika001 frame 0; the first entry regardless of kind names flat 99, past the table; flat 5 read as a frame of the
    ///     first mesh lies past its 4 frames.
    /// </summary>
    [Fact]
    public void RestFrame_IsGroupZerosFirstFrameEntry_ThroughTheFlatFrameTable()
    {
        AnimatedObject avik = new("AVIK", [("3dart\\avika001.3d", 4), ("3dart\\avika002.3d", 3)],
        [
            new Group(1, 0x0103, [Entry(0, 0)]),
            new Group(0, 0x0102, [Entry(3, 99), Entry(0, 5), Entry(0, 2)])
        ]);
        var (rahd, raan, ragr) = Chunks(avik);

        var table = RedguardRgmAnimations.Read(rahd, raan, ragr, TestContext.Current.CancellationToken);

        Assert.False(table.IsRefused);
        var animated = Assert.Single(table.Objects);
        Assert.Equal(("AVIK", 2, 2), (animated.Label, animated.Meshes.Count, animated.Groups.Count));
        Assert.Equal(2, animated.Groups[1].DelayByte);
        Assert.Equal(new RedguardRgmRestFrame(1, "avika002", 1, 5), animated.RestFrame);
        Assert.Null(animated.RestFrameReason);

        // Near misses, each run through the production reader. The first STORED record: with group 0 stored first the
        // rest frame is the same, so the order of the records does not choose it (group 1 first would give avika001
        // frame 0 here).
        var swapped = RestFrameOf(avik with { Groups = [avik.Groups[1], avik.Groups[0]] });
        Assert.Equal(animated.RestFrame, swapped.RestFrame);
        Assert.NotEqual(new RedguardRgmRestFrame(0, "avika001", 0, 0), swapped.RestFrame);

        // The first entry regardless of kind: the kind-3 entry's value read as a frame entry names flat 99, which the
        // reader refuses as past the 7-frame table.
        var stepAsFrame = RestFrameOf(avik with { Groups = [avik.Groups[0], new Group(0, 0x0102, [Entry(0, 99)])] });
        Assert.Null(stepAsFrame.RestFrame);
        Assert.Contains("flat frame 99, past the object's 7-frame table", stepAsFrame.RestFrameReason,
            StringComparison.Ordinal);

        // Flat 5 read as a frame of the first mesh: with avika001 alone (4 frames) flat 5 is refused.
        var firstMeshOnly = RestFrameOf(avik with { Meshes = [avik.Meshes[0]] });
        Assert.Null(firstMeshOnly.RestFrame);
        Assert.Contains("flat frame 5, past the object's 4-frame table", firstMeshOnly.RestFrameReason,
            StringComparison.Ordinal);
        Assert.Equal("avika002", RedguardRgmAnimations.Stem("3dart\\avika002.3d"));
        Assert.Equal("cyrsa004", RedguardRgmAnimations.Stem("cyrsa004.3dc"));
    }

    /// <summary>
    ///     Test 13 (design review D13): what RG.EXE refuses at load is refused per object, each with its reason: a group id
    ///     above 0xB1 (0x441), an id stored twice (0x442), no group 0, a group 0 whose delay byte is 0, another kind before
    ///     the first frame entry, no frame entry, a flat index past the table. Near misses: id 0xB1 itself is accepted, and
    ///     a delay byte in word 2's HIGH byte alone (0x0100) still reads as 0.
    /// </summary>
    [Theory]
    [InlineData("B2", "0x441")]
    [InlineData("twice", "0x442")]
    [InlineData("nogroup0", "no RAGR group 0")]
    [InlineData("delay0", "delay byte is 0")]
    [InlineData("kind1", "is kind 1")]
    [InlineData("noframe", "holds no frame entry")]
    [InlineData("past", "past the object's 3-frame table")]
    public void RestFrame_RefusesWhatRgExeRefuses_WithTheReason(string shape, string reason)
    {
        Group[] groups = shape switch
        {
            "B2" => [new Group(0, 1, [Entry(0, 0)]), new Group(0xB2, 1, [Entry(0, 0)])],
            "twice" => [new Group(0, 1, [Entry(0, 0)]), new Group(4, 1, []), new Group(4, 1, [])],
            "nogroup0" => [new Group(1, 1, [Entry(0, 0)])],
            "delay0" => [new Group(0, 0x0100, [Entry(0, 0)])],
            "kind1" => [new Group(0, 1, [Entry(3, 0), Entry(1, 0), Entry(0, 0)])],
            "noframe" => [new Group(0, 1, [Entry(3, 0)])],
            _ => [new Group(0, 1, [Entry(0, 3)])]
        };
        var (rahd, raan, ragr) = Chunks(new AnimatedObject("ACTOR", [("actor.3d", 3)], groups));

        var table = RedguardRgmAnimations.Read(rahd, raan, ragr, TestContext.Current.CancellationToken);

        Assert.False(table.IsRefused);
        var animated = Assert.Single(table.Objects);
        Assert.Null(animated.RestFrame);
        Assert.Contains(reason, animated.RestFrameReason, StringComparison.Ordinal);

        var (r1, r2, r3) = Chunks(new AnimatedObject("ACTOR", [("actor.3d", 3)],
            [new Group(0, 1, [Entry(0, 2)]), new Group(0xB1, 1, [])]));
        Assert.Equal(2, Assert.Single(RedguardRgmAnimations.Read(r1, r2, r3, TestContext.Current.CancellationToken).Objects)
            .RestFrame!.Frame);
    }

    /// <summary>
    ///     Test 14 (design review D14): the table is refused WHOLE, with its reason, when two RAHD objects share a label
    ///     (no MPOB row could name one of them), when an object's RAGR walk leaves a gap in the chunk, and when a RAAN
    ///     offset is not the running position. A map whose objects own no RAAN entry reads as an empty, valid table and
    ///     never walks RAGR (garbage there is accepted). Near miss: the same objects under distinct labels read.
    /// </summary>
    [Fact]
    public void Table_IsRefusedWhole_OnRepeatedLabelsAndBrokenWalks_AndEmptyWithoutAnimatedObjects()
    {
        var token = TestContext.Current.CancellationToken;
        AnimatedObject first = new("AVIK", [("avika001.3d", 2)], [new Group(0, 1, [Entry(0, 1)])]);
        AnimatedObject twin = new("AVIK", [("avika002.3d", 2)], [new Group(0, 1, [Entry(0, 0)])]);
        var (rahd, raan, ragr) = Chunks(first, twin);
        var repeated = RedguardRgmAnimations.Read(rahd, raan, ragr, token);
        Assert.True(repeated.IsRefused);
        Assert.Empty(repeated.Objects);
        Assert.Contains("repeats the label 'AVIK'", repeated.Reason, StringComparison.Ordinal);

        var (d1, d2, d3) = Chunks(first, twin with { Label = "COYLE" });
        var distinct = RedguardRgmAnimations.Read(d1, d2, d3, token);
        Assert.False(distinct.IsRefused);
        Assert.Equal(2, distinct.Objects.Count);
        Assert.Same(distinct.Objects[1], distinct.Find("COYLE"));
        Assert.Null(distinct.Find("coyle"));

        var gapped = RedguardRgmAnimations.Read(d1, d2, [.. d3, 7, 7], token);
        Assert.True(gapped.IsRefused);
        Assert.Contains("RAGR walks end at", gapped.Reason, StringComparison.Ordinal);

        var shiftedRahd = d1.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(shiftedRahd.AsSpan(8 + ObjectRecordLength + 41), 1);
        var shifted = RedguardRgmAnimations.Read(shiftedRahd, d2, d3, token);
        Assert.True(shifted.IsRefused);
        Assert.Contains("is not the running position", shifted.Reason, StringComparison.Ordinal);

        var (s1, _, _) = Chunks(new AnimatedObject("STILL", [], []));
        var empty = RedguardRgmAnimations.Read(s1, [], [1, 2, 3], token);
        Assert.False(empty.IsRefused);
        Assert.Empty(empty.Objects);
    }

    /// <summary>
    ///     The map file carries the table (<see cref="RedguardRgmFile.Animations" />), and an MPOB row is the actor of the
    ///     object its name matches, ordinal and exact, only when it names no mesh: AVIK's row (no mesh) is AVIK's actor; a
    ///     row naming AVIK with a mesh keeps its mesh; a row named "avik" matches nothing.
    /// </summary>
    [Fact]
    public void Map_CarriesTheTable_AndAnActorIsARowNamingNoMesh()
    {
        AnimatedObject avik = new("AVIK", [("avika001.3d", 3)], [new Group(0, 1, [Entry(3, 1), Entry(0, 2)])]);
        var objects = Objects(("AVIK", "", false), ("AVIK", "DOOR.3D", true), ("avik", "", false));
        var map = RedguardRgmFile.Parse(Rgm([avik], ("MPOB", objects)), "ACTORS.RGM");

        Assert.False(map.Animations.IsRefused);
        var actor = map.Animations.ActorFor(map.Placements[0]);
        Assert.NotNull(actor);
        Assert.Equal(new RedguardRgmRestFrame(0, "avika001", 2, 2), actor.RestFrame);
        Assert.Null(map.Animations.ActorFor(map.Placements[1]));
        Assert.Null(map.Animations.ActorFor(map.Placements[2]));
        Assert.Equal(3, Assert.Single(map.AnimationMeshes).FrameCount);
    }

    /// <summary>
    ///     A million declared frames need no million-entry table. Pin both sides of a mesh boundary, the last frame
    ///     and the first missing frame, while bounding allocations independently of the declared frame total.
    /// </summary>
    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(255, 1, 0)]
    [InlineData(1044479, 4095, 254)]
    [InlineData(1044480, -1, -1)]
    public void RestFrame_MapsLargeFlatIndicesWithoutExpandingFrames(int flat, int expectedMesh, int expectedFrame)
    {
        var meshes = Enumerable.Range(0, 4096).Select(index =>
            new RedguardRgmAnimationMesh(0, $"mesh{index}.3d", 1, 255, 'N')).ToArray();
        RedguardRgmAnimationGroup[] groups = [new(0, 1, 0, [Entry(0, flat)])];
        var before = GC.GetAllocatedBytesForCurrentThread();
        var rest = RedguardRgmAnimations.RestFrame(meshes, groups, out var reason,
            TestContext.Current.CancellationToken);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.True(allocated < 128 * 1024, $"Rest-frame lookup allocated {allocated} bytes for one selected index.");
        if (expectedMesh < 0)
        {
            Assert.Null(rest);
            Assert.Equal("group 0's first frame entry names flat frame 1044480, past the object's 1044480-frame table",
                reason);
        }
        else
        {
            Assert.Equal(new RedguardRgmRestFrame(expectedMesh, $"mesh{expectedMesh}", expectedFrame, flat), rest);
            Assert.Null(reason);
        }
    }

    /// <summary>
    ///     Sixty-four aliased RAGR starts must be refused before sixty-four entry-array copies are made. The source
    ///     contains one 4096-entry walk; the old late overlap check allocated more than a megabyte from that walk.
    /// </summary>
    [Fact]
    public void Table_RejectsAliasedGroupWalksBeforeAllocatingTheirEntries()
    {
        var steps = Enumerable.Repeat(Entry(3, 0), 4095).Append(Entry(0, 0)).ToArray();
        var objects = Enumerable.Range(0, 64).Select(index => new AnimatedObject($"A{index:D3}",
            [("a.3d", 1)], [new Group(0, 1, steps)])).ToArray();
        var (rahd, raan, ragr) = Chunks(objects);
        var firstEnd = BinaryPrimitives.ReadInt32LittleEndian(rahd.AsSpan(8 + ObjectRecordLength + 49));
        ragr = ragr[..firstEnd];
        for (var index = 0; index < objects.Length; index++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(rahd.AsSpan(8 + index * ObjectRecordLength + 49), 0);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        var table = RedguardRgmAnimations.Read(rahd, raan, ragr, TestContext.Current.CancellationToken);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.True(table.IsRefused);
        Assert.Empty(table.Objects);
        Assert.Contains("RAGR walks leave a gap or overlap at 0", table.Reason, StringComparison.Ordinal);
        Assert.True(allocated < 256 * 1024, $"Refusing aliased walks allocated {allocated} bytes.");
    }

    /// <summary>Object order need not be RAGR storage order; distinct walks retain their own rest frames.</summary>
    [Fact]
    public void Table_AcceptsDisjointGroupWalksInAnotherObjectOrder()
    {
        var (rahd, raan, ragr) = Chunks(
            new AnimatedObject("FIRST", [("a.3d", 2)], [new Group(0, 1, [Entry(0, 0)])]),
            new AnimatedObject("SECOND", [("b.3d", 2)], [new Group(0, 1, [Entry(0, 1)])]));
        var secondOffset = BinaryPrimitives.ReadInt32LittleEndian(rahd.AsSpan(8 + ObjectRecordLength + 49));
        BinaryPrimitives.WriteInt32LittleEndian(rahd.AsSpan(8 + 49), secondOffset);
        BinaryPrimitives.WriteInt32LittleEndian(rahd.AsSpan(8 + ObjectRecordLength + 49), 0);

        var table = RedguardRgmAnimations.Read(rahd, raan, ragr, TestContext.Current.CancellationToken);

        Assert.False(table.IsRefused);
        Assert.Equal(new RedguardRgmRestFrame(0, "a", 1, 1), table.Objects[0].RestFrame);
        Assert.Equal(new RedguardRgmRestFrame(0, "b", 0, 0), table.Objects[1].RestFrame);
    }

    /// <summary>A canceled pre-pass stops even before an empty table, and direct rest-frame lookup observes its token.</summary>
    [Fact]
    public void TableAndRestFrame_ObserveCancellationBeforeScanning()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var (rahd, raan, ragr) = Chunks(new AnimatedObject("EMPTY", [], []));
        Assert.Throws<OperationCanceledException>(() =>
            RedguardRgmAnimations.Read(rahd, raan, ragr, cancellation.Token));
        Assert.Throws<OperationCanceledException>(() =>
            RedguardRgmAnimations.RestFrame([], [], out _, cancellation.Token));
    }

    /// <summary>The one object a single-object table reads, through the production reader.</summary>
    private static RedguardRgmAnimatedObject RestFrameOf(AnimatedObject animated)
    {
        var (rahd, raan, ragr) = Chunks(animated);
        var table = RedguardRgmAnimations.Read(rahd, raan, ragr, TestContext.Current.CancellationToken);
        Assert.False(table.IsRefused);
        return Assert.Single(table.Objects);
    }

    /// <summary>MPOB rows (66 bytes: type +4, object name +6, mesh name +15, has-mesh +24).</summary>
    private static byte[] Objects(params (string Name, string Mesh, bool HasMesh)[] rows)
    {
        var payload = new byte[4 + 66 * rows.Length];
        BinaryPrimitives.WriteInt32LittleEndian(payload, rows.Length);
        for (var i = 0; i < rows.Length; i++)
        {
            var row = payload.AsSpan(4 + 66 * i, 66);
            BinaryPrimitives.WriteUInt16LittleEndian(row[4..], 1);
            Encoding.ASCII.GetBytes(rows[i].Name).CopyTo(row[6..]);
            Encoding.ASCII.GetBytes(rows[i].Mesh).CopyTo(row[15..]);
            BinaryPrimitives.WriteUInt16LittleEndian(row[24..], rows[i].HasMesh ? (ushort)1 : (ushort)0);
        }

        return payload;
    }
}
