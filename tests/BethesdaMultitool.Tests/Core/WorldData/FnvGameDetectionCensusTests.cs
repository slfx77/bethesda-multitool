using System.Collections.Immutable;
using System.IO.MemoryMappedFiles;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Coverage;
using BethesdaMultitool.Core.Formats.Esm.Analysis.FileAnalysis;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Formats.Esm;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

/// <summary>
///     The census of the Fallout New Vegas game resolution behind the retail water parse.
/// </summary>
/// <remarks>
///     <para>
///         Retail <c>FalloutNV.esm</c> begins with the bytes <c>TES4</c>, but
///         <c>EsmParser.EnumerateRecordsWithGrups</c> starts after that file header and never emits it, so a scan
///         built from it holds no TES4 record and <c>RecordParserContext.DetectGameFromTes4</c> returns
///         <see cref="BethesdaGame.Unknown" />. A scan that does not set <c>EsmRecordScanResult.Game</c> itself
///         parses with every game-gated branch inert. Production never does that: <c>EsmFileAnalyzer</c> sets the
///         game from <c>GameDetector.DetectFromBytes</c>.
///     </para>
///     <para>
///         <see cref="PcFinalEsmPipelineCache" /> used to be such a scan. Its water records all parsed, but the
///         196-byte WATR DNAM case has been gated on Fallout 3 or New Vegas since 5b2843470, so their
///         VisualProperties were null and <see cref="WaterAppearance.FromWaterRecord" /> returned null: the two
///         FnvWaterTypeRetailTests appearance failures. The harness now sets the game from the file bytes, as
///         production does.
///     </para>
///     <para>
///         The census parses the file twice, once with the game the scan resolves on its own (Unknown) and once
///         with it forced to New Vegas, the state production and the harness reach. It compares 22 collection
///         counts, every cell's water form id and how many waters carry visual data. No production seam is needed:
///         <c>EsmRecordScanResult.Game</c> is settable and takes priority over detection.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class FnvGameDetectionCensusTests(SampleFileFixture samples)
{
    /// <summary>
    ///     The waters FnvWaterTypeRetailTests names: its cells' XCWT and its worldspaces' NAM2 targets.
    /// </summary>
    private static readonly (string Name, uint FormId)[] NamedWaters =
    [
        ("NVCleanWater", 0x001009CA), ("Potomac", 0x00030009),
        ("DefaultWater", 0x00000018), ("Dlc03TbCleanWater", 0x000E2C29)
    ];

    /// <summary>Parses the file once, optionally forcing the game the scan would otherwise leave Unknown.</summary>
    private static (BethesdaGame Resolved, RecordCollection Collection) Parse(string filePath, BethesdaGame? force)
    {
        var fileData = File.ReadAllBytes(filePath);
        var isBigEndian = EsmParser.IsBigEndian(fileData);
        var (parsedRecords, grupHeaders) = EsmParser.EnumerateRecordsWithGrups(fileData);
        var (cellToWorldspace, landToWorldspace, cellToRefr, topicToInfo, landToCell) =
            EsmFileAnalyzer.BuildAllMaps(parsedRecords, grupHeaders);

        var scanResult = EsmDataExtractor.ConvertToScanResult(
            parsedRecords, isBigEndian, cellToWorldspace, landToWorldspace, cellToRefr, topicToInfo, landToCell);
        EsmDataExtractor.ExtractRefrRecordsFromParsed(scanResult, parsedRecords, isBigEndian);

        using var mmf = MemoryMappedFile.CreateFromFile(filePath, FileMode.Open, null, 0,
            MemoryMappedFileAccess.Read);
        using var accessor = mmf.CreateViewAccessor(0, fileData.Length, MemoryMappedFileAccess.Read);
        EsmWorldExtractor.ExtractLandRecords(accessor, fileData.Length, scanResult);

        var formIdMap = new Dictionary<uint, string>();
        foreach (var record in parsedRecords)
        {
            if (record.Header.FormId == 0 || formIdMap.ContainsKey(record.Header.FormId)) continue;
            var editorId = record.Subrecords.FirstOrDefault(s => s.Signature == "EDID")?.DataAsString;
            if (!string.IsNullOrEmpty(editorId)) formIdMap[record.Header.FormId] = editorId;
        }

        if (force is { } game) scanResult.Game = game;

        var parser = new RecordParser(scanResult, formIdMap, accessor, fileData.Length);
        return (scanResult.Game, parser.ParseAll());
    }

    /// <summary>Every cell's water selection (its XCWT form id), keyed by the cell's form id.</summary>
    private static ImmutableSortedDictionary<uint, string> WaterRows(RecordCollection collection)
    {
        return collection.Cells
            .GroupBy(static cell => cell.FormId)
            .ToImmutableSortedDictionary(
                static group => group.Key,
                static group => group.Last().WaterFormId?.ToString("X8") ?? "none");
    }

    /// <summary>Collection sizes, as the check that nothing outside water moved.</summary>
    private static ImmutableSortedDictionary<string, int> Counts(RecordCollection collection)
    {
        return new Dictionary<string, int>
        {
            ["Cells"] = collection.Cells.Count,
            ["Worldspaces"] = collection.Worldspaces.Count,
            ["Water"] = collection.Water.Count,
            ["Npcs"] = collection.Npcs.Count,
            ["Creatures"] = collection.Creatures.Count,
            ["Races"] = collection.Races.Count,
            ["Factions"] = collection.Factions.Count,
            ["Quests"] = collection.Quests.Count,
            ["Dialogues"] = collection.Dialogues.Count,
            ["Scripts"] = collection.Scripts.Count,
            ["Weapons"] = collection.Weapons.Count,
            ["Armor"] = collection.Armor.Count,
            ["Ammo"] = collection.Ammo.Count,
            ["Consumables"] = collection.Consumables.Count,
            ["MiscItems"] = collection.MiscItems.Count,
            ["Containers"] = collection.Containers.Count,
            ["Perks"] = collection.Perks.Count,
            ["Spells"] = collection.Spells.Count,
            ["Books"] = collection.Books.Count,
            ["Notes"] = collection.Notes.Count,
            ["Terminals"] = collection.Terminals.Count,
            ["EncounterZones"] = collection.EncounterZones.Count
        }.ToImmutableSortedDictionary();
    }

    [Fact]
    public void ForcingTheGameChangesWaterAndNothingElseCounted()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(samples.PcFinalEsm is null, "PC final FalloutNV.esm not available");

        var natural = Parse(samples.PcFinalEsm!, force: null);
        var forced = Parse(samples.PcFinalEsm!, force: BethesdaGame.FalloutNewVegas);

        // Parse builds its scan as the harness did before it set the game itself, so detection alone decides:
        // Unknown. That is what makes the natural parse the control. If detection ever resolves the game on its
        // own, this census is measuring nothing and must be revisited rather than quietly kept.
        Assert.Equal(BethesdaGame.Unknown, natural.Resolved);
        Assert.Equal(BethesdaGame.FalloutNewVegas, forced.Resolved);

        var before = Counts(natural.Collection);
        var after = Counts(forced.Collection);
        var moved = before.Keys
            .Where(key => before[key] != after[key])
            .Select(key => $"{key}: {before[key]} -> {after[key]}")
            .ToArray();

        Assert.True(moved.Length == 0,
            "Forcing the game changed record counts outside water, so the fix's blast radius is wider " +
            "than the water fields it targets: " + string.Join("; ", moved));

        var waterBefore = WaterRows(natural.Collection);
        var waterAfter = WaterRows(forced.Collection);
        Assert.Equal(waterBefore.Count, waterAfter.Count);

        var changed = waterBefore.Keys
            .Where(formId => waterBefore[formId] != waterAfter[formId])
            .ToArray();

        // What the game flag changes for water is its visual data, not which water a cell names. Every FO3/FNV
        // WATR visual-data case is game-gated, so the Unknown parse decodes none; New Vegas decodes all 78: 69
        // with a 196-byte DNAM, 8 with the legacy 186-byte DATA and LamplightWater with its 184-byte DNAM. None of
        // the 78 is lava, so an appearance needs visual data.
        var visualBefore = natural.Collection.Water.Count(static water => water.VisualProperties is not null);
        var visualAfter = forced.Collection.Water.Count(static water => water.VisualProperties is not null);
        var appearancesBefore = natural.Collection.Water.Count(
            static water => WaterAppearance.FromWaterRecord(water) is not null);
        var appearancesAfter = forced.Collection.Water.Count(
            static water => WaterAppearance.FromWaterRecord(water) is not null);

        var summary = new StringBuilder()
            .AppendLine($"cells {waterBefore.Count}, water selections changed {changed.Length}")
            .AppendLine($"collections compared {before.Count}, moved {moved.Length}")
            .AppendLine($"water records natural={before["Water"]} forced={after["Water"]}")
            .AppendLine($"cells with a water form id: natural="
                + waterBefore.Count(row => row.Value != "none")
                + " forced=" + waterAfter.Count(row => row.Value != "none"))
            .AppendLine($"waters with visual data: natural={visualBefore} forced={visualAfter}; "
                + $"appearances: natural={appearancesBefore} forced={appearancesAfter}");
        TestContext.Current.TestOutputHelper?.WriteLine(summary.ToString());

        // Recorded as the measured state: the two parses agree on every cell's water selection (no game gate sits
        // on CELL XCWT), and the water visual data is exactly what the game flag moves. Asserting both keeps either
        // from changing unnoticed.
        Assert.Empty(changed);
        Assert.Equal(0, visualBefore);
        Assert.Equal(78, visualAfter);
        Assert.Equal(0, appearancesBefore);
        Assert.Equal(78, appearancesAfter);

        // The older forms decode at the DNAM's offsets. Expected values are the stored bytes, equal to each
        // record's DNAM twin in the Xbox 360 master; a read four bytes off takes FogFar's or the neighboring
        // color's bytes. MegatonWaterPlantWater 00033D19 (legacy DATA) is the older-form water a cell cites
        // (00081D1F).
        var megaton = Assert.Single(forced.Collection.Water, static water => water.FormId == 0x00033D19);
        var megatonVisual = megaton.VisualProperties;
        Assert.NotNull(megatonVisual);
        Assert.Equal(0x0010131Bu, megatonVisual["ShallowColor"]);
        Assert.Equal(0x00070A0Au, megatonVisual["DeepColor"]);
        Assert.Equal(0x00212E25u, megatonVisual["ReflectionColor"]);
        Assert.Equal(275f, megatonVisual["FogFar"]);
        Assert.DoesNotContain("NoiseLayer1AmpScale", megatonVisual.Keys);
        Assert.Equal(ClassicWaterLoadRule.LegacyData186, megatonVisual[ClassicWaterLoadRule.FormKey]);
        // Drawn as TESWaterForm::Load leaves the legacy DATA: UV scales 100, amplitude scales 1.0, 0.5, 0.25.
        var megatonSurface = Assert.IsType<WaterAppearance>(WaterAppearance.FromWaterRecord(megaton)).Surface;
        Assert.Equal(100f, megatonSurface.Layer1.UvScale);
        Assert.Equal(1f, megatonSurface.Layer1.AmpScale);
        Assert.Equal(0.5f, megatonSurface.Layer2.AmpScale);
        Assert.Equal(0.25f, megatonSurface.Layer3.AmpScale);

        var lamplight = Assert.Single(forced.Collection.Water, static water => water.FormId == 0x0002E318);
        var lamplightVisual = lamplight.VisualProperties;
        Assert.NotNull(lamplightVisual);
        Assert.Equal(0x00001A0Au, lamplightVisual["ShallowColor"]);
        Assert.Equal(0x0007090Au, lamplightVisual["DeepColor"]);
        Assert.Equal(0x003B3B3Bu, lamplightVisual["ReflectionColor"]);
        Assert.Equal(768f, lamplightVisual["FogFar"]);
        Assert.DoesNotContain("NoiseLayer1AmpScale", lamplightVisual.Keys);
        Assert.Equal(ClassicWaterLoadRule.Dnam184, lamplightVisual[ClassicWaterLoadRule.FormKey]);
        // Drawn with its stored UV scales and the zero amplitudes its Xbox 360 twins store.
        var lamplightSurface = Assert.IsType<WaterAppearance>(WaterAppearance.FromWaterRecord(lamplight)).Surface;
        Assert.Equal(100f, lamplightSurface.Layer1.UvScale);
        Assert.Equal(0f, lamplightSurface.Layer1.AmpScale);
        Assert.Equal(0f, lamplightSurface.Layer3.AmpScale);
    }

    [Fact]
    public void EveryCellCitedWaterIdIsParsedAndTheHarnessDecodesTheNamedWaters()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(samples.PcFinalEsm is null, "PC final FalloutNV.esm not available");

        // WaterAppearance.FromWaterRecord returns null for a null record, and also for a record whose
        // VisualProperties carry no colors (unless it is lava). The two FnvWaterTypeRetailTests appearance failures
        // were the second kind: every water id a cell cites is a parsed record, but the harness parsed with Game
        // Unknown, and the 196-byte DNAM case is game-gated since 5b2843470, so those records carried no visual
        // data. This case pins both halves on the harness: the cited records parse, and the named waters now carry
        // their DNAM.
        var collection = PcFinalEsmPipelineCache.GetOrBuild(samples.PcFinalEsm!).Collection;
        var parsed = collection.Water.Select(static water => water.FormId).ToHashSet();

        var citedByCells = collection.Cells
            .Where(static cell => cell.WaterFormId is not null)
            .Select(static cell => cell.WaterFormId!.Value)
            .ToHashSet();
        var missing = citedByCells.Where(formId => !parsed.Contains(formId)).Order().ToArray();

        TestContext.Current.TestOutputHelper?.WriteLine(
            $"water records parsed {parsed.Count}; distinct water ids cited by cells {citedByCells.Count}; "
            + $"cited but not parsed {missing.Length}");
        foreach (var formId in missing.Take(12))
        {
            TestContext.Current.TestOutputHelper?.WriteLine($"  missing {formId:X8}");
        }

        TestContext.Current.TestOutputHelper?.WriteLine($"harness game: {collection.Game}");
        foreach (var (name, formId) in NamedWaters)
        {
            var water = collection.Water.Find(record => record.FormId == formId);
            TestContext.Current.TestOutputHelper?.WriteLine(
                $"  {name} {formId:X8} parsed: {water is not null}; "
                + $"visual data: {water?.VisualProperties is not null}");
        }

        // Measured on the retail master: 78 waters parsed, 22 distinct ids cited, none of them missing. A cited id
        // that never parsed would be a reader gap, which no game flag repairs.
        Assert.True(citedByCells.Count > 0, "No cell cites a water record at all.");
        Assert.Empty(missing);

        // The near miss is the harness before it resolved the game: all four parsed, none with visual data.
        foreach (var (name, formId) in NamedWaters)
        {
            var water = Assert.Single(collection.Water, record => record.FormId == formId);
            Assert.True(water.VisualProperties is not null,
                $"{name} {formId:X8} carries no decoded DNAM; the harness parsed with Game {collection.Game}.");
        }
    }

    [Fact]
    public void TheFileHeaderCarriesTes4EvenThoughTheScanFindsNoTes4Record()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(samples.PcFinalEsm is null, "PC final FalloutNV.esm not available");

        // Why detection alone cannot resolve the game for a scan built from EnumerateRecordsWithGrups: the bytes
        // say TES4, the scan does not, so RecordParserContext.DetectGameFromTes4 finds no TES4 record and returns
        // Unknown.
        var head = new byte[4];
        using (var stream = File.OpenRead(samples.PcFinalEsm!))
        {
            Assert.Equal(4, stream.Read(head, 0, 4));
        }

        Assert.Equal("TES4", Encoding.ASCII.GetString(head));

        var pipeline = PcFinalEsmPipelineCache.GetOrBuild(samples.PcFinalEsm);
        var scan = pipeline.ScanResult;
        Assert.DoesNotContain(scan.MainRecords, record => record.RecordType == "TES4");

        // So the harness resolves the game from the file bytes itself, as EsmFileAnalyzer does. The near miss is
        // the harness before it did: both of these were Unknown, and every FO3/FNV-gated branch of the parse was
        // skipped.
        Assert.Equal(BethesdaGame.FalloutNewVegas, scan.Game);
        Assert.Equal(BethesdaGame.FalloutNewVegas, pipeline.Collection.Game);
    }
}
