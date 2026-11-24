using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Formats.Esm.RecordModel;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Schema;

namespace BethesdaMultitool.Core.Formats.Esm.Enums;

/// <summary>
///     Centralized registry of bitfield flag definitions for ESM record types.
///     Used by EsmBrowserTreeBuilder to decode raw flag uint values into
///     human-readable GECK-style flag names.
/// </summary>
public static class FlagRegistry
{
    // ================================================================
    // ACBS - Actor Base Stats (NPC_ and CREA records)
    // ================================================================

    public static readonly FlagBit[] ActorBaseFlags =
    [
        new(0x00000001, "Female"),
        new(0x00000002, "Essential"),
        new(0x00000004, "Is CharGen Face Preset"),
        new(0x00000008, "Respawn"),
        new(0x00000010, "Auto-calc Stats"),
        new(0x00000040, "PC Level Mult"),
        new(0x00000080, "Use Template"),
        new(0x00000100, "No Low Level Processing"),
        new(0x00000200, "No Blood Spray"),
        new(0x00000400, "No Blood Decal"),
        new(0x00000800, "No Head"),
        new(0x00001000, "No Right Arm"),
        new(0x00002000, "No Left Arm"),
        new(0x00004000, "No Combat in Water"),
        new(0x00008000, "No Shadow"),
        new(0x00020000, "No VATS Melee"),
        new(0x00040000, "Can Be All Races"),
        new(0x00080000, "No Open Door"),
        new(0x00100000, "Immobile"),
        new(0x00200000, "Tilt Front/Back"),
        new(0x00400000, "Tilt Left/Right"),
        new(0x01000000, "No Knockdowns"),
        new(0x02000000, "Not Pushable"),
        new(0x08000000, "No Rotating to Head-Track"),
        new(0x40000000, "No Perception Condition")
    ];

    /// <summary>
    /// Project FO3/FNV actor flag names from the same game/record schema as the
    /// raw record view. Unknown-game flags stay numeric; other game paths are unchanged.
    /// </summary>
    public static FlagBit[] GetActorBaseFlags(BethesdaGame game, string recordType) => (game, recordType) switch
    {
        (BethesdaGame.Fallout3, "NPC_") => Fallout3NpcFlags.Value,
        (BethesdaGame.FalloutNewVegas, "NPC_") => FalloutNvNpcFlags.Value,
        (BethesdaGame.Fallout3, "CREA") => Fallout3CreatureFlags.Value,
        (BethesdaGame.FalloutNewVegas, "CREA") => FalloutNvCreatureFlags.Value,
        (BethesdaGame.Unknown, _) => [],
        _ => ActorBaseFlags
    };

    private static readonly Lazy<FlagBit[]> Fallout3NpcFlags = new(() => ReadActorFlags(BethesdaGame.Fallout3, "NPC_"));
    private static readonly Lazy<FlagBit[]> FalloutNvNpcFlags = new(() => ReadActorFlags(BethesdaGame.FalloutNewVegas, "NPC_"));
    private static readonly Lazy<FlagBit[]> Fallout3CreatureFlags = new(() => ReadActorFlags(BethesdaGame.Fallout3, "CREA"));
    private static readonly Lazy<FlagBit[]> FalloutNvCreatureFlags = new(() => ReadActorFlags(BethesdaGame.FalloutNewVegas, "CREA"));

    private static FlagBit[] ReadActorFlags(BethesdaGame game, string recordType)
    {
        var record = EsmSchemas.IndexForGame(game)?[recordType];
        var acbs = record?.Members.OfType<StructDef>().SingleOrDefault(member => member.Signature == "ACBS");
        var flags = acbs?.Members.OfType<FieldDef>().SingleOrDefault(field => field.Name == "Flags");
        return flags?.InlineFlags?.Bits
            .Where(bit => bit.Bit is >= 0 and < 32 && !string.IsNullOrWhiteSpace(bit.Label) &&
                          !bit.Label.StartsWith("Unknown", StringComparison.OrdinalIgnoreCase))
            .Select(bit => new FlagBit(1u << bit.Bit, bit.Label)).ToArray() ?? [];
    }

    // ================================================================
    // ACBS - Template Use Flags
    // ================================================================

    public static readonly FlagBit[] TemplateUseFlags =
    [
        new(0x0001, "Use Traits"),
        new(0x0002, "Use Stats"),
        new(0x0004, "Use Factions"),
        new(0x0008, "Use Actor Effect List"),
        new(0x0010, "Use AI Data"),
        new(0x0020, "Use AI Packages"),
        new(0x0040, "Use Model/Animation"),
        new(0x0080, "Use Base Data"),
        new(0x0100, "Use Inventory"),
        new(0x0200, "Use Script")
    ];

    // ================================================================
    // FACT - Faction Flags
    // ================================================================

    public static readonly FlagBit[] FactionFlags =
    [
        new(0x0001, "Hidden from PC"),
        new(0x0002, "Evil"),
        new(0x0004, "Special Combat"),
        new(0x0040, "Track Crime"),
        new(0x0080, "Allow Sell"),
        new(0x4000, "Can Be Owner")
    ];

    // ================================================================
    // CLAS - Class Flags
    // ================================================================

    public static readonly FlagBit[] ClassFlags =
    [
        new(0x01, "Playable"),
        new(0x02, "Guard")
    ];

    // ================================================================
    // CLAS - Barter/Service Flags
    // ================================================================

    public static readonly FlagBit[] BarterFlags =
    [
        new(0x0001, "Weapons"),
        new(0x0002, "Armor"),
        new(0x0004, "Alcohol"),
        new(0x0008, "Food"),
        new(0x0010, "Chems"),
        new(0x0020, "Stimpacks"),
        new(0x0040, "Lights"),
        new(0x0100, "Misc"),
        new(0x0400, "Magic Items"),
        new(0x0800, "Potions"),
        new(0x1000, "Training"),
        new(0x2000, "Recharge"),
        new(0x4000, "Repair")
    ];

    // ================================================================
    // RACE - Data Flags
    // ================================================================

    public static readonly FlagBit[] RaceDataFlags =
    [
        new(0x01, "Playable"),
        new(0x02, "FaceGen Head"),
        new(0x04, "Child"),
        new(0x08, "Tilt Front/Back"),
        new(0x10, "Tilt Left/Right"),
        new(0x20, "No Shadow"),
        new(0x40, "Swims"),
        new(0x80, "Flies"),
        new(0x100, "Walks"),
        new(0x200, "Immobile"),
        new(0x400, "Not Pushable"),
        new(0x800, "No Combat in Water"),
        new(0x1000, "No Rotating to Head-Track")
    ];

    // ================================================================
    // MGEF - Base Effect Flags
    // ================================================================

    public static readonly FlagBit[] BaseEffectFlags =
    [
        new(0x00000001, "Hostile"),
        new(0x00000002, "Recover"),
        new(0x00000004, "Detrimental"),
        new(0x00000040, "No Duration"),
        new(0x00000080, "No Magnitude"),
        new(0x00000100, "No Area"),
        new(0x00000200, "FX Persist"),
        new(0x00000800, "Gory Visuals"),
        new(0x00001000, "Display Name Only"),
        new(0x00010000, "Use Skill"),
        new(0x00020000, "Use Attribute"),
        new(0x00080000, "Painless"),
        new(0x00100000, "Spray Projectile Type"),
        new(0x00200000, "Bolt Projectile Type"),
        new(0x00400000, "No Hit Effect"),
        new(0x00800000, "No Death Dispel")
    ];

    // ================================================================
    // EXPL - Explosion Flags
    // ================================================================

    public static readonly FlagBit[] ExplosionFlags =
    [
        new(0x0001, "Always Uses World Orientation"),
        new(0x0002, "Knock Down - Always"),
        new(0x0004, "Knock Down - By Formula"),
        new(0x0008, "Ignore LOS Check"),
        new(0x0010, "Push Explosion Source Ref Only"),
        new(0x0020, "Ignore Image Space Swap")
    ];

    // ================================================================
    // PROJ - Projectile Flags
    // ================================================================

    public static readonly FlagBit[] ProjectileFlags =
    [
        new(0x0001, "Hitscan"),
        new(0x0002, "Explosion"),
        new(0x0004, "Alt Trigger"),
        new(0x0008, "Muzzle Flash"),
        new(0x0020, "Can Be Disabled"),
        new(0x0040, "Can Be Picked Up"),
        new(0x0080, "Supersonic"),
        new(0x0100, "Pins Limbs"),
        new(0x0200, "Pass Through Small Transparent"),
        new(0x0400, "Detonates"),
        new(0x0800, "Rotation")
    ];

    // ================================================================
    // SPEL - Spell Flags
    // ================================================================

    public static readonly FlagBit[] SpellFlags =
    [
        new(0x01, "No Auto-Calc"),
        new(0x04, "Immune to Silence"),
        new(0x10, "Area Effect Ignores LOS"),
        new(0x20, "Script Effect Always Applies"),
        new(0x40, "Disallow Spell Absorb/Reflect"),
        new(0x80, "Touch Explodes Without Target")
    ];

    // ================================================================
    // ENCH - Enchantment Flags
    // ================================================================

    public static readonly FlagBit[] EnchantmentFlags =
    [
        new(0x01, "No Auto-Calc")
    ];

    // ================================================================
    // QUST - Quest Flags
    // ================================================================

    public static readonly FlagBit[] QuestFlags =
    [
        new(0x01, "Start Game Enabled"),
        new(0x04, "Allow Repeated Conversation Topics"),
        new(0x08, "Allow Repeated Stages")
    ];

    // ================================================================
    // MESG - Message Flags
    // ================================================================

    public static readonly FlagBit[] MessageFlags =
    [
        new(0x01, "Message Box"),
        new(0x02, "Auto Display")
    ];

    // ================================================================
    // CHAL - Challenge Flags
    // ================================================================

    public static readonly FlagBit[] ChallengeFlags =
    [
        new(0x01, "Start Disabled"),
        new(0x02, "Recurring"),
        new(0x04, "Show Zero Progress")
    ];

    // ================================================================
    // SOUN - Sound Flags (SNDD)
    // ================================================================

    public static readonly FlagBit[] SoundFlags =
    [
        new(0x0001, "Random Frequency Shift"),
        new(0x0002, "Play At Random"),
        new(0x0004, "Environment Ignored"),
        new(0x0008, "Random Location"),
        new(0x0010, "Loop"),
        new(0x0020, "Menu Sound"),
        new(0x0040, "2D"),
        new(0x0080, "360 LFE"),
        new(0x0100, "Dialogue Sound"),
        new(0x0200, "Envelope Fast"),
        new(0x0400, "Envelope Slow"),
        new(0x0800, "2D Radius"),
        new(0x1000, "Mute When Submerged")
    ];

    // ================================================================
    // CELL - Cell Flags
    // ================================================================

    public static readonly FlagBit[] CellFlags =
    [
        new(0x01, "Is Interior Cell"),
        new(0x02, "Has Water"),
        new(0x04, "No Travel (Invert Fast Travel)"),
        new(0x08, "No LOD Water"),
        new(0x10, "Public Area (Fallout 3)"),
        new(0x20, "Public Area (TES3/Oblivion/FNV/Creation) / Hand Changed (Fallout 3)"),
        new(0x40, "Hand Changed (TES3/Oblivion/FNV/Creation) / Behave Like Exterior (Fallout 3)"),
        new(0x80, "Behave Like Exterior (TES3/Oblivion/FNV) / Show Sky (Creation)"),
        new(0x100, "Use Sky Lighting (Creation)")
    ];

    // ================================================================
    // CONT - Container Flags
    // ================================================================

    public static readonly FlagBit[] ContainerFlags =
    [
        new(0x01, "Allow Sounds When Animation"),
        new(0x02, "Respawns"),
        new(0x04, "Show Owner")
    ];

    // ================================================================
    // BOOK - Book Flags
    // ================================================================

    public static readonly FlagBit[] BookFlags =
    [
        new(0x01, "Teaches Skill"),
        new(0x02, "Can't Be Taken")
    ];

    // ================================================================
    // AMMO - Ammo Flags
    // ================================================================

    public static readonly FlagBit[] AmmoFlags =
    [
        new(0x01, "Ignores Normal Weapon Resistance"),
        new(0x02, "Non-Playable")
    ];

    // ================================================================
    // LVLI/LVLN/LVLC - Leveled List Flags
    // ================================================================

    public static readonly FlagBit[] LeveledListFlags =
    [
        new(0x01, "Calculate from All Levels"),
        new(0x02, "Calculate for Each Item"),
        new(0x04, "Use All")
    ];

    // ================================================================
    // TERM - Terminal Flags
    // ================================================================

    /// <summary>
    ///     TERM DNAM byte 1 (record flags). Names follow the xEdit FNV/FO3 definition as generated into
    ///     <c>FalloutNvSchema.g.cs</c> / <c>Fallout3Schema.g.cs</c> (TERM DNAM "Flags"). Bit 3 is
    ///     "Hide Welcome Text when displaying Image"; "Force Redraw" is a MENU-ITEM flag (ANAM bit 1, see
    ///     <see cref="TerminalMenuItemFlags" />), not a record flag.
    /// </summary>
    public static readonly FlagBit[] TerminalFlags =
    [
        new(0x01, "Leveled"),
        new(0x02, "Unlocked"),
        new(0x04, "Alternate Colors"),
        new(0x08, "Hide Welcome Text when displaying Image")
    ];

    // ================================================================
    // TERM - Menu Item Flags (ANAM)
    // ================================================================

    /// <summary>
    ///     TERM menu-item ANAM byte. Names follow the xEdit FNV/FO3 definition as generated into
    ///     <c>FalloutNvSchema.g.cs</c> / <c>Fallout3Schema.g.cs</c> (menu item ANAM "Flags").
    /// </summary>
    public static readonly FlagBit[] TerminalMenuItemFlags =
    [
        new(0x01, "Add Note"),
        new(0x02, "Force Redraw")
    ];

    // ================================================================
    // ARMO - BMDT Biped Slot Flags
    // ================================================================

    public static readonly FlagBit[] ArmorBipedFlags =
    [
        new(0x00000001, "Head"),
        new(0x00000002, "Hair"),
        new(0x00000004, "Upper Body"),
        new(0x00000008, "Left Hand"),
        new(0x00000010, "Right Hand"),
        new(0x00000020, "Weapon"),
        new(0x00000040, "PipBoy"),
        new(0x00000080, "Backpack"),
        new(0x00000100, "Necklace"),
        new(0x00000200, "Headband"),
        new(0x00000400, "Hat"),
        new(0x00000800, "Eye Glasses"),
        new(0x00001000, "Nose Ring"),
        new(0x00002000, "Earrings"),
        new(0x00004000, "Mask"),
        new(0x00008000, "Choker"),
        new(0x00010000, "Mouth Object"),
        new(0x00020000, "Body AddOn 1"),
        new(0x00040000, "Body AddOn 2"),
        new(0x00080000, "Body AddOn 3")
    ];

    // ================================================================
    // ARMO - BMDT General Flags
    // ================================================================

    public static readonly FlagBit[] ArmorGeneralFlags =
    [
        new(0x20, "Power Armor"),
        new(0x40, "Non-Playable"),
        new(0x80, "Heavy")
    ];

    // ================================================================
    // ALCH - Consumable Flags (ENIT bytes 4-7)
    // ================================================================

    public static readonly FlagBit[] ConsumableFlags =
    [
        new(0x01, "No Auto-Calc"),
        new(0x02, "Food Item"),
        new(0x04, "Medicine")
    ];

    // ================================================================
    // WEAP - DNAM Flags (byte)
    // ================================================================

    public static readonly FlagBit[] WeaponFlags =
    [
        new(0x01, "Ignores Normal Weapon Resistance"),
        new(0x02, "Is Automatic"),
        new(0x04, "Has Scope"),
        new(0x08, "Can't Drop"),
        new(0x10, "Hide Backpack"),
        new(0x20, "Embedded Weapon"),
        new(0x40, "Don't Use 1st Person IS Anim"),
        new(0x80, "Non-Playable")
    ];

    // ================================================================
    // WEAP - DNAM Extended Flags (uint32)
    // ================================================================

    public static readonly FlagBit[] WeaponFlagsEx =
    [
        new(0x00000001, "Player Only"),
        new(0x00000002, "NPCs Use Ammo"),
        new(0x00000004, "No Jam After Reload"),
        new(0x00000008, "Override - Action Points"),
        new(0x00000010, "Minor Crime"),
        new(0x00000020, "Range - Fixed"),
        new(0x00000040, "Not Used In Normal Combat"),
        new(0x00000080, "Override - Damage to Weapon Mult"),
        new(0x00000100, "Don't Use 3rd Person IS Anim"),
        new(0x00000200, "Short Burst"),
        new(0x00000400, "Rumble Alternate"),
        new(0x00000800, "Long Burst")
    ];

    // ================================================================
    // LIGH - Light Flags (DATA bytes 16-19)
    // ================================================================

    public static readonly FlagBit[] LightFlags =
    [
        new(0x00000001, "Dynamic"),
        new(0x00000002, "Can Be Carried"),
        new(0x00000004, "Negative"),
        new(0x00000008, "Flicker"),
        new(0x00000020, "Off By Default"),
        new(0x00000040, "Flicker Slow"),
        new(0x00000080, "Pulse"),
        new(0x00000100, "Pulse Slow"),
        new(0x00000200, "Spot Light"),
        new(0x00000400, "Spot Shadow")
    ];

    // ================================================================
    // DOOR - Door Flags (FNAM byte)
    // ================================================================

    public static readonly FlagBit[] DoorFlags =
    [
        new(0x01, "Automatic"),
        new(0x02, "Hidden"),
        new(0x04, "Minimal Use"),
        new(0x08, "Sliding")
    ];

    // ================================================================
    // FURN - Furniture Marker Flags (MNAM uint32)
    // ================================================================

    public static readonly FlagBit[] FurnitureMarkerFlags =
    [
        new(0x00000001, "Front"),
        new(0x00000002, "Behind"),
        new(0x00000004, "Right"),
        new(0x00000008, "Left"),
        new(0x00000010, "Up")
    ];

    // ================================================================
    // PACK - Package General Flags (iPackFlags uint32)
    // Source: UESP + PDB TESPackage getters
    // ================================================================

    public static readonly FlagBit[] PackageGeneralFlags =
    [
        new(0x00000001, "Offers Services"),
        new(0x00000002, "Must Reach Location"),
        new(0x00000004, "Must Complete"),
        new(0x00000008, "Lock Doors at Start"),
        new(0x00000010, "Lock Doors at End"),
        new(0x00000020, "Lock Doors at Location"),
        new(0x00000040, "Unlock Doors at Start"),
        new(0x00000080, "Unlock Doors at End"),
        new(0x00000100, "Unlock Doors at Location"),
        new(0x00000200, "Continue if PC Near"),
        new(0x00000400, "Once Per Day"),
        new(0x00001000, "Skip Fallout Behavior"),
        new(0x00002000, "Always Run"),
        new(0x00020000, "Always Sneak"),
        new(0x00040000, "Allow Swimming"),
        new(0x00080000, "Allow Falls"),
        new(0x00100000, "Head-Tracking Off"),
        new(0x00200000, "Weapons Unequipped"),
        new(0x00400000, "Defensive Combat"),
        new(0x00800000, "Weapon Drawn"),
        new(0x01000000, "No Idle Anims"),
        new(0x02000000, "No Head Track"),
        new(0x04000000, "Pretend in Combat"),
        new(0x08000000, "Continue During Combat"),
        new(0x10000000, "No Combat Alert")
    ];

    // ================================================================
    // PACK - Fallout Behavior Flags (iFOBehaviorFlags uint16)
    // Source: PDB FOEnable* getters + GECK wiki
    // ================================================================

    public static readonly FlagBit[] PackageFOBehaviorFlags =
    [
        new(0x0001, "Hellos to Player"),
        new(0x0002, "Random Conversations"),
        new(0x0004, "Observe Combat"),
        new(0x0008, "Greet Corpse"),
        new(0x0010, "React to Player Actions"),
        new(0x0020, "Friendly Fire Comments"),
        new(0x0040, "Aggro Radius Behavior"),
        new(0x0080, "Idle Chatter"),
        new(0x0100, "Avoid Radiation")
    ];

    // ================================================================
    // PACK - Type-Specific Flags (iPackageSpecificFlags uint16)
    // Source: PDB Sandbox* getters (Sandbox interpretation; other types reuse bits)
    // ================================================================

    public static readonly FlagBit[] PackageTypeSpecificFlags =
    [
        new(0x0001, "Location Is Linked Ref"),
        new(0x0002, "Allow Eating"),
        new(0x0004, "Allow Sleeping"),
        new(0x0008, "Allow Conversation"),
        new(0x0010, "Allow Idle Markers"),
        new(0x0020, "Allow Furniture"),
        new(0x0040, "Allow Wandering"),
        new(0x0100, "Allow Buying")
    ];

    /// <summary>
    ///     The word a flags value with no bit set reads as (<see cref="DecodeFlagNames" />,
    ///     <see cref="DecodeFlagNamesWithHex" />); the record views that show a zero flags value by name take it from
    ///     here (Morrowind's flags, Tes3RecordLabels.FlagsParts; a quest stage's flags, QuestStageFlagNames; Oblivion's
    ///     furniture markers, OblivionWorldObjectFields; a magic effect's absent value, MagicEffectValueRows).
    /// </summary>
    public const string NoneName = "None";

    /// <summary>
    ///     Decode a flags value into a comma-separated list of set flag names.
    ///     Returns "None" if no recognized bits are set.
    /// </summary>
    public static string DecodeFlagNames(uint value, FlagBit[] definitions)
    {
        if (value == 0)
        {
            return NoneName;
        }

        var names = new List<string>(4);
        foreach (var def in definitions)
        {
            if ((value & def.Mask) != 0)
            {
                names.Add(def.Name);
            }
        }

        return names.Count > 0 ? string.Join(", ", names) : $"0x{value:X8}";
    }

    /// <summary>
    ///     Decode a flags value into a formatted string showing both names and hex value.
    ///     Format: "Name1, Name2 (0x0003)"
    /// </summary>
    public static string DecodeFlagNamesWithHex(uint value, FlagBit[] definitions)
    {
        if (value == 0)
        {
            return NoneName;
        }

        var names = DecodeFlagNames(value, definitions);
        return $"{names} (0x{value:X4})";
    }
}
