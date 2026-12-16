namespace BethesdaMultitool.Core.Formats.SaveGame.Plugin;

/// <summary>
///     The names the games give their own actor values, by number, read from the programs
///     (<c>ActorValue::RegisterActorValues</c>). Fallout 4's numbers are also record IDs: 0x2BC is number 0. Its plugin
///     holds only some of these records, and where it does their editor IDs are the same names.
/// </summary>
internal static class PluginActorValueNames
{
    /// <summary>The record ID of Fallout 4's actor value 0.</summary>
    public const uint FirstRecord = 0x2BC;

    private static readonly string[] Skyrim = Split(
        """
        Aggression,Confidence,Energy,Morality,Mood,Assistance,OneHanded,TwoHanded,Marksman,Block,Smithing,
        HeavyArmor,LightArmor,Pickpocket,Lockpicking,Sneak,Alchemy,Speechcraft,Alteration,Conjuration,Destruction,
        Illusion,Restoration,Enchanting,Health,Magicka,Stamina,HealRate,MagickaRate,StaminaRate,SpeedMult,
        InventoryWeight,CarryWeight,CritChance,MeleeDamage,UnarmedDamage,Mass,VoicePoints,VoiceRate,DamageResist,
        PoisonResist,FireResist,ElectricResist,FrostResist,MagicResist,DiseaseResist,PerceptionCondition,
        EnduranceCondition,LeftAttackCondition,RightAttackCondition,LeftMobilityCondition,RightMobilityCondition,
        BrainCondition,Paralysis,Invisibility,NightEye,DetectLifeRange,WaterBreathing,WaterWalking,
        IgnoreCrippledLimbs,Fame,Infamy,JumpingBonus,WardPower,RightItemCharge,ArmorPerks,ShieldPerks,
        WardDeflection,Variable01,Variable02,Variable03,Variable04,Variable05,Variable06,Variable07,Variable08,
        Variable09,Variable10,BowSpeedBonus,FavorActive,FavorsPerDay,FavorsPerDayTimer,LeftItemCharge,AbsorbChance,
        Blindness,WeaponSpeedMult,ShoutRecoveryMult,BowStaggerBonus,Telekinesis,FavorPointsBonus,
        LastBribedIntimidated,LastFlattered,MovementNoiseMult,BypassVendorStolenCheck,BypassVendorKeywordCheck,
        WaitingForPlayer,OneHandedMod,TwoHandedMod,MarksmanMod,BlockMod,SmithingMod,HeavyArmorMod,LightArmorMod,
        PickPocketMod,LockpickingMod,SneakMod,AlchemyMod,SpeechcraftMod,AlterationMod,ConjurationMod,DestructionMod,
        IllusionMod,RestorationMod,EnchantingMod,OneHandedSkillAdvance,TwoHandedSkillAdvance,MarksmanSkillAdvance,
        BlockSkillAdvance,SmithingSkillAdvance,HeavyArmorSkillAdvance,LightArmorSkillAdvance,PickPocketSkillAdvance,
        LockpickingSkillAdvance,SneakSkillAdvance,AlchemySkillAdvance,SpeechcraftSkillAdvance,
        AlterationSkillAdvance,ConjurationSkillAdvance,DestructionSkillAdvance,IllusionSkillAdvance,
        RestorationSkillAdvance,EnchantingSkillAdvance,LeftWeaponSpeedMult,DragonSouls,CombatHealthRegenMult,
        OneHandedPowerMod,TwoHandedPowerMod,MarksmanPowerMod,BlockPowerMod,SmithingPowerMod,HeavyArmorPowerMod,
        LightArmorPowerMod,PickPocketPowerMod,LockpickingPowerMod,SneakPowerMod,AlchemyPowerMod,SpeechcraftPowerMod,
        AlterationPowerMod,ConjurationPowerMod,DestructionPowerMod,IllusionPowerMod,RestorationPowerMod,
        EnchantingPowerMod,DragonRend,AttackDamageMult,HealRateMult,MagickaRateMult,StaminaRateMult,DEPRECATED01,
        DEPRECATED02,DEPRECATED03,DEPRECATED04,DEPRECATED05,ReflectDamage
        """);

    // Fallout 4 registers no value 4 and no value 144.
    private static readonly string[] Fallout4 = Split(
        """
        Aggression,Confidence,Energy,Morality,,Assistance,Strength,Perception,Endurance,Charisma,Intelligence,
        Agility,Luck,Experience,AttackConditionAlt1,AttackConditionAlt2,IdleChatterTimeMin,IdleChatterTimeMax,
        RotationSpeedCondition,AttackConditionAlt3,WorkshopPowerConnection,WorkshopID,AnimationMult,
        WeapReloadSpeedMult,Health,ActionPoints,UnusedStamina,HealRate,ActionPointsRate,ConditionRate,SpeedMult,
        RadsRate,CarryWeight,CritChance,MeleeDamage,UnarmedDamage,Mass,Rads,VoiceRate,DamageResist,PoisonResist,
        FireResist,ElectricResist,FrostResist,MagicResist,RadResistIngestion,RadResistExposure,EnergyResist,
        Suspicious,BloodyMess,RadHealthMax,PowerArmorHeadCondition,PowerArmorTorsoCondition,
        PowerArmorLeftArmCondition,Paralysis,Invisibility,NightEye,DetectLifeRange,WaterBreathing,WaterWalking,
        IgnoreCrippledLimbs,Fame,Infamy,JumpingBonus,WardPower,RightItemCharge,ArmorPerks,ShieldPerks,
        WardDeflection,Variable01,Variable02,Variable03,Variable04,Variable05,Variable06,Variable07,Variable08,
        Variable09,Variable10,BowSpeedBonus,FavorActive,FavorsPerDay,FavorsPerDayTimer,LeftItemCharge,AbsorbChance,
        Blindness,WeaponSpeedMult,ShoutRecoveryMult,BowStaggerBonus,Telekinesis,FavorPointsBonus,
        LastBribedIntimidated,LastFlattered,MovementNoiseMult,BypassVendorStolenCheck,BypassVendorKeywordCheck,
        WaitingForPlayer,SkillMagAV01,SkillMagAV02,SkillMagAV03,SkillMagAV04,SkillMagAV05,SkillMagAV06,SkillMagAV07,
        SkillMagAV08,SkillMagAV09,SkillMagAV10,SkillMagAV11,SkillMagAV12,SkillMagAV13,SkillMagAV14,SkillMagAV15,
        KARMA,Deafness,PowerGenerated,PowerRadiation,PowerRequired,Food,Water,Safety,Bed,Happiness,Artillery,
        WorkshopItemOverlap,LogicOperation,WorkshopItemClampDirection,WorkshopItemZOffset,WorkshopActorWounded,
        WorkshopPlayerOwned,WorkshopStackableItem,WorkshopSnapPointRadius,WorkshopAnythingIsGround,
        IgnorePlayerWhileFrenzied,LeftWeaponSpeedMult,DragonSouls,CombatHealthRegenMult,FollowerState,
        FollowerDistance,FollowerStance,FollowerStanceAllowCombatOverride,WorkshopCurrentTriangles,
        WorkshopMaxTriangles,WorkshopCurrentDraws,WorkshopMaxDraws,,WorkshopIgnoreSimpleIntersections,
        WorkshopAllowUnsupportedStacking,Fatigue,FatigueAPMax,FatigueRate,FatigueRateMult,LogicOutput,
        WorkshopSnapTransmitsPower,RadsRateMult,DragonRend,AttackDamageMult,HealRateMult,ActionPointsRateMult,
        ConditionRateMult,AimStability,PowerArmorBattery,PowerArmorRightArmCondition,PowerArmorLeftLegCondition,
        ReflectDamage,CraftingAbilityGeneral,CraftingAbilityExplosives,CraftingAbilityGuns,CraftingAbilityMechanics,
        CraftingAbilityMedicine,CraftingAbilityMelee,CraftingAbilityScience,CraftingAbilitySurvival,
        ComponentUsageMultChemical,ComponentUsageMultMetallic,ComponentUsageMultOrganic,ComponentUsageMultTechnical,
        PerceptionCondition,EnduranceCondition,LeftAttackCondition,RightAttackCondition,LeftMobilityCondition,
        RightMobilityCondition,BrainCondition,AvailableCondition1,AvailableCondition2,AvailableCondition3,
        One Handed Weapons,Two Handed Weapons,Marksman,Block,Smithing,Heavy Armor,Light Armor,PickPocket,
        Lockpicking,Sneak,Alchemy,Speechcraft,Alteration,Conjuration,Destruction,Illusion,Restoration,Enchanting,
        PowerArmorRightLegCondition,VANSPerk
        """);

    public static string? Find(bool isSkyrim, uint number)
    {
        var names = isSkyrim ? Skyrim : Fallout4;
        return number < names.Length && names[number].Length > 0 ? names[number] : null;
    }

    private static string[] Split(string names) => names.ReplaceLineEndings("").Split(',');
}
