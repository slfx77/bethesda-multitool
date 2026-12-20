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
///     fields, the script records' <c>Sounds</c> field, and the creature noise fields of the placement, zone, sound
///     and script records. The binary files are LITTLE-endian (the N-Gage's ARM).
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
///         products.dat, StringTable.eng, entities.txt and the 21 <c>.ent</c> files that shares no code with BMT. The
///         creature noise numbers come from an independent census of the retail files (2026-12-03: its README,
///         placement notes and per-row tables); its 25 aggregate counts were re-derived by a second walk sharing no
///         code with BMT (25 of 25 agree).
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

    /// <summary>
    ///     Per creature slot field, the placements whose slot is the constructor's, set in Init, vacant (NULL.wav), a file
    ///     the install lacks, and a file it holds, from the census (1,541 placements each).
    /// </summary>
    private static readonly (string Field, int Initial, int Set, int Vacant, int Absent, int Found)[]
        CreatureSlotCounts =
        [
            ("AttackNoise", 116, 1425, 33, 0, 1508),
            ("DeathNoise", 115, 1426, 181, 0, 1360),
            ("HitNoise", 136, 1405, 221, 29, 1291)
        ];

    /// <summary>The outcomes no retail creature slot has: not read, past the list, outside the table, not requested, no list.</summary>
    private static readonly string[] AbsentSlotOutcomes =
        ["not read", "past the zone's list", "outside the game's", "requests only", "skips -1", "no sound list"];

    /// <summary>Six creature placements word for word (letter case ignored), located by zone and .ent row.</summary>
    private static readonly (string Zone, int Index, string NoiseScript, string Attack, string Death, string Hit)[]
        CreatureExamples =
        [
            ("broken1", 58, @"broken1\mob_spire_archer.s",
                "slot 1 (SetAttackNoise at line 18 in Init): barch_firebow.wav",
                "slot 0 (SetDeathNoise at line 19 in Init): barch_dies.wav",
                "slot 38 (SetIsHitNoise at line 20 in Init): sarch_ishit.wav"),
            ("lothcav", 350, @"lothna\fortifyingcrystal.s",
                "slot 3 (initial): bbraw_attack.wav",
                "slot 75 (SetDeathNoise at line 19 in Init): NULL.wav, so the zone's list fills nothing into the slot",
                "slot 11 (SetIsHitNoise at line 18 in Init): NULL.wav, so the zone's list fills nothing into the slot"),
            ("crypt1", 435,
                "none: 'null' fails the script rule (its character two before the end is not '.'), so the initial slots stay",
                "slot 3 (initial): NULL.wav, so the zone's list fills nothing into the slot",
                "slot 4 (initial): NULL.wav, so the zone's list fills nothing into the slot",
                "slot 5 (initial): NULL.wav, so the zone's list fills nothing into the slot"),
            ("crypt3", 0, @"monsters\umbra_keth.s",
                "slot 12 (SetAttackNoise at line 25 in Init): fg_attack.wav",
                "slot 31 (SetDeathNoise at line 26 in Init): mg_die.wav",
                "slot 14 (SetIsHitNoise at line 27 in Init): fg_ishit.wav"),
            ("glaciercrawl", 123, @"monsters\cavern_stinger.s",
                "slot 39 (SetAttackNoise at line 20 in Init): sr_attack.wav",
                "slot 40 (SetDeathNoise at line 21 in Init): sr_die.wav",
                @"slot 41 (SetIsHitNoise at line 22 in Init): Sounds\CreatureSound\sr_ishit.wav (no such file in the install)"),
            ("stouttp", 61, @"stouttp\egrienstout.s",
                "slot 3 (initial): bbraw_attack.wav",
                "slot 4 (initial): NULL.wav, so the zone's list fills nothing into the slot",
                "slot 5 (initial): NULL.wav, so the zone's list fills nothing into the slot")
        ];

    /// <summary>Slot 41's CreatureNoises: glaciercrawl's three hit groups, whose list names a file the install lacks.</summary>
    private static readonly string[] Slot41CreatureNoises =
    [
        @"hit in glaciercrawl: 13 placements, monsters\cavern_stinger.s line 22, file absent",
        @"hit in glaciercrawl: 12 placements, monsters\shadowray.s line 22, file absent",
        @"hit in glaciercrawl: 4 placements, monsters\snowray.s line 22, file absent"
    ];

    /// <summary>
    ///     The texts no retail Noises line holds: every call is a receiver-less, unconditional Init call with a 16-bit
    ///     integer slot its event's path requests.
    /// </summary>
    private static readonly string[] AbsentNoiseTexts =
        ["not evaluated", "not applied", "does not request", "death path skips"];

    /// <summary>Three scripts' Noises word for word (letter case ignored).</summary>
    private static readonly (string File, string Noises)[] ScriptNoiseExamples =
    [
        (@"broken1\mob_spire_archer.s",
            "line 18: SetAttackNoise(1): slot 1, barch_firebow.wav\n" +
            "line 19: SetDeathNoise(0): slot 0, barch_dies.wav\n" +
            "line 20: SetIsHitNoise(38): slot 38, sarch_ishit.wav"),
        (@"lothna\fortifyingcrystal.s",
            "line 16: SetIsHitNoise(75): slot 75, NULL.wav in every list; replaced at line 18\n" +
            "line 18: SetIsHitNoise(11): slot 11, NULL.wav in every list\n" +
            "line 19: SetDeathNoise(75): slot 75, NULL.wav in every list"),
        (@"monsters\rogurin.s",
            "line 19: SetAttackNoise(18000): slot 18000, outside the game's 256 slots (what the game does with it is not read)\n" +
            "line 20: SetDeathNoise(3): slot 3, bbraw_attack.wav\n" +
            "line 21: SetIsHitNoise(4): slot 4, NULL.wav in every list")
    ];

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
        var definitionsByFormId = definitions.ToDictionary(static d => d.FormId);
        var placements = Of(records, "SENT");
        Assert.Equal(8258, placements.Count);
        foreach (var placement in placements)
        {
            var definition = definitionsByFormId[Assert.IsType<uint>(placement.Fields["DefinitionRecord"])];
            Assert.Equal(placement.Fields["EntityId"], definition.Fields["Id"]);
        }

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
        var ambient = zones.ToDictionary(static pair => pair.Key,
            static pair => Assert.IsType<string>(pair.Value.Fields["InitAmbient"]), StringComparer.OrdinalIgnoreCase);
        Assert.Equal(19, ambient.Count(pair => pair.Value.StartsWith(MusicByZone[pair.Key] + " |", StringComparison.Ordinal)));
        Assert.Equal("NULL.wav (empty slot) | PlayAmbient(74, 100) | crypt3.s:19\nListed Ogg: battle3.ogg (slot 70)",
            ambient["crypt3"]);
        Assert.Equal("NULL.wav (empty slot) | PlayAmbient(78, 100) | drgnfld.s:6\nListed Ogg: explore2.ogg (slot 72)",
            ambient["drgnfld"]);
        Assert.Equal("battle2.ogg | PlayAmbient(69, 100) | ffarena.s:10", ambient["ffarena"]);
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

    /// <summary>
    ///     Every creature placement (a created row of entities.txt kind 2, 7 or 13; retail has no kind 13) carries its
    ///     script and its three final slots: 1,541 placements, two naming <c>null</c>, 250 scripts among the rest, the
    ///     census split of each event by source and outcome, none of the other outcomes, and six placements word for
    ///     word.
    /// </summary>
    [Fact]
    public void EveryCreaturePlacementHasItsSlots()
    {
        var records = Populate();
        var creatures = Of(records, "SENT").Where(static p => p.Fields.ContainsKey("NoiseScript")).ToList();

        Assert.Equal(1541, creatures.Count);
        Assert.Equal(1532, creatures.Count(static p => (int)p.Fields["EntityKind"]! == 2));
        Assert.Equal(9, creatures.Count(static p => (int)p.Fields["EntityKind"]! == 7));

        var scripts = creatures.Select(static p => (string)p.Fields["NoiseScript"]!).ToList();
        Assert.Equal(2, scripts.Count(static s => s.StartsWith("none:", StringComparison.Ordinal)));
        Assert.DoesNotContain(scripts, static s => s.Contains("not read by BMT's reader", StringComparison.Ordinal));
        var loaded = scripts.Where(static s => !s.StartsWith("none:", StringComparison.Ordinal)).ToList();
        Assert.Equal(250, loaded.Distinct(StringComparer.OrdinalIgnoreCase).Count());

        foreach (var (field, initial, set, vacant, absent, found) in CreatureSlotCounts)
        {
            var texts = creatures.Select(p => (string)p.Fields[field]!).ToList();
            Assert.Equal(initial, texts.Count(static t => t.Contains(" (initial): ", StringComparison.Ordinal)));
            Assert.Equal(set, texts.Count(static t => t.Contains(" in Init): ", StringComparison.Ordinal)));
            Assert.Equal(vacant, texts.Count(static t => t.Contains("): NULL.wav, so", StringComparison.Ordinal)));
            Assert.Equal(absent,
                texts.Count(static t => t.Contains(" (no such file in the install)", StringComparison.Ordinal)));
            foreach (var outcome in AbsentSlotOutcomes)
            {
                Assert.DoesNotContain(texts, t => t.Contains(outcome, StringComparison.Ordinal));
            }

            // A found slot's text ends with its list's file name, and the retail lists name only .wav and .ogg files;
            // a vacant text ends with "slot" and an absent one with "install)".
            Assert.Equal(found, texts.Count(static t =>
                t.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) ||
                t.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase)));
        }

        foreach (var (zone, index, noiseScript, attack, death, hit) in CreatureExamples)
        {
            var placement = creatures.Single(p =>
                string.Equals((string?)p.Fields["Zone"], zone, StringComparison.OrdinalIgnoreCase) &&
                (int)p.Fields["Index"]! == index);
            Assert.Equal(noiseScript, (string?)placement.Fields["NoiseScript"], ignoreCase: true);
            Assert.Equal(attack, (string?)placement.Fields["AttackNoise"], ignoreCase: true);
            Assert.Equal(death, (string?)placement.Fields["DeathNoise"], ignoreCase: true);
            Assert.Equal(hit, (string?)placement.Fields["HitNoise"], ignoreCase: true);
        }
    }

    /// <summary>
    ///     Each of the 21 zone records counts its creatures, every zone holding at least one (1,541 in all); broken1's
    ///     counts and summaries are exact, and glaciercrawl's hit summary names its 29 placements whose file the
    ///     install lacks.
    /// </summary>
    [Fact]
    public void ZoneRecordsSummarizeTheirCreatures()
    {
        var records = Populate();
        var zones = Of(records, "SZON").Where(static z => z.Fields.ContainsKey("Creatures")).ToList();

        Assert.Equal(21, zones.Count);
        Assert.Equal(21, zones.Count(static z => (int)z.Fields["Creatures"]! > 0));
        Assert.Equal(1541, zones.Sum(static z => (int)z.Fields["Creatures"]!));

        var broken1 = zones.Single(static z =>
            string.Equals((string?)z.Fields["Stem"], "broken1", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(74, broken1.Fields["Creatures"]);
        Assert.Equal("72 file found, 2 vacant (NULL.wav); 71 set in Init, 3 initial", broken1.Fields["AttackNoises"]);
        Assert.Equal("69 file found, 5 vacant (NULL.wav); 71 set in Init, 3 initial", broken1.Fields["DeathNoises"]);
        Assert.Equal("69 file found, 5 vacant (NULL.wav); 71 set in Init, 3 initial", broken1.Fields["HitNoises"]);

        var glaciercrawl = zones.Single(static z =>
            string.Equals((string?)z.Fields["Stem"], "glaciercrawl", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("29 file absent", (string)glaciercrawl.Fields["HitNoises"]!, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The sound records count each creature once per event whose slot its own zone list names a file for: 1,508
    ///     attack, 1,360 death and 1,320 hit placements (1,291 found and 29 absent); slot 41 is glaciercrawl's three
    ///     hit groups.
    /// </summary>
    [Fact]
    public void SoundRecordsCountTheirCreatures()
    {
        var records = Populate();
        var sounds = Of(records, "SSND");

        Assert.Equal(1508, sounds.Sum(static s => (int)s.Fields["AttackPlacements"]!));
        Assert.Equal(1360, sounds.Sum(static s => (int)s.Fields["DeathPlacements"]!));
        Assert.Equal(1320, sounds.Sum(static s => (int)s.Fields["HitPlacements"]!));

        var slot41 = sounds.Single(static s => (int)s.Fields["Slot"]! == 41);
        Assert.Equal(0, slot41.Fields["AttackPlacements"]);
        Assert.Equal(0, slot41.Fields["DeathPlacements"]);
        Assert.Equal(29, slot41.Fields["HitPlacements"]);
        Assert.Equal(Slot41CreatureNoises, ((string)slot41.Fields["CreatureNoises"]!).Split('\n'),
            StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     The 210 readable scripts that call a creature noise setter list their 589 calls (209 attack, 210 death, 170 hit): one
    ///     later call replaces an earlier one, one slot lies outside the 256, and no call is unevaluated, outside Init or
    ///     filtered by its event; three scripts word for word.
    /// </summary>
    [Fact]
    public void ScriptRecordsListEverySetter()
    {
        var records = Populate();
        var scripts = Of(records, "SSIM").Where(static s => s.Fields.ContainsKey("Noises")).ToList();
        var lines = scripts.SelectMany(static s => ((string)s.Fields["Noises"]!).Split('\n')).ToList();

        Assert.DoesNotContain(scripts, static script => string.Equals((string?)script.Fields["File"],
            @"raiders\blu_spider.s", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(210, scripts.Count);
        Assert.Equal(589, lines.Count);
        Assert.Equal(209, lines.Count(static line => line.Contains("SetAttackNoise(", StringComparison.Ordinal)));
        Assert.Equal(210, lines.Count(static line => line.Contains("SetDeathNoise(", StringComparison.Ordinal)));
        Assert.Equal(170, lines.Count(static line => line.Contains("SetIsHitNoise(", StringComparison.Ordinal)));
        Assert.Single(lines, static line => line.Contains("; replaced at line ", StringComparison.Ordinal));
        Assert.Single(lines, static line => line.Contains("outside the game's 256 slots", StringComparison.Ordinal));
        foreach (var text in AbsentNoiseTexts)
        {
            Assert.DoesNotContain(lines, line => line.Contains(text, StringComparison.Ordinal));
        }

        foreach (var (file, noises) in ScriptNoiseExamples)
        {
            var script = scripts.Single(s =>
                string.Equals((string?)s.Fields["File"], file, StringComparison.OrdinalIgnoreCase));
            Assert.Equal(noises, (string?)script.Fields["Noises"], ignoreCase: true);
        }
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
