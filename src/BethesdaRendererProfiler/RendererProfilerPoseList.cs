using System.Numerics;
using System.Text.Json;
using BethesdaMultitool.Core.Games;

namespace BethesdaRendererProfiler;

/// <summary>A pose of the list that this launch does not take, with the reason.</summary>
/// <param name="PoseId">The pose's id.</param>
/// <param name="Reason">Why the launch leaves it out.</param>
internal sealed record RendererProfilerSkippedPose(string PoseId, string Reason);

/// <summary>The scenario plan read from a pose list for one game, and the poses it leaves to other launches.</summary>
/// <param name="Plan">Every exterior capture of the game in one worldspace, in list order.</param>
/// <param name="Skipped">The game's poses outside the plan.</param>
internal sealed record RendererProfilerPoseListPlan(
    RendererProfilerScenarioPlan Plan,
    IReadOnlyList<RendererProfilerSkippedPose> Skipped);

/// <summary>
///     Reads the gate A pose list (renderer design v3, R0 instrument 2; the checked-in fixture
///     <c>src/BethesdaRendererProfiler/Fixtures/gate-a-poses.json</c>) as one scenario plan per game, so one launch
///     takes every exterior picture of that game's list through the scenario runner. Interior poses are taken by
///     <c>--capture-interior</c> launches and are reported as skipped here.
/// </summary>
/// <remarks>
///     The file, version 1:
///     <code>
///     { "version": 1,
///       "hours": { "noon": 12, "night": 0 },                    // default hour of each capture name
///       "games": { "fnv": { "hours": { "dusk": 18.5 } } },      // a game's own hours, before the defaults
///       "poses": [ { "id": "fnv-e", "game": "fnv", "pose": "exterior-water", "worldspace": "WastelandNV",
///                    "interiorCell": null, "x": 0, "y": 0, "z": 0, "pitch": -8, "yaw": 0,
///                    "weather": "NVWastelandClear", "captures": [ "noon", "dusk", "night" ],
///                    "families": [ 1, 2, 3, 4 ], "reproducible": null, "note": "what the frame shows" } ] }
///     </code>
///     Game keys follow the profile routes: mw, ob, fo3, fnv, sk, sse, fo4, fo76, sf and dmp (the Xbox 360 New Vegas
///     dump). A pose without <c>id</c> is named <c>game-pose</c>; without <c>captures</c> it takes noon, dusk and
///     night; <c>day</c> and <c>animationTime</c> default to 0. Every captured pose names its weather: a gate picture
///     is compared byte for byte, so the weather is pinned, never left to the climate. Keys the plan does not read
///     (<c>families</c>, <c>reproducible</c>, <c>note</c>, <c>radiusCells</c>, <c>projections</c>, <c>motion</c>) are
///     the census's and the gate runner's.
/// </remarks>
internal static class RendererProfilerPoseList
{
    private const int SupportedVersion = 1;
    private static readonly string[] DefaultCaptures = ["noon", "dusk", "night"];

    /// <summary>The profile route keys and the game each one loads.</summary>
    internal static IReadOnlyDictionary<string, BethesdaGame> Games { get; } =
        new Dictionary<string, BethesdaGame>(StringComparer.OrdinalIgnoreCase)
        {
            ["mw"] = BethesdaGame.Morrowind,
            ["ob"] = BethesdaGame.Oblivion,
            ["fo3"] = BethesdaGame.Fallout3,
            ["fnv"] = BethesdaGame.FalloutNewVegas,
            ["dmp"] = BethesdaGame.FalloutNewVegas,
            ["sk"] = BethesdaGame.Skyrim,
            ["sse"] = BethesdaGame.Skyrim,
            ["fo4"] = BethesdaGame.Fallout4,
            ["fo76"] = BethesdaGame.Fallout76,
            ["sf"] = BethesdaGame.Starfield
        };

    /// <summary>The scenario name of a game's pose-list plan.</summary>
    /// <param name="game">A key of <see cref="Games" />.</param>
    /// <returns><c>pose-list-</c> and the key in lower case.</returns>
    internal static string ScenarioName(string game) =>
        "pose-list-" + game.Trim().ToLowerInvariant();

    /// <summary>Reads the list and builds the plan of one game's exterior captures.</summary>
    /// <param name="path">The pose list.</param>
    /// <param name="game">A key of <see cref="Games" />.</param>
    /// <param name="worldspace">The worldspace to take when the game's exterior poses span more than one.</param>
    /// <returns>The plan and the game's skipped poses.</returns>
    /// <exception cref="InvalidDataException">The list is malformed or gives this game no capture.</exception>
    internal static RendererProfilerPoseListPlan Read(string path, string game, string? worldspace = null)
    {
        using var stream = File.OpenRead(path);
        using var document = JsonDocument.Parse(stream, new JsonDocumentOptions
        {
            AllowTrailingCommas = true,
            CommentHandling = JsonCommentHandling.Skip
        });
        return Read(document.RootElement, game, worldspace);
    }

    /// <summary>Builds the plan of one game's exterior captures from a parsed list.</summary>
    /// <param name="root">The list's root object.</param>
    /// <param name="game">A key of <see cref="Games" />.</param>
    /// <param name="worldspace">The worldspace to take when the game's exterior poses span more than one.</param>
    /// <returns>The plan and the game's skipped poses.</returns>
    /// <exception cref="InvalidDataException">The list is malformed or gives this game no capture.</exception>
    internal static RendererProfilerPoseListPlan Read(JsonElement root, string game, string? worldspace = null)
    {
        if (!Games.TryGetValue(game.Trim(), out var expectedGame))
        {
            throw new InvalidDataException(
                $"Unknown pose-list game '{game}'. Expected one of: {string.Join(", ", Games.Keys)}.");
        }

        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("version", out var version) || !version.TryGetInt32(out var number) ||
            number != SupportedVersion)
        {
            throw new InvalidDataException($"The pose list must be an object with \"version\": {SupportedVersion}.");
        }

        if (!root.TryGetProperty("poses", out var poses) || poses.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException("The pose list has no \"poses\" array.");
        }

        var defaultHours = ReadHours(root, "the list");
        var gameHours = root.TryGetProperty("games", out var games) && games.ValueKind == JsonValueKind.Object &&
                        TryGetPropertyIgnoreCase(games, game.Trim(), out var block)
            ? ReadHours(block, $"game '{game}'")
            : new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);

        var exteriors = new List<(string Id, string Worldspace, JsonElement Pose)>();
        var skipped = new List<RendererProfilerSkippedPose>();
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pose in poses.EnumerateArray())
        {
            var poseGame = RequireString(pose, "game", "a pose");
            if (!string.Equals(poseGame, game.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var id = OptionalString(pose, "id") ??
                     $"{poseGame.ToLowerInvariant()}-{RequireString(pose, "pose", "a pose")}";
            if (!ids.Add(id))
            {
                throw new InvalidDataException($"Pose id '{id}' appears twice for game '{game}'.");
            }

            if (OptionalString(pose, "interiorCell") is { } interior)
            {
                skipped.Add(new RendererProfilerSkippedPose(id,
                    $"interior '{interior}': taken by --capture-interior launches, not by the exterior plan"));
                continue;
            }

            exteriors.Add((id, RequireString(pose, "worldspace", $"exterior pose '{id}'"), pose));
        }

        var worldspaces = exteriors.Select(static pose => pose.Worldspace)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        // A named worldspace takes the list's own spelling, so the plan and its trace read as the list does.
        var requested = worldspace?.Trim();
        var chosen = string.IsNullOrEmpty(requested)
            ? null
            : worldspaces.FirstOrDefault(name =>
                string.Equals(name, requested, StringComparison.OrdinalIgnoreCase)) ?? requested;
        if (string.IsNullOrEmpty(chosen))
        {
            if (worldspaces.Length > 1)
            {
                throw new InvalidDataException(
                    $"Game '{game}' has exterior poses in {worldspaces.Length} worldspaces " +
                    $"({string.Join(", ", worldspaces)}); name one with --pose-worldspace.");
            }

            chosen = worldspaces.FirstOrDefault();
        }

        var steps = new List<RendererProfilerScenarioStep>();
        foreach (var (id, poseWorldspace, pose) in exteriors)
        {
            if (!string.Equals(poseWorldspace, chosen, StringComparison.OrdinalIgnoreCase))
            {
                skipped.Add(new RendererProfilerSkippedPose(id,
                    $"worldspace '{poseWorldspace}': taken by a --pose-worldspace {poseWorldspace} launch"));
                continue;
            }

            var weather = OptionalString(pose, "weather") ?? throw new InvalidDataException(
                $"Pose '{id}' names no weather; a gate picture needs a pinned WTHR EditorID.");
            var camera = new Vector3(RequireSingle(pose, "x", id), RequireSingle(pose, "y", id),
                RequireSingle(pose, "z", id));
            var pitch = RequireSingle(pose, "pitch", id);
            var yaw = RequireSingle(pose, "yaw", id);
            var day = OptionalSingle(pose, "day", id) ?? 0f;
            var animationTime = OptionalSingle(pose, "animationTime", id) ?? 0f;
            foreach (var capture in ReadCaptures(pose, id))
            {
                if (!gameHours.TryGetValue(capture, out var hour) && !defaultHours.TryGetValue(capture, out hour))
                {
                    throw new InvalidDataException(
                        $"Pose '{id}' takes '{capture}', which neither game '{game}' nor the list gives an hour.");
                }

                // Every pose capture clears adapted light first, so its tonemap history starts unprimed and takes the
                // frame's own average: the settled exposure, the same in every launch. Without the clear each capture
                // stepped the previous pose's adaptation (another hour) by the wall-clock time since the last live
                // frame, and two launches differed in every game (R0 census, Dec 9). The live viewer is unchanged.
                steps.Add(new RendererProfilerScenarioStep($"{id}-{capture}", weather, hour, day, animationTime,
                    camera, pitch, yaw, ClearAdaptedLightBeforeCapture: true));
            }
        }

        if (steps.Count == 0 || chosen is null)
        {
            throw new InvalidDataException(
                $"The pose list gives game '{game}' no exterior capture" +
                (string.IsNullOrEmpty(requested) ? "." : $" in worldspace '{requested}'."));
        }

        return new RendererProfilerPoseListPlan(
            new RendererProfilerScenarioPlan(ScenarioName(game), expectedGame, chosen, steps),
            skipped);
    }

    private static Dictionary<string, float> ReadHours(JsonElement owner, string where)
    {
        var hours = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        if (!owner.TryGetProperty("hours", out var element))
        {
            return hours;
        }

        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException($"\"hours\" of {where} must be an object of hour names and numbers.");
        }

        foreach (var hour in element.EnumerateObject())
        {
            if (hour.Value.ValueKind != JsonValueKind.Number || !hour.Value.TryGetSingle(out var value) ||
                !float.IsFinite(value) || value < 0f || value >= 24f)
            {
                throw new InvalidDataException(
                    $"Hour '{hour.Name}' of {where} must be a number from 0 up to but not including 24.");
            }

            hours[hour.Name] = value;
        }

        return hours;
    }

    private static string[] ReadCaptures(JsonElement pose, string id)
    {
        if (!pose.TryGetProperty("captures", out var captures) || captures.ValueKind == JsonValueKind.Null)
        {
            return DefaultCaptures;
        }

        if (captures.ValueKind != JsonValueKind.Array || captures.GetArrayLength() == 0 ||
            captures.EnumerateArray().Any(static capture => capture.ValueKind != JsonValueKind.String))
        {
            throw new InvalidDataException($"\"captures\" of pose '{id}' must be a non-empty array of hour names.");
        }

        var names = captures.EnumerateArray().Select(static capture => capture.GetString()!).ToArray();
        var repeated = names.GroupBy(static name => name, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(static group => group.Count() > 1);
        return repeated is null
            ? names
            : throw new InvalidDataException($"Pose '{id}' takes '{repeated.Key}' twice.");
    }

    private static bool TryGetPropertyIgnoreCase(JsonElement owner, string name, out JsonElement value)
    {
        foreach (var property in owner.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    private static string RequireString(JsonElement owner, string name, string where) =>
        OptionalString(owner, name) ?? throw new InvalidDataException($"{Capitalize(where)} has no \"{name}\".");

    private static string? OptionalString(JsonElement owner, string name)
    {
        if (!owner.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()!.Trim()
            : throw new InvalidDataException($"\"{name}\" must be a non-empty string.");
    }

    private static float RequireSingle(JsonElement pose, string name, string id) =>
        OptionalSingle(pose, name, id) ?? throw new InvalidDataException($"Pose '{id}' has no \"{name}\".");

    private static float? OptionalSingle(JsonElement pose, string name, string id)
    {
        if (!pose.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.Number && value.TryGetSingle(out var number) && float.IsFinite(number)
            ? number
            : throw new InvalidDataException($"\"{name}\" of pose '{id}' must be a finite number.");
    }

    private static string Capitalize(string text) =>
        text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
}
