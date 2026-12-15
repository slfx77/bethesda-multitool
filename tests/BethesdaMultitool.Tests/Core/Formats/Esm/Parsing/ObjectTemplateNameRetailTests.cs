using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

/// <summary>
///     Bucket-B pins for FO4-OBJECT-TEMPLATE-NAMES: a record of the retail masters is named by its own FULL, never by
///     one of its object templates' (the FULLs between OBTE and the STOP that closes it). Every expected value was
///     measured outside BMT by the package's read-only walkers (design/measure: obte_probe.py and shown_probe.py;
///     stage/piper_probe.py for Piper's Inventory), which resolve each FULL through the plugin's own .STRINGS table;
///     each pin notes what the reading before the fix showed (the record's last FULL). The named-record counts take an
///     empty text as no name, as the Records tree does.
///     <para>
///         Each fact loads its plugin alone through <see cref="RealAssetEsmCache.LoadAloneAsync" />, as
///         Fallout4ProfileRetailTests does; SeventySix.esm is never loaded (Fallout 76 is pinned on NW.esm).
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public class ObjectTemplateNameRetailTests
{
    // Fallout4.esm: (FormID, the record's own name or null). The reading before the fix in each comment.
    private static readonly (uint FormId, string? Name)[] Fallout4Pins =
    [
        (0x00004822, "10mm"), // "Random Epic": its own FULL, then 11 templates
        (0x0005DF2D, "10mm"), // "Basic Pistol": CompPiper10mm, Piper's pistol
        (0x00033FE0, "Machete"), // "Simple Epic"; one entry, "Kremvh's Tooth", is not editor-only
        (0x001B9AF4, null), // "Sniper Laser Rifle": six template names and none of its own
        (0x002492A8, ".44"), // unchanged: a run with no name in it
        (0x0011D3C3, "Combat Armor Chest Piece"), // "BoS Epic": 13 templates
        (0x00154AC2, "T-45 Chest Piece"), // "Standard, any lining": the last entries are unnamed
        (0x000A0768, null), // "Color8": 16 template names only
        (0x0024A401, "X-01e Torso"), // unchanged: every entry unnamed
        (0x001BC0E8, null), // unchanged: no FULL at all
        (0x00249AF7, "Legendary Protectron Guardian"), // unchanged: own FULL after the STOP (first FULL: "Default")
        (0x000E8E68, null), // "3 Arm: Standard": 27 template names only
        (0x00002F1E, "Piper") // unchanged: no template
    ];

    // NW.esm (Fallout 76), loaded alone, with its own nw_en tables.
    private static readonly (uint FormId, string? Name)[] NwPins =
    [
        (0x0010F0EC, "Tesla"), // "Random Epic"
        (0x0055C150, "Gauss Shotgun"), // "Default": its last entry is unnamed
        (0x0011E2C8, "Combat Armor Helmet"), // "Default"
        (0x00469D18, null) // "Standard Epic": three template names only
    ];

    // Piper's Inventory as the actor profile lists it: the CNTO FormID and the label, in stored order (look 126
    // 06-actor read "Basic Pistol" for the first).
    private static readonly string[] PiperInventory = ["0005DF2D=10mm", "000AF0E2=Road Leathers"];

    [Fact]
    public async Task Fallout4Esm_RecordsKeepTheirOwnNames()
    {
        var esm = RealAssetPaths.Masters.Fallout4();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(esm is not null, RealAssetPaths.SkipMessage("Fallout4.esm"));

        // Never disposed: RealAssetEsmCache owns the result.
        var result = await RealAssetEsmCache.LoadAloneAsync(esm, TestContext.Current.CancellationToken);
        var records = result.Records;
        Assert.Equal(BethesdaGame.Fallout4, records.Game);

        AssertNames(records, Fallout4Pins);

        // Records with a name, per type; the reading before the fix gives 226, 483, 1,590 and 329.
        Assert.Equal(222, Named(records, "WEAP"));
        Assert.Equal(472, Named(records, "ARMO"));
        Assert.Equal(1589, Named(records, "NPC_"));
        Assert.Equal(329, Named(records, "FURN"));

        // The links: Piper's Inventory labels the pistol by its own name; a record without one by its editor ID.
        var resolver = new FormIdResolver(records.FormIdToEditorId, records.FormIdToDisplayName);
        var piper = Assert.Single(records.GenericRecords, record => record.FormId == 0x00002F1E);
        // DecodedTree decodes on each read when a tree source is attached: read it once.
        var tree = piper.DecodedTree ?? throw new InvalidOperationException("CompanionPiper has no decoded tree.");
        var model = new NpcProfile().Build(piper.FormId, piper.EditorId, piper.FullName, tree, records.Game,
            resolver, records);
        var inventory = Assert.Single(model.Sections, section => section.Title == "Inventory");
        Assert.Equal(PiperInventory, inventory.Entries.SelectMany(entry => entry.Items ?? [])
            .Select(item => $"{item.LinkedFormId:X8}={item.Label}")
            .ToList());
        Assert.Equal("Protectron02RightArmLaserGun", resolver.GetBestNameWithRefChain(0x001B9AF4));
    }

    [Fact]
    public async Task Fallout76NwEsm_RecordsKeepTheirOwnNames()
    {
        var esm = RealAssetPaths.SteamGameFile("Fallout76", @"Data\NW.esm");
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(esm is not null, RealAssetPaths.SkipMessage("NW.esm"));

        // Steam updates the game, and with it the counts below: these are of the file of December 11, 2026.
        Assert.SkipUnless(new FileInfo(esm).Length == 28_614_294, "The installed NW.esm is not the one measured.");

        // Never disposed: RealAssetEsmCache owns the result.
        var result = await RealAssetEsmCache.LoadAloneAsync(esm, TestContext.Current.CancellationToken);
        var records = result.Records;
        Assert.True(records.Game == BethesdaGame.Fallout76,
            $"NW.esm loaded alone detected as {records.Game}; these pins assume Fallout 76 (its HEDR is 294.0).");

        AssertNames(records, NwPins);

        // The reading before the fix gives 1,940 (and 12: its 8 changed weapons stay named).
        Assert.Equal(1939, Named(records, "ARMO"));
        Assert.Equal(12, Named(records, "WEAP"));
    }

    private static void AssertNames(RecordCollection records, (uint FormId, string? Name)[] pins)
    {
        foreach (var (formId, name) in pins)
        {
            var matches = records.GenericRecords.Where(candidate => candidate.FormId == formId).ToList();
            Assert.True(matches.Count == 1, $"Expected one record 0x{formId:X8}; found {matches.Count}.");
            var record = matches[0];
            Assert.True(record.FullName == name,
                $"0x{formId:X8} {record.EditorId}: name '{record.FullName}', expected '{name ?? "(none)"}'.");
            var displayName = records.FormIdToDisplayName.GetValueOrDefault(formId);
            Assert.True(displayName == name,
                $"0x{formId:X8} {record.EditorId}: display name '{displayName}', expected '{name ?? "(none)"}'.");
        }
    }

    private static int Named(RecordCollection records, string recordType)
    {
        return records.GenericRecords.Count(record =>
            record.RecordType == recordType && !string.IsNullOrEmpty(record.FullName));
    }
}
