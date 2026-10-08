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
///         nibble 0xB), and the transitions <c>levelUp</c>, <c>levelDown</c> and <c>menu</c> (a MAP1 wall whose texture id
///         is the .INF's *LEVELUP or *LEVELDOWN slot, or a *MENU slot, the reference's reading).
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

    /// <summary>The transition rule the markers row carries.</summary>
    public const string TransitionRule =
        "a MAP1 wall (high byte equal to low byte) whose texture id, the high byte minus 1 before any wrap, is the " +
        ".INF's *LEVELUP or *LEVELDOWN slot, or a slot a *MENU directive names (OpenTESArena's MapGeneration reading, " +
        "Assumed)";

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

    /// <summary>The doors and transitions of one level's MAP1 plane, row by row.</summary>
    private static void Voxels(JsonArray rows, Dictionary<string, int> counts, ArenaSceneLevelResult result,
        ArenaMifFile map, CancellationToken cancellationToken)
    {
        var planes = result.Level.Planes;
        var textures = result.Inf.Textures;
        for (var row = 0; row < planes.Depth; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var column = 0; column < planes.Width; column++)
            {
                var voxel = ArenaLevelPlanes.At(planes.Map1, planes.Width, planes.Depth, column, row);
                var kind = ArenaSceneAssembler.Classify(voxel);
                if (kind == ArenaVoxelKind.Door)
                {
                    Add(rows, counts, "door", result.Level.Index, column, row, map, null, new JsonObject
                    {
                        ["voxel"] = voxel,
                        ["textureId"] = (voxel & 0x003F) - 1
                    });
                    continue;
                }

                if (kind != ArenaVoxelKind.Wall)
                {
                    continue;
                }

                var textureId = ((voxel & 0x7F00) >> 8) - 1;
                if (textures.LevelUpIndex == textureId)
                {
                    Add(rows, counts, "levelUp", result.Level.Index, column, row, map, null,
                        new JsonObject { ["voxel"] = voxel, ["textureId"] = textureId });
                }
                else if (textures.LevelDownIndex == textureId)
                {
                    Add(rows, counts, "levelDown", result.Level.Index, column, row, map, null,
                        new JsonObject { ["voxel"] = voxel, ["textureId"] = textureId });
                }
                else if (MenuId(textures, textureId) is { } menu)
                {
                    Add(rows, counts, "menu", result.Level.Index, column, row, map, null,
                        new JsonObject { ["voxel"] = voxel, ["textureId"] = textureId, ["menuId"] = menu });
                }
            }
        }
    }

    /// <summary>The *MENU id whose slot is <paramref name="textureId" />, or null.</summary>
    private static int? MenuId(ArenaInfVoxelTextures textures, int textureId)
    {
        for (var id = 0; id < ArenaInfVoxelTextures.DirectiveTableSize; id++)
        {
            if (textures.Menu(id) == textureId)
            {
                return id;
            }
        }

        return null;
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
