// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using System.Text.Json;
using BethesdaMultitool.Core.Actors;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.RecordModel;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Actors;

/// <summary>Literal Skyrim declarations exercise the actual schema and inspector, without engine-roll or inheritance assumptions.</summary>
public sealed class SkyrimInventoryInspectionTests
{
    private const uint Actor = 0x800;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NestedDeclarationsKeepIndividualCountsAllLevelsDuplicatesAndSourceOrder(bool bigEndian)
    {
        var npc = Record("NPC_", Actor, bigEndian, Cnto(0x900, -3, bigEndian), Cnto(0x903, 0, bigEndian));
        var parent = List(0x900, bigEndian, 100, 0x08,
            Lvlo(200, 0x901, 2, bigEndian), Lvlo(1, 0x902, 0, bigEndian), Lvlo(200, 0x901, 4, bigEndian));
        var nested = List(0x901, bigEndian, 0, 1, Lvlo(500, 0x903, 7, bigEndian));
        var records = Collection(npc, parent, nested, Item(0x902), Item(0x903));
        var detail = new ActorInspector(records).Inspect(Actor, false, 1,
            cancellationToken: TestContext.Current.CancellationToken)!;

        Assert.Equal(new uint[] { 0x900, 0x901, 0x903, 0x902, 0x901, 0x903, 0x903 }, detail.Inventory.Select(row => row.ItemFormId));
        Assert.Equal(new long[] { -3, 2, 7, 0, 4, 7, 0 }, detail.Inventory.Select(row => row.Count));
        Assert.Equal(new int[] { 0, 1, 2, 1, 1, 2, 0 }, detail.Inventory.Select(row => row.Depth));
        Assert.Equal(new ushort?[] { null, 200, 500, 1, 200, 500, null }, detail.Inventory.Select(row => row.RequiredLevel));
        Assert.Equal(new uint?[] { Actor, 0x900, 0x901, 0x900, 0x900, 0x901, Actor }, detail.Inventory.Select(row => row.DeclaringRecordFormId));
        Assert.All(detail.Inventory, row => Assert.Equal(Actor, row.SourceActor));
        Assert.All(detail.Inventory.Where(row => row.Depth > 0), row => Assert.Equal("DeclaredCandidate", row.Status));
        Assert.Equal((byte)100, detail.Inventory[0].ChanceNone);
        Assert.Equal((byte)8, detail.Inventory[0].Flags);
        Assert.All(detail.Inventory, row => Assert.Empty(row.InspectionIssues));
        Assert.Null(detail.Generation);
        Assert.Empty(detail.TemplateGroups);
        Assert.Empty(detail.EffectiveStatistics);
        Assert.Equal("SkyrimAuthoredOnly", detail.InventoryNotice);
    }

    [Theory]
    [InlineData("NPC_", 0x930u, null)]
    [InlineData("FACT", null, -2)]
    [InlineData("MISC", null, null)]
    public void OwnershipUnionUsesTheProvedOwnerTypeAndRetainsRawBits(string ownerType, uint? global, int? rank)
    {
        var raw = ownerType == "NPC_" ? 0x930u : 0xFFFFFFFEu;
        var coed = Coed(0x920, raw, 0x3F000000, false); // literal condition 0.5
        var list = List(0x900, false, 0, 0, Lvlo(1, 0x910, 3), coed, Lvlo(2, 0x911, 4));
        var identity = new ActorSourceIdentity
        {
            MapSchemaReference = (_, local) => local == 0xFFFFFFFE
                ? throw new InvalidOperationException("A faction rank or unproved arm must never be remapped.") : local
        };
        var detail = Inspect(Collection(Record("NPC_", Actor, false, Cnto(0x900, 1)), list,
            Record(ownerType, 0x920, false), Item(0x910), Item(0x911)), identity);
        var first = detail.Inventory[1];

        Assert.Equal(3, detail.Inventory.Count); // COED splits the schema's LVLO wrappers; neither sibling may disappear.
        Assert.Equal(0x920u, first.OwnerFormId);
        Assert.Equal(0x920u, first.OwnershipRawOwnerFormId);
        Assert.Equal(raw, first.OwnershipRawValue);
        Assert.Equal(0x3F000000u, first.OwnershipConditionBits);
        Assert.Equal(0.5f, first.ItemCondition);
        Assert.Equal(global, first.OwnershipGlobalFormId);
        Assert.Equal(rank, first.OwnershipRequiredRank);
        Assert.Null(first.GlobalFormId); // LVLG and COED are distinct globals.
        Assert.Null(detail.Inventory[2].OwnerFormId);
        Assert.Equal(ownerType == "MISC", first.InspectionIssues.Contains("SchemaOwnershipUnresolved"));
        Assert.Equal(new byte[] { 0x20, 9, 0, 0, (byte)raw, (byte)(raw >> 8), (byte)(raw >> 16), (byte)(raw >> 24), 0, 0, 0, 0x3F }, coed.Data);
    }

    [Fact]
    public void SelectedWinnerOwnsEveryNestedReferenceAndGlobalWithoutMutatingFileLocalTrees()
    {
        var order = PluginLoadOrder.Create(["Other.esm", "Base.esm", "Lists.esp", "Patch.esp"], false,
            path => path == "Lists.esp" ? ["Base.esm"] : path == "Patch.esp" ? ["Lists.esp", "Base.esm"] : []);
        var npc = Record("NPC_", 0x01000800, false, Cnto(0x01000900, 3));
        var oldList = List(0x01000900, false, 0, 0, Lvlo(1, 0x910, 1));
        var winningList = List(0x900, false, 25, 1,
            new RawSubrecord("LVLG", U32(0x01000930)), Lvlo(99, 0x01000910, 2),
            Coed(0x01000920, 0xFFFFFFFE, 0x3F800000, false));
        var global = Record("GLOB", 0x01000930, false,
            new RawSubrecord("FNAM", [0x66]), new RawSubrecord("FLTV", [0, 0, 0x16, 0x43])); // stored150, not evaluated chance
        var view = LoadOrderSelectionView.FromParsedSources(order,
        [
            (order.Entries[0], Collection(), new EsmRecordScanResult()),
            (order.Entries[1], Collection(Item(0x910), Record("FACT", 0x920, false)),
                Scan(("MISC", 0x910), ("FACT", 0x920))),
            (order.Entries[2], Collection(npc, oldList), Scan(("NPC_", 0x01000800), ("LVLI", 0x01000900))),
            (order.Entries[3], Collection(winningList, global), Scan(("LVLI", 0x900), ("GLOB", 0x01000930)))
        ]);
        var identity = ActorSourceIdentity.FromSelectedView(view);
        var detail = new ActorInspector(view.Records, identity).Inspect(0x02000800, false,
            cancellationToken: TestContext.Current.CancellationToken)!;
        var parent = detail.Inventory[0];
        var child = detail.Inventory[1];

        Assert.Equal(2, detail.Inventory.Count);
        Assert.Equal(0x02000900u, parent.ItemFormId);
        Assert.Equal("Patch.esp", parent.ItemWinningPlugin);
        Assert.Equal(0x01000910u, child.ItemFormId);
        Assert.Equal(2L, child.Count);
        Assert.Equal((ushort)99, child.RequiredLevel);
        Assert.Equal(0x02000800u, child.SourceActor);
        Assert.Equal("Lists.esp", child.SourceActorPlugin);
        Assert.Equal(0x02000900u, child.DeclaringRecordFormId);
        Assert.Equal("Patch.esp", child.DeclaringRecordPlugin);
        Assert.Equal("Base.esm", child.ItemDefiningPlugin);
        Assert.Equal("Base.esm", child.ItemWinningPlugin);
        Assert.Equal(0x01000920u, child.OwnerFormId);
        Assert.Equal(-2, child.OwnershipRequiredRank);
        Assert.Equal(0x01000930u, parent.GlobalFormId);
        Assert.Equal(150f, parent.DeclaredGlobalValue);
        Assert.Equal("Patch.esp", parent.GlobalWinningPlugin);
        Assert.Null(parent.ResolvedChanceNone);
        Assert.Null(identity.MapSchemaReference!(0x02000900, 0x03000910)); // unavailable source slot, never clamp
        Assert.Null(identity.MapSchemaReference!(0x01000910, 0)); // MISC is not an admitted declaring schema record
        Assert.Equal(0x01000910u, Flatten(winningList.DecodedTree!).Single(node => node.Signature == "LVLO")
            .Children.Single(node => node.Label == "Item").RawValue);
        using var json = Json(detail);
        Assert.Equal("authored-declarations", json.RootElement.GetProperty("inventoryMode").GetString());
        var jsonParent = json.RootElement.GetProperty("inventory")[0];
        var jsonChild = json.RootElement.GetProperty("inventory")[1];
        Assert.Equal(150f, jsonParent.GetProperty("declaredGlobalValue").GetSingle());
        Assert.Equal("Patch.esp", jsonParent.GetProperty("globalWinningPlugin").GetString());
        Assert.False(jsonParent.TryGetProperty("resolvedChanceNone", out _));
        Assert.Equal(0x02000900u, jsonChild.GetProperty("declaringRecordFormId").GetUInt32());
        Assert.Equal("Patch.esp", jsonChild.GetProperty("declaringRecordPlugin").GetString());
        Assert.Equal(0x01000920u, jsonChild.GetProperty("ownerFormId").GetUInt32());
        Assert.Equal(0x01000920u, jsonChild.GetProperty("ownershipRawOwnerFormId").GetUInt32());
        Assert.Equal(0xFFFFFFFEu, jsonChild.GetProperty("ownershipRawValue").GetUInt32());
        Assert.Equal(-2, jsonChild.GetProperty("ownershipRequiredRank").GetInt32());
        Assert.Equal(0x3F800000u, jsonChild.GetProperty("ownershipConditionBits").GetUInt32());
        Assert.False(jsonChild.TryGetProperty("ownershipGlobalFormId", out _));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(9)]
    public void IncompleteEntryNeverBecomesAnInventedItemOrDefaultCount(int length)
    {
        var broken = new RawSubrecord("LVLO", Lvlo(1, 0x999, 6).Data[..length]);
        var list = List(0x900, false, 0, 0, broken, Lvlo(2, 0x910, 0));
        var detail = Inspect(Collection(Record("NPC_", Actor, false, Cnto(0x900, 5)), list, Item(0x910)));

        Assert.Equal(new uint[] { 0x900, 0x910 }, detail.Inventory.Select(row => row.ItemFormId));
        Assert.Equal(new long[] { 5, 0 }, detail.Inventory.Select(row => row.Count));
        Assert.Equal((ushort)2, detail.Inventory[1].RequiredLevel);
        Assert.Contains("SchemaInventoryIncomplete", detail.Inventory[0].InspectionIssues);
        Assert.Contains("SchemaListMalformed", detail.Inventory[0].InspectionIssues);
        Assert.DoesNotContain(detail.Inventory, row => row.ItemFormId is 0 or 0x999);
    }

    [Fact]
    public void EveryMalformedListKeepsItsOwnIssueEvenAfterAnEarlierFailure()
    {
        var first = List(0x900, false, 0, 0, new RawSubrecord("LVLO", [1]));
        var second = Record("LVLI", 0x901, false,
            new RawSubrecord("LVLD", [0]), new RawSubrecord("LVLF", [0x80]), new RawSubrecord("LLCT", [1]),
            Lvlo(1, 0x910, 2), new RawSubrecord("LVLO", [2]),
            Coed(0, 0, 0x3F800000, false), Coed(0, 0, 0x3F800000, false));
        var detail = Inspect(Collection(Record("NPC_", Actor, false, Cnto(0x900, 1), Cnto(0x901, 1)), first, second, Item(0x910)));

        var secondRow = Assert.Single(detail.Inventory, row => row.ItemFormId == 0x901);
        Assert.Contains("SchemaInventoryIncomplete", secondRow.InspectionIssues);
        Assert.Contains("SchemaOwnershipMalformed", secondRow.InspectionIssues);
        Assert.Contains("SchemaListFlagsUnsupported", secondRow.InspectionIssues);
        Assert.Equal((byte)0x80, secondRow.Flags);
        Assert.Equal(2L, Assert.Single(detail.Inventory, row => row.ItemFormId == 0x910).Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingOrMalformedChanceGlobalsDoNotSelectOrDropEntries(bool malformed)
    {
        var list = List(0x900, false, 100, 7, new RawSubrecord("LVLG", U32(0x930)), Lvlo(300, 0x910, 2));
        var records = Collection(Record("NPC_", Actor, false, Cnto(0x900, 3)), list, Item(0x910));
        if (malformed) records.GenericRecords.Add(Record("GLOB", 0x930, false,
            new RawSubrecord("FNAM", [0x66]), new RawSubrecord("FLTV", [0, 0, 0xC0, 0x7F])));
        var detail = Inspect(records);

        Assert.Equal(new long[] { 3, 2 }, detail.Inventory.Select(row => row.Count));
        Assert.Equal(0x930u, detail.Inventory[0].GlobalFormId);
        Assert.Null(detail.Inventory[0].DeclaredGlobalValue);
        Assert.Null(detail.Inventory[0].ResolvedChanceNone);
        Assert.Contains(malformed ? "SchemaGlobalMalformed" : "GlobalUnresolved", detail.Inventory[0].InspectionIssues);
        Assert.Null(detail.Generation);
    }

    [Fact]
    public void UnknownOwnershipAndMissingLeavesRemainVisibleWithoutGuessingNamespaces()
    {
        var npc = Record("NPC_", Actor, false, Cnto(0x999, -1), Coed(0x920, 0xFFFFFFFF, 0x80000000, false));
        var detail = Inspect(Collection(npc));
        var row = Assert.Single(detail.Inventory);

        Assert.Equal(0x999u, row.ItemFormId);
        Assert.Equal(-1L, row.Count);
        Assert.Equal(0xFFFFFFFFu, row.OwnershipRawValue);
        Assert.Equal(0x80000000u, row.OwnershipConditionBits); // exact stored negative zero
        Assert.Null(row.OwnershipGlobalFormId);
        Assert.Null(row.OwnershipRequiredRank);
        Assert.Contains("SchemaRecordMissing", row.InspectionIssues);
        Assert.Contains("SchemaOwnershipUnresolved", row.InspectionIssues);
    }

    [Theory]
    [InlineData(0x7FC00000u)]
    [InlineData(0x7F800000u)]
    public void NonfiniteOwnershipConditionRetainsBitsWithoutPublishingAnInterpretedFloat(uint bits)
    {
        var detail = Inspect(Collection(Record("NPC_", Actor, false,
            Cnto(0x910, 2), Coed(0, 0, bits, false)), Item(0x910)));
        var row = Assert.Single(detail.Inventory);

        Assert.Equal(bits, row.OwnershipConditionBits);
        Assert.Null(row.ItemCondition);
        Assert.Contains("SchemaOwnershipMalformed", row.InspectionIssues);
        using var json = Json(detail);
        var item = json.RootElement.GetProperty("inventory")[0];
        Assert.Equal(bits, item.GetProperty("ownershipConditionBits").GetUInt32());
        Assert.False(item.TryGetProperty("condition", out _));
        Assert.Contains(item.GetProperty("inspectionIssues").EnumerateArray(),
            issue => issue.GetString() == "SchemaOwnershipMalformed");
    }

    [Fact]
    public void ExtraCntoBytesAreMalformedRatherThanSilentlyAdmittedAsAnExactDeclaration()
    {
        var detail = Inspect(Collection(Record("NPC_", Actor, false,
            new RawSubrecord("CNTO", [0x10, 9, 0, 0, 2, 0, 0, 0, 0xAA]), Cnto(0x911, 3)), Item(0x911)));

        var row = Assert.Single(detail.Inventory);
        Assert.Equal(0x911u, row.ItemFormId);
        Assert.Equal(3L, row.Count);
        Assert.Equal("SchemaInventoryIncomplete", detail.InventoryNotice);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CyclesAndDeepChainsStopWithoutChangingTheAuthoredCounts(bool deep)
    {
        var records = Collection(Record("NPC_", Actor, false, Cnto(0x900, 3)));
        for (uint index = 0; index < (deep ? 20 : 1); index++)
            records.GenericRecords.Add(List(0x900 + index, false, 0, 0,
                Lvlo(1, deep ? 0x901 + index : 0x900, 2)));
        var detail = Inspect(records);

        Assert.Equal(deep ? 17 : 2, detail.Inventory.Count);
        Assert.Equal(3L, detail.Inventory[0].Count);
        Assert.All(detail.Inventory.Skip(1), row => Assert.Equal(2L, row.Count));
        if (deep)
        {
            Assert.Equal(16, detail.Inventory[^1].Depth);
            Assert.Contains("Truncated", detail.Inventory[^1].InspectionIssues);
            Assert.Equal("Truncated", detail.InventoryNotice);
        }
        else Assert.Equal("Cycle", detail.Inventory[^1].Status);
    }

    [Fact]
    public void RepeatedLargeListsHitTheExistingRowBoundWithoutLosingDuplicateOrder()
    {
        var entries = Enumerable.Range(0, 3000).Select(index => Lvlo(1, index % 2 == 0 ? 0x910u : 0x911u, 1)).ToArray();
        var detail = Inspect(Collection(Record("NPC_", Actor, false, Cnto(0x900, 1)),
            List(0x900, false, 0, 0, entries), Item(0x910), Item(0x911)));

        Assert.Equal(2048, detail.Inventory.Count);
        Assert.Equal("Truncated", detail.InventoryNotice);
        Assert.Equal(0x910u, detail.Inventory[1].ItemFormId);
        Assert.Equal(0x911u, detail.Inventory[2].ItemFormId);
        Assert.Equal(0x910u, detail.Inventory[^1].ItemFormId);
    }

    [Fact]
    public void UnprovedListNamespaceRefusesChildrenAndCancellationDoesNotPoisonTheNextInspection()
    {
        var records = Collection(Record("NPC_", Actor, false, Cnto(0x900, 2)),
            List(0x900, false, 0, 0, Lvlo(1, 0x910, 3)), Item(0x910));
        var refused = Inspect(records, new ActorSourceIdentity
        {
            MapSchemaReference = static (declaring, local) => declaring == 0x900 ? null : local
        });
        Assert.Single(refused.Inventory);
        Assert.Contains("SchemaNamespaceUnavailable", refused.Inventory[0].InspectionIssues);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var inspector = new ActorInspector(records, new ActorSourceIdentity
        {
            MapSchemaReference = (declaring, local) =>
            {
                if (declaring == 0x900 && local == 0) cancellation.Cancel();
                return local;
            }
        });
        var exception = Assert.Throws<OperationCanceledException>(() => inspector.Inspect(Actor, false,
            cancellationToken: cancellation.Token));
        Assert.Equal(cancellation.Token, exception.CancellationToken);
        var after = inspector.Inspect(Actor, false, cancellationToken: TestContext.Current.CancellationToken)!;
        Assert.Equal(new long[] { 2, 3 }, after.Inventory.Select(row => row.Count));
        Assert.Null(after.Generation);
    }

    private static ActorInspection Inspect(RecordCollection records, ActorSourceIdentity? identity = null) =>
        new ActorInspector(records, identity).Inspect(Actor, false, cancellationToken: TestContext.Current.CancellationToken)!;

    private static JsonDocument Json(ActorInspection detail)
    {
        using var output = new MemoryStream();
        ActorInspectionJsonWriter.Write(output, detail, "literal-skyrim.esp", null);
        return JsonDocument.Parse(output.ToArray());
    }

    private static RecordCollection Collection(params GenericEsmRecord[] records) =>
        new() { Game = BethesdaGame.Skyrim, GenericRecords = records.ToList() };

    private static GenericEsmRecord Item(uint id) => new() { FormId = id, RecordType = "MISC" };

    private static GenericEsmRecord Record(string type, uint id, bool bigEndian, params RawSubrecord[] fields) => new()
    {
        RecordType = type, FormId = id, IsBigEndian = bigEndian,
        DecodedTree = SchemaRecordDecoder.Decode(EsmSchemas.IndexForGame(BethesdaGame.Skyrim)![type], fields,
            bigEndian, game: BethesdaGame.Skyrim)
    };

    private static GenericEsmRecord List(uint id, bool bigEndian, byte chance, byte flags, params RawSubrecord[] entries) =>
        Record("LVLI", id, bigEndian,
            [new("LVLD", [chance]), new("LVLF", [flags]),
                new("LLCT", [unchecked((byte)entries.Count(entry => entry.Signature == "LVLO"))]), .. entries]);

    private static RawSubrecord Cnto(uint item, int count, bool bigEndian = false) =>
        new("CNTO", [.. U32(item, bigEndian), .. U32(unchecked((uint)count), bigEndian)]);

    private static RawSubrecord Lvlo(ushort level, uint item, ushort count, bool bigEndian = false)
    {
        var bytes = new byte[12];
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt16BigEndian(bytes, level);
            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(8), count);
        }
        else
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bytes, level);
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(8), count);
        }
        U32(item, bigEndian).CopyTo(bytes, 4);
        return new RawSubrecord("LVLO", bytes);
    }

    private static RawSubrecord Coed(uint owner, uint globalOrRank, uint conditionBits, bool bigEndian) =>
        new("COED", [.. U32(owner, bigEndian), .. U32(globalOrRank, bigEndian), .. U32(conditionBits, bigEndian)]);

    private static byte[] U32(uint value, bool bigEndian = false)
    {
        var bytes = new byte[4];
        if (bigEndian) BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        else BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        return bytes;
    }

    private static EsmRecordScanResult Scan(params (string Type, uint Id)[] records) => new()
    {
        MainRecords = records.Select((record, index) => new DetectedMainRecord(record.Type, 0, 0, record.Id,
            24L + index * 24, false)).ToList()
    };

    private static IEnumerable<DecodedNode> Flatten(IEnumerable<DecodedNode> nodes) => nodes.SelectMany(node =>
        node.Signature is not null ? new[] { node } : Flatten(node.Children));
}
