namespace BethesdaMultitool.Core.Formats.SaveGame.Oblivion;

/// <summary>The names behind the numbers of an Oblivion save, as the game's own program lists them.</summary>
internal static class OblivionActorValues
{
    public const int Health = 8;
    public const int Magicka = 9;
    public const int Fatigue = 10;
    public const int FirstSkill = 12;
    public const int AttributeCount = 8;
    public const int SkillCount = 21;

    public static readonly IReadOnlyList<string> Names =
    [
        "Strength", "Intelligence", "Willpower", "Agility", "Speed", "Endurance", "Personality", "Luck", "Health",
        "Magicka", "Fatigue", "Encumbrance", "Armorer", "Athletics", "Blade", "Block", "Blunt", "Hand to Hand",
        "Heavy Armor", "Alchemy", "Alteration", "Conjuration", "Destruction", "Illusion", "Mysticism", "Restoration",
        "Acrobatics", "Light Armor", "Marksman", "Mercantile", "Security", "Sneak", "Speechcraft", "Aggression",
        "Confidence", "Energy", "Responsibility", "Bounty", "Fame", "Infamy", "Magicka Multiplier",
        "Night-Eye Bonus", "Attack Bonus", "Defend Bonus", "Casting Penalty", "Blindness", "Chameleon",
        "Invisibility", "Paralysis", "Silence", "Confusion", "Detect Item Range", "Spell Absorb Chance",
        "Spell Reflect Chance", "Swim Speed Multiplier", "Water Breathing", "Water Walking", "Stunted Magicka",
        "Detect Life Range", "Reflect Damage", "Telekinesis", "Resist Fire", "Resist Frost", "Resist Disease",
        "Resist Magic", "Resist Normal Weapons", "Resist Paralysis", "Resist Poison", "Resist Shock", "Vampirism",
        "Darkness", "Resist Water Damage"
    ];

    /// <summary>The statistics page's rows in the order they are stored. The page leaves out numbers 1 and 23.</summary>
    public static readonly IReadOnlyList<string> Statistics =
    [
        "Days in Prison", "Statistic 1", "Skill Increases", "Training Sessions", "Largest Bounty", "Creatures Killed",
        "People Killed", "Places Discovered", "Locks Picked", "Picks Broken", "Souls Trapped", "Ingredients Eaten",
        "Potions Made", "Oblivion Gates Shut", "Horses Owned", "Houses Owned", "Stores Invested In", "Books Read",
        "Skill Books Read", "Artifacts Found", "Hours Slept", "Hours Waited", "Days as a Vampire", "Statistic 23",
        "People Fed On", "Jokes Told", "Diseases Contracted", "Nirnroots Found", "Items Stolen", "Pockets Picked",
        "Trespasses", "Assaults", "Murders", "Horses Stolen"
    ];

    public static int Count => Names.Count;

    public static string Find(uint value) => value < Count ? Names[(int)value] : $"Value {value}";
}
