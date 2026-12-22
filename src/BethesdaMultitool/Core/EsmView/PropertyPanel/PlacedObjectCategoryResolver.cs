using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Export;
using BethesdaMultitool.Core.Formats.Esm.Export.Map;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;

namespace BethesdaMultitool;

/// <summary>
///     Pure-computation helper for building property lists and resolving categories
///     for placed objects and cells in the World Map tab.
///     All methods are static with no UI dependencies.
/// </summary>
internal static class PlacedObjectCategoryResolver
{
    /// <summary>
    ///     Returns a display-friendly category name for a placed object, using the category
    ///     index when available and falling back to record-type heuristics.
    /// </summary>
    public static string GetCategoryName(
        PlacedReference obj, Dictionary<uint, PlacedObjectCategory>? categoryIndex)
    {
        if (obj.IsMapMarker)
        {
            return "Map Markers";
        }

        if (obj.RecordType == "ACHR")
        {
            return "NPCs";
        }

        if (obj.RecordType == "ACRE")
        {
            return "Creatures";
        }

        if (categoryIndex?.TryGetValue(obj.BaseFormId, out var category) == true)
        {
            return category switch
            {
                PlacedObjectCategory.Static => "Statics",
                PlacedObjectCategory.Architecture => "Architecture",
                PlacedObjectCategory.Landscape => "Landscape",
                PlacedObjectCategory.Plants => "Plants",
                PlacedObjectCategory.Clutter => "Clutter",
                PlacedObjectCategory.Dungeon => "Dungeon",
                PlacedObjectCategory.Effects => "Effects",
                PlacedObjectCategory.Vehicles => "Vehicles",
                PlacedObjectCategory.Traps => "Traps",
                PlacedObjectCategory.Door => "Doors",
                PlacedObjectCategory.Activator => "Activators",
                PlacedObjectCategory.Light => "Lights",
                PlacedObjectCategory.Furniture => "Furniture",
                PlacedObjectCategory.Npc => "NPCs",
                PlacedObjectCategory.Creature => "Creatures",
                PlacedObjectCategory.Container => "Containers",
                PlacedObjectCategory.Item => "Items",
                PlacedObjectCategory.Sky => "Sky",
                PlacedObjectCategory.Tree => "Trees",
                _ => "Other"
            };
        }

        return "Other";
    }

    /// <summary>
    ///     Where one record was read: its plugin (the whole path as its tooltip) and its place in that file. The ID the
    ///     file itself stores is shown only where the load order gives the record another, and a state only where the
    ///     record is not simply the one in use. Nothing where no plugin holds it (a memory dump).
    /// </summary>
    internal static void AddSourceRows(List<EsmPropertyEntry> properties, string label, AssetRecordOwner owner, uint formId)
    {
        const string category = "Source";
        if (owner.Plugin is not null)
        {
            properties.Add(new EsmPropertyEntry
            {
                Name = label + " Plugin",
                Value = owner.Plugin,
                ValueTooltip = owner.FilePath,
                Category = category
            });
        }

        if (owner.RecordOffset is { } offset)
        {
            properties.Add(new EsmPropertyEntry
            {
                Name = label + " File Offset",
                Value = $"0x{offset:X8}",
                Category = category
            });
        }

        if (owner.FileLocalFormId is { } local && local != formId)
        {
            properties.Add(new EsmPropertyEntry
            {
                Name = label + " ID in Plugin",
                Value = $"0x{local:X8}",
                Category = category
            });
        }

        var state = owner.Status switch
        {
            "Deleted" => "Deleted by this plugin",
            "Ambiguous" => "Several records of one plugin have this ID",
            "TypeConflict" => "Plugins give this ID to records of different types",
            _ => null
        };
        if (state is not null)
        {
            properties.Add(new EsmPropertyEntry { Name = label + " State", Value = state, Category = category });
        }
    }

    /// <summary>
    ///     Builds a property list for a placed object reference (identity, position, references, metadata).
    /// </summary>
    public static List<EsmPropertyEntry> BuildObjectProperties(
        PlacedReference obj,
        WorldViewData? worldViewData,
        FormIdResolver? resolver)
    {
        var effectiveResolver = worldViewData?.Resolver ?? resolver;
        var properties = new List<EsmPropertyEntry>();
        var referenceEditorId = GetReferenceEditorId(obj, effectiveResolver);

        // Identity
        properties.Add(new EsmPropertyEntry
            { Name = "Form ID", Value = $"0x{obj.FormId:X8}", Category = "Identity" });
        if (!string.IsNullOrEmpty(referenceEditorId))
        {
            properties.Add(new EsmPropertyEntry
                { Name = "Reference Editor ID", Value = referenceEditorId, Category = "Identity" });
        }

        var objectGame = worldViewData?.Game ?? BethesdaGame.Unknown;
        var place = Tes3LocationMarkers.IsPlace(obj, objectGame);
        if (place)
        {
            // A Morrowind place is no record: BMT names it from exterior cells, so it has no base to show.
            properties.Add(new EsmPropertyEntry
            {
                Name = "Record Type",
                Value = "None (a place named from its exterior cells)",
                Category = "Identity"
            });
        }
        else
        {
            AddBaseIdentity(properties, obj, effectiveResolver);
        }

        // Category (from ObjectBoundsIndex or record type)
        if (worldViewData?.CategoryIndex.TryGetValue(obj.BaseFormId, out var objCategory) == true)
        {
            properties.Add(new EsmPropertyEntry
            {
                Name = "Category",
                Value = PlacedObjectCategoryNames.DisplayName(objCategory),
                Category = "Identity"
            });
        }
        else if (obj.IsMapMarker)
        {
            properties.Add(new EsmPropertyEntry
                { Name = "Category", Value = "Map Marker", Category = "Identity" });
        }
        else if (obj.RecordType == "ACHR")
        {
            properties.Add(new EsmPropertyEntry
                { Name = "Category", Value = "NPC", Category = "Identity" });
        }
        else if (obj.RecordType == "ACRE")
        {
            properties.Add(new EsmPropertyEntry
                { Name = "Category", Value = "Creature", Category = "Identity" });
        }

        // Model (the base object's NIF/SPT path) — prefer the reference's own enriched ModelPath, else
        // resolve via the base FormID. Skip engine marker / imposter pseudo-paths so they don't appear.
        string? modelPath;
        if (!string.IsNullOrEmpty(obj.ModelPath))
        {
            modelPath = obj.ModelPath;
        }
        else
        {
            modelPath = worldViewData?.ModelPathIndex.TryGetValue(obj.BaseFormId, out var mp) == true
                ? mp
                : null;
        }

        if (!string.IsNullOrEmpty(modelPath) &&
            !RenderableReference.IsMarkerModelPath(modelPath) &&
            !RenderableReference.IsImposterModelPath(
                modelPath, worldViewData?.Game ?? BethesdaGame.Unknown))
        {
            properties.Add(new EsmPropertyEntry
                { Name = "Model", Value = modelPath, Category = "Identity" });
        }

        if (worldViewData is not null && !place)
        {
            var catalog = worldViewData.AssetRecords;
            AddSourceRows(properties, "Placement", catalog.PlacementOwner(obj), obj.FormId);
            AddSourceRows(properties, "Base", catalog.Owner(obj.BaseFormId), obj.BaseFormId);
        }

        var useCount = worldViewData?.UsageIndex?.GetUseCount(obj.FormId) ?? 0;
        if (useCount > 0)
        {
            properties.Add(new EsmPropertyEntry
                { Name = "Use", Value = useCount.ToString("N0"), Category = "Identity" });
        }

        if (obj.IsInitiallyDisabled)
        {
            properties.Add(new EsmPropertyEntry
                { Name = "Initial State", Value = "Initially Disabled", Category = "Identity" });
        }

        if (obj.IsImposter)
        {
            // XSRF special-rendering stand-in: the engine draws it only for scripted vantage
            // set-pieces (e.g. the endgame view of the burning Legate camp), never in normal play.
            properties.Add(new EsmPropertyEntry
                { Name = "Special Rendering", Value = "Imposter (vantage-only)", Category = "Identity" });
        }

        if (worldViewData?.PlacedRefs.TryGetCell(obj.FormId, out var parentCell) == true)
        {
            var cellName = parentCell.EditorId ?? parentCell.FullName ?? $"0x{parentCell.FormId:X8}";
            if (parentCell.GridX.HasValue && parentCell.GridY.HasValue)
            {
                cellName = $"[{parentCell.GridX.Value},{parentCell.GridY.Value}] {cellName}";
            }

            properties.Add(new EsmPropertyEntry
            {
                Name = "Parent Cell",
                Value = cellName,
                Category = "Identity",
                CellNavigationFormId = parentCell.FormId
            });
        }

        // Position
        properties.Add(new EsmPropertyEntry
            { Name = "Position", Value = $"({obj.X:F1}, {obj.Y:F1}, {obj.Z:F1})", Category = "Position" });
        properties.Add(new EsmPropertyEntry
            { Name = "Rotation", Value = $"({obj.RotX:F3}, {obj.RotY:F3}, {obj.RotZ:F3}) rad", Category = "Position" });
        if (Math.Abs(obj.Scale - 1.0f) > 0.001f)
        {
            properties.Add(new EsmPropertyEntry
                { Name = "Scale", Value = $"{obj.Scale:F3}", Category = "Position" });
        }

        if (obj.Radius is > 0)
        {
            properties.Add(new EsmPropertyEntry
                { Name = "Radius", Value = $"{obj.Radius.Value:F1}", Category = "Position" });
        }

        if (worldViewData?.BoundsIndex.TryGetValue(obj.BaseFormId, out var bounds) == true)
        {
            properties.Add(new EsmPropertyEntry
                { Name = "Object Bounds", Value = bounds.ToString(), Category = "Position" });
        }

        // References
        AddFormIdProperty(properties, "Owner", obj.OwnerFormId, "References");
        AddFormIdProperty(properties, "Encounter Zone", obj.EncounterZoneFormId, "References");
        AddFormIdProperty(properties, "Lock Key", obj.LockKeyFormId, "References");
        AddFormIdProperty(properties, "Enable Parent", obj.EnableParentFormId, "References");
        AddFormIdProperty(properties, "Persistent Cell", obj.PersistentCellFormId, "References");
        AddFormIdProperty(properties, "Starting World/Cell", obj.StartingWorldOrCellFormId, "References");
        AddFormIdProperty(properties, "Linked Ref Keyword", obj.LinkedRefKeywordFormId, "References");
        AddFormIdProperty(properties, "Linked Ref", obj.LinkedRefFormId, "References");
        AddFormIdProperty(properties, "Merchant Container", obj.MerchantContainerFormId, "References");
        AddFormIdProperty(properties, "Leveled Original Base", obj.LeveledCreatureOriginalBaseFormId, "References");
        AddFormIdProperty(properties, "Leveled Template", obj.LeveledCreatureTemplateFormId, "References");
        AddFormIdProperty(properties, "Destination Door", obj.DestinationDoorFormId, "References");
        if (obj.LinkedRefChildrenFormIds.Count > 0)
        {
            properties.Add(new EsmPropertyEntry
            {
                Name = "Linked Ref Children",
                Value = obj.LinkedRefChildrenFormIds.Count.ToString("N0"),
                Category = "References"
            });
        }

        if (obj.DestinationCellFormId is > 0)
        {
            var cellName = $"0x{obj.DestinationCellFormId.Value:X8}";
            if (worldViewData?.CellByFormId.TryGetValue(obj.DestinationCellFormId.Value, out var destCell) == true)
            {
                cellName = destCell.EditorId ?? destCell.FullName ?? cellName;
            }
            else
            {
                cellName = effectiveResolver?.GetBestName(obj.DestinationCellFormId.Value) ?? cellName;
            }

            properties.Add(new EsmPropertyEntry
            {
                Name = "Links to",
                Value = cellName,
                Category = "References",
                CellNavigationFormId = obj.DestinationCellFormId.Value
            });
        }

        if (obj.StartingPosition != null || obj.PackageStartLocation != null)
        {
            if (obj.StartingPosition != null)
            {
                properties.Add(new EsmPropertyEntry
                {
                    Name = "Starting Position",
                    Value = $"({obj.StartingPosition.X:F1}, {obj.StartingPosition.Y:F1}, {obj.StartingPosition.Z:F1})",
                    Category = "Spawn"
                });
                properties.Add(new EsmPropertyEntry
                {
                    Name = "Starting Rotation",
                    Value =
                        $"({obj.StartingPosition.RotX:F3}, {obj.StartingPosition.RotY:F3}, {obj.StartingPosition.RotZ:F3}) rad",
                    Category = "Spawn"
                });
            }

            if (obj.PackageStartLocation != null)
            {
                AddFormIdProperty(properties, "Package Start Form", obj.PackageStartLocation.LocationFormId, "Spawn");
                properties.Add(new EsmPropertyEntry
                {
                    Name = "Package Start Position",
                    Value =
                        $"({obj.PackageStartLocation.X:F1}, {obj.PackageStartLocation.Y:F1}, {obj.PackageStartLocation.Z:F1})",
                    Category = "Spawn"
                });
                properties.Add(new EsmPropertyEntry
                {
                    Name = "Package Start Z Rotation",
                    Value = $"{obj.PackageStartLocation.RotZ:F3} rad",
                    Category = "Spawn"
                });
            }
        }

        if (obj.LockLevel.HasValue || obj.LockFlags.HasValue || obj.LockNumTries.HasValue ||
            obj.LockTimesUnlocked.HasValue)
        {
            if (obj.LockLevel.HasValue)
            {
                properties.Add(new EsmPropertyEntry
                    { Name = "Level", Value = obj.LockLevel.Value.ToString(), Category = "Lock" });
            }

            if (obj.LockFlags.HasValue)
            {
                properties.Add(new EsmPropertyEntry
                    { Name = "Flags", Value = $"0x{obj.LockFlags.Value:X2}", Category = "Lock" });
            }

            if (obj.LockNumTries.HasValue)
            {
                properties.Add(new EsmPropertyEntry
                    { Name = "Failed Attempts", Value = obj.LockNumTries.Value.ToString("N0"), Category = "Lock" });
            }

            if (obj.LockTimesUnlocked.HasValue)
            {
                properties.Add(new EsmPropertyEntry
                    { Name = "Unlock Count", Value = obj.LockTimesUnlocked.Value.ToString("N0"), Category = "Lock" });
            }
        }

        // Map Marker
        if (obj.IsMapMarker)
        {
            if (!string.IsNullOrEmpty(obj.MarkerName))
            {
                properties.Add(new EsmPropertyEntry
                    { Name = "Marker Name", Value = obj.MarkerName, Category = "Map Marker" });
            }

            if (obj.MarkerType is { } markerType)
            {
                // The game's own name for the stored value: the same number names different types per game.
                properties.Add(new EsmPropertyEntry
                {
                    Name = "Marker Type",
                    Value = MapMarkerCatalog.Resolve(objectGame, (int)markerType).DisplayName,
                    Category = "Map Marker"
                });
            }
        }

        // Spawn Info (for ACHR/ACRE placing leveled lists or direct actors)
        AddSpawnInfo(properties, obj, worldViewData, effectiveResolver);
        AddUsageInfo(properties, obj, worldViewData?.UsageIndex, effectiveResolver);

        // A place has no stored record: no record provenance (above), file offset or byte order.
        if (place)
        {
            return properties;
        }

        // Metadata
        properties.Add(new EsmPropertyEntry
            { Name = "File Offset", Value = $"0x{obj.Offset:X}", Category = "Metadata" });
        properties.Add(new EsmPropertyEntry
        {
            Name = "Endianness",
            Value = obj.IsBigEndian ? "Big-endian" : "Little-endian",
            Category = "Metadata"
        });

        return properties;
    }

    /// <summary>
    ///     Computes the full inspection title for a placed object, incorporating category prefix,
    ///     display name, disabled state, and leveled-list overrides.
    /// </summary>
    public static string GetObjectInspectionTitle(
        PlacedReference obj,
        WorldViewData? worldViewData,
        FormIdResolver? resolver)
    {
        var effectiveResolver = worldViewData?.Resolver ?? resolver;
        var displayName = GetReferenceAwareName(obj, effectiveResolver);

        // Category-based prefix (not raw record type)
        string prefix;
        if (obj.IsMapMarker)
        {
            prefix = "Map Marker";
        }
        else if (obj.RecordType == "ACHR")
        {
            prefix = "NPC";
        }
        else if (obj.RecordType == "ACRE")
        {
            prefix = "Creature";
        }
        else if (worldViewData?.CategoryIndex.TryGetValue(obj.BaseFormId, out var titleCat) == true)
        {
            prefix = PlacedObjectCategoryNames.DisplayName(titleCat);
        }
        else
        {
            prefix = obj.RecordType;
        }

        var title = obj.IsInitiallyDisabled
            ? $"{prefix}: {displayName} [Disabled]"
            : $"{prefix}: {displayName}";

        // Check if spawn index has a leveled-list title override
        var leveledTitle = GetLeveledTitleOverride(obj, worldViewData?.SpawnIndex, effectiveResolver);
        return leveledTitle ?? title;
    }

    /// <summary>
    ///     If the placed reference is on a leveled list, returns the "[Leveled]" title prefix
    ///     and the resolved display name for the UI title.  Returns null when no title override is needed.
    /// </summary>
    public static string? GetLeveledTitleOverride(
        PlacedReference obj, SpawnResolutionIndex? spawnIndex, FormIdResolver? resolver)
    {
        if (spawnIndex == null) return null;

        var isLeveled = spawnIndex.LeveledListTypes.ContainsKey(obj.BaseFormId);
        var isAchr = obj.RecordType == "ACHR";
        var isAcre = obj.RecordType == "ACRE";

        if (!isAchr && !isAcre || !isLeveled) return null;

        var name = resolver?.GetDisplayName(obj.BaseFormId)
                   ?? GetReferenceEditorId(obj, resolver)
                   ?? obj.BaseEditorId
                   ?? resolver?.GetBestName(obj.BaseFormId)
                   ?? $"0x{obj.BaseFormId:X8}";
        var lvlPrefix = isAchr ? "NPC" : "Creature";
        return $"{lvlPrefix}: [Leveled] {name}";
    }

    /// <summary>Returns the reference's own EditorId, falling back to the resolver's EditorId for its FormID.</summary>
    public static string? GetReferenceEditorId(PlacedReference obj, FormIdResolver? resolver)
    {
        return !string.IsNullOrEmpty(obj.EditorId) ? obj.EditorId : resolver?.GetEditorId(obj.FormId);
    }

    /// <summary>
    ///     Returns the best display name for a placed reference, preferring marker name then EditorId then base record
    ///     name.
    /// </summary>
    public static string GetReferenceAwareName(PlacedReference obj, FormIdResolver? resolver)
    {
        if (obj.IsMapMarker && !string.IsNullOrEmpty(obj.MarkerName))
        {
            return obj.MarkerName;
        }

        return GetReferenceEditorId(obj, resolver)
               ?? resolver?.GetDisplayName(obj.FormId)
               ?? resolver?.GetDisplayName(obj.BaseFormId)
               ?? obj.BaseEditorId
               ?? resolver?.GetBestName(obj.BaseFormId)
               ?? $"0x{obj.BaseFormId:X8}";
    }

    // -- Private helpers --

    private static void AddBaseIdentity(
        List<EsmPropertyEntry> properties, PlacedReference obj, FormIdResolver? resolver)
    {
        properties.Add(new EsmPropertyEntry
        {
            Name = "Base Form ID",
            Value = $"0x{obj.BaseFormId:X8}",
            Category = "Identity",
            LinkedFormId = obj.BaseFormId
        });
        var baseEditorId = obj.BaseEditorId ?? resolver?.GetEditorId(obj.BaseFormId);
        if (!string.IsNullOrEmpty(baseEditorId))
        {
            properties.Add(new EsmPropertyEntry
            {
                Name = "Base Editor ID",
                Value = baseEditorId,
                Category = "Identity"
            });
        }

        var baseFullName = resolver?.GetDisplayName(obj.BaseFormId);
        if (!string.IsNullOrEmpty(baseFullName))
        {
            properties.Add(new EsmPropertyEntry
            {
                Name = "Base Name",
                Value = baseFullName,
                Category = "Identity"
            });
        }

        properties.Add(new EsmPropertyEntry
        {
            Name = "Record Type",
            Value = obj.RecordType,
            Category = "Identity"
        });
    }

    private static void AddFormIdProperty(
        List<EsmPropertyEntry> properties, string name, uint? formId, string category)
    {
        if (formId is > 0)
        {
            properties.Add(new EsmPropertyEntry
            {
                Name = name,
                Value = $"0x{formId.Value:X8}",
                Category = category,
                LinkedFormId = formId.Value
            });
        }
    }

    private static void AddSpawnInfo(
        List<EsmPropertyEntry> properties,
        PlacedReference obj,
        WorldViewData? worldViewData,
        FormIdResolver? resolver)
    {
        var spawnIndex = worldViewData?.SpawnIndex;
        if (spawnIndex == null) return;

        var isLeveled = spawnIndex.LeveledListTypes.ContainsKey(obj.BaseFormId);
        var isAchr = obj.RecordType == "ACHR";
        var isAcre = obj.RecordType == "ACRE";

        if (!isAchr && !isAcre) return;

        // Resolve actors from leveled list or direct placement
        var actorFormIds = new List<uint>();
        if (isLeveled && spawnIndex.LeveledListEntries.TryGetValue(obj.BaseFormId, out var resolved))
        {
            actorFormIds.AddRange(resolved);

            // Show possible spawns
            var label = isAchr ? "Possible NPCs" : "Possible Creatures";
            var distinct = resolved.Distinct().ToList();
            var names = distinct.Select(fid =>
            {
                var n = resolver?.GetBestName(fid);
                return n ?? $"0x{fid:X8}";
            }).ToList();

            properties.Add(new EsmPropertyEntry
            {
                Name = label,
                Value = $"{distinct.Count} entries",
                Category = "Spawn Info",
                IsExpandable = true,
                SubItems = distinct.Select((fid, i) => new EsmPropertyEntry
                {
                    Name = names[i],
                    Value = $"0x{fid:X8}",
                    Col1 = names[i],
                    Col3 = $"0x{fid:X8}",
                    LinkedFormId = fid
                }).ToList()
            });
        }
        else
        {
            // Direct placement - the actor is the base form
            actorFormIds.Add(obj.BaseFormId);
        }

        // Collect AI package cells and refs from all resolved actors
        var packageCells = new List<uint>();
        var packageRefs = new List<PackageRefLocation>();
        foreach (var actorFid in actorFormIds.Distinct())
        {
            if (spawnIndex.ActorToPackageCells.TryGetValue(actorFid, out var cells))
            {
                packageCells.AddRange(cells);
            }

            if (spawnIndex.ActorToPackageRefs.TryGetValue(actorFid, out var refs))
            {
                packageRefs.AddRange(refs);
            }
        }

        // Show AI package cells
        if (packageCells.Count > 0)
        {
            var distinctCells = packageCells.Distinct().ToList();
            properties.Add(new EsmPropertyEntry
            {
                Name = "AI Package Cells",
                Value = $"{distinctCells.Count} cells",
                Category = "Spawn Info",
                IsExpandable = true,
                SubItems = distinctCells.Select(cellFid =>
                {
                    var cellName = resolver?.GetBestName(cellFid) ?? $"0x{cellFid:X8}";
                    return new EsmPropertyEntry
                    {
                        Name = cellName,
                        Value = $"0x{cellFid:X8}",
                        Col1 = cellName,
                        Col3 = $"0x{cellFid:X8}",
                        CellNavigationFormId = cellFid
                    };
                }).ToList()
            });
        }

        // Show AI package refs
        if (packageRefs.Count > 0)
        {
            var distinctRefs = packageRefs.DistinctBy(r => r.RefFormId).ToList();
            properties.Add(new EsmPropertyEntry
            {
                Name = "AI Package Refs",
                Value = $"{distinctRefs.Count} locations",
                Category = "Spawn Info",
                IsExpandable = true,
                SubItems = distinctRefs.Select(r =>
                {
                    var refName = resolver?.GetBestName(r.RefFormId) ?? $"0x{r.RefFormId:X8}";
                    var radiusStr = r.Radius > 0 ? $" (radius: {r.Radius})" : "";
                    return new EsmPropertyEntry
                    {
                        Name = refName,
                        Value = $"0x{r.RefFormId:X8}{radiusStr}",
                        Col1 = refName,
                        Col3 = $"0x{r.RefFormId:X8}{radiusStr}",
                        LinkedFormId = r.RefFormId
                    };
                }).ToList()
            });
        }
    }

    private static void AddUsageInfo(
        List<EsmPropertyEntry> properties,
        PlacedReference obj,
        FormUsageIndex? usageIndex,
        FormIdResolver? resolver)
    {
        if (usageIndex == null)
        {
            return;
        }

        var usages = usageIndex.GetUsages(obj.FormId);
        if (usages.Count == 0)
        {
            return;
        }

        properties.Add(new EsmPropertyEntry
        {
            Name = $"Used By ({usages.Count})",
            Value = "",
            Category = "References",
            IsExpandable = true,
            SubItems = usages
                .OrderBy(u => resolver?.GetBestNameWithRefChain(u.SourceFormId) ?? "", StringComparer.OrdinalIgnoreCase)
                .ThenBy(u => u.Context, StringComparer.OrdinalIgnoreCase)
                .Select(u => new EsmPropertyEntry
                {
                    Name = resolver?.GetBestNameWithRefChain(u.SourceFormId) ?? $"0x{u.SourceFormId:X8}",
                    Value = $"{u.Context} [{u.SourceKind}] 0x{u.SourceFormId:X8}",
                    LinkedFormId = u.SourceFormId
                })
                .ToList()
        });
    }
}
