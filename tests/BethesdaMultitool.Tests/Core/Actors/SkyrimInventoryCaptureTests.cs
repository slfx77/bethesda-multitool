// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using BethesdaMultitool.Core.Actors;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.RecordModel;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Actors;

/// <summary>Separates bounded authored display expansion from the same original-schema seeded inventory policy.</summary>
public sealed class SkyrimInventoryCaptureTests
{
    private const uint Actor = 0x800;
    private static readonly uint[] _expectedOutfit = [0xB11, 0xB12];

    /// <summary>Original empty-list framing permits an omitted count; an explicit zero remains an equivalent control.</summary>
    /// <param name="includeCount">Whether the empty list stores the optional explicit zero count.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AuthoredEmptyListWithoutCountRemainsACompleteEmptySelection(bool includeCount)
    {
        var fields = new List<RawSubrecord>
        {
            new("EDID", "LItemEnchRingEnchanting\0"u8.ToArray()),
            new("OBND", new byte[12]), new("LVLD", [0]), new("LVLF", [3])
        };
        if (includeCount) { fields.Add(new("LLCT", [0])); }
        var result = Preview(new ActorInspector(Collection(Npc(Cnto(0x100E6C)),
            Record("LVLI", 0x100E6C, fields.ToArray()))));
        Assert.True(result.Generation!.Complete);
        Assert.Empty(result.Generation.Items);
        Assert.Empty(result.Generation.Notices);
        Assert.Equal("NoEligible", Assert.Single(result.Inventory).Status);
    }

    /// <summary>Malformed count/entry framing and independent source failures cannot inherit the omitted-empty-count rule.</summary>
    /// <param name="failure">The original source condition that must remain incomplete.</param>
    [Theory]
    [InlineData("entry-without-count")]
    [InlineData("malformed-entry-without-count")]
    [InlineData("truncated-count")]
    [InlineData("duplicate-count")]
    [InlineData("nonzero-empty-count")]
    [InlineData("unsupported-flags")]
    [InlineData("missing-global")]
    [InlineData("malformed-ownership")]
    public void InvalidEmptyOrUncountedListStillRefusesGeneration(string failure)
    {
        var fields = new List<RawSubrecord> { new("LVLD", [0]), new("LVLF", [3]) };
        switch (failure)
        {
            case "entry-without-count":
                fields.Add(Lvlo(1, 0x911));
                break;
            case "malformed-entry-without-count":
                fields.Add(new("LVLO", [1, 0, 0]));
                break;
            case "truncated-count":
                fields.Add(new("LLCT", []));
                break;
            case "duplicate-count":
                fields.Add(new("LLCT", [0]));
                fields.Add(new("LLCT", [0]));
                break;
            case "nonzero-empty-count":
                fields.Add(new("LLCT", [1]));
                break;
            case "unsupported-flags":
                fields[1] = new("LVLF", [128]);
                break;
            case "missing-global":
                fields.Add(new("LVLG", U32(0x930)));
                break;
            case "malformed-ownership":
                fields.Add(new("COED", [1]));
                break;
        }
        var result = Preview(new ActorInspector(Collection(Npc(Cnto(0x900)),
            Record("LVLI", 0x900, fields.ToArray()), Item("MISC", 0x911))));
        Assert.False(result.Generation!.Complete);
        Assert.Empty(result.Generation.Items);
        Assert.DoesNotContain(result.Inventory, row => row.Status == "NoEligible");
    }

    /// <summary>A valid low-level branch beyond the capped authored display still supplies its selected item and ordered outfit.</summary>
    [Fact]
    public void SeededSelectionBeyondDisplayCapRetainsSourceOrderAndRepeatability()
    {
        var records = Collection(Npc(Cnto(0x900), new("DOFT", U32(0xA00))),
            List(0x900, Lvlo(40, 0x901), Lvlo(1, 0x903)),
            List(0x901, Enumerable.Repeat(Lvlo(1, 0x902), 64).ToArray()),
            List(0x902, Enumerable.Repeat(Lvlo(1, 0x911), 64).ToArray()),
            List(0x903, Lvlo(1, 0x912)), Item("MISC", 0x911), Item("MISC", 0x912),
            Record("OTFT", 0xA00, new RawSubrecord("INAM", [.. U32(0xB11), .. U32(0xB12)])),
            Item("ARMO", 0xB11), Item("ARMO", 0xB12));
        var inspector = new ActorInspector(records);
        var authored = inspector.Inspect(Actor, false, 20, cancellationToken: TestContext.Current.CancellationToken)!;
        Assert.Equal(2048, authored.Inventory.Count);
        Assert.Equal("Truncated", authored.InventoryNotice);
        Assert.DoesNotContain(authored.Inventory, row => row.ItemFormId == 0x912);

        var first = Preview(inspector);
        var repeat = Preview(inspector);
        var generation = Assert.IsType<ActorInventoryGeneration>(first.Generation);
        Assert.True(generation.Complete);
        Assert.Empty(generation.Notices);
        Assert.Equal(0x912u, Assert.Single(generation.Items).ItemFormId);
        Assert.Equal(_expectedOutfit, generation.DefaultOutfitItems!.Select(item => item.ItemFormId));
        Assert.Equal(generation.Items, repeat.Generation!.Items);
        Assert.Equal(generation.DefaultOutfitItems, repeat.Generation.DefaultOutfitItems);
        Assert.Equal(5, first.Inventory.Count);
        Assert.Equal(0x903u, first.Inventory[2].DeclaringRecordFormId);
        Assert.Equal(0xA00u, first.Inventory[3].DeclaringRecordFormId);
        Assert.Equal("DefaultOutfit", first.Inventory[3].DeclarationGroup);
    }

    /// <summary>The prior conservative completeness policy still observes malformed reachable lists even when the roll avoids them.</summary>
    [Fact]
    public void MalformedUnselectedListStillMarksGenerationIncomplete()
    {
        var malformed = Record("LVLI", 0x901, new("LVLD", [0]), new("LVLF", [0]),
            new("LLCT", [0]), Lvlo(1, 0x911));
        var result = Preview(new ActorInspector(Collection(Npc(Cnto(0x900)),
            List(0x900, Lvlo(40, 0x901), Lvlo(1, 0x912)), malformed,
            Item("MISC", 0x911), Item("MISC", 0x912))));
        Assert.False(result.Generation!.Complete);
        Assert.Equal(0x912u, Assert.Single(result.Generation.Items).ItemFormId);
        Assert.Contains("SchemaInventoryPartial", result.Generation.Notices);
    }

    /// <summary>Absent bytes, records and source namespaces cannot turn an unseen list into a successful concrete item.</summary>
    /// <param name="failure">The independent source failure under test.</param>
    /// <param name="status">The unchanged generator's required failure status.</param>
    [Theory]
    [InlineData("schema", "SkyrimPreviewIncomplete")]
    [InlineData("missing", "Unresolved")]
    [InlineData("namespace", "SchemaNamespaceUnavailable")]
    public void FailedListCaptureNeverPublishesConcreteFallback(string failure, string status)
    {
        var records = Collection(Npc(Cnto(0x900)), Item("MISC", 0x911));
        if (failure != "missing")
        {
            records.GenericRecords.Add(failure == "schema" ? Item("LVLI", 0x900) : List(0x900, Lvlo(1, 0x911)));
        }
        var identity = new ActorSourceIdentity
        {
            MapSchemaReference = (declaring, local) =>
                failure == "namespace" && declaring == 0x900 && local == 0 ? null : local
        };
        var result = Preview(new ActorInspector(records, identity));
        Assert.False(result.Generation!.Complete);
        Assert.Empty(result.Generation.Items);
        Assert.Contains(result.Inventory, row => row.Status == status);
    }

    /// <summary>A captured cycle remains incomplete rather than looking like a repeated acyclic source.</summary>
    [Fact]
    public void ActiveCycleIsNotHiddenByCompletedSourceMemo()
    {
        var result = Preview(new ActorInspector(Collection(Npc(Cnto(0x900)),
            List(0x900, Lvlo(1, 0x901)), List(0x901, Lvlo(1, 0x900)))));
        Assert.False(result.Generation!.Complete);
        Assert.Empty(result.Generation.Items);
        Assert.Contains(result.Inventory, row => row.Status == "Cycle");
    }

    /// <summary>A source checked shallowly must be checked again when a later root reaches it beyond the existing depth limit.</summary>
    [Fact]
    public void DeeperRepeatedSourceRetainsDepthRefusal()
    {
        var records = Collection(Npc(Cnto(0x900), Cnto(0x1000)),
            List(0x900, Lvlo(1, 0x911)), Item("MISC", 0x911));
        for (uint index = 0; index < 16; index++)
        {
            records.GenericRecords.Add(List(0x1000 + index, Lvlo(1, index == 15 ? 0x900 : 0x1001 + index)));
        }
        var result = Preview(new ActorInspector(records));
        Assert.Null(result.Generation);
        Assert.Equal("SkyrimPreviewIncomplete", result.InventoryNotice);
        Assert.Contains(result.Inventory, row => row.InspectionIssues.Contains("Truncated"));
    }

    /// <summary>Capture remains bounded when the unique source graph itself exceeds the existing work budget.</summary>
    [Fact]
    public void CaptureWorkExhaustionCannotPublishPartialGraphAsComplete()
    {
        var records = Collection(Npc(Cnto(0x900)), Item("MISC", 0x911));
        var roots = new List<RawSubrecord>();
        for (uint index = 0; index < 160; index++)
        {
            roots.Add(Lvlo(1, 0x1000 + index));
            records.GenericRecords.Add(List(0x1000 + index,
                Enumerable.Repeat(Lvlo(1, 0x911), byte.MaxValue).ToArray()));
        }
        records.GenericRecords.Add(List(0x900, roots.ToArray()));
        var result = Preview(new ActorInspector(records));
        Assert.Null(result.Generation);
        Assert.Equal("SkyrimPreviewIncomplete", result.InventoryNotice);
        Assert.InRange(result.Inventory.Count, 0, 2048);
    }

    /// <summary>Partial captures still return bounded authored declarations without inventing a seeded inventory.</summary>
    [Fact]
    public void PartialSourceRetainsAuthoredFallbackAndPreviewRefusal()
    {
        var result = Preview(new ActorInspector(Collection(Npc(Cnto(0x911)), Item("MISC", 0x911)),
            new ActorSourceIdentity { IsPartialCapture = true }));
        Assert.Null(result.Generation);
        Assert.Equal("SchemaNamespaceUnavailable", result.InventoryNotice);
        Assert.Equal(0x911u, Assert.Single(result.Inventory).ItemFormId);
    }

    /// <summary>Cancellation during unique-list acquisition publishes nothing and cannot poison a later inspection.</summary>
    [Fact]
    public void CaptureCancellationLeavesTheNextRequestIntact()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var source = new ActorSourceIdentity
        {
            MapSchemaReference = (declaring, local) =>
            {
                if (declaring == 0x900 && local == 0)
                {
                    cancellation.Cancel();
                }
                return local;
            }
        };
        var inspector = new ActorInspector(Collection(Npc(Cnto(0x900)), List(0x900, Lvlo(1, 0x911)),
            Item("MISC", 0x911)), source);
        var exception = Assert.Throws<OperationCanceledException>(() => inspector.Inspect(Actor, false, 20, 1,
            cancellation.Token));
        Assert.Equal(cancellation.Token, exception.CancellationToken);
        Assert.True(Preview(inspector).Generation!.Complete);
    }

    /// <summary>Runs the same explicit level and seed through the public inspector boundary.</summary>
    /// <param name="inspector">Inspector retaining the original source collection.</param>
    /// <returns>The selected actor inspection, including any explicit refusal.</returns>
    private static ActorInspection Preview(ActorInspector inspector) =>
        inspector.Inspect(Actor, false, 20, 1, TestContext.Current.CancellationToken)!;

    /// <summary>Retains the ordered original schema records in a Skyrim source collection.</summary>
    /// <param name="records">Ordered source records; later duplicates keep the normal winner policy.</param>
    /// <returns>A source collection containing those same record instances.</returns>
    private static RecordCollection Collection(params GenericEsmRecord[] records) =>
        new() { Game = BethesdaGame.Skyrim, GenericRecords = records.ToList() };

    /// <summary>Creates an explicitly typed concrete or unavailable source record.</summary>
    /// <param name="type">Original record signature.</param>
    /// <param name="id">Source FormID.</param>
    /// <returns>A record with no invented decoded payload.</returns>
    private static GenericEsmRecord Item(string type, uint id) => new() { RecordType = type, FormId = id };

    /// <summary>Supplies complete literal configuration before the original inventory declarations.</summary>
    /// <param name="fields">Ordered source declarations after configuration.</param>
    /// <returns>The actual-schema actor record.</returns>
    private static GenericEsmRecord Npc(params RawSubrecord[] fields) =>
        Record("NPC_", Actor, [new("ACBS", new byte[24]), .. fields]);

    /// <summary>Decodes literal source bytes with the actual Skyrim schema.</summary>
    /// <param name="type">Original record signature.</param>
    /// <param name="id">Source FormID.</param>
    /// <param name="fields">Ordered raw source subrecords.</param>
    /// <returns>A record whose typed tree comes from the production decoder.</returns>
    private static GenericEsmRecord Record(string type, uint id, params RawSubrecord[] fields) => new()
    {
        FormId = id,
        RecordType = type,
        DecodedTree = SchemaRecordDecoder.Decode(EsmSchemas.IndexForGame(BethesdaGame.Skyrim)![type], fields,
            game: BethesdaGame.Skyrim)
    };

    /// <summary>Stores the exact list count and original entry order without selecting a branch.</summary>
    /// <param name="id">Source list FormID.</param>
    /// <param name="entries">Original ordered LVLO declarations.</param>
    /// <returns>A decoded source list with explicit zero flags and chance-none.</returns>
    private static GenericEsmRecord List(uint id, params RawSubrecord[] entries) =>
        Record("LVLI", id, [new("LVLD", [0]), new("LVLF", [0]), new("LLCT", [(byte)entries.Length]), .. entries]);

    /// <summary>Creates one original inventory declaration.</summary>
    /// <param name="id">Source item or list FormID.</param>
    /// <returns>The literal CNTO with unit count.</returns>
    private static RawSubrecord Cnto(uint id) => new("CNTO", [.. U32(id), 1, 0, 0, 0]);

    /// <summary>Stores an independently chosen source level, item and unit count.</summary>
    /// <param name="level">Authored eligibility level.</param>
    /// <param name="id">Source item or list FormID.</param>
    /// <returns>The original twelve-byte LVLO framing.</returns>
    private static RawSubrecord Lvlo(ushort level, uint id)
    {
        var bytes = new byte[12];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, level);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), id);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(8), 1);
        return new("LVLO", bytes);
    }

    /// <summary>Writes an exact little-endian source FormID.</summary>
    /// <param name="value">The unsigned source value.</param>
    /// <returns>An owned four-byte array.</returns>
    private static byte[] U32(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        return bytes;
    }
}
