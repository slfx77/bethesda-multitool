using System.Globalization;

namespace BethesdaMultitool.Core.Formats.VanBuren;

/// <summary>What a creature's chunk says in numbers: level, race, gender, age, attributes and skills.</summary>
/// <remarks>
///     Read in <c>F3.exe</c> on December 16, 2026. The loader (0x40B6A0) gives the order of the fields, and the script
///     functions that return them (<c>GetLevel</c>, <c>GetRace</c>, <c>GetGender</c>, 0x45ABE0 to 0x45AFC8) their
///     names; the age is what the character screen writes (0x426FFA). The skills stand in the order of that screen:
///     <c>GetTotalSkill</c> (0x409830) adds to each skill a multiple of one or two attributes, and only that order
///     gives every skill its own (an unarmed fighter's strength and endurance, a trader's charisma).
/// </remarks>
internal sealed class VanBurenCreatureNumbers
{
    private const int Strength = 0;
    private const int Perception = 1;
    private const int Endurance = 2;
    private const int Charisma = 3;
    private const int Intelligence = 4;
    private const int Agility = 5;

    /// <summary>The seven attributes in stored order, as in <c>English.stf</c> (string 51 and every second).</summary>
    public static IReadOnlyList<string> AttributeNames { get; } =
        ["Strength", "Perception", "Endurance", "Charisma", "Intelligence", "Agility", "Luck"];

    /// <summary>The thirteen skills in stored order, as <c>English.stf</c> spells them (string 83 and on).</summary>
    public static IReadOnlyList<string> SkillNames { get; } =
    [
        "Firearms", "Melee", "Unarmed", "Barter", "Persuasion", "Deception", "Mechanics", "Medic", "Outdoorsman",
        "Science", "Security", "Sneak", "Steal"
    ];

    /// <summary>The level.</summary>
    public required uint Level { get; init; }

    /// <summary>The race: 0 is a human, 3 an animal and 5 a machine on the build's templates.</summary>
    public required uint Race { get; init; }

    /// <summary>The age in years, 0 where none is given.</summary>
    public required uint Age { get; init; }

    /// <summary>The gender: 0 male, 1 female; a machine has 5.</summary>
    public required uint Gender { get; init; }

    /// <summary>The seven attributes.</summary>
    public required IReadOnlyList<uint> Attributes { get; init; }

    /// <summary>The skills that have points of their own, by number. A template leaves the others out.</summary>
    public required IReadOnlyDictionary<uint, uint> Skills { get; init; }

    /// <summary>The numbers of the tag skills.</summary>
    public required IReadOnlyList<uint> TagSkills { get; init; }

    /// <summary>The picture of its face, or empty.</summary>
    public required string Portrait { get; init; }

    /// <summary>The race by its name on the character screen, or by its number.</summary>
    public string RaceText => Race == 0 ? "Human" : Race.ToString(CultureInfo.InvariantCulture);

    /// <summary>The gender by its name, or by its number.</summary>
    public string GenderText => Gender switch
    {
        0 => "Male",
        1 => "Female",
        _ => Gender.ToString(CultureInfo.InvariantCulture)
    };

    /// <summary>Each skill with points of its own: its name, and its total with the points in brackets.</summary>
    public IEnumerable<(string Name, string Value)> SkillTexts => Skills
        .Where(static skill => skill.Key < SkillNames.Count)
        .OrderBy(static skill => skill.Key)
        .Select(skill => (SkillNames[(int)skill.Key], SkillText(skill.Key, skill.Value)));

    /// <summary>What the game adds to a skill's points for the attributes (0x409830).</summary>
    /// <param name="skill">The skill's number.</param>
    public uint Bonus(uint skill)
    {
        return skill switch
        {
            0 or 1 => 50,
            2 => Attributes[Endurance] + 2 * Attributes[Strength],
            3 or 4 => 3 * Attributes[Charisma],
            5 => Attributes[Intelligence] + 2 * Attributes[Charisma],
            6 or 7 => Attributes[Perception] + 2 * Attributes[Intelligence],
            8 => Attributes[Endurance] + 2 * Attributes[Perception],
            9 => 3 * Attributes[Intelligence],
            10 or 11 => Attributes[Agility] + 2 * Attributes[Perception],
            12 => Attributes[Perception] + 2 * Attributes[Agility],
            _ => 0
        };
    }

    private string SkillText(uint skill, uint points)
    {
        var tag = TagSkills.Contains(skill) ? ", tag skill" : string.Empty;
        return string.Create(CultureInfo.InvariantCulture, $"{points + Bonus(skill)} (base {points}{tag})");
    }
}
