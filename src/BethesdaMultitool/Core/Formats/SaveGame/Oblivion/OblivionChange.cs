namespace BethesdaMultitool.Core.Formats.SaveGame.Oblivion;

/// <summary>A record that a save changes: its ID, type and flags, and where its data stands.</summary>
internal readonly record struct OblivionChange(uint FormId, byte Type, uint Flags, int Start, int Length)
{
    public const byte Person = 35;
    public const byte Creature = 36;
    public const byte PlacedObject = 49;
    public const byte PlacedPerson = 50;
    public const byte PlacedCreature = 51;
    public const byte Quest = 59;

    /// <summary>
    ///     The ID under which the game files two of the player's own states, a byte and a number, as if they were a person.
    /// </summary>
    public const uint PlayerState = 0xFEFFFFFF;

    /// <summary>The program's numbers for record types, from 4 on.</summary>
    private static readonly string[] TypeNames =
    [
        "GLOB", "CLAS", "FACT", "HAIR", "EYES", "RACE", "SOUN", "SKIL", "MGEF", "SCPT", "LTEX", "ENCH", "SPEL", "BSGN",
        "ACTI", "APPA", "ARMO", "BOOK", "CLOT", "CONT", "DOOR", "INGR", "LIGH", "MISC", "STAT", "GRAS", "TREE", "FLOR",
        "FURN", "WEAP", "AMMO", "NPC_", "CREA", "LVLC", "SLGM", "KEYM", "ALCH", "SBSP", "SGST", "LVLI", "SNDG", "WTHR",
        "CLMT", "REGN", "CELL", "REFR", "ACHR", "ACRE", "PGRD", "WRLD", "LAND", "TLOD", "ROAD", "DIAL", "INFO", "QUST",
        "IDLE", "PACK", "CSTY", "LSCR", "LVSP", "ANIO", "WATR", "EFSH"
    ];

    public bool IsPlaced =>
        Type is PlacedObject or PlacedPerson or PlacedCreature && FormId != PlayerState;

    public string TypeName => Type - 4 is >= 0 and var index && index < TypeNames.Length ? TypeNames[index] : $"{Type}";
}
