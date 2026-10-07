using System.Collections;
using System.Numerics;
using System.Text.RegularExpressions;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Profiling;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using BethesdaRendererProfiler;
using Xunit;

namespace BethesdaMultitool.Tests.Profiler;

/// <summary>
///     Guards what the profiler scenario assertions hand to the trace. Every expected and actual value must be a plain
///     JSON graph: null, a string, a bool, a char, a number, an enum, a byte array, a Vector2/3/4, a string-keyed
///     dictionary or a sequence of those, which a writer can emit without reflecting over a runtime type. Anonymous
///     objects, records, record structs and value tuples are converted where they are built, by
///     <see cref="RendererProfilerTraceObject.From{T}" />. The fixture must reach every literal assertion id in
///     <c>RendererProfilerScenarioAssertions.cs</c>, so no payload escapes the guard by never being built.
/// </summary>
public sealed class RendererProfilerScenarioPayloadTests
{
    /// <summary>A literal assertion id passed to <c>add</c>, <c>StepAdd</c> or <c>Add</c> (group 2).</summary>
    private const string LiteralAssertionIdPattern = @"\b(add|StepAdd|Add)\(\s*""([a-z0-9][a-z0-9.-]*)""";

    [Fact]
    public async Task EveryScenarioAssertionPayload_IsAPlainJsonGraph()
    {
        var offenders = new List<string>();
        foreach (var name in RendererProfilerScenarioCatalog.Names)
        {
            var result = await RunScenarioAsync(name);
            Assert.NotEmpty(result.Assertions);
            foreach (var assertion in result.Assertions)
            {
                var label = $"{name} {assertion.AssertionId} (step {assertion.StepId ?? "none"})";
                CollectNonPlainValues(assertion.Expected, label + " expected", offenders);
                CollectNonPlainValues(assertion.Actual, label + " actual", offenders);
            }
        }

        Assert.True(
            offenders.Count == 0,
            "Scenario assertion payloads that are not plain JSON graphs; convert each where it is built with " +
            "RendererProfilerTraceObject.From:\n" + string.Join("\n", offenders));
    }

    [Fact]
    public async Task EveryLiteralAssertionId_IsReachedByTheFixture()
    {
        var source = SourceContract.ReadSource(
            "src", "BethesdaRendererProfiler", "RendererProfilerScenarioAssertions.cs");
        var literal = Regex.Matches(source, LiteralAssertionIdPattern, RegexOptions.CultureInvariant)
            .Select(static match => match.Groups[2].Value)
            .ToHashSet(StringComparer.Ordinal);
        Assert.True(literal.Count >= 85, $"Expected at least 85 literal assertion ids, extracted {literal.Count}.");

        var reached = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in RendererProfilerScenarioCatalog.Names)
        {
            var result = await RunScenarioAsync(name);
            reached.UnionWith(result.Assertions.Select(static assertion => assertion.AssertionId));
        }

        var unreached = literal.Except(reached).Order(StringComparer.Ordinal).ToArray();
        var unexpected = reached.Except(literal).Order(StringComparer.Ordinal).ToArray();
        Assert.True(
            unreached.Length == 0,
            "Literal assertion ids the fixture never reaches; extend RendererProfilerScenarioFakeHost through " +
            "Transform rather than excluding an id:\n" + string.Join("\n", unreached));
        Assert.True(
            unexpected.Length == 0,
            "Reached assertion ids with no literal in the source:\n" + string.Join("\n", unexpected));
    }

    [Fact]
    public void PayloadWalker_FlagsAnonymousRecordAndTuplePayloads()
    {
        var pose = new RendererProfilerCameraPose(Vector3.UnitX, 0.5f, -0.25f, 16384f);
        var timing = new RendererProfilerClimateTimingSnapshot(6f, 8f, 18f, 20f);
        var settings = new RendererProfilerScenarioPostProcessSettings(true, false, true, true);
        (string From, string To, float ToWeight) band = ("Day", "HighNoon", 0.5f);
        (string Band, uint FormId)[] tuples = [("Day", 0x00164BA6u), ("HighNoon", 0x000CEE18u)];

        Assert.StartsWith(
            "payload: ",
            Assert.Single(NonPlainValues(new { Hdr = true, Bloom = false })),
            StringComparison.Ordinal);
        Assert.Equal([$"payload: {timing.GetType()}"], NonPlainValues(timing));
        Assert.Equal([$"payload: {pose.GetType()}"], NonPlainValues(pose));
        Assert.Equal([$"payload: {band.GetType()}"], NonPlainValues(band));
        Assert.Equal(
            [$"payload[0]: {tuples[0].GetType()}", $"payload[1]: {tuples[1].GetType()}"],
            NonPlainValues(tuples));
        Assert.Equal(
            [$"payload.Off: {settings.GetType()}"],
            NonPlainValues(new Dictionary<string, object?> { ["Off"] = settings, ["On"] = null }));
        Assert.Equal(
            [$"payload.OffCamera: {pose.GetType()}"],
            NonPlainValues(RendererProfilerTraceObject.From(new { OffCamera = pose, OffHour = 2f })));
        Assert.Equal(
            [$"payload: dictionary key of type {typeof(int)}"],
            NonPlainValues(new Dictionary<int, string> { [1] = "one" }));

        object?[] plain =
        [
            null, "text", true, 'c', (byte)1, (sbyte)-1, (short)-2, (ushort)2, 3, 4u, 5L, 6UL, 1.5f, 2.5d, 3.5m,
            BethesdaGame.FalloutNewVegas, new byte[] { 1, 2 }, Vector2.One, Vector3.UnitZ, Vector4.One,
            new[] { true, false }, new[] { "a", "b" }, new[] { 1, 2 }, new[] { 1f, 2f },
            RendererProfilerTraceObject.From(timing),
            RendererProfilerTraceObject.From(band),
            RendererProfilerTraceObject.From(new { OffCamera = RendererProfilerTraceObject.From(pose), OffHour = 2f }),
            tuples.Select(static item => RendererProfilerTraceObject.From(item)).ToArray(),
            new Dictionary<string, object?>
            {
                ["Off"] = RendererProfilerTraceObject.From(settings),
                ["On"] = null,
                ["Hashes"] = new[] { "00", "11" }
            }
        ];
        Assert.All(plain, static value => Assert.Empty(NonPlainValues(value)));
    }

    private static async Task<RendererProfilerScenarioRunResult> RunScenarioAsync(string name)
    {
        Assert.True(RendererProfilerScenarioCatalog.TryCreate(name, out var plan), name);
        Assert.NotNull(plan);
        var output = Path.Combine(Path.GetTempPath(), $"renderer-scenario-payload-tests-{Guid.NewGuid():N}");
        try
        {
            var runner = new RendererProfilerScenarioRunner(new RendererProfilerScenarioFakeHost(), new NoOpEvents());
            var result = await runner.RunAsync(plan, output, TestContext.Current.CancellationToken);
            Assert.Equal(plan.Steps.Count, result.CompletedStepCount);
            return result;
        }
        finally
        {
            if (Directory.Exists(output))
            {
                Directory.Delete(output, true);
            }
        }
    }

    private static List<string> NonPlainValues(object? value)
    {
        var offenders = new List<string>();
        CollectNonPlainValues(value, "payload", offenders);
        return offenders;
    }

    /// <summary>
    ///     Appends one line, naming its path and type, for every value in <paramref name="value" /> that is not part
    ///     of a plain JSON graph, and for every dictionary key that is not a string.
    /// </summary>
    private static void CollectNonPlainValues(object? value, string path, List<string> offenders)
    {
        switch (value)
        {
            case null or string or bool or char or Enum or byte[] or Vector2 or Vector3 or Vector4:
            case byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal:
                return;
            case IDictionary dictionary:
                foreach (DictionaryEntry entry in dictionary)
                {
                    if (entry.Key is string key)
                    {
                        CollectNonPlainValues(entry.Value, path + "." + key, offenders);
                    }
                    else
                    {
                        offenders.Add($"{path}: dictionary key of type {entry.Key.GetType()}");
                    }
                }

                return;
            case IEnumerable sequence:
            {
                var index = 0;
                foreach (var item in sequence)
                {
                    CollectNonPlainValues(item, $"{path}[{index}]", offenders);
                    index++;
                }

                return;
            }
            default:
                offenders.Add($"{path}: {value.GetType()}");
                return;
        }
    }

    private sealed class NoOpEvents : IRendererProfilerScenarioEventSink
    {
        public void ScenarioStarted(RendererProfilerScenarioPlan plan, string outputDirectory)
        {
            // The payloads are read from the run result; the lifecycle stream is not under test here.
        }

        public void StepStarted(RendererProfilerScenarioStep step, int stepIndex, long elapsedMilliseconds)
        {
            // The payloads are read from the run result; the lifecycle stream is not under test here.
        }

        public void StepCompleted(
            RendererProfilerScenarioStepResult result,
            int stepIndex,
            long elapsedMilliseconds)
        {
            // The payloads are read from the run result; the lifecycle stream is not under test here.
        }

        public void AssertionCompleted(RendererProfilerScenarioAssertion assertion, long elapsedMilliseconds)
        {
            // The payloads are read from the run result; the lifecycle stream is not under test here.
        }

        public void ScenarioCompleted(RendererProfilerScenarioRunResult result, long elapsedMilliseconds)
        {
            // The payloads are read from the run result; the lifecycle stream is not under test here.
        }
    }
}
