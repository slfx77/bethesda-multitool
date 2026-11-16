namespace BethesdaMultitool.Core.Formats.Tes3;

/// <summary>
///     The record types each TES3 string field refers to, from xEdit's own target comments in
///     wbDefinitionsTES3.pas (<c>//[RACE]</c> and so on; the line of each is beside its row). Where xEdit names
///     only NPC_ for an INFO speaker (:1373) the speaker also resolves in CREA (ours: a creature id is a valid
///     speaker, Inferred); NPCS of RACE and BSGN and the DNAM travel cell are ours, the same field as :849 and the
///     DODT cell. Labels are the generated schema's (Tes3Schema.g.cs).
/// </summary>
internal static class Tes3ReferenceFields
{
    /// <summary>The items an NPCO or LEVI INAM names (wbDefinitionsTES3.pas:793, :1709).</summary>
    internal static readonly string[] Items =
    [
        "ALCH", "APPA", "ARMO", "BOOK", "CLOT", "INGR", "LEVI", "LIGH", "LOCK", "MISC", "PROB", "REPA", "WEAP"
    ];

    /// <summary>The objects an AI_A target names (:842).</summary>
    internal static readonly string[] AnyObject =
    [
        "ACTI", "ALCH", "APPA", "ARMO", "BODY", "BOOK", "CLOT", "CONT", "CREA", "DOOR", "ENCH", "INGR", "LIGH",
        "LEVC", "LEVI", "LOCK", "MISC", "NPC_", "PROB", "REPA", "SPEL", "STAT", "WEAP"
    ];

    /// <summary>An actor: NPC_, then CREA.</summary>
    internal static readonly string[] Actors = ["NPC_", "CREA"];

    internal static readonly string[] Scripts = ["SCPT"];
    internal static readonly string[] Enchantments = ["ENCH"];
    internal static readonly string[] Races = ["RACE"];
    internal static readonly string[] Classes = ["CLAS"];
    internal static readonly string[] Factions = ["FACT"];
    internal static readonly string[] BodyParts = ["BODY"];
    internal static readonly string[] Spells = ["SPEL"];
    internal static readonly string[] Cells = ["CELL"];
    internal static readonly string[] Creatures = ["CREA"];
    internal static readonly string[] LeveledCreatures = ["LEVC"];
    internal static readonly string[] Sounds = ["SOUN"];
    internal static readonly string[] Statics = ["STAT"];
    internal static readonly string[] Weapons = ["WEAP"];

    /// <summary>The record types a string field refers to, or null when the field is not a reference.</summary>
    /// <param name="recordType">The record's signature.</param>
    /// <param name="signature">The node's own subrecord signature, else its nearest ancestor's.</param>
    /// <param name="label">The node's label in the generated schema.</param>
    internal static string[]? Targets(string recordType, string? signature, string label)
    {
        switch (signature)
        {
            case null:
                return null;
            case "SCRI":
                return Scripts; // wbScript, :890
            case "ENAM":
                return Enchantments; // wbEnchantment, :970 (SPEL, ENCH and ALCH ENAM are structs, no string leaf)
        }

        return (recordType, signature) switch
        {
            ("NPC_", "RNAM") => Races, // :1852
            ("NPC_", "CNAM") => Classes, // :1855
            ("NPC_", "ANAM") => Factions, // :1858
            ("NPC_", "BNAM" or "KNAM") => BodyParts, // :1859, :1862
            ("NPC_" or "CREA" or "CONT", "NPCO") when label == "Item" => Items, // :793
            ("NPC_" or "CREA", "NPCS") => Spells, // :849
            ("RACE" or "BSGN", "NPCS") => Spells, // ours, the same field as :849
            ("NPC_" or "CREA", "AI_F" or "AI_E") when label == "Target" => Actors, // :827, :836
            ("NPC_" or "CREA", "AI_A") when label == "Target" => AnyObject, // :842
            ("NPC_" or "CREA", "CNDT" or "DNAM") => Cells, // :830, :839; the DNAM travel cell is ours
            ("CREA", "CNAM") => Creatures, // :1191
            ("ARMO" or "CLOT", "BNAM" or "CNAM") => BodyParts, // :741-742
            ("DOOR", "SNAM" or "ANAM") => Sounds, // :1274-1275
            ("LIGH", "SNAM") => Sounds, // :1751
            ("FACT", "ANAM") => Factions, // :1331
            ("INFO", "ONAM") => Actors, // :1373 names NPC_; CREA is ours
            ("INFO", "RNAM") => Races, // :1374
            ("INFO", "CNAM") => Classes, // :1375
            ("INFO", "FNAM") => Factions, // :1376
            ("INFO", "ANAM") => Cells, // :1377
            ("INFO", "DNAM") => Factions, // :1378
            ("LEVC", "CNAM") => Creatures, // :1684
            ("LEVI", "INAM") => Items, // :1709
            ("MGEF", "BSND" or "CSND" or "HSND" or "ASND") => Sounds, // :1813-1816
            ("MGEF", "CVFX" or "HVFX" or "AVFX") => Statics, // :1817, :1819, :1820
            ("MGEF", "BVFX") => Weapons, // :1818
            ("REGN", "BNAM") => LeveledCreatures, // :2154
            ("REGN", "SNAM") when label == "Sound" => Sounds, // :2158
            ("SNDG", "CNAM") => Creatures, // :2304
            ("SNDG", "SNAM") => Sounds, // :2307
            _ => null
        };
    }
}
