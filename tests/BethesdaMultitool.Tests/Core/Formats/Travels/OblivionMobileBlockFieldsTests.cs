using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     Synthetic vectors for <see cref="OblivionMobileBlockFields" /> and the block lines of
///     <see cref="OblivionMobileScriptListing" />: blocks built byte by byte with <see cref="OblivionMobileScriptBytes" />,
///     every expected field worked by hand from those bytes and written beside it.
///     <para>
///         The fixture (the design's section 1). <c>startup.scr</c>, after the 4 header bytes of a one-label script:
///         template T at 4 (17 bytes: 1E 00, key 0 = 1, key 1 = "/oh_pc.cml", 1F), weapon A at 21 (24), armor B at 45
///         (22), potion C at 67 (27), class D at 94 (26), spell E at 120 (31); label 1 at 151 + 3 = 154. <c>l.scr</c>:
///         pickups G at 4 (8 bytes) and H at 12 (9), loot rows I at 21 (11) and J at 32 (11), generators K at 43 (33) and
///         L at 76 (10), shop list M at 86 (9); label 1 at 95 + 3 = 98. Text ids: 9 "Warrior", 38 "Gold", 178 "Lightning
///         Storm", 414 "Champion", 500 "Knight", 524 "Blunt", 526 "Heavy Armor", nothing else.
///     </para>
/// </summary>
public sealed class OblivionMobileBlockFieldsTests
{
    /// <summary>A: 1E 04, key 0 = 1, key 1 inline "Iron Sword", key 2 = 2, key 3 = 10, key 7 = u16 0x0028 = 40, 1F.</summary>
    private static readonly (string Name, object Value)[] WeaponFields =
    [
        ("Row", 1),
        ("Name", "Iron Sword"),
        ("WeaponType", "2 (Long Blade)"),
        ("AttackRating", 10),
        ("Price", "40 gold (sells for 10)")
    ];

    /// <summary>
    ///     B: 1E 01, key 0 = 2, key 1 = F1 9E (lang 0x19E = 414), key 2 = 2, key 3 = 7, key 4 = 5, key 5 = u24 0x0493E0 =
    ///     300,000, key 6 (a flag), key 9 = u16 0x0064 = 100 (sells for 100 &gt;&gt; 2 = 25), 1F.
    /// </summary>
    private static readonly (string Name, object Value)[] ArmorFields =
    [
        ("Row", 2),
        ("Name", "Champion"),
        ("ArmorType", "2 (Heavy)"),
        ("BodySlot", "7 (Finger)"),
        ("ArmorRating", 5),
        ("Key5", "300000 (not read by any build)"),
        ("Key6", "set (not read by any build)"),
        ("Price", "100 gold (sells for 25)")
    ];

    /// <summary>
    ///     C: 1E 02, key 0 = 1, key 1 inline "Elixir", key 2 = 25, key 3 = 10, key 4 (flag), key 5 = u24 0x01D4C0 =
    ///     120,000, key 6 = 3, key 13 = u16 0x0050 = 80, 1F. 120,000 / 1,000 = 120; 120,000 mod 65,536 = 54,464, which as
    ///     a signed 16-bit number is 54,464 - 65,536 = -11,072; 80 &gt;&gt; 2 = 20.
    /// </summary>
    private static readonly (string Name, object Value)[] TimedPotionFields =
    [
        ("Slot", 1),
        ("Name", "Elixir"),
        ("RestoreHealth", "25 (ignored: the potion is timed)"),
        ("Magicka", "10 (maximum magicka raised by 10 and refilled)"),
        ("CuresPoison", "yes"),
        ("Duration",
            "120000 ms (the Help page shows 120 seconds; the game keeps it in 16 bits as -11072, so it never expires on its own: the bonuses end when a self spell of the drinker expires, when a save is loaded, or are overwritten by the next timed potion; the raised maximum magicka is never lowered by an expiry)"),
        ("AttackBonus", 3),
        ("Price", "80 gold (sells for 20)"),
        ("Use", "timed (key 5 set)")
    ];

    /// <summary>C without its key 5 (05 01 D4 C0): an instant potion.</summary>
    private static readonly (string Name, object Value)[] InstantPotionFields =
    [
        ("Slot", 1),
        ("Name", "Elixir"),
        ("RestoreHealth", 25),
        ("Magicka", "10 (magicka restored)"),
        ("CuresPoison", "yes"),
        ("AttackBonus", "3 (ignored: the potion is instant)"),
        ("Price", "80 gold (sells for 20)"),
        ("Use", "instant (key 5 not set)")
    ];

    /// <summary>
    ///     D: 1E 05, key 0 = 1, key 1 = F1 F4 (lang 500), key 2 = 1, key 2 = 3, key 3 = 2, key 4 = 1, key 5 = 2, key 6 =
    ///     u16 150, key 7 = 10, key 13 = u16 200, 1F. Skills: lang 523 + 1 = 524 "Blunt", 523 + 3 = 526 "Heavy Armor";
    ///     spell row 2 is E (lang 178); weapon row 1 is A, armor row 2 is B; the sheet name is lang 8 + 1 = 9.
    /// </summary>
    private static readonly (string Name, object Value)[] ClassFields =
    [
        ("Slot", "1 (a selectable class: above 0)"),
        ("Name", "Knight"),
        ("Skills", "1 (Blunt), 3 (Heavy Armor)"),
        ("Spells", "2 (Lightning Storm)"),
        ("StartingWeapon", "1 (Iron Sword)"),
        ("StartingArmor", "2 (Champion)"),
        ("Speed", "150 (world units per second)"),
        ("Strength", "10 (shown as 30)"),
        ("AttackRange", "200 (world units)"),
        ("CharacterSheetName", "Warrior (lang 9: 8 + row 1)")
    ];

    /// <summary>
    ///     E: 1E 08, key 0 = 2, key 1 = F0 B2 (lang 178), key 2 = 3, keys 3, 4, 5 = 10, 20, 30, key 6 = u24 0x003A98 =
    ///     15,000, key 7 = 4, key 9 = 5, key 10 = 0x7F = 127, key 11 = 5, key 14 = u16 200, 1F.
    /// </summary>
    private static readonly (string Name, object Value)[] SpellFields =
    [
        ("Slot", 2),
        ("Name", "Lightning Storm"),
        ("Effect", "3 (area damage: key 1 is text 0xF0B2)"),
        ("NoviceMagnitude", "10 (damage per hit to every enemy within Range)"),
        ("JourneymanMagnitude", "20 (damage per hit to every enemy within Range)"),
        ("MasterMagnitude", "30 (damage per hit to every enemy within Range)"),
        ("Duration",
            "15000 ms (the caster's spell timer for effects 0, 1 and 5; the poison duration given to each enemy within Range for effects 2 and 4; not read for effects 3 and 6)"),
        ("TargetHelpText", "4 (AOE; Help page only, no effect in the game)"),
        ("JourneymanLevel", 5),
        ("MasterLevel", "127 (never)"),
        ("NoviceCost", 5),
        ("Range", "200 (world units around the caster, for area effects)"),
        ("Ranks",
            "the caster's level picks one rank: Master from key 10, Journeyman from key 9, else Novice; a player cast below that rank's cost is refused")
    ];

    /// <summary>G: 1E 06, key 0 = 1, key 2 = u16 0x0019 = 25, 1F.</summary>
    private static readonly (string Name, object Value)[] GoldPickupFields =
    [
        ("Slot", 1),
        ("Gold", 25),
        ("Gives", "25 Gold")
    ];

    /// <summary>H: 1E 06, key 0 = 2, key 3 (weapon) = 1, key 4 (armor) = 2, 1F: armor is tried before the weapon.</summary>
    private static readonly (string Name, object Value)[] ArmorPickupFields =
    [
        ("Slot", 2),
        ("Weapon", "1 (Iron Sword; not given: Armor is tested first)"),
        ("Armor", "2 (Champion)"),
        ("Gives", "armor row 2, Champion")
    ];

    /// <summary>I: 1E 0A, key 0 = 1, key 1 (pickup) = 2, key 2 (divisor) = 3, key 3 (stock) = 5, 1F.</summary>
    private static readonly (string Name, object Value)[] FirstLootFields =
    [
        ("Slot", 1),
        ("Pickup", "2 (gives armor row 2, Champion)"),
        ("RollDivisor",
            "3 (taken when the death's one random number is a multiple of 3 and its stock is above 0, unless an earlier row was taken)"),
        ("Stock", "5 (drops left before the next script load)"),
        ("Reached", "yes")
    ];

    /// <summary>J: 1E 0A, key 0 = 3, key 1 = 1, key 2 = 0, key 3 = 1, 1F: loot row 2 has no block in l.scr.</summary>
    private static readonly (string Name, object Value)[] ThirdLootFields =
    [
        ("Slot", 3),
        ("Pickup", "1 (gives 25 Gold)"),
        ("RollDivisor", "0 (the game divides by zero when it tests this row)"),
        ("Stock", "1 (drops left before the next script load)"),
        ("Reached", "no: loot row 2 has no block in this script, so its Pickup is 0, which ends the table")
    ];

    /// <summary>
    ///     K: 1E 09, key 0 = 1, key 1 = u16 40, key 2 = u16 30, key 3 = 5, key 4 = 6, key 13 = 7, key 14 = 2, key 15 = 4,
    ///     key 16 = 3, key 17 = 1, key 18 = 6, key 19 = 4, key 20 = 1, key 20 = 2, 1F. Template row 1 is T's /oh_pc.cml;
    ///     ceil(6 / 2) = 3 spawn points; 4 - 1 = 3 branches.
    /// </summary>
    private static readonly (string Name, object Value)[] FirstGeneratorFields =
    [
        ("Slot", 1),
        ("Rows", 40),
        ("Columns", 30),
        ("WallTile", 5),
        ("FloorTile", 6),
        ("EntranceAndExitTile", 7),
        ("CorridorWidth", "2 (cells)"),
        ("BranchLimit", "4 (at most 3 branches)"),
        ("BranchChance1InN", "3 (1 in 3 per step)"),
        ("SpawnTemplate", "1 (/oh_pc.cml in startup.scr; the live row, which SETLEVEL and SETATTR may change)"),
        ("SpawnCoordinateLimit", "6 (at most 3 spawn points used)"),
        ("SpawnChance1InN", "4 (1 in 4 per corridor step after the tenth, up to 25 spots)"),
        ("ScriptPickupList",
            "appends 1, 2: entries 1 to 2 of the script's one list, which every GENLEVEL of the script places from its start (the list: the script record's ScriptPickupList)")
    ];

    /// <summary>
    ///     L: 1E 09, key 0 = 2, key 1 = u16 0x012C = 300, key 20 = 3, 1F. 300 mod 256 = 44, a positive signed byte; the
    ///     third entry of the script's list (K holds the first two).
    /// </summary>
    private static readonly (string Name, object Value)[] SecondGeneratorFields =
    [
        ("Slot", 2),
        ("Rows", "300 (the generator uses its low byte as a signed byte, 44)"),
        ("ScriptPickupList",
            "appends 3: entry 3 of the script's one list, which every GENLEVEL of the script places from its start (the list: the script record's ScriptPickupList)")
    ];

    /// <summary>M: 1E 07, pairs (0, 1), (1, 2), (2, 1), 1F: weapon row 1 is A, armor row 2 is B, potion row 1 is C.</summary>
    private static readonly (string Name, object Value)[] ShopFields =
    [
        ("PairCount", 3),
        ("CategoryItem", "(0 weapon, 1 Iron Sword), (1 armor, 2 Champion), (2 potion, 1 Elixir)")
    ];

    /// <summary>The block lines of startup.scr at 4, 21 and 45 (the template, the weapon and the armor).</summary>
    private static readonly string[] StartupBlockLines =
    [
        "block at 4: kind 0 (Actor Template): Slot=1; SpriteSet=\"/oh_pc.cml\"",
        "block at 21: kind 4 (Weapon): Row=1; Name=\"Iron Sword\"; WeaponType=2 (Long Blade); AttackRating=10; Price=40 gold (sells for 10)",
        "block at 45: kind 1 (Armor): Row=2; Name=lang 414 \"Champion\"; ArmorType=2 (Heavy); BodySlot=7 (Finger); ArmorRating=5; Key5=300000 (not read by any build); Key6=set (not read by any build); Price=100 gold (sells for 25)"
    ];

    /// <summary>The kind-9 key-20 entries of l.scr: K's 1 and 2, then L's 3.</summary>
    private static readonly int[] LevelListEntries = [1, 2, 3];

    private static readonly OblivionMobileActorTemplate[] NoTemplates = [];

    /// <summary>Loot row 1, pickup 1, divisor 3: 1E 0A 00 01 01 01 02 03 1F.</summary>
    private static readonly byte[] LootRowOne = [0x1E, 0x0A, 0x00, 0x01, 0x01, 0x01, 0x02, 0x03, 0x1F];

    /// <summary>Loot row 1, pickup 0, divisor 3: 1E 0A 00 01 01 00 02 03 1F.</summary>
    private static readonly byte[] LootRowOneEmpty = [0x1E, 0x0A, 0x00, 0x01, 0x01, 0x00, 0x02, 0x03, 0x1F];

    /// <summary>Loot row 2, pickup 1, divisor 3: 1E 0A 00 02 01 01 02 03 1F.</summary>
    private static readonly byte[] LootRowTwo = [0x1E, 0x0A, 0x00, 0x02, 0x01, 0x01, 0x02, 0x03, 0x1F];

    /// <summary>The fixture's text table.</summary>
    private static string? Text(int id)
    {
        return id switch
        {
            9 => "Warrior",
            38 => "Gold",
            178 => "Lightning Storm",
            414 => "Champion",
            500 => "Knight",
            524 => "Blunt",
            526 => "Heavy Armor",
            _ => null
        };
    }

    private static byte[] TemplateT()
    {
        return [0x1E, 0x00, 0x00, 0x01, 0x01, .. OblivionMobileScriptBytes.Text8("/oh_pc.cml"), 0x1F];
    }

    private static byte[] WeaponA()
    {
        return
        [
            0x1E, 0x04, 0x00, 0x01, 0x01, .. OblivionMobileScriptBytes.Text8("Iron Sword"), 0x02, 0x02, 0x03, 0x0A, 0x07,
            0x00, 0x28, 0x1F
        ];
    }

    private static byte[] ArmorB()
    {
        return
        [
            0x1E, 0x01, 0x00, 0x02, 0x01, 0xF1, 0x9E, 0x02, 0x02, 0x03, 0x07, 0x04, 0x05, 0x05, 0x04, 0x93, 0xE0, 0x06,
            0x09, 0x00, 0x64, 0x1F
        ];
    }

    /// <summary>
    ///     C, with key 5 = the big-endian u24 <paramref name="duration" />, or no key 5 when it is null (then 4 bytes
    ///     shorter).
    /// </summary>
    private static byte[] PotionC(int? duration)
    {
        byte[] head =
        [
            0x1E, 0x02, 0x00, 0x01, 0x01, .. OblivionMobileScriptBytes.Text8("Elixir"), 0x02, 0x19, 0x03, 0x0A, 0x04
        ];
        byte[] tail = [0x06, 0x03, 0x0D, 0x00, 0x50, 0x1F];
        if (duration is not { } value)
        {
            return [.. head, .. tail];
        }

        return [.. head, 0x05, (byte)(value >> 16), (byte)(value >> 8), (byte)value, .. tail];
    }

    /// <summary>D, with its starting weapon and armor rows, and key 14 = u16 0 (0E 00 00) before the 0x1F when asked.</summary>
    private static byte[] ClassD(byte weapon, byte armor, bool detectionZero)
    {
        byte[] head =
        [
            0x1E, 0x05, 0x00, 0x01, 0x01, 0xF1, 0xF4, 0x02, 0x01, 0x02, 0x03, 0x03, 0x02, 0x04, weapon, 0x05, armor,
            0x06, 0x00, 0x96, 0x07, 0x0A, 0x0D, 0x00, 0xC8
        ];
        if (!detectionZero)
        {
            return [.. head, 0x1F];
        }

        return [.. head, 0x0E, 0x00, 0x00, 0x1F];
    }

    /// <summary>E, with its key 1 word and its effect (key 2).</summary>
    private static byte[] SpellE(byte high, byte low, byte effect)
    {
        return
        [
            0x1E, 0x08, 0x00, 0x02, 0x01, high, low, 0x02, effect, 0x03, 0x0A, 0x04, 0x14, 0x05, 0x1E, 0x06, 0x00, 0x3A,
            0x98, 0x07, 0x04, 0x09, 0x05, 0x0A, 0x7F, 0x0B, 0x05, 0x0E, 0x00, 0xC8, 0x1F
        ];
    }

    private static byte[] StartupBytes(byte[] potion, byte[] playerClass, byte[] spell)
    {
        return OblivionMobileScriptBytes.Build([OblivionMobileScriptBytes.Chunk(1, 0x02)],
            [.. TemplateT(), .. WeaponA(), .. ArmorB(), .. potion, .. playerClass, .. spell]);
    }

    private static OblivionMobileScript Startup()
    {
        return OblivionMobileScript.Parse(
            StartupBytes(PotionC(120000), ClassD(0x01, 0x02, false), SpellE(0xF0, 0xB2, 0x03)),
            "startup.scr");
    }

    private static OblivionMobileScript LevelScript()
    {
        byte[] definitions =
        [
            0x1E, 0x06, 0x00, 0x01, 0x02, 0x00, 0x19, 0x1F,
            0x1E, 0x06, 0x00, 0x02, 0x03, 0x01, 0x04, 0x02, 0x1F,
            0x1E, 0x0A, 0x00, 0x01, 0x01, 0x02, 0x02, 0x03, 0x03, 0x05, 0x1F,
            0x1E, 0x0A, 0x00, 0x03, 0x01, 0x01, 0x02, 0x00, 0x03, 0x01, 0x1F,
            0x1E, 0x09, 0x00, 0x01, 0x01, 0x00, 0x28, 0x02, 0x00, 0x1E, 0x03, 0x05, 0x04, 0x06, 0x0D, 0x07, 0x0E, 0x02,
            0x0F, 0x04, 0x10, 0x03, 0x11, 0x01, 0x12, 0x06, 0x13, 0x04, 0x14, 0x01, 0x14, 0x02, 0x1F,
            0x1E, 0x09, 0x00, 0x02, 0x01, 0x01, 0x2C, 0x14, 0x03, 0x1F,
            0x1E, 0x07, 0x00, 0x01, 0x01, 0x02, 0x02, 0x01, 0x1F
        ];
        return Parse("l.scr", definitions);
    }

    private static OblivionMobileScript Parse(string name, byte[] definitions)
    {
        return OblivionMobileScript.Parse(
            OblivionMobileScriptBytes.Build([OblivionMobileScriptBytes.Chunk(1, 0x02)], definitions), name);
    }

    private static OblivionMobileListingContext Context(OblivionMobileScript? startup)
    {
        IReadOnlyList<OblivionMobileActorTemplate> templates = NoTemplates;
        if (startup is not null)
        {
            templates = OblivionMobileActorTemplates.Read(startup);
        }

        return new OblivionMobileListingContext(OblivionMobileInterpreter.English20060714, Text, "test tables",
            templates, startup, Text);
    }

    private static (string Name, object Value)[] Fields(OblivionMobileScript script, int offset,
        OblivionMobileListingContext context)
    {
        var block = script.Blocks.Single(candidate => candidate.Offset == offset);
        return [.. OblivionMobileBlockFields.Describe(block, script, context).Select(static field => (field.Name, field.Value))];
    }

    private static object FieldOf(OblivionMobileScript script, int offset, OblivionMobileListingContext context,
        string name)
    {
        return Fields(script, offset, context).Single(field => field.Name == name).Value;
    }

    /// <summary>
    ///     Block A. Near misses: key 2 under its number (<c>Key2</c>); a sell price of price / 2 (20); the inline name
    ///     printed with a lang form.
    /// </summary>
    [Fact]
    public void Weapon_RowNameTypeRatingPrice()
    {
        var startup = Startup();

        Assert.Equal(21, startup.Blocks[1].Offset);
        Assert.Equal(24, startup.Blocks[1].Length);
        Assert.Equal(WeaponFields, Fields(startup, 21, Context(startup)));
        var name = OblivionMobileBlockFields.Describe(startup.Blocks[1], startup, Context(startup))[1];
        Assert.True(name.IsGameText);
        Assert.Null(name.LangId);
    }

    /// <summary>
    ///     Block B: the unread keys say so, key 5 in decimal. Near misses: the listing's old hex form (<c>0x0493E0</c>); the
    ///     audit's rejected label <c>ArmorWeight</c> for key 2; the lang id lost from the Name field.
    /// </summary>
    [Fact]
    public void Armor_UnreadKeysAreDecimalAndMarked()
    {
        var startup = Startup();

        Assert.Equal(ArmorFields, Fields(startup, 45, Context(startup)));
        var name = OblivionMobileBlockFields.Describe(startup.Blocks[2], startup, Context(startup))[1];
        Assert.Equal((ushort)414, name.LangId);
        Assert.False(name.IsGameText);
    }

    /// <summary>
    ///     Block C, timed, with two edges of the 16-bit duration (key 5 = 01 00 00 = 65,536, whose low 16 bits are 0, and
    ///     00 00 00 = 0, not timed). Near misses: an unsigned 16-bit view (54464); RestoreHealth shown plain for a timed
    ///     potion; a 16-bit 0 taken as a timer that runs (the "s negative" test of the design before its review).
    /// </summary>
    [Fact]
    public void Potion_Timed_IgnoresRestoreHealthAndWraps()
    {
        var startup = Startup();

        Assert.Equal(TimedPotionFields, Fields(startup, 67, Context(startup)));

        var wrapped = OblivionMobileScript.Parse(
            StartupBytes(PotionC(65536), ClassD(0x01, 0x02, false), SpellE(0xF0, 0xB2, 0x03)), "startup.scr");
        Assert.Equal(
            "65536 ms (the Help page shows 65 seconds; the game keeps it in 16 bits as 0, so it never expires on its own: the bonuses end when a self spell of the drinker expires, when a save is loaded, or are overwritten by the next timed potion; the raised maximum magicka is never lowered by an expiry)",
            FieldOf(wrapped, 67, Context(wrapped), "Duration"));

        var zero = OblivionMobileScript.Parse(
            StartupBytes(PotionC(0), ClassD(0x01, 0x02, false), SpellE(0xF0, 0xB2, 0x03)), "startup.scr");
        Assert.Equal("0 ms (not timed; the Help page shows no duration)", FieldOf(zero, 67, Context(zero), "Duration"));
        Assert.Equal(25, FieldOf(zero, 67, Context(zero), "RestoreHealth"));
        Assert.Equal("instant (key 5 not set)", FieldOf(zero, 67, Context(zero), "Use"));
    }

    /// <summary>
    ///     C without key 5 (23 bytes at 67): the bonuses are ignored, the restores count. Near miss: one gloss for both kinds
    ///     of potion.
    /// </summary>
    [Fact]
    public void Potion_Instant_IgnoresTheBonuses()
    {
        var startup = OblivionMobileScript.Parse(
            StartupBytes(PotionC(null), ClassD(0x01, 0x02, false), SpellE(0xF0, 0xB2, 0x03)), "startup.scr");

        Assert.Equal(23, startup.Blocks[3].Length);
        Assert.Equal(InstantPotionFields, Fields(startup, 67, Context(startup)));
    }

    /// <summary>
    ///     Block D: the skill and spell lists are one field each, in file order. Near misses: skill names off by one (lang
    ///     522 + n gives "lang 523: no text in force" and "Heavy Armor" for 3 + 522 = 525, which is not in the table); a
    ///     field per list entry (two Skills keys); attributes shown unscaled.
    /// </summary>
    [Fact]
    public void PlayerClass_ListsAreSignedSideLists()
    {
        var startup = Startup();

        Assert.Equal(94, startup.Blocks[4].Offset);
        Assert.Equal(26, startup.Blocks[4].Length);
        Assert.Equal(ClassFields, Fields(startup, 94, Context(startup)));
    }

    /// <summary>
    ///     Effect 3 follows key 1: F0 B2 is lang 178 (area damage), F0 B3 lang 179 (heal; no text in the fixture's table),
    ///     F1 9E lang 414 (a projectile). For F0 B2 the whole list. Near misses: effect 3 described from key 2 alone; the
    ///     cast's magnitude given as the projectile's damage.
    /// </summary>
    [Theory]
    [InlineData(0xF0, 0xB2, "3 (area damage: key 1 is text 0xF0B2)", "Lightning Storm",
        "10 (damage per hit to every enemy within Range)")]
    [InlineData(0xF0, 0xB3, "3 (heal: key 1 is text 0xF0B3)", "lang 179 (no text in force)",
        "10 (health restored; the sign is ignored)")]
    [InlineData(0xF1, 0x9E, "3 (projectile)", "Champion",
        "10 (projectile damage, taken when it hits from the caster's readied spell at that moment, by the caster's level then; halved when the caster is not the player)")]
    public void Spell_TypeThreeFollowsKeyOne(int high, int low, string effect, string name, string novice)
    {
        var startup = OblivionMobileScript.Parse(
            StartupBytes(PotionC(120000), ClassD(0x01, 0x02, false), SpellE((byte)high, (byte)low, 0x03)),
            "startup.scr");
        var context = Context(startup);

        Assert.Equal(effect, FieldOf(startup, 120, context, "Effect"));
        Assert.Equal(name, FieldOf(startup, 120, context, "Name"));
        Assert.Equal(novice, FieldOf(startup, 120, context, "NoviceMagnitude"));
        if (low == 0xB2)
        {
            Assert.Equal(SpellFields, Fields(startup, 120, context));
        }
    }

    /// <summary>
    ///     The magnitude's unit follows key 2 (E's bytes with key 2 = 0, 1, 2, 4, 5, 6). Near misses: effect 2 without the
    ///     poison (the audit's reading); one unit for every effect.
    /// </summary>
    [Theory]
    [InlineData(0, "0 (armor bonus)", "10 (armor rating points while the spell lasts)")]
    [InlineData(1, "1 (weapon damage bonus)",
        "10 (weapon damage points per hit while the spell lasts, on attacks made without a readied spell)")]
    [InlineData(2, "2 (summons a scamp, then poisons every enemy within Range as effect 4)",
        "10 (poison damage per tick to every enemy within Range, and one hit at once)")]
    [InlineData(4, "4 (area poison)", "10 (poison damage per tick to every enemy within Range, and one hit at once)")]
    [InlineData(5, "5 (dodge bonus)", "10 (percent added to the caster's dodge factor of 100)")]
    [InlineData(6, "6 (cures poison)", "10 (not used by the effect)")]
    public void Spell_MagnitudeUnitFollowsTheEffect(int effectByte, string effect, string novice)
    {
        var startup = OblivionMobileScript.Parse(
            StartupBytes(PotionC(120000), ClassD(0x01, 0x02, false), SpellE(0xF0, 0xB2, (byte)effectByte)),
            "startup.scr");
        var context = Context(startup);

        Assert.Equal(effect, FieldOf(startup, 120, context, "Effect"));
        Assert.Equal(novice, FieldOf(startup, 120, context, "NoviceMagnitude"));
    }

    /// <summary>
    ///     D with key 4 = 0 and key 5 = 0: weapon row 0 is the game's "nothing", armor row 0 plain "none". Near miss: one
    ///     wording for every table.
    /// </summary>
    [Fact]
    public void WeaponRowZero_GivesNothing()
    {
        var startup = OblivionMobileScript.Parse(
            StartupBytes(PotionC(120000), ClassD(0x00, 0x00, false), SpellE(0xF0, 0xB2, 0x03)), "startup.scr");
        var context = Context(startup);

        Assert.Equal("0 (none: the game gives nothing for weapon row 0)", FieldOf(startup, 94, context, "StartingWeapon"));
        Assert.Equal("0 (none)", FieldOf(startup, 94, context, "StartingArmor"));
    }

    /// <summary>
    ///     D plus key 14 = u16 0 (0E 00 00): the template apply's default, and the medium label named. Near miss: the audit's
    ///     "every class gets 300" printed as a class value.
    /// </summary>
    [Fact]
    public void ClassDetectionRangeZero_IsTheTemplateDefault()
    {
        var startup = OblivionMobileScript.Parse(
            StartupBytes(PotionC(120000), ClassD(0x01, 0x02, true), SpellE(0xF0, 0xB2, 0x03)),
            "startup.scr");
        var context = Context(startup);

        Assert.Equal(
            "0 (the game cannot tell it from an absent key; at the player's first spawn the game replaces a detection range of 0 by its default of 300)",
            FieldOf(startup, 94, context, "DetectionRange"));
        Assert.Equal("Detection Range (key 14): medium", FieldOf(startup, 94, context, "AuditConfidence"));
    }

    /// <summary>
    ///     A kind-0 block at 4 (1E 00, key 0 = 2, key 18 = 2, 1F) in the listing. Near misses: the audit's "every 2 to 4 s";
    ///     the confidence note without the value-2 reading.
    /// </summary>
    [Fact]
    public void CombatStyleTwo_IsTheVanishRoutine()
    {
        byte[] definitions = [0x1E, 0x00, 0x00, 0x02, 0x12, 0x02, 0x1F];
        var script = Parse("t.scr", definitions);

        var line = OblivionMobileScriptListing.Lines(script, Context(null))
            .Single(static candidate => candidate.Kind == OblivionMobileListingLineKind.Block).Text;

        Assert.Equal(
            "block at 4: kind 0 (Actor Template): Slot=2; CombatStyle=2 (casts at each attack; when its timer has run out it vanishes at an attack, and once the timer has fallen 1000 further it reappears, at a later attack, at a random open spot within 499 world units of the player on each axis; a successful reappearance restarts the timer at 2000 to 3999); AuditConfidence=Combat Style (key 18): medium; the value 2 has since been read in all three builds",
            line);
    }

    /// <summary>
    ///     Two kind-7 blocks in one script: 50 pairs of 00 01 at 4 (100 data bytes, 103 bytes) and 49 pairs at 107 (98
    ///     data bytes). Near misses: a throw; the bound at 98 tested with &gt;= (the second block marked); no mark on the
    ///     first; the second block's replacement not stated.
    /// </summary>
    [Fact]
    public void ShopStockOf100Bytes_IsMarked()
    {
        byte[] definitions = [.. ShopStock(50), .. ShopStock(49)];
        var script = Parse("s.scr", definitions);
        var context = Context(null);

        var first = Fields(script, 4, context);
        Assert.Equal(
            ("ShopStockLoadError",
                (object)"the block holds 100 data bytes; the game's 100-entry list keeps 98 and then writes a -1 terminator, which overruns it (the load fails: Inferred from the array size)"),
            first[0]);
        Assert.Equal(("PairCount", (object)50), first[1]);
        Assert.StartsWith("(0 weapon, 1), (0 weapon, 1), ", (string)first[2].Value, StringComparison.Ordinal);

        var second = Fields(script, 107, context);
        Assert.Equal(
            ("ReplacesShopList",
                (object)"replaces this script's earlier shop list from its first entry (the game keeps only the last block's list)"),
            second[0]);
        Assert.Equal(("PairCount", (object)49), second[1]);
        Assert.DoesNotContain(second, static field => field.Name == "ShopStockLoadError");
        Assert.DoesNotContain(first, static field => field.Name == "ReplacesShopList");
    }

    /// <summary>
    ///     Three blocks at 4, 29 and 44. X (25 bytes): key 1 = u16 200 (low byte 0xC8 = -56 signed), key 2 = u16 30, key 3
    ///     = 0xC8 = 200, key 20 = 1 to 6. Y (15 bytes): key 0 = 2, key 20 = 7 to 11. Z (11 bytes): loot row 1 with pickup
    ///     0x1B = 27. Near misses: a size note on both fields (Columns 30 has a positive low byte); "Open" left in the
    ///     texts; the 11th entry not marked; the pickup 27 described as a missing row.
    /// </summary>
    [Fact]
    public void GeneratorEdges_FollowTheAnswers()
    {
        byte[] definitions =
        [
            0x1E, 0x09, 0x00, 0x01, 0x01, 0x00, 0xC8, 0x02, 0x00, 0x1E, 0x03, 0xC8, 0x14, 0x01, 0x14, 0x02, 0x14, 0x03,
            0x14, 0x04, 0x14, 0x05, 0x14, 0x06, 0x1F,
            0x1E, 0x09, 0x00, 0x02, 0x14, 0x07, 0x14, 0x08, 0x14, 0x09, 0x14, 0x0A, 0x14, 0x0B, 0x1F,
            0x1E, 0x0A, 0x00, 0x01, 0x01, 0x1B, 0x02, 0x03, 0x03, 0x01, 0x1F
        ];
        var script = Parse("g.scr", definitions);
        var context = Context(null);

        Assert.Equal(
            "200 (the generator uses its low byte as a signed byte, -56; the game's generator fails on this size)",
            FieldOf(script, 4, context, "Rows"));
        Assert.Equal(30, FieldOf(script, 4, context, "Columns"));
        Assert.Equal(
            "200 (the game narrows it to a byte, -56, and draws the frame with that id; a frame the set lacks makes the draw fail)",
            FieldOf(script, 4, context, "WallTile"));
        Assert.Equal(
            "appends 7, 8, 9, 10, 11: entries 7 to 11 of the script's one list, which every GENLEVEL of the script places from its start (the list: the script record's ScriptPickupList); past the game's 10-entry list: the game's script loader fails on entry 11",
            FieldOf(script, 29, context, "ScriptPickupList"));
        Assert.Equal(
            "27 (outside the 25 pickup rows: the game returns loot row 27 (25 to 29) or nothing (30 and up))",
            FieldOf(script, 44, context, "Pickup"));

        var list = OblivionMobileBlockFields.ScriptPickupListText(script, context);
        Assert.NotNull(list);
        Assert.Contains(
            ", 10 (this script defines no pickup row 10; a row an earlier script left may be in force), 11 (",
            list, StringComparison.Ordinal);
        Assert.EndsWith(
            "11 (this script defines no pickup row 11; a row an earlier script left may be in force; past the game's 10-entry list: the game's script loader fails on this entry)",
            list, StringComparison.Ordinal);
    }

    /// <summary>
    ///     G and H: gold first, then ARMOR before the weapon. Near miss: the weapon tested before the armor (H would give
    ///     "weapon row 1, Iron Sword").
    /// </summary>
    [Fact]
    public void Pickup_GoldThenArmorThenWeapon()
    {
        var startup = Startup();
        var level = LevelScript();
        var context = Context(startup);

        Assert.Equal(GoldPickupFields, Fields(level, 4, context));
        Assert.Equal(ArmorPickupFields, Fields(level, 12, context));
        Assert.Equal("armor row 2, Champion", OblivionMobileBlockFields.PickupGives(level, 2, context));
        Assert.Null(OblivionMobileBlockFields.PickupGives(level, 3, context));

        // 1E 06 00 03 03 00 05 02 1F: weapon key 0 (skipped by the game), potion row 2.
        byte[] skipped = [0x1E, 0x06, 0x00, 0x03, 0x03, 0x00, 0x05, 0x02, 0x1F];
        var potionPickup = Parse("w.scr", skipped);
        Assert.Equal("0 (not set)", FieldOf(potionPickup, 4, context, "Weapon"));
        Assert.Equal("potion row 2", FieldOf(potionPickup, 4, context, "Gives"));
    }

    /// <summary>
    ///     I and J, then two scripts for the other two stops: loot row 1 with Pickup 0 (1E 0A 00 01 01 00 02 03 03 01 1F)
    ///     before row 2, and loot row 1 with divisor 0 (1E 0A 00 01 01 01 02 00 03 01 1F) before row 2 (1E 0A 00 02 01 01
    ///     02 03 03 01 1F). Near misses: J "Reached: yes"; any "1 in N" or probability wording; a divisor of 0 on an
    ///     earlier row ignored (review F6).
    /// </summary>
    [Fact]
    public void LootDrop_ReachedStopsAtAnEmptyRow()
    {
        var startup = Startup();
        var level = LevelScript();
        var context = Context(startup);

        Assert.Equal(FirstLootFields, Fields(level, 21, context));
        Assert.Equal(ThirdLootFields, Fields(level, 32, context));
        Assert.DoesNotContain(Fields(level, 21, context), static field =>
            field.Value is string text && text.Contains("1 in", StringComparison.Ordinal));

        byte[] secondRow = [0x1E, 0x0A, 0x00, 0x02, 0x01, 0x01, 0x02, 0x03, 0x03, 0x01, 0x1F];
        byte[] emptyFirstBytes = [0x1E, 0x0A, 0x00, 0x01, 0x01, 0x00, 0x02, 0x03, 0x03, 0x01, 0x1F, .. secondRow];
        var emptyFirst = Parse("e.scr", emptyFirstBytes);
        Assert.Equal("0 (ends the table)", FieldOf(emptyFirst, 4, context, "Pickup"));
        Assert.Equal("no: loot row 1 has Pickup 0, which ends the table", FieldOf(emptyFirst, 15, context, "Reached"));

        byte[] zeroDivisorBytes = [0x1E, 0x0A, 0x00, 0x01, 0x01, 0x01, 0x02, 0x00, 0x03, 0x01, 0x1F, .. secondRow];
        var zeroDivisor = Parse("z.scr", zeroDivisorBytes);
        Assert.Equal("yes", FieldOf(zeroDivisor, 4, context, "Reached"));
        Assert.Equal("no: loot row 1 has Roll Divisor 0, so the game divides by zero there",
            FieldOf(zeroDivisor, 15, context, "Reached"));
    }

    /// <summary>
    ///     K and L: one list per script, not per block. Near misses: a per-block list (L "appends 3: entry 1"); Rows 300
    ///     printed bare; the list text of a row that is not defined left without its note.
    /// </summary>
    [Fact]
    public void LevelGenerator_OneListPerScript()
    {
        var startup = Startup();
        var level = LevelScript();
        var context = Context(startup);

        Assert.Equal(FirstGeneratorFields, Fields(level, 43, context));
        Assert.Equal(SecondGeneratorFields, Fields(level, 76, context));
        Assert.Equal(LevelListEntries, OblivionMobileBlockFields.ScriptPickupEntries(level));
        Assert.Equal(
            "1 (gives 25 Gold), 2 (gives armor row 2, Champion), 3 (this script defines no pickup row 3; a row an earlier script left may be in force)",
            OblivionMobileBlockFields.ScriptPickupListText(level, context));
        Assert.Null(OblivionMobileBlockFields.ScriptPickupListText(startup, context));
    }

    /// <summary>
    ///     M: the categories are the shop's numbering (0 weapon, 1 armor, 2 potion), each item resolved in its table. Near
    ///     miss: category taken as a block kind (0 would resolve nothing, 1 an armor of kind 1 by accident).
    /// </summary>
    [Fact]
    public void ShopStock_CategoriesAreTheShopsNumbering()
    {
        var startup = Startup();
        var level = LevelScript();

        Assert.Equal(ShopFields, Fields(level, 86, Context(startup)));
    }

    /// <summary>
    ///     A pickup row written twice at 4 (1E 06 00 01 02 00 05 02 00 07 1F: key 2 twice, u16 5 then u16 7; 11 bytes) and
    ///     again at 15 (1E 06 00 01 05 01 1F), with no startup.scr. Near misses: the first value (5) kept; the rewrite not
    ///     stated; the second block marked as rewritten by the first.
    /// </summary>
    [Fact]
    public void RewrittenRowAndRepeatedKey_AreStated()
    {
        byte[] definitions =
            [0x1E, 0x06, 0x00, 0x01, 0x02, 0x00, 0x05, 0x02, 0x00, 0x07, 0x1F, 0x1E, 0x06, 0x00, 0x01, 0x05, 0x01, 0x1F];
        var script = Parse("r.scr", definitions);
        var context = Context(null);

        (string, object)[] first =
        [
            ("RewrittenBy", "the block at 15 (it fills the same row; the game copies each block's whole row at its 0x1F)"),
            ("RepeatedKeys", "key 2 (2 times; the last value counts)"),
            ("Slot", 1),
            ("Gold", 7),
            ("Gives", "7 Gold")
        ];
        (string, object)[] second =
        [
            ("Slot", 1),
            ("Potion", 1),
            ("Gives", "potion row 1")
        ];

        Assert.Equal(first, Fields(script, 4, context));
        Assert.Equal(second, Fields(script, 15, context));
    }

    /// <summary>
    ///     Key 0 is read signed and the LAST one counts: a pickup naming key 0 twice (1E 06 00 01 00 02 1F) fills row 2; a
    ///     pickup with no key 0 (1E 06 02 00 05 1F, at 11) is row 0; a loot block with key 0 = 0xC8 (1E 0A 00 C8 1F, at 17)
    ///     is row -56. Near misses: the first key 0 (row 1); an unsigned row (200, outside the table for another reason);
    ///     a missing row printed as nothing.
    /// </summary>
    [Fact]
    public void KeyZero_LastSignedWins_AndAbsentIsRowZero()
    {
        byte[] definitions =
            [0x1E, 0x06, 0x00, 0x01, 0x00, 0x02, 0x1F, 0x1E, 0x06, 0x02, 0x00, 0x05, 0x1F, 0x1E, 0x0A, 0x00, 0xC8, 0x1F];
        var script = Parse("k.scr", definitions);
        var context = Context(null);

        Assert.Equal(2, OblivionMobileBlockFields.SelectedRow(script.Blocks[0]));
        Assert.True(OblivionMobileBlockFields.HasKeyZero(script.Blocks[0]));
        Assert.Equal(("RepeatedKeys", (object)"key 0 (2 times; the last value selects the row)"), Fields(script, 4, context)[0]);
        Assert.Equal(2, FieldOf(script, 4, context, "Slot"));

        Assert.Equal(0, OblivionMobileBlockFields.SelectedRow(script.Blocks[1]));
        Assert.False(OblivionMobileBlockFields.HasKeyZero(script.Blocks[1]));
        Assert.Equal(("Slot", (object)"0 (the block names no row; the game copies it over row 0)"),
            Fields(script, 11, context)[0]);

        Assert.Equal(-56, OblivionMobileBlockFields.SelectedRow(script.Blocks[2]));
        Assert.Equal(-56, FieldOf(script, 17, context, "Slot"));
        Assert.Equal("row -56 is outside the 30 rows of the Loot Drop table: the game's loader throws here",
            FieldOf(script, 17, context, "LoadError"));
        Assert.Equal("no: row -56 is never tested", FieldOf(script, 17, context, "Reached"));
    }

    /// <summary>
    ///     Potion rows 11 (1E 02 00 0B 1F at 4) and 10 (1E 02 00 0A 1F at 9): the potion table has 11 rows, 0 to 10. Near
    ///     miss: the bound tested with &gt; (row 11 accepted).
    /// </summary>
    [Fact]
    public void RowOutsideTheTable_IsALoadError()
    {
        byte[] definitions = [0x1E, 0x02, 0x00, 0x0B, 0x1F, 0x1E, 0x02, 0x00, 0x0A, 0x1F];
        var script = Parse("p.scr", definitions);
        var context = Context(null);

        (string, object)[] outside =
        [
            ("LoadError", "row 11 is outside the 11 rows of the Potion table: the game's loader throws here"),
            ("Slot", 11),
            ("Use", "instant (key 5 not set)")
        ];
        (string, object)[] inside =
        [
            ("Slot", 10),
            ("Use", "instant (key 5 not set)")
        ];

        Assert.Equal(outside, Fields(script, 4, context));
        Assert.Equal(inside, Fields(script, 9, context));
    }

    /// <summary>
    ///     A weapon whose inline name is 128 "a" (1E 04 00 01 01 80 + 128 bytes + 1F, 135 bytes at 4), one of 127 (1E 04 00 01
    ///     01 7F + 127 bytes + 1F, 134 bytes at 139) and a template whose sprite set is 128 "a" (at 273). Near misses: the
    ///     bound at 127 tested with &gt;= (the 127-byte name marked); the field key instead of the audited label in the
    ///     text; a throw.
    /// </summary>
    [Fact]
    public void LongBlockString_IsReadAndMarked()
    {
        var a128 = new string('a', 128);
        var a127 = new string('a', 127);
        byte[] definitions =
        [
            0x1E, 0x04, 0x00, 0x01, 0x01, .. OblivionMobileScriptBytes.Text8(a128), 0x1F,
            0x1E, 0x04, 0x00, 0x02, 0x01, .. OblivionMobileScriptBytes.Text8(a127), 0x1F,
            0x1E, 0x00, 0x00, 0x01, 0x01, .. OblivionMobileScriptBytes.Text8(a128), 0x1F
        ];
        var script = Parse("n.scr", definitions);
        var context = Context(null);

        (string, object)[] marked =
        [
            ("StringLoadError",
                "Name (key 1) holds a string of 128 bytes; the game reads its length as a signed byte, so its own load of this block fails here"),
            ("Row", 1),
            ("Name", a128)
        ];
        (string, object)[] loads =
        [
            ("Row", 2),
            ("Name", a127)
        ];

        Assert.Equal(marked, Fields(script, 4, context));
        Assert.Equal(loads, Fields(script, 139, context));
        Assert.Equal(
            "Sprite Set (key 1) holds a string of 128 bytes; the game reads its length as a signed byte, so its own load of this block fails here",
            FieldOf(script, 273, context, "StringLoadError"));
    }

    /// <summary>
    ///     The listing prints the same fields: startup.scr's block lines at 4, 21 and 45, and l.scr's line for the script's
    ///     one pickup list after its last block. Near misses: the old <c>key 2=2</c> form; the lang form lost from the
    ///     armor's name; the inline name printed unquoted.
    /// </summary>
    [Fact]
    public void Listing_BlockLinesUseTheFieldKeys()
    {
        var startup = Startup();
        var context = Context(startup);

        var startupLines = OblivionMobileScriptListing.Lines(startup, context)
            .Where(static line => line.Kind == OblivionMobileListingLineKind.Block)
            .Select(static line => line.Text)
            .Take(3);
        Assert.Equal(StartupBlockLines, startupLines);

        var levelLines = OblivionMobileScriptListing.Lines(LevelScript(), context)
            .Where(static line => line.Kind == OblivionMobileListingLineKind.Block)
            .ToList();
        Assert.Equal(8, levelLines.Count);
        Assert.Null(levelLines[^1].Offset);
        Assert.Equal(
            "; script pickup list (kind 9 key 20; one list for the whole script): 1 (gives 25 Gold), 2 (gives armor row 2, Champion), 3 (this script defines no pickup row 3; a row an earlier script left may be in force)",
            levelLines[^1].Text);
    }

    /// <summary>
    ///     A pickup at 4 (1E 06 00 01 1F), then a block of kind 3 at 9 (1E 03 00 01 1F), label 1 at 4 + 10 + 3 = 17: the
    ///     reader stops at 9 with 17 - 3 - 9 = 5 unread bytes, and the listing says so after the read block. Near misses:
    ///     no line for the unread bytes (OM-BLOCKS-DECODE alone); the line at the code's start (14).
    /// </summary>
    [Fact]
    public void UnreadBlocks_HaveTheirOwnListingLine()
    {
        byte[] definitions = [0x1E, 0x06, 0x00, 0x01, 0x1F, 0x1E, 0x03, 0x00, 0x01, 0x1F];
        var script = Parse("u.scr", definitions);

        var lines = OblivionMobileScriptListing.Lines(script, Context(null))
            .Where(static line => line.Kind == OblivionMobileListingLineKind.Block)
            .ToList();

        Assert.Equal(2, lines.Count);
        Assert.Equal("block at 4: kind 6 (Pickup): Slot=1; Gives=nothing", lines[0].Text);
        Assert.Equal(9, lines[1].Offset);
        Assert.Equal(
            "unread from 9: 5 bytes from a block of kind 3, which no reader of the game handles; the game's loader stops reading blocks here",
            lines[1].Text);
    }

    /// <summary>
    ///     6,001 loot blocks in one script (54,009 definition bytes, below the 65,536 a u16 label offset allows): 5,999 of
    ///     row 1 (1E 0A 00 01 01 01 02 03 1F, 9 bytes each, at 4, 13, ..., 53,986), a last row-1 block with Pickup 0 at
    ///     4 + 5,999 x 9 = 53,995 (1E 0A 00 01 01 00 02 03 1F) and a row-2 block at 54,004. Every block is described, and
    ///     the listing lists all 6,001. Catches: an index that names the LAST block of a row as the rewrite (block 0 would
    ///     say 53,995, not 13); one that takes the FIRST block of row 1 for Reached (row 2 would say "yes"); one keyed by
    ///     kind alone (block 0 rewritten by the row-2 block). It cannot tell a quadratic walk from the index by its time:
    ///     no time is asserted, so a slow implementation still passes, only more slowly.
    /// </summary>
    [Fact]
    public void ManyBlocksOfOneRow_AreDescribedFromOneIndex()
    {
        var bytes = new List<byte>();
        for (var i = 0; i < 5999; i++)
        {
            bytes.AddRange(LootRowOne);
        }

        bytes.AddRange(LootRowOneEmpty);
        bytes.AddRange(LootRowTwo);
        var script = Parse("m.scr", [.. bytes]);
        var context = Context(null);

        Assert.Equal(6001, script.Blocks.Count);
        Assert.Equal(
            ("RewrittenBy", (object)"the block at 13 (it fills the same row; the game copies each block's whole row at its 0x1F)"),
            Fields(script, 4, context)[0]);
        Assert.Equal(
            ("RewrittenBy", (object)"the block at 53995 (it fills the same row; the game copies each block's whole row at its 0x1F)"),
            Fields(script, 53986, context)[0]);
        Assert.DoesNotContain(Fields(script, 53995, context), static field => field.Name == "RewrittenBy");
        Assert.Equal("no: loot row 1 has Pickup 0, which ends the table", FieldOf(script, 54004, context, "Reached"));
        Assert.Equal(6001, OblivionMobileScriptListing.Lines(script, context)
            .Count(static line => line.Kind == OblivionMobileListingLineKind.Block));
    }

    /// <summary>A kind-7 block of <paramref name="pairs" /> pairs of 00 01: 1E 07, the pairs, 1F.</summary>
    private static byte[] ShopStock(int pairs)
    {
        var bytes = new List<byte> { 0x1E, 0x07 };
        for (var i = 0; i < pairs; i++)
        {
            bytes.Add(0x00);
            bytes.Add(0x01);
        }

        bytes.Add(0x1F);
        return [.. bytes];
    }
}
