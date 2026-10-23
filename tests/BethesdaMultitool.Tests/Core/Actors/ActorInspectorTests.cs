using System.Text.Json;
using BethesdaMultitool.Core.Actors;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Item;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Formats.Esm.Subrecords;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Actors;

/// <summary>Verifies inventory provenance, level eligibility, and bounds without requiring game assets.</summary>
public sealed class ActorInspectorTests
{
    /// <summary>Missing statistics stay absent while explicit zero values remain visible.</summary>
    [Fact]
    public void Statistics_PreservesMissingAndExplicitZero()
    {
        var inspector = new ActorInspector(new RecordCollection
        {
            Npcs = [new NpcRecord { FormId = 1, BaseHealth = 0, SpecialStats = [1, 2, 3, 4, 5, 6, 7] }]
        });
        var detail = inspector.Inspect(1, false, cancellationToken: TestContext.Current.CancellationToken)!;
        Assert.Contains(detail.Statistics, value => value.Key == "BaseHealth" && value.Value == "0");
        Assert.Contains(detail.Statistics, value => value.Key == "Luck" && value.Value == "7");
        Assert.DoesNotContain(detail.Statistics, value => value.Key == "Level");
        Assert.Null(inspector.Inspect(2, false, cancellationToken: TestContext.Current.CancellationToken));
    }

    /// <summary>Leveled declarations remain unresolved when the user supplied no preview level.</summary>
    [Fact]
    public void Inventory_RequiresExplicitLevel()
    {
        var detail = Inspector(0).Inspect(1, false, cancellationToken: TestContext.Current.CancellationToken)!;
        Assert.Single(detail.Inventory);
        Assert.Equal("LevelRequired", detail.InventoryNotice);
        Assert.Equal((byte)25, detail.Inventory[0].ChanceNone);
        Assert.Equal((uint)400, detail.Inventory[0].GlobalFormId);
    }

    /// <summary>The highest eligible tier is used unless all-level eligibility is explicitly enabled.</summary>
    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 2)]
    public void Inventory_RespectsLevelTierFlag(byte flags, int candidateCount)
    {
        var detail = Inspector(flags).Inspect(1, false, 5, cancellationToken: TestContext.Current.CancellationToken)!;
        var candidates = detail.Inventory.Where(item => item.Status == "Candidate").ToArray();
        Assert.Equal(candidateCount, candidates.Length);
        Assert.Contains(candidates, item => item.ItemFormId == 202 && item.Count == 6);
        Assert.DoesNotContain(candidates, item => item.ItemFormId == 203);
        Assert.All(candidates, item => Assert.Equal((uint)1, item.SourceActor));
    }

    /// <summary>Inherited inventory reports the originating actor and retains ownership data.</summary>
    [Fact]
    public void Inventory_PreservesTemplateAndOwnership()
    {
        var child = new NpcRecord { FormId = 1, Template = 2, Stats = Stats(0x100) };
        var source = new NpcRecord { FormId = 2, Inventory = [new InventoryItem(200, 3) { OwnerFormId = 9, ItemCondition = 0.5f }] };
        var inspector = new ActorInspector(new RecordCollection { Npcs = [child, source] });
        var row = Assert.Single(inspector.Inspect(1, false, cancellationToken: TestContext.Current.CancellationToken)!.Inventory);
        Assert.Equal("Inherited", row.Status);
        Assert.Equal((uint)2, row.SourceActor);
        Assert.Equal((uint)9, row.OwnerFormId);
        Assert.Equal(0.5f, row.ItemCondition);
    }

    /// <summary>Inventory inheritance cannot loop indefinitely or silently select a leveled actor template.</summary>
    [Fact]
    public void Inventory_ReportsTemplateCycleAndMissingTemplate()
    {
        var inspector = new ActorInspector(new RecordCollection { Npcs =
        [new NpcRecord { FormId = 1, Template = 1, Stats = Stats(0x100) },
         new NpcRecord { FormId = 2, Template = 99, Stats = Stats(0x100) }] });
        Assert.Equal("TemplateCycle", inspector.Inspect(1, false, cancellationToken: TestContext.Current.CancellationToken)!.InventoryNotice);
        Assert.Equal("TemplateUnresolved", inspector.Inspect(2, false, cancellationToken: TestContext.Current.CancellationToken)!.InventoryNotice);
    }

    /// <summary>Nested cycles terminate but do not suppress independent sibling candidates.</summary>
    [Fact]
    public void Inventory_BoundsCyclesWithoutLosingSibling()
    {
        var inspector = new ActorInspector(new RecordCollection
        {
            Npcs = [new NpcRecord { FormId = 1, Inventory = [new InventoryItem(100, 1)] }],
            LeveledLists = [new LeveledListRecord { FormId = 100, Flags = 1,
                Entries = [new LeveledEntry(1, 100, 1), new LeveledEntry(1, 200, 1)] }]
        });
        var rows = inspector.Inspect(1, false, 1, cancellationToken: TestContext.Current.CancellationToken)!.Inventory;
        Assert.Equal(3, rows.Count);
        Assert.Contains(rows, row => row.Status == "Cycle");
        Assert.Contains(rows, row => row.ItemFormId == 200 && row.Status == "Candidate");
    }

    /// <summary>Large adversarial lists have a bounded materialized preview.</summary>
    [Fact]
    public void Inventory_BoundsRows()
    {
        var inspector = new ActorInspector(new RecordCollection
        {
            Npcs = [new NpcRecord { FormId = 1, Inventory = [new InventoryItem(100, 1)] }],
            LeveledLists = [new LeveledListRecord { FormId = 100, Flags = 1,
                Entries = Enumerable.Range(1000, 3000).Select(id => new LeveledEntry(1, (uint)id, 1)).ToList() }]
        });
        var detail = inspector.Inspect(1, false, 1, cancellationToken: TestContext.Current.CancellationToken)!;
        Assert.Equal(2048, detail.Inventory.Count);
        Assert.Equal("Truncated", detail.InventoryNotice);
    }

    /// <summary>Explicit resolver evidence survives authored/seeded rows, including partial captures, without changing stored inventory.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Inventory_PreservesIndependentPluginProvenance(bool seeded, bool partialCapture)
    {
        var (records, template) = ProvenanceRecords();
        var identity = new ActorSourceIdentity
        {
            IsPartialCapture = partialCapture,
            ResolveDefiningPlugin = static id => id == 0x900 ? "Base.esm" : null,
            ResolveWinningPlugin = static id => id switch
            {
                0x02000801 => "Actors.esp",
                0x900 => "Items.esp",
                _ => null
            }
        };
        var detail = new ActorInspector(records, identity).Inspect(0x01000800, false, 5,
            seed: seeded ? 7u : null, cancellationToken: TestContext.Current.CancellationToken)!;
        var row = Assert.Single(detail.Inventory);
        Assert.Equal(0x900u, row.ItemFormId);
        Assert.Equal(3, row.Count);
        Assert.Equal(0x02000801u, row.SourceActor);
        Assert.Equal("Actors.esp", row.SourceActorPlugin);
        Assert.Equal("Base.esm", row.ItemDefiningPlugin);
        Assert.Equal("Items.esp", row.ItemWinningPlugin);
        Assert.Equal(partialCapture, detail.IsPartialCapture);
        Assert.Equal(new InventoryItem(0x900, 3) { OwnerFormId = 0x901, ItemCondition = 0.5f },
            Assert.Single(template.Inventory));
        Assert.Empty(records.Npcs[0].Inventory);
        if (seeded)
        {
            Assert.Equal(7u, detail.Generation!.Seed);
            Assert.Equal((ushort)5, detail.Generation.Level);
            Assert.Equal(new InventoryItem(0x900, 3) { OwnerFormId = 0x901, ItemCondition = 0.5f },
                Assert.Single(detail.Generation.Items));
        }
        else Assert.Null(detail.Generation);
        using var json = InspectionJson(detail);
        var value = Assert.Single(json.RootElement.GetProperty("inventory").EnumerateArray());
        Assert.Equal("Actors.esp", value.GetProperty("sourceActorPlugin").GetString());
        Assert.Equal("Base.esm", value.GetProperty("itemDefiningPlugin").GetString());
        Assert.Equal("Items.esp", value.GetProperty("itemWinningPlugin").GetString());
        Assert.Equal(0x900u, value.GetProperty("formId").GetUInt32());
        Assert.Equal(3, value.GetProperty("count").GetInt64());
    }

    /// <summary>Known defining ownership does not fabricate an absent or explicitly unresolved winning source.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Inventory_MissingWinningResolverOrResultStaysUnknown(bool seeded, bool hasWinningResolver)
    {
        var (records, _) = ProvenanceRecords();
        Func<uint, string?>? winner = null;
        if (hasWinningResolver) winner = static _ => null;
        var identity = new ActorSourceIdentity
        {
            ResolveDefiningPlugin = static id => id == 0x900 ? "Base.esm" : null,
            ResolveWinningPlugin = winner
        };
        var detail = new ActorInspector(records, identity).Inspect(0x01000800, false, 5,
            seed: seeded ? 7u : null, cancellationToken: TestContext.Current.CancellationToken)!;
        var row = Assert.Single(detail.Inventory);
        Assert.Null(row.SourceActorPlugin);
        Assert.Equal("Base.esm", row.ItemDefiningPlugin);
        Assert.Null(row.ItemWinningPlugin);
        using var json = InspectionJson(detail);
        var value = Assert.Single(json.RootElement.GetProperty("inventory").EnumerateArray());
        Assert.False(value.TryGetProperty("sourceActorPlugin", out _));
        Assert.Equal("Base.esm", value.GetProperty("itemDefiningPlugin").GetString());
        Assert.False(value.TryGetProperty("itemWinningPlugin", out _));
        Assert.Equal(3, value.GetProperty("count").GetInt64());
    }

    /// <summary>Neither a missing identity nor a capture filename/master list certifies plugin provenance.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Inventory_MissingOrPartialIdentityKeepsAllPluginsUnknown(bool seeded, bool partialCapture)
    {
        var (records, _) = ProvenanceRecords();
        var identity = new ActorSourceIdentity();
        if (partialCapture)
        {
            identity = new ActorSourceIdentity
            {
                IsPartialCapture = true,
                PrimaryFileName = "capture.dmp",
                Masters = [new("LooksLikeAPlugin.esm", true)]
            };
        }
        var detail = new ActorInspector(records, identity).Inspect(0x01000800, false, 5,
            seed: seeded ? 7u : null, cancellationToken: TestContext.Current.CancellationToken)!;
        var row = Assert.Single(detail.Inventory);
        Assert.Null(row.SourceActorPlugin);
        Assert.Null(row.ItemDefiningPlugin);
        Assert.Null(row.ItemWinningPlugin);
        Assert.Equal(partialCapture, detail.IsPartialCapture);
        using var json = InspectionJson(detail);
        var value = Assert.Single(json.RootElement.GetProperty("inventory").EnumerateArray());
        Assert.False(value.TryGetProperty("sourceActorPlugin", out _));
        Assert.False(value.TryGetProperty("itemDefiningPlugin", out _));
        Assert.False(value.TryGetProperty("itemWinningPlugin", out _));
        Assert.Equal(0x02000801u, value.GetProperty("sourceActor").GetUInt32());
        Assert.Equal(3, value.GetProperty("count").GetInt64());
    }

    /// <summary>A selected-view merge keeps defining and winning sources independent of file-local IDs.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Inventory_SelectedViewUsesPhysicalWinnerWithoutChangingSourceRecords(bool seeded)
    {
        var order = PluginLoadOrder.Create(["Base.esm", "Actors.esp", "Items.esp"], false,
            path => path == "Base.esm" ? [] : ["Base.esm"]);
        var baseRecords = new RecordCollection
        {
            Game = BethesdaGame.FalloutNewVegas,
            MiscItems = [new MiscItemRecord { FormId = 0x900, FullName = "Original item" }]
        };
        var template = new NpcRecord
        {
            FormId = 0x01000801,
            Inventory = [new InventoryItem(0x900, 3) { OwnerFormId = 0x901, ItemCondition = 0.5f }]
        };
        var actorRecords = new RecordCollection
        {
            Game = BethesdaGame.FalloutNewVegas,
            Npcs = [new NpcRecord { FormId = 0x01000800, Template = template.FormId, Stats = Stats(0x100) }, template]
        };
        var itemRecords = new RecordCollection
        {
            Game = BethesdaGame.FalloutNewVegas,
            MiscItems = [new MiscItemRecord { FormId = 0x900, FullName = "Overridden item" }]
        };
        var view = LoadOrderSelectionView.FromParsedSources(order,
        [
            (order.Entries[0], baseRecords, new EsmRecordScanResult
            { MainRecords = [new("MISC", 0, 0, 0x900, 24, false)] }),
            (order.Entries[1], actorRecords, new EsmRecordScanResult
            { MainRecords = [new("NPC_", 0, 0, 0x01000800, 24, false), new("NPC_", 0, 0, 0x01000801, 48, false)] }),
            (order.Entries[2], itemRecords, new EsmRecordScanResult
            { MainRecords = [new("MISC", 0, 0, 0x900, 24, false)] })
        ]);
        var detail = new ActorInspector(view.Records, ActorSourceIdentity.FromSelectedView(view))
            .Inspect(0x01000800, false, 5, seed: seeded ? 7u : null,
                cancellationToken: TestContext.Current.CancellationToken)!;
        var row = Assert.Single(detail.Inventory);
        Assert.Equal(0x900u, row.ItemFormId);
        Assert.Equal(3, row.Count);
        Assert.Equal(0x01000801u, row.SourceActor);
        Assert.Equal("Actors.esp", row.SourceActorPlugin);
        Assert.Equal("Base.esm", row.ItemDefiningPlugin);
        Assert.Equal("Items.esp", row.ItemWinningPlugin);
        Assert.Equal("Overridden item", Assert.Single(view.Records.MiscItems).FullName);
        Assert.Equal("Original item", Assert.Single(baseRecords.MiscItems).FullName);
        Assert.Equal(new InventoryItem(0x900, 3) { OwnerFormId = 0x901, ItemCondition = 0.5f },
            Assert.Single(template.Inventory));
        Assert.Equal(0x01000801u, actorRecords.Npcs[0].Template);
        using var json = InspectionJson(detail);
        var value = Assert.Single(json.RootElement.GetProperty("inventory").EnumerateArray());
        Assert.Equal("Actors.esp", value.GetProperty("sourceActorPlugin").GetString());
        Assert.Equal("Base.esm", value.GetProperty("itemDefiningPlugin").GetString());
        Assert.Equal("Items.esp", value.GetProperty("itemWinningPlugin").GetString());
    }

    /// <summary>A standalone override names its physical source only for IDs in that plugin scan.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Inventory_StandaloneSourceRequiresPhysicalMembership(bool itemPresent)
    {
        var (records, _) = ProvenanceRecords();
        var scan = new EsmRecordScanResult
        {
            MainRecords = [new("NPC_", 0, 0, 0x01000800, 24, false), new("NPC_", 0, 0, 0x02000801, 48, false)]
        };
        if (itemPresent) { scan.MainRecords.Add(new("MISC", 0, 0, 0x900, 72, false)); }
        var identity = new ActorSourceIdentity
        {
            PrimaryFileName = "Override.esp",
            Masters = [new("Base.esm", false), new("Actors.esm", false)]
        }.WithPluginRecordSource(scan);
        var detail = new ActorInspector(records, identity).Inspect(0x01000800, false, 5,
            cancellationToken: TestContext.Current.CancellationToken)!;
        var row = Assert.Single(detail.Inventory);
        Assert.Equal("Override.esp", row.SourceActorPlugin);
        Assert.Equal("Base.esm", row.ItemDefiningPlugin);
        Assert.Equal(itemPresent ? "Override.esp" : null, row.ItemWinningPlugin);
        Assert.Null(identity.ResolveWinningPlugin!(0xA00));
        using var json = InspectionJson(detail);
        var value = Assert.Single(json.RootElement.GetProperty("inventory").EnumerateArray());
        Assert.Equal(itemPresent, value.TryGetProperty("itemWinningPlugin", out _));
        var capture = identity with { IsPartialCapture = true, ResolveWinningPlugin = null };
        Assert.Null(capture.WithPluginRecordSource(scan).ResolveWinningPlugin);
    }

    /// <summary>Creates one inherited stack whose actor, defining item and winning item plugins can differ.</summary>
    /// <returns>A tiny semantic callback-boundary snapshot and its unchanged authored template inventory.</returns>
    private static (RecordCollection Records, NpcRecord Template) ProvenanceRecords()
    {
        var template = new NpcRecord
        {
            FormId = 0x02000801,
            Inventory = [new InventoryItem(0x900, 3) { OwnerFormId = 0x901, ItemCondition = 0.5f }]
        };
        var records = new RecordCollection
        {
            Game = BethesdaGame.FalloutNewVegas,
            Npcs = [new NpcRecord { FormId = 0x01000800, Template = template.FormId, Stats = Stats(0x100) }, template],
            MiscItems = [new MiscItemRecord { FormId = 0x900 }]
        };
        return (records, template);
    }

    /// <summary>Returns the production JSON projection; the caller owns and disposes the parsed document.</summary>
    /// <param name="detail">The independently inspected authored or seeded inventory.</param>
    /// <returns>A parsed copy of the small synthetic output, independent of the disposed temporary stream.</returns>
    private static JsonDocument InspectionJson(ActorInspection detail)
    {
        using var stream = new MemoryStream();
        ActorInspectionJsonWriter.Write(stream, detail, "synthetic.esm", 5);
        return JsonDocument.Parse(stream.ToArray());
    }

    /// <summary>Creates a three-tier inventory with explicit chance and global metadata.</summary>
    private static ActorInspector Inspector(byte flags) => new(new RecordCollection
    {
        Npcs = [new NpcRecord { FormId = 1, Inventory = [new InventoryItem(100, 2)] }],
        LeveledLists = [new LeveledListRecord { FormId = 100, Flags = flags, ChanceNone = 25, GlobalFormId = 400,
            Entries = [new LeveledEntry(1, 201, 1), new LeveledEntry(5, 202, 3), new LeveledEntry(8, 203, 1)] }]
    });

    /// <summary>Creates ACBS metadata with the selected template-inheritance flags.</summary>
    private static ActorBaseSubrecord Stats(ushort flags) => new(0, 0, 0, 1, 1, 1, 100, 0, 0, flags, 0, false);
}
