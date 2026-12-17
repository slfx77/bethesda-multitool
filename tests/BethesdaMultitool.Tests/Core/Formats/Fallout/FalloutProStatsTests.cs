using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Games;
using Xunit;
using P = BethesdaMultitool.Tests.Core.Formats.Fallout.FalloutPrototypeBytes;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout;

/// <summary>
///     The statistics behind a Fallout prototype's material (F12-PRO-STATS): every number at its own place, and what
///     the two games make of a critter's statistics and skills. The shipped prototypes: FalloutProStatsRetailTests.
/// </summary>
public sealed class FalloutProStatsTests
{
    private static readonly int[] Common = [3, 5, 250, 0x07000044];

    [Fact]
    public void AnItemsNumbersStartBehindItsOneByteSoundCode()
    {
        // Near miss: a four-byte sound code moves the ammunition's numbers three bytes on (caliber 0x0800000C).
        var item = FalloutItemStats.Read(P.Item(29, 4, 0, Common, (byte)'0', [8, 24, -5, 25, 2, 1]))!;

        Assert.Equal((3, 5, 250, 0x07000044, '0'), (item.Size, item.Weight, item.Cost, item.InventoryArt,
            (char)item.SoundCode));
        Assert.Equal(new FalloutAmmunitionStats(8, 24, -5, 25, 2, 1), item.Details);
    }

    [Fact]
    public void ArmorStoresItsResistancesBeforeItsThresholds()
    {
        // Near miss: the two blocks the other way round, the order the game shows them in (threshold/resistance).
        var armor = Assert.IsType<FalloutArmorStats>(FalloutItemStats.Read(P.Item(1, 0, 0, Common, 48,
            [15, 25, 26, 27, 28, 29, 500, 30, 2, 3, 4, 5, 6, 7, 8, 62, 0x0100000A, 0x01000003]))!.Details);

        Assert.Equal(15, armor.ArmorClass);
        Assert.Equal([25, 26, 27, 28, 29, 500, 30], armor.Resistances);
        Assert.Equal([2, 3, 4, 5, 6, 7, 8], armor.Thresholds);
        Assert.Equal((62, 0x0100000A, 0x01000003), (armor.Perk, armor.MaleArt, armor.FemaleArt));
    }

    [Fact]
    public void ADrugKeepsItsThreeStagesWithTheirTimes()
    {
        var drug = Assert.IsType<FalloutDrugStats>(FalloutItemStats.Read(P.Item(53, 2, 0, Common, 48,
            [4, 1, 3, 12, 13, 14, 1440, -4, -5, -6, 5760, 7, 8, 9, 15, 55, 10080]))!.Details);

        Assert.Equal([4, 1, 3], drug.Statistics);
        Assert.Equal([0, 1440, 5760], drug.Stages.Select(stage => stage.Minutes));
        Assert.Equal([12, 13, 14, -4, -5, -6, 7, 8, 9], drug.Stages.SelectMany(stage => stage.Amounts));
        Assert.Equal((15, 55, 10080), (drug.AddictionChance, drug.AddictionPerk, drug.AddictionDelay));
    }

    [Fact]
    public void AWeaponTakesItsAttacksFromTheExtendedFlags()
    {
        // The 10mm SMG of both games: extended flags 0x76, single shot and burst. The two ranges stand together and
        // the two action point costs three numbers on. Near miss: the modes read from the high bits, or exchanged.
        var weapon = Weapon(0x76, 0);

        Assert.Equal(new FalloutAttack(6, 25, 5), weapon.Primary);
        Assert.Equal(new FalloutAttack(7, 20, 6), weapon.Secondary);
        Assert.Equal((6, 5, 12, 0), (weapon.Animation, weapon.MinimumDamage, weapon.MaximumDamage, weapon.DamageType));
        Assert.Equal((-1, 4, 2, 58), (weapon.Projectile, weapon.MinimumStrength, weapon.CriticalFailureTable,
            weapon.Perk));
        Assert.Equal((10, 8, 29, 30, 'D'), (weapon.BurstRounds, weapon.Caliber, weapon.Ammunition,
            weapon.MagazineSize, (char)weapon.SoundCode));
        Assert.False(weapon.IsTwoHanded);
        Assert.True(Weapon(0x276, 0).IsTwoHanded);
    }

    [Theory]
    [InlineData(0x1u, 0, 3)] // punch: Unarmed
    [InlineData(0x2u, 0, 3)] // kick: Unarmed
    [InlineData(0x3u, 0, 4)] // swing: Melee Weapons
    [InlineData(0x4u, 4, 4)] // thrust with a cattle prod: still Melee Weapons
    [InlineData(0x5u, 3, 5)] // a plasma grenade: Throwing
    [InlineData(0x6u, 0, 0)] // a pistol: Small Guns
    [InlineData(0x6u, 1, 2)] // a laser pistol: Energy Weapons
    [InlineData(0x106u, 3, 2)] // the damage decides before the flag
    [InlineData(0x106u, 6, 1)] // a rocket launcher: Big Guns
    [InlineData(0x108u, 2, 1)] // a flamer: fire is no energy
    [InlineData(0x0u, 1, -1)]
    public void AnAttacksSkillFollowsItsModeAndDamage(uint flags, int damage, int skill)
    {
        var weapon = Weapon(flags, damage);

        Assert.Equal(skill, weapon.SkillOf(weapon.Primary));
    }

    [Fact]
    public void ContainersChargedItemsAndKeysKeepTheirNumbers()
    {
        Assert.Equal(new FalloutContainerStats(150, 8),
            FalloutItemStats.Read(P.Item(46, 1, 0, Common, 48, [150, 8]))!.Details);
        Assert.Equal(new FalloutChargedItemStats(38, 3, 200),
            FalloutItemStats.Read(P.Item(52, 5, 0, Common, 48, [38, 3, 200]))!.Details);
        Assert.Equal(new FalloutKeyStats(-1), FalloutItemStats.Read(P.Item(82, 6, 0, Common, 48, [-1]))!.Details);
    }

    [Fact]
    public void ACrittersBlocksStandInOrderAndTheDamageTypeOnlyInTheLongerRecord()
    {
        int[] numbers = [-1, 57, 5, 0x4060, .. Enumerable.Range(1000, 35), .. Enumerable.Range(2000, 35),
            .. Enumerable.Range(3000, 18), 2, 300, 10];
        var shorter = FalloutCritterStats.Read(P.Critter(79, numbers))!;
        var longer = FalloutCritterStats.Read(P.Critter(79, [.. numbers, 3]))!;

        Assert.Equal((-1, 57, 5, 0x4060u), (shorter.HeadArt, shorter.AiPacket, shorter.Team, shorter.Flags));
        Assert.Equal(Enumerable.Range(1000, 35), shorter.Base);
        Assert.Equal(Enumerable.Range(2000, 35), shorter.Bonus);
        Assert.Equal(Enumerable.Range(3000, 18), shorter.SkillPoints);
        Assert.Equal((2, 300, 10), (shorter.BodyType, shorter.Experience, shorter.KillType));
        Assert.Null(shorter.DamageType);
        Assert.Equal(3, longer.DamageType);
        Assert.Null(FalloutItemStats.Read(P.Critter(79, numbers)));
        Assert.Null(FalloutCritterStats.Read(P.Item(82, 6, 0, Common, 48, [-1])));
    }

    [Theory]
    [InlineData(BethesdaGame.Fallout1, 0, 12, 10)] // an attribute ends at 10
    [InlineData(BethesdaGame.Fallout1, 0, -3, 1)]
    [InlineData(BethesdaGame.Fallout1, 29, 500, 100)] // the EMP resistance nearly every critter stores
    [InlineData(BethesdaGame.Fallout1, 28, 500, 90)]
    [InlineData(BethesdaGame.Fallout2, 24, 500, 90)]
    [InlineData(BethesdaGame.Fallout1, 7, 2000, 2000)] // Fallout sets no end to Hit Points, Fallout 2 does
    [InlineData(BethesdaGame.Fallout2, 7, 2000, 999)]
    [InlineData(BethesdaGame.Fallout1, 16, -20, 0)]
    [InlineData(BethesdaGame.Fallout2, 16, -20, -20)]
    [InlineData(BethesdaGame.Fallout1, 31, 100, 100)]
    [InlineData(BethesdaGame.Fallout2, 31, 100, 95)]
    [InlineData(BethesdaGame.Fallout2, 10, 5000, 5000)]
    public void AStatisticIsHeldWithinTheGamesLimits(BethesdaGame game, int statistic, int stored, int used)
    {
        var critter = Critter(critter => critter[4 + statistic] = stored - 7, critter => critter[39 + statistic] = 7);

        Assert.Equal(stored, critter.Stored(statistic));
        Assert.Equal(used, critter.Statistic(game, statistic));
    }

    [Theory]
    [InlineData(BethesdaGame.Fallout1, 0, 51)] // Small Guns: 35 + Agility 6 + 10 points
    [InlineData(BethesdaGame.Fallout2, 0, 39)] // 5 + 4 x Agility + 10 points
    [InlineData(BethesdaGame.Fallout1, 3, 70)] // Unarmed: 65 + half of Agility 6 and Strength 5, rounded down
    [InlineData(BethesdaGame.Fallout2, 3, 52)] // 30 + 2 x (Agility + Strength)
    [InlineData(BethesdaGame.Fallout1, 17, 200)] // Outdoorsman with 290 points stops at 200 and 300
    [InlineData(BethesdaGame.Fallout2, 17, 300)]
    public void ASkillIsTheLevelTheGameFinds(BethesdaGame game, int skill, int level)
    {
        var critter = Critter(critter =>
        {
            int[] attributes = [5, 6, 7, 8, 9, 6, 4];
            attributes.CopyTo(critter, 4);
            critter[74] = 10;
            critter[74 + 17] = 290;
        });

        Assert.Equal(level, critter.Skill(game, skill));
    }

    [Fact]
    public void ACombatPacketsNameIsItsSection()
    {
        // Both games' files: Fallout's starts with comments that mention packet_num, Fallout 2's has no spaces.
        // Near misses: the comment's number taken, a section's later lines giving the next section's name.
        const string text = "; packet_num = 7 DO NOT CHANGE\r\n[Player AI]\r\npacket_num\t= 0 ; dude\r\n" +
                            "aggression=10\r\n[Empty]\r\naggression=5\r\n[Addict - Wimpy]\r\npacket_num=179\r\n" +
                            "[Again]\r\npacket_num=179\r\n";

        var names = FalloutAiPackets.Parse(text);

        Assert.Equal([0, 179], names.Keys.Order());
        Assert.Equal(("Player AI", "Addict - Wimpy"), (names[0], names[179]));
    }

    private static FalloutWeaponStats Weapon(uint flags, int damage)
    {
        return Assert.IsType<FalloutWeaponStats>(FalloutItemStats.Read(P.Item(9, 3, flags, Common, 48,
            [6, 5, 12, damage, 25, 20, -1, 4, 5, 6, 2, 58, 10, 8, 29, 30], (byte)'D'))!.Details);
    }

    private static FalloutCritterStats Critter(params Action<int[]>[] changes)
    {
        var numbers = new int[96];
        foreach (var change in changes)
        {
            change(numbers);
        }

        return FalloutCritterStats.Read(P.Critter(1, numbers))!;
    }
}
