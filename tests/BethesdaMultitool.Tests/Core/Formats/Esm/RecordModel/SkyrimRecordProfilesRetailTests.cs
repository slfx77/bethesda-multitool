using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Localization;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.RecordModel;

/// <summary>
///     Bucket-B pins for Skyrim's WEAP, ARMO, NPC_, PACK, DIAL and GMST views (SK-VIEWS-2) on the original PC master,
///     the Xbox 360 master and Special Edition's. Every expected value was read from the masters outside BMT by the
///     package's bounded readers (TestOutput/matrix-plan-20261116/SK-VIEWS-2/tools: census.py walks the groups,
///     predict_digests.py writes one line per record from the stored bytes, pins.py and gmst_census.py the pinned
///     records and settings; measure/predicted-digests.txt and pins-*.txt hold their output). A digest is SHA-256 over
///     one line per record, FormID ascending, joined by "\n" (the line formats are <see cref="WeaponLine" /> and its
///     neighbours). The profile has to reproduce them through the real loader, decoder and resolver.
///     <para>
///         The digests are not an independent reading of the engine: predict_digests.py writes each line with the
///         package's own name tables (xEdit's, as SkyrimItemProfileFields and SkyrimTopicPackageFields hold them).
///         What they pin independently is the bytes: every type, skill, damage, value, rating, slot, flag, link and
///         inventory read at its offset and in its byte order in every record. The weapon digest is the same on all
///         three masters and the topic digest on the PC and Xbox 360 masters; the Xbox 360 armor, actor and package
///         digests differ from PC by content only (9 armors whose 8-byte PC BODT has no armor type, 13 inventories
///         and 1 package's interrupt flags, measured line by line).
///     </para>
///     <para>
///         Each fact runs only on the file whose SHA-256 the package measured: another file (a patched or modded
///         master) is skipped, not failed. A DIAL is built without the record set: its INFO list and response count
///         would scan every INFO once per topic.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class SkyrimRecordProfilesRetailTests
{
    private const string SteamMasterSha256 = "bc84992ac392672ae38dfa400307baef1e5c84d7c19aea3a7caf552916a5b6ed";
    private const string Xbox360MasterSha256 = "726e4e760dcddf9a7e2abe8d6a5c0460da6648e9f449cf6e471c7f4bd20777b5";
    private const string SpecialEditionMasterSha256 =
        "e198c3b85e5e48e0c92a6580d8f66e644256b68d812ee32b61735cf9b753df73";

    private const string WeaponDigest = "7d046edf719a4b25f2cde344e6ee97db32e380e398e90197cabeaf7ece8c66dd";
    private const string SteamArmorDigest = "02053d4cfca391c48c7e80fa504d926ec68c76edf7ca0d8c5110a9f0ddf82d25";
    private const string Xbox360ArmorDigest = "521b67bebbdfa701bf675cf7fc6b922d9e752ed1aea351206c3a983b5acd1e05";
    private const string SpecialEditionArmorDigest = "3f67421749e3f4fe3c2fd6dd3d091a5036f0667c8e43a61c27d05a278b584b52";
    private const string SteamNpcDigest = "1c6b2b21f596c6f51adfc452b4eaebaf9c28ee2215c40f7b22dcad1543c22b6f";
    private const string Xbox360NpcDigest = "901507beb8cdf74066f60f5ae1b84218d2325705403197fa25b57203e6737e27";
    private const string SteamPackageDigest = "d0d220c5c9fcf86ee34aac91b3f41b7cc130926a46b2572084b8203df9c507c4";
    private const string Xbox360PackageDigest = "2e4b64c115e1c92dfdbb360a1551036468df3a220136199c026ad908727e9d8b";
    private const string TopicDigest = "264e68ad1a7e0abded2ebfea84d0a39fa012c6bf9422c8df6e5632d5d1a5e80a";
    private const string SpecialEditionTopicDigest = "9704016717ffe40b636373e4b06c2099821102e07333fa1f77fd09570bac7759";

    private const uint FirinielsEnd = 0x00017059;
    private const uint IronSword = 0x00012EB7;
    private const uint IronHelmet = 0x00012E4D;
    private const uint Lydia = 0x000A2C8E;
    private const uint AlduinOrbit = 0x00017101;
    private const uint AttackCityHello = 0x00013A9E;

    [Fact]
    public async Task SkyrimEsm_RecordViewsReadSkyrimsOwnFields()
    {
        var records = await LoadAsync(RealAssetPaths.Masters.Skyrim(), SteamMasterSha256, "Skyrim.esm");

        var weapons = Build(records, new WeaponProfile(), withRecords: true);
        Assert.Equal(2484, weapons.Count);
        AssertDigest(WeaponDigest, weapons.Select(WeaponLine), "WEAP");
        // 2,393 weapons store a nonzero damage and 2,293 an enchantment; none shows a New Vegas row (before, every
        // weapon read Damage 0 with a clip size).
        Assert.Equal(2393, weapons.Count(w => Row(w.Model, "Damage") is { } damage && damage != "0"));
        Assert.Equal(2293, weapons.Count(w => Entry(w.Model, "Enchantment")?.LinkedFormId is not null));
        Assert.DoesNotContain(weapons, w => Entry(w.Model, "Clip Size") is not null);
        AssertModel(weapons, FirinielsEnd, model =>
        {
            Assert.Equal("Firiniel's End", Row(model, "Name"));
            AssertFirinielsEnd(model);
        });
        AssertModel(weapons, IronSword, model =>
        {
            Assert.Equal("Iron Sword", Row(model, "Name"));
            Assert.Equal("OneHandSword", Row(model, "Type"));
            Assert.Equal("One Handed", Row(model, "Skill"));
            Assert.Equal("7", Row(model, "Damage"));
            Assert.Equal("9.0", Row(model, "Weight"));
            Assert.Equal("25", Row(model, "Value"));
            Assert.Equal("1.00", Row(model, "Speed"));
            Assert.Equal("0.75", Row(model, "Stagger"));
            Assert.Equal("3", Row(model, "Critical Damage"));
            Assert.Equal("x0", Row(model, "Critical % Mult"));
            Assert.Equal(@"Weapons\Iron\LongSword.nif", Row(model, "Model"));
        });

        var armor = Build(records, new ArmorProfile(), withRecords: true);
        Assert.Equal(2762, armor.Count);
        AssertDigest(SteamArmorDigest, armor.Select(ArmorLine), "ARMO");
        Assert.Equal(2167, armor.Count(a => Entry(a.Model, "Enchantment")?.LinkedFormId is not null));
        Assert.DoesNotContain(armor, a => Entry(a.Model, "Damage Threshold") is not null);
        AssertModel(armor, IronHelmet, model =>
        {
            Assert.Equal("Iron Helmet", Row(model, "Name"));
            AssertIronHelmet(model);
        });

        var actors = Build(records, new NpcProfile(), withRecords: true);
        Assert.Equal(5118, actors.Count);
        AssertDigest(SteamNpcDigest, actors.Select(NpcLine), "NPC_");
        Assert.Equal(454, actors.Count(a => Entry(a.Model, "Level (encoded)") is not null));
        Assert.Equal(2657, actors.Count(a => Entry(a.Model, "Hair Color") is not null));
        AssertModel(actors, Lydia, model =>
        {
            Assert.Equal("Lydia", Row(model, "Name"));
            AssertLydia(model);
        });

        var packages = Build(records, new PackageProfile(), withRecords: false);
        Assert.Equal(5961, packages.Count);
        AssertDigest(SteamPackageDigest, packages.Select(PackageLine), "PACK");
        Assert.Equal(113, packages.Count(p => Entry(p.Model, "Combat Style") is not null));
        AssertModel(packages, AlduinOrbit, AssertAlduinOrbit);

        var topics = Build(records, new DialogTopicProfile(), withRecords: false);
        Assert.Equal(15037, topics.Count);
        AssertDigest(TopicDigest, topics.Select(TopicLine), "DIAL");
        Assert.Equal(19, topics.Count(t => Row(t.Model, "Do All Before Repeating") == "Yes"));
        AssertModel(topics, AttackCityHello, AssertAttackCityHello);

        // GMST: 1,583 settings, every DATA decoded; the 929 string settings read Skyrim_English.STRINGS (920 ids it
        // holds, 9 id 0, none missing). Near miss (HEAD): every one was "<4 bytes>".
        var settings = Settings(records);
        Assert.Equal(1583, settings.Count);
        Assert.DoesNotContain(settings.Values, data => data.IsRaw);
        var strings = settings.Values.Where(data => data.StringTable is not null).ToList();
        Assert.Equal(929, strings.Count);
        Assert.Equal(9, strings.Count(data => data.Value == string.Empty));
        Assert.DoesNotContain(strings, data => data.Value?.StartsWith(LStringFieldKinds.NotFoundText,
            StringComparison.Ordinal) == true);
        Assert.Equal("Ok", settings["sOk"].Value);
        Assert.Equal("Cancel", settings["sCancel"].Value);
        Assert.Equal("76", settings["fJumpHeightMin"].Value);
        Assert.Equal("141", settings["fCombatDistance"].Value);
        Assert.Equal("0", settings["bRegenNPCMagickaDuringCast"].Value);
    }

    [Fact]
    public async Task SkyrimXbox360Esm_ReadsTheSameRowsInItsByteOrder()
    {
        var records = await LoadAsync(RealAssetPaths.Consoles.SkyrimX360Master(), Xbox360MasterSha256,
            "The Skyrim Xbox 360 master");

        var weapons = Build(records, new WeaponProfile(), withRecords: true);
        Assert.Equal(2484, weapons.Count);
        // The PC master's digest: every raw EITM, EAMT and CRDT read big-endian, the DNAM flags little-endian.
        AssertDigest(WeaponDigest, weapons.Select(WeaponLine), "Xbox 360 WEAP");
        AssertModel(weapons, FirinielsEnd, AssertFirinielsEnd);

        var armor = Build(records, new ArmorProfile(), withRecords: true);
        Assert.Equal(2762, armor.Count);
        AssertDigest(Xbox360ArmorDigest, armor.Select(ArmorLine), "Xbox 360 ARMO");
        // The rating is a big-endian u16 at +0: read as the schema's s32, the 1,900 nonzero ones would be 65,536 times
        // too large.
        Assert.DoesNotContain(armor, a => decimal.Parse(Row(a.Model, "Armor Rating") ?? "0", NumberStyles.Number,
            CultureInfo.InvariantCulture) > 1000m);
        AssertModel(armor, IronHelmet, AssertIronHelmet);

        var actors = Build(records, new NpcProfile(), withRecords: true);
        AssertDigest(Xbox360NpcDigest, actors.Select(NpcLine), "Xbox 360 NPC_");
        AssertModel(actors, Lydia, AssertLydia);

        var packages = Build(records, new PackageProfile(), withRecords: false);
        AssertDigest(Xbox360PackageDigest, packages.Select(PackageLine), "Xbox 360 PACK");
        AssertModel(packages, AlduinOrbit, AssertAlduinOrbit);

        var topics = Build(records, new DialogTopicProfile(), withRecords: false);
        // The PC master's digest: SNAM is stored byte-reversed, a big-endian u32 equal to PC's little-endian one.
        AssertDigest(TopicDigest, topics.Select(TopicLine), "Xbox 360 DIAL");
        AssertModel(topics, AttackCityHello, AssertAttackCityHello);

        // The numeric settings decode big-endian (the string ones need the console's tables, not pinned here).
        var settings = Settings(records);
        Assert.Equal(654, settings.Count(pair => pair.Key[0] is 'f' or 'i' or 'b' && !pair.Value.IsRaw));
        Assert.Equal("76", settings["fJumpHeightMin"].Value);
        Assert.Equal("141", settings["fCombatDistance"].Value);
    }

    [Fact]
    public async Task SkyrimSpecialEditionEsm_ReadsBod2AndItsLongCrdt()
    {
        var records = await LoadAsync(
            RealAssetPaths.SteamGameFile("Skyrim Special Edition", Path.Combine("Data", "Skyrim.esm")),
            SpecialEditionMasterSha256, "The Skyrim Special Edition master");

        var weapons = Build(records, new WeaponProfile(), withRecords: true);
        AssertDigest(WeaponDigest, weapons.Select(WeaponLine), "Special Edition WEAP");
        // Every Special Edition CRDT (24 bytes) stores a nonzero word at +12 and no effect at +16: an Effect read at
        // the original's +12 would show 0x00000001 on all 2,484.
        Assert.Equal(2484, weapons.Count);
        Assert.DoesNotContain(weapons, w => Entry(w.Model, "Critical Effect") is not null);

        var armor = Build(records, new ArmorProfile(), withRecords: true);
        AssertDigest(SpecialEditionArmorDigest, armor.Select(ArmorLine), "Special Edition ARMO");
        // 2,752 armors store BOD2 (no general flags), 10 a BODT.
        Assert.Equal(10, armor.Count(a => Entry(a.Model, "General Flags") is not null));

        AssertDigest(SteamNpcDigest, Build(records, new NpcProfile(), withRecords: true).Select(NpcLine),
            "Special Edition NPC_");
        AssertDigest(SteamPackageDigest, Build(records, new PackageProfile(), withRecords: false).Select(PackageLine),
            "Special Edition PACK");
        // Its topics store other subtype numbers than the original's for the same codes (18 numbers carry two codes).
        AssertDigest(SpecialEditionTopicDigest,
            Build(records, new DialogTopicProfile(), withRecords: false).Select(TopicLine), "Special Edition DIAL");
    }

    private static void AssertFirinielsEnd(RecordDetailModel model)
    {
        Assert.Equal("Bow", Row(model, "Type"));
        Assert.Equal("Archery", Row(model, "Skill"));
        Assert.Equal("13", Row(model, "Damage"));
        Assert.Equal("0.69", Row(model, "Speed"));
        Assert.Equal("500.0", Row(model, "Range Min"));
        Assert.Equal("2000.0", Row(model, "Range Max"));
        Assert.Equal("12.0", Row(model, "Weight"));
        Assert.Equal("500", Row(model, "Value"));
        Assert.Equal("0x0040 (Don't Use 1st Person IS Anim (unused))", Row(model, "Flags"));
        Assert.Equal(0x00045D4Bu, Entry(model, "Enchantment")?.LinkedFormId);
        Assert.Equal("400", Row(model, "Enchantment Amount"));
        Assert.Equal(0x0001399Du, Entry(model, "Template")?.LinkedFormId);
    }

    private static void AssertIronHelmet(RecordDetailModel model)
    {
        Assert.Equal("15", Row(model, "Armor Rating"));
        Assert.Equal("1500", Entry(model, "Armor Rating")?.CodeText);
        Assert.Equal("Heavy Armor", Row(model, "Armor Type"));
        Assert.Equal("0x00001002 (31 - Hair, 42 - Circlet)", Row(model, "Biped Slots"));
        Assert.Equal("5.0", Row(model, "Weight"));
        Assert.Equal("60", Row(model, "Value"));
        Assert.Equal(3, Entry(model, "Armatures")?.Items?.Count);
        Assert.Equal(@"Armor\Iron\Male\HelmetGND.nif", Row(model, "Male World Model"));
    }

    private static void AssertLydia(RecordDetailModel model)
    {
        Assert.Equal("1000", Row(model, "Level (encoded)"));
        Assert.Equal("6", Row(model, "Minimum Level"));
        Assert.Equal("50", Row(model, "Maximum Level"));
        Assert.Null(Entry(model, "Level"));
        Assert.Equal(0x000A0434u, Entry(model, "Hair Color")?.LinkedFormId);
        var item = Assert.Single(Entry(model, "Inventory")!.Items!);
        Assert.Equal(0x00013989u, item.LinkedFormId);
        Assert.Equal("x1", item.Value);
    }

    private static void AssertAlduinOrbit(RecordDetailModel model)
    {
        Assert.Equal("Package", Row(model, "Type"));
        Assert.Equal("Combat", Row(model, "Interrupt Override"));
        Assert.Equal("Any", Row(model, "Hour"));
        Assert.Equal(0x0010FF35u, Entry(model, "Combat Style")?.LinkedFormId);
        Assert.Equal(0x00015B84u, Entry(model, "Package Template")?.LinkedFormId);
        Assert.Equal("4", Row(model, "Data Input Count"));
    }

    private static void AssertAttackCityHello(RecordDetailModel model)
    {
        Assert.Equal("Miscellaneous", Row(model, "Category"));
        Assert.Equal("73", Row(model, "Subtype"));
        Assert.Equal("HELO", Row(model, "Subtype Name"));
        Assert.Equal(0x0004F8BFu, Entry(model, "Quest")?.LinkedFormId);
    }

    // WEAP: FormID|Type|Skill|Damage|Value|Critical Damage|Enchantment|Enchantment Amount|Template|Flags.
    private static string WeaponLine((uint FormId, RecordDetailModel Model) weapon)
    {
        var model = weapon.Model;
        return string.Join("|", $"{weapon.FormId:X8}", Row(model, "Type"), Row(model, "Skill"),
            Row(model, "Damage"), Row(model, "Value"), Row(model, "Critical Damage"), LinkHex(model, "Enchantment"),
            Row(model, "Enchantment Amount"), LinkHex(model, "Template"), Row(model, "Flags"));
    }

    // ARMO: FormID|Armor Type|Armor Rating|Value|Biped Slots|General Flags|Enchantment|Template Armor|armatures.
    private static string ArmorLine((uint FormId, RecordDetailModel Model) armor)
    {
        var model = armor.Model;
        return string.Join("|", $"{armor.FormId:X8}", Row(model, "Armor Type"), Row(model, "Armor Rating"),
            Row(model, "Value"), Row(model, "Biped Slots"), Row(model, "General Flags"),
            LinkHex(model, "Enchantment"), LinkHex(model, "Template Armor"),
            (Entry(model, "Armatures")?.Items?.Count ?? 0).ToString(CultureInfo.InvariantCulture));
    }

    // NPC_: FormID|Level|Level (encoded)|Minimum Level|Maximum Level|Hair Color|inventory "{FormID:X8}x{count}" sorted.
    private static string NpcLine((uint FormId, RecordDetailModel Model) actor)
    {
        var model = actor.Model;
        var hair = Entry(model, "Hair Color")?.LinkedFormId is { } id ? $"{id:X8}" : string.Empty;
        var inventory = (Entry(model, "Inventory")?.Items ?? [])
            .Select(item => $"{item.LinkedFormId:X8}{item.Value}")
            .Order(StringComparer.Ordinal);
        return string.Join("|", $"{actor.FormId:X8}", Row(model, "Level"), Row(model, "Level (encoded)"),
            Row(model, "Minimum Level"), Row(model, "Maximum Level"), hair, string.Join(",", inventory));
    }

    // PACK: FormID|Type|General Flags|Interrupt Flags|Month|Day of Week|Hour|Minute|Duration|Owner Quest|Combat
    // Style|Package Template.
    private static string PackageLine((uint FormId, RecordDetailModel Model) package)
    {
        var model = package.Model;
        return string.Join("|", $"{package.FormId:X8}", Row(model, "Type"), Row(model, "General Flags"),
            Row(model, "Interrupt Flags"), Row(model, "Month"), Row(model, "Day of Week"), Row(model, "Hour"),
            Row(model, "Minute"), Row(model, "Duration (minutes)"), LinkHex(model, "Owner Quest"),
            LinkHex(model, "Combat Style"), LinkHex(model, "Package Template"));
    }

    // DIAL: FormID|Category|Subtype|Subtype Name|Do All Before Repeating|Info Count|Quest|Branch.
    private static string TopicLine((uint FormId, RecordDetailModel Model) topic)
    {
        var model = topic.Model;
        return string.Join("|", $"{topic.FormId:X8}", Row(model, "Category"), Row(model, "Subtype"),
            Row(model, "Subtype Name"), Row(model, "Do All Before Repeating"), Row(model, "Info Count"),
            LinkHex(model, "Quest"), LinkHex(model, "Branch"));
    }

    // A link's FormID in hex; a stored zero's "(none)"; no row, empty.
    private static string LinkHex(RecordDetailModel model, string label)
    {
        var entry = Entry(model, label);
        return entry?.LinkedFormId is { } formId ? $"{formId:X8}" : entry?.Value ?? string.Empty;
    }

    private static async Task<RecordCollection> LoadAsync(string? path, string sha256, string what)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage(what));
        Assert.SkipUnless(Sha256Of(path) == sha256, $"{path} is not the measured master (SHA-256 {sha256}).");

        // Never disposed: RealAssetEsmCache owns the result. The trees decode lazily through its open file.
        var result = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        Assert.Equal(BethesdaGame.Skyrim, result.Records.Game);
        return result.Records;
    }

    private static List<(uint FormId, RecordDetailModel Model)> Build(
        RecordCollection records, IRecordProfile profile, bool withRecords)
    {
        var resolver = new FormIdResolver(records.FormIdToEditorId, records.FormIdToDisplayName);
        var built = new List<(uint, RecordDetailModel)>();
        foreach (var record in records.GenericRecords.Where(r => r.RecordType == profile.RecordType)
                     .OrderBy(r => r.FormId))
        {
            // DecodedTree decodes on each read when a tree source is attached: read it once.
            if (record.DecodedTree is not { Count: > 0 } tree)
            {
                continue;
            }

            built.Add((record.FormId, profile.Build(record.FormId, record.EditorId, record.FullName, tree,
                records.Game, resolver, withRecords ? records : null)));
        }

        return built;
    }

    // Every GMST's decoded DATA node, by its EditorID.
    private static Dictionary<string, DecodedNode> Settings(RecordCollection records)
    {
        var settings = new Dictionary<string, DecodedNode>(StringComparer.Ordinal);
        foreach (var record in records.GenericRecords.Where(r => r.RecordType == "GMST"))
        {
            if (record.EditorId is { Length: > 0 } editorId && record.DecodedTree is { } tree &&
                tree.FirstOrDefault(node => node.Signature == "DATA") is { } data)
            {
                settings[editorId] = data;
            }
        }

        return settings;
    }

    private static void AssertModel(
        List<(uint FormId, RecordDetailModel Model)> built, uint formId, Action<RecordDetailModel> check)
    {
        var match = built.Where(b => b.FormId == formId).ToList();
        Assert.True(match.Count == 1, $"Expected one record 0x{formId:X8}; found {match.Count}.");
        check(match[0].Model);
    }

    private static string Sha256Of(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    private static void AssertDigest(string expected, IEnumerable<string> lines, string what)
    {
        var list = lines.ToList();
        var actual = Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(string.Join("\n", list))));
        Assert.True(expected == actual,
            $"{what} digest {actual} is not {expected}; first lines:\n{string.Join("\n", list.Take(5))}");
    }

    private static RecordDetailEntry? Entry(RecordDetailModel model, string label)
    {
        return model.Sections.SelectMany(section => section.Entries).SingleOrDefault(entry => entry.Label == label);
    }

    private static string? Row(RecordDetailModel model, string label)
    {
        return Entry(model, label)?.Value;
    }
}
