using BethesdaMultitool.Core.Formats.Esm.RecordModel.Schema;

namespace BethesdaMultitool.Core.Formats.Tes3;

/// <summary>
///     The TES3 schema's named enums and flags. Tes3Schema.g.cs names them by xEdit's symbol (<c>EnumRefName</c>,
///     such as wbSkillEnum) and the generator writes no table for them, so a class's attributes and skills, a spell's
///     effects and a faction's attributes showed as bare numbers. <see cref="Apply" /> gives each such field its
///     table, as the views show a value: its meaning and its number.
///     <para>
///         The skill, attribute, specialization and magic effect indexes are Morrowind.exe's: its game-setting table
///         holds sSkillBlock to sSkillHandtohand, sAttributeStrength to sAttributeLuck, sSpecializationCombat to
///         sSpecializationStealth and sEffectWaterBreathing to sEffectSummonCreature05 in index order, and the game
///         names an index by that setting's text. The skill and attribute names are <see cref="Tes3RecordLabels" />'
///         (they equal the settings' text but for Hand-to-Hand, the game's Hand-to-hand); the effect names are the
///         settings' text as the last English master leaves it (Bloodmoon.esm names 138 to 140; 141 and 142 keep
///         their setting ids as text, which the game shows). -1 is no skill, attribute or effect (None), as in xEdit.
///         Measured by TES3-CODED-VALUES/oracle/mw_coded_values_oracle.py over the Steam Morrowind.exe and its three
///         masters.
///     </para>
///     <para>
///         A response's conditions (INFO SCVR) store characters: the position '0' to '5', the type '1' to 'C', two
///         code characters (a function's number, a variable's kind such as "sX", or the pair a type fixes, such as
///         "JX") and the operator '0' to '5'. They are named as the response view's Conditions section names them
///         (<see cref="Tes3RecordLabels.FormatCondition" />); a pair that is no function shows its two characters.
///         Each condition's value is the INTV or FLTV subrecord after it, whichever is stored: every one of the
///         36,656 conditions of the three masters has exactly one.
///     </para>
///     <para>
///         The schema's NPC_ NPDT skill names come from xEdit, which swaps 24 and 25 there; the 27 bytes are stored
///         in index order (24 Mercantile, 25 Speechcraft), so <see cref="Apply" /> names them from
///         <see cref="Tes3RecordLabels.Skills" />.
///     </para>
/// </summary>
internal static class Tes3NamedEnums
{
    /// <summary>The 143 magic effects in index order, named by their sEffect game settings.</summary>
    internal static readonly string[] MagicEffects =
    [
        "Water Breathing", "Swift Swim", "Water Walking", "Shield", "Fire Shield", "Lightning Shield",
        "Frost Shield", "Burden", "Feather", "Jump", "Levitate", "SlowFall", "Lock", "Open", "Fire Damage",
        "Shock Damage", "Frost Damage", "Drain Attribute", "Drain Health", "Drain Magicka", "Drain Fatigue",
        "Drain Skill", "Damage Attribute", "Damage Health", "Damage Magicka", "Damage Fatigue", "Damage Skill",
        "Poison", "Weakness to Fire", "Weakness to Frost", "Weakness to Shock", "Weakness to Magicka",
        "Weakness to Common Disease", "Weakness to Blight Disease", "Weakness to Corprus Disease",
        "Weakness to Poison", "Weakness to Normal Weapons", "Disintegrate Weapon", "Disintegrate Armor",
        "Invisibility", "Chameleon", "Light", "Sanctuary", "Night Eye", "Charm", "Paralyze", "Silence", "Blind",
        "Sound", "Calm Humanoid", "Calm Creature", "Frenzy Humanoid", "Frenzy Creature", "Demoralize Humanoid",
        "Demoralize Creature", "Rally Humanoid", "Rally Creature", "Dispel", "Soultrap", "Telekinesis", "Mark",
        "Recall", "Divine Intervention", "Almsivi Intervention", "Detect Animal", "Detect Enchantment", "Detect Key",
        "Spell Absorption", "Reflect", "Cure Common Disease", "Cure Blight Disease", "Cure Corprus Disease",
        "Cure Poison", "Cure Paralyzation", "Restore Attribute", "Restore Health", "Restore Magicka",
        "Restore Fatigue", "Restore Skill", "Fortify Attribute", "Fortify Health", "Fortify Magicka",
        "Fortify Fatigue", "Fortify Skill", "Fortify Maximum Magicka", "Absorb Attribute", "Absorb Health",
        "Absorb Magicka", "Absorb Fatigue", "Absorb Skill", "Resist Fire", "Resist Frost", "Resist Shock",
        "Resist Magicka", "Resist Common Disease", "Resist Blight Disease", "Resist Corprus Disease",
        "Resist Poison", "Resist Normal Weapons", "Resist Paralysis", "Remove Curse", "Turn Undead", "Summon Scamp",
        "Summon Clannfear", "Summon Daedroth", "Summon Dremora", "Summon Ancestral Ghost", "Summon Skeletal Minion",
        "Summon Bonewalker", "Summon Greater Bonewalker", "Summon Bonelord", "Summon Winged Twilight",
        "Summon Hunger", "Summon Golden Saint", "Summon Flame Atronach", "Summon Frost Atronach",
        "Summon Storm Atronach", "Fortify Attack", "Command Creature", "Command Humanoid", "Bound Dagger",
        "Bound Longsword", "Bound Mace", "Bound Battle Axe", "Bound Spear", "Bound Longbow", "EXTRA SPELL",
        "Bound Cuirass", "Bound Helm", "Bound Boots", "Bound Shield", "Bound Gloves", "Corprus", "Vampirism",
        "Summon Centurion Sphere", "Sun Damage", "Stunted Magicka", "Summon Fabricant", "Call Wolf", "Call Bear",
        "Summon Bonewolf", "sEffectSummonCreature04", "sEffectSummonCreature05"
    ];

    /// <summary>The three specializations, sSpecializationCombat to sSpecializationStealth.</summary>
    internal static readonly string[] Specializations = ["Combat", "Magic", "Stealth"];

    private static readonly EnumDef Attribute = Indexed("wbAttributeEnum", Tes3RecordLabels.Attributes);
    private static readonly EnumDef Skill = Indexed("wbSkillEnum", Tes3RecordLabels.Skills);
    private static readonly EnumDef Effect = Indexed("wbMagicEffectEnum", MagicEffects);

    private static readonly EnumDef Specialization = new("wbSpecializationEnum",
        [.. Specializations.Select((label, index) => new EnumMember(index, label))]);

    private static readonly EnumDef Bool = new("wbBoolEnum", [new EnumMember(0, "False"), new EnumMember(1, "True")]);

    private static readonly EnumDef DialogType = new("wbDialogTypeEnum",
    [
        new EnumMember(0, "Regular Topic"), new EnumMember(1, "Voice"), new EnumMember(2, "Greeting"),
        new EnumMember(3, "Persuasion"), new EnumMember(4, "Journal")
    ]);

    private static readonly EnumDef Sex = new("wbSexEnum",
        [new EnumMember(-1, "None"), new EnumMember(0, "Male"), new EnumMember(1, "Female")]);

    private static readonly FlagsDef ServiceFlags = new("wbServiceFlags",
        [.. Tes3RecordLabels.ServiceFlags.Select(flag => new FlagMember(flag.Bit, flag.Label))]);

    private static readonly EnumDef ConditionPositions = Characters("0123456789", code => code);
    private static readonly EnumDef ConditionTypes = Characters("123456789ABC", Tes3RecordLabels.ConditionType);
    private static readonly EnumDef ConditionOperators = Characters("012345", Tes3RecordLabels.ConditionOperator);

    private static readonly EnumDef ConditionFunctions = new(null,
    [
        .. (from first in "0123456789"
            from second in "0123456789"
            let name = Tes3RecordLabels.FunctionName($"{first}{second}")
            where name is not null
            select new EnumMember(first | (second << 8), name)),
        .. new[] { "fX", "lX", "sX", "JX", "IX", "DX", "XX", "FX", "CX", "RX", "LX" }
            .Select(code => new EnumMember(code[0] | (code[1] << 8), code))
    ]);

    private static readonly FlagsDef LeveledFlags = new("wbLeveledFlags",
    [
        new FlagMember(0, "Calculate from all levels <= player's level"),
        new FlagMember(1, "Calculate for each item in count")
    ]);

    /// <summary>
    ///     The records with every named enum and flags field given its table, the NPC_ NPDT skill bytes named in
    ///     index order, and an INFO's conditions named, each with its value. A field that already has a table, and
    ///     wbFRMRToString (a reference index, not an enum), stay as they are.
    /// </summary>
    internal static IReadOnlyList<RecordDef> Apply(IReadOnlyList<RecordDef> records)
    {
        ArgumentNullException.ThrowIfNull(records);
        return
        [
            .. records.Select(record => record with
            {
                Members =
                [
                    .. record.Members.SelectMany(member => Expand(member, record.Signature)),
                    .. record.Signature == "PGRD" ? PathGrid() : []
                ]
            })
        ];
    }

    /// <summary>
    ///     A record member as the walk reads it. A game setting's value is a union of STRV, INTV and FLTV with no
    ///     decider, so the walk printed the stored one as raw bytes; as three optional members the stored one is read.
    /// </summary>
    private static IEnumerable<MemberDef> Expand(MemberDef member, string signature)
    {
        return signature == "GMST" && member is UnionDef
        {
            Signature: null,
            Variants: [FieldDef { Signature: "STRV" }, FieldDef { Signature: "INTV" }, FieldDef { Signature: "FLTV" }]
        } value
            ? value.Variants
            : [Resolve(member, signature)];
    }

    private static MemberDef Resolve(MemberDef member, string signature)
    {
        return member switch
        {
            FieldDef field => Named(field),
            StructDef group when signature == "INFO" && ConditionWithValue(group, signature) is { } condition =>
                condition,
            StructDef { Signature: "SCVR" } scvr when signature == "INFO" => scvr with
            {
                Members = [.. scvr.Members.Select(ConditionPart)]
            },
            StructDef { Name: "Skills", Members.Count: 27 } skills when signature == "NPC_" => skills with
            {
                Members = [.. skills.Members.Select((skill, index) => skill is FieldDef byteField
                    ? byteField with { Name = Tes3RecordLabels.Skills[index] }
                    : skill)]
            },
            StructDef structDef => structDef with
            {
                Members = [.. structDef.Members.Select(child => Resolve(child, signature))]
            },
            ArrayDef arrayDef => arrayDef with { Element = Resolve(arrayDef.Element, signature) },
            UnionDef unionDef => unionDef with
            {
                Variants = [.. unionDef.Variants.Select(variant => Resolve(variant, signature))]
            },
            _ => member
        };
    }

    /// <summary>
    ///     An INFO condition with its value: xEdit's union of INTV and FLTV has no decider, so the walk left both
    ///     subrecords outside their condition as raw bytes. As two optional members the stored one is read. Null for
    ///     any other struct.
    /// </summary>
    private static StructDef? ConditionWithValue(StructDef group, string signature)
    {
        if (group.Members is not [StructDef { Signature: "SCVR" } scvr, UnionDef { Signature: null } value] ||
            value.Variants is not [FieldDef { Signature: "INTV" } intValue, FieldDef { Signature: "FLTV" } floatValue])
        {
            return null;
        }

        return group with { Members = [Resolve(scvr, signature), intValue, floatValue] };
    }

    /// <summary>
    ///     A path grid's points and connections (PGRD PGRP and PGRC), which the generator leaves out (xEdit declares
    ///     them inside an IfThen): a point is its position, whether it was placed by hand, its connection count and two
    ///     unused bytes; a connection is a u32 point index. SchemaRecordDecoder.DecodeTes3PathGrid unpacks both.
    /// </summary>
    private static MemberDef[] PathGrid()
    {
        return
        [
            new ArrayDef(new StructDef(
            [
                new StructDef(
                [
                    new FieldDef(PrimType.S32) { Name = "X" }, new FieldDef(PrimType.S32) { Name = "Y" },
                    new FieldDef(PrimType.S32) { Name = "Z" }
                ]) { Name = "Position" },
                new FieldDef(PrimType.U8) { Name = "User Created", InlineEnum = Bool },
                new FieldDef(PrimType.U8) { Name = "Connection Count" },
                new UnusedDef(2)
            ]) { Name = "Point" }) { Signature = "PGRP", Name = "Points", Count = -1 },
            new ArrayDef(new FieldDef(PrimType.U32) { Name = "Point" })
            {
                Signature = "PGRC", Name = "Point Connections", Count = -1
            }
        ];
    }

    /// <summary>One SCVR part: the generated schema gives its characters empty tables.</summary>
    private static MemberDef ConditionPart(MemberDef member)
    {
        return member switch
        {
            FieldDef { Name: "Position", InlineEnum.Members.Count: 0 } field =>
                field with { InlineEnum = ConditionPositions },
            FieldDef { Name: "Type", InlineEnum.Members.Count: 0 } field => field with { InlineEnum = ConditionTypes },
            FieldDef { Name: "Operator", InlineEnum.Members.Count: 0 } field =>
                field with { InlineEnum = ConditionOperators },
            UnionDef { Name: "Function" } function => function with
            {
                Variants =
                [
                    .. function.Variants.Select(variant => variant is FieldDef { InlineEnum.Members.Count: 0 } field
                        ? field with { InlineEnum = ConditionFunctions }
                        : variant)
                ]
            },
            _ => member
        };
    }

    private static EnumDef Characters(string codes, Func<string, string> label)
    {
        return new EnumDef(null, [.. codes.Select(code => new EnumMember(code, label(code.ToString())))]);
    }

    private static FieldDef Named(FieldDef field)
    {
        if (field.EnumRefName is not { } name || field.InlineEnum is not null || field.InlineFlags is not null)
        {
            return field;
        }

        return name switch
        {
            "wbAttributeEnum" => field with { InlineEnum = Attribute },
            "wbSkillEnum" => field with { InlineEnum = Skill },
            "wbMagicEffectEnum" => field with { InlineEnum = Effect },
            "wbSpecializationEnum" => field with { InlineEnum = Specialization },
            "wbBoolEnum" => field with { InlineEnum = Bool },
            "wbDialogTypeEnum" => field with { InlineEnum = DialogType },
            "wbSexEnum" => field with { InlineEnum = Sex },
            "wbServiceFlags" => field with { InlineFlags = ServiceFlags },
            "wbLeveledFlags" => field with { InlineFlags = LeveledFlags },
            _ => field
        };
    }

    private static EnumDef Indexed(string name, IReadOnlyList<string> labels)
    {
        return new EnumDef(name,
            [new EnumMember(-1, "None"), .. labels.Select((label, index) => new EnumMember(index, label))]);
    }
}
