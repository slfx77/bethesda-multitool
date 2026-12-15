using System.Collections;
using System.Collections.ObjectModel;
using System.Reflection;
using System.Runtime.CompilerServices;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView;

/// <summary>
///     The Records tree shows every typed record list a load fills (EsmBrowserTreeBuilder's type table). Fallout 3 and
///     New Vegas read some types only as typed records, a memory dump only from its runtime structures: before this
///     package, 26 such lists (Caravan Money among them, reported by dialogue-claude on 2026-12-14) had no place in the
///     table, so their records showed nowhere. A list whose schema rows the load also holds keeps those rows where they
///     are (Other Records, by signature), so no record is listed twice.
/// </summary>
public sealed class RecordTreeTypedListsTests
{
    /// <summary>
    ///     The typed lists the tree leaves out on purpose, each with its reason. Every other list must show its
    ///     records.
    /// </summary>
    private static readonly Dictionary<string, string> LeftOut = new(StringComparer.Ordinal)
    {
        [nameof(RecordCollection.Cells)] = "World Objects lists base definitions; the World tab owns cells",
        [nameof(RecordCollection.Dialogues)] = "the Dialogue tab owns responses",
        [nameof(RecordCollection.DialogTopics)] = "the Dialogue tab owns topics (Skyrim's are listed, from the schema)",
        [nameof(RecordCollection.MapMarkers)] = "placed references, listed under Placed References by the scan",
        [nameof(RecordCollection.PlacedGrenades)] =
            "placed references; Placed References lists REFR, ACHR and ACRE only (open)",
        [nameof(RecordCollection.RuntimeScripts)] = "a dump's script runtime data, not records",
        [nameof(RecordCollection.GenericRecords)] = "the schema rows themselves, listed by signature",
        // Measured 2026-12-14 on Starfield.esm and SeventySix.esm: these loads keep the schema rows of every one of
        // these types, which Other Records lists by signature.
        [nameof(RecordCollection.WeatherSettings)] = "Starfield's schema rows",
        [nameof(RecordCollection.VolumetricLightingSettings)] = "Starfield's schema rows",
        [nameof(RecordCollection.Fallout76VolumetricLightingSettings)] = "Fallout 76's schema rows",
        [nameof(RecordCollection.CloudForms)] = "Starfield's schema rows",
        [nameof(RecordCollection.Atmospheres)] = "Starfield's schema rows",
        [nameof(RecordCollection.PlanetData)] = "Starfield's schema rows",
        [nameof(RecordCollection.StarData)] = "Starfield's schema rows",
        [nameof(RecordCollection.SunPresets)] = "Starfield's schema rows",
        [nameof(RecordCollection.Curves3D)] = "Starfield's schema rows",
        [nameof(RecordCollection.BendableSplines)] = "Fallout 4, Fallout 76 and Starfield schema rows"
    };

    /// <summary>The four survival stage groups: each type row's label and the signature its tooltip names.</summary>
    private static readonly (string Label, string Signature)[] StageGroups =
    [
        ("Radiation Stages", "RADS"), ("Dehydration Stages", "DEHY"), ("Hunger Stages", "HUNG"),
        ("Sleep Deprivation Stages", "SLPD")
    ];

    /// <summary>
    ///     A New Vegas load with one record in every typed list: each record is a row of the tree unless its list is
    ///     left out above, and a list left out shows none (a stale entry fails). Near miss (HEAD): 26 lists showed
    ///     nothing, Caravan Money, the four survival stages, Eyes, Hair, Head Parts and Voice Types among them.
    /// </summary>
    [Fact]
    public void EveryTypedList_ShowsItsRecords_UnlessLeftOutForAReason()
    {
        var (records, filled) = OneRecordPerList();
        var shown = RowData(EsmBrowserTreeBuilder.BuildTree(records));

        var missing = filled.Where(pair => !LeftOut.ContainsKey(pair.Key) && !shown.Contains(pair.Value))
            .Select(pair => pair.Key).Order(StringComparer.Ordinal).ToList();
        var stale = filled.Where(pair => LeftOut.ContainsKey(pair.Key) && shown.Contains(pair.Value))
            .Select(pair => pair.Key).Order(StringComparer.Ordinal).ToList();

        Assert.Empty(missing);
        Assert.Empty(stale);
        Assert.True(filled.Count >= 90, $"only {filled.Count} typed lists were filled");
    }

    /// <summary>
    ///     Caravan Money sits with the casino records under Misc Data, its row reads its editor ID, its type row names
    ///     CMNY, and the record panel's kind line reads "Caravan Money". Near misses: no Caravan Money row (HEAD), the
    ///     signature on the kind line.
    /// </summary>
    [Fact]
    public void CaravanMoney_SitsWithTheCasinoRecords_AndReadsItsKind()
    {
        var money = new CaravanMoneyRecord { FormId = 0x0010A2B5, EditorId = "CaravanMoneyNCR", Value = 1 };
        var records = new RecordCollection
        {
            Game = BethesdaGame.FalloutNewVegas,
            CaravanMoney = [money],
            CaravanCards = [new CaravanCardRecord { FormId = 0x0010A2B6, EditorId = "CaravanCardAce" }],
            GenericRecords =
            [
                new GenericEsmRecord { RecordType = "CHIP", FormId = 0x0010A2B7, EditorId = "ChipTops" },
                new GenericEsmRecord { RecordType = "DOBJ", FormId = 0x0010A2B8, EditorId = "DefaultObjectManager" }
            ]
        };

        var misc = Category(EsmBrowserTreeBuilder.BuildTree(records), "Misc Data");
        Assert.Equal(["Casino Chips", "Caravan Cards", "Caravan Money", "Default Objects"],
            misc.Children.Select(type => type.DisplayName));
        var moneyType = misc.Children.Single(type => type.DisplayName == "Caravan Money");
        Assert.Contains("CMNY", moneyType.TypeTooltip, StringComparison.Ordinal);
        EsmBrowserTreeBuilder.LoadRecordTypeChildren(moneyType);
        var row = Assert.Single(moneyType.Children);
        Assert.Equal("CaravanMoneyNCR", row.DisplayName);
        Assert.Same(money, row.DataObject);
        Assert.Equal("Caravan Money",
            RecordNamesGame.KindOf(EsmBrowserTreeBuilder.RecordSignatureOf(row.DataObject), records));
    }

    /// <summary>
    ///     The four survival stages share one record class; each type row still names its own signature. Near miss: the
    ///     tooltip read from the class, one signature for all four (or none).
    /// </summary>
    [Fact]
    public void SurvivalStages_NameTheirOwnSignatures()
    {
        var records = new RecordCollection
        {
            Game = BethesdaGame.FalloutNewVegas,
            RadiationStages = [Stage(0x01)],
            DehydrationStages = [Stage(0x02)],
            HungerStages = [Stage(0x03)],
            SleepDeprivationStages = [Stage(0x04)]
        };

        var gameData = Category(EsmBrowserTreeBuilder.BuildTree(records), "Game Data");
        var tips = gameData.Children.ToDictionary(type => type.DisplayName, type => type.TypeTooltip ?? "");
        foreach (var (label, signature) in StageGroups)
        {
            Assert.Contains(signature, tips[label], StringComparison.Ordinal);
            foreach (var other in StageGroups.Select(group => group.Signature).Where(other => other != signature))
            {
                Assert.DoesNotContain(other, tips[label], StringComparison.Ordinal);
            }
        }
    }

    /// <summary>
    ///     A survival stage's DATA holds its trigger threshold and its actor effect, a SPEL FormID (xEdit's
    ///     wbDefinitions; Rad1 in FalloutNV.esm stores 200 and 0x00032DEE): the panel links the effect. Near miss
    ///     (before this package): a "Modifier" row reading 208366, no link.
    /// </summary>
    [Fact]
    public void ASurvivalStage_LinksItsActorEffect()
    {
        var stage = new SurvivalStageRecord
        {
            FormId = 0x000335A2,
            EditorId = "Rad1",
            Threshold = 200,
            ActorEffectFormId = 0x00032DEE
        };
        var records = new RecordCollection { Game = BethesdaGame.FalloutNewVegas, RadiationStages = [stage] };

        var rows = EsmBrowserTreeBuilder.BuildProperties(stage, records, FormIdResolver.Empty);

        var effect = Assert.Single(rows, row => row.LinkedFormId == 0x00032DEE);
        Assert.Contains("Actor Effect", effect.Name, StringComparison.Ordinal);
        Assert.DoesNotContain(rows, row => row.Name.Contains("Modifier", StringComparison.Ordinal));
    }

    private static SurvivalStageRecord Stage(uint formId) => new() { FormId = formId, EditorId = $"Stage{formId}" };

    /// <summary>
    ///     A load that holds schema rows of a signature keeps them under Other Records and takes no typed group of it,
    ///     so the record is listed once (Oblivion, Skyrim, Fallout 4, Fallout 76 and Starfield read Eyes, Hair, Head
    ///     Parts and the rest that way). Near miss: the typed group added beside the schema rows, a record listed
    ///     twice.
    /// </summary>
    [Fact]
    public void SchemaRowsOfTheSignature_KeepTheirPlace_AndNoRecordIsListedTwice()
    {
        var records = new RecordCollection
        {
            Game = BethesdaGame.Skyrim,
            HeadParts = [new() { FormId = 0x0001F2B4, EditorId = "HumanEyesMale" }],
            GenericRecords =
            [
                new GenericEsmRecord { RecordType = "HDPT", FormId = 0x0001F2B4, EditorId = "HumanEyesMale" }
            ]
        };

        var tree = EsmBrowserTreeBuilder.BuildTree(records);
        var characters = tree.SingleOrDefault(category => category.DisplayName == "Characters");
        if (characters is not null)
        {
            EsmBrowserTreeBuilder.LoadCategoryChildren(characters);
            Assert.DoesNotContain(characters.Children, type => type.DisplayName == "Head Parts");
        }

        var other = Category(tree, "Other Records");
        var hdpt = Assert.Single(other.Children);
        Assert.Equal("HDPT", hdpt.DisplayName);
        Assert.Single(RowData(tree));
    }

    /// <summary>A collection with one record in every List&lt;T&gt; property, and that record by its name.</summary>
    private static (RecordCollection Records, Dictionary<string, object> Filled) OneRecordPerList()
    {
        var records = new RecordCollection { Game = BethesdaGame.FalloutNewVegas };
        var filled = new Dictionary<string, object>(StringComparer.Ordinal);
        uint formId = 0x00100000;
        foreach (var property in typeof(RecordCollection).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var type = property.PropertyType;
            if (!type.IsGenericType || type.GetGenericTypeDefinition() != typeof(List<>) || !property.CanWrite ||
                property.Name == nameof(RecordCollection.GenericRecords))
            {
                continue;
            }

            var element = type.GetGenericArguments()[0];
            var record = element.GetConstructor(Type.EmptyTypes) is not null
                ? Activator.CreateInstance(element)!
                : RuntimeHelpers.GetUninitializedObject(element);
            if (element.GetProperty("FormId") is { CanWrite: true } id && id.PropertyType == typeof(uint))
            {
                id.SetValue(record, ++formId);
            }

            var list = (IList)Activator.CreateInstance(type)!;
            list.Add(record);
            property.SetValue(records, list);
            filled[property.Name] = record;
        }

        return (records, filled);
    }

    /// <summary>Every record row's data, every category and type expanded.</summary>
    private static HashSet<object> RowData(ObservableCollection<EsmBrowserNode> tree)
    {
        var shown = new HashSet<object>(ReferenceEqualityComparer.Instance);
        foreach (var category in tree)
        {
            EsmBrowserTreeBuilder.LoadCategoryChildren(category);
            foreach (var type in category.Children)
            {
                EsmBrowserTreeBuilder.LoadRecordTypeChildren(type);
                foreach (var row in type.Children.Where(row => row.DataObject is not null))
                {
                    shown.Add(row.DataObject!);
                }
            }
        }

        return shown;
    }

    private static EsmBrowserNode Category(ObservableCollection<EsmBrowserNode> tree, string name)
    {
        var category = Assert.Single(tree, node => node.DisplayName == name);
        EsmBrowserTreeBuilder.LoadCategoryChildren(category);
        return category;
    }
}
