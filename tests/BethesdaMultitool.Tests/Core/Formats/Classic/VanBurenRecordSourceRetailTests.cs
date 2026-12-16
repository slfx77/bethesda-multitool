using System.Globalization;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.FileFormat;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.VanBuren;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) that the staged Van Buren prototype (2003-12-9) opens as an install and
///     synthesizes its records. Every count is pinned from the VB-OPEN measurement of 2026-11-29 (the package's
///     <c>tools/m11_pins.py</c> and <c>m14_test_literals.py</c>), the FormIDs as literals worked outside the code.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class VanBurenRecordSourceRetailTests
{
    private static string RequireRoot()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.VanBuren();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Van Buren"));
        return root;
    }

    private static async Task<IReadOnlyList<GenericEsmRecord>> LoadAsync()
    {
        var root = RequireRoot();
        using var result = await ClassicGameAnalyzer.LoadAsync(root, TestContext.Current.CancellationToken);
        Assert.Equal(BethesdaGame.VanBuren, result.Records.Game);
        return result.Records.GenericRecords;
    }

    private static GenericEsmRecord Named(IReadOnlyList<GenericEsmRecord> records, string editorId)
    {
        return Assert.Single(records, record => record.EditorId == editorId);
    }

    /// <summary>
    ///     The build is Van Buren, and its archives keep the archive route the Maps card opens them by: Maps.grp and
    ///     _CRT.grp are no classic data, where English.stf and the folder are.
    /// </summary>
    [Fact]
    public void TheBuildIsDetected_AndItsArchivesKeepTheirRoute()
    {
        var root = RequireRoot();

        Assert.Equal(BethesdaGame.VanBuren, ClassicGameLocator.DetectFromDirectory(root)?.Game);
        Assert.Equal(AnalysisFileType.ClassicGameData, FileTypeDetector.Detect(root));
        Assert.Equal(AnalysisFileType.ClassicGameData, FileTypeDetector.Detect(Path.Combine(root, "English.stf")));
        Assert.Equal(AnalysisFileType.Unknown, FileTypeDetector.Detect(Path.Combine(root, "data", "Maps.grp")));
        Assert.Equal(AnalysisFileType.Unknown, FileTypeDetector.Detect(Path.Combine(root, "data", "_CRT.grp")));
    }

    /// <summary>
    ///     All 285 templates walk (the eight groups' counts are the archives' entry counts), the 119 compiled scripts
    ///     of Scripts.grp become VSCR records (VB-SCRIPTS) and the 3,246 non-empty strings of 3,281 become VSTF
    ///     records; every FormID is distinct (0 hash collisions were measured, and the source throws on one), and so is
    ///     every EditorID (the four names that are both a conversation and an entity script keep their suffix).
    /// </summary>
    [Fact]
    public async Task EveryTemplateAndEveryNonEmptyString_BecomesARecord()
    {
        var records = await LoadAsync();

        var byType = records
            .GroupBy(record => record.RecordType)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
        Assert.Equal(
            new Dictionary<string, int>(StringComparer.Ordinal)
            {
                ["VAMO"] = 20,
                ["VARM"] = 22,
                ["VCON"] = 48,
                ["VCRT"] = 108,
                ["VDOR"] = 13,
                ["VITM"] = 5,
                ["VUSE"] = 18,
                ["VWEA"] = 51,
                ["VSCR"] = 119,
                ["VSTF"] = 3_246
            },
            byType);
        Assert.Equal(records.Count, records.Select(record => record.FormId).Distinct().Count());
        Assert.Equal(records.Count, records.Select(record => record.EditorId).Distinct(StringComparer.Ordinal).Count());

        // Counts above pin the members of each family. These codes are resource.rht +8, matched
        // independently to every EEN2 member in the prototype's eight group archives.
        foreach (var record in records.Where(record => record.RecordType is not ("VSTF" or "VSCR")))
        {
            var (meaning, code) = record.RecordType switch
            {
                "VAMO" => ("Ammunition template", "0x00000DAC"),
                "VARM" => ("Armor template", "0x000009C4"),
                "VCON" => ("Container template", "0x00000E10"),
                "VCRT" => ("Critter template", "0x00000578"),
                "VDOR" => ("Door template", "0x00000A28"),
                "VITM" => ("Item template", "0x00000708"),
                "VUSE" => ("_USE template", "0x00000A8C"),
                "VWEA" => ("Weapon template", "0x00000960"),
                _ => throw new InvalidDataException(record.RecordType)
            };
            ClassicRecordFieldLabelsTests.CheckField(BethesdaGame.VanBuren, record, "Resource Type", meaning, code);
        }

        // The scripts' type is the one F3.exe loads them by: 300 a conversation (NAME.dlg), 1200 an entity (NAME.amx).
        foreach (var record in records.Where(record => record.RecordType == VanBurenRecordSource.ScriptRecordType))
        {
            var (meaning, code) = (uint)record.Fields["ResourceType"]! == 300u
                ? ("Dialogue script", "0x0000012C")
                : ("Entity script", "0x000004B0");
            ClassicRecordFieldLabelsTests.CheckField(BethesdaGame.VanBuren, record, "Resource Type", meaning, code);
        }
    }

    /// <summary>
    ///     The 108 creatures' numbers, added up by a reader of our own in Python (VB-CHARACTERS, oracle/sums.py): the
    ///     attributes, each skill's count and total, the levels, the races with their genders and the items.
    /// </summary>
    [Fact]
    public async Task TheCreatures_StateTheirNumbers()
    {
        var creatures = (await LoadAsync()).Where(static record => record.RecordType == "VCRT").ToArray();

        Assert.Equal([420u, 459u, 428u, 369u, 385u, 449u, 407u], VanBurenCreatureNumbers.AttributeNames.Select(name =>
            (uint)creatures.Sum(record => (uint)record.Fields[name]!)));
        Assert.Equal([
            (26, 1_380, 6), (51, 2_630, 40), (18, 348, 17), (27, 405, 2), (7, 189, 5), (2, 32, 0), (0, 0, 0),
            (5, 161, 5), (50, 848, 48), (2, 36, 0), (0, 0, 0), (48, 830, 23), (0, 0, 0)
        ], VanBurenCreatureNumbers.SkillNames.Select(name =>
        {
            var texts = creatures.Select(record => record.Fields.GetValueOrDefault(name)).OfType<string>().ToArray();
            return (texts.Length, texts.Sum(static text => int.Parse(text[..text.IndexOf(' ')],
                CultureInfo.InvariantCulture)), texts.Count(static text => text.EndsWith("tag skill)",
                StringComparison.Ordinal)));
        }));
        Assert.Equal((127, 1_683, 7, 32), (creatures.Sum(static record => (int)(uint)record.Fields["Level"]!),
            creatures.Sum(static record => (int)(uint)record.Fields.GetValueOrDefault("Age", 0u)!),
            creatures.Count(static record => record.Fields.ContainsKey("Portrait")),
            creatures.Sum(static record => record.Fields.Keys.Count(static key =>
                key.StartsWith("Item", StringComparison.Ordinal)))));
        Assert.Equal(["3/5 1", "3/Male 3", "5/2 1", "5/5 22", "Human/Female 25", "Human/Male 56"], creatures
            .GroupBy(static record => $"{record.Fields["Race"]}/{record.Fields["Gender"]}", StringComparer.Ordinal)
            .Select(static group => $"{group.Key} {group.Count()}").Order(StringComparer.Ordinal));
    }

    /// <summary>The attributes and skills are named as the build's own table names them, in its order.</summary>
    [Fact]
    public void TheNumbers_AreNamedAsTheBuildNamesThem()
    {
        var strings = VanBurenRecordSource.ReadStringTable(RequireRoot())!.Strings;

        Assert.Equal(VanBurenCreatureNumbers.AttributeNames, Enumerable.Range(0, 7).Select(at => strings[50 + 2 * at]));
        Assert.Equal(VanBurenCreatureNumbers.SkillNames, Enumerable.Range(0, 13).Select(at => strings[82 + at]));
    }

    /// <summary>
    ///     ⚑ PROSE IS THE ORACLE for the one-based ids: 107 templates carry a name and each reads as the thing its
    ///     index name says. The first-aid kit is "First Aid Kit" (zero-based: "Security Kit"), the 9mm ammunition "9mm
    ///     FMJ" (zero-based: its own description), the critter Bobby "Bobby".
    /// </summary>
    [Fact]
    public async Task TemplatesAreNamedThroughTheStringTable_OneBased()
    {
        var records = await LoadAsync();
        var templates = records.Where(record => record.RecordType is not (VanBurenRecordSource.StringRecordType or
            VanBurenRecordSource.ScriptRecordType)).ToList();

        Assert.Equal(107, templates.Count(record => record.FullName is not null));

        var kit = Named(records, "KitsFirst_Aid_Kit");
        Assert.Equal(0x6307054Du, kit.FormId);
        Assert.Equal("First Aid Kit", kit.FullName);

        var ammo = Named(records, "Ammo9mm");
        Assert.Equal(0x63AFF89Eu, ammo.FormId);
        Assert.Equal("9mm FMJ", ammo.FullName);
        Assert.StartsWith("9mm FMJ ammunition.", (string?)ammo.Fields["Description"], StringComparison.Ordinal);

        var bobby = Named(records, "Critters00_TMBobby");
        Assert.Equal(0x63D84D74u, bobby.FormId);
        Assert.Equal("Bobby", bobby.FullName);
        Assert.Equal("You see a young man.", bobby.Fields["Description"]);
        Assert.Equal("HumMNor", bobby.Fields["Model"]);

        var weapon = Named(records, "Weapons9mm_Autoloader");
        Assert.Equal(0x63284841u, weapon.FormId);
        Assert.Equal("9mm Autoloader", weapon.FullName);
        Assert.Equal("Weapons9mm_Autoloader.WEA", weapon.Fields["Template"]);
        Assert.Equal("GD_WP_9mmAutoloader", weapon.Fields["Model"]);
        Assert.Equal("WP_9mmAutoloader_ACT.dds", weapon.Fields["SecondTexture"]);
        Assert.Equal("EEOV GENT GITM GIWP", weapon.Fields["Chunks"]);
        Assert.Equal(2400u, weapon.Fields["ResourceType"]);

        var box = Named(records, "DS_PropsVaultBox_Blue");
        Assert.Equal(0x6326D3CDu, box.FormId);
        Assert.Null(box.FullName);
        Assert.Equal("DS_Vault_Props{1}Box_blue", box.Fields["Model"]);
        Assert.Equal("EEOV GENT GOBJ GCON", box.Fields["Chunks"]);
    }

    /// <summary>
    ///     The strings keep the table's own one-based ids (the first, Bobby's name, the last) and its Windows-1252
    ///     text.
    /// </summary>
    [Fact]
    public async Task TheStrings_KeepTheTablesOwnIds()
    {
        var records = await LoadAsync();

        var first = Named(records, "STF_0001");
        var bobby = Named(records, "STF_0424");
        var last = Named(records, "STF_3281");

        Assert.Equal(0x64000001u, first.FormId);
        Assert.Equal("Single Player", first.Fields["Text"]);
        Assert.Equal(0x640001A8u, bobby.FormId);
        Assert.Equal("Bobby", bobby.Fields["Text"]);
        Assert.Equal(0x64000CD1u, last.FormId);
        Assert.Equal("KICK", last.Fields["Text"]);

        // ⚑ The table is Windows-1252: id 653's byte 0x96 is the en dash U+2013, which an ASCII read made '?'.
        var dash = Named(records, "STF_0653");
        Assert.Contains("questions \u2013 I know", (string?)dash.Fields["Text"], StringComparison.Ordinal);
    }
}
