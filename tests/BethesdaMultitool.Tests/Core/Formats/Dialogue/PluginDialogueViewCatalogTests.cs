using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Dialogue.CreationKit;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Dialogue;

public sealed class PluginDialogueViewCatalogTests
{
    [Fact]
    public void PreservesAuthoredLinksAndDistinguishesOtherQuestsAndUnlistedBranches()
    {
        var records = new RecordCollection
        {
            Game = BethesdaGame.Skyrim,
            GenericRecords =
            [
                Record(10, "DLVW"), Record(20, "DLBR"), Record(21, "DLBR"), Record(22, "DLBR"),
                Record(30, "DIAL"), Record(31, "DIAL"), Record(40, "DIAL"), Record(1, "QUST"), Record(2, "QUST")
            ],
            Dialogues = [new DialogueRecord { FormId = 50, TopicFormId = 30 }]
        };
        var stored = new Dictionary<uint, RawSubrecord[]>
        {
            [10] = [Ref("QNAM", 1), Ref("BNAM", 20), Ref("BNAM", 21), Ref("BNAM", 20), Ref("BNAM", 99), Ref("TNAM", 40)],
            [20] = [Ref("QNAM", 2), Ref("SNAM", 30)],
            [21] = [Ref("QNAM", 1), Ref("SNAM", 31)],
            [22] = [Ref("QNAM", 1)],
            [30] = [Ref("QNAM", 2), Ref("BNAM", 20)],
            [31] = [Ref("QNAM", 1), Ref("BNAM", 21)],
            [40] = [Ref("QNAM", 1)]
        };
        var catalog = PluginDialogueViewCatalog.Build(records, null, "Skyrim.esm",
            read: record => stored.GetValueOrDefault(record.FormId));
        var view = Assert.Single(catalog.Views);
        Assert.Equal(new uint[] { 20, 21, 20, 99 }, view.BranchLinks.Select(link => link.DisplayId));
        Assert.Equal(new uint[] { 40 }, view.TopicLinks.Select(link => link.DisplayId));
        Assert.Equal(1u, view.QuestFormId);
        Assert.Equal(2u, catalog.Branches[20].QuestFormId);
        Assert.Equal(new uint[] { 30 }, catalog.BranchTopics(catalog.Branches[20]));
        Assert.Equal(1, catalog.Topics[30].InfoCount);
        Assert.False(catalog.HasNoLines(catalog.Branches[20]));
        Assert.True(catalog.HasNoLines(catalog.Branches[21]));
        Assert.False(catalog.Branches.ContainsKey(99));
        Assert.Equal(22u, Assert.Single(catalog.OutsideBranches).Record.FormId);
        Assert.Equal("Skyrim.esm", view.Record.Plugin);
    }

    [Fact]
    public void MapsExactReferencesAndRetainsMalformedDataAsIncomplete()
    {
        var fields = PluginDialogueViewCatalog.ReadFields("DLVW", BethesdaGame.Skyrim, true,
            [Ref("QNAM", 1, true), Ref("BNAM", 2, true), new("BNAM", [1, 2]), Ref("TNAM", 3, true)],
            id => id + 0x01000000);
        Assert.Equal(0x01000001u, fields.Quest);
        Assert.Equal(new DialoguePluginReference(2, 0x01000002), Assert.Single(fields.Branches));
        Assert.Equal(new DialoguePluginReference(3, 0x01000003), Assert.Single(fields.Topics));
        Assert.False(fields.Readable);

        var fallout = PluginDialogueViewCatalog.ReadFields("DLVW", BethesdaGame.Fallout4, false,
            [Ref("BNAM", 2), Ref("TNAM", 3)]);
        Assert.Equal(new DialoguePluginReference(2, 2), Assert.Single(fallout.Branches));
        Assert.Empty(fallout.Topics);

        var unmapped = PluginDialogueViewCatalog.ReadFields("DLVW", BethesdaGame.Skyrim, false,
            [Ref("BNAM", 0x02000002)], _ => null);
        Assert.Equal(new DialoguePluginReference(0x02000002, null), Assert.Single(unmapped.Branches));
        Assert.False(unmapped.Readable);
    }

    [Fact]
    public void SuppliesTheWinningPluginAndRejectsAmbiguousWinners()
    {
        var master = Path.GetFullPath("Primary.esm");
        var patch = Path.GetFullPath("Patch.esp");
        var order = PluginLoadOrder.Create([master, patch], true, path => path == patch ? ["Primary.esm"] : []);
        var versions = new[]
        {
            new LoadOrderRecordVersion("Primary.esm", master, 10, 10, "DLVW", "View", 0, 0),
            new LoadOrderRecordVersion("Patch.esp", patch, 10, 10, "DLVW", "View", 0, 100)
        };
        var records = new RecordCollection { Game = BethesdaGame.Skyrim, GenericRecords = [Record(10, "DLVW")] };
        var index = LoadOrderRecordIndex.Create(order, versions);
        var catalog = PluginDialogueViewCatalog.Build(records, index, null, read: _ => []);
        var identity = Assert.Single(catalog.Views).Record;
        Assert.Equal("Patch.esp", identity.Plugin);
        Assert.Equal(new[] { "Primary.esm", "Patch.esp" }, identity.OverrideOrder);
        Assert.Equal(10u, identity.FileLocalFormId);

        var duplicate = LoadOrderRecordIndex.Create(order, [.. versions, versions[1] with { Offset = 200 }]);
        Assert.Empty(PluginDialogueViewCatalog.Build(records, duplicate, null, read: _ => []).Views);
    }

    [Fact]
    public void IncompleteSourcesDoNotClaimEmptyOrUnlistedBranches()
    {
        var records = new RecordCollection
        {
            Game = BethesdaGame.Skyrim,
            GenericRecords = [Record(10, "DLVW"), Record(20, "DLBR"), Record(30, "DIAL")]
        };
        var catalog = PluginDialogueViewCatalog.Build(records, null, "Skyrim.esm", read: record =>
            record.FormId == 20 ? [Ref("QNAM", 1), Ref("SNAM", 30)] : null);
        Assert.False(Assert.Single(catalog.Views).Readable);
        Assert.False(catalog.BranchMembershipComplete);
        Assert.False(catalog.HasNoLines(catalog.Branches[20]));
        Assert.Equal(new uint[] { 30 }, catalog.BranchTopics(catalog.Branches[20]));
        Assert.Empty(catalog.OutsideBranches);
    }

    private static GenericEsmRecord Record(uint id, string type) =>
        new() { FormId = id, RecordType = type, EditorId = type + id };

    private static RawSubrecord Ref(string signature, uint id, bool bigEndian = false)
    {
        var bytes = new byte[sizeof(uint)];
        if (bigEndian) BinaryPrimitives.WriteUInt32BigEndian(bytes, id);
        else BinaryPrimitives.WriteUInt32LittleEndian(bytes, id);
        return new(signature, bytes);
    }
}
