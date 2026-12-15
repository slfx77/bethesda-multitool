using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.RecordModel;

/// <summary>
///     Bucket-B pins for the Fallout 4 and Fallout 76 branches of the QUST, WEAP, ARMO and NPC_ profiles
///     (FO4-PROFILES, 2026-10-29; docs/formats/fallout4-record-profiles-20261029.md). Every expected value was
///     measured from the retail masters outside BMT (the verifier's own streaming walker and the design's
///     measure.py over its caches; the template counts and the near-miss digests by the staging walk
///     npc_template_walk.py), so the profile has to reproduce them through the real loader, decoder and resolver.
///     Each digest is SHA-256 over one "FORMID|..." line per record, FormID ascending, built from the profile's
///     own rows; where the rows carry what a near miss needs, the near-miss digest is recomputed from them and
///     must be the recorded one and differ from the engine reading's. That is a discrimination check, not a
///     second control of BMT: it is a function of rows the main digest already pins, so it shows that the retail
///     data separates the engine reading from its near miss.
///     <para>
///         Each fact loads its master through <see cref="RealAssetEsmCache.LoadAloneAsync" />, so it is the only
///         parse resident (FalloutNV.esm, Fallout4.esm and NW.esm together fit the cache budget, about 6 GB by the
///         cache's 10x rule). SeventySix.esm (925,744,924 bytes) is never loaded: Fallout 76 is pinned on NW.esm
///         (28,614,294 bytes). The NW.esm path goes through <see cref="RealAssetPaths.SteamGameFile" /> here until a
///         <c>Masters</c> member can be added (RealAssetPaths.cs is held by another staged package).
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public class Fallout4ProfileRetailTests
{
    // Fallout4.esm's 45 QUST priorities, (count descending, value ascending), measured by design/measure.py.
    private const string Fallout4QuestPriorityHistogram =
        "30 x360, 50 x346, 0 x145, 70 x75, 40 x48, 45 x43, 5 x32, 60 x31, 10 x28, 80 x24, 65 x20, 35 x19, 71 x17, "
        + "42 x13, 73 x13, 44 x12, 87 x11, 90 x10, 15 x9, 75 x8, 85 x8, 100 x8, 46 x6, 99 x6, 20 x5, 74 x5, 25 x3, "
        + "43 x3, 61 x3, 69 x3, 31 x2, 41 x2, 66 x2, 68 x2, 76 x2, 86 x2, 91 x2, 33 x1, 36 x1, 47 x1, 48 x1, 52 x1, "
        + "59 x1, 72 x1, 81 x1";

    [Fact]
    public async Task Fallout4Esm_ProfilesReadTheEngineFields()
    {
        var esm = RealAssetPaths.Masters.Fallout4();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(esm is not null, RealAssetPaths.SkipMessage("Fallout4.esm"));

        // Never disposed: RealAssetEsmCache owns the result.
        var result = await RealAssetEsmCache.LoadAloneAsync(esm, TestContext.Current.CancellationToken);
        var records = result.Records;
        Assert.Equal(BethesdaGame.Fallout4, records.Game);
        var resolver = new FormIdResolver(records.FormIdToEditorId, records.FormIdToDisplayName);

        // QUST (Q1, Q3, Q4): DNAM u16 flags +0, u8 priority +2, u8 type +8.
        var quests = Build(records, resolver, new QuestProfile());
        Assert.Equal(1336, quests.Count);
        var priorities = quests.Select(q => Row(q.Model, "Priority")).ToList();
        Assert.All(priorities, priority => Assert.NotNull(priority));
        Assert.Equal(1191, priorities.Count(p => p != "0"));
        Assert.Equal(Fallout4QuestPriorityHistogram, Histogram(priorities.Select(p => int.Parse(p!,
            CultureInfo.InvariantCulture))));
        var questLines = quests.Select(q => $"{q.FormId:X8}|{Row(q.Model, "Priority")}|"
                                            + $"{FlagsHex(Row(q.Model, "Flags"))}|{TypeNumber(Row(q.Model, "Type"))}")
            .ToList();
        AssertDigest("ee553b659b91706b52d077e9f9eb04a321f20dafa6d6ffc2844a98d05e2dd4a5", questLines, "QUST");
        // Near miss: the priority read at +1 (New Vegas's DATA layout) is the flags' high byte.
        var questNearMiss = quests.Select(q =>
        {
            var flags = FlagsHex(Row(q.Model, "Flags"));
            return $"{q.FormId:X8}|{Convert.ToInt32(flags, 16) >> 8}|{flags}|{TypeNumber(Row(q.Model, "Type"))}";
        }).ToList();
        AssertDigest("a3e1de15c1cc48c24d7c3e382ec1c5ee878525f1b1004a735e8ea59e3aec1582", questNearMiss,
            "QUST near miss (priority at +1)");
        AssertModel(quests, 0x0001ED86, model =>
        {
            Assert.Equal("85", Row(model, "Priority"));
            Assert.Equal("0x0500 (Run Once, Warn on alias fill failure)", Row(model, "Flags"));
            Assert.Equal("Miscellaneous (6)", Row(model, "Type"));
        });
        AssertModel(quests, 0x0005DDAB, model =>
        {
            Assert.Equal("80", Row(model, "Priority"));
            Assert.Equal("0x0100 (Run Once)", Row(model, "Flags"));
            Assert.Equal("Brotherhood of Steel (2)", Row(model, "Type"));
        });

        // WEAP (W2, W4): DNAM damage u16 +67, value +63, weight +59, capacity u16 +52, speed +4.
        var weapons = Build(records, resolver, new WeaponProfile());
        Assert.Equal(252, weapons.Count);
        Assert.Equal(184, weapons.Count(w => Row(w.Model, "Damage") is { } damage && damage != "0"));
        AssertDigest("fa66f7f53783756f2815a96b20fe9ac33c6c3c6bc082d527089c6978cf3a9691",
            weapons.Select(w => $"{w.FormId:X8}|{Row(w.Model, "Damage")}|{Row(w.Model, "Value")}|"
                                + $"{Row(w.Model, "Weight")}|{Row(w.Model, "Clip Size")}").ToList(), "WEAP");
        AssertModel(weapons, 0x00004822, model =>
        {
            Assert.Equal("18", Row(model, "Damage"));
            Assert.Equal("45", Row(model, "Value"));
            Assert.Equal("3.0", Row(model, "Weight"));
            Assert.Equal("12", Row(model, "Clip Size"));
            Assert.Equal("Gun (9)", Row(model, "Type"));
            Assert.Equal(0x0001F276u, Entry(model, "Ammo")?.LinkedFormId);
            // Type 9 with ammo: CalculateAttackDamage never reads the secondary damage.
            Assert.Null(Row(model, "Secondary Damage"));
        });
        AssertModel(weapons, 0x0009983B, model =>
        {
            Assert.Equal("0", Row(model, "Damage"));
            Assert.Equal(["00060A81=24"], DamageTypeItems(model));
        });
        AssertModel(weapons, 0x0004F46A, model => Assert.Equal("1.25", Row(model, "Attack Speed")));

        // ARMO (A1, A2): FNAM u16 rating +0, DATA value, weight, health; DAMA typed resistances.
        var armor = Build(records, resolver, new ArmorProfile());
        Assert.Equal(688, armor.Count);
        Assert.Equal(233, armor.Count(a => Row(a.Model, "Armor Rating") is { } rating && rating != "0"));
        var ratings = armor.Select(a => (a.FormId, Rating: Row(a.Model, "Armor Rating"))).ToList();
        Assert.All(ratings, row => Assert.NotNull(row.Rating));
        AssertDigest("d7fdced381c75aa4956a741ba22c4e2a941d23445515f54ee9c5f9c593a822f7",
            ratings.Select(r => $"{r.FormId:X8}|{r.Rating}").ToList(), "ARMO");
        // Near miss: the rating read as hundredths (integer / 100).
        AssertDigest("15af06059faadb536a177971d0acb1050453dccc8f598f08fe003995aec1fa07",
            ratings.Select(r => $"{r.FormId:X8}|{int.Parse(r.Rating!, CultureInfo.InvariantCulture) / 100}").ToList(),
            "ARMO near miss (rating / 100)");
        AssertModel(armor, 0x0011D3C3, model =>
        {
            Assert.Equal("15", Row(model, "Armor Rating"));
            Assert.Equal("8.0", Row(model, "Weight"));
            Assert.Equal("60", Row(model, "Value"));
            Assert.Equal("0", Row(model, "Health"));
            Assert.Equal(["00060A81=15"], DamageTypeItems(model));
            Assert.Null(Row(model, "Damage Resistance"));
        });
        AssertModel(armor, 0x0024A401, model =>
        {
            Assert.Equal("320", Row(model, "Armor Rating"));
            Assert.Equal("280", Row(model, "Value"));
            Assert.Equal("560", Row(model, "Health"));
            Assert.Equal(["00060A81=210", "00060A85=300"], DamageTypeItems(model));
        });

        // NPC_ (N1, N2, N3): bit 7 = sLevel x 0.001; template rows by TPTA entry, else TPLT.
        var npcs = Build(records, resolver, new NpcProfile());
        Assert.Equal(3015, npcs.Count);
        var multipliers = npcs.Where(n => Row(n.Model, "Level Multiplier (stored)") is not null).ToList();
        Assert.Equal(168, multipliers.Count);
        Assert.Equal("1000 x136, 750 x20, 1500 x7, 1100 x3, 1200 x1, 8000 x1",
            Histogram(multipliers.Select(n => int.Parse(Row(n.Model, "Level (encoded)")!,
                CultureInfo.InvariantCulture))));
        // The digest reads the profile's own multiplier row, so its rendering and scale are pinned on every record.
        AssertDigest("5a5e1c2610a13d5f3d437ef6e7db2a71d20fe928f2e2783278537e93ab634f0e",
            npcs.Select(n => LevelLine(n, model => Row(model, "Level Multiplier (stored)")!)).ToList(), "NPC_");
        // Near miss: the multiplier at 0.01 instead of GetLevel's 0.001, recomputed from the encoded level.
        AssertDigest("89c492df0e502d4f757a5d6fb443d6fe5a7276b03faf33973ca7d1e633beb284",
            npcs.Select(n => LevelLine(n, model =>
                    (int.Parse(Row(model, "Level (encoded)")!, CultureInfo.InvariantCulture) / 100m)
                    .ToString(CultureInfo.InvariantCulture)))
                .ToList(), "NPC_ near miss (x0.01)");
        // Stats: 1,973 under GetTemplateForm's rule; the TPLT-only gate (the near miss) gives 1,972 and misses
        // 000C97C7, whose TPLT is absent and whose TPTA entry 1 is 0000365D.
        Assert.Equal(1973, npcs.Count(n => Row(n.Model, "Template Overrides")?.Contains("(Stats)",
            StringComparison.Ordinal) == true));
        Assert.Equal(1502, npcs.Count(n => Row(n.Model, "Template Overrides")?.Contains("(Traits)",
            StringComparison.Ordinal) == true));
        AssertModel(npcs, 0x000C97C7,
            model => Assert.Contains("(Stats)", Row(model, "Template Overrides"), StringComparison.Ordinal));
        AssertModel(npcs, 0x00002F1E, model =>
        {
            Assert.Equal("1", Row(model, "Level Multiplier (stored)"));
            Assert.Equal("1000", Row(model, "Level (encoded)"));
            Assert.Equal("10", Row(model, "Minimum Level"));
            Assert.Equal("0", Row(model, "Maximum Level"));
            Assert.Equal("0x000000B3", Row(model, "Actor Flags"));
        });
    }

    [Fact]
    public async Task Fallout76NwEsm_ProfilesKeepUnreadLayoutsStored()
    {
        var esm = RealAssetPaths.SteamGameFile("Fallout76", @"Data\NW.esm");
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(esm is not null, RealAssetPaths.SkipMessage("NW.esm"));

        // Steam updates the game, and with it the counts below: these are of the file of December 11, 2026.
        Assert.SkipUnless(new FileInfo(esm).Length == 28_614_294, "The installed NW.esm is not the one measured.");

        var result = await RealAssetEsmCache.LoadAloneAsync(esm, TestContext.Current.CancellationToken);
        var records = result.Records;
        Assert.True(records.Game == BethesdaGame.Fallout76,
            $"NW.esm loaded alone detected as {records.Game}; these pins assume Fallout 76 (its HEDR is 294.0).");
        var resolver = new FormIdResolver(records.FormIdToEditorId, records.FormIdToDisplayName);

        // QUST: every one is a 20-byte DATA, shown as stored; no field is decoded.
        var quests = Build(records, resolver, new QuestProfile());
        Assert.Equal(49, quests.Count);
        Assert.All(quests, q =>
        {
            Assert.StartsWith("DATA, 20 bytes: ", Row(q.Model, "General (stored)"), StringComparison.Ordinal);
            Assert.Null(Row(q.Model, "Priority"));
        });

        // WEAP: every DNAM is 170 bytes, decoded by the schema to +119 and kept as stored fields with the 51-byte
        // tail (a Fallout 4 sized 132-byte DNAM would leave 13).
        var tail = new Regex("; AccuracyBonus = [0-9A-F]{102}$", RegexOptions.CultureInvariant);
        var weapons = Build(records, resolver, new WeaponProfile());
        Assert.Equal(12, weapons.Count);
        Assert.All(weapons, w =>
        {
            var stored = Row(w.Model, "Data (stored)");
            Assert.NotNull(stored);
            Assert.StartsWith("DNAM, schema fields: Ammo = 0x", stored, StringComparison.Ordinal);
            Assert.Matches(tail, stored);
            Assert.Null(Row(w.Model, "Damage"));
        });

        // ARMO: DATA and FNAM keep Fallout 4's layout (FNAM 12 bytes, bytes 8..11 zero on all 2,038).
        var armor = Build(records, resolver, new ArmorProfile());
        Assert.Equal(2038, armor.Count);
        Assert.Equal(7, armor.Count(a => Row(a.Model, "Armor Rating") is { } rating && rating != "0"));
        AssertDigest("396203e9b9b201ddb43e6569bd84b6f9eea04c74dea30b1af30f28c2f9f91bcd",
            armor.Select(a => $"{a.FormId:X8}|{Row(a.Model, "Armor Rating")}").ToList(), "NW.esm ARMO");
    }

    private static List<(uint FormId, RecordDetailModel Model)> Build(
        RecordCollection records, FormIdResolver resolver, IRecordProfile profile)
    {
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
                records.Game, resolver, records)));
        }

        return built;
    }

    private static void AssertModel(
        List<(uint FormId, RecordDetailModel Model)> built, uint formId, Action<RecordDetailModel> check)
    {
        var match = built.Where(b => b.FormId == formId).ToList();
        Assert.True(match.Count == 1, $"Expected one record 0x{formId:X8}; found {match.Count}.");
        check(match[0].Model);
    }

    // Design 4.2's line: "{FormID:X8}|mult {M} min {min} max {max}" for a record with the multiplier rows, M chosen
    // by the caller (the profile's row for the pin, a recomputation for a near miss), else "{FormID:X8}|level {L}".
    private static string LevelLine(
        (uint FormId, RecordDetailModel Model) npc, Func<RecordDetailModel, string> multiplier)
    {
        if (Row(npc.Model, "Level Multiplier (stored)") is null || Row(npc.Model, "Level (encoded)") is null)
        {
            return $"{npc.FormId:X8}|level {Row(npc.Model, "Level")}";
        }

        return $"{npc.FormId:X8}|mult {multiplier(npc.Model)} "
               + $"min {Row(npc.Model, "Minimum Level")} max {Row(npc.Model, "Maximum Level")}";
    }

    private static string FlagsHex(string? flags)
    {
        Assert.NotNull(flags);
        var space = flags.IndexOf(' ', StringComparison.Ordinal);
        return space < 0 ? flags : flags[..space];
    }

    private static string TypeNumber(string? type)
    {
        Assert.NotNull(type);
        var open = type.LastIndexOf('(');
        return open < 0 ? type : type[(open + 1)..^1];
    }

    private static string Histogram(IEnumerable<int> values)
    {
        return string.Join(", ", values.GroupBy(v => v)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
            .Select(g => $"{g.Key} x{g.Count()}"));
    }

    private static List<string> DamageTypeItems(RecordDetailModel model)
    {
        var section = Assert.Single(model.Sections, candidate => candidate.Title == "Damage Types");
        return section.Entries.SelectMany(entry => entry.Items ?? [])
            .Select(item => $"{item.LinkedFormId:X8}={item.Value}")
            .ToList();
    }

    private static void AssertDigest(string expected, List<string> lines, string what)
    {
        var digest = Convert.ToHexStringLower(
            SHA256.HashData(Encoding.ASCII.GetBytes(string.Concat(lines.Select(line => line + "\n")))));
        Assert.True(expected == digest,
            $"{what}: digest {digest}, expected {expected}, over {lines.Count} lines; the first three are:\n"
            + string.Join("\n", lines.Take(3)));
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
