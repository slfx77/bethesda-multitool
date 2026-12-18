using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Export.Csv;
using BethesdaMultitool.Core.Formats.Esm.Export.Report;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Script.Conditions;
using BethesdaMultitool.Core.Strings;

namespace BethesdaMultitool.Core.Formats.Esm.Export.Geck;

/// <summary>
///     Generates GECK-style text reports from semantic reconstruction results.
///     Delegates domain-specific report generation to dedicated writer classes.
///     Utility/formatting helpers live in <see cref="GeckReportHelpers" />.
/// </summary>
public static class GeckReportGenerator
{
    /// <summary>
    ///     Generate a complete report from semantic reconstruction results.
    /// </summary>
    public static string Generate(RecordCollection result,
        StringPoolSummary? stringPool = null,
        FormIdResolver? resolver = null)
    {
        var sb = new StringBuilder();
        resolver ??= result.CreateResolver();
        var conditions = ConditionDisplayContext.From(result, resolver);
        var isMemoryDumpInput = LooksLikeMemoryDumpInput(result);

        // Header
        GeckReportHelpers.AppendHeader(sb, "ESM Memory Dump Semantic Parse Report");
        sb.AppendLine();
        GeckReportHelpers.AppendSummary(sb, result);
        sb.AppendLine();

        // Characters
        if (result.Npcs.Count > 0)
        {
            GeckActorWriter.AppendNpcsSection(sb, result.Npcs, resolver, result.Races);
        }

        if (result.Creatures.Count > 0)
        {
            GeckActorWriter.AppendCreaturesSection(sb, result.Creatures, resolver);
        }

        if (result.Races.Count > 0)
        {
            GeckActorWriter.AppendRacesSection(sb, result.Races, resolver);
        }

        if (result.Classes.Count > 0)
        {
            GeckActorWriter.AppendClassesSection(sb, result.Classes);
        }

        if (result.Factions.Count > 0)
        {
            GeckFactionWriter.AppendFactionsSection(sb, result.Factions, resolver);
        }

        if (result.Reputations.Count > 0)
        {
            GeckFactionWriter.AppendReputationsSection(sb, result.Reputations);
        }

        if (result.Challenges.Count > 0)
        {
            GeckFactionWriter.AppendChallengesSection(sb, result.Challenges, resolver);
        }

        // Quests and Dialogue
        if (result.Quests.Count > 0)
        {
            GeckDialogueWriter.AppendQuestsSection(sb, result.Quests, resolver);
        }

        if (result.DialogTopics.Count > 0)
        {
            GeckDialogueWriter.AppendDialogTopicsSection(sb, result.DialogTopics, resolver);
        }

        if (result.Notes.Count > 0)
        {
            GeckDialogueWriter.AppendNotesSection(sb, result.Notes);
        }

        if (result.Books.Count > 0)
        {
            GeckDialogueWriter.AppendBooksSection(sb, result.Books, resolver);
        }

        if (result.Terminals.Count > 0)
        {
            GeckDialogueWriter.AppendTerminalsSection(sb, result.Terminals, resolver, conditions, isMemoryDumpInput);
        }

        if (result.Dialogues.Count > 0)
        {
            GeckDialogueWriter.AppendDialogueSection(sb, result.Dialogues, resolver, conditions, isMemoryDumpInput);
        }

        if (result.Messages.Count > 0)
        {
            GeckDialogueWriter.AppendMessagesSection(sb, result.Messages, resolver, conditions);
        }

        // Scripts
        if (result.Scripts.Count > 0)
        {
            GeckScriptWriter.AppendScriptsSection(sb, result.Scripts, resolver, isMemoryDumpInput);
        }

        // Items
        if (result.Weapons.Count > 0)
        {
            GeckItemWriter.AppendWeaponsSection(sb, result.Weapons, resolver);
        }

        if (result.Armor.Count > 0)
        {
            GeckItemWriter.AppendArmorSection(sb, result.Armor);
        }

        if (result.Ammo.Count > 0)
        {
            GeckItemWriter.AppendAmmoSection(sb, result.Ammo, resolver);
        }

        if (result.Consumables.Count > 0)
        {
            GeckItemWriter.AppendConsumablesSection(sb, result.Consumables, resolver);
        }

        if (result.MiscItems.Count > 0)
        {
            GeckItemWriter.AppendMiscItemsSection(sb, result.MiscItems);
        }

        if (result.Keys.Count > 0)
        {
            GeckItemWriter.AppendKeysSection(sb, result.Keys);
        }

        if (result.Containers.Count > 0)
        {
            GeckItemWriter.AppendContainersSection(sb, result.Containers, resolver);
        }

        if (result.Recipes.Count > 0)
        {
            GeckItemDetailWriter.AppendRecipesSection(sb, result.Recipes, resolver);
        }

        if (result.WeaponMods.Count > 0)
        {
            GeckItemDetailWriter.AppendWeaponModsSection(sb, result.WeaponMods);
        }

        // Abilities
        if (result.Perks.Count > 0)
        {
            GeckEffectsWriter.AppendPerksSection(sb, result.Perks, resolver);
        }

        if (result.Spells.Count > 0)
        {
            GeckEffectsWriter.AppendSpellsSection(sb, result.Spells, resolver);
        }

        if (result.Enchantments.Count > 0)
        {
            GeckEffectsWriter.AppendEnchantmentsSection(sb, result.Enchantments, resolver);
        }

        if (result.BaseEffects.Count > 0)
        {
            GeckEffectsWriter.AppendBaseEffectsSection(sb, result.BaseEffects, resolver);
        }

        // Combat effects
        if (result.Projectiles.Count > 0)
        {
            GeckWorldObjectWriter.AppendProjectilesSection(sb, result.Projectiles, resolver);
        }

        if (result.Explosions.Count > 0)
        {
            GeckWorldObjectWriter.AppendExplosionsSection(sb, result.Explosions, resolver);
        }

        // World
        if (result.Cells.Count > 0)
        {
            GeckWorldWriter.AppendCellsSection(sb, result.Cells, resolver);
        }

        if (result.Worldspaces.Count > 0)
        {
            GeckWorldWriter.AppendWorldspacesSection(sb, result.Worldspaces, resolver);
        }

        if (result.MapMarkers.Count > 0)
        {
            GeckWorldWriter.AppendMapMarkersSection(sb, result.MapMarkers, resolver);
        }

        if (result.Sounds.Count > 0)
        {
            GeckWorldObjectWriter.AppendSoundsSection(sb, result.Sounds);
        }

        // World objects
        if (result.Doors.Count > 0)
        {
            GeckWorldObjectWriter.AppendDoorsSection(sb, result.Doors, resolver);
        }

        if (result.Lights.Count > 0)
        {
            GeckWorldObjectWriter.AppendLightsSection(sb, result.Lights);
        }

        if (result.Furniture.Count > 0)
        {
            GeckWorldObjectWriter.AppendFurnitureSection(sb, result.Furniture, resolver);
        }

        if (result.Activators.Count > 0)
        {
            GeckWorldObjectWriter.AppendActivatorsSection(sb, result.Activators, resolver);
        }

        if (result.Statics.Count > 0)
        {
            GeckWorldObjectWriter.AppendStaticsSection(sb, result.Statics);
        }

        // Appearance
        if (result.Hair.Count > 0)
        {
            GeckCreatureWriter.AppendHairSection(sb, result.Hair);
        }

        if (result.Eyes.Count > 0)
        {
            GeckCreatureWriter.AppendEyesSection(sb, result.Eyes);
        }

        // Miscellaneous
        if (result.FormLists.Count > 0)
        {
            GeckMiscWriter.AppendFormListsSection(sb, result.FormLists, resolver);
        }

        if (result.CombatStyles.Count > 0)
        {
            GeckMiscWriter.AppendCombatStylesSection(sb, result.CombatStyles);
        }

        if (result.LeveledLists.Count > 0)
        {
            GeckMiscWriter.AppendLeveledListsSection(sb, result.LeveledLists, resolver);
        }

        if (result.GameSettings.Count > 0)
        {
            GeckMiscWriter.AppendGameSettingsSection(sb, result.GameSettings);
        }

        if (result.Globals.Count > 0)
        {
            GeckMiscWriter.AppendGlobalsSection(sb, result.Globals);
        }

        // String pool data from runtime memory
        if (stringPool != null)
        {
            GeckMiscWriter.AppendStringPoolSection(sb, stringPool);
        }

        return sb.ToString();
    }

    /// <summary>
    ///     Generate all reports from the given data sources.
    ///     Returns a dictionary mapping filename to content.
    ///     Produces identical output for CLI and GUI callers.
    /// </summary>
    public static Dictionary<string, string> GenerateAllReports(ReportDataSources sources)
    {
        var reports = new Dictionary<string, string>();
        WriteReports(sources, _ => { }, (name, content) => reports[name] = content);
        return reports;
    }

    internal static void WriteReports(ReportDataSources sources, Action<string> starting, Action<string, string> save)
    {
        void Write(string name, Func<string> render)
        {
            starting(name);
            save(name, render());
        }

        var result = sources.Records;
        var resolver = sources.Resolver;
        var conditions = ConditionDisplayContext.From(result, resolver);
        var isMemoryDumpInput = sources.RuntimeEditorIds is { Count: > 0 } || LooksLikeMemoryDumpInput(result);

        starting("summary.txt");
        var summarySb = new StringBuilder();
        // A plugin, a load order or a classic install is no memory dump: its summary says Records (dialogue-claude, d899).
        GeckReportHelpers.AppendHeader(summarySb,
            sources.IsMemoryDump || isMemoryDumpInput ? "ESM Memory Dump - Summary" : "Records - Summary");
        summarySb.AppendLine();
        GeckReportHelpers.AppendSummary(summarySb, result);

        if (result.UnparsedTypeCounts.Count > 0)
        {
            summarySb.AppendLine();
            summarySb.AppendLine("Other Detected Records (not fully parsed):");
            foreach (var (recordType, count) in result.UnparsedTypeCounts.OrderByDescending(x => x.Value))
            {
                summarySb.AppendLine($"  {recordType,-8} {count,6:N0}");
            }
        }

        save("summary.txt", summarySb.ToString());

        // Characters
        if (result.Npcs.Count > 0)
        {
            Write("npcs.csv", () => CsvActorWriter.GenerateNpcsCsv(result.Npcs, resolver));
            Write("npc_report.txt", () => GeckActorDetailWriter.GenerateNpcReport(result.Npcs, resolver, result.Races));
        }

        if (result.Creatures.Count > 0)
        {
            Write("creatures.csv", () => CsvActorWriter.GenerateCreaturesCsv(result.Creatures, resolver));
            Write("creature_report.txt", () => GeckActorWriter.GenerateCreaturesReport(result.Creatures, resolver));
        }

        if (result.Races.Count > 0)
        {
            Write("races.csv", () => CsvActorWriter.GenerateRacesCsv(result.Races, resolver));
            Write("race_report.txt", () => GeckActorWriter.GenerateRacesReport(result.Races, resolver));
        }

        if (result.Factions.Count > 0)
        {
            Write("factions.csv", () => CsvActorWriter.GenerateFactionsCsv(result.Factions, resolver));
            Write("faction_report.txt", () => GeckFactionWriter.GenerateFactionsReport(result.Factions, resolver));
        }

        // Quests and Dialogue
        if (result.Quests.Count > 0)
        {
            Write("quests.csv", () => CsvMiscWriter.GenerateQuestsCsv(result.Quests, resolver));
            Write("quest_report.txt", () => GeckDialogueWriter.GenerateQuestsReport(result.Quests, resolver));
        }

        if (result.DialogTopics.Count > 0)
        {
            Write("dialog_topics.csv", () => CsvMiscWriter.GenerateDialogTopicsCsv(result.DialogTopics, resolver));
            Write("dialog_topic_report.txt", () => GeckDialogueWriter.GenerateDialogTopicsReport(result.DialogTopics, resolver));
        }

        if (result.Notes.Count > 0)
        {
            Write("notes.csv", () => CsvSupplementalWriter.GenerateNotesCsv(result.Notes));
            Write("note_report.txt", () => GeckDialogueWriter.GenerateNotesReport(result.Notes));
        }

        if (result.Books.Count > 0)
        {
            Write("books.csv", () => CsvItemWriter.GenerateBooksCsv(result.Books, resolver));
            Write("book_report.txt", () => GeckDialogueWriter.GenerateBooksReport(result.Books, resolver));
        }

        if (result.Terminals.Count > 0)
        {
            Write("terminals.csv", () => CsvSupplementalWriter.GenerateTerminalsCsv(
                result.Terminals, resolver, conditions, isMemoryDumpInput));
            Write("terminal_report.txt", () => GeckDialogueWriter.GenerateTerminalsReport(
                result.Terminals, resolver, conditions, isMemoryDumpInput));
        }

        if (result.Dialogues.Count > 0)
        {
            Write("dialogue.csv", () => CsvMiscWriter.GenerateDialogueCsv(result.Dialogues, resolver, result.Game));
            Write("dialogue_report.txt", () => GeckDialogueWriter.GenerateDialogueReport(
                result.Dialogues, resolver, conditions, isMemoryDumpInput));
        }

        if (result.Scripts.Count > 0)
        {
            Write("script_report.txt", () => GeckScriptWriter.GenerateScriptsReport(result.Scripts, resolver, isMemoryDumpInput));
        }

        if (result.DialogueTree != null)
        {
            Write("dialogue_tree.txt", () => GeckDialogueWriter.GenerateDialogueTreeReport(result.DialogueTree, resolver, result.Game));
        }

        // Items
        if (result.Weapons.Count > 0)
        {
            Write("weapons.csv", () => CsvItemWriter.GenerateWeaponsCsv(result.Weapons, resolver));
            Write("weapon_report.txt", () => GeckItemDetailWriter.GenerateWeaponReport(result.Weapons, resolver));
        }

        if (result.Armor.Count > 0)
        {
            Write("armor.csv", () => CsvItemWriter.GenerateArmorCsv(result.Armor));
            Write("armor_report.txt", () => GeckItemWriter.GenerateArmorReport(result.Armor));
        }

        if (result.Ammo.Count > 0)
        {
            Write("ammo.csv", () => CsvItemWriter.GenerateAmmoCsv(result.Ammo, resolver));
            Write("ammo_report.txt", () => GeckItemWriter.GenerateAmmoReport(result.Ammo, resolver));
        }

        if (result.Consumables.Count > 0)
        {
            Write("consumables.csv", () => CsvItemWriter.GenerateConsumablesCsv(result.Consumables, resolver));
            Write("consumable_report.txt", () => GeckItemWriter.GenerateConsumablesReport(result.Consumables, resolver));
        }

        if (result.MiscItems.Count > 0)
        {
            Write("misc_items.csv", () => CsvItemWriter.GenerateMiscItemsCsv(result.MiscItems));
            Write("misc_item_report.txt", () => GeckItemWriter.GenerateMiscItemsReport(result.MiscItems));
        }

        if (result.Keys.Count > 0)
        {
            Write("keys.csv", () => CsvItemWriter.GenerateKeysCsv(result.Keys));
            Write("key_report.txt", () => GeckItemWriter.GenerateKeysReport(result.Keys));
        }

        if (result.Containers.Count > 0)
        {
            Write("containers.csv", () => CsvItemWriter.GenerateContainersCsv(result.Containers, resolver));
            Write("container_report.txt", () => GeckItemDetailWriter.GenerateContainerReport(result.Containers, resolver));
        }

        // Abilities
        if (result.Perks.Count > 0)
        {
            Write("perks.csv", () => CsvMiscWriter.GeneratePerksCsv(result.Perks, resolver));
            Write("perk_report.txt", () => GeckEffectsWriter.GeneratePerksReport(result.Perks, resolver));
        }

        if (result.Spells.Count > 0)
        {
            Write("spells.csv", () => CsvMiscWriter.GenerateSpellsCsv(result.Spells, resolver));
            Write("spell_report.txt", () => GeckEffectsWriter.GenerateSpellsReport(result.Spells, resolver));
        }

        // World
        if (result.Cells.Count > 0)
        {
            Write("cells.csv", () => CsvMiscWriter.GenerateCellsCsv(result.Cells, resolver, result.Game));
            Write("cell_report.txt", () => GeckWorldWriter.GenerateCellsReport(result.Cells, resolver));
        }

        if (result.Worldspaces.Count > 0)
        {
            Write("worldspaces.csv", () => CsvMiscWriter.GenerateWorldspacesCsv(result.Worldspaces, resolver));
            Write("worldspace_report.txt", () => GeckWorldWriter.GenerateWorldspacesReport(result.Worldspaces, resolver));
        }

        if (result.RuntimeWorldspaceMaps.Count > 0)
        {
            Write("runtime_worldspace_cells.csv", () => CsvMiscWriter.GenerateRuntimeWorldspaceCellsCsv(result.RuntimeWorldspaceMaps, resolver));
        }

        if (result.MapMarkers.Count > 0)
        {
            Write("map_markers.csv", () => CsvSupplementalWriter.GenerateMapMarkersCsv(result.MapMarkers, resolver));
            Write("map_marker_report.txt", () => GeckWorldWriter.GenerateMapMarkersReport(result.MapMarkers, resolver));
        }

        // Persistent objects
        if (result.Cells.Any(c => c.PlacedObjects.Any(o => o.IsPersistent)))
        {
            Write("persistent_objects.csv", () => CsvSupplementalWriter.GeneratePersistentObjectsCsv(result.Cells, resolver));
            Write("persistent_object_report.txt", () => GeckWorldWriter.GeneratePersistentObjectsReport(result.Cells, resolver));
        }

        // Non-persistent objects — XESP-gated placements in the ESM, plus runtime refs
        // observed in DMPs (same PlacedReference model, IsPersistent == false).
        if (result.Cells.Any(c => c.PlacedObjects.Any(o => !o.IsPersistent)))
        {
            Write("non_persistent_objects.csv", () => CsvSupplementalWriter.GenerateNonPersistentObjectsCsv(result.Cells, resolver));
            Write("non_persistent_object_report.txt", () => GeckWorldWriter.GenerateNonPersistentObjectsReport(result.Cells, resolver));
        }

        if (result.LeveledLists.Count > 0)
        {
            Write("leveled_lists.csv", () => CsvSupplementalWriter.GenerateLeveledListsCsv(result.LeveledLists, resolver));
            Write("leveled_list_report.txt", () => GeckMiscWriter.GenerateLeveledListsReport(result.LeveledLists, resolver));
        }

        // Game Data
        if (result.GameSettings.Count > 0)
        {
            Write("gamesettings.csv", () => CsvMiscWriter.GenerateGameSettingsCsv(result.GameSettings));
            Write("gamesetting_report.txt", () => GeckMiscWriter.GenerateGameSettingsReport(result.GameSettings));
        }

        if (result.Globals.Count > 0)
        {
            Write("globals.csv", () => CsvSupplementalWriter.GenerateGlobalsCsv(result.Globals));
            Write("global_report.txt", () => GeckMiscWriter.GenerateGlobalsReport(result.Globals));
        }

        if (result.Enchantments.Count > 0)
        {
            Write("enchantments.csv", () => CsvMiscWriter.GenerateEnchantmentsCsv(result.Enchantments, resolver));
            Write("enchantment_report.txt", () => GeckEffectsWriter.GenerateEnchantmentsReport(result.Enchantments, resolver));
        }

        if (result.BaseEffects.Count > 0)
        {
            Write("base_effects.csv", () => CsvMiscWriter.GenerateBaseEffectsCsv(result.BaseEffects));
            Write("base_effect_report.txt", () => GeckEffectsWriter.GenerateBaseEffectsReport(result.BaseEffects, resolver));
        }

        if (result.WeaponMods.Count > 0)
        {
            Write("weapon_mods.csv", () => CsvItemWriter.GenerateWeaponModsCsv(result.WeaponMods));
            Write("weapon_mod_report.txt", () => GeckItemDetailWriter.GenerateWeaponModsReport(result.WeaponMods));
        }

        if (result.Recipes.Count > 0)
        {
            Write("recipes.csv", () => CsvItemWriter.GenerateRecipesCsv(result.Recipes, resolver));
            Write("recipe_report.txt", () => GeckItemDetailWriter.GenerateRecipesReport(result.Recipes, resolver));
        }

        if (result.Challenges.Count > 0)
        {
            Write("challenges.csv", () => CsvMiscWriter.GenerateChallengesCsv(result.Challenges, resolver));
            Write("challenge_report.txt", () => GeckFactionWriter.GenerateChallengesReport(result.Challenges, resolver));
        }

        if (result.Reputations.Count > 0)
        {
            Write("reputations.csv", () => CsvSupplementalWriter.GenerateReputationsCsv(result.Reputations));
            Write("reputation_report.txt", () => GeckFactionWriter.GenerateReputationsReport(result.Reputations));
        }

        if (result.Projectiles.Count > 0)
        {
            Write("projectiles.csv", () => CsvSupplementalWriter.GenerateProjectilesCsv(result.Projectiles));
            Write("projectile_report.txt", () => GeckWorldObjectWriter.GenerateProjectilesReport(result.Projectiles, resolver));
        }

        if (result.Sounds.Count > 0)
        {
            Write("sounds.csv", () => CsvSupplementalWriter.GenerateSoundsCsv(result.Sounds));
            Write("sound_report.txt", () => GeckWorldObjectWriter.GenerateSoundsReport(result.Sounds));
        }

        if (result.Explosions.Count > 0)
        {
            Write("explosions.csv", () => CsvMiscWriter.GenerateExplosionsCsv(result.Explosions, resolver));
            Write("explosion_report.txt", () => GeckWorldObjectWriter.GenerateExplosionsReport(result.Explosions, resolver));
        }

        if (result.Messages.Count > 0)
        {
            Write("messages.csv", () => CsvSupplementalWriter.GenerateMessagesCsv(result.Messages, resolver));
            Write("message_report.txt", () => GeckDialogueWriter.GenerateMessagesReport(result.Messages, resolver, conditions));
        }

        // World objects
        if (result.Doors.Count > 0)
        {
            Write("door_report.txt", () => GeckWorldObjectWriter.GenerateDoorsReport(result.Doors, resolver));
        }

        if (result.Lights.Count > 0)
        {
            Write("light_report.txt", () => GeckWorldObjectWriter.GenerateLightsReport(result.Lights));
        }

        if (result.Furniture.Count > 0)
        {
            Write("furniture_report.txt", () => GeckWorldObjectWriter.GenerateFurnitureReport(result.Furniture, resolver));
        }

        if (result.Activators.Count > 0)
        {
            Write("activator_report.txt", () => GeckWorldObjectWriter.GenerateActivatorsReport(result.Activators, resolver));
        }

        if (result.Statics.Count > 0)
        {
            Write("static_report.txt", () => GeckWorldObjectWriter.GenerateStaticsReport(result.Statics));
        }

        // Appearance
        if (result.Hair.Count > 0)
        {
            Write("hair_report.txt", () => GeckCreatureWriter.GenerateHairReport(result.Hair));
        }

        if (result.Eyes.Count > 0)
        {
            Write("eyes_report.txt", () => GeckCreatureWriter.GenerateEyesReport(result.Eyes));
        }

        // Miscellaneous
        if (result.FormLists.Count > 0)
        {
            Write("formlist_report.txt", () => GeckMiscWriter.GenerateFormListsReport(result.FormLists, resolver));
        }

        if (result.CombatStyles.Count > 0)
        {
            Write("combatstyle_report.txt", () => GeckMiscWriter.GenerateCombatStylesReport(result.CombatStyles));
        }

        if (result.Classes.Count > 0)
        {
            Write("classes.csv", () => CsvActorWriter.GenerateClassesCsv(result.Classes));
            Write("class_report.txt", () => GeckActorWriter.GenerateClassesReport(result.Classes));
        }

        // Asset tree report
        if (sources.AssetStrings is { Count: > 0 })
        {
            Write("assets.txt", () => GeckMiscWriter.GenerateAssetListReport(sources.AssetStrings));
        }

        // Asset CSV
        if (result.ModelPathIndex.Count > 0 || sources.AssetStrings is { Count: > 0 })
        {
            Write("assets.csv", () => CsvSupplementalWriter.GenerateEnrichedAssetsCsv(result, sources.AssetStrings));
        }

        // Runtime EditorIDs report
        if (sources.RuntimeEditorIds is { Count: > 0 })
        {
            Write("runtime_editorids.csv", () => GeckMiscWriter.GenerateRuntimeEditorIdsReport(sources.RuntimeEditorIds));
        }

        if (sources.StringOwnership != null)
        {
            Write("string_ownership_summary.txt", () => GeckMiscWriter.GenerateStringOwnershipSummaryReport(sources.StringOwnership));

            CsvSupplementalWriter.WriteStringOwnershipCsvs(sources.StringOwnership, starting, save);
        }
    }

    /// <summary>
    ///     Whether <paramref name="result" /> was read from a memory dump, for script-text labels and absence
    ///     wording (<see cref="Script.ScriptSourceProvenance" />). A <see cref="RecordCollection" /> records no
    ///     input kind, so this reads the markers only a dump parse sets: runtime Script objects
    ///     (<see cref="RecordCollection.RuntimeScripts" />, filled only when a runtime reader exists, and
    ///     <c>ScriptRecord.FromRuntime</c>), and embedded TERM/INFO script material, which the parsers flag
    ///     <c>IsDmpDerived</c> whenever a minidump is attached. A plugin parse sets none of them, so plugin text
    ///     is never relabeled as dump text. A dump that captured none of them still labels each embedded script
    ///     by its own flag, which <see cref="Script.ScriptSourceProvenance" /> honors per item.
    /// </summary>
    private static bool LooksLikeMemoryDumpInput(RecordCollection result)
    {
        return result.RuntimeScripts.Count > 0 ||
               result.Scripts.Any(script => script.FromRuntime) ||
               result.Terminals.Any(terminal => terminal.MenuItems.Any(item => item.IsDmpDerived)) ||
               result.Dialogues.Any(info => info.ResultScripts.Any(script => script.IsDmpDerived));
    }
}
