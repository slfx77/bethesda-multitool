using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>): every item's and critter's statistics on the four Fallout builds of
///     Sample/Builds (F12-PRO-STATS) against an independent reader in Python
///     (TestOutput/matrix-plan-20261116/F12-PRO-STATS/oracle/stats.py: its own DAT reader, and the limit and skill
///     tables read out of FALLOUTW.EXE and fallout2.exe, where this code types them in). Both write one line an item
///     (its stored numbers in file order), and three a critter (its stored numbers, the statistics the game uses, the
///     skills); the pins are the oracle's line counts and the SHA-256 of its text. The typed reader is written back
///     into file order here, so a field read from the wrong place or put in the wrong property changes the text. Then
///     the Records view of a few records by name.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class FalloutProStatsRetailTests
{
    [Theory]
    [InlineData(@"Builds\Fallout (1997-9-30, PC - Final)", 242, 312, 1178,
        "73B3086489A1C20813B4B4E7F528EC6E412E7C41C48375923D9C93543D7E06C2")]
    [InlineData(@"Builds\Fallout (2023-6-13, Steam - Final)", 242, 312, 1178,
        "72AE1B6A358855DD6B20FC333E88C2E2298F22258EF0DD80410F2D9C29C1FD5B")]
    [InlineData(@"Builds\Fallout 2 (1998-10-22, PC - Final)", 531, 483, 1980,
        "112947B3AF2CB94FA11D3C27021F0443F85C8891E9BB210B258D63715157999C")]
    [InlineData(@"Builds\Fallout 2 (2022-7-1, Steam - Final)", 531, 483, 1980,
        "AF3F9704660382937FA7AE2C7BDEAFBC9E4A90F29AD6B0DA44539370E3D81883")]
    public void EveryItemAndCritterEqualsTheOracle(string build, int items, int critters, int lines, string sha256)
    {
        // Near misses the hash fails on: a four-byte sound code, resistances and thresholds exchanged, a drug's first
        // stage given the time of the second, the attack modes read from the wrong nibbles (the AP costs then follow
        // the wrong ranges), Fallout 2's limits used for Fallout (Hit Points past 999), the halving of a two-statistic
        // skill in Fallout 2 (it is Fallout's alone).
        var (game, records) = Load(build);
        var text = new StringBuilder();
        var counts = (Items: 0, Critters: 0, Lines: 0);
        var prototypes = records.GenericRecords.Where(r => r.RecordType == FalloutRecordSource.PrototypeRecordType);
        foreach (var record in prototypes)
        {
            var line = (int)(record.FormId & 0xFFFFFF);
            switch (record.Fields.GetValueOrDefault(FalloutRecordSource.StatisticsField))
            {
                case FalloutItemStats item:
                    counts.Items++;
                    var kind = Convert.ToInt32(record.Fields["Subtype"], CultureInfo.InvariantCulture);
                    Write(text, "I", line,
                    [
                        kind, item.Size, item.Weight, item.Cost, item.InventoryArt, item.SoundCode,
                        .. Stored(item.Details)
                    ]);
                    counts.Lines++;
                    break;
                case FalloutCritterStats critter:
                    counts.Critters++;
                    Write(text, "C", line,
                    [
                        critter.HeadArt, critter.AiPacket, critter.Team, unchecked((int)critter.Flags),
                        .. critter.Base, .. critter.Bonus, .. critter.SkillPoints, critter.BodyType,
                        critter.Experience, critter.KillType,
                        .. critter.DamageType is { } damage ? [damage] : Array.Empty<int>()
                    ]);
                    var statistics = Enumerable.Range(0, FalloutCritterStats.StatisticCount);
                    Write(text, "S", line, [.. statistics.Select(i => critter.Statistic(game, i))]);
                    var skills = Enumerable.Range(0, FalloutCritterStats.SkillCount);
                    Write(text, "K", line, [.. skills.Select(i => critter.Skill(game, i))]);
                    counts.Lines += 3;
                    break;
            }
        }

        Assert.Equal((items, critters, lines), counts);
        Assert.Equal(sha256, Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(text.ToString()))));
    }

    [Fact]
    public void TheViewNamesWhatTheGameNames()
    {
        // The Fallout 2 CD through the app's own load: names from PROTO.MSG, PERK.MSG, STAT.MSG, SKILL.MSG and AI.TXT.
        // Values from the oracle's lines: the Robobrain (critter 79), Combat Armor (item 17), Mentats (item 53).
        var (_, records) = Load(@"Builds\Fallout 2 (1998-10-22, PC - Final)", throughTheApp: true);

        var armor = View(records, 0x50000011);
        Assert.Equal("Perk: Combat Armor (63)", Row(armor, "Armor", "Perk"));
        Assert.Equal("Laser: threshold 8, resistance 60%", Row(armor, "Damage protection", "Laser"));
        var mentats = View(records, 0x50000035);
        Assert.Equal("Addiction: Mentats Addiction, 15% chance, after 10080 game minutes",
            Row(mentats, "Drug", "Addiction"));
        var robobrain = View(records, 0x5100004F);
        Assert.Equal("Kill type: Robots (10)", Row(robobrain, "Creature", "Kill type"));
        Assert.Equal("Body type: Robotic (2)", Row(robobrain, "Creature", "Body type"));
        Assert.Equal("Maximum Hit Points: 115", Row(robobrain, "Statistics", "Maximum Hit Points"));
        Assert.Equal("Small Guns: 110% (77 points)", Assert.Single(robobrain.Sections, s => s.Title == "Skills")
            .Entries.Single().Items!.Select(item => item.Label + ": " + item.Value).First());
    }

    private static IEnumerable<int> Stored(FalloutItemDetails details)
    {
        return details switch
        {
            FalloutArmorStats a => [a.ArmorClass, .. a.Resistances, .. a.Thresholds, a.Perk, a.MaleArt, a.FemaleArt],
            FalloutContainerStats c => [c.Capacity, c.OpenFlags],
            FalloutDrugStats d =>
            [
                .. d.Statistics, .. d.Stages[0].Amounts, d.Stages[1].Minutes, .. d.Stages[1].Amounts,
                d.Stages[2].Minutes, .. d.Stages[2].Amounts, d.AddictionChance, d.AddictionPerk, d.AddictionDelay
            ],
            FalloutWeaponStats w =>
            [
                w.Animation, w.MinimumDamage, w.MaximumDamage, w.DamageType, w.Primary.Range, w.Secondary.Range,
                w.Projectile, w.MinimumStrength, w.Primary.ActionPoints, w.Secondary.ActionPoints,
                w.CriticalFailureTable, w.Perk, w.BurstRounds, w.Caliber, w.Ammunition, w.MagazineSize, w.SoundCode
            ],
            FalloutAmmunitionStats m =>
                [m.Caliber, m.Rounds, m.ArmorClassModifier, m.ResistanceModifier, m.Multiplier, m.Divisor],
            FalloutChargedItemStats g => [g.Ammunition, g.Caliber, g.Charges],
            FalloutKeyStats k => [k.Code],
            _ => throw new InvalidOperationException(details.GetType().Name)
        };
    }

    private static void Write(StringBuilder text, string tag, int line, IEnumerable<int> values)
    {
        text.Append(tag).Append(' ').Append(line.ToString(CultureInfo.InvariantCulture));
        foreach (var value in values)
        {
            text.Append(' ').Append(value.ToString(CultureInfo.InvariantCulture));
        }

        text.Append('\n');
    }

    private static (BethesdaGame Game, RecordCollection Records) Load(string build, bool throughTheApp = false)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var directory = RealAssetPaths.SampleDirectory(build);
        Assert.SkipWhen(directory is null, RealAssetPaths.SkipMessage(build));
        Assert.True(FalloutScriptInstall.TryLocate(directory, out var game, out var root), directory);
        var records = new RecordCollection { Game = game };
        if (throughTheApp)
        {
            FalloutInstallRecords.Populate(root, game, records, TestContext.Current.CancellationToken);
        }
        else
        {
            FalloutRecordSource.Populate(root, records, game, TestContext.Current.CancellationToken);
        }

        return (game, records);
    }

    private static RecordDetailModel View(RecordCollection records, uint formId)
    {
        var record = records.GenericRecords.Single(r => r.FormId == formId && r.RecordType == "FPRO");
        Assert.True(FalloutRecordDetailBuilder.TryBuild(record, records, records.CreateResolver(), out var model));
        return model!;
    }

    private static string Row(RecordDetailModel model, string section, string label)
    {
        var entry = Assert.Single(Assert.Single(model.Sections, s => s.Title == section).Entries,
            e => e.Label == label);
        return entry.Label + ": " + entry.Value;
    }
}
