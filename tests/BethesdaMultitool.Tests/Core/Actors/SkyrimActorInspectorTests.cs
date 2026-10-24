using BethesdaMultitool.Core.Actors;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Item;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.RecordModel;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Schema;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Tests.Helpers;
using BethesdaMultitool.Tests.Core.Formats.Esm.RecordModel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Actors;

/// <summary>Exercises original Skyrim actor inspection with literal bytes and the actual generated NPC schema.</summary>
public sealed class SkyrimActorInspectorTests
{
    private const uint ActorId = 0x800;

    [Fact]
    public void ActualSchema_PreservesScalarAndOrderedListReferencesIncludingZero()
    {
        var npc = Npc(
            new RawSubrecord("RNAM", [0, 0, 0, 0]),
            new RawSubrecord("CNAM", [0x34, 0x12, 0, 0]),
            new RawSubrecord("VTCK", [0x78, 0x56, 0, 0]),
            new RawSubrecord("SNAM", [0x34, 0x12, 0, 0, 0xFF, 0, 0, 0]),
            new RawSubrecord("SNAM", [0x78, 0x56, 0, 0]), // Faction present, rank absent.
            new RawSubrecord("SNAM", [0x78]),
            new RawSubrecord("SNAM", [0x78, 0x56]),
            new RawSubrecord("SNAM", [0x78, 0x56, 0]),
            new RawSubrecord("SNAM", [0, 0, 0, 0, 0, 0, 0, 0]), // Authored zero faction and zero rank.
            new RawSubrecord("PNAM", [0x78, 0x56, 0, 0]),
            new RawSubrecord("PNAM", [0x34, 0x12, 0, 0]),
            new RawSubrecord("PKID", [0x90, 0x78, 0, 0]));
        var detail = Inspect(Collection(npc));

        Assert.Equal(0u, Statistic(detail, "Schema.Identity.Race").Reference);
        Assert.Equal(0x1234u, Statistic(detail, "Schema.Identity.Class").Reference);
        Assert.Equal(0x5678u, Statistic(detail, "Schema.AI & Scripts.Voice Type").Reference);
        Assert.Equal(0x5678u, Statistic(detail, "Schema.Head Parts.Head Parts.0").Reference);
        Assert.Equal(0x1234u, Statistic(detail, "Schema.Head Parts.Head Parts.1").Reference);
        var faction = Statistic(detail, "Schema.Factions.Factions.0");
        Assert.Equal("0x00001234 Rank -1", faction.Value);
        Assert.Equal(0x1234u, faction.Reference);
        var factions = detail.Statistics.Where(value => value.Key.StartsWith("Schema.Factions.Factions.", StringComparison.Ordinal)).ToArray();
        Assert.Equal(new[] { "0x00001234 Rank -1", "0x00000000 Rank 0" }, factions.Select(value => value.Value));
        Assert.Equal(new uint?[] { 0x1234, 0 }, factions.Select(value => value.Reference));
        Assert.Equal("SchemaFieldsIncomplete", detail.InventoryNotice);
        Assert.Equal(0x7890u, Statistic(detail, "Schema.AI Packages.AI Packages.0").Reference);
        Assert.Equal(BethesdaGame.Skyrim, detail.Game);
        Assert.Equal("NPC_", detail.Kind);
        Assert.Equal("SkyrimAuthoredOnly", detail.TemplateSemantics);
        Assert.Empty(detail.TemplateGroups);
        Assert.Empty(detail.TemplateChain);
        Assert.Empty(detail.EffectiveStatistics);
        Assert.Null(detail.Generation);
    }

    [Fact]
    public void ActualAcbs_PreservesStoredIntegersAndSignedOffsetsWithoutFalloutValues()
    {
        // Skyrim ACBS: Female; magicka offset -5; stamina offset 25; level 7; min 0; max 50;
        // speed 100; unused disposition 0; template flags 0; health offset 0; bleedout 0.
        var detail = Inspect(Collection(Npc(new RawSubrecord("ACBS",
        [
            1, 0, 0, 0, 0xFB, 0xFF, 25, 0, 7, 0, 0, 0,
            50, 0, 100, 0, 0, 0, 0, 0, 0, 0, 0, 0
        ]))));

        Assert.Equal("Yes", Statistic(detail, "Schema.Identity.Female").Value);
        Assert.Equal("7", Statistic(detail, "SkyrimStoredLevel").Value);
        Assert.Equal("0", Statistic(detail, "SkyrimCalcMin").Value);
        Assert.Equal("50", Statistic(detail, "SkyrimCalcMax").Value);
        Assert.Equal("0", Statistic(detail, "SkyrimHealthOffset").Value);
        Assert.Equal("-5", Statistic(detail, "SkyrimMagickaOffset").Value);
        Assert.Equal("25", Statistic(detail, "SkyrimStaminaOffset").Value);
        Assert.DoesNotContain(detail.Statistics, value => value.Key is "BaseHealth" or "Fatigue" or "BarterGold"
            or "LevelMultiplier" or "TemplateFlagNames" or "Schema.Identity.Actor Flags" or "Schema.Identity.Level");
        Assert.DoesNotContain(detail.SchemaDetails!.Sections, section => section.Title is "SPECIAL" or "Skills");
    }

    [Fact]
    public void ActualAcbs_MultiplierBitRetainsEncodingWithoutEvaluatingPlayerLevel()
    {
        // Flags 0x80, stored unsigned Level union 1200, minimum 2 and maximum 50.
        var records = Collection(Npc(new RawSubrecord("ACBS",
        [
            0x80, 0, 0, 0, 0, 0, 0, 0, 0xB0, 4, 2, 0,
            50, 0, 100, 0, 0, 0, 0, 0, 0, 0, 0, 0
        ])));
        var detail = new ActorInspector(records).Inspect(ActorId, false, 20,
            cancellationToken: TestContext.Current.CancellationToken)!;

        Assert.Equal("1200", Statistic(detail, "SkyrimStoredLevelMultEncoding").Value);
        Assert.Equal("2", Statistic(detail, "SkyrimCalcMin").Value);
        Assert.Equal("50", Statistic(detail, "SkyrimCalcMax").Value);
        Assert.DoesNotContain(detail.Statistics, value => value.Key is "SkyrimStoredLevel" or "LevelMultiplier"
            or "Schema.Identity.Level" or "EffectiveLevel");
        Assert.Empty(detail.EffectiveStatistics);

        // A boxed UInt32 scalar still lacks the decoder's reference marker. Mapping all uint values
        // would mistake these flags for an ID and trip the callback, while the real RNAM must map.
        var sourceNpc = Assert.Single(records.GenericRecords);
        var scalarFlagsTree = sourceNpc.DecodedTree!.Select(node => node.Signature != "ACBS" ? node : node with
        {
            Children = node.Children.Select(child => child.Label == "Flags" ? child with { RawValue = 0x80u } : child).ToArray()
        }).Concat(Decode(new RawSubrecord("RNAM", [0x10, 9, 0, 0]))).ToArray();
        var identity = new ActorSourceIdentity
        {
            MapSchemaReference = static (_, id) => id == 0x80
                ? throw new InvalidOperationException("Scalar flags must never be mapped as a reference.")
                : id + 0x01000000
        };
        var mapped = new ActorInspector(Collection(sourceNpc with { DecodedTree = scalarFlagsTree }), identity)
            .Inspect(ActorId, false, cancellationToken: TestContext.Current.CancellationToken)!;
        Assert.Equal("1200", Statistic(mapped, "SkyrimStoredLevelMultEncoding").Value);
        Assert.Equal(0x01000910u, Statistic(mapped, "Schema.Identity.Race").Reference);
        Assert.Equal(0x80u, Assert.IsType<uint>(scalarFlagsTree[0].Children[0].RawValue));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingOrPartialAcbs_DoesNotInventSexOrAbsentFields(bool partial)
    {
        var npc = partial
            ? Npc(new RawSubrecord("ACBS", [1, 0, 0, 0]), new RawSubrecord("RNAM", [0, 0, 0, 0]))
            : Npc(new RawSubrecord("RNAM", [0, 0, 0, 0]));
        var detail = Inspect(Collection(npc));

        Assert.Equal(0u, Statistic(detail, "Schema.Identity.Race").Reference);
        Assert.DoesNotContain(detail.Statistics, value => value.Key is "Schema.Identity.Female"
            or "Schema.Identity.Level" or "SkyrimStoredLevel" or "SkyrimStoredLevelMultEncoding"
            or "SkyrimCalcMin" or "SkyrimCalcMax" or "SkyrimHealthOffset");
        Assert.DoesNotContain(detail.SchemaDetails!.Sections.SelectMany(section => section.Entries),
            entry => entry.Label is "Female" or "Level" or "Actor Flags");
        if (partial)
        {
            // Template Flags is present, but the final Health Offset/Bleedout members were not captured.
            var missingEnd = Inspect(Collection(Npc(new RawSubrecord("ACBS",
                [1, 0, 0, 0, 0, 0, 0, 0, 7, 0, 0, 0, 50, 0, 100, 0, 0, 0, 0, 0]))));
            Assert.DoesNotContain(missingEnd.Statistics, value => value.Key == "Schema.Identity.Female");
            Assert.Equal("7", Statistic(missingEnd, "SkyrimStoredLevel").Value);
        }
    }

    [Fact]
    public void ActualAppearance_ReportsAuthoredZeroWeightAndFiniteHeight()
    {
        var detail = Inspect(Collection(Npc(
            new RawSubrecord("NAM6", [0, 0, 0xA0, 0x3F]), // 1.25f
            new RawSubrecord("NAM7", [0, 0, 0, 0]))));

        Assert.Equal("1.25", Statistic(detail, "Schema.Appearance.Height").Value);
        Assert.Equal("0", Statistic(detail, "Schema.Appearance.Weight").Value);
        var invalid = Inspect(Collection(Npc(
            new RawSubrecord("NAM6", [0, 0, 0xC0, 0x7F]), // NaN
            new RawSubrecord("NAM7", [0, 0, 0x80, 0x7F])))); // +Infinity
        Assert.DoesNotContain(invalid.Statistics, value => value.Key is "Schema.Appearance.Height" or "Schema.Appearance.Weight");
    }

    [Fact]
    public void ActualDnam_TruncatedSkillsDoNotBecomeObservedTailStatistics()
    {
        var npc = Npc(new RawSubrecord("DNAM", [1, 2, 3, 4, 5, 6, 7, 8]));
        var dnam = Assert.Single(npc.DecodedTree!, node => node.Signature == "DNAM");
        var skills = Assert.Single(dnam.Children);
        Assert.Equal("Skill Values", skills.Label);
        Assert.False(skills.IsRaw);
        Assert.Equal(new long[] { 1, 2, 3, 4, 5, 6, 7, 8 }, skills.Children.Select(node => Assert.IsType<long>(node.RawValue)));

        var detail = Inspect(Collection(npc));
        Assert.DoesNotContain(detail.Statistics, value => value.Key is "SkyrimHealth" or "SkyrimMagicka" or "SkyrimStamina"
            or "BaseHealth" or "Health");
        Assert.Equal("1", Statistic(detail, "SkyrimSkill_OneHanded").Value);
        Assert.Equal("8", Statistic(detail, "SkyrimSkill_Pickpocket").Value);
        Assert.DoesNotContain(detail.Statistics, value => value.Key == "SkyrimSkill_Lockpicking" ||
            value.Key.StartsWith("SkyrimSkillOffset_", StringComparison.Ordinal));
    }

    /// <summary>Actual schema values reach the visible authored rows, preserving both unsigned arrays and typed zeros.</summary>
    [Fact]
    public void ActualDnam_ExposesBothSkillArraysAndTypedTailWithoutRuntimeCalculations()
    {
        var bytes = SkyrimNpcStatisticsSchemaTests.LiteralDnam();
        var records = Collection(Npc(new RawSubrecord("DNAM", bytes)));
        var detail = Inspect(records);
        string[] names = ["OneHanded", "TwoHanded", "Marksman", "Block", "Smithing", "HeavyArmor", "LightArmor", "Pickpocket",
            "Lockpicking", "Sneak", "Alchemy", "Speechcraft", "Alteration", "Conjuration", "Destruction", "Illusion", "Restoration", "Enchanting"];
        string[] values = ["0", "1", "2", "3", "4", "5", "6", "7", "8", "9", "10", "11", "12", "13", "14", "15", "16", "255"];
        string[] offsets = ["255", "254", "253", "252", "251", "250", "249", "248", "247", "246", "245", "244", "243", "242", "241", "240", "239", "238"];
        Assert.Equal(values, names.Select(name => Statistic(detail, "SkyrimSkill_" + name).Value));
        Assert.Equal(offsets, names.Select(name => Statistic(detail, "SkyrimSkillOffset_" + name).Value));
        Assert.Equal(18, detail.Statistics.Count(value => value.Key.StartsWith("SkyrimSkill_", StringComparison.Ordinal)));
        Assert.Equal(18, detail.Statistics.Count(value => value.Key.StartsWith("SkyrimSkillOffset_", StringComparison.Ordinal)));
        Assert.Equal("4660", Statistic(detail, "SkyrimHealth").Value);
        Assert.Equal("0", Statistic(detail, "SkyrimMagicka").Value);
        Assert.Equal("65535", Statistic(detail, "SkyrimStamina").Value);
        Assert.Equal("1.25", Statistic(detail, "SkyrimFarModelDistance").Value);
        Assert.Equal("3", Statistic(detail, "SkyrimGearedWeapons").Value);
        Assert.Empty(detail.EffectiveStatistics);
        Assert.Null(detail.Generation);
        var refused = new ActorInspector(records).Inspect(ActorId, false, 10, 1, TestContext.Current.CancellationToken)!;
        Assert.Null(refused.Generation);
        Assert.Equal("SkyrimPreviewTemplatesUnsupported", refused.InventoryNotice);
        bytes[46] = 0xC0;
        bytes[47] = 0x7F; // Independent quiet-NaN control, with the two low bytes already zero.
        var nonfinite = Inspect(Collection(Npc(new RawSubrecord("DNAM", bytes))));
        Assert.DoesNotContain(nonfinite.Statistics, value => value.Key == "SkyrimFarModelDistance");
        Assert.Equal("4660", Statistic(nonfinite, "SkyrimHealth").Value);
    }

    [Fact]
    public void DirectInventory_PreservesDuplicateSignedAndZeroDeclarationsWithoutExpansion()
    {
        var npc = Npc(
            new RawSubrecord("CNTO", [0, 9, 0, 0, 3, 0, 0, 0]),
            new RawSubrecord("CNTO", [0, 9, 0, 0, 0xFD, 0xFF, 0xFF, 0xFF]),
            new RawSubrecord("CNTO", [0, 0, 0, 0, 0, 0, 0, 0]));
        var records = Collection(npc) with
        {
            LeveledLists = [new LeveledListRecord { FormId = 0x900, ChanceNone = 25, Flags = 1,
                Entries = [new LeveledEntry(1, 0x901, 2)] }]
        };
        var detail = new ActorInspector(records).Inspect(ActorId, false, 10,
            cancellationToken: TestContext.Current.CancellationToken)!;

        Assert.Equal(new uint[] { 0x900, 0x900, 0 }, detail.Inventory.Select(row => row.ItemFormId));
        Assert.Equal(new long[] { 3, -3, 0 }, detail.Inventory.Select(row => row.Count));
        Assert.All(detail.Inventory, row =>
        {
            Assert.Equal(ActorId, row.SourceActor);
            Assert.Equal(0, row.Depth);
            Assert.Equal("Authored", row.Status);
            Assert.Null(row.RequiredLevel);
            Assert.Null(row.ChanceNone);
            Assert.Null(row.Flags);
            Assert.Null(row.GlobalFormId);
            Assert.Null(row.OwnerFormId);
            Assert.Null(row.ItemCondition);
        });
        Assert.Equal("SkyrimAuthoredOnly", detail.InventoryNotice);
        Assert.DoesNotContain(detail.SchemaDetails!.Sections, section => section.Title == "Inventory");
        Assert.Equal("0x00000900", detail.Inventory[0].Name);
        Assert.Equal(3, npc.DecodedTree!.Count);

        var bigEndianNpc = Npc(new RawSubrecord("CNTO", [0, 0, 9, 0, 0xFF, 0xFF, 0xFF, 0xFD]))
            with { IsBigEndian = true };
        var bigEndianRow = Assert.Single(Inspect(Collection(bigEndianNpc)).Inventory);
        Assert.Equal(0x900u, bigEndianRow.ItemFormId);
        Assert.Equal(-3L, bigEndianRow.Count);
        Assert.Equal(new byte[] { 0, 0, 9, 0, 0xFF, 0xFF, 0xFF, 0xFD },
            Assert.IsType<byte[]>(bigEndianNpc.DecodedTree![0].RawValue));
    }

    [Fact]
    public void MalformedInventory_IsReportedWithoutFabricatingAZeroCountOrDroppingGoodSiblings()
    {
        var detail = Inspect(Collection(Npc(
            new RawSubrecord("CNTO", [0, 9, 0, 0]),
            new RawSubrecord("CNTO", [1, 9, 0, 0, 2, 0, 0, 0]),
            new RawSubrecord("CNTO", [2, 9, 0, 0, 1, 0, 0]))));

        Assert.Equal("SchemaInventoryIncomplete", detail.InventoryNotice);
        var row = Assert.Single(detail.Inventory);
        Assert.Equal(0x901u, row.ItemFormId);
        Assert.Equal(2L, row.Count);
    }

    [Fact]
    public void UnknownTemplateState_RefusesSeedAndCancellationIsObservedBeforeAndDuringInspection()
    {
        var records = Collection(Npc(new RawSubrecord("CNTO", [0, 9, 0, 0, 1, 0, 0, 0])));
        var inspector = new ActorInspector(records);
        var refused = inspector.Inspect(ActorId, false, 5, 7, TestContext.Current.CancellationToken)!;
        Assert.Null(refused.Generation);
        Assert.Equal("SkyrimPreviewTemplatesUnsupported", refused.InventoryNotice);
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        Assert.Throws<OperationCanceledException>(() => inspector.Inspect(ActorId, false,
            cancellationToken: canceled.Token));

        using var during = new CancellationTokenSource();
        var identity = new ActorSourceIdentity { ResolveWinningPlugin = _ => { during.Cancel(); return "Actors.esp"; } };
        Assert.Throws<OperationCanceledException>(() => new ActorInspector(records, identity).Inspect(ActorId, false,
            cancellationToken: during.Token));
        Assert.Equal(1, records.GenericRecords[0].DecodedTree!.Count);
    }

    [Fact]
    public void HeaderEnumeration_IsLazyAndUsesTheFinalNpcOverrideOnlyForOriginalSkyrim()
    {
        // The descriptor scanner accepts a plugin, not a bare record: TES4/HEDR (1.7, one record,
        // next object 0x801), followed by the NPC_ at byte 42. All lazy reads still use this backing file.
        var fileHeader = EsmTestRecordBuilder.BuildRecordWithSubrecordsLE("TES4", 0,
            ("HEDR", new byte[] { 0x9A, 0x99, 0xD9, 0x3F, 1, 0, 0, 0, 1, 8, 0, 0 }));
        var bytes = fileHeader.Concat(EsmTestRecordBuilder.BuildRecordWithSubrecordsLE("NPC_", ActorId,
            ("RNAM", new byte[] { 0x34, 0x12, 0, 0 }))).ToArray();
        var scan = EsmDescriptorScanner.Scan(bytes).ScanResult;
        var descriptor = Assert.Single(scan.MainRecords);
        Assert.Equal("NPC_", descriptor.RecordType);
        Assert.Equal(42L, descriptor.Offset);
        scan.Game = BethesdaGame.Skyrim;
        var context = new RecordParserContext(scan, null, new ByteArrayMemoryAccessor(bytes), bytes.Length, null);
        var source = new DecodedTreeSource(context,
            new Dictionary<string, RecordDef> { ["NPC_"] = EsmSchemas.IndexForGame(BethesdaGame.Skyrim)!["NPC_"] });
        var lazy = new GenericEsmRecord { FormId = ActorId, RecordType = "NPC_", EditorId = "WinningHeader",
            FullName = "Winning header", TreeSource = source, Descriptor = descriptor };
        var records = Collection(new GenericEsmRecord { FormId = ActorId, RecordType = "NPC_", EditorId = "OldHeader" },
            lazy, new GenericEsmRecord { FormId = 0x801, RecordType = "WEAP" });
        var reads = 0;
        using var observer = context.ObserveRecordReads(_ => reads++);
        var inspector = new ActorInspector(records);

        Assert.Same(lazy, Assert.Single(inspector.SchemaNpcs));
        Assert.True(inspector.IsSchemaNpc(ActorId));
        Assert.False(inspector.IsSchemaNpc(0x801));
        Assert.Equal("WinningHeader", Assert.Single(inspector.SchemaNpcs).EditorId);
        Assert.Equal(0, reads);
        var inspected = inspector.Inspect(ActorId, false,
            cancellationToken: TestContext.Current.CancellationToken)!;
        Assert.Equal("Winning header", inspected.Name);
        Assert.Equal(0x1234u, Statistic(inspected, "Schema.Identity.Race").Reference);
        Assert.True(reads > 0);
        Assert.Empty(new ActorInspector(records with { Game = BethesdaGame.FalloutNewVegas }).SchemaNpcs);
        Assert.Empty(new ActorInspector(records with { Game = BethesdaGame.Unknown }).SchemaNpcs);
        Assert.Null(inspector.Inspect(ActorId, true, cancellationToken: TestContext.Current.CancellationToken));
        var header = new NpcListItem(ActorId, "HeaderOnly", "Header only");
        Assert.False(header.HasKnownSex);
        Assert.False(header.IsCreature);
        Assert.Null(header.RaceFormId);
        Assert.True(new NpcListItem(ActorId, "Female", "Female", true, null).HasKnownSex);
        var male = new NpcListItem(ActorId, "Male", "Male", false, null);
        Assert.True(male.HasKnownSex);
        Assert.False(male.IsFemale);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingOrEmptyTree_KeepsHeaderButReportsUnavailableSchema(bool empty)
    {
        var npc = new GenericEsmRecord { FormId = ActorId, RecordType = "NPC_", EditorId = "HeaderOnly",
            DecodedTree = empty ? [] : null };
        var detail = Inspect(Collection(npc));

        Assert.Equal("HeaderOnly", detail.Name);
        Assert.Equal("SchemaUnavailable", detail.InventoryNotice);
        Assert.Null(detail.SchemaDetails);
        Assert.Empty(detail.Statistics);
        Assert.Empty(detail.Inventory);
        Assert.Null(detail.DefiningPlugin);
        Assert.Null(detail.WinningPlugin);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StandaloneProvenance_RequiresPhysicalMembershipAndRetainsIndependentDefiningSource(bool itemPresent)
    {
        var npc = Npc(new RawSubrecord("CNTO", [0, 9, 0, 0, 3, 0, 0, 0])) with { FormId = 0x01000800 };
        var scan = new EsmRecordScanResult { MainRecords = [new("NPC_", 0, 0, 0x01000800, 24, false)] };
        if (itemPresent) scan.MainRecords.Add(new("MISC", 0, 0, 0x900, 48, false));
        var identity = new ActorSourceIdentity { PrimaryFileName = "Override.esp", Masters = [new("Base.esm", false)] }
            .WithPluginRecordSource(scan);
        var detail = new ActorInspector(Collection(npc), identity).Inspect(0x01000800, false,
            cancellationToken: TestContext.Current.CancellationToken)!;
        var row = Assert.Single(detail.Inventory);

        Assert.Equal("Override.esp", detail.DefiningPlugin);
        Assert.Equal("Override.esp", detail.WinningPlugin);
        Assert.Equal("Override.esp", row.SourceActorPlugin);
        Assert.Equal("Base.esm", row.ItemDefiningPlugin);
        Assert.Equal(itemPresent ? "Override.esp" : null, row.ItemWinningPlugin);
        Assert.Equal(0x900u, row.ItemFormId);
        var partial = identity with { IsPartialCapture = true, ResolveWinningPlugin = null };
        var captured = new ActorInspector(Collection(npc), partial.WithPluginRecordSource(scan)).Inspect(0x01000800, false,
            cancellationToken: TestContext.Current.CancellationToken)!;
        Assert.True(captured.IsPartialCapture);
        Assert.Null(captured.DefiningPlugin);
        Assert.Null(captured.WinningPlugin);
        Assert.Null(Assert.Single(captured.Inventory).ItemDefiningPlugin);
        Assert.Null(Assert.Single(captured.Inventory).ItemWinningPlugin);
    }

    [Fact]
    public void SelectedView_MapsWinnerLocalReferencesWithoutChangingSourceTreesOrRawInventory()
    {
        var order = PluginLoadOrder.Create(["Other.esm", "Base.esm", "Actors.esp", "Patch.esp"], false,
            path => path == "Actors.esp" ? ["Base.esm"] : path == "Patch.esp" ? ["Base.esm", "Actors.esp"] : []);
        var original = Npc(new RawSubrecord("RNAM", [0x10, 9, 0, 0]),
            new RawSubrecord("CNTO", [0, 9, 0, 0, 2, 0, 0, 0])) with { FormId = 0x01000800, FullName = "Old actor" };
        var winner = Npc(new RawSubrecord("RNAM", [0x10, 9, 0, 0]),
            new RawSubrecord("CNTO", [0, 9, 0, 0, 3, 0, 0, 0])) with { FormId = 0x01000800, FullName = "Winning actor" };
        // Both source-local actors use slot 1, which is Actors.esp at selected slot 2.
        // Their item/race refs use local slot 0, which is Base.esm at selected slot 1.
        var actorSource = Collection(original);
        var winningSource = Collection(winner);
        var view = LoadOrderSelectionView.FromParsedSources(order,
        [
            (order.Entries[0], Collection(), new EsmRecordScanResult()),
            (order.Entries[1], new RecordCollection { Game = BethesdaGame.Skyrim,
                MiscItems = [new MiscItemRecord { FormId = 0x900, FullName = "Base item" }],
                GenericRecords = [new GenericEsmRecord { FormId = 0x910, RecordType = "RACE" }] },
                new EsmRecordScanResult { MainRecords = [new("MISC", 0, 0, 0x900, 24, false), new("RACE", 0, 0, 0x910, 48, false)] }),
            (order.Entries[2], actorSource,
                new EsmRecordScanResult { MainRecords = [new("NPC_", 0, 0, 0x01000800, 24, false)] }),
            (order.Entries[3], winningSource,
                new EsmRecordScanResult { MainRecords = [new("NPC_", 0, 0, 0x01000800, 24, false)] })
        ]);
        var identity = ActorSourceIdentity.FromSelectedView(view);
        Assert.Null(identity.MapSchemaReference!(0x02000800, 0x03000910));
        var detail = new ActorInspector(view.Records, identity)
            .Inspect(0x02000800, false, cancellationToken: TestContext.Current.CancellationToken)!;

        Assert.Equal("Winning actor", detail.Name);
        Assert.Equal("Actors.esp", detail.DefiningPlugin);
        Assert.Equal("Patch.esp", detail.WinningPlugin);
        Assert.Equal(0x01000910u, Statistic(detail, "Schema.Identity.Race").Reference);
        var row = Assert.Single(detail.Inventory);
        Assert.Equal(0x01000900u, row.ItemFormId);
        Assert.Equal(3L, row.Count);
        Assert.Equal(0x02000800u, row.SourceActor);
        Assert.Equal("Patch.esp", row.SourceActorPlugin);
        Assert.Equal("Base.esm", row.ItemDefiningPlugin);
        Assert.Equal("Base.esm", row.ItemWinningPlugin);
        Assert.Equal(0x01000800u, original.FormId);
        Assert.Equal(0x01000800u, winner.FormId);
        Assert.Equal(0x910u, Assert.IsType<uint>(winner.DecodedTree![0].RawValue));
        Assert.Equal(new byte[] { 0, 9, 0, 0, 3, 0, 0, 0 }, Assert.IsType<byte[]>(winner.DecodedTree[1].RawValue));
    }

    [Fact]
    public void UnprovedSelectedNamespace_RefusesDetailsAndInventoryWithoutGuessingAnOwner()
    {
        var npc = Npc(new RawSubrecord("RNAM", [0x10, 9, 0, 0]),
            new RawSubrecord("CNTO", [0, 9, 0, 0, 3, 0, 0, 0]));
        var identity = new ActorSourceIdentity { MapSchemaReference = static (_, _) => null };
        var detail = new ActorInspector(Collection(npc), identity).Inspect(ActorId, false,
            cancellationToken: TestContext.Current.CancellationToken)!;

        Assert.Equal("Synthetic NPC", detail.Name);
        Assert.Equal("SchemaNamespaceUnavailable", detail.InventoryNotice);
        Assert.Null(detail.SchemaDetails);
        Assert.Empty(detail.Statistics);
        Assert.Empty(detail.Inventory);
        Assert.Null(detail.DefiningPlugin);
        Assert.Null(detail.WinningPlugin);
        Assert.Equal(0x910u, Assert.IsType<uint>(npc.DecodedTree![0].RawValue));

        var inventoryOnly = Npc(new RawSubrecord("CNTO", [0, 9, 0, 0, 3, 0, 0, 0]));
        var incomplete = new ActorInspector(Collection(inventoryOnly), identity).Inspect(ActorId, false,
            cancellationToken: TestContext.Current.CancellationToken)!;
        Assert.Equal("SchemaInventoryIncomplete", incomplete.InventoryNotice);
        Assert.NotNull(incomplete.SchemaDetails);
        Assert.Empty(incomplete.Inventory);
    }

    private static ActorStatistic Statistic(ActorInspection detail, string key) =>
        Assert.Single(detail.Statistics, value => value.Key == key);

    private static ActorInspection Inspect(RecordCollection records) =>
        new ActorInspector(records).Inspect(ActorId, false, cancellationToken: TestContext.Current.CancellationToken)!;

    private static RecordCollection Collection(params GenericEsmRecord[] npcs) =>
        new() { Game = BethesdaGame.Skyrim, GenericRecords = npcs.ToList() };

    private static GenericEsmRecord Npc(params RawSubrecord[] subrecords) => new()
    {
        FormId = ActorId, RecordType = "NPC_", EditorId = "SyntheticNpc", FullName = "Synthetic NPC",
        DecodedTree = Decode(subrecords)
    };

    private static IReadOnlyList<DecodedNode> Decode(params RawSubrecord[] subrecords) =>
        SchemaRecordDecoder.Decode(EsmSchemas.IndexForGame(BethesdaGame.Skyrim)!["NPC_"], subrecords,
            game: BethesdaGame.Skyrim);
}
