using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Tactics;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     Synthesizes records for Fallout Tactics: one <c>TMIS</c> per mission the install mounts, one <c>TTRG</c> per
///     trigger of each (<see cref="TacticsTriggerRecords" />), and one template record per <c>.ent</c> and
///     <c>.chr</c> file (<see cref="TacticsTemplateRecords" />: <c>TACR</c>, <c>TCHR</c>, <c>TENT</c>).
///     Original RE 2026-09-08 (<see cref="TacticsMissionWorld" />) and 2026-11-30 (TAC-RECORDS-2); every Tactics
///     reference is GPL, so nothing is ported.
///     <para>
///         ⚑ The population is what the LAYERED mount sees, not the file count: 128 shipped
///         missions (103 archived + 25 loose) collapse to <b>116 distinct paths</b>, because the
///         12 loose campaign missions under <c>core/campaigns/missions/core</c> shadow their
///         archived copies — the 1.27 patch's overrides — exactly as the game resolves them.
///         A census that walks archives and the loose tree separately says 128; this says 116.
///         The templates likewise: 1,644 files (1,498 archived <c>.ent</c>, 39 <c>.chr</c>, 107 loose <c>.ent</c>)
///         are 1,537 paths, the 107 loose copies winning.
///     </para>
///     <para>
///         FormIDs are keyed by the install's own names (<see cref="TacticsRecordIds" />) so a <c>diff</c> between
///         two installs compares like with like; a collision steps to the next free id and the record names the key it
///         met (retail: 116 missions, 1,537 templates, 1,331 triggers, 0 collisions).
///     </para>
///     <para>
///         ⚠ Each file's records are DRAFTED while the file is read and given their ids at the end
///         (<see cref="TacticsRecordIds.Stamp" />): a draft keeps copies only (strings, numbers, raw bytes copied out),
///         so a mission's inflated world, and the property slices that point into it, go once its mission and trigger
///         drafts are made. Holding the worlds until the ids were known kept all of them at once: 207.8 MB inflated
///         over the 116 mounted missions on Steam, 8.2 MB the largest (mission23; TAC-RECORDS-2 tools/m12_fix_pass.py).
///     </para>
///     <para>
///         A mission names the templates its entities were made from: <c>TemplateNNN</c> holds each distinct
///         <c>EntPath</c> its entities carry, as stored, and <c>TemplateNNNEntities</c> how many entities carry it
///         (<see cref="TacticsWorldEntity.TemplatePath" />); the record panel links the ones the mount holds.
///     </para>
///     <para>
///         ⚠ A file that does not read contributes nothing, as before: the source degrades silently.
///     </para>
/// </summary>
internal static class TacticsRecordSource
{
    /// <summary>Domain byte for the mission records — the Tactics block starts after the Fallout families' 0x50..0x57.</summary>
    public const byte MissionDomain = TacticsRecordIds.MissionDomain;

    /// <summary>Record type for one mission.</summary>
    public const string MissionRecordType = "TMIS";

    /// <summary>The prefix of a mission's template fields (<c>Template001</c>, <c>Template001Entities</c>).</summary>
    public const string TemplateFieldPrefix = "Template";

    /// <summary>The suffix of a mission's template count fields.</summary>
    public const string TemplateCountSuffix = "Entities";

    /// <summary>Reads every mission and template the install mounts and appends their records.</summary>
    public static void Populate(string installRoot, RecordCollection records, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(installRoot);
        ArgumentNullException.ThrowIfNull(records);

        using var files = GameFileSystem.OpenGameRoot(GameProfiles.For(BethesdaGame.FalloutTactics), installRoot);
        Populate(files, records, cancellationToken);
    }

    /// <summary>Reads every mission and template a mounted install exposes and appends their records.</summary>
    public static void Populate(IGameFileSystem files, RecordCollection records, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(records);

        var seen = new HashSet<string>(VfsPath.Comparer);
        var missions =
            new List<(string Path, GenericEsmRecord Draft, List<(string Key, GenericEsmRecord Draft)> Triggers)>();
        var templates = new List<(string Path, GenericEsmRecord Draft)>();
        foreach (var entry in files.EnumerateFiles().OrderBy(e => e.Path, StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = VfsPath.Normalize(entry.Path);
            var isMission = path.EndsWith(".mis", StringComparison.OrdinalIgnoreCase);
            if ((!isMission && !TacticsTemplateRecords.IsTemplatePath(path)) || !seen.Add(path))
            {
                continue;
            }

            var bytes = files.TryReadAllBytes(entry.Path);
            if (bytes is null)
            {
                continue;
            }

            if (isMission)
            {
                if (TacticsMissionFile.TryParse(bytes, Path.GetFileName(path), out var mission, out _)
                    && TacticsMissionWorld.TryParse(mission, out var world, out _))
                {
                    missions.Add((path, Draft(path, mission, world),
                        TacticsTriggerRecords.Drafts(path, world.Triggers)));
                }
            }
            else if (TacticsPropertyBag.TryParse(bytes, Path.GetFileName(path), out var bag, out _))
            {
                var layers = TacticsTemplateRecords.LayersOf(files, entry);
                templates.Add((path, TacticsTemplateRecords.Draft(path, bag, layers)));
            }
        }

        var missionIds = TacticsRecordIds.Assign(MissionDomain, missions.Select(m => m.Path));
        foreach (var (path, draft, _) in missions)
        {
            records.GenericRecords.Add(TacticsRecordIds.Stamp(draft, path, missionIds));
        }

        var triggerIds = TacticsRecordIds.Assign(TacticsRecordIds.TriggerDomain,
            missions.SelectMany(m => m.Triggers.Select(t => t.Key)));
        foreach (var (path, _, triggers) in missions)
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var (key, draft) in triggers)
            {
                records.GenericRecords.Add(TacticsTriggerRecords.Stamp(draft, key, missionIds.Ids[path], triggerIds));
            }
        }

        var templateIds = TacticsRecordIds.Assign(TacticsRecordIds.TemplateDomain, templates.Select(t => t.Path));
        foreach (var (path, draft) in templates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            records.GenericRecords.Add(TacticsRecordIds.Stamp(draft, path, templateIds));
        }
    }

    /// <summary>
    ///     The record of one mission without its FormID (<see cref="TacticsRecordIds.Stamp" /> gives it one, and the
    ///     key its path stepped past last, when it did): every value a copy, nothing pointing into the world.
    /// </summary>
    /// <param name="path">The mission's mounted path.</param>
    /// <param name="mission">The container.</param>
    /// <param name="world">The world.</param>
    /// <returns>The draft.</returns>
    public static GenericEsmRecord Draft(string path, TacticsMissionFile mission, TacticsMissionWorld world)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(mission);
        ArgumentNullException.ThrowIfNull(world);

        var normalized = VfsPath.Normalize(path);
        var placed = world.PlacedEntities.ToList();
        var tileTypes = world.Instances
            .GroupBy(i => world.TileHeaders[i.TileIndex].Type)
            .ToDictionary(g => g.Key, g => g.Count());

        var fields = new Dictionary<string, object?>
        {
            ["Path"] = normalized,
            ["Version"] = mission.Version,
            ["WorldVersion"] = world.HeaderVersion,
            ["Teams"] = string.Join(", ", world.Teams),
            ["TeamIds"] = string.Join(",", world.TeamIds),
            ["Squad"] = string.Join(", ", world.Squads),
            ["SpeechFile"] = world.SpeechFile,
            ["HasMinimap"] = world.HasMinimap,
            ["Regions"] = $"{world.RegionsX}x{world.RegionsZ}",
            ["RegionOrigin"] = $"{world.RegionOriginX},{world.RegionOriginZ}",
            ["Bounds"] = string.Join(",", world.Bounds),
            ["Extents"] = string.Join(",", world.Extents),
            ["TileTable"] = world.TilePaths.Count - 1,
            ["TileInstances"] = world.Instances.Count,
            ["FloorTiles"] = tileTypes.GetValueOrDefault(TacticsTileType.Floor),
            ["WallTiles"] = tileTypes.GetValueOrDefault(TacticsTileType.Wall),
            ["ObjectTiles"] = tileTypes.GetValueOrDefault(TacticsTileType.Object),
            ["StairTiles"] = tileTypes.GetValueOrDefault(TacticsTileType.Stair),
            ["RoofTiles"] = tileTypes.GetValueOrDefault(TacticsTileType.Roof),
            ["EntityClasses"] = world.EntityClasses.Count,
            ["Entities"] = world.Entities.Count,
            ["EntitySlots"] = world.EntitySlotCapacity,
            ["PlacedEntities"] = placed.Count,
            ["Actors"] = placed.Count(e => e.ClassName == "Actor"),
            ["Lights"] = placed.Count(e => e.ClassName == "Light"),
            ["WayPoints"] = placed.Count(e => e.ClassName == "WayPoint"),
            ["SpawnPoints"] = placed.Count(e => e.ClassName == "SpawnPoint"),
            ["Zones"] = string.Join(", ", world.Zones.Select(z => z.Name)),
            ["Players"] = world.Players.Count,
            ["Triggers"] = world.Triggers.Count,
            ["Variables"] = world.VariableNames.Count,
            ["Objectives"] = world.Objectives.Count,
            ["SpeechNodes"] = world.SpeechNodeCount,
            ["AmbientSounds"] = world.AmbientSounds.Count
        };
        AppendTemplates(fields, world);
        return new GenericEsmRecord
        {
            RecordType = MissionRecordType,
            EditorId = ClassicRecordNaming.ToEditorId(Path.GetFileNameWithoutExtension(normalized)),
            FullName = ClassicRecordNaming.Summarize(normalized),
            Fields = fields
        };
    }

    /// <summary>The key of a mission's <paramref name="number" />th template field (<c>Template007</c>).</summary>
    /// <param name="number">From 1.</param>
    /// <returns>The key.</returns>
    public static string TemplateField(int number)
    {
        return TemplateFieldPrefix + number.ToString("D3", CultureInfo.InvariantCulture);
    }

    /// <summary>
    ///     The distinct <c>EntPath</c> values of the world's entities, in ordinal order ignoring case and separators,
    ///     each as first stored, with how many entities carry it.
    /// </summary>
    private static void AppendTemplates(Dictionary<string, object?> fields, TacticsMissionWorld world)
    {
        var counts = new Dictionary<string, (string Stored, int Count)>(VfsPath.Comparer);
        foreach (var entity in world.Entities)
        {
            if (entity.TemplatePath is not { Length: > 0 } stored)
            {
                continue;
            }

            var key = VfsPath.Normalize(stored);
            counts[key] = counts.TryGetValue(key, out var known) ? (known.Stored, known.Count + 1) : (stored, 1);
        }

        var number = 0;
        foreach (var (_, (stored, count)) in counts.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase))
        {
            number++;
            var key = TemplateField(number);
            fields[key] = stored;
            fields[key + TemplateCountSuffix] = count;
        }
    }
}
