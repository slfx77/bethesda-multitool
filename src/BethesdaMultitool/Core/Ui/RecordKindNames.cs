using System.Collections.Frozen;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Ui;

/// <summary>
///     The kind of a record in a modder's words, one singular per signature, for the record panel's kind line
///     ("Projectile", then the editor ID). The words are the record tree's own type labels made singular
///     (EsmBrowserTreeBuilder.BuildTree and its generic subcategories) and Morrowind's table
///     (<c>Tes3RecordCategories</c>: Topic, Response, Start Script, Cell, Landscape, Path Grid). They are ours, like
///     the tree's labels, not a game's. Two signatures take the word the tree shows for the game: ALCH is a
///     "Consumable" and MGEF a "Base Effect" in every plugin game, where the tree lists them as the typed
///     "Consumables" and "Base Effects"; only Morrowind's generic records are a "Potion" and a "Magic Effect" (the
///     tree's "Potions" and "Magic Effects", picked by signature). A record a classic install's records analysis
///     synthesized takes the kind its record view names, a resource of the English catalog
///     (ClassicRecordViews.KindKey: "Location", "Region", "Song", "Mesh"). An unknown signature is returned as it is.
/// </summary>
internal static class RecordKindNames
{
    private static readonly FrozenDictionary<string, string> Singulars = new Dictionary<string, string>(
        StringComparer.Ordinal)
    {
        // Characters
        ["NPC_"] = "NPC",
        ["CREA"] = "Creature",
        ["RACE"] = "Race",
        ["FACT"] = "Faction",
        ["CLAS"] = "Class",
        ["BSGN"] = "Birthsign",
        ["SKIL"] = "Skill",
        ["BODY"] = "Body Part",
        ["BPTD"] = "Body Part Data",
        ["EYES"] = "Eyes",
        ["HAIR"] = "Hair",
        ["HDPT"] = "Head Part",
        ["VTYP"] = "Voice Type",
        ["AVIF"] = "Actor Value Info",

        // AI
        ["PACK"] = "AI Package",
        ["CSTY"] = "Combat Style",
        ["IDLE"] = "Idle Animation",

        // Quests & Dialogue
        ["QUST"] = "Quest",
        ["NOTE"] = "Note",
        ["BOOK"] = "Book",
        ["TERM"] = "Terminal",
        ["MESG"] = "Message",
        ["SCPT"] = "Script",
        ["DIAL"] = "Topic",
        ["INFO"] = "Response",
        ["SSCR"] = "Start Script",

        // Items
        ["WEAP"] = "Weapon",
        ["ARMO"] = "Armor",
        ["CLOT"] = "Clothing",
        ["ARMA"] = "Armor Addon",
        ["AMMO"] = "Ammo",
        ["ALCH"] = "Potion",
        ["INGR"] = "Ingredient",
        ["APPA"] = "Apparatus",
        ["REPA"] = "Repair Item",
        ["PROB"] = "Probe",
        ["LOCK"] = "Lockpick",
        ["MISC"] = "Misc Item",
        ["KEYM"] = "Key",
        ["CONT"] = "Container",

        // Abilities
        ["PERK"] = "Perk",
        ["SPEL"] = "Spell",
        ["ENCH"] = "Enchantment",
        ["MGEF"] = "Magic Effect",

        // World Objects
        ["WRLD"] = "Worldspace",
        ["CELL"] = "Cell",
        ["LAND"] = "Landscape",
        ["PGRD"] = "Path Grid",
        ["LVLI"] = "Leveled Item",
        ["LVLC"] = "Leveled Creature",
        ["LVLN"] = "Leveled NPC",
        ["LEVI"] = "Leveled Item",
        ["LEVC"] = "Leveled Creature",
        ["ACTI"] = "Activator",
        ["LIGH"] = "Light",
        ["DOOR"] = "Door",
        ["STAT"] = "Static",
        ["SCOL"] = "Static Collection",
        ["TREE"] = "Tree",
        ["GRAS"] = "Grass",
        ["PWAT"] = "Placeable Water",
        ["FURN"] = "Furniture",
        ["LTEX"] = "Land Texture",
        ["REGN"] = "Region",
        ["ECZN"] = "Encounter Zone",
        ["WATR"] = "Water",
        ["WTHR"] = "Weather",
        ["CLMT"] = "Climate",
        ["NAVM"] = "Nav Mesh",
        ["NAVI"] = "Nav Mesh Info Map",
        ["LGTM"] = "Lighting Template",

        // Game Data
        ["GMST"] = "Game Setting",
        ["GLOB"] = "Global",
        ["FLST"] = "Form List",
        ["IMOD"] = "Weapon Mod",
        ["RCPE"] = "Recipe",
        ["RCCT"] = "Recipe Category",
        ["COBJ"] = "Constructible Object",
        ["CHAL"] = "Challenge",
        ["REPU"] = "Reputation",
        ["RADS"] = "Radiation Stage",
        ["DEHY"] = "Dehydration Stage",
        ["HUNG"] = "Hunger Stage",
        ["SLPD"] = "Sleep Deprivation Stage",
        ["PROJ"] = "Projectile",
        ["EXPL"] = "Explosion",

        // Graphics
        ["TXST"] = "Texture Set",
        ["IMGS"] = "Image Space",
        ["IMAD"] = "Image Space Modifier",
        ["MSWP"] = "Material Swap",
        ["CAMS"] = "Camera Shot",
        ["CPTH"] = "Camera Path",
        ["EFSH"] = "Effect Shader",
        ["MICN"] = "Menu Icon",

        // Audio
        ["SOUN"] = "Sound",
        ["MUSC"] = "Music Type",
        ["SNDG"] = "Sound Generator",
        ["ASPC"] = "Acoustic Space",
        ["MSET"] = "Media Set",
        ["ALOC"] = "Audio Location Controller",

        // Misc Data
        ["MSTT"] = "Movable Static",
        ["TACT"] = "Talking Activator",
        ["ADDN"] = "Addon Node",
        ["ANIO"] = "Animated Object",
        ["IPCT"] = "Impact",
        ["IPDS"] = "Impact Data Set",
        ["DEBR"] = "Debris",
        ["RGDL"] = "Ragdoll",
        ["LSCR"] = "Load Screen",
        ["LSCT"] = "Load Screen Type",
        ["CHIP"] = "Casino Chip",
        ["CSNO"] = "Casino",
        ["CCRD"] = "Caravan Card",
        ["CDCK"] = "Caravan Deck",
        ["CMNY"] = "Caravan Money",
        ["DOBJ"] = "Default Object"
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>The kind of a record of <paramref name="signature" /> in <paramref name="game" />.</summary>
    /// <param name="signature">The record's four-character signature, for example <c>PROJ</c>.</param>
    /// <param name="game">The game the record belongs to.</param>
    /// <returns>The singular kind name, or the signature itself when the table has none.</returns>
    public static string For(string signature, BethesdaGame game)
    {
        ArgumentNullException.ThrowIfNull(signature);

        // A record a classic install's records analysis synthesized: the kind its record view names
        // (ClassicRecordViews.KindKey, by game), before the plugin games' table, where ALOC is another kind of record.
        if (ClassicRecordViews.KindKey(signature, game) is { } classicKind)
        {
            return ClassicRecordWords.Get(classicKind);
        }

        if (game != BethesdaGame.Morrowind)
        {
            if (string.Equals(signature, "ALCH", StringComparison.Ordinal))
            {
                return "Consumable";
            }

            if (string.Equals(signature, "MGEF", StringComparison.Ordinal))
            {
                return "Base Effect";
            }
        }

        return Singulars.TryGetValue(signature, out var name) ? name : signature;
    }
}
