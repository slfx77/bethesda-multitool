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

/// <summary>TES4 schema bytes exercise inventory preview without Fallout actor offsets or game archives.</summary>
public sealed class OblivionActorInventoryTests
{
    private const uint Actor = 0x800;
    private const uint Leaf = 0xA00;
    private const uint Sibling = 0xA01;

    [Fact]
    public void EmptyAuthoredInventoryProducesCompleteEmptyGeneration()
    {
        var detail = Preview(new ActorInspector(Records(Npc(), Item(Leaf))));

        Assert.Equal(BethesdaGame.Oblivion, detail.Game);
        Assert.True(detail.Generation!.Complete);
        Assert.Empty(detail.Generation.Items);
        Assert.Empty(detail.Generation.Notices);
        Assert.Empty(detail.Inventory);
    }

    [Fact]
    public void NestedListsUseExplicitTierAndMultiplyCountsWhilePreservingSourceIdentity()
    {
        var records = Records(Npc(Cnto(0x900, 2)),
            List(0x900, 0, Lvlo(1, Sibling, 9), Lvlo(5, 0x901, 3)),
            List(0x901, 0, Lvlo(1, Leaf, 4)), Item(Leaf), Item(Sibling));
        var identity = new ActorSourceIdentity
        {
            PrimaryFileName = "Oblivion.esm",
            ResolveDefiningPlugin = static id => id == Leaf ? "Items.esm" : "Oblivion.esm",
            ResolveWinningPlugin = static id => id == Actor ? "Actors.esp"
                : id == Leaf ? "ItemsOverride.esp" : "Oblivion.esm"
        };
        var detail = Preview(new ActorInspector(records, identity));
        var concrete = Assert.Single(detail.Generation!.Items);

        Assert.True(detail.Generation.Complete);
        Assert.Equal(Leaf, concrete.ItemFormId);
        Assert.Equal(24, concrete.Count); // CNTO 2 * outer LVLO 3 * inner LVLO 4.
        Assert.DoesNotContain(detail.Generation.Items, item => item.ItemFormId == Sibling);
        Assert.All(detail.Inventory, row => Assert.Equal("Actors.esp", row.SourceActorPlugin));
        var leafRow = Assert.Single(detail.Inventory, row => row.ItemFormId == Leaf);
        Assert.Equal("Items.esm", leafRow.ItemDefiningPlugin);
        Assert.Equal("ItemsOverride.esp", leafRow.ItemWinningPlugin);
        Assert.Empty(records.Npcs); // The semantic source remains schema-primary.
        Assert.Empty(records.LeveledLists);
    }

    [Fact]
    public void MalformedCntoKeepsKnownSiblingAndMarksGenerationIncomplete()
    {
        var truncated = Cnto(Leaf, 3).Data[..7];
        var detail = Preview(new ActorInspector(Records(
            Npc(new RawSubrecord("CNTO", truncated), Cnto(Sibling, 2)), Item(Leaf), Item(Sibling))));

        AssertPartialSibling(detail);
        Assert.DoesNotContain(detail.Generation!.Items, item => item.ItemFormId == Leaf);
    }

    [Fact]
    public void MalformedLvLoNeverInventsAConcreteLeafOrErasesKnownRootSibling()
    {
        var truncated = Lvlo(1, Leaf, 3).Data[..7];
        var detail = Preview(new ActorInspector(Records(Npc(Cnto(0x900, 1), Cnto(Sibling, 2)),
            List(0x900, 0, new RawSubrecord("LVLO", truncated)), Item(Leaf), Item(Sibling))));

        AssertPartialSibling(detail);
        Assert.DoesNotContain(detail.Generation!.Items, item => item.ItemFormId == Leaf);
    }

    [Theory]
    [InlineData("LVLD")]
    [InlineData("LVLF")]
    public void MissingRequiredListMetadataRemainsIncomplete(string missingSignature)
    {
        RawSubrecord[] fields = [new("LVLD", [0]), new("LVLF", [0]), Lvlo(1, Leaf, 3)];
        var list = Record("LVLI", 0x900, fields.Where(field => field.Signature != missingSignature).ToArray());
        var detail = Preview(new ActorInspector(Records(Npc(Cnto(0x900, 1), Cnto(Sibling, 2)),
            list, Item(Leaf), Item(Sibling))));

        Assert.False(detail.Generation!.Complete);
        Assert.Contains("SchemaInventoryPartial", detail.Generation.Notices);
        Assert.Contains(detail.Generation.Items, item => item.ItemFormId == Sibling && item.Count == 2);
    }

    [Fact]
    public void FalloutUseAllBitIsUnsupportedForOblivionItemLists()
    {
        // TES4 LVLI defines only bits 0 and 1; bit 2 must not bypass level selection as Fallout UseAll.
        var detail = Preview(new ActorInspector(Records(Npc(Cnto(0x900, 1), Cnto(Sibling, 2)),
            List(0x900, 4, Lvlo(99, Leaf, 3)), Item(Leaf), Item(Sibling))));

        Assert.False(detail.Generation!.Complete);
        Assert.Contains("UnsupportedFlags", detail.Generation.Notices);
        var concrete = Assert.Single(detail.Generation.Items);
        Assert.Equal(Sibling, concrete.ItemFormId);
        Assert.Equal(2, concrete.Count);
    }

    [Fact]
    public void ExhaustedListCaptureNeverRollsItsPartialPrefixAndKeepsIndependentRootItem()
    {
        var decoded = List(0x900, 0, Lvlo(1, Leaf, 3)).DecodedTree!;
        var entry = Assert.Single(decoded.SelectMany(node => node.Children), node => node.Signature == "LVLO");
        // 40,000 declarations fit within the 65,536-work bound for field discovery, but not
        // discovery plus entry capture. Reuse one decoded entry instead of decoding a large byte fixture.
        var oversized = new GenericEsmRecord
        {
            FormId = 0x900,
            RecordType = "LVLI",
            DecodedTree = [.. decoded.Where(node => node.Signature is "LVLD" or "LVLF"),
                .. Enumerable.Repeat(entry, 40_000)]
        };
        var detail = Preview(new ActorInspector(Records(Npc(Cnto(0x900, 1), Cnto(Sibling, 2)),
            oversized, Item(Leaf), Item(Sibling))));

        Assert.False(detail.Generation!.Complete);
        Assert.Contains("Truncated", detail.Generation.Notices);
        var concrete = Assert.Single(detail.Generation.Items);
        Assert.Equal(Sibling, concrete.ItemFormId);
        Assert.Equal(2, concrete.Count);
        Assert.DoesNotContain(detail.Generation.Items, item => item.ItemFormId == Leaf);
    }

    [Fact]
    public void CanceledInspectionDoesNotPoisonTheNextPreview()
    {
        var inspector = new ActorInspector(Records(Npc(Cnto(Leaf, 3)), Item(Leaf)));
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cancellation.Cancel();

        var exception = Assert.Throws<OperationCanceledException>(() =>
            inspector.Inspect(Actor, false, 5, 7, cancellation.Token));
        Assert.Equal(cancellation.Token, exception.CancellationToken);
        var after = Preview(inspector);
        Assert.True(after.Generation!.Complete);
        var concrete = Assert.Single(after.Generation.Items);
        Assert.Equal(Leaf, concrete.ItemFormId);
        Assert.Equal(3, concrete.Count);
    }

    private static ActorInspection Preview(ActorInspector inspector)
    {
        var detail = inspector.Inspect(Actor, false, 5, 7, TestContext.Current.CancellationToken);
        Assert.NotNull(detail);
        Assert.NotNull(detail.Generation);
        return detail;
    }

    private static void AssertPartialSibling(ActorInspection detail)
    {
        Assert.False(detail.Generation!.Complete);
        Assert.Contains("SchemaInventoryPartial", detail.Generation.Notices);
        var concrete = Assert.Single(detail.Generation.Items);
        Assert.Equal(Sibling, concrete.ItemFormId);
        Assert.Equal(2, concrete.Count);
    }

    private static RecordCollection Records(params GenericEsmRecord[] records) => new()
    {
        Game = BethesdaGame.Oblivion,
        GenericRecords = records.ToList()
    };

    private static GenericEsmRecord Npc(params RawSubrecord[] fields) => Record("NPC_", Actor, fields);

    private static GenericEsmRecord Item(uint id) => new() { FormId = id, RecordType = "WEAP" };

    private static GenericEsmRecord List(uint id, byte flags, params RawSubrecord[] entries) =>
        Record("LVLI", id, [new("LVLD", [0]), new("LVLF", [flags]), .. entries]);

    private static GenericEsmRecord Record(string signature, uint id, params RawSubrecord[] fields) => new()
    {
        FormId = id,
        RecordType = signature,
        DecodedTree = SchemaRecordDecoder.Decode(EsmSchemas.IndexForGame(BethesdaGame.Oblivion)![signature],
            fields, game: BethesdaGame.Oblivion)
    };

    private static RawSubrecord Cnto(uint id, int count)
    {
        var bytes = new byte[8];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, id);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), count);
        return new RawSubrecord("CNTO", bytes);
    }

    private static RawSubrecord Lvlo(ushort level, uint id, ushort count)
    {
        var bytes = new byte[12];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, level);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), id);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(8), count);
        return new RawSubrecord("LVLO", bytes);
    }
}
