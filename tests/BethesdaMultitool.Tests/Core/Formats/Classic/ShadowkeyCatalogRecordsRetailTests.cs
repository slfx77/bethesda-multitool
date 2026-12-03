using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the catalog families on the retail Shadowkey application directory:
///     <c>SDEF</c> (entities.txt), <c>SPRD</c> (products.dat) and <c>SSND</c> (the sound lists), the zone records' sound
///     fields and the script records' <c>Sounds</c> field. The binary files are LITTLE-endian (the N-Gage's ARM).
///     <para>
///         Where each pinned number comes from (none is computed by the code under test):
///         entities.txt rows, kinds and placeholders counted by reading the file (2026-12-02); the 22 sound lists read
///         row by row (2026-12-02: 102 rows each, 683 named, 49 slots; the 1,561 NULL.wav rows agree with the census
///         verification, TestOutput/format-census-20261202/mobile/verify-shadowkey.md lines 36-43); the 38 WAV and 6
///         Ogg files listed by name; the PlaySound calls found by a text search of the retail .s files less the five
///         behind <c>//</c> (121 matches, 116 calls in 105 files); the product type counts from
///         ShadowkeyPackRetailTests and the product-to-kind join from verify-shadowkey.md item 10 (lines 98-110);
///         placements by kind from the 2026-10-08 census recorded in ShadowkeyWorldRetailTests (lines 18-21). The
///         definitions no <c>.ent</c> row names (428, by kind), the <c>.ent</c> rows of ids 10 and 85, product 700's
///         values and place, and the (type, kind) cross-table were measured 2026-12-02 by an independent Python walk of
///         products.dat, StringTable.eng, entities.txt and the 21 <c>.ent</c> files that shares no code with BMT.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class ShadowkeyCatalogRecordsRetailTests
{
    /// <summary>entities.txt rows per kind, counted by reading the file (735 in all).</summary>
    private static readonly Dictionary<int, int> RowsByKind = new()
    {
        [1] = 130,
        [2] = 176,
        [3] = 52,
        [4] = 83,
        [5] = 31,
        [6] = 89,
        [7] = 9,
        [8] = 22,
        [9] = 58,
        [10] = 3,
        [11] = 60,
        [12] = 4,
        [14] = 7,
        [15] = 10,
        [16] = 1
    };

    /// <summary>.ent rows per entities.txt kind (the 2026-10-08 census; kinds absent here have none).</summary>
    private static readonly Dictionary<int, int> PlacementsByKind = new()
    {
        [1] = 5507,
        [2] = 1532,
        [3] = 30,
        [5] = 1,
        [7] = 9,
        [8] = 570,
        [10] = 39,
        [11] = 559,
        [12] = 11
    };

    /// <summary>entities.txt rows per kind that no .ent row names (428 in all; measured by the independent walk).</summary>
    private static readonly Dictionary<int, int> UnplacedByKind = new()
    {
        [1] = 35,
        [2] = 57,
        [3] = 43,
        [4] = 83,
        [5] = 30,
        [6] = 89,
        [7] = 0,
        [8] = 1,
        [9] = 58,
        [10] = 0,
        [11] = 13,
        [12] = 1,
        [14] = 7,
        [15] = 10,
        [16] = 1
    };

    /// <summary>Products per (product type, entities.txt kind of the row it sells), measured by the independent walk.</summary>
    private static readonly Dictionary<(int Type, int Kind), int> ProductsByTypeAndKind = new()
    {
        [(0, 3)] = 1,
        [(1, 4)] = 83,
        [(2, 5)] = 31,
        [(2, 14)] = 7,
        [(3, 6)] = 89,
        [(3, 15)] = 10,
        [(4, 9)] = 58
    };

    /// <summary>The 49 slots the lists name a file for, read from the lists.</summary>
    private static readonly int[] NamedSlots =
    [
        0, 1, 3, 6, 12, 14, 15, 16, 17, 18, 19, 20, 31, 38, 39, 40, 41, 45, 46, 47, 56, 57, 58, 59, 60, 62, 63, 66, 67,
        69, 70, 72, 73, 74, 79, 80, 81, 84, 87, 90, 91, 92, 93, 94, 95, 96, 99, 100, 101
    ];

    /// <summary>Each zone list's one Ogg, read from the lists.</summary>
    private static readonly Dictionary<string, string> MusicByZone = new(StringComparer.OrdinalIgnoreCase)
    {
        ["azra"] = "explore3.ogg",
        ["broken1"] = "battle2.ogg",
        ["broken2"] = "battle2.ogg",
        ["crypt1"] = "explore4.ogg",
        ["crypt2"] = "explore4.ogg",
        ["crypt3"] = "battle3.ogg",
        ["delfhide"] = "explore4.ogg",
        ["drgnfld"] = "explore2.ogg",
        ["dstar_e"] = "explore3.ogg",
        ["dstar_w"] = "explore3.ogg",
        ["erthcave"] = "explore2.ogg",
        ["fearfrst"] = "battle3.ogg",
        ["ffarena"] = "battle2.ogg",
        ["ghstpass"] = "explore2.ogg",
        ["glaciercrawl"] = "explore4.ogg",
        ["lakvan"] = "explore4.ogg",
        ["lothcav"] = "battle3.ogg",
        ["raiders"] = "battle2.ogg",
        ["snowline"] = "explore3.ogg",
        ["stouttp"] = "explore3.ogg",
        ["twilite"] = "explore4.ogg"
    };

    /// <summary>The PlaySound calls per slot whose slot a list names (104 calls), from the text search.</summary>
    private static readonly Dictionary<int, int> CallsBySlot = new()
    {
        [87] = 65,
        [63] = 22,
        [57] = 5,
        [62] = 5,
        [101] = 2,
        [66] = 2,
        [58] = 1,
        [84] = 1,
        [67] = 1
    };

    [Fact]
    public void EveryEntitiesRowIsADefinitionWithItsKindAndItsPlacements()
    {
        var records = Populate();
        var definitions = Of(records, "SDEF");

        Assert.Equal(735, definitions.Count);
        Assert.Equal(RowsByKind.OrderBy(static p => p.Key),
            definitions.GroupBy(static d => (int)d.Fields["Kind"]!).Select(static g => KeyValuePair.Create(g.Key, g.Count()))
                .OrderBy(static p => p.Key));
        Assert.Equal(210, definitions.Count(static d => (bool)d.Fields["IsPlaceholder"]!));
        Assert.All(definitions, static d => Assert.True(d.Fields.ContainsKey("KindName")));
        Assert.All(definitions, static d => Assert.True(d.Fields.ContainsKey("ModelFile")));

        // Every .ent row names an id the table holds (8,258 of 8,258), so the definitions account for all of them.
        Assert.Equal(8258, definitions.Sum(static d => (int)d.Fields["PlacementCount"]!));
        foreach (var kind in RowsByKind.Keys)
        {
            Assert.Equal(PlacementsByKind.GetValueOrDefault(kind),
                definitions.Where(d => (int)d.Fields["Kind"]! == kind).Sum(static d => (int)d.Fields["PlacementCount"]!));
        }

        // Bread: models.txt line 31 is slot 30, bag_dropped.bin; items\bread.s ships; products.dat lists id 700.
        var bread = definitions.Single(static d => d.EditorId == "Entity0700");
        Assert.Equal(0x790002BCu, bread.FormId);
        Assert.Equal("bag_dropped.bin", bread.Fields["ModelFile"]);
        Assert.Equal("consumable", bread.Fields["KindName"]);
        Assert.True((bool)bread.Fields["ScriptFound"]!);
        Assert.True((bool)bread.Fields["ProductListed"]!);

        // teleporter.s is named by row 41 and shipped nowhere (docs/formats/reference/shadowkey.md, the five rows).
        Assert.False((bool)definitions.Single(static d => d.EditorId == "Entity0041").Fields["ScriptFound"]!);

        // Id 1 is !EMPTY_CHEST, the 42 player-start rows; ids 10 and 85 as counted by the independent walk.
        Assert.Equal(42, definitions.Single(static d => d.EditorId == "Entity0001").Fields["PlacementCount"]);
        Assert.Equal(15, definitions.Single(static d => d.EditorId == "Entity0010").Fields["PlacementCount"]);
        Assert.Equal(4, definitions.Single(static d => d.EditorId == "Entity0085").Fields["PlacementCount"]);

        // 428 definitions no .ent row names and 307 placed; ZonesPlacing is written exactly for the placed ones.
        Assert.Equal(428, definitions.Count(static d => (int)d.Fields["PlacementCount"]! == 0));
        Assert.Equal(307, definitions.Count(static d => d.Fields.ContainsKey("ZonesPlacing")));
        Assert.All(definitions, static d =>
            Assert.Equal((int)d.Fields["PlacementCount"]! > 0, d.Fields.ContainsKey("ZonesPlacing")));
        foreach (var kind in RowsByKind.Keys)
        {
            Assert.Equal(UnplacedByKind[kind],
                definitions.Count(d => (int)d.Fields["Kind"]! == kind && (int)d.Fields["PlacementCount"]! == 0));
        }
    }

    [Fact]
    public void EveryProductIsJoinedToAnEntitiesRowOfItsTypesKinds()
    {
        var records = Populate();
        var products = Of(records, "SPRD");

        Assert.Equal(279, products.Count);
        Assert.Equal(1, products.Count(static p => (string?)p.Fields["TypeName"] == "key item"));
        Assert.Equal(83, products.Count(static p => (string?)p.Fields["TypeName"] == "weapon"));
        Assert.Equal(38, products.Count(static p => (string?)p.Fields["TypeName"] == "spell"));
        Assert.Equal(99, products.Count(static p => (string?)p.Fields["TypeName"] == "armor"));
        Assert.Equal(58, products.Count(static p => (string?)p.Fields["TypeName"] == "consumable"));

        Assert.All(products, static p => Assert.True((bool)p.Fields["EntityFound"]!));
        Assert.All(products, static p => Assert.True((bool)p.Fields["KindMatchesType"]!));
        Assert.Equal(83, products.Count(static p => (int)p.Fields["EntityKind"]! == 4));
        Assert.Equal(31, products.Count(static p => (int)p.Fields["EntityKind"]! == 5));
        Assert.Equal(7, products.Count(static p => (int)p.Fields["EntityKind"]! == 14));
        Assert.Equal(89, products.Count(static p => (int)p.Fields["EntityKind"]! == 6));
        Assert.Equal(10, products.Count(static p => (int)p.Fields["EntityKind"]! == 15));
        Assert.Equal(58, products.Count(static p => (int)p.Fields["EntityKind"]! == 9));
        Assert.Equal(1, products.Count(static p => (int)p.Fields["EntityKind"]! == 3));
        Assert.DoesNotContain(products, static p => (int)p.Fields["EntityKind"]! == 1);
        Assert.Equal(ProductsByTypeAndKind.OrderBy(static p => p.Key),
            products.GroupBy(static p => ((int)p.Fields["Type"]!, (int)p.Fields["EntityKind"]!))
                .Select(static g => KeyValuePair.Create(g.Key, g.Count()))
                .OrderBy(static p => p.Key));

        Assert.Equal(133, products.Count(static p => (string?)p.Fields["UsableBy"] == "all classes"));
        Assert.All(products.Where(static p => (string?)p.Fields["TypeName"] == "consumable"),
            static p => Assert.Equal(0, p.Fields["Rating"]));
        Assert.All(products, static p => Assert.True(p.Fields.ContainsKey("Name")));
        Assert.All(products, static p => Assert.False(string.IsNullOrEmpty(Assert.IsType<string>(p.Fields["Name"]))));

        // Product 700 is the 166th record (index 165) in file order: bread, named by string 1613.
        var bread = products[165];
        Assert.Equal("Product0700", bread.EditorId);
        Assert.Equal(0x7A0002BCu, bread.FormId);
        Assert.Equal(700, bread.Fields["Id"]);
        Assert.Equal(4, bread.Fields["Type"]);
        Assert.Equal("consumable", bread.Fields["TypeName"]);
        Assert.Equal(4L, bread.Fields["Cost"]);
        Assert.Equal(0, bread.Fields["Rating"]);
        Assert.Equal(0, bread.Fields["ArmorSlot"]);
        Assert.Equal(1613, bread.Fields["NameStringId"]);
        Assert.Equal("Bread", bread.Fields["Name"]);
        Assert.Equal(1615, bread.Fields["DescriptionStringId"]);
        Assert.Equal("all classes", bread.Fields["UsableBy"]);
        Assert.Equal(9, bread.Fields["EntityKind"]);
        Assert.Equal(@"items\bread.s", bread.Fields["EntityName"]);
        Assert.True((bool)bread.Fields["KindMatchesType"]!);

        // Every product's id is a definition the SDEF records mark as listed, and no other is.
        Assert.Equal(279, Of(records, "SDEF").Count(static d => (bool)d.Fields["ProductListed"]!));
    }

    [Fact]
    public void TheSoundListsBindFortyNineSlotsAndNameTheMissingFiles()
    {
        var root = RequireRoot();
        var records = Populate();
        var sounds = Of(records, "SSND");

        Assert.Equal(NamedSlots, sounds.Select(static s => (int)s.Fields["Slot"]!));
        Assert.DoesNotContain(sounds, static s => s.Fields.ContainsKey("OtherNames"));
        Assert.Equal([69, 70, 72, 73, 74], sounds.Where(static s => (bool)s.Fields["Music"]!)
            .Select(static s => (int)s.Fields["Slot"]!));

        // Six named WAVs are absent, and one row names a folder whose file sits at the root instead.
        Assert.Equal([41, 60, 90, 93, 94, 95, 96], sounds.Where(static s => !(bool)s.Fields["FileFound"]!)
            .Select(static s => (int)s.Fields["Slot"]!));
        var folder = sounds.Single(static s => s.Fields.ContainsKey("LeafAtRoot"));
        Assert.Equal(@"Sounds\CreatureSound\sr_ishit.wav", folder.Fields["File"]);
        Assert.True((bool)folder.Fields["LeafAtRoot"]!);
        Assert.Equal(2, folder.Fields["ListsNaming"]);
        Assert.Equal("glaciercrawl, lothcav", ((string)folder.Fields["Lists"]!).ToLowerInvariant());

        // The menu's two sounds are in all 22 lists; battle4.ogg ships and no list names it.
        Assert.Equal(22, sounds.Single(static s => (int)s.Fields["Slot"]! == 99).Fields["ListsNaming"]);
        Assert.Equal(22, sounds.Single(static s => (int)s.Fields["Slot"]! == 100).Fields["ListsNaming"]);
        Assert.True(File.Exists(Path.Combine(root, "battle4.ogg")));
        Assert.DoesNotContain(sounds, static s =>
            string.Equals((string?)s.Fields["File"], "battle4.ogg", StringComparison.OrdinalIgnoreCase));

        // Per zone: one Ogg each, 680 named rows in all (683 with the menu's 3).
        var zones = Of(records, "SZON").ToDictionary(static z => (string)z.Fields["Stem"]!,
            StringComparer.OrdinalIgnoreCase);
        Assert.Equal(21, zones.Count);
        Assert.All(MusicByZone, pair => Assert.Equal(pair.Value, zones[pair.Key].Fields["Music"]));
        Assert.Equal(680, zones.Values.Sum(static z => (int)z.Fields["SoundSlotsNamed"]!));
        Assert.Equal(41, zones["lothcav"].Fields["SoundSlotsNamed"]);
        Assert.Equal(27, zones["crypt2"].Fields["SoundSlotsNamed"]);
        Assert.Equal(23, zones["dstar_w"].Fields["SoundSlotsNamed"]);
        Assert.Equal(39, zones["lakvan"].Fields["SoundSlotsNamed"]);
        Assert.Equal("60 coins_clinking.wav", zones["crypt2"].Fields["SoundsAbsent"]);
        Assert.Equal(
            @"41 Sounds\CreatureSound\sr_ishit.wav, 60 coins_clinking.wav, 90 pl_female_die.wav, 93 pl_male_die.wav, " +
            "94 pl_run.wav, 95 pl_walk.wav, 96 pl_walk_wading.wav",
            zones["glaciercrawl"].Fields["SoundsAbsent"]);
    }

    [Fact]
    public void EveryPlaySoundCallNamesWhatTheListsHoldForItsSlot()
    {
        var records = Populate();
        var scripts = Of(records, "SSIM").Where(static s => s.Fields.ContainsKey("Sounds")).ToList();
        var lines = scripts.SelectMany(static s => ((string)s.Fields["Sounds"]!).Split('\n')).ToList();

        Assert.Equal(105, scripts.Count);
        Assert.Equal(116, lines.Count);

        // 104 calls name a slot some list names; 12 (83 ten times, 65 and 85 once) a slot every list leaves empty.
        var sounds = Of(records, "SSND");
        Assert.Equal(104, sounds.Sum(static s => (int)s.Fields["PlaySoundCalls"]!));
        foreach (var (slot, calls) in CallsBySlot)
        {
            Assert.Equal(calls, sounds.Single(s => (int)s.Fields["Slot"]! == slot).Fields["PlaySoundCalls"]);
        }

        Assert.Equal(12, lines.Count(static line => line.EndsWith("NULL.wav in every list", StringComparison.Ordinal)));
        Assert.Equal(10, lines.Count(static line =>
            line.EndsWith("PlaySound(83): slot 83, NULL.wav in every list", StringComparison.Ordinal)));
        Assert.DoesNotContain(lines, static line => line.Contains("no integer slot", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, static line => line.Contains("past every list", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, static line => line.Contains("no such file", StringComparison.Ordinal));

        var bread = Of(records, "SSIM").Single(static s => (string?)s.Fields["File"] == @"items\bread.s");
        var breadLine = Assert.Single(((string)bread.Fields["Sounds"]!).Split('\n'));
        Assert.StartsWith("line ", breadLine, StringComparison.Ordinal);
        Assert.EndsWith(": GetOwner().PlaySound(87): slot 87, pl_cast_powerup.wav", breadLine, StringComparison.Ordinal);

        var steam = Of(records, "SSIM").Single(static s => (string?)s.Fields["File"] == @"twilite\steamsound.s");
        Assert.EndsWith(": PlaySound(65, 75, 1, 255): slot 65, NULL.wav in every list",
            (string)steam.Fields["Sounds"]!, StringComparison.Ordinal);
    }

    private static string RequireRoot()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.ShadowkeyRoot();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Shadowkey (N-Gage) application directory"));
        Assert.SkipWhen(
            !File.Exists(Path.Combine(root, "azra.zon")),
            RealAssetPaths.SkipMessage("Shadowkey zone files"));
        return root;
    }

    private static List<GenericEsmRecord> Populate()
    {
        var root = RequireRoot();
        var records = new RecordCollection();
        using var install = new LooseFileSystem(root);
        ShadowkeyRecordSource.Populate(install, records, TestContext.Current.CancellationToken);
        return records.GenericRecords;
    }

    private static List<GenericEsmRecord> Of(IEnumerable<GenericEsmRecord> records, string recordType)
    {
        return records.Where(r => r.RecordType == recordType).ToList();
    }
}
