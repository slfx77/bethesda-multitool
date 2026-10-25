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

/// <summary>Original schema bytes exercise the labelled tool policy, not a supposed Skyrim spawn oracle.</summary>
public sealed class SkyrimInventoryGenerationTests
{
    private const uint Actor = 0x800;
    private static readonly uint[] ExpectedInventory = [0x912, 0x912];
    private static readonly long[] ExpectedTraceCounts = [2, 3, 3, 1, 2];

    [Fact]
    public void InventoryThenOutfitUseOneCounterAndKeepSeparateConcreteOutputs()
    {
        var records = Collection(Npc(Cnto(0x900, 2), new("DOFT", U32(0xA00))),
            List(0x900, 2, 0, Lvlo(1, 0x911, 1), Lvlo(1, 0x912, 3)),
            Record("OTFT", 0xA00, new RawSubrecord("INAM", U32(0xB00))),
            List(0xB00, 0, 0, Lvlo(1, 0xB11, 2), Lvlo(1, 0xB12, 4)),
            Item("WEAP", 0x911), Item("WEAP", 0x912), Item("ARMO", 0xB11), Item("ARMO", 0xB12));
        var inspector = new ActorInspector(records);
        var first = Preview(inspector);
        var second = Preview(inspector);
        var generation = first.Generation!;

        // SHA256(LE32(7)||LE64(counter)) starts with words 6A0C6235,35D2B40D,1A140CF0.
        // The first two modulo2 draws select weapon1; the third selects armor0. Restarting the
        // counter for OTFT would select armor1, so this literal also detects a second RNG stream.
        Assert.True(generation.Complete);
        Assert.Equal(ExpectedInventory, generation.Items.Select(item => item.ItemFormId));
        Assert.All(generation.Items, item => Assert.Equal(3, item.Count));
        var outfit = Assert.Single(generation.DefaultOutfitItems!);
        Assert.Equal(0xB11u, outfit.ItemFormId);
        Assert.Equal(2, outfit.Count);
        Assert.Equal(0xA00u, generation.DefaultOutfitFormId);
        Assert.Equal(Actor, generation.SourceActorFormId);
        Assert.Equal(ExpectedTraceCounts, first.Inventory.Select(row => row.Count));
        Assert.All(first.Inventory.Take(3), row => Assert.Equal("Inventory", row.DeclarationGroup));
        Assert.All(first.Inventory.Skip(3), row => Assert.Equal("DefaultOutfit", row.DeclarationGroup));
        Assert.Equal(0xA00u, first.Inventory[3].DeclaringRecordFormId);
        Assert.Equal(0xB00u, first.Inventory[4].DeclaringRecordFormId);
        Assert.Equal(generation.Items, second.Generation!.Items);
        Assert.Equal(generation.DefaultOutfitItems, second.Generation.DefaultOutfitItems);
        Assert.Equal("SkyrimPreviewPolicy", first.InventoryNotice);
        Assert.Empty(first.TemplateGroups);
        Assert.Empty(first.EffectiveStatistics);
        Assert.Equal(0xB11u, ((uint)Flatten(records.GenericRecords[3].DecodedTree!).First(node => node.Signature == "LVLO")
            .Children.Single(node => node.Label == "Item").RawValue!));

        using var json = Json(first);
        var output = json.RootElement.GetProperty("generation");
        Assert.Equal("inventory-preview-sha256-v1", output.GetProperty("algorithm").GetString());
        Assert.Equal("skyrim-authored-inventory-default-outfit-v1", output.GetProperty("sourcePolicy").GetString());
        Assert.Equal(Actor, output.GetProperty("sourceActorFormId").GetUInt32());
        Assert.Equal(0xA00u, output.GetProperty("defaultOutfitFormId").GetUInt32());
        Assert.Equal(2, output.GetProperty("items").GetArrayLength());
        Assert.Equal(0xB11u, Assert.Single(output.GetProperty("defaultOutfitItems").EnumerateArray()).GetProperty("formId").GetUInt32());
    }

    [Theory]
    [InlineData(0, "2322", "4")]
    [InlineData(1, "2321", "2")]
    [InlineData(4, "2321,2322,2323", "2,4,6")]
    public void SupportedFlagsApplyTheExistingExplicitLevelPolicy(byte flags, string ids, string counts)
    {
        var records = Collection(Npc(Cnto(0x900, 2)), List(0x900, flags, 0,
                Lvlo(1, 0x911, 1), Lvlo(5, 0x912, 2), Lvlo(9, 0x913, 3)),
            Item("MISC", 0x911), Item("MISC", 0x912), Item("MISC", 0x913));
        var result = Preview(new ActorInspector(records), 5, 1).Generation!;

        Assert.True(result.Complete);
        Assert.Equal(ids, string.Join(",", result.Items.Select(item => item.ItemFormId)));
        Assert.Equal(counts, string.Join(",", result.Items.Select(item => item.Count)));
        Assert.Empty(result.DefaultOutfitItems!);
    }

    [Theory]
    [InlineData(8)]
    [InlineData(128)]
    public void UnsupportedListFlagsKeepSuccessfulSiblingsButNeverRollThatBranch(byte flags)
    {
        var result = Preview(new ActorInspector(Collection(Npc(Cnto(0x900, 1), Cnto(0x914, 2)),
            List(0x900, flags, 0, Lvlo(1, 0x911, 1)), Item("MISC", 0x911), Item("SCRL", 0x914))));

        Assert.False(result.Generation!.Complete);
        Assert.Equal(0x914u, Assert.Single(result.Generation.Items).ItemFormId);
        Assert.Equal(2, Assert.Single(result.Generation.Items).Count);
        Assert.Contains("UnsupportedFlags", result.Generation.Notices);
        Assert.Equal(flags, result.Inventory[0].Flags);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(100, false)]
    [InlineData(150, false)]
    public void CapturedChanceGlobalControlsOnlyTheToolRollAndInvalidPercentRemainsIncomplete(float chance, bool hasItem)
    {
        var value = new byte[4];
        BinaryPrimitives.WriteSingleLittleEndian(value, chance);
        var records = Collection(Npc(Cnto(0x900, 1)), List(0x900, 0, 25,
                new("LVLG", U32(0x930)), Lvlo(1, 0x911, 1)), Item("MISC", 0x911),
            Record("GLOB", 0x930, new("FNAM", [0x66]), new("FLTV", value)));
        var result = Preview(new ActorInspector(records));

        Assert.Equal(hasItem, result.Generation!.Items.Count != 0);
        Assert.Equal(chance <= 100, result.Generation.Complete);
        if (chance > 100) Assert.Contains("InvalidChance", result.Generation.Notices);
        Assert.Equal(chance, result.Inventory[0].DeclaredGlobalValue);
        if (chance <= 100) Assert.Equal(chance, result.Inventory[0].ResolvedChanceNone);
    }

    [Fact]
    public void RootOwnershipIsPreservedWhileEntryOwnershipIsAnExplicitUnsupportedBranch()
    {
        var ownership = new RawSubrecord("COED", [0x20, 9, 0, 0, 0xFE, 0xFF, 0xFF, 0xFF, 0, 0, 0, 0x3F]);
        var records = Collection(Npc(Cnto(0x911, 2), ownership, Cnto(0x900, 1)),
            List(0x900, 0, 0, Lvlo(1, 0x912, 4), ownership), Item("MISC", 0x911), Item("MISC", 0x912),
            Item("FACT", 0x920));
        var result = Preview(new ActorInspector(records));
        var concrete = Assert.Single(result.Generation!.Items);

        Assert.Equal(0x911u, concrete.ItemFormId);
        Assert.Equal(0x920u, concrete.OwnerFormId);
        Assert.Equal(0xFFFFFFFEu, concrete.GlobalOrRank);
        Assert.Equal(0.5f, concrete.ItemCondition);
        Assert.Equal(-2, result.Inventory[0].OwnershipRequiredRank);
        Assert.Equal(0xFFFFFFFEu, result.Inventory[0].OwnershipRawValue);
        Assert.False(result.Generation.Complete);
        Assert.Contains("SkyrimPreviewOwnershipUnsupported", result.Generation.Notices);
        Assert.DoesNotContain(result.Generation.Items, item => item.ItemFormId == 0x912);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TemplateDependentOrUnprovedActorStateCannotEnableASeededPreview(bool templateReference)
    {
        var flags = new byte[24];
        if (templateReference) flags[19] = 1; // Use Inventory requires the missing direct parent.
        var fields = new List<RawSubrecord> { new("ACBS", templateReference ? flags : flags[..18]), Cnto(0x911, 2) };
        if (templateReference) fields.Add(new("TPLT", U32(0x850)));
        var records = Collection(Record("NPC_", Actor, fields.ToArray()), Item("MISC", 0x911));
        var result = Preview(new ActorInspector(records));

        Assert.Null(result.Generation);
        Assert.Equal(templateReference ? "TemplateMissing" : "TemplateFlagsMissing", result.InventoryNotice);
        if (templateReference)
        {
            Assert.Empty(result.Inventory); // Discarded child CNTO must not become an effective fallback.
            Assert.False(Assert.Single(result.TemplateGroups, group => group.Group == ActorTemplateGroup.UseInventory).IsResolved);
        }
        else
        {
            Assert.Equal(0x911u, Assert.Single(result.Inventory).ItemFormId);
            Assert.Empty(result.TemplateGroups);
        }
    }

    [Fact]
    public void MissingOutfitKeepsInventoryButNeverFallsBackToAnotherRecord()
    {
        var result = Preview(new ActorInspector(Collection(Npc(Cnto(0x911, 2), new("DOFT", U32(0xA00))),
            Item("MISC", 0x911))));

        Assert.False(result.Generation!.Complete);
        Assert.Equal(0x911u, Assert.Single(result.Generation.Items).ItemFormId);
        Assert.Empty(result.Generation.DefaultOutfitItems!);
        Assert.Equal(0xA00u, result.Generation.DefaultOutfitFormId);
        Assert.Contains("SkyrimPreviewOutfitUnsupported", result.Generation.Notices);
    }

    [Fact]
    public void OutfitCannotTurnAnInventoryWeaponIntoWornArmor()
    {
        var result = Preview(new ActorInspector(Collection(Npc(new RawSubrecord("DOFT", U32(0xA00))),
            Record("OTFT", 0xA00, new RawSubrecord("INAM", U32(0x911))), Item("WEAP", 0x911))));

        Assert.False(result.Generation!.Complete);
        Assert.Empty(result.Generation.Items);
        Assert.Empty(result.Generation.DefaultOutfitItems!);
        Assert.Contains("SkyrimPreviewOutfitUnsupported", result.Generation.Notices);
        Assert.Equal("DefaultOutfit", Assert.Single(result.Inventory).DeclarationGroup);
    }

    /// <summary>One physical original-style INAM retains all four items and their exact source byte offsets.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PackedOutfitRetainsEveryItemAndItsSourceObservation(bool bigEndian)
    {
        byte[] packed = bigEndian
            ? [0x00, 0x01, 0x39, 0x51, 0x00, 0x01, 0x39, 0x52, 0x00, 0x01, 0x39, 0x53, 0x00, 0x01, 0x39, 0x55]
            : [0x51, 0x39, 0x01, 0x00, 0x52, 0x39, 0x01, 0x00, 0x53, 0x39, 0x01, 0x00, 0x55, 0x39, 0x01, 0x00];
        var observations = new List<SchemaFormIdObservation>();
        var outfit = new GenericEsmRecord
        {
            RecordType = "OTFT", FormId = 0xA00, IsBigEndian = bigEndian,
            DecodedTree = SchemaRecordDecoder.Decode(EsmSchemas.IndexForGame(BethesdaGame.Skyrim)!["OTFT"],
                [new("EDID", "PackedOutfit\0"u8.ToArray()), new("INAM", packed)], bigEndian,
                game: BethesdaGame.Skyrim, observeFormId: observations.Add)
        };
        var result = Preview(new ActorInspector(Collection(Npc(new RawSubrecord("DOFT", U32(0xA00))), outfit,
            Item("ARMO", 0x13951), Item("ARMO", 0x13952), Item("ARMO", 0x13953), Item("ARMO", 0x13955))));

        Assert.True(result.Generation!.Complete);
        Assert.NotNull(result.Generation.DefaultOutfitItems);
        Assert.Equal(new uint[] { 0x13951, 0x13952, 0x13953, 0x13955 },
            result.Generation.DefaultOutfitItems.Select(item => item.ItemFormId));
        Assert.All(result.Generation.DefaultOutfitItems, item => Assert.Equal(1, item.Count));
        Assert.Equal(new uint[] { 0x13951, 0x13952, 0x13953, 0x13955 }, result.Inventory.Select(row => row.ItemFormId));
        Assert.All(result.Inventory, row =>
        {
            Assert.Equal("DefaultOutfit", row.DeclarationGroup);
            Assert.Equal(0xA00u, row.DeclaringRecordFormId);
        });
        Assert.Equal(new uint[] { 0x13951, 0x13952, 0x13953, 0x13955 }, observations.Select(item => item.FormId));
        Assert.Equal(new[] { 0, 4, 8, 12 }, observations.Select(item => item.FieldOffset));
        Assert.All(observations, item =>
        {
            Assert.Equal("INAM", item.SubrecordSignature);
            Assert.Equal(1, item.SubrecordOrdinal);
            Assert.Equal(SchemaFormIdOrigin.TypedField, item.Origin);
        });
    }

    /// <summary>Empty or non-word-aligned INAM remains an explicit refusal while an intact sibling is retained.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(17)]
    public void MalformedPackedOutfitRetainsRawFramingAndMarksGenerationIncomplete(int length)
    {
        byte[] packed = [0x51, 0x39, 0x01, 0x00, 0x52, 0x39, 0x01, 0x00,
            0x53, 0x39, 0x01, 0x00, 0x55, 0x39, 0x01, 0x00];
        var malformed = new byte[length];
        packed.AsSpan(0, Math.Min(packed.Length, length)).CopyTo(malformed);
        var outfit = Record("OTFT", 0xA00, new("INAM", malformed), new("INAM", packed));
        var result = Preview(new ActorInspector(Collection(Npc(new RawSubrecord("DOFT", U32(0xA00))), outfit,
            Item("ARMO", 0x13951), Item("ARMO", 0x13952), Item("ARMO", 0x13953), Item("ARMO", 0x13955))));

        var raw = Assert.Single(Flatten(outfit.DecodedTree!), node => node.IsRaw);
        Assert.Equal("INAM", raw.Signature);
        Assert.Equal(malformed, Assert.IsType<byte[]>(raw.RawValue));
        Assert.False(result.Generation!.Complete);
        Assert.Contains("SkyrimPreviewOutfitUnsupported", result.Generation.Notices);
        Assert.NotNull(result.Generation.DefaultOutfitItems);
        Assert.Equal(new uint[] { 0x13951, 0x13952, 0x13953, 0x13955 },
            result.Generation.DefaultOutfitItems.Select(item => item.ItemFormId));
        Assert.Equal(4, result.Inventory.Count);
    }

    [Fact]
    public void MalformedOutfitEntryRetainsGoodSiblingsWithoutClaimingACompleteResult()
    {
        var result = Preview(new ActorInspector(Collection(Npc(Cnto(0x911, 2), new("DOFT", U32(0xA00))),
            Item("MISC", 0x911), Record("OTFT", 0xA00, new("INAM", [0x12, 0xB, 0]),
                new("INAM", U32(0xB11))), Item("ARMO", 0xB11))));

        Assert.False(result.Generation!.Complete);
        Assert.Equal(0x911u, Assert.Single(result.Generation.Items).ItemFormId);
        Assert.Equal(0xB11u, Assert.Single(result.Generation.DefaultOutfitItems!).ItemFormId);
        Assert.Contains("SkyrimPreviewOutfitUnsupported", result.Generation.Notices);
        Assert.DoesNotContain(result.Inventory, row => row.ItemFormId == 0xB12);
    }

    [Fact]
    public void InventoryAndOutfitShareTheExistingRowBudgetWithoutAnOutfitFallback()
    {
        var records = Collection(Item("MISC", 0x911), Item("ARMO", 0xB11));
        var token = TestContext.Current.CancellationToken;
        var generator = new ActorInventoryGenerator(records, new Dictionary<uint, BethesdaMultitool.Core.Formats.Esm.Models.Records.Item.LeveledListRecord>(),
            new ActorInventoryIndex(records, token), Actor, Actor, 1, 7, token);
        var input = Enumerable.Range(0, 2048).Select(_ => new InventoryItem(0x911, 1)).ToArray();
        var result = generator.Generate(input, null, [new InventoryItem(0xB11, 1)], 0xA00);

        Assert.Equal(2048, result.Rows.Count);
        Assert.Equal(2048, result.Generation.Items.Count);
        Assert.Empty(result.Generation.DefaultOutfitItems!);
        Assert.False(result.Generation.Complete);
        Assert.Contains("Truncated", result.Generation.Notices);
    }

    [Fact]
    public void DeclaringRecordNamespaceMapsInventoryOutfitAndNestedEntriesIndependently()
    {
        var calls = new List<(uint, uint)>();
        var identity = new ActorSourceIdentity
        {
            MapSchemaReference = (declaring, local) =>
            {
                calls.Add((declaring, local));
                if (local == 0) return 0;
                return declaring == Actor ? local + 0x01000000 : declaring == 0x01000A00 ? local + 0x02000000 : local + 0x03000000;
            },
            ResolveWinningPlugin = id => id switch { 0x01000900 => "Items.esp", 0x01000A00 => "Outfit.esp", _ => null }
        };
        var records = Collection(Npc(Cnto(0x900, 1), new("DOFT", U32(0xA00))),
            List(0x01000900, 0, 0, Lvlo(1, 0x911, 2)), Item("MISC", 0x03000911),
            Record("OTFT", 0x01000A00, new RawSubrecord("INAM", U32(0xB11))), Item("ARMO", 0x02000B11));
        var result = new ActorInspector(records, identity).Inspect(Actor, false, 1, 7,
            TestContext.Current.CancellationToken)!;

        Assert.True(result.Generation!.Complete);
        Assert.Equal(0x03000911u, Assert.Single(result.Generation.Items).ItemFormId);
        Assert.Equal(0x02000B11u, Assert.Single(result.Generation.DefaultOutfitItems!).ItemFormId);
        Assert.Contains((0x01000900u, 0x911u), calls);
        Assert.Contains((0x01000A00u, 0xB11u), calls);
        Assert.Equal("Items.esp", result.Inventory[1].DeclaringRecordPlugin);
        Assert.Equal("Outfit.esp", result.Inventory[2].DeclaringRecordPlugin);
    }

    [Fact]
    public void CancellationDuringOutfitCaptureLeavesNoPublishedGenerationOrPoisonedNextRequest()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var records = Collection(Npc(Cnto(0x911, 2), new("DOFT", U32(0xA00))), Item("MISC", 0x911),
            Record("OTFT", 0xA00, new RawSubrecord("INAM", U32(0xB11))), Item("ARMO", 0xB11));
        var inspector = new ActorInspector(records, new ActorSourceIdentity
        {
            MapSchemaReference = (declaring, local) =>
            {
                if (declaring == 0xA00) cancellation.Cancel();
                return local;
            }
        });
        var exception = Assert.Throws<OperationCanceledException>(() => inspector.Inspect(Actor, false, 1, 7, cancellation.Token));
        Assert.Equal(cancellation.Token, exception.CancellationToken);
        var result = Preview(inspector);
        Assert.True(result.Generation!.Complete);
        Assert.Equal(2, Assert.Single(result.Generation.Items).Count);
        Assert.Equal(0xB11u, Assert.Single(result.Generation.DefaultOutfitItems!).ItemFormId);
    }

    [Fact]
    public void ActualSelectedViewMapsTheOverriddenOutfitThroughItsOwnWinningPlugin()
    {
        var order = PluginLoadOrder.Create(["Unused.esm", "Base.esm", "Actors.esp", "Patch.esp"], false,
            path => path == "Actors.esp" ? ["Base.esm"] : path == "Patch.esp" ? ["Actors.esp", "Base.esm"] : []);
        var npc = Npc(Cnto(0x911, 2), new("DOFT", U32(0x01000A00))) with { FormId = 0x01000800 };
        var original = Record("OTFT", 0x01000A00, new RawSubrecord("INAM", U32(0xB12)));
        var winner = Record("OTFT", 0xA00, new RawSubrecord("INAM", U32(0x01000B11)));
        var selected = LoadOrderSelectionView.FromParsedSources(order,
        [
            (order.Entries[0], Collection(), new EsmRecordScanResult()),
            (order.Entries[1], Collection(Item("MISC", 0x911), Item("ARMO", 0xB11), Item("ARMO", 0xB12)),
                Scan(("MISC", 0x911), ("ARMO", 0xB11), ("ARMO", 0xB12))),
            (order.Entries[2], Collection(npc, original), Scan(("NPC_", 0x01000800), ("OTFT", 0x01000A00))),
            (order.Entries[3], Collection(winner), Scan(("OTFT", 0xA00)))
        ]);
        var result = new ActorInspector(selected.Records, ActorSourceIdentity.FromSelectedView(selected))
            .Inspect(0x02000800, false, 1, 7, TestContext.Current.CancellationToken)!;

        Assert.True(result.Generation!.Complete);
        Assert.Equal(0x01000911u, Assert.Single(result.Generation.Items).ItemFormId);
        Assert.Equal(0x01000B11u, Assert.Single(result.Generation.DefaultOutfitItems!).ItemFormId);
        Assert.Equal(0x02000A00u, result.Generation.DefaultOutfitFormId);
        Assert.Equal(0x02000A00u, result.Inventory[1].DeclaringRecordFormId);
        Assert.Equal("Patch.esp", result.Inventory[1].DeclaringRecordPlugin);
        Assert.Equal("Base.esm", result.Inventory[1].ItemDefiningPlugin);
        Assert.Equal(0x01000B11u, Assert.IsType<uint>(winner.DecodedTree![0].Children.Single().RawValue));
    }

    private static ActorInspection Preview(ActorInspector inspector, ushort level = 1, uint seed = 7) =>
        inspector.Inspect(Actor, false, level, seed, TestContext.Current.CancellationToken)!;

    private static RecordCollection Collection(params GenericEsmRecord[] records) =>
        new() { Game = BethesdaGame.Skyrim, GenericRecords = records.ToList() };

    private static GenericEsmRecord Item(string type, uint id) => new() { RecordType = type, FormId = id };
    private static GenericEsmRecord Npc(params RawSubrecord[] fields) => Record("NPC_", Actor, [new("ACBS", new byte[24]), .. fields]);
    private static GenericEsmRecord Record(string type, uint id, params RawSubrecord[] fields) => new()
    {
        FormId = id, RecordType = type, DecodedTree = SchemaRecordDecoder.Decode(EsmSchemas.IndexForGame(BethesdaGame.Skyrim)![type], fields,
            game: BethesdaGame.Skyrim)
    };
    private static GenericEsmRecord List(uint id, byte flags, byte chance, params RawSubrecord[] entries) =>
        Record("LVLI", id, [new("LVLD", [chance]), new("LVLF", [flags]),
            new("LLCT", [(byte)entries.Count(entry => entry.Signature == "LVLO")]), .. entries]);
    private static RawSubrecord Cnto(uint id, int count) => new("CNTO", [.. U32(id), .. U32(unchecked((uint)count))]);
    private static RawSubrecord Lvlo(ushort level, uint id, ushort count)
    {
        var bytes = new byte[12];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, level);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), id);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(8), count);
        return new("LVLO", bytes);
    }
    private static byte[] U32(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        return bytes;
    }
    private static JsonDocument Json(ActorInspection actor)
    {
        using var output = new MemoryStream();
        ActorInspectionJsonWriter.Write(output, actor, "literal-skyrim.esp", 1);
        return JsonDocument.Parse(output.ToArray());
    }
    private static EsmRecordScanResult Scan(params (string Type, uint Id)[] records) => new()
    {
        MainRecords = records.Select((record, index) => new DetectedMainRecord(record.Type, 0, 0, record.Id,
            24L + index * 24, false)).ToList()
    };
    private static IEnumerable<DecodedNode> Flatten(IEnumerable<DecodedNode> nodes) => nodes.SelectMany(node =>
        node.Signature is not null ? new[] { node } : Flatten(node.Children));
}
