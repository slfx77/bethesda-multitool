using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Redguard;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     Synthesizes Redguard's map records from <c>maps\*.RGM</c>: one <c>RMAP</c> per map
///     database and one <c>ROBJ</c> per script object inside it. A map's identity is its file
///     stem — WORLD.INI can register a map several times (ISLAND three times) or not at all
///     (HIDEOUT), so the world index cannot be the key — hashed through <see cref="ClassicNameHash" />;
///     an object's is that plus its position in the map's own object table, which IS stable
///     (RAHD order is the script compile order and the first 24 slots are fixed engine objects).
///     <para>
///         Placements are folded into the object that owns them rather than emitted as a third
///         family: every MPOB name is an object label, so a 3,147-record placement family would
///         only restate the object list with coordinates.
///     </para>
/// </summary>
internal static class RedguardMapRecordSource
{
    /// <summary>Domain byte for <c>RMAP</c> records; the index is the 24-bit name hash of the map stem.</summary>
    public const byte MapDomain = 0x31;

    /// <summary>Domain byte for <c>ROBJ</c> records; the index is a 15-bit map hash above a 9-bit object index.</summary>
    public const byte ObjectDomain = 0x32;

    public const string MapRecordType = "RMAP";
    public const string ObjectRecordType = "ROBJ";

    /// <summary>The <c>ROBJ</c> field of the object's script as text (<see cref="RedguardScriptListing" />).</summary>
    public const string ScriptField = "Listing";

    private const int MapHashBits = 24;
    private const int ObjectMapHashBits = 15;
    private const int ObjectIndexBits = 9;

    /// <summary>
    ///     The FormID of a map's <c>RMAP</c> record: the 24-bit name hash of its stem in <see cref="MapDomain" />. The
    ///     Redguard world viewer names it beside each map, so the record is found from the map.
    /// </summary>
    /// <param name="stem">The map's file stem (the hash ignores case).</param>
    /// <returns>The FormID.</returns>
    public static uint MapFormId(string stem)
    {
        ArgumentNullException.ThrowIfNull(stem);
        return ClassicFormIdScheme.Compose(MapDomain, ClassicNameHash.Of(stem, MapHashBits));
    }

    /// <summary>Reads every <c>maps\*.RGM</c> under <paramref name="dataRoot" /> and appends its records.</summary>
    public static void Populate(string dataRoot, RecordCollection records,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dataRoot);
        ArgumentNullException.ThrowIfNull(records);
        if (!Directory.Exists(Path.Combine(dataRoot, "maps"))) return;

        var registry = File.Exists(Path.Combine(dataRoot, RedguardWorldIni.FileName))
            ? RedguardWorldIni.Load(dataRoot)
            : null;
        var scriptNames = RedguardScriptNames.Load(dataRoot);

        var seen = new Dictionary<uint, string>();
        foreach (var (stem, map) in ReadMaps(dataRoot, cancellationToken))
        {
            var robSegments = LoadRobSegments(dataRoot, stem);

            foreach (var record in Build(stem, map, registry, robSegments, scriptNames))
            {
                if (!seen.TryAdd(record.FormId, record.EditorId ?? stem))
                {
                    throw new InvalidDataException(
                        $"Redguard map records: '{record.EditorId}' hashes to the same FormID as '{seen[record.FormId]}' (0x{record.FormId:X8}); the name hash needs widening.");
                }

                records.GenericRecords.Add(record);
            }
        }
    }

    /// <summary>Reads only placed actor records. The selected tile opens its own mesh archive later.</summary>
    internal static IEnumerable<GenericEsmRecord> ReadPlacedActors(string dataRoot, CancellationToken token)
    {
        foreach (var (stem, map) in ReadMaps(dataRoot, token))
        {
            foreach (var actor in BuildCore(stem, map, null, null, null, actorsOnly: true))
            {
                token.ThrowIfCancellationRequested();
                yield return actor;
            }
        }
    }

    private static IEnumerable<(string Stem, RedguardRgmFile Map)> ReadMaps(string dataRoot, CancellationToken token)
    {
        var directory = Path.Combine(dataRoot, "maps");
        if (!Directory.Exists(directory)) yield break;
        foreach (var path in Directory.EnumerateFiles(directory)
                     .Where(path => Path.GetExtension(path).Equals(".rgm", StringComparison.OrdinalIgnoreCase))
                     .Order(StringComparer.OrdinalIgnoreCase))
        {
            token.ThrowIfCancellationRequested();
            var map = RedguardRgmFile.Parse(File.ReadAllBytes(path), Path.GetFileName(path));
            yield return (Path.GetFileNameWithoutExtension(path).ToUpperInvariant(), map);
        }
    }

    /// <summary>
    ///     The records for one parsed map: its <c>RMAP</c> first, then an <c>ROBJ</c> per object, with its script as
    ///     text when <paramref name="scriptNames" /> says what the scripts' numbers stand for.
    /// </summary>
    public static IEnumerable<GenericEsmRecord> Build(
        string stem, RedguardRgmFile map, RedguardWorldIni? registry, IReadOnlySet<string>? robSegments,
        RedguardScriptNames? scriptNames = null)
    {
        ArgumentNullException.ThrowIfNull(stem);
        ArgumentNullException.ThrowIfNull(map);
        return BuildCore(stem, map, registry, robSegments, scriptNames);
    }

    private static IEnumerable<GenericEsmRecord> BuildCore(
        string stem, RedguardRgmFile map, RedguardWorldIni? registry, IReadOnlySet<string>? robSegments,
        RedguardScriptNames? scriptNames, bool actorsOnly = false)
    {
        var placementsByObject = map.Placements
            .GroupBy(p => p.ObjectName, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

        if (!actorsOnly) yield return BuildMapRecord(stem, map, registry, robSegments);

        foreach (var obj in map.Objects)
        {
            placementsByObject.TryGetValue(obj.Label, out var placements);
            var actor = obj.AnimationMeshCount > 0 && placements is { Count: > 0 }
                ? placements.Select(map.Animations.ActorFor).FirstOrDefault(placed => placed?.Index == obj.Index)
                : null;
            if (!actorsOnly || actor is not null)
                yield return BuildObjectRecord(stem, map, obj, placements ?? [], robSegments, actor, scriptNames);
        }
    }

    private static GenericEsmRecord BuildMapRecord(string stem, RedguardRgmFile map, RedguardWorldIni? registry,
        IReadOnlySet<string>? robSegments)
    {
        var worlds = registry?.Worlds
            .Where(w => w.MapPath is { } mapPath &&
                        Path.GetFileNameWithoutExtension(mapPath).Equals(stem, StringComparison.OrdinalIgnoreCase))
            .Select(w => w.Index)
            .ToList() ?? [];

        var entries = map.Placements.Where(p => p.IsEntryOrExit).Select(p => p.ObjectName).ToList();
        var placedMeshes = map.Placements.Where(p => p.HasMesh).Select(p => p.MeshStem)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var staticNames = map.StaticMeshes.Select(s => s.MeshName).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["File"] = $@"maps\{stem}.RGM",
            ["Worlds"] = worlds.Count == 0 ? "(unregistered)" : string.Join(", ", worlds),
            ["CompileWord"] = $"0x{map.CompileWord:X}",
            ["Objects"] = map.Objects.Count,
            ["MapObjects"] = map.Objects.Count - map.Objects.Count(o => o.IsFixed),
            ["Placements"] = map.Placements.Count,
            ["PlacementsWithMesh"] = map.Placements.Count(p => p.HasMesh),
            ["EntriesAndExits"] = entries.Count == 0 ? "(none)" : string.Join(", ", entries),
            ["StaticMeshes"] = map.StaticMeshes.Count,
            ["DistinctStaticMeshes"] = staticNames.Count,
            ["Lights"] = map.Lights.Count,
            ["Flats"] = map.Flats.Count,
            ["Markers"] = map.Markers.Count,
            ["MarkersUsed"] = map.Markers.Count(m => m.IsUsed),
            ["Ropes"] = map.Ropes.Count,
            ["MeshSizeRows"] = map.MeshSizes.Count,
            ["AnimationMeshes"] = map.AnimationMeshes.Count,
            ["NavigationMaps"] = map.NavigationMaps.Count,
            ["NavigationNodes"] = map.NavigationMaps.Sum(n => n.Nodes.Count),
            ["NavigationRoutes"] = map.NavigationMaps.Sum(n => n.Nodes.Sum(node => node.Routes.Count)),
            ["ScriptBytes"] = map.ChunkLength("RASC"),
            ["Strings"] = map.Strings.Count
        };

        if (robSegments is not null)
        {
            fields["RobArchive"] = $@"3dart\{stem}.ROB";
            fields["StaticMeshesInRob"] = map.StaticMeshes.Count(s => robSegments.Contains(s.MeshName));
            fields["PlacedMeshesInRob"] = placedMeshes.Count(robSegments.Contains);
        }

        AddBounds(fields, map);

        return new GenericEsmRecord
        {
            FormId = MapFormId(stem),
            RecordType = MapRecordType,
            EditorId = ClassicRecordNaming.ToEditorId(stem),
            FullName = null,
            Fields = fields
        };
    }

    /// <summary>The placed object's ROBJ record for a map stem and its native object index.</summary>
    internal static uint ObjectFormId(string stem, int objectIndex)
    {
        if ((uint)objectIndex >= 1 << ObjectIndexBits)
        {
            throw new InvalidDataException(
                $"{stem}: object index {objectIndex} exceeds the {1 << ObjectIndexBits}-slot FormID budget.");
        }
        var index = (ClassicNameHash.Of(stem, ObjectMapHashBits) << ObjectIndexBits) | (uint)objectIndex;
        return ClassicFormIdScheme.Compose(ObjectDomain, index);
    }

    private static GenericEsmRecord BuildObjectRecord(
        string stem, RedguardRgmFile map, RedguardRgmObject obj, List<RedguardRgmPlacement> placements,
        IReadOnlySet<string>? robSegments, RedguardRgmAnimatedObject? placedActor, RedguardScriptNames? scriptNames)
    {
        var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["Map"] = stem,
            ["Index"] = obj.Index,
            ["Label"] = obj.Label,
            ["IsFixed"] = obj.IsFixed,
            ["IsActor"] = obj.IsActor,
            ["Instances"] = obj.InstanceCount,
            ["ScriptVariables"] = obj.VariablesPerInstance,
            ["ScriptBytes"] = obj.ScriptLength,
            ["HookBytes"] = obj.HookLength,
            ["LocalVectors"] = obj.LocalVectorCount,
            ["AnimationMeshes"] = obj.AnimationMeshCount,
            ["Frames"] = obj.FrameCount,
            ["Placements"] = placements.Count
        };

        if (placedActor?.RestFrame is { } rest)
        {
            fields[RedguardActors.RestMeshField] = rest.Stem;
            fields[RedguardActors.RestFrameField] = rest.Frame;
        }
        else if (placedActor is not null)
        {
            fields[RedguardActors.UnavailableField] = placedActor.RestFrameReason ?? "No authored rest frame.";
        }

        if (placedActor is not null)
        {
            // The actor's RAGR groups, so that its tile can tell a person (one who speaks or draws a sword) apart.
            fields[RedguardActors.AnimationGroupsField] =
                RedguardActors.FormatGroupIds(placedActor.Groups.Select(static group => group.Id));
        }

        if (obj.ScriptName.Length > 0)
        {
            fields["ScriptName"] = obj.ScriptName;
        }

        if (obj.CharacterId != 0)
        {
            fields["CharacterId"] = obj.CharacterId;
        }

        if (obj.StringReferences.Count > 0)
        {
            fields["StringReferences"] = string.Join(", ", obj.StringReferences);
        }

        if (obj.CollisionSphereCount > 0)
        {
            fields["CollisionSpheres"] = obj.CollisionSphereCount;
        }

        var meshes = map.AnimationMeshes.Where(a => a.ObjectIndex == obj.Index).Select(a => Path.GetFileName(a.Path))
            .ToList();
        if (meshes.Count > 0)
        {
            fields["AnimationMeshFiles"] = string.Join(", ", meshes);
        }

        if (placements.Count > 0)
        {
            var first = placements[0];
            fields["PlacementType"] = first.Type;
            var (x, y, z) = first.Position.WorldUnits;
            fields["Position"] = $"{x}, {y}, {z}";
            if (first.HasMesh)
            {
                fields["Mesh"] = first.MeshStem;
                if (robSegments is not null)
                {
                    fields["MeshInRob"] = robSegments.Contains(first.MeshStem);
                }
            }

            if (first.Type == 6)
            {
                fields["WorldIndex"] = first.WorldIndex;
            }
        }

        if (scriptNames is not null && obj.ScriptLength != 0)
        {
            AddListing(fields, map, obj, scriptNames);
        }

        return new GenericEsmRecord
        {
            FormId = ObjectFormId(stem, obj.Index),
            RecordType = ObjectRecordType,
            EditorId = ClassicRecordNaming.ToEditorId(stem + "_" + obj.Label),
            FullName = obj.ScriptName.Length > 0 ? obj.ScriptName : null,
            Fields = fields
        };
    }

    /// <summary>The object's script as text, nothing for one that does nothing, or why it does not read.</summary>
    private static void AddListing(Dictionary<string, object?> fields, RedguardRgmFile map, RedguardRgmObject obj,
        RedguardScriptNames names)
    {
        try
        {
            var listing = RedguardScriptListing.Format(map.ScriptOf(obj).Span, obj.ScriptStart, obj.StringReferences,
                names);
            if (listing != RedguardScriptListing.Idle)
            {
                fields[ScriptField] = listing;
            }
        }
        catch (InvalidDataException error)
        {
            fields["ScriptProblem"] = error.Message;
        }
    }

    private static void AddBounds(Dictionary<string, object?> fields, RedguardRgmFile map)
    {
        var positions = map.Placements.Select(p => p.Position)
            .Concat(map.StaticMeshes.Select(s => s.Position))
            .ToList();
        if (positions.Count == 0)
        {
            return;
        }

        var min = (positions.Min(p => p.X), positions.Min(p => p.Y), positions.Min(p => p.Z));
        var max = (positions.Max(p => p.X), positions.Max(p => p.Y), positions.Max(p => p.Z));
        const int scale = RedguardRgmFile.UnitsPerWorldUnit;
        fields["BoundsMin"] = $"{min.Item1 / scale}, {min.Item2 / scale}, {min.Item3 / scale}";
        fields["BoundsMax"] = $"{max.Item1 / scale}, {max.Item2 / scale}, {max.Item3 / scale}";
    }

    /// <summary>The segment names of the map's own ROB, or null when the install has no such archive.</summary>
    private static HashSet<string>? LoadRobSegments(string dataRoot, string stem)
    {
        var path = Path.Combine(dataRoot, "3dart", stem + ".ROB");
        if (!File.Exists(path))
        {
            return null;
        }

        var archive = RedguardRobParser.Parse(path);
        return archive.Entries.Select(e => e.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }
}
