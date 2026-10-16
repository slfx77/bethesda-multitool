using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Arena;

namespace BethesdaMultitool.Core.Modeling.Scene.Arena;

/// <summary>
///     The markers of a MIF map (cut-2 SCENE-3D plan, slice S5): every placement the game reads from the map and never
///     draws, with its voxel and its document position, for the markers row (<see cref="ArenaSceneNativeState.MarkersKind" />)
///     until Shared's SceneMarker (SA-L2) exists.
/// </summary>
/// <remarks>
///     <para>
///         Kinds, in the order they are listed: <c>start</c> (each set MHDR start point, in A.EXE's position units: x is the
///         west axis and the second word the south axis, z; the loader puts them into the player's position on the map's
///         starting level, 0000:E8C9), <c>lock</c> (LOCK: voxel and lock level), <c>trigger</c> (TRIG: voxel, the @TEXT and
///         @SOUND ids, and what the level's .INF holds under them), <c>target</c> (TARG: voxel), <c>door</c> (MAP1 high
///         nibble 0xB), and the transitions <c>levelUp</c>, <c>levelDown</c> and <c>menu</c>: a MAP1 wall whose wall id,
///         its low six bits (<c>map1 &amp; 0x3F</c>), equals the .INF's 1-based *LEVELDOWN id (the slot plus 1), else its
///         *LEVELUP id, else one of its *MENU ids (<see cref="TransitionRule" />), the order and the id ACD.EXE's automap
///         colors a wall by (0000:3825, read and emulated 2026-10-14; the scan is <see cref="ArenaLevelMarkers" />'s). A
///         transition's <c>textureId</c> is the 0-based slot, the wall id minus 1. ⚠ Open (O3): how the game acts on a menu
///         wall whose low byte is 0x40 or more was not read; the row lists such a wall as the automap draws it. The former
///         reading, the high byte minus 1 (OpenTESArena's MapGeneration), misses the 18 menu walls of BLANK.MIF level 0
///         whose low byte is 0x40 or more.
///     </para>
///     <para>
///         Coordinates: LOCK, TRIG and TARG store (x, y) bytes read as (column, row), the MIF plane order. Measured
///         2026-10-07 over the 726 retail levels: 345 of the 512 locks sit on a door voxel read so and 17 transposed; 1,319
///         of the 1,436 triggers sit on an open voxel read so and 802 transposed. A voxel marker's document position is the
///         voxel's floor center (<see cref="ArenaSceneUnits.VoxelCenter" />), a start point's its exact position
///         (<see cref="ArenaSceneUnits.FromNative" />, on the floor: MHDR holds no height). A voxel outside the map keeps
///         its stored coordinates and no position.
///     </para>
/// </remarks>
internal static class ArenaSceneMarkers
{
    /// <summary>The coordinate note the markers row carries.</summary>
    public const string Note =
        "column 0 is the east edge and row 0 the north edge; LOCK, TRIG and TARG (x, y) are (column, row) (345 of 512 " +
        "retail locks on a door voxel so read, 17 transposed); documentPosition is native units in the document frame " +
        "(+X east, +Y up, +Z south): a voxel marker at its floor center, a start point at its stored position on the floor";

    /// <summary>The transition rule the markers row carries (see the type remarks).</summary>
    public const string TransitionRule =
        "a MAP1 wall (high byte equal to low byte) whose wall id, map1 & 0x3F, equals the .INF's 1-based *LEVELDOWN id " +
        "(slot + 1), else its *LEVELUP id, else one of its *MENU ids; read from ACD.EXE's automap at 0000:3825; how the " +
        "game acts on a menu wall whose low byte is 0x40 or more (open item O3) was not read";

    /// <summary>The marker kinds, in listing order.</summary>
    public static IReadOnlyList<string> Kinds { get; } =
        ["start", "lock", "trigger", "target", "door", "levelUp", "levelDown", "menu"];

    /// <summary>Lists every marker of a map (see the type remarks).</summary>
    /// <param name="map">The parsed map.</param>
    /// <param name="levels">What the scene built for each level.</param>
    /// <param name="cancellationToken">Cancels between levels.</param>
    /// <returns>The marker rows and their count per kind.</returns>
    public static (JsonArray Rows, IReadOnlyDictionary<string, int> Counts) Build(ArenaMifFile map,
        IReadOnlyList<ArenaSceneLevelResult> levels, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(levels);
        var rows = new JsonArray();
        var counts = Kinds.ToDictionary(static kind => kind, static _ => 0, StringComparer.Ordinal);
        var width = map.Width;
        for (var slot = 0; slot < map.StartPoints.Count; slot++)
        {
            var start = map.StartPoints[slot];
            if (start.IsUnset)
            {
                continue;
            }

            Add(rows, counts, "start", map.StartingLevelIndex, start.X >> 7, start.Y >> 7, map,
                ArenaSceneUnits.FromNative(width, start.X, 0, start.Y), new JsonObject
                {
                    ["slot"] = slot,
                    ["x"] = start.X,
                    ["z"] = start.Y
                });
        }

        foreach (var result in levels)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var level = result.Level;
            if (level.MifLevel is not { } mif)
            {
                continue;
            }

            foreach (var entry in mif.Locks)
            {
                Add(rows, counts, "lock", level.Index, entry.X, entry.Y, map, null,
                    new JsonObject { ["lockLevel"] = entry.LockLevel });
            }

            foreach (var entry in mif.Triggers)
            {
                Add(rows, counts, "trigger", level.Index, entry.X, entry.Y, map, null,
                    Trigger(entry, result.Inf.Inf));
            }

            foreach (var entry in mif.Targets)
            {
                Add(rows, counts, "target", level.Index, entry.X, entry.Y, map, null, null);
            }

            Voxels(rows, counts, result, map, cancellationToken);
        }

        return (rows, counts);
    }

    /// <summary>
    ///     The doors and transitions of one level's MAP1 plane, row by row: the scan the world viewer's map markers share
    ///     (<see cref="ArenaLevelMarkers.Transitions" />).
    /// </summary>
    private static void Voxels(JsonArray rows, Dictionary<string, int> counts, ArenaSceneLevelResult result,
        ArenaMifFile map, CancellationToken cancellationToken)
    {
        foreach (var marker in ArenaLevelMarkers.Transitions(result.Level.Planes, result.Inf.Textures,
                     cancellationToken))
        {
            var fields = new JsonObject { ["voxel"] = marker.Voxel, ["textureId"] = marker.TextureId };
            if (marker.Kind == ArenaVoxelMarkerKind.Menu)
            {
                fields["menuId"] = marker.Index;
            }

            Add(rows, counts, KindName(marker.Kind), result.Level.Index, marker.Column, marker.Row, map, null, fields);
        }
    }

    /// <summary>The row kind of a voxel marker (<see cref="Kinds" />).</summary>
    private static string KindName(ArenaVoxelMarkerKind kind)
    {
        return kind switch
        {
            ArenaVoxelMarkerKind.Door => "door",
            ArenaVoxelMarkerKind.LevelUp => "levelUp",
            ArenaVoxelMarkerKind.LevelDown => "levelDown",
            ArenaVoxelMarkerKind.Menu => "menu",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "A flat is listed in the flats row.")
        };
    }

    /// <summary>A trigger's ids and what the level's .INF holds under them.</summary>
    private static JsonObject Trigger(ArenaMifTrigger trigger, ArenaInfFile? inf)
    {
        var text = trigger.HasText ? inf?.Texts.FirstOrDefault(entry => entry.Id == trigger.TextIndex) : null;
        var sound = trigger.HasSound && inf is not null
            ? inf.Sounds.Where(entry => entry.Id == trigger.SoundIndex).Select(static entry => entry.FileName)
                .FirstOrDefault()
            : null;
        return new JsonObject
        {
            ["textIndex"] = trigger.TextIndex,
            ["soundIndex"] = trigger.SoundIndex,
            ["text"] = text is null
                ? null
                : new JsonObject
                {
                    ["hasText"] = text.Text is not null,
                    ["displayedOnce"] = text.DisplayedOnce,
                    ["keyId"] = text.KeyId,
                    ["hasRiddle"] = text.Riddle is not null
                },
            ["sound"] = sound
        };
    }

    private static void Add(JsonArray rows, Dictionary<string, int> counts, string kind, int level, int column,
        int row, ArenaMifFile map, Vector3? position, JsonObject? fields)
    {
        var inGrid = column >= 0 && row >= 0 && column < map.Width && row < map.Depth;
        var at = position;
        if (at is null && inGrid)
        {
            at = ArenaSceneUnits.VoxelCenter(map.Width, column, row);
        }

        var marker = new JsonObject
        {
            ["level"] = level,
            ["kind"] = kind,
            ["column"] = column,
            ["row"] = row,
            ["inGrid"] = inGrid,
            ["documentPosition"] = at is { } point ? new JsonArray(point.X, point.Y, point.Z) : null
        };
        if (fields is not null)
        {
            foreach (var (key, value) in fields.ToArray())
            {
                fields.Remove(key);
                marker[key] = value;
            }
        }

        rows.Add((JsonNode)marker);
        counts[kind]++;
    }
}
