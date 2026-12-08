using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Subrecords;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

[Collection(SequentialIntegrationGroup.Name)]
public sealed class NpcEquipmentResolverTests
{
    [Fact]
    public void Resolve_OblivionLexInventory_PrefersImperialWatchArmorOverEarlierClothing()
    {
        var resolver = CreateResolver(
            new Dictionary<uint, ArmoScanEntry>
            {
                [0x000229AF] = new()
                {
                    IsClothing = true,
                    BipedFlags = 0x20,
                    MaleBipedModelPath = @"Clothes\MiddleClass\01\M\Shoes.NIF"
                },
                [0x000229AD] = new()
                {
                    IsClothing = true,
                    BipedFlags = 0x04,
                    MaleBipedModelPath = @"Clothes\MiddleClass\01\M\Shirt.NIF"
                },
                [0x000229AE] = new()
                {
                    IsClothing = true,
                    BipedFlags = 0x08,
                    MaleBipedModelPath = @"Clothes\MiddleClass\01\M\Pants.NIF"
                },
                [0x0018AE4B] = new()
                {
                    BaseArmorRating = 450,
                    BipedFlags = 0x20,
                    MaleBipedModelPath = @"Armor\ImperialWatch\M\Boots.NIF"
                },
                [0x0018AE4C] = new()
                {
                    BaseArmorRating = 1125,
                    BipedFlags = 0x04,
                    MaleBipedModelPath = @"Armor\ImperialWatch\M\Cuirass.NIF"
                },
                [0x0018AE4D] = new()
                {
                    BaseArmorRating = 450,
                    BipedFlags = 0x10,
                    MaleBipedModelPath = @"Armor\ImperialWatch\M\Gauntlets.NIF"
                },
                [0x0018AE4E] = new()
                {
                    BaseArmorRating = 675,
                    BipedFlags = 0x08,
                    MaleBipedModelPath = @"Armor\ImperialWatch\M\Greaves.NIF"
                }
            },
            BethesdaGame.Oblivion);

        var equippedItems = resolver.Resolve(
            [
                new InventoryItem(0x000229AF, 1),
                new InventoryItem(0x000229AD, 1),
                new InventoryItem(0x000229AE, 1),
                new InventoryItem(0x0003E4C8, 1),
                new InventoryItem(0x00053FF2, 1),
                new InventoryItem(0x00015EAF, 1),
                new InventoryItem(0x0018AE4B, 1),
                new InventoryItem(0x0018AE4C, 1),
                new InventoryItem(0x0018AE4D, 1),
                new InventoryItem(0x0018AE4E, 1),
                new InventoryItem(0x00025226, 1)
            ],
            false);

        Assert.NotNull(equippedItems);
        Assert.Equal(
            [
                @"meshes\Armor\ImperialWatch\M\Boots.NIF",
                @"meshes\Armor\ImperialWatch\M\Cuirass.NIF",
                @"meshes\Armor\ImperialWatch\M\Gauntlets.NIF",
                @"meshes\Armor\ImperialWatch\M\Greaves.NIF"
            ],
            equippedItems.Select(item => item.MeshPath).ToArray());
    }

    [Fact]
    public void Resolve_OblivionArmor_PrefersHigherBaseRatingForSameSlot()
    {
        var resolver = CreateResolver(
            new Dictionary<uint, ArmoScanEntry>
            {
                [1] = BuildArmor(@"armor\lower.nif", 0x04, 100),
                [2] = BuildArmor(@"armor\higher.nif", 0x04, 200)
            },
            BethesdaGame.Oblivion);

        var equippedItems = resolver.Resolve(
            [new InventoryItem(1, 1), new InventoryItem(2, 1)],
            false);

        var item = Assert.Single(equippedItems!);
        Assert.Equal(@"meshes\armor\higher.nif", item.MeshPath);
    }

    [Fact]
    public void Resolve_OblivionArmor_EqualRatingKeepsEarlierInventoryItem()
    {
        var resolver = CreateResolver(
            new Dictionary<uint, ArmoScanEntry>
            {
                [1] = BuildArmor(@"armor\earlier.nif", 0x04, 200),
                [2] = BuildArmor(@"armor\later.nif", 0x04, 200)
            },
            BethesdaGame.Oblivion);

        var equippedItems = resolver.Resolve(
            [new InventoryItem(1, 1), new InventoryItem(2, 1)],
            false);

        var item = Assert.Single(equippedItems!);
        Assert.Equal(@"meshes\armor\earlier.nif", item.MeshPath);
    }

    [Fact]
    public void Resolve_OblivionClothing_DoesNotEmitWholeMultiSlotMeshAfterArmorWinsOneSlot()
    {
        var resolver = CreateResolver(
            new Dictionary<uint, ArmoScanEntry>
            {
                [1] = new()
                {
                    IsClothing = true,
                    BipedFlags = 0x04 | 0x08,
                    MaleBipedModelPath = @"clothes\robe.nif"
                },
                [2] = BuildArmor(@"armor\cuirass.nif", 0x04, 100)
            },
            BethesdaGame.Oblivion);

        var equippedItems = resolver.Resolve(
            [new InventoryItem(1, 1), new InventoryItem(2, 1)],
            false);

        var item = Assert.Single(equippedItems!);
        Assert.Equal(@"meshes\armor\cuirass.nif", item.MeshPath);
    }

    /// <summary>
    ///     Red Lucy's case: the negligee is listed first and scores 0, the duster later scores its threshold 6, and
    ///     GetBestArmor keeps the higher score. Near miss: with the duster's threshold at 0 the tie keeps the negligee.
    /// </summary>
    [Theory]
    [InlineData(6f, @"meshes\armor\duster.nif")]
    [InlineData(0f, @"meshes\armor\negligee.nif")]
    public void Resolve_FalloutNewVegas_HigherDamageThresholdBeatsEarlierOutfit(float dusterThreshold, string expected)
    {
        var resolver = CreateResolver(
            new Dictionary<uint, ArmoScanEntry>
            {
                [1] = BuildFalloutArmor(@"armor\negligee.nif", 0x04, health: 100),
                [2] = BuildFalloutArmor(@"armor\duster.nif", 0x04, threshold: dusterThreshold, health: 150)
            },
            BethesdaGame.FalloutNewVegas);

        var item = Assert.Single(resolver.Resolve([new InventoryItem(1, 1), new InventoryItem(2, 1)], true)!);

        Assert.Equal(expected, item.MeshPath);
    }

    /// <summary>
    ///     The stored rating is in hundredths and the engine truncates it after multiplying by the float 0.01, so 3200
    ///     counts as 31 and 3150 too: the tie keeps the earlier item. 3201 counts as 32 and wins from second place.
    /// </summary>
    [Theory]
    [InlineData(3150, @"meshes\armor\earlier.nif")]
    [InlineData(3201, @"meshes\armor\later.nif")]
    public void Resolve_Fallout3_TruncatesTheStoredRatingLikeTheEngine(int laterRating, string expected)
    {
        var resolver = CreateResolver(
            new Dictionary<uint, ArmoScanEntry>
            {
                [1] = BuildFalloutArmor(@"armor\earlier.nif", 0x04, rating: 3200, health: 400),
                [2] = BuildFalloutArmor(@"armor\later.nif", 0x04, rating: (ushort)laterRating, health: 400)
            },
            BethesdaGame.Fallout3);

        var item = Assert.Single(resolver.Resolve([new InventoryItem(1, 1), new InventoryItem(2, 1)], false)!);

        Assert.Equal(expected, item.MeshPath);
        Assert.Equal(31f, NpcEquipmentResolver.FalloutBestArmorScore(
            BuildFalloutArmor("x.nif", 0x04, rating: 3200, health: 400)));
    }

    /// <summary>
    ///     A form health of 0 halves the rating (CalcArmorRating's 1 - (0.5 - health)): stored 1001 counts as 10 and
    ///     scores 5 at health 0, so a later 601 (6) wins and a later 501 (5) only ties.
    /// </summary>
    [Theory]
    [InlineData(601, @"meshes\armor\later.nif")]
    [InlineData(501, @"meshes\armor\earlier.nif")]
    public void Resolve_FalloutNewVegas_ZeroHealthHalvesTheRating(int laterRating, string expected)
    {
        var resolver = CreateResolver(
            new Dictionary<uint, ArmoScanEntry>
            {
                [1] = BuildFalloutArmor(@"armor\earlier.nif", 0x04, rating: 1001, health: 0),
                [2] = BuildFalloutArmor(@"armor\later.nif", 0x04, rating: (ushort)laterRating, health: 100)
            },
            BethesdaGame.FalloutNewVegas);

        var item = Assert.Single(resolver.Resolve([new InventoryItem(1, 1), new InventoryItem(2, 1)], false)!);

        Assert.Equal(expected, item.MeshPath);
    }

    /// <summary>
    ///     The upper-body pick keeps every slot it fills: a better glove for the left hand (slot 3) stays off when the
    ///     outfit fills slot 3 too. Near miss: an outfit on slot 2 alone leaves the hand to the glove.
    /// </summary>
    [Theory]
    [InlineData(0x04u | 0x08u, new[] { @"meshes\armor\outfit.nif" })]
    [InlineData(0x04u, new[] { @"meshes\armor\outfit.nif", @"meshes\armor\glove.nif" })]
    public void Resolve_FalloutNewVegas_UpperBodyPickKeepsItsOtherSlots(uint outfitSlots, string[] expected)
    {
        var resolver = CreateResolver(
            new Dictionary<uint, ArmoScanEntry>
            {
                [1] = BuildFalloutArmor(@"armor\outfit.nif", outfitSlots, threshold: 1, health: 100),
                [2] = BuildFalloutArmor(@"armor\glove.nif", 0x08, threshold: 9, health: 100)
            },
            BethesdaGame.FalloutNewVegas);

        var items = resolver.Resolve([new InventoryItem(1, 1), new InventoryItem(2, 1)], false)!;

        Assert.Equal(expected, items.Select(static item => item.MeshPath).ToArray());
    }

    /// <summary>
    ///     At the head slot the best item is a hooded outfit that also fills the upper body, so nothing is worn there
    ///     and the plain hat stays off; the body armor then wins the upper body. Near miss: a hat scoring above the
    ///     hooded outfit is worn from the head slot.
    /// </summary>
    [Theory]
    [InlineData(1f, new[] { @"meshes\armor\body.nif" })]
    [InlineData(10f, new[] { @"meshes\armor\hat.nif", @"meshes\armor\body.nif" })]
    public void Resolve_FalloutNewVegas_HeadPickThatFillsTheUpperBodyIsNotWorn(float hatThreshold, string[] expected)
    {
        var resolver = CreateResolver(
            new Dictionary<uint, ArmoScanEntry>
            {
                [1] = BuildFalloutArmor(@"armor\hat.nif", 0x01, threshold: hatThreshold, health: 100),
                [2] = BuildFalloutArmor(@"armor\hooded.nif", 0x01 | 0x04, threshold: 9, health: 100),
                [3] = BuildFalloutArmor(@"armor\body.nif", 0x04, threshold: 10, health: 100)
            },
            BethesdaGame.FalloutNewVegas);

        var items = resolver.Resolve(
            [new InventoryItem(1, 1), new InventoryItem(2, 1), new InventoryItem(3, 1)], false)!;

        Assert.Equal(expected, items.Select(static item => item.MeshPath).ToArray());
    }

    /// <summary>
    ///     The base container's own armor is scored before what leveled lists add, so a later listed armor keeps a tie
    ///     with an earlier leveled one. Near miss: a higher score still wins from the leveled list.
    /// </summary>
    [Theory]
    [InlineData(6f, @"meshes\armor\listed.nif")]
    [InlineData(7f, @"meshes\armor\leveled.nif")]
    public void Resolve_FalloutNewVegas_BaseContainerArmorIsScoredBeforeLeveledArmor(
        float leveledThreshold, string expected)
    {
        var resolver = new NpcEquipmentResolver(
            new Dictionary<uint, ArmoScanEntry>
            {
                [1] = BuildFalloutArmor(@"armor\leveled.nif", 0x04, threshold: leveledThreshold, health: 100),
                [2] = BuildFalloutArmor(@"armor\listed.nif", 0x04, threshold: 6, health: 100)
            },
            new Dictionary<uint, ArmaAddonScanEntry>(),
            new Dictionary<uint, List<uint>>(),
            new Dictionary<uint, List<uint>> { [0x100] = [1] },
            BethesdaGame.FalloutNewVegas);

        var item = Assert.Single(resolver.Resolve([new InventoryItem(0x100, 1), new InventoryItem(2, 1)], false)!);

        Assert.Equal(expected, item.MeshPath);
    }

    /// <summary>
    ///     The engine chooses among armor it cannot draw too: a better armor without a male model wins the slot and the
    ///     drawable one stays off, so the male actor shows no outfit. The female actor wears the winner's model.
    /// </summary>
    [Theory]
    [InlineData(false, null)]
    [InlineData(true, @"meshes\armor\female-only.nif")]
    public void Resolve_FalloutNewVegas_UndrawableWinnerStillTakesTheSlot(bool isFemale, string? expected)
    {
        var resolver = CreateResolver(
            new Dictionary<uint, ArmoScanEntry>
            {
                [1] = BuildFalloutArmor(@"armor\drawable.nif", 0x04, health: 100),
                [2] = new()
                {
                    BipedFlags = 0x04,
                    FemaleBipedModelPath = @"armor\female-only.nif",
                    DamageThreshold = 5,
                    Health = 100
                }
            },
            BethesdaGame.FalloutNewVegas);

        var items = resolver.Resolve([new InventoryItem(1, 1), new InventoryItem(2, 1)], isFemale);

        Assert.Equal(expected, items is null ? null : Assert.Single(items).MeshPath);
    }

    /// <summary>Worn armor read from a memory dump is drawn as read: no score picks among it.</summary>
    [Fact]
    public void Resolve_FalloutNewVegasAuthoritativeWorn_KeepsEveryReadItem()
    {
        var resolver = CreateResolver(
            new Dictionary<uint, ArmoScanEntry>
            {
                [1] = BuildFalloutArmor(@"armor\first.nif", 0x04, health: 100),
                [2] = BuildFalloutArmor(@"armor\second.nif", 0x04, threshold: 6, health: 100)
            },
            BethesdaGame.FalloutNewVegas);

        var items = resolver.Resolve(
            [new InventoryItem(1, 1), new InventoryItem(2, 1)],
            false,
            NpcEquipmentResolver.ResolutionMode.AuthoritativeWorn)!;

        Assert.Equal([@"meshes\armor\first.nif", @"meshes\armor\second.nif"],
            items.Select(static item => item.MeshPath).ToArray());
    }

    /// <summary>
    ///     Red Lucy (FalloutNV.esm NPC_ 0x001347D9) lists OutfitPrewarNegligee before BountyHunterDuster (DT 6) and
    ///     wears the duster in the game.
    /// </summary>
    [Fact]
    [Trait("Category", TestCategories.BucketB)]
    public async Task RetailFalloutNewVegas_RedLucyWearsTheBountyHunterDuster()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var master = RealAssetPaths.Masters.FalloutNv();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("FalloutNV.esm"));
        var loaded = await RealAssetEsmCache.LoadAsync(master, token);
        var accessor = loaded.Accessor
                       ?? throw new InvalidOperationException("Retail ESM memory mapping is missing.");
        var scan = Assert.IsType<BethesdaMultitool.Core.Formats.Esm.Records.EsmRecordScanResult>(
            loaded.RawResult.EsmRecords);
        var index = NpcAppearanceIndexBuilder.Build(
            new BethesdaMultitool.Core.Formats.Esm.Runtime.MmfMemoryAccessor(accessor),
            loaded.RawResult.FileSize,
            scan.MainRecords,
            scan.BigEndianRecords > 0,
            scan.Game,
            cancellationToken: token);

        var npc = Assert.Contains(0x001347D9u, index.Npcs);
        var appearance = new NpcAppearanceFactory(index).Build(0x001347D9, npc, Path.GetFileName(master));

        var upperBody = Assert.Single(appearance.EquippedItems ?? [], static item => (item.BipedFlags & 0x04) != 0);
        Assert.Equal(@"meshes\armor\lucassimms\f\outfitf.nif", upperBody.MeshPath, true);
        Assert.DoesNotContain(appearance.EquippedItems!,
            static item => item.MeshPath.Contains("lingerie", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Resolve_OblivionRenderableZeroSlotItem_RemainsUnequipped()
    {
        var resolver = CreateResolver(
            new Dictionary<uint, ArmoScanEntry>
            {
                [1] = BuildArmor(@"armor\zeroflags.nif", 0, 200)
            },
            BethesdaGame.Oblivion);

        var equippedItems = resolver.Resolve([new InventoryItem(1, 1)], false);

        Assert.Null(equippedItems);
    }

    [Fact]
    public void Resolve_OblivionReynaldInventory_PrefersUpperAndLowerOutfitOverOverlappingPants()
    {
        var resolver = CreateResolver(
            new Dictionary<uint, ArmoScanEntry>
            {
                [0x0001C830] = new()
                {
                    IsClothing = true,
                    BaseValue = 2,
                    BipedFlags = 0x08,
                    MaleBipedModelPath = @"Clothes\MiddleClass\02\M\Pants.NIF"
                },
                [0x0001C884] = new()
                {
                    IsClothing = true,
                    BaseValue = 2,
                    BipedFlags = 0x0C,
                    MaleBipedModelPath = @"Clothes\MiddleClass\03\M\Shirt.NIF"
                },
                [0x0001C883] = new()
                {
                    IsClothing = true,
                    BaseValue = 1,
                    BipedFlags = 0x20,
                    MaleBipedModelPath = @"Clothes\MiddleClass\02\M\Shoes.NIF"
                }
            },
            BethesdaGame.Oblivion);

        var equippedItems = resolver.Resolve(
            [
                new InventoryItem(0x0001C830, 1),
                new InventoryItem(0x0001C884, 1),
                new InventoryItem(0x0001C883, 1)
            ],
            false);

        Assert.NotNull(equippedItems);
        Assert.Equal(2, equippedItems.Count);
        Assert.Equal(
            @"meshes\clothes\middleclass\03\m\shirt.nif",
            Assert.Single(equippedItems, item => (item.BipedFlags & 0x04) != 0).MeshPath,
            true);
        Assert.Equal(
            @"meshes\clothes\middleclass\03\m\shirt.nif",
            Assert.Single(equippedItems, item => (item.BipedFlags & 0x08) != 0).MeshPath,
            true);
        Assert.Equal(
            @"meshes\clothes\middleclass\02\m\shoes.nif",
            Assert.Single(equippedItems, item => (item.BipedFlags & 0x20) != 0).MeshPath,
            true);
        Assert.DoesNotContain(
            equippedItems,
            static item => item.MeshPath.EndsWith(
                @"middleclass\02\m\pants.nif",
                StringComparison.OrdinalIgnoreCase));

        var appearance = new NpcAppearance
        {
            NpcFormId = 0x000222A8,
            LowerBodyNifPath = @"meshes\characters\_male\lowerbody.nif"
        };
        var coveredSlots = equippedItems.Aggregate(
            0u,
            static (slots, item) => slots | item.BipedFlags);
        var bodyParts = NpcCompositionPlanner.BuildBodyParts(
            appearance,
            new NpcCompositionOptions(),
            coveredSlots,
            null,
            null);

        Assert.Empty(bodyParts);
    }

    [Fact]
    public void Resolve_OblivionClothing_PrefersHigherValueWithinSlot()
    {
        var resolver = CreateResolver(
            new Dictionary<uint, ArmoScanEntry>
            {
                [1] = new()
                {
                    IsClothing = true,
                    BaseValue = 1,
                    BipedFlags = 0x04,
                    MaleBipedModelPath = @"clothes\low-value-shirt.nif"
                },
                [2] = new()
                {
                    IsClothing = true,
                    BaseValue = 2,
                    BipedFlags = 0x04,
                    MaleBipedModelPath = @"clothes\high-value-shirt.nif"
                }
            },
            BethesdaGame.Oblivion);

        var equippedItem = Assert.Single(
            resolver.Resolve(
                [new InventoryItem(1, 1), new InventoryItem(2, 1)],
                false)!);

        Assert.Equal(
            @"meshes\clothes\high-value-shirt.nif",
            equippedItem.MeshPath,
            true);
    }

    [Fact]
    [Trait("Category", TestCategories.BucketB)]
    public void RetailOblivion_ReynaldComposition_HasOneLowerGarmentAndNoBaseLowerBody()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var esmPath = RealAssetPaths.Masters.Oblivion();
        Assert.SkipWhen(esmPath is null, RealAssetPaths.SkipMessage("Oblivion.esm"));

        var esm = File.ReadAllBytes(esmPath);
        var index = NpcAppearanceIndexBuilder.Build(
            esm,
            false,
            cancellationToken: TestContext.Current.CancellationToken);
        var npcRecord = Assert.Contains(0x000222A8u, index.Npcs);
        var appearance = new NpcAppearanceFactory(index).Build(
            0x000222A8,
            npcRecord,
            "Oblivion.esm");

        var equippedItems = Assert.IsAssignableFrom<IReadOnlyList<EquippedItem>>(
            appearance.EquippedItems);
        var lowerGarment = Assert.Single(
            equippedItems,
            static item => (item.BipedFlags & 0x08) != 0);
        Assert.Equal(
            @"meshes\clothes\middleclass\03\m\shirt.nif",
            lowerGarment.MeshPath,
            true);
        Assert.Equal(0x0Cu, lowerGarment.BipedFlags);
        Assert.DoesNotContain(
            equippedItems,
            static item => item.MeshPath.EndsWith(
                @"middleclass\02\m\pants.nif",
                StringComparison.OrdinalIgnoreCase));

        var coveredSlots = equippedItems.Aggregate(
            0u,
            static (slots, item) => slots | item.BipedFlags);
        var bodyParts = NpcCompositionPlanner.BuildBodyParts(
            appearance,
            new NpcCompositionOptions(),
            coveredSlots,
            null,
            null);

        Assert.DoesNotContain(
            bodyParts,
            static part => part.MeshPath.EndsWith(
                @"characters\_male\lowerbody.nif",
                StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void BuildFromDmpRecord_AuthoritativeWornEquipment_PreservesSuppliedOrder()
    {
        var index = new NpcAppearanceIndex
        {
            Game = BethesdaGame.Oblivion
        };
        index.Armors[1] = new ArmoScanEntry
        {
            IsClothing = true,
            BipedFlags = 0x04,
            MaleBipedModelPath = @"clothes\runtime-first.nif"
        };
        index.Armors[2] = BuildArmor(@"armor\runtime-second.nif", 0x04, 1125);
        var npcRecord = new NpcRecord
        {
            FormId = 0x0003486E,
            EditorId = "RuntimeLex",
            Stats = new ActorBaseSubrecord(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, false)
        };
        var runtimeEquipment = new NpcEquipmentResolver.RuntimeEquipmentSelection(
            true,
            0x00123456,
            [1, 2]);

        var appearance = new NpcAppearanceFactory(index).BuildFromDmpRecord(
            npcRecord,
            "Oblivion.esm",
            runtimeEquipmentSelection: runtimeEquipment);

        Assert.NotNull(appearance.EquippedItems);
        Assert.Equal(
            [@"meshes\clothes\runtime-first.nif", @"meshes\armor\runtime-second.nif"],
            appearance.EquippedItems!.Select(item => item.MeshPath).ToArray());
    }

    [Fact]
    public void BuildFromDmpRecord_AuthoritativeEmptyWornEquipment_DoesNotFallBackToBaseInventory()
    {
        var index = new NpcAppearanceIndex
        {
            Game = BethesdaGame.Oblivion
        };
        index.Armors[1] = BuildArmor(@"armor\base-inventory.nif", 0x04, 1125);
        var npcRecord = new NpcRecord
        {
            FormId = 0x0003486E,
            EditorId = "RuntimeNakedLex",
            Stats = new ActorBaseSubrecord(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, false),
            Inventory = [new InventoryItem(1, 1)]
        };
        var runtimeEquipment = new NpcEquipmentResolver.RuntimeEquipmentSelection(
            true,
            0x00123456,
            []);

        var factory = new NpcAppearanceFactory(index);
        var appearance = factory.BuildFromDmpRecord(
            npcRecord,
            "Oblivion.esm",
            runtimeEquipmentSelection: runtimeEquipment);
        var unavailableAppearance = factory.BuildFromDmpRecord(
            npcRecord,
            "Oblivion.esm",
            runtimeEquipmentSelection: new NpcEquipmentResolver.RuntimeEquipmentSelection(
                true,
                0x00123456,
                null));

        Assert.Null(appearance.EquippedItems);
        var fallbackItem = Assert.Single(unavailableAppearance.EquippedItems!);
        Assert.Equal(@"meshes\armor\base-inventory.nif", fallbackItem.MeshPath);
    }

    /// <summary>
    ///     A female New Vegas actor wearing an armor with a female model takes that model's MO3S list, paired with
    ///     its TXST record.
    /// </summary>
    [Fact]
    public void Resolve_FalloutFemale_TakesTheMo3sListOfTheFemaleModelWithItsTextureSet()
    {
        var femaleTexture = FemaleTextureSet();
        var resolver = CreateFalloutResolver(
            new Dictionary<uint, ArmoScanEntry> { [0x10] = ListedArmor(withFemaleModel: true) },
            new Dictionary<uint, ArmaAddonScanEntry>(),
            new Dictionary<uint, List<uint>>(),
            BethesdaGame.FalloutNewVegas,
            femaleTexture);

        var item = Assert.Single(resolver.Resolve([new InventoryItem(0x10, 1)], isFemale: true)!);

        Assert.EndsWith("f.nif", item.MeshPath, StringComparison.Ordinal);
        Assert.Equal("MO3S", item.FalloutAlternateTextureField);
        var pair = Assert.Single(item.FalloutAlternateTextures);
        Assert.Equal(new AlternateTextureEntry("UpperBody", 0x300u, 0), pair.Key);
        Assert.Same(femaleTexture, pair.Value);
    }

    /// <summary>
    ///     A female actor whose armor has no female model wears the male model with its MODS list, never the MO3S
    ///     list paired with the male model. 0x200 is no loaded TXST, so its record is null.
    /// </summary>
    [Fact]
    public void Resolve_FalloutFemaleWithoutFemaleModel_TakesTheMaleModelAndItsModsList()
    {
        var resolver = CreateFalloutResolver(
            new Dictionary<uint, ArmoScanEntry> { [0x10] = ListedArmor(withFemaleModel: false) },
            new Dictionary<uint, ArmaAddonScanEntry>(),
            new Dictionary<uint, List<uint>>(),
            BethesdaGame.FalloutNewVegas,
            FemaleTextureSet());

        var item = Assert.Single(resolver.Resolve([new InventoryItem(0x10, 1)], isFemale: true)!);

        Assert.EndsWith("m.nif", item.MeshPath, StringComparison.Ordinal);
        Assert.Equal("MODS", item.FalloutAlternateTextureField);
        var pair = Assert.Single(item.FalloutAlternateTextures);
        Assert.Equal(new AlternateTextureEntry("UpperBody", 0x200u, 0), pair.Key);
        Assert.Null(pair.Value);
    }

    /// <summary>A BIPL addon is a separate worn model: it carries its own ARMA list, never the armor's.</summary>
    [Fact]
    public void Resolve_FalloutBipedModelListAddon_CarriesTheAddonsOwnList()
    {
        var armor = new ArmoScanEntry
        {
            BipedFlags = 0x04,
            MaleBipedModelPath = "m.nif",
            BipedModelListFormId = 0x40,
            MaleBipedAlternateTextures = [new AlternateTextureEntry("UpperBody", 0x200u, 0)]
        };
        var addon = new ArmaAddonScanEntry
        {
            BipedFlags = 0x10,
            MaleModelPath = "glove.nif",
            MaleAlternateTextures = [new AlternateTextureEntry("PARightHand", 0x201u, 0)]
        };
        var resolver = CreateFalloutResolver(
            new Dictionary<uint, ArmoScanEntry> { [0x10] = armor },
            new Dictionary<uint, ArmaAddonScanEntry> { [0x50] = addon },
            new Dictionary<uint, List<uint>> { [0x40] = new List<uint> { 0x50 } },
            BethesdaGame.FalloutNewVegas,
            FemaleTextureSet());

        var items = resolver.Resolve([new InventoryItem(0x10, 1)], isFemale: false)!;

        Assert.Equal(2, items.Count);
        var glove = Assert.Single(items, item => item.MeshPath.EndsWith("glove.nif", StringComparison.Ordinal));
        Assert.Equal(new AlternateTextureEntry("PARightHand", 0x201u, 0),
            Assert.Single(glove.FalloutAlternateTextures).Key);
        Assert.Equal("MODS", glove.FalloutAlternateTextureField);
        var body = Assert.Single(items, item => item.MeshPath.EndsWith("m.nif", StringComparison.Ordinal));
        Assert.Equal(new AlternateTextureEntry("UpperBody", 0x200u, 0),
            Assert.Single(body.FalloutAlternateTextures).Key);
    }

    /// <summary>Oblivion and Skyrim carry no Fallout list even when the scan entry holds one.</summary>
    [Theory]
    [InlineData(BethesdaGame.Oblivion)]
    [InlineData(BethesdaGame.Skyrim)]
    internal void Resolve_NonFalloutGame_CarriesNoList(BethesdaGame game)
    {
        var resolver = CreateFalloutResolver(
            new Dictionary<uint, ArmoScanEntry> { [0x10] = ListedArmor(withFemaleModel: true) },
            new Dictionary<uint, ArmaAddonScanEntry>(),
            new Dictionary<uint, List<uint>>(),
            game,
            FemaleTextureSet());

        var item = Assert.Single(resolver.Resolve([new InventoryItem(0x10, 1)], isFemale: true)!);

        Assert.Empty(item.FalloutAlternateTextures);
        Assert.Null(item.FalloutAlternateTextureField);
    }

    /// <summary>Armor 0x10: male m.nif with MODS (UpperBody, 0x200, 0), optionally female f.nif (MO3S 0x300).</summary>
    private static ArmoScanEntry ListedArmor(bool withFemaleModel)
    {
        return new ArmoScanEntry
        {
            BipedFlags = 0x04,
            MaleBipedModelPath = "m.nif",
            FemaleBipedModelPath = withFemaleModel ? "f.nif" : null,
            MaleBipedAlternateTextures = [new AlternateTextureEntry("UpperBody", 0x200u, 0)],
            FemaleBipedAlternateTextures = [new AlternateTextureEntry("UpperBody", 0x300u, 0)]
        };
    }

    /// <summary>The one loaded TXST, 0x300 (the female list's).</summary>
    private static TextureSetRecord FemaleTextureSet()
    {
        return new TextureSetRecord
        {
            FormId = 0x300,
            DiffuseTexture = @"Armor\X\F.dds"
        };
    }

    private static NpcEquipmentResolver CreateFalloutResolver(
        IReadOnlyDictionary<uint, ArmoScanEntry> armors,
        IReadOnlyDictionary<uint, ArmaAddonScanEntry> addons,
        IReadOnlyDictionary<uint, List<uint>> formLists,
        BethesdaGame game,
        TextureSetRecord textureSet)
    {
        return new NpcEquipmentResolver(
            armors,
            addons,
            formLists,
            new Dictionary<uint, List<uint>>(),
            game,
            new Dictionary<uint, TextureSetRecord> { [textureSet.FormId] = textureSet });
    }

    private static NpcEquipmentResolver CreateResolver(
        IReadOnlyDictionary<uint, ArmoScanEntry> armors,
        BethesdaGame game)
    {
        return new NpcEquipmentResolver(
            armors,
            new Dictionary<uint, ArmaAddonScanEntry>(),
            new Dictionary<uint, List<uint>>(),
            new Dictionary<uint, List<uint>>(),
            game);
    }

    private static ArmoScanEntry BuildFalloutArmor(string meshPath, uint bipedFlags, ushort rating = 0,
        float threshold = 0, int health = 0)
    {
        return new ArmoScanEntry
        {
            BaseArmorRating = rating,
            DamageThreshold = threshold,
            Health = health,
            BipedFlags = bipedFlags,
            MaleBipedModelPath = meshPath
        };
    }

    private static ArmoScanEntry BuildArmor(string meshPath, uint bipedFlags, ushort rating)
    {
        return new ArmoScanEntry
        {
            BaseArmorRating = rating,
            BipedFlags = bipedFlags,
            MaleBipedModelPath = meshPath
        };
    }
}