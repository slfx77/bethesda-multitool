namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     FALL.EXE's tables of the names a quest program's stored values take, restated from the executable in the game's
///     own spellings ("Sorceror", "Sabretooth tiger", "Earth Atronach", "Wakazashi", "Shubbery"). The names inside
///     MONSTER.BSA's ENEMY000..042.CFG differ in spelling on 3 creatures, in name on 3 atronachs and in case on 14, and
///     CLASS03.CFG spells "Sorcerer"; the game never prints those (docs/formats/daggerfall-qbn-20261013.md section 5a).
///     <para>
///         FALL.EXE 1.07 addresses (link-time, object 3 based at 0x170000): the creature names, a pointer table at
///         0x1830E6 that the quest name lookup (qkey, <c>sub_2CE9E</c>) reads at 0x2D517 for a foe below 0x80; the
///         class names, a pointer table at 0x17CCFA it reads at 0x2D4FB as [0x17CAFA + 4 * id] for a foe of 0x80 and
///         up; the item templates, 288 records of 0x30 bytes at 0x17D22A whose first 32 bytes are the name (0x5DFE8);
///         the item groups, 29 pointers at 0x185F88 to lists of u16 template indices ended by 0xFFFF (0x5E5BA), null
///         for groups 4, 5 and 11; the talk building types, 13 bytes at 0x179D0C, and their names, a pointer table at
///         0x179D19 (0x18241..0x18293); the knightly orders, ten i16 faction ids at 0x17A270 (0x31FFD).
///     </para>
///     <para>
///         The 1.0 CD's FALL.EXE (1996-9-6) and the 1996-10-21 demo's hold the same creature, class, template and group
///         tables, compared entry by entry (1.0 at 0x172FBA, 0x16CBCE, 0x16D0FE, 0x175E60; the demo at 0x183032,
///         0x17CC46, 0x17D176, 0x185ED8). In both 1.07 and 1.0 the templates, the group lists stored back to back, the
///         talk building types and the knightly-order ids are found by content and every creature, class and talk name
///         is a NUL-bounded string (<c>DaggerfallQuestValueNamesRetailTests</c>).
///     </para>
/// </summary>
internal static class DaggerfallQuestValueTables
{
    /// <summary>
    ///     The creature-name table's entries (ids 0 to 42); past them its pointers run on into ingredient names.
    /// </summary>
    public const int CreatureCount = 43;

    /// <summary>The first class id: a foe of 0x80 and up is a class, its index the id and 0x7F.</summary>
    public const int FirstClassId = 0x80;

    /// <summary>
    ///     The class id whose name entry is a null pointer (index 19); the game loads ENEMY000.CFG for it.
    /// </summary>
    public const int NullClassId = 0x93;

    /// <summary>The item groups FALL.EXE lists (0 to 28).</summary>
    public const int ItemGroupCount = 29;

    /// <summary>The group whose subgroup counts MAGIC.DEF's records with +0x20 equal to 0 (<c>sub_60430</c>).</summary>
    public const int MagicItemGroup = 4;

    /// <summary>
    ///     The group whose subgroup counts MAGIC.DEF's records with +0x20 not 0, the artifacts (<c>sub_6077F</c>).
    /// </summary>
    public const int ArtifactGroup = 5;

    /// <summary>
    ///     The books, always template 0x115 (<c>sub_5DE74</c>); the game shows the title of the book it picks.
    /// </summary>
    public const int BookGroup = 7;

    /// <summary>The map group, built as template 0x11F (<c>sub_5E540</c>).</summary>
    public const int MapGroup = 11;

    /// <summary>The painting group, always template 0x11C whatever the subgroup (<c>sub_5DE74</c>).</summary>
    public const int PaintingGroup = 13;

    /// <summary>The gold group: for group 28 subgroup 0 the name lookup prints the amount, never a name.</summary>
    public const int GoldGroup = 28;

    /// <summary>The template of every book: "Book".</summary>
    public const int BookTemplate = 0x115;

    /// <summary>The template of every painting: "Painting".</summary>
    public const int PaintingTemplate = 0x11C;

    /// <summary>The template of every map: "Map".</summary>
    public const int MapTemplate = 0x11F;

    /// <summary>The faction type FALL.EXE resolves from its own list of ten knightly orders, not FACTION.TXT.</summary>
    public const int KnightlyOrderType = 10;

    /// <summary>
    ///     The building type with no talk name whose MAPS.BSA buildings carry the rulers' factions: a palace, inferred
    ///     (medium confidence).
    /// </summary>
    public const int PalaceBuildingType = 16;

    /// <summary>
    ///     The first home building type: the game takes any of 17 to 20 for any other. None has a talk name, and "home"
    ///     is inferred from MAPS.BSA, where they carry mostly no faction (medium confidence).
    /// </summary>
    public const int FirstHomeBuildingType = 17;

    /// <summary>The last home building type.</summary>
    public const int LastHomeBuildingType = 20;

    /// <summary>The creature names, by id (0x1830E6).</summary>
    public static IReadOnlyList<string> CreatureNames { get; } =
    [
        "Rat", "Imp", "Spriggan", "Giant bat", "Grizzly bear", "Sabretooth tiger", "Spider", "Orc", "Centaur",
        "Werewolf", "Nymph", "Slaughterfish", "Orc sergeant", "Harpy", "Wereboar", "Skeletal warrior", "Giant",
        "Zombie", "Ghost", "Mummy", "Giant scorpion", "Orc shaman", "Gargoyle", "Wraith", "Orc warlord",
        "Frost daedra", "Fire daedra", "Daedroth", "Vampire", "Daedra seducer", "Ancient vampire", "Daedra lord",
        "Lich", "Ancient lich", "Dragonling", "Fire Atronach", "Earth Atronach", "Air Atronach", "Water Atronach",
        "Horse", "Dragonling", "Dreugh", "Lamia"
    ];

    /// <summary>
    ///     The class names, by class index (id - 0x80; 0x17CCFA): 18 classes, then "Custom" (id 146), then a null
    ///     pointer (id 147).
    /// </summary>
    public static IReadOnlyList<string?> ClassNames { get; } =
    [
        "Mage", "Spellsword", "Battlemage", "Sorceror", "Healer", "Nightblade", "Bard", "Burglar", "Rogue", "Acrobat",
        "Thief", "Assassin", "Monk", "Archer", "Ranger", "Barbarian", "Warrior", "Knight", "Custom", null
    ];

    /// <summary>The 288 item template names, by template index (0x17D22A).</summary>
    public static IReadOnlyList<string> ItemTemplateNames { get; } =
    [
        "Ruby", "Emerald", "Sapphire", "Diamond", "Jade", "Turquoise", "Malachite", "Amber", "Twigs", "Green leaves",
        "Red flowers", "Yellow flowers", "Root tendrils", "Root bulb", "Pine branch", "Green berries", "Red berries",
        "Yellow berries", "Clover", "Red rose", "Yellow rose", "Black rose", "White rose", "Red poppy", "Black poppy",
        "Golden poppy", "White poppy", "Ginkgo leaves", "Bamboo", "Palm", "Aloe", "Fig", "Cactus", "Werewolf's blood",
        "Wereboar's tusk", "Fairy dragon's scales", "Nymph hair", "Unicorn horn", "Wraith essence", "Ectoplasm",
        "Ghoul's tongue", "Spider's venom", "Troll's blood", "Snake venom", "Gorgon snake", "Lich dust",
        "Dragon's scales", "Giant scorpion stinger", "Small scorpion stinger", "Mummy wrappings", "Giant's blood",
        "Basilisk's eye", "Gryphon's feather", "Daedra's heart", "Saint's hair", "Holy relic", "Big tooth",
        "Medium tooth", "Small tooth", "Pure water", "Rain water", "Orc's blood", "Elixir vitae", "Nectar", "Ichor",
        "Mercury", "Tin", "Brass", "Lodestone", "Sulphur", "Lead", "Iron", "Copper", "Silver", "Gold", "Platinum",
        "Ivory", "Pearl", "Indulcet", "Sursum", "Quaesto Vil", "Aegrotat", "Glass jar", "Glass bottle", "Decanter",
        "Clay jar", "Small sack", "Large sack", "Quiver", "Backpack", "Small chest", "Wine rack", "Large chest",
        "Small cart", "Horse", "Rowboat", "Large boat", "Small ship", "Large galley", "Deed to Townhouse",
        "Deed to House", "Deed to Manor", "Cuirass", "Gauntlets", "Greaves", "Left pauldron", "Right pauldron", "Helm",
        "Boots", "Buckler", "Round shield", "Kite shield", "Tower shield", "Dagger", "Tanto", "Staff", "Shortsword",
        "Wakazashi", "Broadsword", "Saber", "Longsword", "Katana", "Claymore", "Dai-katana", "Mace", "Flail",
        "Warhammer", "Battle axe", "War axe", "Short bow", "Long bow", "Arrow", "Spellbook", "Amulet", "Bracer",
        "Ring", "Bracelet", "Mark", "Torc", "Cloth Amulet", "Wand", "Straps", "Armbands", "Kimono", "Fancy Armbands",
        "Sash", "Eodoric", "Shoes", "Tall boots", "Boots", "Sandals", "Casual pants", "Breeches", "Short skirt",
        "Casual cloak", "Formal cloak", "Khajiit suit", "Dwynnen surcoat", "Short tunic", "Formal tunic", "Toga",
        "Reversible tunic", "Loincloth", "Plain robes", "Priest robes", "Short shirt", "Short shirt", "Long shirt",
        "Long shirt", "Short shirt", "Short shirt", "Long shirt", "Long shirt", "Open tunic", "Wrap", "Long skirt",
        "Anticlere surcoat", "Challenger straps", "Short shirt", "Long shirt", "Vest", "Champion straps", "Brassiere",
        "Formal brassiere", "Peasant blouse", "Eodoric", "Shoes", "Tall boots", "Boots", "Sandals", "Casual pants",
        "Casual cloak", "Formal cloak", "Khajiit suit", "Formal eodoric", "Evening gown", "Day gown", "Casual dress",
        "Strapless dress", "Loincloth", "Plain robes", "Priestess robes", "Short shirt", "Short shirt", "Long shirt",
        "Long shirt", "Short shirt", "Short shirt", "Long shirt", "Long shirt", "Open tunic", "Wrap", "Long skirt",
        "Tights", "Short shirt", "Long shirt", "Vest", "Plain single bed", "Fancy single bed", "Plain double bed",
        "Fancy double bed", "Large oak table", "Large cherry table", "Large mahogany table", "Large teak table",
        "Small oak table", "Small cherry table", "Small mahogany table", "Small teak table", "Oak chair",
        "Cherry chair", "Mahogany chair", "Teak chair", "Curtains", "Fancy curtains", "Large pillow", "Small pillow",
        "Small plain rug", "Large plain rug", "Small fine rug", "Large fine rug", "Large tapestry", "Medium tapestry",
        "Small tapestry", "Large skins", "Small skins", "Candelabra", "Torch", "Lantern", "Bandage", "Shubbery",
        "Flowers", "Oil", "Candle", "Telescope", "Scales", "Globe", "Skeleton", "Prayer beads", "Rare symbol",
        "Common symbol", "Bell", "Holy water", "Talisman", "Religious item", "Small statue", "Large statue", "Icon",
        "Scarab", "Holy candle", "Holy dagger", "Holy tome", "Altar", "Font", "Soul Trap", "Letter of Credit",
        "Gold pieces", "Book", "Potion Recipe", "Parchment", "Totem", "Dead body", "Mantella", "Finger", "Painting",
        "House deed", "Ship deed", "Map"
    ];

    /// <summary>
    ///     Each item group's template indices, by group (0x185F88): null for groups 4 and 5 (MAGIC.DEF) and 11 (the
    ///     map), whose builders take no list.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<int>?> ItemGroups { get; } =
    [
        [78, 79, 80, 81],
        [82, 83, 84, 85, 86, 87, 88, 89, 90, 91, 92],
        [102, 103, 104, 105, 106, 107, 108, 109, 110, 111, 112],
        [113, 114, 115, 116, 117, 118, 119, 120, 121, 122, 123, 124, 125, 126, 127, 128, 129, 130, 131],
        null,
        null,
        [
            141, 142, 143, 144, 145, 146, 147, 148, 149, 150, 151, 152, 153, 154, 155, 156, 157, 158, 159, 160, 161,
            162, 163, 164, 165, 166, 167, 168, 169, 170, 171, 172, 173, 174, 175, 176, 177, 178, 179, 180, 181
        ],
        [277, 277, 277, 277],
        [
            217, 218, 219, 220, 221, 222, 223, 224, 225, 226, 227, 228, 229, 230, 231, 232, 233, 234, 235, 236, 237,
            238, 239, 240, 241, 242, 243, 244, 245
        ],
        [247, 248, 249, 252, 253, 279],
        [258, 259, 260, 261, 262, 263, 264, 265, 267, 268, 269, 270, 271],
        null,
        [
            182, 183, 184, 185, 186, 187, 188, 189, 190, 191, 192, 193, 194, 195, 196, 197, 198, 199, 200, 201, 202,
            203, 204, 205, 206, 207, 208, 209, 210, 211, 212, 213, 214, 215, 216
        ],
        [284],
        [0, 1, 2, 3, 4, 5, 6, 7],
        [8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 23, 25],
        [8, 9, 10, 11, 12, 13, 15, 16, 17, 21, 22, 24, 26, 27, 28, 29, 30, 31, 32],
        [33, 35, 38, 39, 40, 41, 42, 43, 44, 45, 50, 51, 53, 54, 61],
        [46, 47, 48, 49, 52],
        [34, 36, 37],
        [55, 56, 57, 58, 59, 60, 62, 63, 64],
        [65, 66, 67, 68, 69, 70, 71, 72, 73, 74, 75],
        [76, 77],
        [93, 94, 95, 96, 97, 98],
        [99, 100, 101],
        [133, 134, 135, 136, 137, 138, 139, 140],
        [254, 255, 256, 257, 280, 281, 282, 283],
        [132, 274, 275, 0, 278, 281, 285, 286, 287],
        [276]
    ];

    /// <summary>
    ///     The talk menu's names of building types (the 13 types at 0x179D0C, their names at 0x179D19): types 1, 4, 7
    ///     and 16 and up have none.
    /// </summary>
    public static IReadOnlyDictionary<int, string> BuildingTalkNames { get; } = new Dictionary<int, string>
    {
        [0] = "Alchemists",
        [2] = "Armorers",
        [3] = "Banks",
        [5] = "Bookstores",
        [6] = "Clothing stores",
        [8] = "Gem stores",
        [9] = "General stores",
        [10] = "Libraries",
        [11] = "Guilds",
        [12] = "Pawn shops",
        [13] = "Weapon smiths",
        [14] = "Local temples",
        [15] = "Taverns"
    };

    /// <summary>
    ///     The ten knightly orders a faction type of 10 picks from at random (0x17A270, read at 0x31FFD after
    ///     <c>rand(0, 9)</c>): FACTION.TXT ids, each of type 2 there.
    /// </summary>
    public static IReadOnlyList<int> KnightlyOrders { get; } = [368, 408, 409, 410, 411, 413, 414, 415, 416, 417];

    /// <summary>A creature id's name, or null past the 43 creatures.</summary>
    public static string? CreatureName(int id)
    {
        return id >= 0 && id < CreatureCount ? CreatureNames[id] : null;
    }

    /// <summary>A class id's name (0x80 and up), or null for id 147 (a null pointer) and past the table.</summary>
    public static string? ClassName(int id)
    {
        var index = id - FirstClassId;
        return index >= 0 && index < ClassNames.Count ? ClassNames[index] : null;
    }
}
