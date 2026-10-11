using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Synthetic vectors for <see cref="BosLevelRecord" />, the class-8 level record (docs/formats/bos-level-worlds.md
///     section 2): 480 + 4N bytes, ten typed slots, a raw tail, and slot resolution in load order.
/// </summary>
public sealed class BosLevelRecordTests
{
    private const string LevelClumpPath = "DATA/C1/SYN_1A/SYN_1A.CLP";
    private const string GlobalPath = "DATA/GLOBAL.CLP";
    private const string DataFileName = "SYN_1A.DDF";
    private const string LevelClumpName = "SYN_1A.CLP";

    [Fact]
    public void Parse_ReadsTheSlotsTheirTypesTheTailAndTheRawBlocks()
    {
        var payload = BosLevelFixture.LevelRecord(0xCAFEF00D, [0x11111111, 0x22222222]);

        var record = BosLevelRecord.Parse(payload, DataFileName);

        Assert.Equal(0xCAFEF00Du, record.Key);
        Assert.Equal(488, record.Length);
        Assert.Equal([5, 6, 2, 7, -1, 9, 9, 2, 2, 2], record.Slots.Select(s => s.Type));
        Assert.Equal(Enumerable.Range(0, 10).Select(i => 0x30 + 4 * i), record.Slots.Select(s => s.Offset));
        Assert.Equal(BosLevelFixture.WorldTag, record.Slots[BosLevelRecord.WorldSlot].Tag);
        Assert.Equal(BosLevelFixture.WaterTag, record.Slots[BosLevelRecord.WaterTextureSlot].Tag);

        // Type 9 is never looked up and keeps its raw value; types 6 and -1 are looked up.
        Assert.False(record.Slots[5].IsLookedUp);
        Assert.Equal(0x12345678u, record.Slots[5].Tag);
        Assert.True(record.Slots[BosLevelRecord.PlacementSlot].IsLookedUp);
        Assert.True(record.Slots[BosLevelRecord.VoiceDirectorySlot].IsLookedUp);

        Assert.Equal([0x11111111u, 0x22222222u], record.Tail);
        Assert.Equal(24u, record.WaterBufferCount);
        Assert.Equal(BosLevelRecord.WaterAndLightLength, record.WaterAndLight.Length);
        Assert.Equal(0x80, record.WaterAndLight.Span[0]);
        Assert.Equal(BosLevelRecord.SoundTagCount, record.SoundTags.Count);
        Assert.Equal(0xA0000010u, record.SoundTags[^1]);
        Assert.Equal(BosLevelRecord.FixedLength, record.Fixed.Length);
    }

    [Theory]
    [InlineData(3, 488)]
    [InlineData(1, 488)]
    [InlineData(0, 484)]
    public void TryParse_RefusesALengthOtherThan480Plus4N(int declared, int length)
    {
        var payload = new byte[length];
        BinaryPrimitives.WriteUInt32LittleEndian(payload, BosLevelRecord.LevelClass);
        BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(BosLevelRecord.TailCountOffset), declared);

        Assert.False(BosLevelRecord.TryParse(payload, "BAD.DDF", out _, out var error));
        Assert.Contains("480 + 4", error, StringComparison.Ordinal);

        // Control: the same bytes with N agreeing with the length parse.
        BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(BosLevelRecord.TailCountOffset), (length - 480) / 4);
        Assert.True(BosLevelRecord.TryParse(payload, "OK.DDF", out _, out var none), none);
    }

    [Fact]
    public void TryParse_RefusesAnotherClassAndAShortRecord()
    {
        var payload = BosLevelFixture.LevelRecord(1, []);
        BinaryPrimitives.WriteUInt32LittleEndian(payload, 1);
        Assert.False(BosLevelRecord.TryParse(payload, "WORLD_OBJECT", out _, out var classError));
        Assert.Contains("not a level record", classError, StringComparison.Ordinal);

        Assert.False(BosLevelRecord.TryParse(new byte[BosLevelRecord.FixedLength - 1], "SHORT", out _,
            out var shortError));
        Assert.Contains("shorter than", shortError, StringComparison.Ordinal);
    }

    [Fact]
    public void ResolveSlots_TakesTheFirstResidentInLoadOrderAndCountsTheOthers()
    {
        var record = BosLevelRecord.Parse(BosLevelFixture.LevelRecord(1, []), DataFileName);
        var world = new BosClumpFixture.Entry(BosLevelFixture.WorldTag, new byte[32]);
        var first = BosClumpFile.Parse(BosClumpFixture.Build(256, [world]), "GLOBAL.CLP");
        var second = BosClumpFile.Parse(
            BosClumpFixture.Build(256, [world, new BosClumpFixture.Entry(BosLevelFixture.ScriptTag, [1])]),
            LevelClumpName);

        var slots = record.ResolveSlots([new(GlobalPath, first), new(LevelClumpPath, second)]);

        Assert.Equal(GlobalPath, slots[BosLevelRecord.WorldSlot].ClumpPath);
        Assert.Equal(2, slots[BosLevelRecord.WorldSlot].Homes);
        Assert.Equal(LevelClumpPath, slots[BosLevelRecord.ScriptSlot].ClumpPath);
        Assert.Equal(1, slots[BosLevelRecord.ScriptSlot].Homes);
        Assert.False(slots[BosLevelRecord.PlacementSlot].IsResolved);

        // Reversing the load order changes the home, which is what makes the order part of the rule.
        var reversed = record.ResolveSlots([new(LevelClumpPath, second), new(GlobalPath, first)]);
        Assert.Equal(LevelClumpPath, reversed[BosLevelRecord.WorldSlot].ClumpPath);
    }

    [Fact]
    public void ResolveSlots_NeverLooksUpATypeNineSlotEvenWhenAClumpHoldsItsValue()
    {
        // Slot 5 (type 9) stores 0x12345678; a clump holding a section with exactly that tag must not resolve it.
        var record = BosLevelRecord.Parse(BosLevelFixture.LevelRecord(1, []), DataFileName);
        var clump = BosClumpFile.Parse(
            BosClumpFixture.Build(256, [new BosClumpFixture.Entry(0x12345678, [1, 2, 3])]), LevelClumpName);

        var slot5 = BosLevelRecord.Resolve(record.Slots[5], [new BosResidentClump(LevelClumpName, clump)]);
        Assert.False(slot5.IsResolved);
        Assert.Equal(0, slot5.Homes);

        // Control: the same tag in a looked-up slot (7, type 2) does resolve against the same clump.
        var asTexture = record.Slots[BosLevelRecord.WaterTextureSlot] with { Tag = 0x12345678 };
        Assert.True(BosLevelRecord.Resolve(asTexture, [new BosResidentClump(LevelClumpName, clump)]).IsResolved);
    }
}
