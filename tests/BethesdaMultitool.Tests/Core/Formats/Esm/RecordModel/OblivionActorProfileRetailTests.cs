using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.RecordModel;

/// <summary>
///     Bucket-B pins for the Oblivion branch of the CREA and NPC_ profiles (OB-ACTOR-SHOW, 2026-11-17). Every expected
///     value was read from the masters outside BMT, by the lane's bounded readers
///     (TestOutput/matrix-plan-20261116/OB-ACTOR-SHOW/measure/tools/actor_census.py and actor_digest.py, which predicts
///     each record's line from the bytes): the profile has to reproduce them through the real loader, decoder and
///     resolver. A digest is SHA-256 over one line per record, FormID ascending, joined by "\n" (CreatureLine,
///     NpcLine).
///     <para>
///         The Steam master (SHA-256 a26e21ea...) holds 914 CREA and 2,482 NPC_; the Xbox 360 master of the 2006-2-13
///         build (SHA-256 ecaa3ad3...) holds 574 and 1,978, and predates Shivering Isles, so its facts use base-game
///         records: the four named base-game records and all 574 creatures read the same on both masters; 12 of the
///         1,978 shared NPC_ records differ in a stored value (the review's rev_lines.py; 0x00000007, the Player,
///         stores calc min 1 on Steam and 0 here). Each fact runs only on the file whose SHA-256 the lane measured:
///         another file (a patched or modded master) is skipped, not failed.
///     </para>
///     <para>
///         The digests are not an independent reading of the engine: actor_digest.py writes each line with the
///         package's own formatting rules (the names of OblivionActorProfileFields, "0x{8 hex} ({names})" flags with an
///         unnamed bit as its own value, the level label by the PC Level Offset flag, Teaches only with the Training
///         service). What they pin independently is the bytes: every field read at its offset in every record.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionActorProfileRetailTests
{
    private const uint UncleLeo = 0x0009661A;
    private const uint MendedFleshAtronach = 0x00094C2B;
    private const uint KnightOfOrder = 0x00096765;
    private const uint BayHorse = 0x0000CF22;
    private const uint MehrunesDagon = 0x0001E64E;
    private const uint MagraGroNaybek = 0x0003E190;
    private const uint Torbern = 0x000613B8;

    private const string SteamMasterSha256 = "a26e21ea8c3041f8737ffb3a266129dedb7f8a88590625ecfecd5eb7f66b4a70";
    private const string Xbox360MasterSha256 = "ecaa3ad3dce778936a4d1ecfd21c5707c9ad189d1dce4e5eca6ab65ff8d46221";

    [Fact]
    public async Task OblivionEsm_CreaturesAndNpcsReadOblivionsFields()
    {
        var esm = RealAssetPaths.Masters.Oblivion();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(esm is not null, RealAssetPaths.SkipMessage("Oblivion.esm"));
        Assert.SkipUnless(Sha256Of(esm) == SteamMasterSha256,
            $"{esm} is not the measured Steam master (SHA-256 {SteamMasterSha256}).");

        // Never disposed: RealAssetEsmCache owns the result.
        var result = await RealAssetEsmCache.LoadAsync(esm, TestContext.Current.CancellationToken);
        var records = result.Records;
        Assert.Equal(BethesdaGame.Oblivion, records.Game);
        var resolver = new FormIdResolver(records.FormIdToEditorId, records.FormIdToDisplayName);

        var creatures = Build(records, resolver, new CreatureProfile());
        Assert.Equal(914, creatures.Count);
        AssertDigest("4aec78d1a5f13e7988e2b0956743557f8c098737e1558d62dd40cebcf8c39985",
            creatures.Select(CreatureLine).ToList(), "CREA");
        // Types 0..5: 595, 97, 168, 2, 51, 1; 284 store the PC Level Offset flag; 114 set a bit the schema leaves
        // unnamed (8 or 10). HEAD printed New Vegas's type names, attack damage 0 and level "(unknown)" for all 914.
        Assert.Equal(168, creatures.Count(c => Row(c.Model, "Type") == "Undead"));
        Assert.Equal(97, creatures.Count(c => Row(c.Model, "Type") == "Daedra"));
        Assert.Equal(284, creatures.Count(c => Entry(c.Model, "Level Offset") is not null));
        Assert.Equal(114, creatures.Count(c => Row(c.Model, "Actor Flags")?.Contains(", 0x", StringComparison.Ordinal)
                                               == true || Row(c.Model, "Actor Flags")?.Contains("(0x",
                                                   StringComparison.Ordinal) == true));
        Assert.DoesNotContain(creatures, c => Row(c.Model, "Type") == "Mutated Insect");
        Assert.DoesNotContain(creatures, c => Entry(c.Model, "Assistance") is not null);

        AssertModel(creatures, UncleLeo, model =>
        {
            Assert.Equal("Uncle Leo", Row(model, "Name"));
            Assert.Equal("Undead", Row(model, "Type"));
            Assert.Equal("2", Row(model, "Level"));
            Assert.Equal("10", Row(model, "Attack Damage"));
            Assert.Equal("80", Row(model, "Health"));
            Assert.Equal("Lesser", Row(model, "Soul"));
            Assert.Equal("5", Row(model, "Aggression"));
            Assert.Equal("30", Row(model, "Confidence"));
            Assert.Equal(0x00086E39u, Entry(model, "Combat Style")?.LinkedFormId);
            Assert.Equal(["Undead Flesh Resistances", "LL0DiseaseZombie25"], Labels(model, "Spells"));
            Assert.Equal(["LL0LootMicroTreasure15", "Mort Flesh"], Labels(model, "Inventory"));
            Assert.Equal(["Muurine Family Faction"], Labels(model, "Factions"));
            Assert.Equal(@"Creatures\Zombie\Skeleton.NIF", Row(model, "Model"));
        });
        AssertModel(creatures, MendedFleshAtronach, model =>
        {
            Assert.Equal("Daedra", Row(model, "Type"));
            Assert.Equal("0", Row(model, "Level Offset"));
            Assert.Equal("21", Row(model, "Calc Min"));
            Assert.Equal("26", Row(model, "Attack Damage"));
            Assert.Equal("Grand", Row(model, "Soul"));
            Assert.Equal("1.3", Row(model, "Base Scale"));
            Assert.Equal("120", Row(model, "Attack Reach"));
            Assert.Equal(4, Labels(model, "Spells").Count);
            Assert.Equal(4, Labels(model, "Factions").Count);
        });
        AssertBaseGameCreatures(creatures);

        var npcs = Build(records, resolver, new NpcProfile());
        Assert.Equal(2482, npcs.Count);
        AssertDigest("542c1b999b395b370123cd6e310a9d69a789667184a4de5d709759b283db23e7",
            npcs.Select(NpcLine).ToList(), "NPC_");
        // 778 female (HEAD printed "Female: No" for all 2,482), 1,568 level offsets, 1,866 with eyes, 238 with
        // services, 114 with the Training service (and so a Teaches row).
        Assert.Equal(778, npcs.Count(n => Row(n.Model, "Female") == "Yes"));
        Assert.Equal(1568, npcs.Count(n => Entry(n.Model, "Level Offset") is not null));
        Assert.Equal(1866, npcs.Count(n => Entry(n.Model, "Eyes") is not null));
        Assert.Equal(238, npcs.Count(n => Entry(n.Model, "Buys/Sells and Services") is not null));
        Assert.Equal(114, npcs.Count(n => Entry(n.Model, "Teaches") is not null));
        Assert.All(npcs, n => Assert.Equal(21, Labels(n.Model, "Skills").Count));

        AssertModel(npcs, KnightOfOrder, model =>
        {
            Assert.Equal("Knight of Order", Row(model, "Name"));
            Assert.Equal("No", Row(model, "Female"));
            Assert.Equal("-5", Row(model, "Level Offset"));
            Assert.Equal("42", Row(model, "Health"));
            Assert.Equal(0x00027306u, Entry(model, "Eyes")?.LinkedFormId);
            Assert.Equal(17, Labels(model, "AI Packages").Count);
            Assert.Equal(["Knight of Order Ability"], Labels(model, "Spells"));
            Assert.Equal(["SELL0NPCKnightSwordLvl100", "SELL0NPCOrderKnightArmor100"], Labels(model, "Inventory"));
        });
        AssertBaseGameNpcs(npcs);
    }

    [Fact]
    public async Task OblivionXbox360Esm_TheSameActorsReadTheSameFields()
    {
        var esm = RealAssetPaths.Consoles.OblivionX360Master();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(esm is not null, RealAssetPaths.SkipMessage("Oblivion.esm (Xbox 360)"));
        Assert.SkipUnless(Sha256Of(esm) == Xbox360MasterSha256,
            $"{esm} is not the measured Xbox 360 master (SHA-256 {Xbox360MasterSha256}).");

        // Never disposed: RealAssetEsmCache owns the result. Loaded alone: the Steam master may be resident.
        var result = await RealAssetEsmCache.LoadAloneAsync(esm, TestContext.Current.CancellationToken);
        var records = result.Records;
        Assert.Equal(BethesdaGame.Oblivion, records.Game);
        var resolver = new FormIdResolver(records.FormIdToEditorId, records.FormIdToDisplayName);

        var creatures = Build(records, resolver, new CreatureProfile());
        Assert.Equal(574, creatures.Count);
        AssertDigest("bcb64cbfb495f7ab2ef17a2288491a2699cc0d47173bbce0eb4123be603648a0",
            creatures.Select(CreatureLine).ToList(), "Xbox 360 CREA");
        AssertBaseGameCreatures(creatures);

        var npcs = Build(records, resolver, new NpcProfile());
        Assert.Equal(1978, npcs.Count);
        AssertDigest("6ffbadc27bb217f52e069f950a84ff20a35f701d618f7250902d5ebbede40109",
            npcs.Select(NpcLine).ToList(), "Xbox 360 NPC_");
        Assert.Equal(551, npcs.Count(n => Row(n.Model, "Female") == "Yes"));
        AssertBaseGameNpcs(npcs);
    }

    // Two base-game creatures, as both masters store them.
    private static void AssertBaseGameCreatures(List<(uint FormId, RecordDetailModel Model)> creatures)
    {
        AssertModel(creatures, BayHorse, model =>
        {
            Assert.Equal("Horse", Row(model, "Type"));
            Assert.Equal("1", Row(model, "Level"));
            Assert.Equal("250", Row(model, "Health"));
            Assert.Equal("0x00000048 (Respawn, Walks)", Row(model, "Actor Flags"));
            Assert.Equal(3, Labels(model, "AI Packages").Count);
        });
        // Bits 8 and 10 have no name in the Oblivion schema: they print as their own values.
        AssertModel(creatures, MehrunesDagon, model =>
        {
            Assert.Equal("Giant", Row(model, "Type"));
            Assert.Equal("100", Row(model, "Level"));
            Assert.Equal("1000", Row(model, "Health"));
            Assert.Equal("100", Row(model, "Attack Damage"));
            Assert.Equal("None", Row(model, "Soul"));
            Assert.Equal("0x00000740 (Walks, 0x00000100, No Low Level Processing, 0x00000400)",
                Row(model, "Actor Flags"));
            Assert.Equal("255", Row(model, "Attack Reach"));
        });
    }

    // A merchant and a trainer of the base game, as both masters store them.
    private static void AssertBaseGameNpcs(List<(uint FormId, RecordDetailModel Model)> npcs)
    {
        AssertModel(npcs, MagraGroNaybek, model =>
        {
            Assert.Equal("5", Row(model, "Level"));
            Assert.Equal("0x0000359F (Weapons, Armor, Clothing, Books, Ingredients, Lights, Apparatus, "
                         + "Miscellaneous, Magic Items, Potions)", Row(model, "Buys/Sells and Services"));
            Assert.Null(Entry(model, "Teaches"));
        });
        AssertModel(npcs, Torbern, model =>
        {
            Assert.Equal("20", Row(model, "Level"));
            Assert.Equal("0x00004000 (Training)", Row(model, "Buys/Sells and Services"));
            Assert.Equal("Acrobatics", Row(model, "Teaches"));
            Assert.Equal("100", Row(model, "Maximum Training Level"));
            Assert.Equal(0x00027308u, Entry(model, "Eyes")?.LinkedFormId);
        });
    }

    // actor_digest.py's CREA line.
    private static string CreatureLine((uint FormId, RecordDetailModel Model) creature)
    {
        var model = creature.Model;
        return string.Join("|", $"{creature.FormId:X8}", Row(model, "Type"), LevelText(model),
            Row(model, "Actor Flags"), Row(model, "Health"), Row(model, "Attack Damage"), Row(model, "Soul"),
            Row(model, "Aggression"), Row(model, "Confidence"), Row(model, "Energy Level"),
            Row(model, "Responsibility"), Row(model, "Buys/Sells and Services"), Values(model, "Attributes"),
            Counts(model));
    }

    // actor_digest.py's NPC_ line.
    private static string NpcLine((uint FormId, RecordDetailModel Model) npc)
    {
        var model = npc.Model;
        var eyes = Entry(model, "Eyes")?.LinkedFormId is { } formId ? $"{formId:X8}" : string.Empty;
        return string.Join("|", $"{npc.FormId:X8}", Row(model, "Female"), LevelText(model),
            Row(model, "Actor Flags"), Row(model, "Health"), Values(model, "Attributes"), Values(model, "Skills"),
            eyes, Row(model, "Aggression"), Row(model, "Confidence"), Row(model, "Energy Level"),
            Row(model, "Responsibility"), Row(model, "Buys/Sells and Services"), Row(model, "Teaches"),
            Row(model, "Maximum Training Level"), Counts(model));
    }

    // "Level 2|1|0" or "Level Offset -5|3|0": the label the flag chose, then Calc min and max.
    private static string LevelText(RecordDetailModel model)
    {
        var level = Row(model, "Level") is { } stored
            ? "Level " + stored
            : "Level Offset " + Row(model, "Level Offset");
        return string.Join("|", level, Row(model, "Calc Min"), Row(model, "Calc Max"));
    }

    private static string Counts(RecordDetailModel model)
    {
        return string.Join("|", Labels(model, "Spells").Count, Labels(model, "Inventory").Count,
            Labels(model, "AI Packages").Count, Labels(model, "Factions").Count);
    }

    private static string Values(RecordDetailModel model, string label)
    {
        return string.Join(",", List(model, label)?.Items?.Select(item => item.Value) ?? []);
    }

    private static List<string> Labels(RecordDetailModel model, string label)
    {
        return List(model, label)?.Items?.Select(item => item.Label).ToList() ?? [];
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

    private static string Sha256Of(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    private static void AssertDigest(string expected, List<string> lines, string what)
    {
        var actual = Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(string.Join("\n", lines))));
        Assert.True(expected == actual,
            $"{what} digest {actual} is not {expected}; first lines:\n{string.Join("\n", lines.Take(5))}");
    }

    private static RecordDetailEntry? Entry(RecordDetailModel model, string label)
    {
        return model.Sections.SelectMany(section => section.Entries)
            .SingleOrDefault(entry => entry.Label == label && entry.Kind != RecordDetailEntryKind.List);
    }

    private static RecordDetailEntry? List(RecordDetailModel model, string label)
    {
        return model.Sections.SelectMany(section => section.Entries)
            .SingleOrDefault(entry => entry.Label == label && entry.Kind == RecordDetailEntryKind.List);
    }

    private static string? Row(RecordDetailModel model, string label)
    {
        return Entry(model, label)?.Value;
    }
}
