// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using System.Globalization;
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

/// <summary>Literal TESV declarations exercise only the proved direct-NPC Stats and Inventory groups.</summary>
public sealed class SkyrimTemplateInheritanceTests
{
    private const uint Root = 0x800;
    private const uint Parent = 0x850;
    private const uint Grandparent = 0x860;
    private static readonly string[] Skills =
    [
        "OneHanded", "TwoHanded", "Marksman", "Block", "Smithing", "HeavyArmor", "LightArmor", "Pickpocket",
        "Lockpicking", "Sneak", "Alchemy", "Speechcraft", "Alteration", "Conjuration", "Destruction", "Illusion",
        "Restoration", "Enchanting"
    ];
    private static readonly byte[] ParentSkills = [30, 31, 32, 33, 34, 35, 36, 37, 38, 39, 40, 41, 42, 43, 44, 45, 46, 47];
    private static readonly byte[] ParentOffsets = [201, 202, 203, 204, 205, 206, 207, 208, 209, 210, 211, 212, 213, 214, 215, 216, 217, 218];

    [Fact]
    public void StatsAndInventoryFollowIndependentChainsAndRetainTheSelectedActorsAuthoredValues()
    {
        var root = Npc(Root, 0x102, Parent, level: 1, classId: 0xC01,
            fields: [Cnto(0x911, 1), Ref("DOFT", 0xA00)]);
        var middle = Npc(Parent, 0x100, Grandparent, level: 12, classId: 0xC02,
            fields: [Cnto(0x912, 2), Ref("DOFT", 0xA50)]);
        var last = Npc(Grandparent, 0, level: 37, geared: 7,
            fields: [Cnto(0x913, 4), Ref("DOFT", 0xA60), Ref("SOFT", 0xA61)]);
        var records = Collection(root, middle, last, Item("MISC", 0x911), Item("MISC", 0x912),
            Item("MISC", 0x913), Item("ARMO", 0xB13), Record("OTFT", 0xA60, Ref("INAM", 0xB13)));

        var detail = Preview(new ActorInspector(records));

        Assert.Equal("SkyrimDirectNpcTemplates", detail.TemplateSemantics);
        Assert.Equal([ActorTemplateGroup.UseStats, ActorTemplateGroup.UseInventory], detail.TemplateGroups.Select(group => group.Group).ToArray());
        var stats = Group(detail, ActorTemplateGroup.UseStats);
        var inventory = Group(detail, ActorTemplateGroup.UseInventory);
        Assert.Equal("Inherited", stats.Status);
        Assert.Equal(Parent, stats.SourceActor);
        Assert.Equal([Root, Parent], stats.Chain.Select(hop => hop.FormId).ToArray());
        Assert.Equal(Grandparent, inventory.SourceActor);
        Assert.Equal([Root, Parent, Grandparent], inventory.Chain.Select(hop => hop.FormId).ToArray());
        Assert.Equal("12", Effective(detail, "SkyrimStoredLevel").Value);
        Assert.Equal(Parent, Effective(detail, "SkyrimStoredLevel").SourceActor);
        Assert.Equal(0xC02u, Effective(detail, "SkyrimClass").Reference);
        Assert.Equal(0xA60u, Effective(detail, "SkyrimDefaultOutfit").Reference);
        Assert.Equal(0xA61u, Effective(detail, "SkyrimSleepOutfit").Reference);
        Assert.Equal("7", Effective(detail, "SkyrimGearedWeapons").Value);
        Assert.Contains(detail.Statistics, stat => stat.Key == "SkyrimStoredLevel" && stat.Value == "1");
        AssertNoEffectiveHms(detail);
        Assert.True(detail.Generation!.Complete);
        Assert.Equal(Root, detail.Generation.SourceActorFormId);
        Assert.Equal(Grandparent, detail.Generation.InventorySourceActorFormId);
        Assert.Equal(0x913u, Assert.Single(detail.Generation.Items).ItemFormId);
        Assert.Equal(4, Assert.Single(detail.Generation.Items).Count);
        Assert.Equal(0xB13u, Assert.Single(detail.Generation.DefaultOutfitItems!).ItemFormId);
        Assert.DoesNotContain(detail.Inventory, row => row.ItemFormId is 0x911 or 0x912);
        Assert.All(detail.Inventory.Where(row => row.DeclarationGroup == "Inventory"), row => Assert.Equal(Grandparent, row.SourceActor));
        Assert.Equal(Parent, Assert.IsType<uint>(Signed(root, "TPLT").RawValue));
        Assert.Equal(1L, Child(Signed(root, "ACBS"), "Level").RawValue);

        using var json = Json(detail);
        var output = json.RootElement;
        Assert.Equal("SkyrimDirectNpcTemplates", output.GetProperty("templateSemantics").GetString());
        Assert.Equal(Root, output.GetProperty("generation").GetProperty("sourceActorFormId").GetUInt32());
        Assert.Equal(Grandparent, output.GetProperty("generation").GetProperty("inventorySourceActorFormId").GetUInt32());
        var jsonStats = Assert.Single(output.GetProperty("templateGroups").EnumerateArray(), group => group.GetProperty("group").GetString() == "UseStats");
        Assert.Equal(Parent, jsonStats.GetProperty("sourceActor").GetUInt32());
        Assert.Equal([Root, Parent], jsonStats.GetProperty("chain").EnumerateArray().Select(hop => hop.GetUInt32()).ToArray());

        // A failed template edge cannot erase the independent local Stats group.
        var badEdge = Preview(new ActorInspector(Collection(Npc(Root, 0x100, Parent, level: 7,
            fields: [Cnto(0x911, 2)]), Npc(Parent, 0), Item("MISC", 0x911)), new ActorSourceIdentity
        { MapSchemaReference = static (declaring, local) => declaring == Root && local == Parent ? null : local }));
        Assert.Equal("Authored", Group(badEdge, ActorTemplateGroup.UseStats).Status);
        Assert.Equal("7", Effective(badEdge, "SkyrimStoredLevel").Value);
        Assert.False(Group(badEdge, ActorTemplateGroup.UseInventory).IsResolved);
        Assert.Null(badEdge.Generation);
        Assert.Empty(badEdge.Inventory);

        // Only the unmappable class is unknown; known parent scalars and inventory still survive.
        var badClass = Preview(new ActorInspector(Collection(Npc(Root, 0x102, Parent),
            Npc(Parent, 0, level: 37, classId: 0xC02, fields: [Cnto(0x912, 3)]), Item("MISC", 0x912)),
            new ActorSourceIdentity { MapSchemaReference = static (declaring, local) =>
                declaring == Parent && local == 0xC02 ? null : local }));
        Assert.True(badClass.Generation!.Complete);
        Assert.Equal("37", Effective(badClass, "SkyrimStoredLevel").Value);
        Assert.Equal(0x912u, Assert.Single(badClass.Generation.Items).ItemFormId);
        Assert.Null(Effective(badClass, "SkyrimClass").Value);
        Assert.Equal("SchemaNamespaceUnavailable", Effective(badClass, "SkyrimClass").Reason);

        var duplicateClass = Preview(new ActorInspector(Collection(Npc(Root, 2, Parent),
            Npc(Parent, 0, level: 37, classId: 0xC02, fields: [Ref("CNAM", 0xC03)]))));
        Assert.Equal("37", Effective(duplicateClass, "SkyrimStoredLevel").Value);
        Assert.Null(Effective(duplicateClass, "SkyrimClass").Value);
        Assert.Equal("FieldMalformed", Effective(duplicateClass, "SkyrimClass").Reason);
    }

    [Fact]
    public void ZeroMasksKeepLocalValuesEvenWhenATemplateHasDifferentData()
    {
        var detail = Preview(new ActorInspector(Collection(
            Npc(Root, 0, Parent, level: 7, fields: [Cnto(0x911, 2)]),
            Npc(Parent, 0, level: 99, fields: [Cnto(0x912, 8)]), Item("MISC", 0x911), Item("MISC", 0x912))));

        Assert.All(detail.TemplateGroups, group => { Assert.Equal("Authored", group.Status); Assert.Equal(Root, group.SourceActor); });
        Assert.Equal(2, detail.TemplateGroups.Count);
        Assert.Equal("7", Effective(detail, "SkyrimStoredLevel").Value);
        Assert.Equal("Authored", Effective(detail, "SkyrimStoredLevel").Provenance);
        Assert.True(detail.Generation!.Complete);
        Assert.Equal(Root, detail.Generation.InventorySourceActorFormId);
        Assert.Equal(0x911u, Assert.Single(detail.Generation.Items).ItemFormId);
    }

    [Fact]
    public void AnEmptyParentContainerAndZeroOutfitsReplaceLocalEquipmentWithoutFallback()
    {
        var root = Npc(Root, 0x100, Parent, geared: 9,
            fields: [Cnto(0x911, 2), Ref("DOFT", 0xA00), Ref("SOFT", 0xA01)]);
        var parent = Npc(Parent, 0, geared: 0, fields: [Ref("DOFT", 0), Ref("SOFT", 0)]);
        var detail = Preview(new ActorInspector(Collection(root, parent, Item("MISC", 0x911), Item("ARMO", 0xB11),
            Record("OTFT", 0xA00, Ref("INAM", 0xB11)))));

        Assert.True(detail.Generation!.Complete);
        Assert.Empty(detail.Generation.Items);
        Assert.Empty(detail.Generation.DefaultOutfitItems!);
        Assert.Equal(Parent, detail.Generation.InventorySourceActorFormId);
        Assert.Equal(0u, Effective(detail, "SkyrimDefaultOutfit").Reference);
        Assert.Equal(0u, Effective(detail, "SkyrimSleepOutfit").Reference);
        Assert.Equal("0", Effective(detail, "SkyrimGearedWeapons").Value);
        Assert.Empty(detail.Inventory);
        Assert.Equal(0xA00u, Assert.IsType<uint>(Signed(root, "DOFT").RawValue));
    }

    [Theory]
    [InlineData(0u, "0")]
    [InlineData(0x40010u, "1")]
    [InlineData(0x80u, "1")]
    public void StatsCopyBothUnsignedSkillArraysAndApplyTheProvedAutoCalcRule(uint sourceFlags, string autoCalc)
    {
        var root = Npc(Root, 2, Parent, flags: 0x10, level: 1);
        var parent = Npc(Parent, 0, flags: sourceFlags, level: 1500, healthOffset: 0, magickaOffset: -7,
            staminaOffset: 12, min: 0, max: 99, speed: 0, bleedout: 77, classId: 0xC02,
            dnam: Dnam(ParentSkills, ParentOffsets, health: 5555, magicka: 6666, stamina: 7777));
        var detail = Preview(new ActorInspector(Collection(root, parent)));

        Assert.Equal(autoCalc, Effective(detail, "SkyrimAutoCalc").Value);
        Assert.Equal("1500", Effective(detail, (sourceFlags & 0x80) != 0 ? "SkyrimStoredLevelMultEncoding" : "SkyrimStoredLevel").Value);
        Assert.Equal("0", Effective(detail, "SkyrimCalcMin").Value);
        Assert.Equal("99", Effective(detail, "SkyrimCalcMax").Value);
        Assert.Equal("0", Effective(detail, "SkyrimSpeedMult").Value);
        Assert.Equal("0", Effective(detail, "SkyrimHealthOffset").Value);
        Assert.Equal("-7", Effective(detail, "SkyrimMagickaOffset").Value);
        Assert.Equal("12", Effective(detail, "SkyrimStaminaOffset").Value);
        Assert.Equal("77", Effective(detail, "SkyrimBleedoutOverride").Value);
        Assert.Equal((sourceFlags & 0x40000) != 0 ? "1" : "0", Effective(detail, "SkyrimBleedoutOverrideEnabled").Value);
        Assert.Equal(0xC02u, Effective(detail, "SkyrimClass").Reference);
        for (var index = 0; index < Skills.Length; index++)
        {
            var value = Effective(detail, "SkyrimSkill_" + Skills[index]);
            var offset = Effective(detail, "SkyrimSkillOffset_" + Skills[index]);
            Assert.Equal(ParentSkills[index].ToString(CultureInfo.InvariantCulture), value.Value);
            Assert.Equal(ParentOffsets[index].ToString(CultureInfo.InvariantCulture), offset.Value);
            Assert.Equal(Parent, value.SourceActor);
            Assert.Equal(Parent, offset.SourceActor);
        }
        Assert.Contains(detail.Statistics, stat => stat.Key == "SkyrimHealth" && stat.Value == "1111");
        AssertNoEffectiveHms(detail);
        Assert.Equal(1L, Child(Signed(root, "ACBS"), "Level").RawValue);
        Assert.Equal(1500L, Child(Signed(parent, "ACBS"), "Level").RawValue);
    }

    [Fact]
    public void SelectedWinnersMapTheTemplateClassContainerAndOutfitInTheirOwnNamespaces()
    {
        var order = PluginLoadOrder.Create(["Unused.esm", "Base.esm", "Parents.esp", "Actors.esp", "Patch.esp"], false,
            path => path == "Parents.esp" ? ["Base.esm"] : path == "Actors.esp" ? ["Parents.esp", "Base.esm"]
                : path == "Patch.esp" ? ["Actors.esp", "Base.esm", "Parents.esp"] : []);
        var root = Npc(0x02000800, 0x102, Parent, level: 1, fields: [Cnto(0x01000911, 1)]);
        var originalParent = Npc(0x01000850, 0, level: 12, fields: [Cnto(0x911, 2), Ref("DOFT", 0x01000A00)]);
        var winningParent = Npc(0x02000850, 0, level: 37, classId: 0x010000C0,
            fields: [Cnto(0x01000912, 4), Ref("DOFT", 0x02000A00)]);
        var winningOutfit = Record("OTFT", 0x02000A00, Ref("INAM", 0x01000B11));
        var selected = LoadOrderSelectionView.FromParsedSources(order,
        [
            (order.Entries[0], Collection(), new EsmRecordScanResult()),
            (order.Entries[1], Collection(Item("MISC", 0x911), Item("MISC", 0x912), Item("ARMO", 0xB11), Item("CLAS", 0xC0)),
                Scan(("MISC", 0x911), ("MISC", 0x912), ("ARMO", 0xB11), ("CLAS", 0xC0))),
            (order.Entries[2], Collection(originalParent, Record("OTFT", 0x01000A00)), Scan(("NPC_", 0x01000850), ("OTFT", 0x01000A00))),
            (order.Entries[3], Collection(root), Scan(("NPC_", 0x02000800))),
            (order.Entries[4], Collection(winningParent, winningOutfit), Scan(("NPC_", 0x02000850), ("OTFT", 0x02000A00)))
        ]);

        var detail = new ActorInspector(selected.Records, ActorSourceIdentity.FromSelectedView(selected))
            .Inspect(0x03000800, false, 1, 7, TestContext.Current.CancellationToken)!;

        Assert.True(detail.Generation!.Complete);
        Assert.Equal(0x03000800u, detail.Generation.SourceActorFormId);
        Assert.Equal(0x02000850u, detail.Generation.InventorySourceActorFormId);
        Assert.Equal("37", Effective(detail, "SkyrimStoredLevel").Value);
        Assert.Equal(0x02000850u, Effective(detail, "SkyrimStoredLevel").SourceActor);
        Assert.Equal(0x010000C0u, Effective(detail, "SkyrimClass").Reference);
        Assert.Equal(0x01000912u, Assert.Single(detail.Generation.Items).ItemFormId);
        Assert.Equal(0x01000B11u, Assert.Single(detail.Generation.DefaultOutfitItems!).ItemFormId);
        Assert.Equal(0x02000A00u, detail.Generation.DefaultOutfitFormId);
        var inventoryRow = Assert.Single(detail.Inventory, row => row.DeclarationGroup == "Inventory");
        Assert.Equal(0x02000850u, inventoryRow.DeclaringRecordFormId);
        Assert.Equal("Patch.esp", inventoryRow.DeclaringRecordPlugin);
        Assert.Equal("Base.esm", inventoryRow.ItemDefiningPlugin);
        Assert.Equal(0x02000A00u, Assert.Single(detail.Inventory, row => row.DeclarationGroup == "DefaultOutfit").DeclaringRecordFormId);
        Assert.Equal(0x010000C0u, Assert.IsType<uint>(Signed(winningParent, "CNAM").RawValue));
        Assert.Equal(Parent, Assert.IsType<uint>(Signed(root, "TPLT").RawValue));
        Assert.Equal(0x01000B11u, Assert.IsType<uint>(Signed(winningOutfit, "INAM").RawValue));
    }

    [Fact]
    public void OtherTemplateGroupsRemainExplicitlyUnsupportedForGeneration()
    {
        var detail = Preview(new ActorInspector(Collection(Npc(Root, 1, Parent), Npc(Parent, 0))));

        Assert.Null(detail.Generation);
        Assert.Equal("SkyrimTemplateGroupsUnsupported", detail.InventoryNotice);
        Assert.Equal("SkyrimDirectNpcTemplates", detail.TemplateSemantics);
        Assert.Equal([ActorTemplateGroup.UseStats, ActorTemplateGroup.UseInventory], detail.TemplateGroups.Select(group => group.Group).ToArray());
    }

    [Fact]
    public void ARequiredMissingParentCannotUseTheChildsLeftoverInventory()
    {
        var detail = Preview(new ActorInspector(Collection(Npc(Root, 0x100, Parent, fields: [Cnto(0x911, 2)]), Item("MISC", 0x911))));

        Assert.Null(detail.Generation);
        Assert.False(Group(detail, ActorTemplateGroup.UseInventory).IsResolved);
        Assert.Equal(Parent, Group(detail, ActorTemplateGroup.UseInventory).UnresolvedFormId);
        Assert.False(string.IsNullOrWhiteSpace(detail.InventoryNotice));
        Assert.DoesNotContain(detail.Inventory, row => row.ItemFormId == 0x911);
    }

    [Fact]
    public void AbsentOrZeroTemplateReturnsAuthoredDataBeforeConsideringTheMask()
    {
        foreach (uint? template in new uint?[] { null, 0 })
        {
            var detail = Preview(new ActorInspector(Collection(Npc(Root, 0x102, template, level: 7,
                fields: [Cnto(0x911, 2)]), Item("MISC", 0x911))));

            Assert.True(detail.Generation!.Complete);
            Assert.Equal("7", Effective(detail, "SkyrimStoredLevel").Value);
            Assert.All(detail.TemplateGroups, group => { Assert.Equal("Authored", group.Status); Assert.Equal(Root, group.SourceActor); });
            Assert.Equal(0x911u, Assert.Single(detail.Generation.Items).ItemFormId);
            Assert.Equal(Root, detail.Generation.InventorySourceActorFormId);
        }
    }

    [Fact]
    public void PartialParentAcbsCannotSupplyInventedTemplateFlagsOrGenerate()
    {
        var parent = Record("NPC_", Parent, new RawSubrecord("ACBS", new byte[18]), new RawSubrecord("DNAM", Dnam()));
        var detail = Preview(new ActorInspector(Collection(Npc(Root, 2, Parent), parent)));

        Assert.Null(detail.Generation);
        Assert.Equal("TemplateFlagsMissing", Group(detail, ActorTemplateGroup.UseStats).Status);
        Assert.False(string.IsNullOrWhiteSpace(detail.InventoryNotice));
    }

    [Fact]
    public void TruncatedParentDnamRetainsOnlyActualSkillBytesAndNeverInventsHms()
    {
        var detail = Preview(new ActorInspector(Collection(Npc(Root, 2, Parent),
            Npc(Parent, 0, dnam: [31, 32, 33]))));

        Assert.Equal("31", Effective(detail, "SkyrimSkill_OneHanded").Value);
        Assert.Equal("32", Effective(detail, "SkyrimSkill_TwoHanded").Value);
        Assert.Equal("33", Effective(detail, "SkyrimSkill_Marksman").Value);
        Assert.DoesNotContain(detail.EffectiveStatistics, stat => stat.Key == "SkyrimSkill_Block" && stat.Value is not null);
        Assert.DoesNotContain(detail.EffectiveStatistics, stat => stat.Key.StartsWith("SkyrimSkillOffset_", StringComparison.Ordinal) && stat.Value is not null);
        AssertNoEffectiveHms(detail);
    }

    [Fact]
    public void ADirectNpcCycleIsReportedWithoutChoosingLocalStatsOrGenerating()
    {
        var detail = Preview(new ActorInspector(Collection(Npc(Root, 2, Parent), Npc(Parent, 2, Root))));

        Assert.Null(detail.Generation);
        Assert.Equal("TemplateCycle", Group(detail, ActorTemplateGroup.UseStats).Status);
        Assert.DoesNotContain(detail.EffectiveStatistics, stat => stat.Group == ActorTemplateGroup.UseStats && stat.Value is not null);
        Assert.False(string.IsNullOrWhiteSpace(detail.InventoryNotice));
    }

    [Fact]
    public void ALeveledNpcTemplateIsRefusedRatherThanUsingThePreviewSeedAsAnEngineSelection()
    {
        var detail = Preview(new ActorInspector(Collection(Npc(Root, 2, 0x900), Record("LVLN", 0x900))));

        Assert.Null(detail.Generation);
        Assert.Equal("SkyrimLeveledTemplateUnsupported", Group(detail, ActorTemplateGroup.UseStats).Status);
        Assert.False(string.IsNullOrWhiteSpace(detail.InventoryNotice));
        Assert.DoesNotContain(detail.EffectiveStatistics, stat => stat.Group == ActorTemplateGroup.UseStats && stat.Value is not null);
    }

    [Fact]
    public void CancellationDuringTemplateCaptureDoesNotPublishOrPoisonTheNextInspection()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var inspector = new ActorInspector(Collection(Npc(Root, 0x102, Parent),
            Npc(Parent, 0, level: 37, fields: [Cnto(0x911, 2)]), Item("MISC", 0x911)), new ActorSourceIdentity
        {
            MapSchemaReference = (declaring, local) => { if (declaring == Parent) cancellation.Cancel(); return local; }
        });

        var exception = Assert.Throws<OperationCanceledException>(() => inspector.Inspect(Root, false, 1, 7, cancellation.Token));
        Assert.Equal(cancellation.Token, exception.CancellationToken);
        var next = Preview(inspector);
        Assert.True(next.Generation!.Complete);
        Assert.Equal(Parent, next.Generation.InventorySourceActorFormId);
        Assert.Equal(0x911u, Assert.Single(next.Generation.Items).ItemFormId);
        Assert.Equal("37", Effective(next, "SkyrimStoredLevel").Value);
    }

    private static ActorInspection Preview(ActorInspector inspector) =>
        inspector.Inspect(Root, false, 1, 7, TestContext.Current.CancellationToken)!;
    private static ActorTemplateGroupResolution Group(ActorInspection detail, ActorTemplateGroup group) =>
        Assert.Single(detail.TemplateGroups, value => value.Group == group);
    private static ActorEffectiveStatistic Effective(ActorInspection detail, string key) =>
        Assert.Single(detail.EffectiveStatistics, stat => stat.Key == key);
    private static void AssertNoEffectiveHms(ActorInspection detail) => Assert.DoesNotContain(detail.EffectiveStatistics,
        stat => stat.Key is "SkyrimHealth" or "SkyrimMagicka" or "SkyrimStamina");
    private static RecordCollection Collection(params GenericEsmRecord[] records) =>
        new() { Game = BethesdaGame.Skyrim, GenericRecords = records.ToList() };
    private static GenericEsmRecord Item(string type, uint id) => new() { RecordType = type, FormId = id };
    private static GenericEsmRecord Npc(uint id, ushort mask, uint? template = null, uint flags = 0, ushort level = 1,
        short healthOffset = 0, short magickaOffset = 0, short staminaOffset = 0, ushort min = 0, ushort max = 0,
        ushort speed = 100, ushort bleedout = 0, uint classId = 0, byte geared = 0, byte[]? dnam = null,
        RawSubrecord[]? fields = null)
    {
        var acbs = new byte[24];
        BinaryPrimitives.WriteUInt32LittleEndian(acbs, flags);
        BinaryPrimitives.WriteInt16LittleEndian(acbs.AsSpan(4), magickaOffset);
        BinaryPrimitives.WriteInt16LittleEndian(acbs.AsSpan(6), staminaOffset);
        BinaryPrimitives.WriteUInt16LittleEndian(acbs.AsSpan(8), level);
        BinaryPrimitives.WriteUInt16LittleEndian(acbs.AsSpan(10), min);
        BinaryPrimitives.WriteUInt16LittleEndian(acbs.AsSpan(12), max);
        BinaryPrimitives.WriteUInt16LittleEndian(acbs.AsSpan(14), speed);
        BinaryPrimitives.WriteUInt16LittleEndian(acbs.AsSpan(18), mask);
        BinaryPrimitives.WriteInt16LittleEndian(acbs.AsSpan(20), healthOffset);
        BinaryPrimitives.WriteUInt16LittleEndian(acbs.AsSpan(22), bleedout);
        var input = new List<RawSubrecord> { new("ACBS", acbs), new("DNAM", dnam ?? Dnam(geared: geared)), Ref("CNAM", classId) };
        if (template is { } target) input.Add(Ref("TPLT", target));
        input.AddRange(fields ?? []);
        return Record("NPC_", id, input.ToArray());
    }
    private static byte[] Dnam(byte[]? skills = null, byte[]? offsets = null, ushort health = 1111, ushort magicka = 2222,
        ushort stamina = 3333, byte geared = 0)
    {
        byte[] bytes = new byte[52];
        (skills ?? new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18 }).CopyTo(bytes, 0);
        (offsets ?? new byte[] { 101, 102, 103, 104, 105, 106, 107, 108, 109, 110, 111, 112, 113, 114, 115, 116, 117, 118 }).CopyTo(bytes, 18);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(36), health);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(38), magicka);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(40), stamina);
        bytes[48] = geared;
        return bytes;
    }
    private static GenericEsmRecord Record(string type, uint id, params RawSubrecord[] fields) => new()
    {
        FormId = id, RecordType = type, DecodedTree = SchemaRecordDecoder.Decode(EsmSchemas.IndexForGame(BethesdaGame.Skyrim)![type], fields,
            game: BethesdaGame.Skyrim)
    };
    private static RawSubrecord Ref(string signature, uint id) => new(signature, U32(id));
    private static RawSubrecord Cnto(uint id, int count) => new("CNTO", [.. U32(id), .. U32(unchecked((uint)count))]);
    private static byte[] U32(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        return bytes;
    }
    private static DecodedNode Signed(GenericEsmRecord record, string signature) =>
        Assert.Single(Flatten(record.DecodedTree!), node => node.Signature == signature);
    private static DecodedNode Child(DecodedNode parent, string label) => Assert.Single(parent.Children, child => child.Label == label);
    private static IEnumerable<DecodedNode> Flatten(IEnumerable<DecodedNode> nodes) => nodes.SelectMany(node =>
        node.Signature is not null ? new[] { node } : Flatten(node.Children));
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
}
