using System.Globalization;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Oblivion mobile definition block records of
///     <see cref="OblivionMobileRecordSource" /> on the three J2ME builds (2006-7-14, China 2007-9-20, China 2007-9-10),
///     each from its JAR. The builds are fixed files, so every count is exact.
///     <para>
///         Sources of the pinned numbers, each named beside its assertion: the block census the committed
///         <c>OblivionMobileScriptRetailTests</c> and <c>OblivionMobileChinaScriptRetailTests</c> pin (20, 41, 10, 36, 8,
///         248, 13, 9, 13, 172 blocks of kinds 0, 1, 2, 4, 5, 6, 7, 8, 9, 10; 23 and 14 for kinds 0 and 7 in 2007-9-10);
///         <c>TestOutput/mobile-20261111/OM-BLOCKS/measure/measure-out.txt</c> and <c>measure2-out.txt</c> (the main
///         session's bounded decoder of the unpacked builds, 2026-11-16); and
///         <c>TestOutput/mobile-20261111/OBL-MARKERS/design/measure/census/blocks9.txt</c> (an independent census of the
///         kind-9 blocks). No number here comes from the code under test.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionMobileBlockRecordRetailTests
{
    private const string English = "2006-7-14";

    /// <summary>The block record types and their counts that do not differ between the builds (the census above).</summary>
    private static readonly (string Type, int Count)[] SharedCounts =
    [
        (OblivionMobileRecordSource.ArmorRecordType, 41),
        (OblivionMobileRecordSource.PotionRecordType, 10),
        (OblivionMobileRecordSource.WeaponRecordType, 36),
        (OblivionMobileRecordSource.PlayerClassRecordType, 8),
        (OblivionMobileRecordSource.PickupRecordType, 248),
        (OblivionMobileRecordSource.SpellRecordType, 9),
        (OblivionMobileRecordSource.LevelGeneratorRecordType, 13),
        (OblivionMobileRecordSource.LootDropRecordType, 172)
    ];

    /// <summary>The block kind of each record type.</summary>
    private static readonly Dictionary<string, OblivionMobileBlockKind> KindOf = new(StringComparer.Ordinal)
    {
        [OblivionMobileRecordSource.ArmorRecordType] = OblivionMobileBlockKind.Armor,
        [OblivionMobileRecordSource.PotionRecordType] = OblivionMobileBlockKind.Potion,
        [OblivionMobileRecordSource.WeaponRecordType] = OblivionMobileBlockKind.Weapon,
        [OblivionMobileRecordSource.PlayerClassRecordType] = OblivionMobileBlockKind.PlayerClass,
        [OblivionMobileRecordSource.PickupRecordType] = OblivionMobileBlockKind.Pickup,
        [OblivionMobileRecordSource.ShopStockRecordType] = OblivionMobileBlockKind.ShopStock,
        [OblivionMobileRecordSource.SpellRecordType] = OblivionMobileBlockKind.Spell,
        [OblivionMobileRecordSource.LevelGeneratorRecordType] = OblivionMobileBlockKind.LevelGenerator,
        [OblivionMobileRecordSource.LootDropRecordType] = OblivionMobileBlockKind.LootDrop
    };

    /// <summary>The derived field keys of each record type (the design's section 2.2).</summary>
    private static readonly Dictionary<string, string[]> DerivedKeys = new(StringComparer.Ordinal)
    {
        [OblivionMobileRecordSource.ArmorRecordType] = [],
        [OblivionMobileRecordSource.PotionRecordType] = ["Use"],
        [OblivionMobileRecordSource.WeaponRecordType] = [],
        [OblivionMobileRecordSource.PlayerClassRecordType] = ["CharacterSheetName"],
        [OblivionMobileRecordSource.PickupRecordType] = ["Gives"],
        [OblivionMobileRecordSource.ShopStockRecordType] = ["PairCount", "CategoryItem"],
        [OblivionMobileRecordSource.SpellRecordType] = ["Ranks"],
        [OblivionMobileRecordSource.LevelGeneratorRecordType] = [],
        [OblivionMobileRecordSource.LootDropRecordType] = ["Reached"]
    };

    /// <summary>The keys every block record carries, and the one a medium label adds.</summary>
    private static readonly string[] CommonKeys = ["Script", "Offset", "Length", "Kind", "AuditConfidence"];

    /// <summary>The marks no retail block carries (measure-out.txt 23-30 and 85-88, 111-118 and 173-176, 199-206 and 262-265).</summary>
    private static readonly string[] AbsentMarks =
        ["LoadError", "StringLoadError", "ShopStockLoadError", "RewrittenBy", "RepeatedKeys", "ReplacesShopList"];

    /// <summary>The scripts whose shop list holds 52 bytes, 26 pairs (measure-out.txt 51-53, 139-141, 228-230).</summary>
    private static readonly string[] LongShopLists = ["l10_10_cr.scr", "l11_11_cr.scr", "l12_12.scr"];

    /// <summary>The kind-9 key-20 lists, the same in the three builds (measure-out.txt 31-38, 119-126, 207-214).</summary>
    private static readonly Dictionary<string, int[]> LevelLists = new(StringComparer.Ordinal)
    {
        ["l01_1"] = [1, 2],
        ["l01_1b"] = [1, 2],
        ["l01_1c"] = [1, 2],
        ["l01_1r"] = [1, 2],
        ["l04_4r"] = [1, 2, 1, 2],
        ["l06_a"] = [1, 2, 3, 4, 3, 4],
        ["l06_b"] = [1, 2, 3, 4, 3, 4]
    };

    /// <summary>The 13 generators, by EditorID (blocks9.txt: 4 scripts of one row, 3 of three rows).</summary>
    private static readonly string[] Generators =
    [
        "l01_1_LevelGenerator01", "l01_1b_LevelGenerator01", "l01_1c_LevelGenerator01", "l01_1r_LevelGenerator01",
        "l04_4r_LevelGenerator01", "l04_4r_LevelGenerator02", "l04_4r_LevelGenerator03",
        "l06_a_LevelGenerator01", "l06_a_LevelGenerator02", "l06_a_LevelGenerator03",
        "l06_b_LevelGenerator01", "l06_b_LevelGenerator02", "l06_b_LevelGenerator03"
    ];

    /// <summary>
    ///     Every block but kind 0 is one record: the shared counts, 13 or 14 shop lists, 550, 550 and 551 block records
    ///     (measure-out.txt 3, 91 and 179: identities 550, 550, 551) and 1,261, 1,261 and 1,307 records (636 and 678 before,
    ///     plus the blocks and the 75, 75 and 78 conversation records of
    ///     TestOutput/mobile-20261111/OM-DIALOGUE/measure/measure-out-3.txt lines 133, 210 and 287), every block FormID in
    ///     0x4E with index bit 22 set and bit 23 clear. Near misses: a record for a
    ///     kind-0 block (570 and 574); a dropped block; a FormID outside 0x4E400000..0x4E7FFFFF.
    /// </summary>
    [Theory]
    [InlineData(English, 13, 550, 1261)]
    [InlineData("2007-9-20", 13, 550, 1261)]
    [InlineData("2007-9-10", 14, 551, 1307)]
    public void EveryBlockButKind0_IsOneRecord(string build, int shopLists, int blockRecords, int allRecords)
    {
        var records = Populate(build);

        foreach (var (type, count) in SharedCounts)
        {
            Assert.Equal(count, OfType(records, type).Count);
        }

        Assert.Equal(shopLists, OfType(records, OblivionMobileRecordSource.ShopStockRecordType).Count);
        var blocks = Blocks(records);
        Assert.Equal(blockRecords, blocks.Count);
        Assert.Equal(allRecords, records.GenericRecords.Count);
        Assert.All(blocks, static record => Assert.InRange(record.FormId, 0x4E400000u, 0x4E7FFFFFu));
    }

    /// <summary>
    ///     D11: no two records share a FormID (measure-out.txt 4, 92 and 180: no two identities share a 22-bit hash). This
    ///     is a check, not a falsifier: a narrower hash would very likely pass it too. What discriminates is the identity's
    ///     row and ordinal: the three scripts with three generators each give three records with three EditorIDs and three
    ///     FormIDs (an identity that dropped the row would make Populate throw).
    /// </summary>
    [Theory]
    [InlineData(English)]
    [InlineData("2007-9-20")]
    [InlineData("2007-9-10")]
    public void BlockFormIds_DoNotCollide(string build)
    {
        var records = Populate(build);

        var ids = records.GenericRecords.Select(static record => record.FormId).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());

        var generators = OfType(records, OblivionMobileRecordSource.LevelGeneratorRecordType)
            .ToDictionary(static record => record.EditorId!, StringComparer.Ordinal);
        Assert.Equal(Generators.Length, generators.Count);
        foreach (var stem in new[] { "l04_4r", "l06_a", "l06_b" })
        {
            var three = Generators.Where(name => name.StartsWith(stem + "_", StringComparison.Ordinal))
                .Select(name => generators[name].FormId)
                .Distinct()
                .Count();
            Assert.Equal(3, three);
        }
    }

    /// <summary>
    ///     Every key of every block record is a common key, a derived key of its type or a field key of the audited schema
    ///     for its kind; every <c>KeyN</c> is a key no build reads; no record carries a mark (no retail block repeats a key,
    ///     rewrites a row, holds a long string, a row outside its table or a second shop list; measure-out.txt 23-30, 85-88,
    ///     111-118, 173-176, 199-206, 262-265) and none names no row (measure2-out.txt 1-3). Near miss: a key typed by hand
    ///     that the schema does not hold.
    /// </summary>
    [Theory]
    [InlineData(English)]
    [InlineData("2007-9-20")]
    [InlineData("2007-9-10")]
    public void FieldKeys_AreTheSchemasKeys(string build)
    {
        var records = Populate(build);

        foreach (var record in Blocks(records))
        {
            var kind = KindOf[record.RecordType];
            foreach (var key in record.Fields.Keys)
            {
                var schema = OblivionMobileBlockSchema.Keys.FirstOrDefault(entry => entry.Kind == kind && entry.FieldKey == key);
                var allowed = CommonKeys.Contains(key, StringComparer.Ordinal)
                              || DerivedKeys[record.RecordType].Contains(key, StringComparer.Ordinal)
                              || schema is not null;
                Assert.True(allowed, $"{record.EditorId}: field '{key}' is not a key of kind {kind}.");
                if (key.StartsWith("Key", StringComparison.Ordinal))
                {
                    Assert.Equal(OblivionMobileKeyConfidence.NotRead, schema?.Confidence);
                }
            }

            Assert.DoesNotContain(AbsentMarks, mark => record.Fields.ContainsKey(mark));
            Assert.DoesNotContain(record.Fields.Values, static value =>
                value is string text && text.StartsWith("0 (the block names no row", StringComparison.Ordinal));
        }
    }

    /// <summary>
    ///     Kinds 1, 2, 4, 5 and 8 live in startup.scr alone (measure-out.txt 13-22, 101-110, 189-198). Near miss: a level
    ///     script's item table read as startup's.
    /// </summary>
    [Theory]
    [InlineData(English)]
    [InlineData("2007-9-20")]
    [InlineData("2007-9-10")]
    public void ItemTables_AreStartupOnly(string build)
    {
        var records = Populate(build);

        foreach (var type in new[]
                 {
                     OblivionMobileRecordSource.ArmorRecordType, OblivionMobileRecordSource.PotionRecordType,
                     OblivionMobileRecordSource.WeaponRecordType, OblivionMobileRecordSource.PlayerClassRecordType,
                     OblivionMobileRecordSource.SpellRecordType
                 })
        {
            var ofType = OfType(records, type);
            Assert.NotEmpty(ofType);
            Assert.All(ofType, static record => Assert.Equal("startup.scr", Field<string>(record, "Script")));
        }
    }

    /// <summary>
    ///     The script-wide pickup lists: seven OMSC records carry one, in the measured order (measure-out.txt 31-38, 119-126,
    ///     207-214), and no other script does. Near miss: a per-block list (l04_4r would read 1, 2 twice as two lists, and
    ///     its OMSC field would hold one of them).
    /// </summary>
    [Theory]
    [InlineData(English)]
    [InlineData("2007-9-20")]
    [InlineData("2007-9-10")]
    public void ScriptPickupLists_AreScriptWide(string build)
    {
        var records = Populate(build);

        var lists = OfType(records, OblivionMobileRecordSource.ScriptRecordType)
            .Where(static record => record.Fields.ContainsKey(OblivionMobileBlockFields.ScriptPickupListField))
            .ToDictionary(static record => record.EditorId!,
                static record => LeadingNumbers(Field<string>(record, OblivionMobileBlockFields.ScriptPickupListField)),
                StringComparer.Ordinal);

        Assert.Equal(LevelLists.Keys.Order(StringComparer.Ordinal), lists.Keys.Order(StringComparer.Ordinal));
        foreach (var (script, entries) in LevelLists)
        {
            Assert.Equal(entries, lists[script]);
        }
    }

    /// <summary>
    ///     Shop lists: 25 pairs (50 bytes) everywhere but the three scripts of 26 pairs (52 bytes); 13 records, 14 in
    ///     2007-9-10, whose end_16.scr carries a 50-byte list (measure-out.txt 40-53, 128-141, 216-230). Near miss: a pair
    ///     read as one byte (50 or 52).
    /// </summary>
    [Theory]
    [InlineData(English, 13)]
    [InlineData("2007-9-20", 13)]
    [InlineData("2007-9-10", 14)]
    public void ShopStock_MeasuredLengths(string build, int expected)
    {
        var shops = OfType(Populate(build), OblivionMobileRecordSource.ShopStockRecordType);

        Assert.Equal(expected, shops.Count);
        foreach (var shop in shops)
        {
            var pairs = LongShopLists.Contains(Field<string>(shop, "Script"), StringComparer.Ordinal) ? 26 : 25;
            Assert.Equal(pairs, Field<int>(shop, "PairCount"));
        }
    }

    /// <summary>
    ///     The value counts of measurement M4: combat style 0, 1, 2, 3 on 6, 3, 3, 4 templates (2007-9-10: 6, 4, 3, 5;
    ///     measure-out.txt 55-59, 143-147, 232-236); potion durations 120000 and 300000 two each, no potion key 11, no class
    ///     key 14 (60-66); spell effects 0, 1, 2, 4, 5, 6 once and 3 three times, durations 15000 once and 30000 three
    ///     times (67-77); loot divisors 3, 4, 5, 6, 7 on 25, 22, 32, 33, 60 rows (78-83; the China lines 166-171 and
    ///     255-260 are the same). Near miss: a field under the wrong key (the counts land on another field).
    /// </summary>
    [Theory]
    [InlineData(English, 6, 3, 3, 4)]
    [InlineData("2007-9-20", 6, 3, 3, 4)]
    [InlineData("2007-9-10", 6, 4, 3, 5)]
    public void MeasuredValueCounts(string build, int melee, int caster, int vanisher, int castsOnce)
    {
        var records = Populate(build);

        var templates = OfType(records, OblivionMobileRecordSource.ActorTemplateRecordType)
            .Where(static record => record.Fields.ContainsKey("CombatStyle"))
            .Select(static record => Field<int>(record, "CombatStyle"))
            .ToList();
        Assert.Equal(melee, templates.Count(static style => style == 0));
        Assert.Equal(caster, templates.Count(static style => style == 1));
        Assert.Equal(vanisher, templates.Count(static style => style == 2));
        Assert.Equal(castsOnce, templates.Count(static style => style == 3));

        var potions = OfType(records, OblivionMobileRecordSource.PotionRecordType);
        Assert.Equal(2, CountStarting(potions, "Duration", "120000 ms ("));
        Assert.Equal(2, CountStarting(potions, "Duration", "300000 ms ("));
        Assert.DoesNotContain(potions, static record => record.Fields.ContainsKey("StrengthBonus"));
        Assert.DoesNotContain(OfType(records, OblivionMobileRecordSource.PlayerClassRecordType),
            static record => record.Fields.ContainsKey("DetectionRange"));

        var spells = OfType(records, OblivionMobileRecordSource.SpellRecordType);
        foreach (var effect in new[] { "0 (", "1 (", "2 (", "4 (", "5 (", "6 (" })
        {
            Assert.Equal(1, CountStarting(spells, "Effect", effect));
        }

        Assert.Equal(3, CountStarting(spells, "Effect", "3 ("));
        Assert.Equal(1, CountStarting(spells, "Duration", "15000 ms ("));
        Assert.Equal(3, CountStarting(spells, "Duration", "30000 ms ("));

        var loot = OfType(records, OblivionMobileRecordSource.LootDropRecordType);
        Assert.Equal(25, CountStarting(loot, "RollDivisor", "3 ("));
        Assert.Equal(22, CountStarting(loot, "RollDivisor", "4 ("));
        Assert.Equal(32, CountStarting(loot, "RollDivisor", "5 ("));
        Assert.Equal(33, CountStarting(loot, "RollDivisor", "6 ("));
        Assert.Equal(60, CountStarting(loot, "RollDivisor", "7 ("));
    }

    /// <summary>
    ///     Every generator names keys 5 to 12 (blocks9.txt, every row), so each carries the compass confidence; no potion
    ///     names key 11 and no class key 14 (measure-out.txt 63-66), so none of those carries one. Near miss: the field
    ///     dropped for the kind-9 words.
    /// </summary>
    [Theory]
    [InlineData(English)]
    [InlineData("2007-9-20")]
    [InlineData("2007-9-10")]
    public void AuditConfidence_OnEveryGenerator(string build)
    {
        var records = Populate(build);

        var generators = OfType(records, OblivionMobileRecordSource.LevelGeneratorRecordType);
        Assert.Equal(13, generators.Count);
        Assert.All(generators, static record => Assert.Equal(
            "the compass words of keys 5 to 12: medium (the wall-side rule is high)",
            Field<string>(record, "AuditConfidence")));
        Assert.DoesNotContain(OfType(records, OblivionMobileRecordSource.PotionRecordType),
            static record => record.Fields.ContainsKey("AuditConfidence"));
        Assert.DoesNotContain(OfType(records, OblivionMobileRecordSource.PlayerClassRecordType),
            static record => record.Fields.ContainsKey("AuditConfidence"));
    }

    /// <summary>
    ///     l01_1's generator (blocks9.txt 2 and 22: keys 1 and 2 = 30, 3 = 5, 4 = 8, 13 = 114, 14 = 4, 15 = 5, 16 = 30,
    ///     17 = 7 or 8 in 2007-9-10, 18 = 15, 19 = 25) and l04_4r's third (blocks9.txt 12 and 32: keys 1 and 2 = 12, 15 = 1,
    ///     18 = 0, no key 20). ceil(15 / 2) = 8. Near misses: a key read at the wrong width; the +1 of 2007-9-10 missing.
    /// </summary>
    [Theory]
    [InlineData(English, "7 (")]
    [InlineData("2007-9-20", "7 (")]
    [InlineData("2007-9-10", "8 (")]
    public void Generator_L01_1_MatchesTheCensus(string build, string template)
    {
        var generators = OfType(Populate(build), OblivionMobileRecordSource.LevelGeneratorRecordType)
            .ToDictionary(static record => record.EditorId!, StringComparer.Ordinal);

        var first = generators["l01_1_LevelGenerator01"];
        Assert.Equal(30, Field<int>(first, "Rows"));
        Assert.Equal(30, Field<int>(first, "Columns"));
        Assert.Equal(5, Field<int>(first, "WallTile"));
        Assert.Equal(8, Field<int>(first, "FloorTile"));
        Assert.Equal(114, Field<int>(first, "EntranceAndExitTile"));
        Assert.Equal("4 (cells)", Field<string>(first, "CorridorWidth"));
        Assert.Equal("5 (at most 4 branches)", Field<string>(first, "BranchLimit"));
        Assert.Equal("30 (1 in 30 per step)", Field<string>(first, "BranchChance1InN"));
        Assert.Equal("15 (at most 8 spawn points used)", Field<string>(first, "SpawnCoordinateLimit"));
        Assert.Equal("25 (1 in 25 per corridor step after the tenth, up to 25 spots)",
            Field<string>(first, "SpawnChance1InN"));
        Assert.StartsWith(template, Field<string>(first, "SpawnTemplate"), StringComparison.Ordinal);

        var third = generators["l04_4r_LevelGenerator03"];
        Assert.Equal(12, Field<int>(third, "Rows"));
        Assert.Equal("1 (no branches)", Field<string>(third, "BranchLimit"));
        Assert.Equal("0 (no spawn point used)", Field<string>(third, "SpawnCoordinateLimit"));
        Assert.False(third.Fields.ContainsKey(OblivionMobileBlockFields.ScriptPickupListField));
    }

    /// <summary>
    ///     2007-9-10 inserts template row 5, so each of its 13 generators names a template one higher than the English one
    ///     (blocks9.txt 2 to 20 against 22 to 40: 7 to 8, 12 to 13, 13 to 14, 10 to 11, 9 to 10, 6 to 7). The template is
    ///     the number before the first " (". Near miss: the China generator read through the English template rows.
    /// </summary>
    [Fact]
    public void China0910_TemplateRowsShiftTheGenerator()
    {
        var english = OfType(Populate(English), OblivionMobileRecordSource.LevelGeneratorRecordType)
            .ToDictionary(static record => record.EditorId!, StringComparer.Ordinal);
        var china = OfType(Populate("2007-9-10"), OblivionMobileRecordSource.LevelGeneratorRecordType)
            .ToDictionary(static record => record.EditorId!, StringComparer.Ordinal);

        foreach (var name in Generators)
        {
            Assert.Equal(LeadingNumber(Field<string>(english[name], "SpawnTemplate")) + 1,
                LeadingNumber(Field<string>(china[name], "SpawnTemplate")));
        }
    }

    /// <summary>
    ///     2007-9-10's class row 7 (the Sorcerer) gains spell 3 in its spell list (RESULT.md 406-407 of
    ///     TestOutput/mobile-20261111/OBL-BLOCKS, Measured there). Its position in the list is not stated there, so the
    ///     sorted entries are compared: the China list is the English one plus one 3. Near miss: the spell list split per
    ///     entry (the field would hold one spell).
    /// </summary>
    [Fact]
    public void China0910_SorcererListGainsSpell3()
    {
        static List<int> Spells(RecordCollection records)
        {
            var sorcerer = Assert.Single(OfType(records, OblivionMobileRecordSource.PlayerClassRecordType),
                static record => record.EditorId == "startup_PlayerClass07");
            return [.. LeadingNumbers(Field<string>(sorcerer, "Spells")).Order()];
        }

        var english = Spells(Populate(English));
        var china = Spells(Populate("2007-9-10"));

        Assert.Equal(english.Append(3).Order(), china);
    }

    /// <summary>
    ///     The audit's reader notes say armor key 5 has one retail row, 300000, and weapon key 4 one row, 5 (RESULT.md 154
    ///     and 134 of TestOutput/mobile-20261111/OBL-BLOCKS). The first opt-in run (2026-11-17) found exactly that in all
    ///     three builds, so the notes are confirmed by this reader. Near miss: an unread key named or glossed as if read.
    /// </summary>
    [Theory]
    [InlineData(English)]
    [InlineData("2007-9-20")]
    [InlineData("2007-9-10")]
    public void UnreadKeys_FromTheReaderNotes(string build)
    {
        var records = Populate(build);

        // One armor row with Key5 300000 and one weapon row with Key4 5: the audit's reader notes, held by the first
        // opt-in run in all three builds.
        var armor = Assert.Single(OfType(records, OblivionMobileRecordSource.ArmorRecordType),
            static record => record.Fields.ContainsKey("Key5"));
        Assert.Equal("300000 (not read by any build)", Field<string>(armor, "Key5"));
        var weapon = Assert.Single(OfType(records, OblivionMobileRecordSource.WeaponRecordType),
            static record => record.Fields.ContainsKey("Key4"));
        Assert.Equal("5 (not read by any build)", Field<string>(weapon, "Key4"));
    }

    private static RecordCollection Populate(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = build == English
            ? RealAssetPaths.Travels.OblivionMobileJar()
            : RealAssetPaths.Travels.OblivionMobileChinaJar(build);
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage($"the Oblivion mobile {build} JAR"));

        var records = new RecordCollection();
        using var install = new ArchiveFileSystem(jar);
        OblivionMobileRecordSource.Populate(install, records);
        return records;
    }

    private static List<GenericEsmRecord> OfType(RecordCollection records, string recordType)
    {
        return [.. records.GenericRecords.Where(record => record.RecordType == recordType)];
    }

    private static List<GenericEsmRecord> Blocks(RecordCollection records)
    {
        return
        [
            .. records.GenericRecords.Where(static record =>
                OblivionMobileRecordSource.BlockRecordTypes.Contains(record.RecordType))
        ];
    }

    private static T Field<T>(GenericEsmRecord record, string key)
    {
        Assert.True(record.Fields.ContainsKey(key), $"{record.EditorId}: no field '{key}'.");
        return Assert.IsType<T>(record.Fields[key]);
    }

    private static int CountStarting(List<GenericEsmRecord> records, string key, string start)
    {
        return records.Count(record => record.Fields.TryGetValue(key, out var value)
                                       && value is string text
                                       && text.StartsWith(start, StringComparison.Ordinal));
    }

    /// <summary>The number before the first " (" of a field text, or the whole text as a number.</summary>
    private static int LeadingNumber(string text)
    {
        var end = text.IndexOf(" (", StringComparison.Ordinal);
        return int.Parse(end < 0 ? text : text[..end], CultureInfo.InvariantCulture);
    }

    /// <summary>The leading number of each entry of a list joined by ", " outside parentheses.</summary>
    private static List<int> LeadingNumbers(string text)
    {
        var numbers = new List<int>();
        var depth = 0;
        var start = 0;
        for (var i = 0; i <= text.Length; i++)
        {
            if (i == text.Length || (depth == 0 && text[i] == ',' && i + 1 < text.Length && text[i + 1] == ' '))
            {
                numbers.Add(LeadingNumber(text[start..i]));
                start = i + 2;
                i++;
                continue;
            }

            depth += text[i] switch
            {
                '(' => 1,
                ')' => -1,
                _ => 0
            };
        }

        return numbers;
    }
}
