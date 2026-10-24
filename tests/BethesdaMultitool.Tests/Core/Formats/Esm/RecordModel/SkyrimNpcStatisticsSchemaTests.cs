using BethesdaMultitool.Core.Formats.Esm.RecordModel;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Generated;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Schema;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.RecordModel;

/// <summary>Independent literal NPC DNAM boundaries from the retained eighteen-name xEdit arrays.</summary>
public sealed class SkyrimNpcStatisticsSchemaTests
{
    private static readonly long[] ExpectedValues = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 255];
    private static readonly long[] ExpectedOffsets = [255, 254, 253, 252, 251, 250, 249, 248, 247, 246, 245, 244, 243, 242, 241, 240, 239, 238];

    /// <summary>Both arrays retain their full source order and the following values land at independent literal boundaries.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RegisteredSchemaDecodesBothArraysAndTypedTailWithoutChangingInput(bool bigEndian)
    {
        var bytes = LiteralDnam(bigEndian);
        var original = bytes.ToArray();
        var dnam = Decode(bytes, bigEndian);
        Assert.Equal(ExpectedValues, Children(dnam, "Skill Values").Select(node => Assert.IsType<long>(node.RawValue)));
        Assert.Equal(ExpectedOffsets, Children(dnam, "Skill Offsets").Select(node => Assert.IsType<long>(node.RawValue)));
        Assert.Equal(4660L, Integer(dnam, "Health"));
        Assert.Equal(0L, Integer(dnam, "Magicka"));
        Assert.Equal(65535L, Integer(dnam, "Stamina"));
        Assert.Equal(1.25f, Assert.IsType<float>(Assert.Single(dnam.Children, node => node.Label == "Far away model distance").RawValue));
        Assert.Equal(3L, Integer(dnam, "Geared up weapons"));
        Assert.DoesNotContain(dnam.Children, node => node.IsRaw);
        Assert.Equal(original, bytes);

        var generated = OriginalNpc();
        var registered = EsmSchemas.IndexForGame(BethesdaGame.Skyrim)!["NPC_"];
        Assert.NotSame(generated, registered);
        var oldDnam = Dnam(generated);
        var newDnam = Dnam(registered);
        Assert.Equal(-1, Assert.IsType<ArrayDef>(oldDnam.Members[0]).Count);
        Assert.Equal(-1, Assert.IsType<ArrayDef>(oldDnam.Members[1]).Count);
        Assert.Equal(18, Assert.IsType<ArrayDef>(newDnam.Members[0]).Count);
        Assert.Equal(18, Assert.IsType<ArrayDef>(newDnam.Members[1]).Count);
        for (var index = 2; index < oldDnam.Members.Count; index++) Assert.Same(oldDnam.Members[index], newDnam.Members[index]);
        Assert.Same(Assert.Single(SkyrimSchema.Records, record => record.Signature == "WEAP"),
            EsmSchemas.IndexForGame(BethesdaGame.Skyrim)!["WEAP"]);
        Assert.Same(Assert.Single(FalloutNvSchema.Records, record => record.Signature == "NPC_"),
            EsmSchemas.IndexForGame(BethesdaGame.FalloutNewVegas)!["NPC_"]);
    }

    /// <summary>Short subrecords retain only their observed prefix, never zero-filled skills or half-read integers.</summary>
    [Theory]
    [InlineData(0, 0, 0, false, false, false)]
    [InlineData(18, 18, 0, false, false, false)]
    [InlineData(35, 18, 17, false, false, false)]
    [InlineData(36, 18, 18, false, false, false)]
    [InlineData(37, 18, 18, false, false, false)]
    [InlineData(38, 18, 18, true, false, false)]
    [InlineData(39, 18, 18, true, false, false)]
    [InlineData(40, 18, 18, true, true, false)]
    [InlineData(41, 18, 18, true, true, false)]
    [InlineData(42, 18, 18, true, true, true)]
    [InlineData(48, 18, 18, true, true, true)]
    [InlineData(49, 18, 18, true, true, true)]
    public void TruncatedDnamDoesNotInventMissingFields(int length, int values, int offsets, bool health, bool magicka, bool stamina)
    {
        var dnam = Decode(LiteralDnam()[..length]);
        Assert.Equal(ExpectedValues.Take(values), Children(dnam, "Skill Values").Select(node => Assert.IsType<long>(node.RawValue)));
        Assert.Equal(ExpectedOffsets.Take(offsets), Children(dnam, "Skill Offsets").Select(node => Assert.IsType<long>(node.RawValue)));
        Assert.Equal(health ? 4660L : (long?)null, Integer(dnam, "Health"));
        Assert.Equal(magicka ? 0L : (long?)null, Integer(dnam, "Magicka"));
        Assert.Equal(stamina ? 65535L : (long?)null, Integer(dnam, "Stamina"));
        Assert.Equal(length >= 48, dnam.Children.Any(node => node.Label == "Far away model distance" && node.RawValue is float));
        Assert.Equal(length >= 49 ? 3L : (long?)null, Integer(dnam, "Geared up weapons"));
    }

    /// <summary>A changed same-count schema is authoritative; this historical correction must not reinterpret it.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    public void ChangedSchemaIsNotReinterpreted(int mutation)
    {
        var original = OriginalNpc();
        var dnam = Dnam(original);
        var members = dnam.Members.ToArray();
        switch (mutation)
        {
            case 0: members[0] = members[0] with { Name = "Different values" }; break;
            case 1: members[0] = ((ArrayDef)members[0]) with { CountRef = "Other count" }; break;
            case 2: members[0] = ((ArrayDef)members[0]) with { Element = new FieldDef(PrimType.S8) { Name = "Skill" } }; break;
            case 3: members[1] = ((ArrayDef)members[1]) with { Count = 17 }; break;
            case 4: members[2] = new FieldDef(PrimType.U32) { Name = "Health" }; break;
            case 5: members[5] = new UnusedDef(1); break;
            case 6: members[6] = members[6] with { Name = "Different distance" }; break;
            case 7: members[8] = new UnusedDef(2); break;
            case 8: members[3] = members[3] with { MinFormVersion = 44 }; break;
            default: members[0] = ((ArrayDef)members[0]) with { Required = true }; break;
        }
        var changedDnam = dnam with { Members = members };
        var changed = original with
        {
            Members = original.Members.Select(member => ReferenceEquals(member, dnam) ? changedDnam : member).ToArray()
        };
        Assert.Same(changed, Assert.Single(SkyrimNpcSchema.CompleteKnownSkillCounts([changed])));
    }

    /// <summary>Corrected upstream arrays and foreign record identities never receive a second local override.</summary>
    [Fact]
    public void AlreadyFixedAndForeignSchemasRetainTheirIdentity()
    {
        var fixedRecord = EsmSchemas.IndexForGame(BethesdaGame.Skyrim)!["NPC_"];
        Assert.Same(fixedRecord, Assert.Single(SkyrimNpcSchema.CompleteKnownSkillCounts([fixedRecord])));
        var foreign = OriginalNpc() with { Signature = "CREA" };
        Assert.Same(foreign, Assert.Single(SkyrimNpcSchema.CompleteKnownSkillCounts([foreign])));
    }

    /// <summary>One independently authored 52-byte record; nonzero unused bytes must not shift or normalize fields.</summary>
    internal static byte[] LiteralDnam(bool bigEndian = false) => bigEndian
        ? [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 255,
           255, 254, 253, 252, 251, 250, 249, 248, 247, 246, 245, 244, 243, 242, 241, 240, 239, 238,
           0x12, 0x34, 0, 0, 0xFF, 0xFF, 0xAA, 0xBB, 0x3F, 0xA0, 0, 0, 3, 0xDE, 0xF0, 1]
        : [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 255,
           255, 254, 253, 252, 251, 250, 249, 248, 247, 246, 245, 244, 243, 242, 241, 240, 239, 238,
           0x34, 0x12, 0, 0, 0xFF, 0xFF, 0xAA, 0xBB, 0, 0, 0xA0, 0x3F, 3, 0xDE, 0xF0, 1];

    private static DecodedNode Decode(byte[] bytes, bool bigEndian = false) => Assert.Single(SchemaRecordDecoder.Decode(
        EsmSchemas.IndexForGame(BethesdaGame.Skyrim)!["NPC_"], [new RawSubrecord("DNAM", bytes)], bigEndian,
        game: BethesdaGame.Skyrim));
    private static IReadOnlyList<DecodedNode> Children(DecodedNode dnam, string label) =>
        dnam.Children.FirstOrDefault(node => node.Label == label)?.Children ?? [];
    private static long? Integer(DecodedNode dnam, string label) =>
        dnam.Children.FirstOrDefault(node => node.Label == label)?.RawValue as long?;
    private static RecordDef OriginalNpc() => Assert.Single(SkyrimSchema.Records, record => record.Signature == "NPC_");
    private static StructDef Dnam(RecordDef npc) => Assert.IsType<StructDef>(Assert.Single(npc.Members, member => member.Signature == "DNAM"));
}
