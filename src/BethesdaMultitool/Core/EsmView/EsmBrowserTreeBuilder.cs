using System.Collections;
using System.Collections.ObjectModel;
using System.Globalization;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Export;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Inspection;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.AI;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Subrecords;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Recovery;
using BethesdaMultitool.Core.Ui;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool;

/// <summary>
///     Builds a hierarchical tree of ESM records for the data browser,
///     grouping records by category and type (inspired by TES5Edit/xEdit).
/// </summary>
internal static class EsmBrowserTreeBuilder
{
    public static ObservableCollection<EsmBrowserNode> BuildTree(
        RecordCollection result,
        FormIdResolver? _resolver = null,
        string? saveRoot = null)
    {
        var root = new ObservableCollection<EsmBrowserNode>();

        // Generic (un-typed) records grouped by 4-char record type. Games whose records have no
        // dedicated typed list \u2014 Morrowind/TES3 \u2014 land here; the Pick() helper below routes them into
        // the same categories as FNV/Skyrim typed records (consuming the type so the "Other Records"
        // catch-all at the end only shows what's left).
        var byType = result.GenericRecords.Count > 0
            ? result.GenericRecords
                .GroupBy(r => r.RecordType, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => (IList)g.ToList(), StringComparer.Ordinal)
            : new Dictionary<string, IList>(StringComparer.Ordinal);

        IList Pick(IList typed, params string[] types)
        {
            if (typed.Count > 0)
            {
                return typed;
            }

            var combined = new List<GenericEsmRecord>();
            foreach (var t in types)
            {
                if (byType.TryGetValue(t, out var recs))
                {
                    combined.AddRange(recs.Cast<GenericEsmRecord>());
                    byType.Remove(t);
                }
            }

            return combined;
        }

        // The load's own table (Core: ClassicRecordCategories.RowsFor, the one place stats reads too: Daggerfall's
        // synthesized types, a TES3 load's topics, responses, start scripts and path grids) places its types in the
        // categories below, consuming them as Pick does; every other load's table is empty. It is chosen from the
        // collection (its TES3 framing), not result.Game, though a real Morrowind plugin now loads with its game set.
        (string Name, IList Records)[] Synthesized(string category)
        {
            return ClassicRecordCategories.TakeTreeGroups(result, category, byType);
        }

        // A typed list the tree would otherwise show nowhere (Fallout 3 and New Vegas read these types only as typed
        // records, a dump only from its runtime structures): its records under the type's own name. A load whose
        // schema rows of the signature exist keeps them where they are (Other Records, by signature), so no record is
        // listed twice and the schema games' trees are unchanged.
        IList Unlisted(IList typed, string signature)
        {
            return typed.Count == 0 || byType.ContainsKey(signature)
                ? Array.Empty<object>()
                : new SignedRecordList(signature, typed);
        }

        AddCategory(root, "Characters", [
            ("NPCs", Pick(result.Npcs, "NPC_")),
            ("Creatures", Pick(result.Creatures, "CREA")),
            ("Races", Pick(result.Races, "RACE")),
            ("Factions", Pick(result.Factions, "FACT")),
            ("Classes", Pick(result.Classes, "CLAS")),
            ("Birthsigns", Pick(Array.Empty<GenericEsmRecord>(), "BSGN")),
            ("Skills", Pick(Array.Empty<GenericEsmRecord>(), "SKIL")),
            ("Body Parts", Pick(result.BodyPartData, "BODY")),
            ("Eyes", Unlisted(result.Eyes, "EYES")),
            ("Hair", Unlisted(result.Hair, "HAIR")),
            ("Head Parts", Unlisted(result.HeadParts, "HDPT")),
            ("Voice Types", Unlisted(result.VoiceTypes, "VTYP")),
            ("Actor Value Info", result.ActorValueInfos),
            .. Synthesized("Characters")
        ]);

        AddCategory(root, "AI", [
            ("AI Packages", result.Packages),
            ("Combat Styles", result.CombatStyles),
            ("Idle Animations", Unlisted(result.IdleAnimations, "IDLE"))
        ]);

        AddCategory(root, "Quests & Dialogue", [
            ("Quests", result.Game == BethesdaGame.Skyrim
                ? RecordBrowserGroups.TakeSchemaPreferred(byType, "QUST", result.Quests, quest => quest.FormId)
                : result.Quests),
            ("Topics", result.Game == BethesdaGame.Skyrim
                ? RecordBrowserGroups.TakeSchemaPreferred(byType, "DIAL", result.DialogTopics, topic => topic.FormId)
                : Array.Empty<GenericEsmRecord>()),
            ("Notes", result.Notes),
            ("Books", Pick(result.Books, "BOOK")),
            ("Terminals", result.Terminals),
            ("Messages", result.Messages),
            ("Scripts", Pick(result.Scripts, "SCPT")),
            .. Synthesized("Quests & Dialogue")
        ]);

        AddCategory(root, "Items", [
            ("Weapons", Pick(result.Weapons, "WEAP")),
            ("Armor", Pick(result.Armor, "ARMO")),
            ("Clothing", Pick(Array.Empty<GenericEsmRecord>(), "CLOT")),
            ("Armor Addons", result.ArmorAddons),
            ("Ammo", result.Ammo),
            ("Consumables", result.Consumables),
            ("Potions", Pick(Array.Empty<GenericEsmRecord>(), "ALCH")),
            ("Ingredients", Pick(result.Ingredients, "INGR")),
            ("Apparatus", Pick(Array.Empty<GenericEsmRecord>(), "APPA")),
            ("Tools", Pick(Array.Empty<GenericEsmRecord>(), "REPA", "PROB", "LOCK")),
            ("Misc Items", Pick(result.MiscItems, "MISC")),
            ("Keys", result.Keys),
            ("Containers", Pick(result.Containers, "CONT"))
        ]);

        AddCategory(root, "Abilities", [
            ("Perks", result.Perks),
            ("Spells", Pick(result.Spells, "SPEL")),
            ("Enchantments", Pick(result.Enchantments, "ENCH")),
            ("Magic Effects", Pick(Array.Empty<GenericEsmRecord>(), "MGEF")),
            ("Base Effects", result.BaseEffects)
        ]);

        // World objects (base definitions only - spatial visualization is in the World Map tab)
        AddCategory(root, "World Objects", [
            ("Worldspaces", result.Worldspaces),
            ("Leveled Lists", Pick(result.LeveledLists, "LEVI", "LEVC")),
            ("Activators", Pick(result.Activators, "ACTI")),
            ("Lights", Pick(result.Lights, "LIGH")),
            ("Doors", Pick(result.Doors, "DOOR")),
            ("Statics", Pick(result.Statics, "STAT")),
            ("Static Collections", Unlisted(result.StaticCollections, "SCOL")),
            // Typed since the PWAT (2026-08-06) / TREE (2026-08-07) migrations out of
            // GenericRecords. Pick() also keeps bare schema-driven collections and fixtures
            // working when they carry only the generic representation.
            ("Trees", Pick(result.Trees, "TREE")),
            ("Grass", Unlisted(result.Grasses, "GRAS")),
            ("Placeable Water", Pick(result.PlaceableWaters, "PWAT")),
            ("Furniture", result.Furniture),
            ("Land Textures", Pick(result.LandTextures, "LTEX")),
            ("Regions", Pick(result.Regions, "REGN")),
            ("Encounter Zones", Unlisted(result.EncounterZones, "ECZN")),
            ("Water", result.Water),
            ("Weather", result.Weather),
            ("Climates", Unlisted(result.Climate, "CLMT")),
            ("Nav Meshes", result.NavMeshes),
            ("Nav Mesh Info Maps", Unlisted(result.NavMeshInfoMaps, "NAVI")),
            ("Lighting Templates", result.LightingTemplates),
            .. Synthesized("World Objects")
        ]);

        AddCategory(root, "Game Data", [
            // Skyrim keeps typed GMSTs for source-qualified actor inputs, and Starfield for the 3D view's
            // settings; their schema rows still own the rich browser detail and must be consumed rather than
            // duplicated under Other.
            ("Game Settings", result.Game is BethesdaGame.Skyrim or BethesdaGame.Starfield or BethesdaGame.Fallout4 &&
                              byType.ContainsKey("GMST")
                ? Pick(Array.Empty<GenericEsmRecord>(), "GMST")
                : Pick(result.GameSettings, "GMST")),
            ("Globals", Pick(result.Globals, "GLOB")),
            ("Form Lists", result.FormLists),
            ("Weapon Mods", result.WeaponMods),
            ("Recipes", result.Recipes),
            ("Recipe Categories", Unlisted(result.RecipeCategories, "RCCT")),
            ("Constructible Objects", Unlisted(result.ConstructibleObjects, "COBJ")),
            ("Challenges", result.Challenges),
            ("Reputations", result.Reputations),
            ("Radiation Stages", Unlisted(result.RadiationStages, "RADS")),
            ("Dehydration Stages", Unlisted(result.DehydrationStages, "DEHY")),
            ("Hunger Stages", Unlisted(result.HungerStages, "HUNG")),
            ("Sleep Deprivation Stages", Unlisted(result.SleepDeprivationStages, "SLPD")),
            ("Projectiles", result.Projectiles),
            ("Explosions", result.Explosions),
            (Words().GetString("ClassicSave_BrowserGroup"), saveRoot is not null &&
                (Directory.Exists(saveRoot) || File.Exists(saveRoot))
                ? ClassicSaveSlotRecord.Find(result.Game, saveRoot) : Array.Empty<ClassicSaveSlotRecord>())
        ]);

        // Graphics + other specialized records (byType built at the top; Pick() above has already
        // consumed the types it routed into named categories).
        var graphicsSubs = new List<(string Name, IList Records)>();
        if (result.TextureSets.Count > 0) graphicsSubs.Add(("Texture Sets", result.TextureSets));
        graphicsSubs.Add(("Image Spaces", Unlisted(result.ImageSpaces, "IMGS")));
        var imageModifiers = Pick(result.ImageSpaceModifiers, "IMAD");
        if (imageModifiers.Count > 0) graphicsSubs.Add(("Image Space Modifiers", imageModifiers));
        // FO4/FO76 only — empty (and hidden) for every earlier game.
        if (result.MaterialSwaps.Count > 0) graphicsSubs.Add(("Material Swaps", result.MaterialSwaps));
        graphicsSubs.AddRange(BuildGenericSubcategories(byType, ("Camera Shots", "CAMS")));
        graphicsSubs.Add(("Camera Paths", Unlisted(result.CameraPaths, "CPTH")));
        graphicsSubs.AddRange(BuildGenericSubcategories(byType, ("Effect Shaders", "EFSH")));
        graphicsSubs.Add(("Menu Icons", Unlisted(result.MenuIcons, "MICN")));
        graphicsSubs.AddRange(Synthesized("Graphics"));
        AddCategory(root, "Graphics", graphicsSubs.ToArray());

        var audioSubs = new List<(string Name, IList Records)>();
        var sounds = Pick(result.Sounds, "SOUN");
        if (sounds.Count > 0) audioSubs.Add(("Sounds", sounds));
        if (result.MusicTypes.Count > 0) audioSubs.Add(("Music Types", result.MusicTypes));
        audioSubs.AddRange(BuildGenericSubcategories(byType,
            ("Sound Generators", "SNDG"),
            ("Acoustic Spaces", "ASPC"),
            ("Media Sets", "MSET")));
        audioSubs.Add(("Audio Location Controllers", Unlisted(result.AudioLocationControllers, "ALOC")));
        audioSubs.AddRange(Synthesized("Audio"));
        AddCategory(root, "Audio", audioSubs.ToArray());

        AddCategory(root, "Misc Data", [
            .. BuildGenericSubcategories(byType,
                ("Movable Statics", "MSTT"),
                ("Talking Activators", "TACT"),
                ("Addon Nodes", "ADDN"),
                ("Animated Objects", "ANIO")),
            ("Impacts", Unlisted(result.ImpactData, "IPCT")),
            .. BuildGenericSubcategories(byType, ("Impact Data Sets", "IPDS")),
            ("Debris", Unlisted(result.Debris, "DEBR")),
            .. BuildGenericSubcategories(byType,
                ("Ragdolls", "RGDL"),
                ("Load Screens", "LSCR")),
            ("Load Screen Types", Unlisted(result.LoadScreenTypes, "LSCT")),
            .. BuildGenericSubcategories(byType,
                ("Casino Chips", "CHIP"),
                ("Casinos", "CSNO")),
            ("Caravan Cards", Unlisted(result.CaravanCards, "CCRD")),
            ("Caravan Decks", Unlisted(result.CaravanDecks, "CDCK")),
            ("Caravan Money", Unlisted(result.CaravanMoney, "CMNY")),
            .. BuildGenericSubcategories(byType, ("Default Objects", "DOBJ"))
        ]);

        // Any remaining generic record types not mapped to a named subcategory above — surface them
        // by type so nothing is hidden (every Morrowind/TES3 record type lands here, decoded but
        // without a dedicated typed list). Sorted by count, descending.
        if (byType.Count > 0)
        {
            var otherSubs = byType
                .Where(kv => kv.Value.Count > 0)
                .OrderByDescending(kv => kv.Value.Count)
                .ThenBy(kv => kv.Key, StringComparer.Ordinal)
                .Select(kv => (kv.Key, kv.Value))
                .ToArray();
            if (otherSubs.Length > 0)
            {
                AddCategory(root, "Other Records", otherSubs);
            }
        }

        return root;
    }

    public static void AppendRecoverableGapCategory(
        ObservableCollection<EsmBrowserNode> root,
        IReadOnlyList<DmpGapRecoveryCandidate>? candidates)
    {
        if (candidates is not { Count: > 0 })
        {
            return;
        }

        var recordTypes = candidates
            .GroupBy(c => c.DisplayFamily)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => (Name: g.Key, Records: (IList)g
                .OrderBy(c => c.FileOffset)
                .ToList()))
            .ToArray();

        AddCategory(root, "Recoverable Gaps", recordTypes);
    }

    /// <summary>
    ///     Builds subcategory tuples for generic records, filtering to types that have instances.
    /// </summary>
    private static (string Name, IList Records)[] BuildGenericSubcategories(
        Dictionary<string, IList> byType,
        params (string DisplayName, string RecordType)[] mappings)
    {
        var result = new List<(string Name, IList Records)>();
        foreach (var (displayName, recordType) in mappings)
        {
            if (byType.TryGetValue(recordType, out var records) && records.Count > 0)
            {
                result.Add((displayName, records));
            }

            // Consume the type so the "Other Records" catch-all doesn't list it again.
            byType.Remove(recordType);
        }

        return result.ToArray();
    }

    internal static void AppendPlacements(ObservableCollection<EsmBrowserNode> root,
        IReadOnlyList<PlacementBrowserEntry> entries, string? primaryPath)
    {
        var primary = primaryPath == null ? null : Path.GetFullPath(primaryPath);
        AddCategory(root, "Placed References", entries.GroupBy(e => e.RecordType)
            .Select(g => (g.Key, (IList)g.Select(e => new PlacementNodeSource(e,
                e.SourcePath.Equals(primary, StringComparison.OrdinalIgnoreCase))).ToList())).ToArray());
    }

    private sealed record PlacementNodeSource(PlacementBrowserEntry Entry, bool IsPrimarySource);

    /// <summary>
    ///     A typed list taken by its signature, which the type row's tooltip names: one record class can stand for
    ///     several signatures (SurvivalStageRecord: RADS, DEHY, HUNG and SLPD), so the list, not its records, knows it.
    /// </summary>
    private sealed class SignedRecordList(string signature, IList records) : List<object>(records.Cast<object>())
    {
        internal string Signature { get; } = signature;
    }

    private static EsmBrowserNode BuildPlacementNode(PlacementNodeSource source, EsmBrowserNode typeNode,
        FormIdResolver? resolver)
    {
        var entry = source.Entry;
        var placementDetail =
            $"{Path.GetFileName(entry.SourcePath)} @ 0x{entry.Offset:X} \u00B7 {entry.SelectionStatus}";
        return new EsmBrowserNode
        {
            DisplayName = entry.EditorId ?? $"0x{entry.FormId:X8}",
            Detail = placementDetail,
            Identity = placementDetail,
            FormIdHex = $"0x{entry.FormId:X8}", EditorId = entry.EditorId, NodeType = "Record",
            ParentTypeName = typeNode.ParentTypeName,
            ParentIconGlyph = typeNode.ParentIconGlyph, DataObject = entry,
            FileOffset = source.IsPrimarySource ? entry.Offset : null,
            PropertyFactory = () =>
            {
                var properties = new List<EsmPropertyEntry>
                {
                    Property("File-local FormID", $"0x{entry.FileLocalFormId:X8}", "Provenance"),
                    Property("Selection", entry.SelectionStatus, "Provenance")
                };
                try
                {
                    var row = entry.Read();
                    if (row != null)
                    { properties.AddRange(RecordDetailPropertyAdapter.Convert(PlacementDetailBuilder.Build(row, resolver ?? FormIdResolver.Empty))); }
                    else { Unavailable("Unavailable"); }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
                { Unavailable($"Unavailable: {ex.Message}"); }
                // The record panel's rules (PanelRowRules): File-local FormID and File offset go to Advanced.
                return PanelRowRules.Apply(properties);

                void Unavailable(string message)
                {
                    properties.Add(Property("Source", entry.SourcePath, "Provenance"));
                    properties.Add(Property("File offset", $"0x{entry.Offset:X}", "Provenance"));
                    properties.Add(Property("Payload", message, "Provenance"));
                }
            }
        };
    }

    /// <summary>
    ///     Adds a top-level category with its records' types, unless it holds none; its icon is its own
    ///     (RecordTreeGlyphs, R2-4), and the rows below it draw none.
    /// </summary>
    private static void AddCategory(
        ObservableCollection<EsmBrowserNode> root,
        string categoryName,
        (string Name, IList Records)[] recordTypes)
    {
        var totalCount = recordTypes.Sum(rt => rt.Records.Count);
        if (totalCount == 0)
        {
            return;
        }

        // The count sits in the row's own column (RecordUseWords), never in the name.
        var words = Words();
        var categoryNode = new EsmBrowserNode
        {
            DisplayName = categoryName,
            Count = totalCount,
            CountText = RecordUseWords.CountText(totalCount, words),
            CountWords = RecordUseWords.CountWords(totalCount, TreeCountNoun.Records, words),
            NodeType = "Category",
            IconGlyph = RecordTreeGlyphs.ForCategory(categoryName),
            HasUnrealizedChildren = true,
            DataObject = recordTypes
        };

        root.Add(categoryNode);
    }

    /// <summary>
    ///     Populates children for a category node (record type sub-nodes).
    /// </summary>
    /// <param name="categoryNode">The category node.</param>
    /// <param name="words">
    ///     The display language, resolved by the caller on the UI thread (DisplayLanguage.Catalog, an immutable
    ///     snapshot); null reads the snapshot here.
    /// </param>
    public static void LoadCategoryChildren(EsmBrowserNode categoryNode, IStringCatalog? words = null)
    {
        if (categoryNode.DataObject is not (string Name, IList Records)[] recordTypes)
        {
            return;
        }

        // The UI thread (tree expansion) and the background pre-load task can both reach here for
        // the same node. Skip if already populated, build the type nodes lock-free into a local
        // list, then publish them under the collection's lock with a first-writer-wins re-check — so
        // a concurrent reader of categoryNode.Children never observes a partially-filled collection
        // (a torn read of an ObservableCollection's backing array is a GC hole / ExecutionEngineException).
        lock (categoryNode.Children)
        {
            if (categoryNode.Children.Count > 0)
            {
                return;
            }
        }

        words ??= Words();
        var typeNodes = new List<EsmBrowserNode>(recordTypes.Length);
        foreach (var (name, records) in recordTypes)
        {
            if (records.Count == 0)
            {
                continue;
            }

            // No icon below a category (R2-4): the type's name is the row's text, and its records inherit none.
            typeNodes.Add(new EsmBrowserNode
            {
                DisplayName = name,
                Count = records.Count,
                CountText = RecordUseWords.CountText(records.Count, words),
                CountWords = RecordUseWords.CountWords(records.Count, TreeCountNoun.Records, words),
                TypeTooltip = RecordUseWords.TypeTooltip(SignaturesOf(records), words),
                NodeType = "RecordType",
                ParentIconGlyph = categoryNode.IconGlyph,
                ParentTypeName = name,
                HasUnrealizedChildren = true,
                DataObject = records
            });
        }

        lock (categoryNode.Children)
        {
            if (categoryNode.Children.Count > 0)
            {
                return;
            }

            foreach (var typeNode in typeNodes)
            {
                categoryNode.Children.Add(typeNode);
            }

            categoryNode.HasUnrealizedChildren = false;
        }
    }

    /// <summary>
    ///     Populates children for a record type node (individual records).
    /// </summary>
    public static void LoadRecordTypeChildren(
        EsmBrowserNode typeNode,
        RecordCollection? allRecords = null,
        FormIdResolver? resolver = null,
        Dictionary<uint, List<WorldPlacement>>? placementIndex = null,
        FormUsageIndex? usageIndex = null,
        IReadOnlyDictionary<uint, RaceRecord>? raceLookup = null,
        Dictionary<uint, List<(uint FormId, string? Name)>>? factionMembersIndex = null,
        IStringCatalog? words = null)
    {
        if (typeNode.DataObject is not IList records)
        {
            return;
        }

        // Already populated (the UI thread or the background pre-load task may have won the race) —
        // skip the expensive node build entirely.
        lock (typeNode.Children)
        {
            if (typeNode.Children.Count > 0)
            {
                return;
            }
        }

        // Build all nodes first (outside of lock for better performance)
        var recordNodes = new List<EsmBrowserNode>(records.Count);
        words ??= Words();

        // A Morrowind response's detail is its topic's name, not its 20-digit INAM id (Tes3RecordCategories).
        var topicNames = allRecords != null && records.Count > 0 &&
                         records[0] is GenericEsmRecord
                         {
                             Tes3: not null,
                             RecordType: Tes3RecordCategories.ResponseRecordType
                         }
            ? Tes3RecordCategories.TopicNamesByResponse(allRecords)
            : null;

        foreach (var record in records)
        {
            if (record is PlacementNodeSource placement)
            {
                recordNodes.Add(BuildPlacementNode(placement, typeNode, resolver));
                continue;
            }
            if (record is DmpGapRecoveryCandidate candidate)
            {
                recordNodes.Add(BuildRecoverableGapNode(candidate, typeNode));
                continue;
            }

            var (formId, editorId, fullName, offset) = EsmPropertyFormatter.ExtractRecordIdentity(record);
            var formIdHex = $"0x{formId:X8}";

            // Look up Count/Use data
            var placementCount = 0;
            if (placementIndex != null && formId != 0 &&
                placementIndex.TryGetValue(formId, out var placements))
            {
                placementCount = placements.Count;
            }

            var useCount = usageIndex?.GetUseCount(formId) ?? 0;

            // Build display name and the identity beside it (the detail, shown as secondary text in tree); the
            // detail's own column needs no parentheses.
            string displayName;
            string? identity;

            if (record is DialogueRecord dialogue)
            {
                // Dialogue records: show response text with quest/topic context
                displayName = EsmPropertyFormatter.BuildDialogueDisplayName(dialogue, formIdHex, resolver);
                identity = EsmPropertyFormatter.BuildDialogueDetail(dialogue, formIdHex, resolver);
            }
            else if (record is PackageRecord pkg)
            {
                // AI Packages: show EditorId with the package's type name beside it
                displayName = pkg.EditorId ?? formIdHex;
                identity = pkg.TypeName;
            }
            else if (!string.IsNullOrEmpty(fullName) && !string.IsNullOrEmpty(editorId))
            {
                displayName = fullName;
                identity = editorId;
            }
            else if (!string.IsNullOrEmpty(fullName))
            {
                displayName = fullName;
                identity = formIdHex;
            }
            else if (!string.IsNullOrEmpty(editorId))
            {
                displayName = editorId;
                identity = formIdHex;
            }
            else
            {
                displayName = formIdHex;
                identity = null;
            }

            // A Morrowind response names its topic in place of its INAM id, whatever branch named it (one whose text
            // is empty included); the search does not read it (BrowserSearchMatch).
            var topicName = topicNames?.GetValueOrDefault(formId);
            identity = topicName ?? identity;

            // The placement and use words after the identity, joined by the detail separator: the editor ID, then
            // "Placed n", then "Used n" (RecordUseWords.Detail; resources Tree_Detail_*).
            var detail = RecordUseWords.Detail(identity, placementCount, useCount, words);

            var recordNode = new EsmBrowserNode
            {
                DisplayName = displayName,
                Detail = detail,
                Identity = identity,
                IdentityNamesAnotherRecord = topicName != null,
                FormIdHex = formIdHex,
                EditorId = editorId,
                NodeType = "Record",
                ParentTypeName = typeNode.ParentTypeName,
                ParentIconGlyph = typeNode.ParentIconGlyph,
                FileOffset = offset,
                DataObject = record,
                // Defer the property build to first selection — see EsmBrowserNode.PropertyFactory.
                // Expanding a large type node (e.g. a DMP's tens-of-thousands of records) otherwise
                // builds ~80 EsmPropertyEntry per record up front for nodes the user never selects.
                // Every route's rows then take the record's Papyrus sections (VMAD), read when the node is selected; a
                // typed record (a Skyrim activator under World Objects) takes them from its FormID's schema record.
                PropertyFactory = () => PapyrusScriptPropertyRows.AppendTo(
                    BuildProperties(record, allRecords, resolver, placementIndex, usageIndex, raceLookup,
                        factionMembersIndex),
                    record, formId, allRecords, resolver, Words())
            };

            recordNodes.Add(recordNode);
        }

        // Sort all nodes
        var sorted = recordNodes.OrderBy(n => n.DisplayName ?? "", StringComparer.OrdinalIgnoreCase).ToList();

        // Publish under the collection's lock, first-writer-wins (no Clear): a concurrent reader of
        // typeNode.Children must never see it emptied or mid-resize — that torn read is a GC hole.
        lock (typeNode.Children)
        {
            if (typeNode.Children.Count > 0)
            {
                return;
            }

            foreach (var node in sorted)
            {
                typeNode.Children.Add(node);
            }

            typeNode.HasUnrealizedChildren = false;
        }
    }

    /// <summary>
    ///     The FormID a record row stands for in the world views (View in World, View in Layouts): its FormID text,
    ///     else the FormID of its NPC or creature record; 0 when it has none.
    /// </summary>
    internal static uint WorldRecordId(EsmBrowserNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        var text = node.FormIdHex.AsSpan();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            text = text[2..];
        }

        if (uint.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var id))
        {
            return id;
        }

        return node.DataObject switch
        {
            NpcRecord npc => npc.FormId,
            CreatureRecord creature => creature.FormId,
            _ => 0u
        };
    }

    /// <summary>
    ///     The four-letter signature of a record row's data, when it is known: a generic record's own type, a placed
    ///     reference's type, else the typed record's (EsmPropertyFormatter.RecordTypeSignatures). The record header's
    ///     kind reads it (RecordNamesGame.KindOf).
    /// </summary>
    internal static string? RecordSignatureOf(object? record) => record switch
    {
        null => null,
        GenericEsmRecord generic => generic.RecordType,
        PlacementBrowserEntry placement => placement.RecordType,
        _ => EsmPropertyFormatter.RecordTypeSignatures.GetValueOrDefault(record.GetType())
    };

    /// <summary>
    ///     The window's current catalog, set once by the app (MainWindow) so the tree's words are the language the window
    ///     shows; unset in the CLI (<c>esm records</c>) and the tests, whose words are the UI culture's.
    /// </summary>
    internal static Func<IStringCatalog?>? DisplayCatalog { get; set; }

    /// <summary>
    ///     The display language the tree's words are made in when no caller resolved it: the window's current catalog
    ///     (<see cref="DisplayCatalog" />: DisplayLanguage.Catalog, an immutable snapshot, so a worker may read it), else
    ///     the UI culture's. Used by BuildTree, whose caller (SingleFileTab.Analysis) runs it on a worker, by a record's
    ///     Papyrus rows and by SaveBrowserTreeBuilder.
    /// </summary>
    internal static IStringCatalog Words()
    {
        return DisplayCatalog?.Invoke() ?? ApplicationStrings.Create(CultureInfo.CurrentUICulture);
    }

    /// <summary>
    ///     The record signatures under a type node, for its tooltip: the signature a typed list was taken by
    ///     (Unlisted), every generic record's own type (the builder's "Tools" holds three), a placed reference group's
    ///     type, else the typed list's signature; none when unknown.
    /// </summary>
    private static string[] SignaturesOf(IList records)
    {
        if (records is SignedRecordList signed)
        {
            return [signed.Signature];
        }

        if (records.Count == 0 || records[0] is not { } first)
        {
            return [];
        }

        if (first is GenericEsmRecord)
        {
            return [.. records.OfType<GenericEsmRecord>().Select(r => r.RecordType).Distinct(StringComparer.Ordinal)];
        }

        if (first is PlacementNodeSource placement)
        {
            return [placement.Entry.RecordType];
        }

        if (EsmPropertyFormatter.RecordTypeSignatures.TryGetValue(first.GetType(), out var signature))
        {
            return [signature];
        }

        return [];
    }

    private static EsmBrowserNode BuildRecoverableGapNode(
        DmpGapRecoveryCandidate candidate,
        EsmBrowserNode typeNode)
    {
        var formIdHex = candidate.FormId.HasValue
            ? $"0x{candidate.FormId.Value:X8}"
            : null;
        var address = candidate.VirtualAddress.HasValue
            ? $"VA 0x{candidate.VirtualAddress.Value:X8}"
            : $"file 0x{candidate.FileOffset:X8}";
        var displayName = candidate.RecordType != null
            ? $"{candidate.RecordType} {formIdHex ?? ""} @ 0x{candidate.FileOffset:X8}".Trim()
            : $"{candidate.ClassName ?? candidate.Kind.ToString()} @ 0x{candidate.FileOffset:X8}";

        var gapDetail = $"{candidate.Disposition}; confidence {candidate.Confidence}; {address}";
        return new EsmBrowserNode
        {
            DisplayName = displayName,
            Detail = gapDetail,
            Identity = gapDetail,
            FormIdHex = formIdHex,
            NodeType = "Record",
            ParentTypeName = typeNode.ParentTypeName,
            ParentIconGlyph = typeNode.ParentIconGlyph,
            FileOffset = candidate.FileOffset,
            DataObject = candidate,
            Properties = BuildRecoverableGapProperties(candidate)
        };
    }

    private static List<EsmPropertyEntry> BuildRecoverableGapProperties(DmpGapRecoveryCandidate candidate)
    {
        var properties = new List<EsmPropertyEntry>
        {
            Property("Kind", candidate.Kind.ToString(), "Identity"),
            Property("Family", candidate.DisplayFamily, "Identity"),
            Property("Disposition", candidate.Disposition.ToString(), "Recovery"),
            Property("Confidence", candidate.Confidence.ToString(), "Recovery"),
            Property("Evidence", candidate.Evidence, "Recovery"),
            Property("File Offset", $"0x{candidate.FileOffset:X8}", "Location"),
            Property("Length", $"{candidate.Length:N0} bytes", "Location"),
            Property("Gap Offset", $"0x{candidate.GapFileOffset:X8}", "Gap"),
            Property("Gap Size", $"{candidate.GapSize:N0} bytes", "Gap"),
            Property("Gap Classification", candidate.GapClassification, "Gap"),
            Property("Gap Context", candidate.GapContext, "Gap")
        };

        AddOptional(properties, "Record Type", candidate.RecordType, "Identity");
        AddOptional(properties, "Form Type", candidate.FormType.HasValue ? $"0x{candidate.FormType.Value:X2}" : null,
            "Identity");
        AddOptional(properties, "Class", candidate.ClassName, "Identity");
        if (candidate.FormId is { } formId)
        {
            properties.Add(new EsmPropertyEntry
            {
                Name = "Form ID",
                Value = $"0x{formId:X8}",
                Category = "Identity",
                LinkedFormId = formId
            });
        }

        AddOptional(properties, "Virtual Address",
            candidate.VirtualAddress.HasValue ? $"0x{candidate.VirtualAddress.Value:X8}" : null, "Location");
        AddOptional(properties, "Raw Data Size",
            candidate.RawDataSize.HasValue ? $"{candidate.RawDataSize.Value:N0} bytes" : null, "Raw Record");
        AddOptional(properties, "Raw Flags",
            candidate.RawFlags.HasValue ? $"0x{candidate.RawFlags.Value:X8}" : null, "Raw Record");
        AddOptional(properties, "Form Version",
            candidate.FormVersion?.ToString(CultureInfo.InvariantCulture), "Raw Record");
        if (candidate.Kind == DmpGapRecoveryCandidateKind.RawEsmRecord)
        {
            properties.Add(Property("Xbox/Reversed Header", candidate.IsBigEndian ? "Yes" : "No", "Raw Record"));
        }

        AddOptional(properties, "Decoded Text", candidate.DecodedText, "Dialogue");
        AddFormId(properties, "Topic", candidate.TopicFormId, "Dialogue");
        AddFormId(properties, "Quest", candidate.QuestFormId, "Dialogue");

        // The record panel's rules (PanelRowRules): Form ID, Record Type, Raw Flags and File Offset go to Advanced.
        return PanelRowRules.Apply(properties
            .Where(p => !string.IsNullOrWhiteSpace(p.Value) || p.LinkedFormId.HasValue)
            .ToList());
    }

    private static EsmPropertyEntry Property(string name, string value, string category)
    {
        return new EsmPropertyEntry
        {
            Name = name,
            Value = value,
            Category = category
        };
    }

    private static void AddOptional(
        List<EsmPropertyEntry> properties,
        string name,
        string? value,
        string category)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            properties.Add(Property(name, value, category));
        }
    }

    private static void AddFormId(
        List<EsmPropertyEntry> properties,
        string name,
        uint? formId,
        string category)
    {
        if (formId is not > 0)
        {
            return;
        }

        properties.Add(new EsmPropertyEntry
        {
            Name = name,
            Value = $"0x{formId.Value:X8}",
            Category = category,
            LinkedFormId = formId.Value
        });
    }

    /// <summary>
    ///     Re-sorts children of all record type nodes based on the selected sort mode.
    /// </summary>
    public static void SortRecordChildren(ObservableCollection<EsmBrowserNode> root, RecordSortMode mode)
    {
        // Snapshot each category's Children under its lock before enumerating — the background
        // pre-load (_formIdBuildTask / search index build) Adds type nodes to these same
        // collections concurrently; a lock-free SelectMany over them is a torn-read GC hole.
        var typeNodes = new List<EsmBrowserNode>();
        foreach (var category in root)
        {
            lock (category.Children)
            {
                typeNodes.AddRange(category.Children);
            }
        }

        foreach (var typeNode in typeNodes)
        {
            // Take a snapshot to avoid concurrent modification issues
            EsmBrowserNode[] snapshot;
            lock (typeNode.Children)
            {
                if (typeNode.Children.Count == 0)
                {
                    continue;
                }

                snapshot = typeNode.Children.ToArray();
            }

            var sorted = mode switch
            {
                RecordSortMode.EditorId => snapshot
                    .OrderBy(n => n.EditorId ?? n.DisplayName, StringComparer.OrdinalIgnoreCase).ToList(),
                RecordSortMode.FormId => snapshot
                    .OrderBy(n => n.FormIdHex ?? "", StringComparer.OrdinalIgnoreCase).ToList(),
                _ => snapshot
                    .OrderBy(n => n.DisplayName, StringComparer.OrdinalIgnoreCase).ToList()
            };

            lock (typeNode.Children)
            {
                typeNode.Children.Clear();
                foreach (var node in sorted)
                {
                    typeNode.Children.Add(node);
                }
            }
        }
    }

    /// <summary>
    ///     Builds a property list from a record's public properties for the detail panel. Every route's rows pass
    ///     through the record panel's rules (PanelRowRules): the routes that build a RecordDetailModel get them in
    ///     RecordDetailPropertyAdapter.Convert, the Morrowind, schema and reflection routes here (a second pass over
    ///     rows that already had them changes nothing).
    /// </summary>
    public static List<EsmPropertyEntry> BuildProperties(
        object record,
        RecordCollection? allRecords = null,
        FormIdResolver? resolver = null,
        Dictionary<uint, List<WorldPlacement>>? placementIndex = null,
        FormUsageIndex? usageIndex = null,
        IReadOnlyDictionary<uint, RaceRecord>? raceLookup = null,
        Dictionary<uint, List<(uint FormId, string? Name)>>? factionMembersIndex = null)
    {
        // Morrowind records take their own views and editor-id links, never another game's profile.
        if (record is GenericEsmRecord { Tes3: not null } tes3Record && allRecords != null)
        {
            return PanelRowRules.Apply(Tes3RecordPropertyAdapter.Convert(tes3Record, allRecords, resolver));
        }

        // An Oblivion activator, door, furniture, light, static or tree shows Oblivion's own fields, read from its
        // stored subrecords (OB-WORLDOBJ-SHOW), never the New Vegas rows of the typed record the load keeps for the
        // world viewer. The rows the typed route adds after the record's own are kept. An Oblivion script listed as
        // its typed record shows Oblivion's SCPT fields the same way (RECORDS-POLISH-1, OblivionScriptFields), never
        // the New Vegas ScriptRecord's ("Is Compiled" read from bytes Oblivion stores its Type in).
        if (resolver != null &&
            (OblivionWorldObjectFields.TryBuildForRecord(record, allRecords, resolver, out var oblivionModel) ||
             OblivionScriptFields.TryBuildForRecord(record, allRecords, resolver, out oblivionModel)) &&
            oblivionModel != null)
        {
            var oblivionRows = RecordDetailPropertyAdapter.Convert(oblivionModel);
            var (oblivionFormId, _, _, _) = EsmPropertyFormatter.ExtractRecordIdentity(record);
            // The placements and usage rows are References rows: they go right after the view's own References rows
            // (else at the end), so the panel opens one References heading (PropertySectionLayout opens one at every
            // category change); Count and Use, Statistics rows, follow at the end.
            var oblivionReferences = new List<EsmPropertyEntry>();
            EsmWorldPropertyBuilder.AddWorldPlacements(oblivionReferences, record, record.GetType(), placementIndex);
            AddUsageReferences(oblivionReferences, oblivionFormId, usageIndex, resolver);
            var lastReference = oblivionRows.FindLastIndex(row => row.Category == "References");
            oblivionRows.InsertRange(lastReference < 0 ? oblivionRows.Count : lastReference + 1, oblivionReferences);
            AddCountAndUse(oblivionRows, oblivionFormId, placementIndex, usageIndex);
            return PanelRowRules.Apply(oblivionRows);
        }

        // Unified curated display: when a presentation profile exists for this schema-decoded record's
        // type, build the SAME sectioned RecordDetailModel the typed FNV path produces — so every game's
        // records (NPC_ today) render with FNV-quality curation instead of the generic flat field tree.
        if (record is GenericEsmRecord profiled && profiled.DecodedTree is { Count: > 0 } profiledTree &&
            resolver != null &&
            RecordProfiles.Get(profiled.RecordType, allRecords?.Game ?? BethesdaGame.Unknown) is { } profile)
        {
            var model = profile.Build(profiled.FormId, profiled.EditorId, profiled.FullName, profiledTree,
                allRecords?.Game ?? BethesdaGame.Unknown, resolver, allRecords);
            model = QuestStageEntrySection.AppendFor(model, profiled, allRecords?.Game ?? BethesdaGame.Unknown,
                resolver);
            return RecordDetailPropertyAdapter.Convert(model);
        }

        // Records read by the schema-driven parser (Oblivion, Skyrim, FO4, and FO76) carry an
        // ordered, labeled field tree. Render it directly so member order is preserved and FormID
        // references resolve to names — the rich, browsable presentation the deliverable calls for.
        if (record is GenericEsmRecord schemaGeneric && schemaGeneric.DecodedTree is { Count: > 0 } decodedTree)
        {
            return PanelRowRules.Apply(DecodedTreePropertyAdapter.Convert(schemaGeneric, decodedTree, resolver,
                game: allRecords?.Game ?? BethesdaGame.Unknown));
        }

        if (resolver != null &&
            RecordDetailPresenter.TryBuildForRecord(record, allRecords, resolver, out var detailModel) &&
            detailModel != null)
        {
            return RecordDetailPropertyAdapter.Convert(detailModel);
        }

        var properties = new List<EsmPropertyEntry>();
        var type = record.GetType();
        var (recordFormId, _, _, _) = EsmPropertyFormatter.ExtractRecordIdentity(record);
        var pspModelField = record switch
        {
            GenericEsmRecord { RecordType: OblivionPspRecordSource.TemplateRecordType } => "Model",
            GenericEsmRecord { RecordType: OblivionPspRecordSource.ActorRecordType } => "Template Model",
            _ => null
        };

        // Add record type signature as the first Identity property
        if (record is GenericEsmRecord generic)
        {
            properties.Add(new EsmPropertyEntry
            {
                Name = "Record Type",
                Value = generic.RecordType,
                Category = "Identity"
            });
        }
        else if (EsmPropertyFormatter.RecordTypeSignatures.TryGetValue(type, out var signature))
        {
            properties.Add(new EsmPropertyEntry
            {
                Name = "Record Type",
                Value = signature,
                Category = "Identity"
            });
        }

        AddCountAndUse(properties, recordFormId, placementIndex, usageIndex);

        // Record-type flags for special handling
        var isCreature = record is CreatureRecord;
        var isPackage = record is PackageRecord;
        var scriptRecord = record as ScriptRecord;

        foreach (var prop in EsmPropertyFormatter.GetCachedProperties(type))
        {
            if (!prop.CanRead)
            {
                continue;
            }

            // Skip creature-specific properties in default loop - handled explicitly below
            if (isCreature && prop.Name is "CreatureType" or "CreatureTypeName"
                    or "CombatSkill" or "MagicSkill" or "StealthSkill" or "AttackDamage")
            {
                continue;
            }

            // Skip package-specific properties - handled in custom block below
            if (isPackage && prop.Name is "Data" or "Schedule" or "Location" or "Location2"
                    or "Target" or "Target2" or "TypeName")
            {
                continue;
            }

            var value = prop.GetValue(record);

            // Skip WaterHeight when HasWater is false or value is a sentinel
            if (record is CellRecord cellRec && prop.Name == "WaterHeight"
                                             && (!cellRec.HasWater || (value is float wh &&
                                                                       (wh < -1_000_000f || wh > 1_000_000f))))
            {
                continue;
            }

            // A draw-rule flag the world map's cell panel states in words (WorldMapCellPropertyBuilder).
            if (record is CellRecord && prop.Name == nameof(CellRecord.LandShownAfterLoadingScreen))
            {
                continue;
            }

            var displayName = EsmPropertyFormatter.FormatPropertyName(prop.Name);

            // Delegate to character property builder for actor/NPC-specific subrecords
            if (value is ActorBaseSubrecord stats)
            {
                EsmCharacterPropertyBuilder.AddActorBaseStats(properties, stats, record is NpcRecord,
                    allRecords?.Game ?? BethesdaGame.Unknown);
                continue;
            }

            if (value is NpcAiData ai)
            {
                EsmCharacterPropertyBuilder.AddAiData(properties, ai);
                continue;
            }

            if (prop.Name == "SpecialStats" && value is byte[] special && special.Length == 7)
            {
                EsmCharacterPropertyBuilder.AddSpecialStats(properties, special);
                continue;
            }

            if (prop.Name == "Skills" && value is byte[] skills && skills.Length >= 13)
            {
                EsmCharacterPropertyBuilder.AddSkills(properties, skills, resolver);
                continue;
            }

            if (prop.Name.StartsWith("FaceGen", StringComparison.Ordinal) && value is float[] morphs &&
                morphs.Length > 0)
            {
                EsmCharacterPropertyBuilder.AddFaceGenMorphs(
                    properties, prop.Name, displayName, morphs, record, raceLookup);
                continue;
            }

            if (prop.Name == "TagSkills" && value is int[] tagSkillIndices)
            {
                EsmCharacterPropertyBuilder.AddTagSkills(properties, tagSkillIndices, resolver);
                continue;
            }

            if (prop.Name == "TrainingSkill" && value is byte trainingIdx)
            {
                EsmCharacterPropertyBuilder.AddTrainingSkill(properties, trainingIdx, resolver);
                continue;
            }

            if (prop.Name == "AttributeWeights" && value is byte[] attrWeights && attrWeights.Length == 7)
            {
                EsmCharacterPropertyBuilder.AddAttributeWeights(properties, attrWeights);
                continue;
            }

            // Delegate to item property builder for script text and compiled data
            if (prop.Name is "SourceText" or "DecompiledText" && value is string textContent &&
                !string.IsNullOrEmpty(textContent))
            {
                EsmItemPropertyBuilder.AddScriptText(properties, prop.Name, displayName, textContent, scriptRecord);
                continue;
            }

            if (prop.Name == "CompiledData" && value is byte[] compiledBytes && compiledBytes.Length > 0)
            {
                EsmItemPropertyBuilder.AddCompiledData(properties, displayName, prop.Name, compiledBytes);
                continue;
            }

            if (prop.Name == "RequiredSkill" && value is int requiredSkillAv)
            {
                EsmItemPropertyBuilder.AddRequiredSkill(properties, requiredSkillAv, resolver);
                continue;
            }

            // Skip Cells list for WorldspaceRecord (shown as summary instead)
            if (record is WorldspaceRecord && prop.Name == "Cells")
            {
                continue;
            }

            // Skip complex sub-objects on PlacedReference that don't render well as flat properties
            if (record is PlacedReference && prop.Name is "Bounds" or "StartingPosition" or "PackageStartLocation")
            {
                continue;
            }

            // A weather's Colors (NAM0): each category's line group named by its position for the load's game
            // (WeatherColorCategoryNames, xEdit's wbWeatherColors; WEATHER-LABELS-1). The common list route below sees
            // one item at a time, without its position or the game. An empty list still takes that route (no row).
            if (record is WeatherRecord && prop.Name == nameof(WeatherRecord.Colors) &&
                value is IReadOnlyList<WeatherColor> { Count: > 0 } weatherColors)
            {
                EsmItemPropertyBuilder.AddWeatherColors(properties, displayName, prop.Name, weatherColors,
                    allRecords?.Game ?? BethesdaGame.Unknown, resolver);
                continue;
            }

            if (record is TerminalRecord { MenuItems.Count: > 0 } terminal &&
                prop.Name == nameof(TerminalRecord.MenuItems))
            {
                properties.Add(EsmItemPropertyBuilder.ListRow(displayName, prop.Name,
                    TerminalMenuItemPropertyRows.Create(terminal, allRecords, resolver)));
                continue;
            }

            if (prop.Name == nameof(GenericEsmRecord.Fields) && value is Dictionary<string, object?> pspFields &&
                (pspModelField is not null || record is OblivionPspLinkedRecord { TemplateRecordId: not null }))
            {
                AddOblivionPspRecordFields(properties, pspFields, pspModelField, record as OblivionPspLinkedRecord);
                continue;
            }

            // Handle flags, fields dict, lists, FormID refs, and default values
            EsmPropertyFormatter.TryAddCommonProperty(properties, prop, value, displayName, type, resolver);
        }

        // Type-specific property blocks
        EsmCharacterPropertyBuilder.AddCreatureProperties(properties, record);
        EsmWorldPropertyBuilder.AddPackageProperties(properties, record, resolver);
        EsmCharacterPropertyBuilder.AddNpcDerivedStats(properties, record);
        EsmCharacterPropertyBuilder.AddRaceSkillBoosts(properties, record, resolver);
        EsmWorldPropertyBuilder.AddWorldspaceStats(properties, record);
        EsmWorldPropertyBuilder.AddWorldPlacements(properties, record, type, placementIndex);
        AddUsageReferences(properties, recordFormId, usageIndex, resolver);
        AddFactionMembers(properties, record, factionMembersIndex);

        // Sort properties by category for consistent grouping, then the panel's rules (PanelRowRules) over the rows
        return PanelRowRules.Apply(properties
            .OrderBy(p => Array.IndexOf(EsmPropertyFormatter.CategoryOrder, p.Category ?? "General"))
            .ThenBy(p => p.Category == "General" ? 1 : 0)
            .ToList());
    }

    private static void AddOblivionPspRecordFields(List<EsmPropertyEntry> properties,
        Dictionary<string, object?> fields, string? modelField, OblivionPspLinkedRecord? record)
    {
        var remaining = new Dictionary<string, object?>(fields, StringComparer.Ordinal);
        AddLink("Zone", record?.ZoneRecordId);
        AddLink("Template", record?.TemplateRecordId);
        AddLink("Member", record?.MemberRecordId);
        EsmItemPropertyBuilder.AddFieldsDictionary(properties, remaining, modelField);

        void AddLink(string field, uint? id)
        {
            if (id is { } target && remaining.TryGetValue(field, out var value) && value is string label)
            {
                remaining.Remove(field);
                properties.Add(new EsmPropertyEntry { Category = "General", Name = field, Value = label, LinkedFormId = target });
            }
        }
    }

    private static void AddCountAndUse(
        List<EsmPropertyEntry> properties,
        uint recordFormId,
        Dictionary<uint, List<WorldPlacement>>? placementIndex,
        FormUsageIndex? usageIndex)
    {
        if (recordFormId == 0)
        {
            return;
        }

        var placementCount = placementIndex != null && placementIndex.TryGetValue(recordFormId, out var placements)
            ? placements.Count
            : 0;
        var useCount = usageIndex?.GetUseCount(recordFormId) ?? 0;

        if (placementCount > 0)
        {
            properties.Add(new EsmPropertyEntry
            {
                Name = "Count",
                Value = placementCount.ToString("N0"),
                Category = "Statistics"
            });
        }

        if (useCount > 0)
        {
            properties.Add(new EsmPropertyEntry
            {
                Name = "Use",
                Value = useCount.ToString("N0"),
                Category = "Statistics"
            });
        }
    }

    private static void AddUsageReferences(
        List<EsmPropertyEntry> properties,
        uint recordFormId,
        FormUsageIndex? usageIndex,
        FormIdResolver? resolver)
    {
        if (recordFormId == 0 || usageIndex == null)
        {
            return;
        }

        var usages = usageIndex.GetUsages(recordFormId);
        if (usages.Count == 0)
        {
            return;
        }

        var subItems = usages
            .OrderBy(u => ResolveUsageSourceName(u, resolver), StringComparer.OrdinalIgnoreCase)
            .ThenBy(u => u.Context, StringComparer.OrdinalIgnoreCase)
            .Select(u =>
            {
                var sourceName = ResolveUsageSourceName(u, resolver);
                return new EsmPropertyEntry
                {
                    Col1 = sourceName,
                    Col2 = u.Context,
                    Col3 = $"0x{u.SourceFormId:X8}",
                    Col3FormId = u.SourceFormId,
                    Col4 = u.SourceKind
                };
            })
            .ToList();

        properties.Add(new EsmPropertyEntry
        {
            Name = $"Used By ({usages.Count})",
            Value = "",
            Category = "References",
            IsExpandable = true,
            SubItems = subItems
        });
    }

    /// <summary>
    ///     Resolves the display name for a usage reference source.
    ///     Dialog topics and dialogue result scripts prefer EditorId over FullName
    ///     to avoid showing long dialogue line text.
    /// </summary>
    private static string ResolveUsageSourceName(FormUsageReference u, FormIdResolver? resolver)
    {
        if (resolver != null && u.SourceKind is "Dialog Topic" or "Dialogue")
        {
            return resolver.EditorIds.GetValueOrDefault(u.SourceFormId)
                   ?? resolver.GetBestNameWithRefChain(u.SourceFormId)
                   ?? $"0x{u.SourceFormId:X8}";
        }

        return resolver?.GetBestNameWithRefChain(u.SourceFormId) ?? $"0x{u.SourceFormId:X8}";
    }

    /// <summary>
    ///     Adds faction member list for FactionRecord instances.
    /// </summary>
    private static void AddFactionMembers(
        List<EsmPropertyEntry> properties,
        object record,
        Dictionary<uint, List<(uint FormId, string? Name)>>? factionMembersIndex)
    {
        if (record is not FactionRecord faction || factionMembersIndex == null)
        {
            return;
        }

        if (!factionMembersIndex.TryGetValue(faction.FormId, out var members) || members.Count == 0)
        {
            return;
        }

        var subItems = members
            .OrderBy(m => m.Name ?? "", StringComparer.OrdinalIgnoreCase)
            .Select(m => new EsmPropertyEntry
            {
                Name = m.Name ?? $"0x{m.FormId:X8}",
                Value = $"0x{m.FormId:X8}",
                LinkedFormId = m.FormId
            })
            .ToList();

        properties.Add(new EsmPropertyEntry
        {
            Name = $"Members ({members.Count} NPCs)",
            Value = "",
            Category = "References",
            IsExpandable = true,
            SubItems = subItems
        });
    }

    /// <summary>
    ///     Sort modes for record children within a record type node.
    /// </summary>
    public enum RecordSortMode
    {
        Name,
        EditorId,
        FormId
    }
}
