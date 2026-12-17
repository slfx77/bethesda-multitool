using System.Globalization;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Formats.Fallout.Dialogue;
using BethesdaMultitool.Core.Games;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.Formats.Esm.Presentation;

/// <summary>
///     The statistics of a Fallout or Fallout 2 item or critter in the Records panel and <c>show</c>: the numbers
///     <see cref="FalloutItemStats" /> and <see cref="FalloutCritterStats" /> read, named from the install's own
///     message files (<c>PROTO.MSG</c>, <c>STAT.MSG</c>, <c>SKILL.MSG</c>, <c>PERK.MSG</c>, <c>EDITOR.MSG</c>), which
///     the view reads back from their records. A number no file names stays a number; what a prototype does not have
///     (a perk of -1, a chance of 0) has no row. A critter's statistics and skills are the ones the game works with;
///     a stored sum the game cuts down stands beside.
/// </summary>
internal static class FalloutPrototypeStatSections
{
    private const string PrototypeWords = "PROTO.MSG";
    private const string PerkWords = "PERK.MSG";
    private const string SkillWords = "SKILL.MSG";
    private const string StatisticWords = "STAT.MSG";

    private const int MaterialNames = 100;
    private const int ItemKindNames = 150;
    private const int SceneryKindNames = 200;
    private const int CaliberNames = 300;
    private const int BodyTypeNames = 400;
    private const int Fallout1KillTypeNames = 450;
    private const int Fallout2KillTypeNames = 1450;
    private const int PerkNames = 101;

    private const int AgeStatistic = 33;

    private static readonly string[] DamageTypes =
    [
        "Records_Fallout_Damage_Normal", "Records_Fallout_Damage_Laser", "Records_Fallout_Damage_Fire",
        "Records_Fallout_Damage_Plasma", "Records_Fallout_Damage_Electrical", "Records_Fallout_Damage_Emp",
        "Records_Fallout_Damage_Explosion"
    ];

    private static readonly string[] AttackModes =
    [
        "", "Records_Fallout_Attack_Punch", "Records_Fallout_Attack_Kick", "Records_Fallout_Attack_Swing",
        "Records_Fallout_Attack_Thrust", "Records_Fallout_Attack_Throw", "Records_Fallout_Attack_Single",
        "Records_Fallout_Attack_Burst", "Records_Fallout_Attack_Continuous"
    ];

    // What fallout2.exe does with a critter flag it tests; Fallout's critters hold no other than the first.
    private static readonly (uint Bit, string Key)[] CritterFlags =
    [
        (0x2, "Records_Fallout_Critter_NoBarter"), (0x20, "Records_Fallout_Critter_NoSteal"),
        (0x40, "Records_Fallout_Critter_NoDrop"), (0x100, "Records_Fallout_Critter_NoDecay"),
        (0x200, "Records_Fallout_Critter_NoHeal"), (0x400, "Records_Fallout_Critter_Invulnerable"),
        (0x800, "Records_Fallout_Critter_SolidBody"), (0x1000, "Records_Fallout_Critter_FixedDeath"),
        (0x2000, "Records_Fallout_Critter_LongReach"), (0x4000, "Records_Fallout_Critter_NoKnockback")
    ];

    /// <summary>The sections of a prototype record's statistics, none for a family without any.</summary>
    /// <param name="record">The prototype's record.</param>
    /// <param name="game">Fallout 1 or Fallout 2.</param>
    /// <param name="context">What the install's other records say.</param>
    /// <param name="strings">The catalog of the words.</param>
    /// <returns>The sections.</returns>
    internal static List<RecordDetailSection> Of(
        GenericEsmRecord record, BethesdaGame game, FalloutRecordListingContext context, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(strings);
        return record.Fields.GetValueOrDefault(FalloutRecordSource.StatisticsField) switch
        {
            FalloutItemStats item => [Item(item, strings), .. Details(item.Details, context, strings)],
            FalloutCritterStats critter => Critter(critter, game,
                record.Fields.GetValueOrDefault(FalloutRecordSource.AiPacketNameField) as string, context, strings),
            _ => []
        };
    }

    /// <summary>
    ///     The row of a prototype's item or scenery kind or of its material, by its name in <c>PROTO.MSG</c>.
    /// </summary>
    /// <param name="key">The field's key, which is its label.</param>
    /// <param name="value">The stored number.</param>
    /// <param name="family">The prototype's family.</param>
    /// <param name="context">What the install's other records say.</param>
    /// <returns>The row, or null for any other field.</returns>
    internal static RecordDetailEntry? KindOrMaterial(
        string key, object? value, object? family, FalloutRecordListingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var names = (key, family) switch
        {
            (FalloutRecordSource.KindField, nameof(FalloutProType.Item)) => ItemKindNames,
            (FalloutRecordSource.KindField, nameof(FalloutProType.Scenery)) => SceneryKindNames,
            (FalloutRecordSource.MaterialField, _) => MaterialNames,
            _ => -1
        };
        return names < 0 || value is not (int or uint)
            ? null
            : Named(key, context, PrototypeWords, names, Convert.ToInt32(value, CultureInfo.InvariantCulture));
    }

    private static RecordDetailSection Item(FalloutItemStats item, IStringCatalog s)
    {
        var entries = new List<RecordDetailEntry>
        {
            Row(s, "Records_Fallout_ItemSize", item.Size),
            Row(s, "Records_Fallout_Weight", item.Weight),
            Row(s, "Records_Fallout_Cost", item.Cost)
        };
        if (item.InventoryArt != -1)
        {
            entries.Add(Art(s, "Records_Fallout_InventoryArt", item.InventoryArt));
        }

        entries.Add(Sound(s, item.SoundCode));
        return Section(s, "Records_Fallout_Section_Item", entries);
    }

    private static List<RecordDetailSection> Details(
        FalloutItemDetails details, FalloutRecordListingContext context, IStringCatalog s)
    {
        return details switch
        {
            FalloutArmorStats armor => Armor(armor, context, s),
            FalloutContainerStats container => [Container(container, s)],
            FalloutDrugStats drug => [Drug(drug, context, s)],
            FalloutWeaponStats weapon => [Weapon(weapon, context, s)],
            FalloutAmmunitionStats ammunition => [Ammunition(ammunition, context, s)],
            FalloutChargedItemStats { Charges: > 0 } charged => [Charged(charged, context, s)],
            FalloutKeyStats { Code: not -1 } key =>
                [Section(s, "Records_Fallout_Section_Key", [Row(s, "Records_Fallout_KeyCode", key.Code)])],
            _ => []
        };
    }

    private static List<RecordDetailSection> Armor(
        FalloutArmorStats armor, FalloutRecordListingContext context, IStringCatalog s)
    {
        var entries = new List<RecordDetailEntry> { Row(s, "Records_Fallout_ArmorClass", armor.ArmorClass) };
        AddPerk(entries, armor.Perk, context, s);
        entries.Add(Art(s, "Records_Fallout_MaleArt", armor.MaleArt));
        entries.Add(Art(s, "Records_Fallout_FemaleArt", armor.FemaleArt));
        List<RecordDetailSection> sections = [Section(s, "Records_Fallout_Section_Armor", entries)];
        AddProtection(sections, type => armor.Thresholds[type], type => armor.Resistances[type], s);
        return sections;
    }

    private static RecordDetailSection Container(FalloutContainerStats container, IStringCatalog s)
    {
        var entries = new List<RecordDetailEntry> { Row(s, "Records_Fallout_Capacity", container.Capacity) };
        if (container.OpenFlags != 0)
        {
            entries.Add(RecordDetailHelpers.Scalar(s.GetString("Records_Fallout_OpenFlags"),
                Hex(container.OpenFlags)));
        }

        return Section(s, "Records_Fallout_Section_Container", entries);
    }

    private static RecordDetailSection Drug(
        FalloutDrugStats drug, FalloutRecordListingContext context, IStringCatalog s)
    {
        var effects = new List<RecordDetailListItem>();
        for (var i = 0; i < drug.Stages.Count; i++)
        {
            var changes = Changes(drug, drug.Stages[i], context, s);
            if (changes.Count > 0)
            {
                effects.Add(new RecordDetailListItem
                {
                    Label = i == 0
                        ? s.GetString("Records_Fallout_AtOnce")
                        : s.Format("Records_Fallout_After", Number(drug.Stages[i].Minutes, s)),
                    Value = string.Join(", ", changes)
                });
            }
        }

        var entries = new List<RecordDetailEntry>
        {
            effects.Count == 0
                ? RecordDetailHelpers.Scalar(s.GetString("Records_Fallout_Effects"),
                    s.GetString("Records_Fallout_NoEffect"))
                : new RecordDetailEntry
                {
                    Kind = RecordDetailEntryKind.List,
                    Label = s.GetString("Records_Fallout_Effects"),
                    Items = effects,
                    ExpandByDefault = true
                }
        };
        if (drug.AddictionChance > 0)
        {
            entries.Add(RecordDetailHelpers.Scalar(s.GetString("Records_Fallout_Addiction"),
                s.Format("Records_Fallout_AddictionValue",
                    NameOf(context, PerkWords, PerkNames, drug.AddictionPerk) ?? Number(drug.AddictionPerk, s),
                    Number(drug.AddictionChance, s), Number(drug.AddictionDelay, s))));
        }

        return Section(s, "Records_Fallout_Section_Drug", entries);
    }

    private static List<string> Changes(
        FalloutDrugStats drug, FalloutDrugStage stage, FalloutRecordListingContext context, IStringCatalog s)
    {
        var changes = new List<string>();
        var first = 0;
        if (drug.Statistics[0] == FalloutDrugStats.RandomAmount)
        {
            first = 2;
            if (stage.Amounts[0] != 0 || stage.Amounts[1] != 0)
            {
                changes.Add(s.Format("Records_Fallout_RandomChange", StatisticName(drug.Statistics[1], context, s),
                    Signed(stage.Amounts[0], s), Signed(stage.Amounts[1], s)));
            }
        }

        for (var i = first; i < drug.Statistics.Count; i++)
        {
            if (drug.Statistics[i] >= 0 && stage.Amounts[i] != 0)
            {
                changes.Add(StatisticName(drug.Statistics[i], context, s) + " " + Signed(stage.Amounts[i], s));
            }
        }

        return changes;
    }

    private static RecordDetailSection Weapon(
        FalloutWeaponStats weapon, FalloutRecordListingContext context, IStringCatalog s)
    {
        var entries = new List<RecordDetailEntry>
        {
            RecordDetailHelpers.Scalar(s.GetString("Records_Fallout_Damage"),
                s.Format("Records_Fallout_DamageValue", Number(weapon.MinimumDamage, s),
                    Number(weapon.MaximumDamage, s), DamageType(weapon.DamageType, s)))
        };
        AddAttack(entries, "Records_Fallout_PrimaryAttack", weapon, weapon.Primary, context, s);
        AddAttack(entries, "Records_Fallout_SecondaryAttack", weapon, weapon.Secondary, context, s);
        entries.Add(Row(s, "Records_Fallout_MinimumStrength", weapon.MinimumStrength));
        entries.Add(Row(s, "Records_Fallout_Hands", weapon.IsTwoHanded ? 2 : 1));
        AddPerk(entries, weapon.Perk, context, s);
        AddCaliber(entries, weapon.Caliber, context, s);
        AddPrototype(entries, "Records_Fallout_Ammunition", weapon.Ammunition, context, s);
        if (weapon.MagazineSize > 0)
        {
            entries.Add(Row(s, "Records_Fallout_Magazine", weapon.MagazineSize));
        }

        AddPrototype(entries, "Records_Fallout_Projectile", weapon.Projectile, context, s);
        entries.Add(Row(s, "Records_Fallout_CriticalFailures", weapon.CriticalFailureTable));
        entries.Add(Row(s, "Records_Fallout_WeaponAnimation", weapon.Animation));
        entries.Add(Sound(s, weapon.SoundCode));
        return Section(s, "Records_Fallout_Section_Weapon", entries);
    }

    private static void AddAttack(
        List<RecordDetailEntry> entries, string label, FalloutWeaponStats weapon, FalloutAttack attack,
        FalloutRecordListingContext context, IStringCatalog s)
    {
        if (attack.Mode == 0)
        {
            return;
        }

        var mode = attack.Mode < AttackModes.Length ? s.GetString(AttackModes[attack.Mode]) : Number(attack.Mode, s);
        var skill = weapon.SkillOf(attack);
        var text = s.Format("Records_Fallout_AttackValue", mode,
            NameOf(context, SkillWords, FalloutScriptNames.NameBase, skill) ?? Number(skill, s),
            Number(attack.Range, s), Number(attack.ActionPoints, s));
        if (attack.Mode == FalloutAttack.Burst)
        {
            text = s.Format("Records_Fallout_BurstValue", text, Number(weapon.BurstRounds, s));
        }

        entries.Add(RecordDetailHelpers.Scalar(s.GetString(label), text));
    }

    private static RecordDetailSection Ammunition(
        FalloutAmmunitionStats ammunition, FalloutRecordListingContext context, IStringCatalog s)
    {
        var entries = new List<RecordDetailEntry>();
        AddCaliber(entries, ammunition.Caliber, context, s);
        entries.Add(Row(s, "Records_Fallout_Rounds", ammunition.Rounds));
        entries.Add(RecordDetailHelpers.Scalar(s.GetString("Records_Fallout_ArmorClassModifier"),
            Signed(ammunition.ArmorClassModifier, s)));
        entries.Add(RecordDetailHelpers.Scalar(s.GetString("Records_Fallout_ResistanceModifier"),
            Signed(ammunition.ResistanceModifier, s)));
        entries.Add(RecordDetailHelpers.Scalar(s.GetString("Records_Fallout_DamageFactor"),
            Number(ammunition.Multiplier, s) + "/" + Number(ammunition.Divisor, s)));
        return Section(s, "Records_Fallout_Section_Ammunition", entries);
    }

    private static RecordDetailSection Charged(
        FalloutChargedItemStats charged, FalloutRecordListingContext context, IStringCatalog s)
    {
        var entries = new List<RecordDetailEntry> { Row(s, "Records_Fallout_Charges", charged.Charges) };
        AddCaliber(entries, charged.Caliber, context, s);
        AddPrototype(entries, "Records_Fallout_Ammunition", charged.Ammunition, context, s);
        return Section(s, "Records_Fallout_Section_Charges", entries);
    }

    private static List<RecordDetailSection> Critter(
        FalloutCritterStats critter, BethesdaGame game, string? packet, FalloutRecordListingContext context,
        IStringCatalog s)
    {
        var creature = new List<RecordDetailEntry>
        {
            Named(s.GetString("Records_Fallout_KillType"), context, PrototypeWords,
                game == BethesdaGame.Fallout2 ? Fallout2KillTypeNames : Fallout1KillTypeNames, critter.KillType),
            Named(s.GetString("Records_Fallout_BodyType"), context, PrototypeWords, BodyTypeNames, critter.BodyType),
            packet is null
                ? Row(s, "Records_Fallout_AiPacket", critter.AiPacket)
                : RecordDetailHelpers.CodedScalar(s.GetString("Records_Fallout_AiPacket"),
                    Number(critter.AiPacket, s), packet),
            Row(s, "Records_Fallout_Team", critter.Team),
            Row(s, "Records_Fallout_Experience", critter.Experience)
        };
        if (critter.DamageType is { } damage)
        {
            creature.Add(RecordDetailHelpers.Scalar(s.GetString("Records_Fallout_DamageType"),
                DamageType(damage, s)));
        }

        if (critter.HeadArt != -1)
        {
            creature.Add(Art(s, "Records_Fallout_HeadArt", critter.HeadArt));
        }

        if (critter.Flags != 0)
        {
            creature.Add(FlagRow(critter.Flags, s));
        }

        List<RecordDetailSection> sections =
        [
            Section(s, "Records_Fallout_Section_Creature", creature),
            Section(s, "Records_Fallout_Section_Statistics", Statistics(critter, game, context, s))
        ];
        AddProtection(sections,
            type => critter.Statistic(game, FalloutCritterStats.FirstThreshold + type),
            type => critter.Statistic(game, FalloutCritterStats.FirstResistance + type), s);
        sections.Add(Section(s, "Records_Fallout_Section_Skills", [Skills(critter, game, context, s)]));
        return sections;
    }

    // The damage statistics have a section of their own, and one that is 0 says nothing but in the first ten (the
    // seven attributes, Hit Points, Action Points and Armor Class), the age and the gender.
    private static List<RecordDetailEntry> Statistics(
        FalloutCritterStats critter, BethesdaGame game, FalloutRecordListingContext context, IStringCatalog s)
    {
        var entries = new List<RecordDetailEntry>();
        for (var i = 0; i < FalloutCritterStats.StatisticCount; i++)
        {
            var stored = critter.Stored(i);
            if (i is >= FalloutCritterStats.FirstThreshold and < FalloutCritterStats.FirstResistance + 7 ||
                (i is > 9 and < AgeStatistic && stored == 0))
            {
                continue;
            }

            var used = critter.Statistic(game, i);
            var text = Number(used, s);
            if (i == FalloutScriptNames.GenderStat)
            {
                text = context.GameMessage("EDITOR.MSG", FalloutScriptNames.MaleMessage + used) ?? text;
            }

            entries.Add(RecordDetailHelpers.Scalar(StatisticName(i, context, s),
                used == stored ? text : s.Format("Records_Fallout_StoredValue", text, Number(stored, s))));
        }

        return entries;
    }

    private static RecordDetailEntry Skills(
        FalloutCritterStats critter, BethesdaGame game, FalloutRecordListingContext context, IStringCatalog s)
    {
        return new RecordDetailEntry
        {
            Kind = RecordDetailEntryKind.List,
            Label = s.GetString("Records_Fallout_Section_Skills"),
            Items =
            [
                .. Enumerable.Range(0, FalloutCritterStats.SkillCount).Select(skill => new RecordDetailListItem
                {
                    Label = NameOf(context, SkillWords, FalloutScriptNames.NameBase, skill) ?? Number(skill, s),
                    Value = s.Format("Records_Fallout_SkillValue", Number(critter.Skill(game, skill), s),
                        Number(critter.SkillPoints[skill], s))
                })
            ]
        };
    }

    private static RecordDetailEntry FlagRow(uint flags, IStringCatalog s)
    {
        var words = new List<string>();
        foreach (var (bit, key) in CritterFlags)
        {
            if ((flags & bit) != 0)
            {
                words.Add(s.GetString(key));
                flags &= ~bit;
            }
        }

        if (flags != 0)
        {
            words.Add(s.Format("Records_Fallout_OtherBits", ClassicRecordViewBuilder.Hex(flags)));
        }

        return RecordDetailHelpers.Scalar(s.GetString("Records_Fallout_CritterFlags"), string.Join(", ", words));
    }

    // A row a damage type whose threshold or resistance is not 0; no section when none is.
    private static void AddProtection(
        List<RecordDetailSection> sections, Func<int, int> threshold, Func<int, int> resistance, IStringCatalog s)
    {
        var entries = new List<RecordDetailEntry>();
        for (var type = 0; type < DamageTypes.Length; type++)
        {
            if (threshold(type) != 0 || resistance(type) != 0)
            {
                entries.Add(RecordDetailHelpers.Scalar(DamageType(type, s),
                    s.Format("Records_Fallout_ProtectionValue", Number(threshold(type), s),
                        Number(resistance(type), s))));
            }
        }

        if (entries.Count > 0)
        {
            sections.Add(Section(s, "Records_Fallout_Section_Protection", entries));
        }
    }

    private static void AddPerk(
        List<RecordDetailEntry> entries, int perk, FalloutRecordListingContext context, IStringCatalog s)
    {
        if (perk >= 0)
        {
            entries.Add(Named(s.GetString("Records_Fallout_Perk"), context, PerkWords, PerkNames, perk));
        }
    }

    private static void AddCaliber(
        List<RecordDetailEntry> entries, int caliber, FalloutRecordListingContext context, IStringCatalog s)
    {
        if (caliber != 0)
        {
            entries.Add(Named(s.GetString("Records_Fallout_Caliber"), context, PrototypeWords, CaliberNames,
                caliber));
        }
    }

    private static void AddPrototype(
        List<RecordDetailEntry> entries, string label, int prototype, FalloutRecordListingContext context,
        IStringCatalog s)
    {
        if (prototype <= 0)
        {
            return;
        }

        entries.Add(context.PrototypeRecord((uint)prototype) is { } target
            ? new RecordDetailEntry
            {
                Kind = RecordDetailEntryKind.Link,
                Label = s.GetString(label),
                Value = target.FullName ?? target.EditorId,
                LinkedFormId = target.FormId
            }
            : RecordDetailHelpers.Scalar(s.GetString(label), Hex(prototype)));
    }

    private static RecordDetailEntry Named(
        string label, FalloutRecordListingContext context, string file, int firstName, int value)
    {
        var code = value.ToString(CultureInfo.InvariantCulture);
        return NameOf(context, file, firstName, value) is { } name
            ? RecordDetailHelpers.CodedScalar(label, code, name)
            : RecordDetailHelpers.Scalar(label, code);
    }

    private static string? NameOf(FalloutRecordListingContext context, string file, int firstName, int value)
    {
        return value < 0 ? null : context.GameMessage(file, firstName + value);
    }

    private static string StatisticName(int statistic, FalloutRecordListingContext context, IStringCatalog s)
    {
        return NameOf(context, StatisticWords, FalloutScriptNames.NameBase, statistic) ??
               s.Format("Records_Fallout_StatisticNumber", Number(statistic, s));
    }

    private static string DamageType(int type, IStringCatalog s)
    {
        return type >= 0 && type < DamageTypes.Length ? s.GetString(DamageTypes[type]) : Number(type, s);
    }

    private static RecordDetailEntry Sound(IStringCatalog s, int code)
    {
        return RecordDetailHelpers.Scalar(s.GetString("Records_Fallout_SoundCode"),
            code is > 0x20 and < 0x7F ? new string((char)code, 1) : Number(code, s));
    }

    private static RecordDetailEntry Art(IStringCatalog s, string label, int art)
    {
        return RecordDetailHelpers.Scalar(s.GetString(label), Hex(art)) with { IsAdvanced = true };
    }

    private static RecordDetailEntry Row(IStringCatalog s, string label, int value)
    {
        return RecordDetailHelpers.Scalar(s.GetString(label), Number(value, s));
    }

    private static string Hex(int value)
    {
        return ClassicRecordViewBuilder.Hex(unchecked((uint)value));
    }

    private static string Number(int value, IStringCatalog s)
    {
        return value.ToString(s.Culture);
    }

    private static string Signed(int value, IStringCatalog s)
    {
        return value.ToString("+0;-0;0", s.Culture);
    }

    private static RecordDetailSection Section(IStringCatalog s, string title, List<RecordDetailEntry> entries)
    {
        return new RecordDetailSection { Title = s.GetString(title), Entries = entries };
    }
}
