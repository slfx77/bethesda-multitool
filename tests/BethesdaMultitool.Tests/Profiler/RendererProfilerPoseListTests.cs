using System.Numerics;
using System.Text.Json;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using BethesdaRendererProfiler;
using Xunit;

namespace BethesdaMultitool.Tests.Profiler;

/// <summary>The gate A pose list read as one exterior scenario per game (renderer design v3, R0 instrument 2).</summary>
public sealed class RendererProfilerPoseListTests
{
    private const string List = """
        {
          "version": 1,
          "hours": { "noon": 12, "dusk": 19, "night": 0 },
          "games": { "fnv": { "hours": { "dusk": 18.5 } } },
          "poses": [
            { "id": "fnv-e", "game": "fnv", "pose": "exterior-water", "worldspace": "WastelandNV",
              "x": 78320, "y": 51000, "z": 2600, "pitch": -8, "yaw": 0, "weather": "NVWastelandClear",
              "families": [1, 2, 3, 4], "reproducible": null, "note": "Lake Mead" },
            { "game": "fnv", "pose": "settlement", "worldspace": "WastelandNV",
              "x": 1, "y": 2, "z": 3, "pitch": 0, "yaw": 90, "weather": "NVWastelandCloudy", "captures": ["noon"],
              "day": 3, "animationTime": 1.5 },
            { "id": "fnv-i", "game": "fnv", "pose": "interior", "interiorCell": "GSDocMitchellHouse",
              "x": 0, "y": 0, "z": 0, "pitch": 0, "yaw": 0, "weather": null },
            { "id": "mw-e", "game": "mw", "pose": "exterior-water", "worldspace": "Vvardenfell",
              "x": 0, "y": 0, "z": 0, "pitch": 0, "yaw": 0, "weather": "Clear" }
          ],
          "projections": { "game": "fnv", "pose": "fnv-e" },
          "motion": [ { "game": "fnv", "pose": "fnv-e", "orbitDegrees": 360 } ]
        }
        """;

    /// <summary>One game's exterior poses become pose-by-hour steps; its interior is left to other launches.</summary>
    [Fact]
    public void ExteriorPosesBecomeOneStepPerHour()
    {
        var read = Read(List, "FNV");

        Assert.Equal("pose-list-fnv", read.Plan.Name);
        Assert.Equal(BethesdaGame.FalloutNewVegas, read.Plan.ExpectedGame);
        Assert.Equal("WastelandNV", read.Plan.WorldspaceEditorId);
        Assert.Equal(["fnv-e-noon", "fnv-e-dusk", "fnv-e-night", "fnv-settlement-noon"],
            read.Plan.Steps.Select(static step => step.Id));
        // The game's own dusk wins over the list's; noon and night come from the list.
        Assert.Equal([12f, 18.5f, 0f, 12f], read.Plan.Steps.Select(static step => step.GameHour));
        var water = read.Plan.Steps[0];
        Assert.Equal("NVWastelandClear", water.WeatherEditorId);
        Assert.Equal(new Vector3(78320f, 51000f, 2600f), water.CameraPosition);
        Assert.Equal(-8f, water.CameraPitchDegrees);
        Assert.Equal(0f, water.GameDay);
        var settlement = read.Plan.Steps[3];
        Assert.Equal(("NVWastelandCloudy", 3f, 1.5f, 90f),
            (settlement.WeatherEditorId, settlement.GameDay, settlement.AnimationTimeSeconds,
                settlement.CameraYawDegrees));
        // Every pose capture starts from cleared adapted light, so two launches expose it alike.
        Assert.All(read.Plan.Steps, static step => Assert.True(step.ClearAdaptedLightBeforeCapture));
        var skipped = Assert.Single(read.Skipped);
        Assert.Equal("fnv-i", skipped.PoseId);
        Assert.Contains("--capture-interior", skipped.Reason, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The checked-in gate A list reads for every profile route: two exterior poses in one worldspace at three hours
    ///     each, with weather pinned, and the game's interior, if it has one, left to --capture-interior launches.
    /// </summary>
    /// <param name="game">The profile route key.</param>
    /// <param name="interiors">How many of the game's poses are interiors.</param>
    [Theory]
    [InlineData("mw", 1)]
    [InlineData("ob", 1)]
    [InlineData("fo3", 1)]
    [InlineData("fnv", 1)]
    [InlineData("dmp", 0)]
    [InlineData("sk", 1)]
    [InlineData("sse", 1)]
    [InlineData("fo4", 1)]
    [InlineData("fo76", 1)]
    [InlineData("sf", 1)]
    public void TheCheckedInGateListReadsForEveryGame(string game, int interiors)
    {
        var read = RendererProfilerPoseList.Read(Path.Combine(SourceContract.RepoRoot, "src", "BethesdaRendererProfiler",
            "Fixtures", "gate-a-poses.json"), game);

        Assert.Equal(6, read.Plan.Steps.Count);
        Assert.All(read.Plan.Steps, static step => Assert.False(string.IsNullOrEmpty(step.WeatherEditorId)));
        Assert.Equal(interiors, read.Skipped.Count);
    }

    /// <summary>Exterior poses in two worldspaces need a choice; the other worldspace is listed as skipped.</summary>
    [Fact]
    public void TwoWorldspacesNeedAChoice()
    {
        var list = """
            { "version": 1, "hours": { "noon": 12 },
              "poses": [
                { "id": "a", "game": "fo3", "pose": "e", "worldspace": "Wasteland", "x": 0, "y": 0, "z": 0,
                  "pitch": 0, "yaw": 0, "weather": "W", "captures": ["noon"] },
                { "id": "b", "game": "fo3", "pose": "s", "worldspace": "DLC03Wasteland", "x": 0, "y": 0, "z": 0,
                  "pitch": 0, "yaw": 0, "weather": "W", "captures": ["noon"] } ] }
            """;

        var refused = Assert.Throws<InvalidDataException>(() => Read(list, "fo3"));
        Assert.Contains("--pose-worldspace", refused.Message, StringComparison.Ordinal);
        var chosen = Read(list, "fo3", "dlc03wasteland");
        Assert.Equal("b-noon", Assert.Single(chosen.Plan.Steps).Id);
        Assert.Equal("a", Assert.Single(chosen.Skipped).PoseId);
    }

    /// <summary>A gate picture pins its weather, every capture name has an hour, and the game key is known.</summary>
    /// <param name="list">A list with one fault.</param>
    /// <param name="game">The requested game.</param>
    /// <param name="expected">A phrase the refusal names.</param>
    [Theory]
    [InlineData("""{ "version": 1, "hours": { "noon": 12 }, "poses": [ { "game": "sk", "pose": "e", "worldspace": "Tamriel", "x": 0, "y": 0, "z": 0, "pitch": 0, "yaw": 0, "captures": ["noon"] } ] }""", "sk", "no weather")]
    [InlineData("""{ "version": 1, "hours": { "noon": 12 }, "poses": [ { "game": "sk", "pose": "e", "worldspace": "Tamriel", "x": 0, "y": 0, "z": 0, "pitch": 0, "yaw": 0, "weather": "W" } ] }""", "sk", "'dusk'")]
    [InlineData("""{ "version": 1, "poses": [] }""", "tes6", "Unknown pose-list game")]
    [InlineData("""{ "version": 2, "poses": [] }""", "sk", "\"version\": 1")]
    [InlineData("""{ "version": 1, "poses": [] }""", "sk", "no exterior capture")]
    [InlineData("""{ "version": 1, "hours": { "noon": 24 }, "poses": [] }""", "sk", "from 0 up to")]
    [InlineData("""{ "version": 1, "hours": { "noon": 12 }, "poses": [ { "game": "sk", "pose": "e", "worldspace": "Tamriel", "x": 0, "y": 0, "z": 0, "pitch": 0, "yaw": 0, "weather": "W", "captures": ["noon", "NOON"] } ] }""", "sk", "twice")]
    [InlineData("""{ "version": 1, "hours": { "noon": 12 }, "poses": [ { "game": "sk", "pose": "e", "worldspace": "Tamriel", "y": 0, "z": 0, "pitch": 0, "yaw": 0, "weather": "W", "captures": ["noon"] } ] }""", "sk", "\"x\"")]
    public void FaultsAreRefusedWithTheirReason(string list, string game, string expected)
    {
        var refused = Assert.Throws<InvalidDataException>(() => Read(list, game));
        Assert.Contains(expected, refused.Message, StringComparison.Ordinal);
    }

    /// <summary>The options read the list at parse time and run it as the scenario pose-list-game.</summary>
    [Fact]
    public void OptionsRunTheListAsAScenario()
    {
        WithFiles((input, list) =>
        {
            Assert.True(RendererProfilerOptions.TryParse(
                ["--input", input, "--pose-list", list, "--pose-game", "fnv"], out var options, out var error));
            Assert.Null(error);
            Assert.Equal("pose-list-fnv", options.ScenarioName);
            Assert.Equal(Path.GetFullPath(list), options.PoseListPath);
            Assert.Equal("fnv", options.PoseListGame);
            Assert.NotNull(options.ScenarioOutputDirectory);
            Assert.Contains("--pose-list", RendererProfilerOptions.Usage, StringComparison.Ordinal);

            Assert.False(RendererProfilerOptions.TryParse(
                ["--input", input, "--pose-list", list], out _, out error));
            Assert.Contains("--pose-game", error, StringComparison.Ordinal);
            Assert.False(RendererProfilerOptions.TryParse(
                ["--input", input, "--pose-list", list, "--pose-game", "fnv", "--scenario", "fnv-celestial"],
                out _, out error));
            Assert.Contains("--scenario", error, StringComparison.Ordinal);
            Assert.False(RendererProfilerOptions.TryParse(
                ["--input", input, "--pose-game", "fnv"], out _, out error));
            Assert.Contains("--pose-list", error, StringComparison.Ordinal);
            Assert.False(RendererProfilerOptions.TryParse(
                ["--input", input, "--pose-list", list, "--pose-game", "sf"], out _, out error));
            Assert.Contains("no exterior capture", error, StringComparison.Ordinal);
        });
    }

    private static RendererProfilerPoseListPlan Read(string list, string game, string? worldspace = null)
    {
        using var document = JsonDocument.Parse(list);
        return RendererProfilerPoseList.Read(document.RootElement, game, worldspace);
    }

    private static void WithFiles(Action<string, string> assertion)
    {
        var stem = Path.Combine(Path.GetTempPath(), $"profiler-pose-list-{Guid.NewGuid():N}");
        var input = stem + ".esm";
        var list = stem + ".json";
        try
        {
            File.WriteAllBytes(input, []);
            File.WriteAllText(list, List);
            assertion(input, list);
        }
        finally
        {
            File.Delete(input);
            File.Delete(list);
        }
    }
}
