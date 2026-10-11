using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Synthetic vectors for <see cref="BosWorldFile" /> (implementation plan S1): a hand-built world section per console
///     (<see cref="BosWorldFixture" />) parses into the structures docs/formats/bos-level-worlds.md describes, every
///     header offset past the end is refused, hostile tables are refused rather than read out of bounds, and the
///     kd bound rule and the region census can each be shown to fail.
/// </summary>
public sealed class BosWorldFileTests
{
    private const string Name = "SYNTH";

    [Theory]
    [InlineData(BosPlatform.Ps2)]
    [InlineData(BosPlatform.Xbox)]
    internal void Parse_ReadsAHandBuiltWorld(BosPlatform platform)
    {
        var fixture = BosWorldFixture.Build(platform);
        var world = BosWorldFile.Parse(fixture.Bytes, platform, Name);

        Assert.Equal(3, world.Header.ElementCount);
        Assert.Equal(720f, world.Header.TextureCellSize);
        Assert.Equal(0, world.Header.NonZeroReservedBytes);

        // Elements: 0 and 1 share one payload, 2 is water; fields as stored.
        Assert.Equal([1, 4, 7], world.Elements.Select(e => (int)e.PositionX));
        Assert.Equal([3, 6, 9], world.Elements.Select(e => (int)e.PositionZ));
        Assert.Equal(world.Elements[0].PayloadOffset, world.Elements[1].PayloadOffset);
        Assert.True(world.Elements[0].IsAxisAligned);
        Assert.Equal(3, world.Elements[0].RotationCode);
        Assert.False(world.Elements[1].IsAxisAligned);
        Assert.Equal(32767, world.Elements[1].Cosine);
        Assert.True(world.Elements[2].IsWater);
        Assert.All(world.Elements, e => Assert.True(e.ReservedBytesZero));

        // Payloads: one shared packet or mesh record, one water record with no neighbours.
        var water = Assert.Single(world.Payloads.WaterRecords);
        Assert.Equal(fixture.Layout.Water, water.Offset);
        Assert.Equal(-1, water.NeighbourPlusX);
        Assert.Equal(128, water.Block10.Length);
        if (platform == BosPlatform.Ps2)
        {
            var packet = Assert.Single(world.Payloads.Packets);
            Assert.Equal(new BosPs2WorldPacket(fixture.Layout.Payload, 2), packet);
            Assert.Empty(world.Payloads.MeshRecords);
        }
        else
        {
            var mesh = Assert.Single(world.Payloads.MeshRecords);
            Assert.Equal(new BosXboxWorldMeshRecord(fixture.Layout.Payload, fixture.Layout.VertexBlock, 3,
                fixture.Layout.IndexBuffer, 3), mesh);
            Assert.Empty(world.Payloads.Packets);
        }

        // Ground: one record, its patch's samples raw, one cell listing record 0.
        var record = Assert.Single(world.Ground.Records);
        Assert.Equal(10, record.BaseHeight);
        var patch = Assert.Single(world.Ground.Patches);
        Assert.Equal(fixture.Layout.Patch, patch.Offset);
        Assert.Equal((2, 2, 5), (patch.Width, patch.Height, (int)patch.Word12));
        Assert.Equal(BosWorldFixture.PatchSamples.Count * 2, patch.Samples.Length);
        Assert.Equal([0], Assert.Single(world.Ground.CellLists).Select(i => (int)i));

        // Texture cells: 5050 has a chunk, 5051 none; the pack the cells imply is 6,144 bytes.
        Assert.Equal(
            [new BosWorldTextureCell(5050, 2048, 4096), new BosWorldTextureCell(5051, 0, 0)],
            world.TextureCells);
        Assert.Equal(BosWorldFixture.PackLength, world.PackLengthFromCells());

        // Raw regions: the bytes at 0xB8 up to the shadow mask, the mask itself, the automap's own extent.
        Assert.Equal(BosWorldFixture.RegionB8Length, world.RegionB8.Length);
        Assert.Equal(0xA0, world.RegionB8.Span[0]);
        Assert.Equal(BosWorldFixture.ShadowMaskLength, world.ShadowMask.Length);
        Assert.Equal(platform == BosPlatform.Ps2 ? 0x50 : 0x38 + 1024 + 4, world.Automap.Length);
    }

    [Theory]
    [InlineData(BosPlatform.Ps2)]
    [InlineData(BosPlatform.Xbox)]
    internal void KdTree_PutsEveryElementInOneLeafAndHoldsItsBounds(BosPlatform platform)
    {
        var world = BosWorldFile.Parse(BosWorldFixture.Build(platform).Bytes, platform, Name);
        var tree = world.KdTree;

        Assert.Equal(3, tree.Nodes.Count);
        Assert.False(tree.Nodes[0].IsLeaf);
        Assert.Equal((1, 2), (tree.Nodes[0].FirstChild, tree.Nodes[0].SecondChild));
        Assert.Equal([1, 1, 2], tree.LeafOfElement);
        Assert.Equal((0, 0), (tree.ElementsInNoLeaf, tree.ElementsInSeveralLeaves));
        Assert.True(tree.TilesItsExtent);

        // ⚑ The rule holds and is tight: +2 = ceil(12 / 4) = 3, +4 = floor(40 / 4) = 10, z 0..8 in units of 4.
        var split = Assert.Single(tree.Splits);
        Assert.Equal((12f, 40f), (split.FirstChildMax, split.SecondChildMin));
        Assert.True(split.HoldsBounds);
        Assert.True(split.IsTight);
        Assert.True(split.WaterBitAgrees);

        // ⛔ Control: reading +2 as the first child's MINIMUM fails on the same tree (element 0 starts at x 0).
        Assert.False(split.FirstBoundIsFirstChildMinimum);
    }

    [Fact]
    public void KdTree_ReportsABoundTheBoxesBreakWithoutRefusingTheWorld()
    {
        // The bound rule is a consistency fact: a renderer that does not cull can ignore the tree, so a broken bound
        // is reported, not refused. Lowering +2 to 2 puts element 1's x 12 above 4 x 2.
        var fixture = BosWorldFixture.Build(BosPlatform.Ps2);
        BosWorldFixture.WriteU16(fixture.Bytes, fixture.Layout.Kd + 2, 2);

        var world = BosWorldFile.Parse(fixture.Bytes, BosPlatform.Ps2, Name);

        var split = Assert.Single(world.KdTree.Splits);
        Assert.False(split.HoldsBounds);
        Assert.False(split.IsTight);
    }

    [Theory]
    [InlineData(0x04, "+0x04 kd-tree root")]
    [InlineData(0x18, "+0x18 ground cell table")]
    [InlineData(0x20, "+0x20 ground records")]
    [InlineData(0x24, "+0x24 elements")]
    [InlineData(0x4C, "+0x4C shadow mask")]
    [InlineData(0x54, "+0x54 element groups")]
    [InlineData(0x64, "+0x64 texture cell table")]
    [InlineData(0x6C, "+0x6C automap")]
    public void TryParse_RefusesAHeaderOffsetPastTheEnd(int field, string label)
    {
        var fixture = BosWorldFixture.Build(BosPlatform.Ps2);
        BosWorldFixture.WriteI32(fixture.Bytes, field, fixture.Bytes.Length + 16);

        Assert.False(BosWorldFile.TryParse(fixture.Bytes, BosPlatform.Ps2, Name, out _, out var error));
        Assert.Contains(label, error, StringComparison.Ordinal);

        // Control: the unmodified fixture parses, so the refusal is the offset's doing.
        Assert.True(BosWorldFile.TryParse(BosWorldFixture.Build(BosPlatform.Ps2).Bytes, BosPlatform.Ps2, Name,
            out _, out var none), none);
    }

    [Fact]
    public void TryParse_RefusesAnElementCountThatCannotFitWithoutAllocatingIt()
    {
        var fixture = BosWorldFixture.Build(BosPlatform.Xbox);
        BosWorldFixture.WriteI32(fixture.Bytes, 0x00, int.MaxValue);

        Assert.False(BosWorldFile.TryParse(fixture.Bytes, BosPlatform.Xbox, Name, out _, out var error));
        Assert.Contains("+0x24 elements", error, StringComparison.Ordinal);
    }

    [Fact]
    public void TryParse_RefusesAPayloadThatLeavesTheSection()
    {
        // Element 0's two-qword packet moved to 8 bytes before the end.
        var fixture = BosWorldFixture.Build(BosPlatform.Ps2);
        BosWorldFixture.WriteI32(fixture.Bytes, fixture.Layout.Elements, fixture.Bytes.Length - 8);

        Assert.False(BosWorldFile.TryParse(fixture.Bytes, BosPlatform.Ps2, Name, out _, out var error));
        Assert.Contains("element 0", error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("loop")]
    [InlineData("index")]
    [InlineData("axis")]
    public void TryParse_RefusesAKdTreeThatCannotBeWalkedSafely(string fault)
    {
        var fixture = BosWorldFixture.Build(BosPlatform.Ps2);
        var kd = fixture.Layout.Kd;
        switch (fault)
        {
            case "loop":
                // The second child points back at the split itself: +10 + 2 x (-5) = 0.
                BosWorldFixture.WriteU16(fixture.Bytes, kd + 10, unchecked((ushort)-5));
                break;
            case "index":
                // The water leaf names element 3 of 3.
                BosWorldFixture.WriteU16(fixture.Bytes, kd + 20, 3);
                break;
            default:
                BosWorldFixture.WriteU16(fixture.Bytes, kd, 0xC003);
                break;
        }

        Assert.False(BosWorldFile.TryParse(fixture.Bytes, BosPlatform.Ps2, Name, out _, out var error));
        Assert.Contains("kd", error, StringComparison.Ordinal);
    }

    [Fact]
    public void TryParse_RefusesAGroundListThatRunsOffTheSection()
    {
        // The cell's list moved to the last two bytes, which hold a record index and no -1 after it.
        var fixture = BosWorldFixture.Build(BosPlatform.Ps2);
        BosWorldFixture.WriteI32(fixture.Bytes, fixture.Layout.CellTable, fixture.Bytes.Length - 2);

        Assert.False(BosWorldFile.TryParse(fixture.Bytes, BosPlatform.Ps2, Name, out _, out var error));
        Assert.Contains("ground cell 0", error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(BosPlatform.Ps2)]
    [InlineData(BosPlatform.Xbox)]
    internal void TryDetectPlatform_ReadsTheDrawableElementsWord08(BosPlatform platform)
    {
        var fixture = BosWorldFixture.Build(platform);

        Assert.True(BosWorldFile.TryDetectPlatform(fixture.Bytes, out var detected, out var error), error);
        Assert.Equal(platform, detected);
    }

    [Fact]
    public void TryDetectPlatform_RefusesElementsThatDisagreeOrAWorldWithNothingDrawable()
    {
        // Element 1 says 1 (Xbox) where element 0 says 2 (PS2): the rule does not decide.
        var mixed = BosWorldFixture.Build(BosPlatform.Ps2);
        BosWorldFixture.WriteI32(mixed.Bytes, mixed.Layout.Elements + BosWorldElement.Length + 8, 1);
        Assert.False(BosWorldFile.TryDetectPlatform(mixed.Bytes, out _, out var mixedError));
        Assert.Contains("do not decide", mixedError, StringComparison.Ordinal);

        // Water carries 0 on both consoles, so a world of water alone cannot be told apart.
        var water = BosWorldFixture.Build(BosPlatform.Ps2);
        BosWorldFixture.WriteU16(water.Bytes, water.Layout.Elements + 0x3C, 0x0081);
        BosWorldFixture.WriteU16(water.Bytes, water.Layout.Elements + BosWorldElement.Length + 0x3C, 0x0081);
        Assert.False(BosWorldFile.TryDetectPlatform(water.Bytes, out _, out _));
    }

    [Fact]
    public void TryParse_AsTheOtherConsoleIsRefusedOrLeavesNonZeroGaps()
    {
        // ⛔ The discriminating control for choosing the console from content. A PS2 packet read as an Xbox mesh record
        // opens with three NOPs, i.e. zero vertices, and is refused.
        var ps2 = BosWorldFixture.Build(BosPlatform.Ps2);
        Assert.False(BosWorldFile.TryParse(ps2.Bytes, BosPlatform.Xbox, Name, out _, out var error));
        Assert.Contains("mesh record", error, StringComparison.Ordinal);

        // An Xbox record read as a one-qword PS2 packet parses, but its vertex block, index buffer and automap then
        // belong to no region, and the census shows their non-zero bytes.
        var xbox = BosWorldFixture.Build(BosPlatform.Xbox);
        var misread = BosWorldFile.Parse(xbox.Bytes, BosPlatform.Ps2, Name);
        Assert.False(misread.Census.IsClean);
        Assert.True(misread.Census.NonZeroGapCount > 0);
        Assert.True(BosWorldFile.Parse(xbox.Bytes, BosPlatform.Xbox, Name).Census.IsClean);
    }

    [Theory]
    [InlineData(BosPlatform.Ps2)]
    [InlineData(BosPlatform.Xbox)]
    internal void Census_IsCleanAndInTheSpecsRegionOrder(BosPlatform platform)
    {
        var world = BosWorldFile.Parse(BosWorldFixture.Build(platform).Bytes, platform, Name);

        Assert.True(world.Census.IsClean, world.Census.Describe());
        Assert.Empty(world.Census.Overlaps);
        Assert.Equal(KindOrder(platform), BosWorldCensusKinds.Collapse(world.Census));
    }

    [Fact]
    public void Census_ReportsAnOverlapAndANonZeroGapItIsShown()
    {
        // ⛔ The census can fail: a shadow mask read at two bits per cell runs into the automap, and ground records
        // read at 24 bytes leave the last record's cosine (32767) in a gap.
        var fixture = BosWorldFixture.Build(BosPlatform.Ps2);
        var world = BosWorldFile.Parse(fixture.Bytes, BosPlatform.Ps2, Name);
        var regions = world.CollectRegions().ToList();

        var wideShadow = regions.Select(r => r.Kind == BosWorldRegionKind.ShadowMask ? r with { End = r.End + 32 } : r);
        var overlap = BosWorldRegionCensus.Check(fixture.Bytes, wideShadow);
        Assert.Contains(overlap.Overlaps, o => o.Later.Kind == BosWorldRegionKind.Automap);

        var shortRecords =
            regions.Select(r => r.Kind == BosWorldRegionKind.GroundRecords ? r with { End = r.End - 4 } : r);
        var gap = BosWorldRegionCensus.Check(fixture.Bytes, shortRecords);
        Assert.Equal(1, gap.NonZeroGapCount);
        Assert.False(gap.IsClean);
    }

    private static string KindOrder(BosPlatform platform)
    {
        return platform == BosPlatform.Ps2 ? BosWorldCensusKinds.Ps2Order : BosWorldCensusKinds.XboxOrder;
    }
}
