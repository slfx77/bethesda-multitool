using System.Buffers.Binary;
using BethesdaMultitool.Core.Actors;
using BethesdaMultitool.Core.Formats.Esm.Enums;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.RecordModel;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Guards the boundary between a generated inventory and the existing visual equipment selection.</summary>
public sealed class NpcGeneratedInventoryEquipmentTests
{
    private const uint ActorId = 1;
    private const uint LowWeapon = 10;
    private const uint HighWeapon = 11;
    private const uint GeneratedArmor = 20;
    private const uint StaticArmor = 21;
    private const uint WeaponList = 30;
    private const uint ArmorList = 31;
    private const uint PackageId = 40;
    private const uint TemplateId = 50;

    /// <summary>Oblivion and both Fallout families equip exactly the concrete leaves instead of rerolling authored lists.</summary>
    [Theory]
    [InlineData(BethesdaGame.Oblivion)]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void GeneratedLeaves_ReplaceStaticWeaponsAndArmor(BethesdaGame game)
    {
        var index = CreateIndex(game);
        var factory = new NpcAppearanceFactory(index);
        var generation = new ActorInventoryGeneration(42, 1,
            [new InventoryItem(LowWeapon, 1), new InventoryItem(GeneratedArmor, 1)], true);

        var appearance = factory.Build(ActorId, index.Npcs[ActorId], "Fallout.esm", generation: generation);

        Assert.Equal(LowWeapon, appearance.WeaponVisual?.WeaponFormId);
        Assert.Equal(WeaponVisualSourceKind.GeneratedPreviewInventory, appearance.WeaponVisual?.SourceKind);
        var armor = Assert.Single(appearance.EquippedItems!);
        Assert.Equal(@"meshes\armor\generated.nif", armor.MeshPath);
        Assert.Equal(0x04u, armor.BipedFlags);
        Assert.Null(appearance.WeaponVisual?.LeveledListTrace);
        Assert.Equal(2, generation.Items.Count);
    }

    /// <summary>A Fallout armor and weapon can both come from a second template despite leftover local equipment.</summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout3, 0x100, true)]
    [InlineData(BethesdaGame.FalloutNewVegas, 0x100, true)]
    [InlineData(BethesdaGame.FalloutNewVegas, 0, false)]
    [InlineData(BethesdaGame.Oblivion, 0x100, false)]
    public void StaticEquipmentUsesTheSelectedInventoryGroup(BethesdaGame game, int flags, bool inherits)
    {
        var index = CreateIndex(game);
        var child = new NpcScanEntry
        {
            TemplateFormId = TemplateId, TemplateFlags = (ushort)flags,
            InventoryItems = [new InventoryItem(StaticArmor, 1), new InventoryItem(HighWeapon, 1)]
        };
        index.Npcs[TemplateId] = new NpcScanEntry
        {
            TemplateFormId = TemplateId + 1, TemplateFlags = 0x100, InventoryItems = child.InventoryItems
        };
        index.Npcs[TemplateId + 1] = new NpcScanEntry
        {
            InventoryItems = [new InventoryItem(GeneratedArmor, 1), new InventoryItem(LowWeapon, 1)]
        };

        var appearance = new NpcAppearanceFactory(index).Build(ActorId, child, "Actors.esm");

        Assert.Equal(inherits ? @"meshes\armor\generated.nif" : @"meshes\armor\static.nif",
            Assert.Single(appearance.EquippedItems!).MeshPath);
        Assert.Equal(inherits ? LowWeapon : HighWeapon, appearance.WeaponVisual?.WeaponFormId);
    }

    /// <summary>An unresolved cycle permits the next leveled candidate, including a resolved actor with no items.</summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void StaticLeveledTemplateSkipsCyclesAndAcceptsAnEmptyFirstActor(BethesdaGame game)
    {
        var index = CreateIndex(game);
        var child = new NpcScanEntry
        {
            TemplateFormId = TemplateId, TemplateFlags = 0x100,
            InventoryItems = [new InventoryItem(StaticArmor, 1)]
        };
        const uint nestedList = TemplateId + 1, cyclicActor = TemplateId + 2, firstActor = TemplateId + 3;
        index.Npcs[cyclicActor] = child;
        index.LeveledNpcs[TemplateId] = [nestedList];
        index.LeveledNpcs[nestedList] = [cyclicActor];
        var factory = new NpcAppearanceFactory(index);

        Assert.Null(factory.Build(ActorId, child, "Actors.esm").EquippedItems);

        index.Npcs[firstActor] = new NpcScanEntry();
        index.LeveledNpcs[nestedList].AddRange([firstActor, ActorId]);
        Assert.Null(factory.Build(ActorId, child, "Actors.esm").EquippedItems);

        index.Npcs[firstActor] = new NpcScanEntry { InventoryItems = [new InventoryItem(GeneratedArmor, 1)] };
        var visible = factory.Build(ActorId, child, "Actors.esm");
        Assert.Equal(@"meshes\armor\generated.nif", Assert.Single(visible.EquippedItems!).MeshPath);
    }

    /// <summary>An empty generated result must clear equipment even when the NPC inherits an equipped template.</summary>
    [Fact]
    public void EmptyGeneration_DoesNotFallBackToTemplateInventory()
    {
        var index = CreateIndex(BethesdaGame.FalloutNewVegas);
        index.Npcs[TemplateId] = index.Npcs[ActorId];
        var npc = new NpcScanEntry { TemplateFormId = TemplateId, TemplateFlags = 0x0100 };
        var factory = new NpcAppearanceFactory(index);

        var legacy = factory.Build(ActorId, npc, "FalloutNV.esm");
        var empty = factory.Build(ActorId, npc, "FalloutNV.esm",
            generation: new ActorInventoryGeneration(42, 1, [], true));

        Assert.True(legacy.WeaponVisual?.IsVisible);
        Assert.NotEmpty(legacy.EquippedItems!);
        Assert.False(empty.WeaponVisual?.IsVisible);
        Assert.Null(empty.EquippedItems);
    }

    /// <summary>TES4 authored equipment cannot reappear when a complete or incomplete preview yields no items.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OblivionEmptyGeneration_DoesNotFallBackToAuthoredInventory(bool complete)
    {
        var index = CreateIndex(BethesdaGame.Oblivion);
        var factory = new NpcAppearanceFactory(index);
        var npc = index.Npcs[ActorId];
        var authored = factory.Build(ActorId, npc, "Oblivion.esm", previewPlayerLevel: 1);
        var empty = factory.Build(ActorId, npc, "Oblivion.esm",
            generation: new ActorInventoryGeneration(42, 1, [], complete));

        Assert.Equal(HighWeapon, authored.WeaponVisual?.WeaponFormId);
        Assert.Equal(@"meshes\armor\static.nif", Assert.Single(authored.EquippedItems!).MeshPath);
        Assert.False(empty.WeaponVisual?.IsVisible);
        Assert.Null(empty.EquippedItems);
        Assert.Equal(WeaponList, npc.InventoryItems![0].ItemFormId);
        Assert.Equal(ArmorList, npc.InventoryItems[1].ItemFormId);
    }

    /// <summary>A malformed residual list in the concrete-only boundary cannot expand into an ungenerated mesh.</summary>
    [Theory]
    [InlineData(BethesdaGame.Oblivion)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void ConcreteMode_RejectsResidualLeveledReferences(BethesdaGame game)
    {
        var index = CreateIndex(game);
        var factory = new NpcAppearanceFactory(index);
        var generation = new ActorInventoryGeneration(42, 100,
            [new InventoryItem(WeaponList, 1), new InventoryItem(ArmorList, 1)], false);

        var appearance = factory.Build(ActorId, index.Npcs[ActorId], "FalloutNV.esm", generation: generation);

        Assert.False(appearance.WeaponVisual?.IsVisible);
        Assert.Null(appearance.EquippedItems);
    }

    /// <summary>A package may prefer an owned generated weapon, but cannot inject absent or nonpositive-count equipment.</summary>
    [Theory]
    [InlineData(-1, LowWeapon)]
    [InlineData(0, LowWeapon)]
    [InlineData(1, HighWeapon)]
    public void PackageWeapon_RequiresPositiveGeneratedMembership(int count, uint expectedWeapon)
    {
        var index = CreateIndex(BethesdaGame.FalloutNewVegas);
        index.Packages[PackageId] = new PackageScanEntry { Type = 16, UseWeaponFormId = HighWeapon };
        var npc = new NpcScanEntry { PackageFormIds = [PackageId] };
        var factory = new NpcAppearanceFactory(index);
        var generation = new ActorInventoryGeneration(42, 1,
            [new InventoryItem(LowWeapon, 1), new InventoryItem(HighWeapon, count)], true);

        var appearance = factory.Build(ActorId, npc, "FalloutNV.esm", generation: generation);

        Assert.Equal(expectedWeapon, appearance.WeaponVisual?.WeaponFormId);
        Assert.Equal(WeaponVisualSourceKind.GeneratedPreviewInventory, appearance.WeaponVisual?.SourceKind);
    }

    /// <summary>A package weapon omitted by the generator cannot reappear through a static package override.</summary>
    [Fact]
    public void PackageWeapon_AbsentFromGenerationDoesNotLeakIntoPreview()
    {
        var index = CreateIndex(BethesdaGame.FalloutNewVegas);
        index.Packages[PackageId] = new PackageScanEntry { Type = 16, UseWeaponFormId = HighWeapon };
        var npc = new NpcScanEntry { PackageFormIds = [PackageId] };
        var factory = new NpcAppearanceFactory(index);

        var appearance = factory.Build(ActorId, npc, "FalloutNV.esm",
            generation: new ActorInventoryGeneration(42, 1, [new InventoryItem(LowWeapon, 1)], true));

        Assert.Equal(LowWeapon, appearance.WeaponVisual?.WeaponFormId);
    }

    /// <summary>Partial generation uses its known leaves and cannot pollute a later unseeded static appearance.</summary>
    [Theory]
    [InlineData(BethesdaGame.Oblivion)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void IncompleteGeneration_UsesKnownLeavesAndLeavesLegacyResolutionUnchanged(BethesdaGame game)
    {
        var index = CreateIndex(game);
        var factory = new NpcAppearanceFactory(index);
        var npc = index.Npcs[ActorId];

        var generated = factory.Build(ActorId, npc, "FalloutNV.esm",
            generation: new ActorInventoryGeneration(42, 1, [new InventoryItem(LowWeapon, 1)], false));
        var legacy = factory.Build(ActorId, npc, "FalloutNV.esm", previewPlayerLevel: 1);

        Assert.Equal(LowWeapon, generated.WeaponVisual?.WeaponFormId);
        Assert.Equal(WeaponVisualSourceKind.GeneratedPreviewInventory, generated.WeaponVisual?.SourceKind);
        Assert.Null(generated.WeaponVisual?.LeveledListTrace);
        Assert.Null(generated.EquippedItems);
        Assert.Equal(HighWeapon, legacy.WeaponVisual?.WeaponFormId);
        Assert.Equal(WeaponVisualSourceKind.EsmBestWeapon, legacy.WeaponVisual?.SourceKind);
        Assert.Equal(@"meshes\armor\static.nif", Assert.Single(legacy.EquippedItems!).MeshPath);
        Assert.Equal(WeaponList, npc.InventoryItems![0].ItemFormId);
    }

    [Fact]
    public void SkyrimOutfitIsIndependentOfInventoryArmorAndReusedWithoutRerolling()
    {
        var index = CreateSkyrimIndex();
        var factory = new NpcAppearanceFactory(index);
        var generation = new ActorInventoryGeneration(7, 1,
            [new InventoryItem(LowWeapon, 1), new InventoryItem(StaticArmor, 1)], true)
        {
            SourceActorFormId = ActorId, DefaultOutfitFormId = 60,
            DefaultOutfitItems = [new InventoryItem(GeneratedArmor, 3), new InventoryItem(GeneratedArmor, 2)]
        };
        var first = factory.Build(ActorId, index.Npcs[ActorId], "Skyrim.esm", generation: generation);
        var repeated = factory.Build(ActorId, index.Npcs[ActorId], "Skyrim.esm", generation: generation);
        var authored = factory.Build(ActorId, index.Npcs[ActorId], "Skyrim.esm");

        Assert.Equal("meshes/armor/generated.nif", Assert.Single(first.EquippedItems!).MeshPath.Replace('\\', '/'));
        Assert.Equal(Assert.Single(first.EquippedItems!).MeshPath, Assert.Single(repeated.EquippedItems!).MeshPath);
        Assert.Equal("meshes/armor/static.nif", Assert.Single(authored.EquippedItems!).MeshPath.Replace('\\', '/'));
        Assert.Equal(LowWeapon, first.WeaponVisual?.WeaponFormId);
        Assert.Equal(WeaponVisualSourceKind.GeneratedPreviewInventory, first.WeaponVisual?.SourceKind);
        Assert.Equal(3, generation.DefaultOutfitItems[0].Count);
        Assert.Equal(2, generation.DefaultOutfitItems[1].Count);
        Assert.Equal(StaticArmor, generation.Items[1].ItemFormId); // CNTO armor was never substituted for OTFT.
        Assert.Equal(StaticArmor, Assert.Single(index.Outfits[60]));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SkyrimEmptyOutfitNeverFallsBackEvenWhenGenerationIsIncomplete(bool complete)
    {
        var index = CreateSkyrimIndex();
        var generation = new ActorInventoryGeneration(7, 1, [new InventoryItem(LowWeapon, 1)], complete)
        { SourceActorFormId = ActorId, DefaultOutfitFormId = 60, DefaultOutfitItems = [] };
        var appearance = new NpcAppearanceFactory(index).Build(ActorId, index.Npcs[ActorId], "Skyrim.esm", generation: generation);

        Assert.Empty(appearance.EquippedItems!);
        Assert.Equal(LowWeapon, appearance.WeaponVisual?.WeaponFormId);
        Assert.Equal(StaticArmor, Assert.Single(index.Outfits[60]));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SkyrimWrongActorOrOutfitCannotPublishEquipmentFromAnUnrelatedGeneration(bool wrongActor)
    {
        var index = CreateSkyrimIndex();
        var generation = new ActorInventoryGeneration(7, 1, [new InventoryItem(LowWeapon, 1)], true)
        {
            SourceActorFormId = wrongActor ? 2u : ActorId,
            DefaultOutfitFormId = wrongActor ? 60u : 61u,
            DefaultOutfitItems = [new InventoryItem(GeneratedArmor, 1)]
        };
        var appearance = new NpcAppearanceFactory(index).Build(ActorId, index.Npcs[ActorId], "Skyrim.esm", generation: generation);

        Assert.Empty(appearance.EquippedItems!);
        Assert.Null(appearance.WeaponVisual?.WeaponFormId);
        Assert.Equal(WeaponVisualSourceKind.OmittedUnresolved, appearance.WeaponVisual?.SourceKind);
        Assert.Contains(appearance.SourcePreparationIssues, issue => issue.Contains("tool preview", StringComparison.Ordinal));
    }

    [Fact]
    public void SkyrimGenericGenerationWithoutASeparateOutfitCannotFallBackToAuthoredArmor()
    {
        var index = CreateSkyrimIndex();
        var appearance = new NpcAppearanceFactory(index).Build(ActorId, index.Npcs[ActorId], "Skyrim.esm",
            generation: new ActorInventoryGeneration(7, 1, [new InventoryItem(GeneratedArmor, 1)], true));

        Assert.Empty(appearance.EquippedItems!);
        Assert.Null(appearance.WeaponVisual?.WeaponFormId);
        Assert.Equal(WeaponVisualSourceKind.OmittedUnresolved, appearance.WeaponVisual?.SourceKind);
    }

    [Fact]
    public void SkyrimTemplateCaptureDrivesStaticAndGeneratedEquipmentWithoutReroll()
    {
        var (index, generation) = SkyrimInheritanceFixture(empty: false);
        var factory = new NpcAppearanceFactory(index);
        var first = factory.Build(ActorId, index.Npcs[ActorId], "Actors.esp", generation: generation);
        var repeated = factory.Build(ActorId, index.Npcs[ActorId], "Actors.esp", generation: generation);
        var authored = factory.Build(ActorId, index.Npcs[ActorId], "Actors.esp");

        Assert.Equal(TemplateId, generation.InventorySourceActorFormId);
        Assert.Equal(index.Sources[ActorId], generation.SourceActorVersion);
        Assert.Equal(index.Sources[TemplateId], generation.InventorySourceVersion);
        Assert.Equal(LowWeapon, Assert.Single(generation.Items).ItemFormId);
        Assert.Equal(GeneratedArmor, Assert.Single(generation.DefaultOutfitItems!).ItemFormId);
        Assert.Equal("meshes/armor/generated.nif", Assert.Single(first.EquippedItems!).MeshPath.Replace('\\', '/'));
        Assert.Equal(Assert.Single(first.EquippedItems!).MeshPath, Assert.Single(repeated.EquippedItems!).MeshPath);
        Assert.Equal(Assert.Single(first.EquippedItems!).MeshPath, Assert.Single(authored.EquippedItems!).MeshPath);
        Assert.Equal(LowWeapon, first.WeaponVisual?.WeaponFormId);
        Assert.Equal(LowWeapon, authored.WeaponVisual?.WeaponFormId);
        Assert.Equal(WeaponVisualSourceKind.GeneratedPreviewInventory, first.WeaponVisual?.SourceKind);
        Assert.Equal(60u, index.Npcs[ActorId].DefaultOutfitFormId); // Discarded local DOFT stays untouched.
    }

    [Fact]
    public void SkyrimInheritedEmptyOutfitAndContainerNeverUseDiscardedChildArmor()
    {
        var (index, generation) = SkyrimInheritanceFixture(empty: true);
        var factory = new NpcAppearanceFactory(index);
        var first = factory.Build(ActorId, index.Npcs[ActorId], "Actors.esp", generation: generation);
        var authored = factory.Build(ActorId, index.Npcs[ActorId], "Actors.esp");

        Assert.Empty(generation.Items);
        Assert.Empty(generation.DefaultOutfitItems!);
        Assert.Equal(0u, generation.DefaultOutfitFormId);
        Assert.Empty(first.EquippedItems!);
        Assert.True(authored.EquippedItems is null or { Count: 0 });
        Assert.Null(first.WeaponVisual?.WeaponFormId);
        Assert.Null(authored.WeaponVisual?.WeaponFormId);
        Assert.DoesNotContain(authored.SourcePreparationIssues,
            issue => issue.Contains("inventory armor", StringComparison.Ordinal));
        Assert.Equal(StaticArmor, index.Npcs[ActorId].InventoryItems![1].ItemFormId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SkyrimCapturedGroupRejectsOtherSourceActorOrSameIdDifferentPhysicalWinner(bool wrongActor)
    {
        var (index, generation) = SkyrimInheritanceFixture(empty: false);
        var mismatched = wrongActor ? generation with { InventorySourceActorFormId = TemplateId + 1 }
            : generation with { InventorySourceVersion = generation.InventorySourceVersion! with { Offset = 0x90 } };
        var appearance = new NpcAppearanceFactory(index).Build(ActorId, index.Npcs[ActorId], "Actors.esp", generation: mismatched);

        Assert.Empty(appearance.EquippedItems!);
        Assert.Null(appearance.WeaponVisual?.WeaponFormId);
        Assert.Equal(WeaponVisualSourceKind.OmittedUnresolved, appearance.WeaponVisual?.SourceKind);
        Assert.Contains(appearance.SourcePreparationIssues,
            issue => issue.Contains("tool preview", StringComparison.Ordinal));
        Assert.Equal(TemplateId, generation.InventorySourceVersion!.LoadOrderFormId);
    }

    private static (NpcAppearanceIndex Index, ActorInventoryGeneration Generation) SkyrimInheritanceFixture(bool empty)
    {
        var index = CreateSkyrimIndex();
        index.Npcs[ActorId] = new NpcScanEntry { RaceFormId = 70, DefaultOutfitFormId = 60,
            TemplateFormId = TemplateId, TemplateFlags = 0x100,
            InventoryItems = [new InventoryItem(HighWeapon, 1), new InventoryItem(StaticArmor, 1)] };
        index.Npcs[TemplateId] = new NpcScanEntry { RaceFormId = 999, IsFemale = true,
            DefaultOutfitFormId = empty ? 0u : 61u,
            InventoryItems = empty ? new List<InventoryItem>() : new List<InventoryItem> { new(LowWeapon, 2) } };
        index.Outfits[61] = [GeneratedArmor];
        index.ArmorAddons[100] = new ArmaAddonScanEntry { RaceFormId = 70, BipedFlags = 4,
            MaleModelPath = "armor/generated.nif", FemaleModelPath = "armor/wrong-parent-female.nif" };
        index.Sources[ActorId] = new("Actors.esp", "Actors.esp", ActorId, ActorId, "NPC_", null, 0, 0x18);
        index.Sources[TemplateId] = new("Parents.esp", "Parents.esp", TemplateId, TemplateId, "NPC_", null, 0, 0x40);
        var configuration = new byte[24];
        BinaryPrimitives.WriteUInt16LittleEndian(configuration.AsSpan(18), 0x100);
        var parentFields = new List<RawSubrecord> { new("ACBS", new byte[24]), new("DOFT", U32(empty ? 0u : 61u)) };
        if (!empty) parentFields.Add(new("CNTO", [.. U32(LowWeapon), .. U32(2)]));
        var records = new RecordCollection { Game = BethesdaGame.Skyrim, GenericRecords =
        [
            Record("NPC_", ActorId, new RawSubrecord("ACBS", configuration), new RawSubrecord("TPLT", U32(TemplateId)),
                new RawSubrecord("CNTO", [.. U32(HighWeapon), .. U32(1)]), new RawSubrecord("DOFT", U32(60))),
            Record("NPC_", TemplateId, parentFields.ToArray()), Record("OTFT", 61, new RawSubrecord("INAM", U32(GeneratedArmor))),
            new() { RecordType = "WEAP", FormId = LowWeapon }, new() { RecordType = "ARMO", FormId = GeneratedArmor }
        ] };
        var identity = new ActorSourceIdentity
        {
            MapSchemaReference = static (_, local) => local,
            ResolveWinningRecord = id => index.Sources.GetValueOrDefault(id),
            ResolveWinningPlugin = id => index.Sources.GetValueOrDefault(id)?.Plugin
        };
        var generation = new ActorInspector(records, identity).Inspect(ActorId, false, 1, 7,
            TestContext.Current.CancellationToken)!.Generation!;
        Assert.True(generation.Complete);
        return (index, generation);

        static GenericEsmRecord Record(string type, uint id, params RawSubrecord[] fields) => new()
        { RecordType = type, FormId = id, DecodedTree = SchemaRecordDecoder.Decode(EsmSchemas.IndexForGame(BethesdaGame.Skyrim)![type], fields, game: BethesdaGame.Skyrim) };
        static byte[] U32(uint value)
        { var bytes = new byte[4]; BinaryPrimitives.WriteUInt32LittleEndian(bytes, value); return bytes; }
    }

    private static NpcAppearanceIndex CreateSkyrimIndex()
    {
        var index = CreateIndex(BethesdaGame.Skyrim);
        index.Npcs[ActorId] = new NpcScanEntry { RaceFormId = 70, DefaultOutfitFormId = 60,
            InventoryItems = [new InventoryItem(HighWeapon, 1)] };
        index.Outfits[60] = [StaticArmor];
        index.Armors[GeneratedArmor] = new ArmoScanEntry { BipedFlags = 4, AddonFormIds = [100] };
        index.Armors[StaticArmor] = new ArmoScanEntry { BipedFlags = 4, AddonFormIds = [101] };
        index.ArmorAddons[100] = new ArmaAddonScanEntry { RaceFormId = 70, BipedFlags = 4, MaleModelPath = "armor/generated.nif" };
        index.ArmorAddons[101] = new ArmaAddonScanEntry { RaceFormId = 70, BipedFlags = 4, MaleModelPath = "armor/static.nif" };
        return index;
    }

    /// <summary>Creates authored lists with a stronger ungenerated weapon and different static armor to expose accidental fallback.</summary>
    private static NpcAppearanceIndex CreateIndex(BethesdaGame game)
    {
        var index = new NpcAppearanceIndex { Game = game };
        index.Npcs[ActorId] = new NpcScanEntry
        {
            InventoryItems = [new InventoryItem(WeaponList, 1), new InventoryItem(ArmorList, 1)]
        };
        index.Weapons[LowWeapon] = CreateWeapon("low", 10);
        index.Weapons[HighWeapon] = CreateWeapon("high", 100);
        index.Armors[GeneratedArmor] = new ArmoScanEntry
        {
            BipedFlags = 0x04, MaleBipedModelPath = @"armor\generated.nif"
        };
        index.Armors[StaticArmor] = new ArmoScanEntry
        {
            BipedFlags = 0x04, MaleBipedModelPath = @"armor\static.nif"
        };
        index.LeveledItems[WeaponList] = [LowWeapon, HighWeapon];
        index.LeveledItems[ArmorList] = [StaticArmor];
        if (game == BethesdaGame.Oblivion)
        {
            index.LeveledItemRecords[WeaponList] = new LeveledListScanEntry
            {
                Entries = [new LeveledEntry(1, LowWeapon, 1), new LeveledEntry(1, HighWeapon, 1)]
            };
            index.LeveledItemRecords[ArmorList] = new LeveledListScanEntry
            {
                Entries = [new LeveledEntry(1, StaticArmor, 1)]
            };
        }
        return index;
    }

    /// <summary>Supplies a renderable melee weapon whose damage cleanly distinguishes the static ranking.</summary>
    private static WeapScanEntry CreateWeapon(string name, short damage)
    {
        return new WeapScanEntry
        {
            EditorId = name,
            ModelPath = $@"weapons\{name}.nif",
            WeaponType = WeaponType.OneHandMelee,
            Damage = damage,
            Health = 100,
            ShotsPerSec = 1f,
            AttachmentPoseKfPath = "onehandidle.kf"
        };
    }
}
