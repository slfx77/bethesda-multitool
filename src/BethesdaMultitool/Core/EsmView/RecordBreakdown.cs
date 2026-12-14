using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Models;

namespace BethesdaMultitool.Core.EsmView;

/// <summary>
///     The Overview's record breakdown: its totals line, its category cards (each a label and a count per row) and
///     the card of the record types the load did not parse. The Overview (SingleFileTab) and <c>stats --json</c> read
///     them here, so both state the same rows. The Overview draws a card only when one of its rows counts more than 0,
///     and a row only when its count is more than 0 (PropertyPanelBuilder).
/// </summary>
internal static class RecordBreakdown
{
    /// <summary>The line above the cards: what happened to the records, by the kind of source.</summary>
    internal static string TotalsText(RecordCollection r, AnalysisFileType fileType)
    {
        ArgumentNullException.ThrowIfNull(r);
        // The verb has to name what actually happened to the records. "Reconstructed" is the
        // DMP story — records rebuilt from a memory image — and it used to be applied to every
        // non-ESM source, so a classic install read "Total Records Processed: 0    Reconstructed:
        // 1,186" for records that were SYNTHESIZED from game tables and never processed as a
        // stream at all. That line also has no meaningful "processed" count, so it does not show one.
        return fileType switch
        {
            AnalysisFileType.ClassicGameData =>
                $"Synthesized: {r.TotalRecordsParsed:N0} records from the install",
            AnalysisFileType.EsmFile =>
                $"Total Records Processed: {r.TotalRecordsProcessed:N0}    Parsed: {r.TotalRecordsParsed:N0}",
            _ =>
                $"Total Records Processed: {r.TotalRecordsProcessed:N0}    Reconstructed: {r.TotalRecordsParsed:N0}"
        };
    }

    /// <summary>The title of the card of unparsed record types: a plugin's are not parsed, a dump's not reconstructed.</summary>
    internal static string UnparsedTitle(bool isEsmFile) =>
        isEsmFile ? "Other (not parsed)" : "Other (not reconstructed)";

    /// <summary>
    ///     The category cards, every row included (the Overview leaves out the rows that count 0): an array of
    ///     (category name, record label and count pairs).
    /// </summary>
    internal static (string Name, (string Label, int Count)[] Records)[] Categories(RecordCollection r)
    {
        ArgumentNullException.ThrowIfNull(r);
        // Games whose records have no typed list (Morrowind/TES3) land in GenericRecords. Count by
        // type and prefer the typed-list count, falling back to the generic group — so the breakdown
        // shows the same categories for every game. Consumed types are tracked for the catch-all.
        var byType = r.GenericRecords
            .GroupBy(x => x.RecordType, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        var consumed = new HashSet<string>(StringComparer.Ordinal);

        int C(int typed, params string[] types)
        {
            if (typed > 0)
            {
                return typed;
            }

            var sum = 0;
            foreach (var t in types)
            {
                if (byType.TryGetValue(t, out var n))
                {
                    sum += n;
                    consumed.Add(t);
                }
            }

            return sum;
        }

        var categories = new List<(string Name, (string Label, int Count)[] Records)>
        {
            ("Characters",
            [
                ("NPCs", C(r.Npcs.Count, "NPC_")), ("Creatures", C(r.Creatures.Count, "CREA")),
                ("Races", C(r.Races.Count, "RACE")), ("Factions", C(r.Factions.Count, "FACT")),
                ("Birthsigns", C(0, "BSGN")), ("Skills", C(0, "SKIL")), ("Body Parts", C(0, "BODY"))
            ]),
            ("Character Appearance",
            [
                ("Eyes", r.Eyes.Count), ("Hair", r.Hair.Count), ("Head Parts", r.HeadParts.Count),
                ("Voice Types", r.VoiceTypes.Count)
            ]),
            ("AI",
            [
                ("AI Packages", r.Packages.Count)
            ]),
            ("Quests & Dialogue",
            [
                ("Quests", r.Quests.Count), ("Dialog Topics", C(r.DialogTopics.Count, "DIAL")),
                ("Dialogue", C(r.Dialogues.Count, "INFO")),
                ("Notes", r.Notes.Count), ("Books", C(r.Books.Count, "BOOK")), ("Terminals", r.Terminals.Count),
                ("Scripts", C(r.Scripts.Count, "SCPT"))
            ]),
            ("Items",
            [
                ("Weapons", C(r.Weapons.Count, "WEAP")), ("Armor", C(r.Armor.Count, "ARMO")),
                ("Clothing", C(0, "CLOT")), ("Ammo", r.Ammo.Count), ("Consumables", r.Consumables.Count),
                ("Potions", C(0, "ALCH")), ("Ingredients", C(r.Ingredients.Count, "INGR")),
                ("Apparatus", C(0, "APPA")), ("Tools", C(0, "REPA", "PROB", "LOCK")),
                ("Misc Items", C(r.MiscItems.Count, "MISC")), ("Keys", r.Keys.Count),
                ("Containers", C(r.Containers.Count, "CONT")),
                ("Leveled Lists", C(r.LeveledLists.Count, "LEVI", "LEVC"))
            ]),
            ("Abilities",
            [
                ("Perks", r.Perks.Count), ("Spells", C(r.Spells.Count, "SPEL")),
                ("Enchantments", C(r.Enchantments.Count, "ENCH")), ("Magic Effects", C(0, "MGEF")),
                ("Base Effects", r.BaseEffects.Count)
            ]),
            ("World",
            [
                ("Cells", r.Cells.Count), ("Worldspaces", r.Worldspaces.Count),
                ("Map Markers", r.MapMarkers.Count), ("Land Textures", C(r.LandTextures.Count, "LTEX")),
                ("Regions", C(r.Regions.Count, "REGN")),
                ("Statics", C(r.Statics.Count, "STAT")), ("Doors", C(r.Doors.Count, "DOOR")),
                ("Lights", C(r.Lights.Count, "LIGH")),
                ("Furniture", r.Furniture.Count), ("Activators", C(r.Activators.Count, "ACTI"))
            ]),
            ("Gameplay",
            [
                ("Globals", C(r.Globals.Count, "GLOB")), ("Game Settings", C(r.GameSettings.Count, "GMST")),
                ("Classes", C(r.Classes.Count, "CLAS")),
                ("Challenges", r.Challenges.Count), ("Reputations", r.Reputations.Count),
                ("Messages", r.Messages.Count), ("Form Lists", r.FormLists.Count)
            ]),
            ("Audio",
            [
                ("Sounds", C(r.Sounds.Count, "SOUN")), ("Sound Generators", C(0, "SNDG"))
            ]),
            ("Crafting & Combat",
            [
                ("Weapon Mods", r.WeaponMods.Count), ("Recipes", r.Recipes.Count),
                ("Recipe Categories", r.RecipeCategories.Count),
                ("Constructible Objects", r.ConstructibleObjects.Count),
                ("Projectiles", r.Projectiles.Count),
                ("Explosions", r.Explosions.Count)
            ])
        };

        // Any generic types not mapped above (e.g. PGRD/SSCR) — surface them so the breakdown is complete.
        var other = byType
            .Where(kv => !consumed.Contains(kv.Key) && kv.Value > 0)
            .OrderByDescending(kv => kv.Value)
            .Select(kv => (kv.Key, kv.Value))
            .ToArray();
        if (other.Length > 0)
        {
            categories.Add(("Other Records", other));
        }

        return categories.ToArray();
    }

    /// <summary>The unparsed record types, most first, as (type, count) rows for their card.</summary>
    internal static (string Label, int Count)[] Unparsed(Dictionary<string, int> unparsedTypeCounts)
    {
        ArgumentNullException.ThrowIfNull(unparsedTypeCounts);
        return unparsedTypeCounts
            .OrderByDescending(x => x.Value)
            .Select(x => (x.Key, x.Value))
            .ToArray();
    }
}
