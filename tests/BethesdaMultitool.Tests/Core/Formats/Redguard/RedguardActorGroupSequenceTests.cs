using System.Text;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Tests.Helpers;
using Xunit;
using static BethesdaMultitool.Tests.Helpers.RedguardAnimationTestData;

namespace BethesdaMultitool.Tests.Core.Formats.Redguard;

public sealed class RedguardActorGroupSequenceTests
{
    [Fact]
    public void OriginalPacketOrderKeepsHoldsMeshChangesAndAnInteriorLoop()
    {
        var actor = Actor(
            new Group(3, 0x0103, [Entry(0, 1), Entry(0, 1), Entry(3, 6), Entry(0, 2), Entry(2, 1)]),
            new Group(4, 1, [Entry(2, 2), Entry(12, 20), Entry(0, 3), Entry(1, 0)]));
        var groups = RedguardActorGroupSequence.Read(actor, TestContext.Current.CancellationToken);
        Assert.Equal(new ushort[] { 3, 4 }, groups.Select(group => group.GroupId));
        Assert.Equal(3, groups[0].TicksPerFrame);
        Assert.Equal(1, groups[0].LoopStartFrame);
        Assert.Equal(new[] { ("first", 1, 1), ("first", 1, 1), ("second", 0, 2) },
            groups[0].Frames.Select(frame => (frame.Stem, frame.Frame, frame.FlatIndex)));
        Assert.Null(groups[1].LoopStartFrame);
        Assert.Equal(new RedguardRgmRestFrame(1, "second", 1, 3), Assert.Single(groups[1].Frames));
    }

    [Fact]
    public void UnsupportedGroupsLeaveIndependentForwardGroupsAvailable()
    {
        var actor = Actor(
            new Group(2, 1, [Entry(0, 0), Entry(2, 1)]), // Control-only cycle after a pose.
            new Group(3, 1, [Entry(0, 0), Entry(12, 2), Entry(1, 0)]), // Timer opcode.
            new Group(4, 0, [Entry(0, 0), Entry(1, 0)]),
            new Group(5, 1, [Entry(0, 4), Entry(1, 0)]), // Past second RAAN mesh.
            new Group(6, 1, [Entry(0, 0), Entry(2, 4)]), // Past last instruction.
            new Group(7, 1, [Entry(0, 0)]), // Missing termination.
            new Group(8, 1, [Entry(0, 0), Entry(1, 0)]),
            new Group(8, 1, [Entry(0, 1), Entry(1, 0)]),
            new Group(9, 1, [Entry(0, 2), Entry(1, 0)]));
        var sequence = Assert.Single(RedguardActorGroupSequence.Read(actor, TestContext.Current.CancellationToken));
        Assert.Equal((ushort)9, sequence.GroupId);
        Assert.Null(sequence.LoopStartFrame);
    }

    [Theory]
    [InlineData("", 12)]
    [InlineData("[system]\nnormal_frame_rate=0", 12)]
    [InlineData("[screen]\nnormal_frame_rate=70\n[system]\nnormal_frame_rate=16", 16)]
    [InlineData("[system]\nnormal_frame_rate=-1", null)]
    [InlineData("[system]\nnormal_frame_rate=8388608", null)]
    public void ClockUsesTheOriginalSystemSetting(string ini, int? expected) =>
        Assert.Equal(expected, RedguardActorGroupSequence.NominalTicksPerSecond(Encoding.Latin1.GetBytes(ini)));

    private static RedguardRgmAnimatedObject Actor(params Group[] groups)
    {
        var chunks = Chunks(new AnimatedObject("SAMPLE",
            [(@"3dart\first.3d", 2), (@"3dart\second.3d", 2)], groups));
        var table = RedguardRgmAnimations.Read(chunks.Rahd, chunks.Raan, chunks.Ragr, TestContext.Current.CancellationToken);
        return Assert.Single(table.Objects);
    }
}

[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class RedguardActorGroupSequenceRetailTests
{
    [Fact]
    public void IslandAvikHasAStillIdleAndAFifteenFrameLoopInItsFirstMesh()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Redguard();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Redguard"));
        var path = Path.Combine(root, "maps", "ISLAND.RGM");
        var map = RedguardRgmFile.Parse(File.ReadAllBytes(path), "ISLAND.RGM");
        var actor = Assert.IsType<RedguardRgmAnimatedObject>(map.Animations.Find("AVIK"));
        var groups = RedguardActorGroupSequence.Read(actor, TestContext.Current.CancellationToken);
        // The original ISLAND.RGM records at 0x5C9BD and 0x5C9D3 select these frames.
        var idle = Assert.Single(groups, group => group.GroupId == 0);
        Assert.Equal(0, idle.LoopStartFrame);
        Assert.Equal(new RedguardRgmRestFrame(0, "avika001", 1, 1), Assert.Single(idle.Frames));
        var moving = Assert.Single(groups, group => group.GroupId == 1);
        Assert.Equal(1, moving.TicksPerFrame);
        Assert.Equal(0, moving.LoopStartFrame);
        Assert.Equal(Enumerable.Range(35, 15), moving.Frames.Select(frame => frame.Frame));
        Assert.All(moving.Frames, frame => Assert.Equal("avika001", frame.Stem));
    }
}
