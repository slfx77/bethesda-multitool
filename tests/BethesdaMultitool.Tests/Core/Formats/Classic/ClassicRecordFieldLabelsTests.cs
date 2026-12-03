using System.Buffers.Binary;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

public sealed class ClassicRecordFieldLabelsTests
{
    [Theory]
    [InlineData(BethesdaGame.Fallout1)]
    [InlineData(BethesdaGame.Fallout2)]
    public void UseOnTargetNamesOnlyTheStoredItemExtendedBit(BethesdaGame game)
    {
        // Native predicates: FALLOUTW 0x48CC42, FALLOUT2 0x49DF66. The three +0x18 values
        // are the original Fallout 2 Key, Tool, and Lighter. All three share +0x14 = 0xA0000008.
        CheckField(game, Prototype(61, 0, 6, 0xA0000008, 0x1000), "Extended flags", "Use on target", "0x00001000");
        CheckField(game, Prototype(69, 0, 5, 0xA0000008, 0xB000), "Extended flags",
            "Use on target, other bits 0x0000A000", "0x0000B000");
        CheckField(game, Prototype(69, 0, 5, 0xA0000008, 0), "Extended flags", null, "0x00000000");

        // A bit at +0x14, the implicit subtype-2 ability, and an identical word in a wall have no named item bit.
        CheckField(game, Prototype(81, 0, 4, 0x1000, 0x0800), "Extended flags", null, "0x00000800");
        CheckField(game, Prototype(125, 0, 2, 0, 0), "Extended flags", null, "0x00000000");
        CheckField(game, Prototype(36, 3, 0, 0, 0x1000), "Extended flags", null, "0x00001000");
        var tile = Rows(game, Prototype(28, 4, 0, 0, 0x1000));
        Assert.DoesNotContain(tile, row => row.Name == "Extended flags" || row.Value == "Use on target");
        Assert.Equal("4096", Assert.Single(tile, row => row.Name == "Material").Value);
    }

    [Theory]
    [InlineData((ushort)1, "Object", "1")]
    [InlineData((ushort)2, "Point marker", "2")]
    [InlineData((ushort)3, "Particle emitter", "3")]
    [InlineData((ushort)4, "Light", "4")]
    [InlineData((ushort)6, "World-entry marker", "6")]
    [InlineData((ushort)257, "Object (0x0100 unresolved)", "257")]
    public void RedguardNamesTheWholeFirstPlacementCode(ushort code, string meaning, string stored)
    {
        CheckField(BethesdaGame.Redguard, Record("ROBJ", "PlacementType", code), "First placement type", meaning, stored);
    }

    [Theory]
    [InlineData("VAMO", 3500u, "Ammunition template", "0x00000DAC")]
    [InlineData("VARM", 2500u, "Armor template", "0x000009C4")]
    [InlineData("VCON", 3600u, "Container template", "0x00000E10")]
    [InlineData("VCRT", 1400u, "Critter template", "0x00000578")]
    [InlineData("VDOR", 2600u, "Door template", "0x00000A28")]
    [InlineData("VITM", 1800u, "Item template", "0x00000708")]
    [InlineData("VUSE", 2700u, "_USE template", "0x00000A8C")]
    [InlineData("VWEA", 2400u, "Weapon template", "0x00000960")]
    public void VanBurenNamesTheIndexedTemplateFamily(string signature, uint code, string meaning, string stored)
    {
        CheckField(BethesdaGame.VanBuren, Record(signature, "ResourceType", code), "Resource Type", meaning, stored);
    }

    [Fact]
    public void UnrecognizedCodesAndUnrelatedRecordTypesKeepTheirStoredValues()
    {
        // Low bits alone do not establish the Redguard type; a Van Buren registry/physical group mismatch
        // does not establish a file family. Absent index and placement fields stay absent.
        var unknown = Rows(BethesdaGame.Redguard, Record("ROBJ", "PlacementType", (ushort)513));
        Assert.Equal("513", Assert.Single(unknown, row => row.Name == "First placement type").Value);
        var other = Rows(BethesdaGame.Redguard, Record("RMAP", "PlacementType", (ushort)6));
        Assert.Equal("6", Assert.Single(other, row => row.Name == "Placement Type").Value);
        var mismatch = Rows(BethesdaGame.VanBuren, Record("VAMO", "ResourceType", 2400u));
        Assert.Equal("0x00000960", Assert.Single(mismatch, row => row.Name == "Resource Type").Value);
        var absent = Rows(BethesdaGame.VanBuren, Record("VAMO", "Group", "_AMO"));
        Assert.DoesNotContain(absent, row => row.Name == "Resource Type");
    }

    internal static void CheckField(BethesdaGame game, GenericEsmRecord record, string label, string? meaning,
        string stored)
    {
        var rows = Rows(game, record);
        if (meaning is null)
        {
            Assert.DoesNotContain(rows, row => row.Name == label && !row.IsAdvanced);
        }
        else
        {
            Assert.Equal(meaning, Assert.Single(rows, row => row.Name == label && !row.IsAdvanced).Value);
        }

        Assert.Equal(stored, Assert.Single(rows, row => row.Name == label && row.IsAdvanced).Value);
    }

    private static List<EsmPropertyEntry> Rows(BethesdaGame game, GenericEsmRecord record)
    {
        var records = new RecordCollection { Game = game };
        records.GenericRecords.Add(record);
        Assert.True(RecordDetailPresenter.TryBuildForRecord(record, records, FormIdResolver.Empty, out var model));
        return RecordDetailPropertyAdapter.Convert(model!);
    }

    private static GenericEsmRecord Record(string signature, string key, object value) => new()
    {
        RecordType = signature,
        Fields = new Dictionary<string, object?> { [key] = value }
    };

    private static GenericEsmRecord Prototype(int size, byte family, int subtype, uint common, uint extended)
    {
        var bytes = new byte[size];
        bytes[0] = family;
        bytes[3] = 1;
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(0x14), common);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(0x18), extended);
        if (family == 0)
        {
            BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(0x20), subtype);
        }

        return FalloutRecordSource.Build(FalloutProFile.Parse(bytes, "00000001.PRO"), 1, null);
    }
}
