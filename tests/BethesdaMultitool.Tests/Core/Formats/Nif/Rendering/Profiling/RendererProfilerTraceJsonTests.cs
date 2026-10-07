using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Numerics;
using System.Reflection;
using System.Text.Json;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Profiling;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Tests.Helpers;
using BethesdaRendererProfiler;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Profiling;

/// <summary>
///     Pins <see cref="RendererProfilerTraceJson" /> against the reflection serializer the trace wrote through before
///     it: for every value shape the trace producers emit, <see cref="RendererProfilerTraceJson.Serialize" /> must
///     return exactly the text that
///     <c>JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = false })</c> returns for the
///     same <see cref="Dictionary{TKey, TValue}" />, and where the serializer throws, the writer must throw the same
///     exception type. The serializer is an independent implementation here (the writer never calls it), so
///     agreement is evidence, not a tautology. Shapes the writer refuses on purpose are pinned to a
///     <see cref="NotSupportedException" /> naming the value's key path.
/// </summary>
public sealed class RendererProfilerTraceJsonTests
{
    /// <summary>The options the trace serialized with before <see cref="RendererProfilerTraceJson" />.</summary>
    private static readonly JsonSerializerOptions ReflectionSerializerOptions = new() { WriteIndented = false };

    /// <summary>The int[] leaf of the depth-boundary probe. Nothing writes to it, so every depth shares it.</summary>
    private static readonly int[] DepthProbeIntArrayLeaf = [1, 2];

    private enum Int32Backed
    {
        Negative = -5,
        Positive = 9
    }

    private enum ByteBacked : byte
    {
        Zero = 0,
        Maximum = byte.MaxValue
    }

    private enum UInt64Backed : ulong
    {
        Zero = 0,
        Maximum = ulong.MaxValue
    }

    private enum Int64Backed : long
    {
        Minimum = long.MinValue,
        Zero = 0
    }

    [Fact]
    public void Serialize_MatchesTheReflectionSerializer_ForEveryCensusShape()
    {
        var pose = new RendererProfilerCameraPose(
            new Vector3(78320.5f, -51000.25f, 2600.125f), 1.5707964f, -0.25f, 16384f);
        var shapes = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["null"] = null,
            ["string"] = "WastelandNV",
            ["emptyString"] = string.Empty,
            ["bool"] = false,
            ["char"] = 'x',
            ["int"] = -7,
            ["uint"] = 0x00164BA6u,
            ["long"] = 4_294_967_296L,
            ["ulong"] = 0x1234UL,
            ["short"] = (short)-3,
            ["byte"] = (byte)190,
            ["float"] = 0.7768509f,
            ["double"] = 24d / 255d,
            ["nullableFloat"] = (float?)0.5f,
            ["enum"] = BethesdaGame.FalloutNewVegas,
            ["dateTime"] = new DateTime(2026, 10, 7, 1, 2, 3, DateTimeKind.Utc).AddTicks(4567),
            ["dateTimeOffset"] = new DateTimeOffset(2026, 10, 7, 1, 2, 3, 456, TimeSpan.FromHours(2)),
            ["guid"] = new Guid("0f8fad5b-d9cb-469f-a165-70867728950e"),
            ["timeSpan"] = new TimeSpan(1, 2, 3, 4, 567),
            ["negativeTimeSpan"] = TimeSpan.FromTicks(-1_234_567_890_123),
            ["minimumTimeSpan"] = TimeSpan.MinValue,
            ["vector3"] = Vector3.UnitZ,
            ["rgba8"] = new byte[] { 255, 128, 0, 64 },
            ["floatArray"] = new[] { 0.1f, -0.2f, 3f },
            ["intArray"] = new[] { 3, 0, 12 },
            ["stringArray"] = new[] { "FalloutNV.esm", "DeadMoney.esm" },
            ["emptyArray"] = Array.Empty<string>(),
            ["nullableFloatArray"] = new float?[] { 1f, null },
            ["objectArray"] = new object?[] { 1, "two", null, new[] { 3d } },
            ["stringList"] = new List<string> { @"meshes\a.nif", "textures/b.dds" },
            ["readOnlyList"] = new ReadOnlyCollection<uint>([1u, 2u]),
            ["immutableArray"] = ImmutableArray.Create(5u, 6u),
            ["lazySequence"] = Enumerable.Range(1, 3).Select(static value => value * 2),
            ["hashSet"] = new HashSet<string>(StringComparer.Ordinal) { "only" },
            ["histogram"] = new Dictionary<string, int>(StringComparer.Ordinal) { ["none"] = 3, ["cull"] = 1 },
            ["sortedDictionary"] = new SortedDictionary<string, double>(StringComparer.Ordinal)
            {
                ["b"] = 2.5,
                ["a"] = -1
            },
            ["readOnlyDictionary"] = new ReadOnlyDictionary<string, object?>(
                new Dictionary<string, object?>(StringComparer.Ordinal) { ["k"] = "v", ["n"] = null }),
            ["nested"] = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["from"] = "Day",
                ["sampled"] = 0.25f,
                ["missing"] = null,
                ["inner"] = Payload("depth", 3)
            },
            ["dictionaryArray"] = new[]
            {
                new Dictionary<string, object?>(StringComparer.Ordinal) { ["band"] = "Day", ["weight"] = 0.5f },
                new Dictionary<string, object?>(StringComparer.Ordinal) { ["band"] = "HighNoon", ["weight"] = null }
            },
            ["dictionaryList"] = new List<Dictionary<string, object?>> { Payload("seed", 7u) },
            ["convertedRecordStruct"] = RendererProfilerTraceObject.From(pose)
        };

        foreach (var shape in shapes)
        {
            var payload = Payload(shape.Key, shape.Value);
            Assert.Equal(ReflectionOutcome(payload), WriterOutcome(payload));
        }

        Assert.Equal(ReflectionOutcome(shapes), WriterOutcome(shapes));
    }

    [Fact]
    public void Serialize_EscapesLikeTheReflectionSerializer()
    {
        string[] texts =
        [
            "plain", "quote \" inside", @"back\slash", "\0\u0001\u001F\t\n\r\b\f", "\u007F\u0080\u00A0",
            "\u00E9 \u00FC \u00DF \u2713 \u65E5\u672C", "<>&'+`", "/",
            "\u2028\u2029", "\uD83D\uDE00", "\uDBFF\uDFFF", "\uD800", "a\uDC00b"
        ];

        foreach (var text in texts)
        {
            var asValue = Payload("value", text);
            var asKey = Payload(text, "key");
            var asChars = Payload("chars", text.ToCharArray());
            Assert.Equal(ReflectionOutcome(asValue), WriterOutcome(asValue));
            Assert.Equal(ReflectionOutcome(asKey), WriterOutcome(asKey));
            Assert.Equal(ReflectionOutcome(asChars), WriterOutcome(asChars));
        }

        var loneSurrogate = Payload("char", '\uD800');
        Assert.Equal(ReflectionOutcome(loneSurrogate), WriterOutcome(loneSurrogate));
        Assert.Equal("""wrote {"html":"\u003C\u003E\u0026"}""", WriterOutcome(Payload("html", "<>&")));
    }

    [Fact]
    public void Serialize_WritesNumbersLikeTheReflectionSerializer()
    {
        object[] numbers =
        [
            sbyte.MinValue, sbyte.MaxValue, byte.MinValue, byte.MaxValue, short.MinValue, short.MaxValue,
            ushort.MinValue, ushort.MaxValue, int.MinValue, int.MaxValue, uint.MinValue, uint.MaxValue,
            long.MinValue, long.MaxValue, ulong.MinValue, ulong.MaxValue,
            Int32Backed.Negative, Int32Backed.Positive, (Int32Backed)12345, ByteBacked.Zero, ByteBacked.Maximum,
            (ByteBacked)7, UInt64Backed.Zero, UInt64Backed.Maximum, Int64Backed.Minimum, Int64Backed.Zero,
            BethesdaGame.FalloutNewVegas,
            0f, -0f, float.Epsilon, -float.Epsilon, float.MaxValue, float.MinValue, 0.1f, 1e21f, 1e-7f, 16777217f,
            0.7768509f,
            0d, -0d, double.Epsilon, double.MaxValue, double.MinValue, 0.1, 1e21, 1e-7, 1d / 3d, 51.25,
            9007199254740993d,
            0m, 1.10m, -0.0000001m, decimal.MaxValue, decimal.MinValue
        ];

        foreach (var number in numbers)
        {
            var payload = Payload("number", number);
            Assert.Equal(ReflectionOutcome(payload), WriterOutcome(payload));
        }

        var typed = Payload("typed", new object[]
        {
            numbers,
            new[] { long.MinValue, long.MaxValue },
            new List<ulong> { ulong.MaxValue },
            new[] { float.Epsilon, -0f },
            new[] { ByteBacked.Maximum, (ByteBacked)7 },
            new Dictionary<string, UInt64Backed>(StringComparer.Ordinal) { ["maximum"] = UInt64Backed.Maximum },
            new decimal?[] { 1.10m, null }
        });
        Assert.Equal(ReflectionOutcome(typed), WriterOutcome(typed));

        // An unsigned 64-bit enum above long.MaxValue is why the writer reads enums through ulong.
        Assert.Equal(
            """wrote {"number":18446744073709551615}""",
            WriterOutcome(Payload("number", UInt64Backed.Maximum)));
    }

    [Fact]
    public void Serialize_WritesByteArraysAsBase64LikeTheReflectionSerializer()
    {
        var everyByte = Enumerable.Range(0, 256).Select(static value => (byte)value).ToArray();
        byte[][] arrays = [[], [0], [1, 2], [1, 2, 3], [255, 128, 0, 64], everyByte];

        foreach (var bytes in arrays)
        {
            var payload = Payload("rgba8", bytes);
            Assert.Equal(ReflectionOutcome(payload), WriterOutcome(payload));
        }

        var nested = Payload("bands", new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["list"] = new List<byte[]> { everyByte, Array.Empty<byte>() },
            ["objects"] = new object?[] { everyByte, null },
            ["jagged"] = arrays
        });
        Assert.Equal(ReflectionOutcome(nested), WriterOutcome(nested));
        Assert.Equal(
            """wrote {"rgba8":"/4AAQA=="}""",
            WriterOutcome(Payload("rgba8", new byte[] { 255, 128, 0, 64 })));
    }

    [Fact]
    public void Serialize_RejectsNonFiniteNumbersLikeTheReflectionSerializer()
    {
        float[] floats = [float.NaN, float.PositiveInfinity, float.NegativeInfinity];
        double[] doubles = [double.NaN, double.PositiveInfinity, double.NegativeInfinity];
        var payloads = floats.Select(static value => Payload("value", value))
            .Concat(doubles.Select(static value => Payload("value", value)))
            .Concat(floats.Select(static value => Payload("typed", new[] { 1f, value })))
            .Concat(doubles.Select(static value => Payload("nested", Payload("list", new List<double> { 2, value }))))
            .Concat(floats.Select(static value => Payload("boxed", new object?[] { value })))
            .ToList();

        foreach (var payload in payloads)
        {
            var expected = ReflectionOutcome(payload);
            Assert.StartsWith("threw ", expected, StringComparison.Ordinal);
            Assert.Equal(expected, WriterOutcome(payload));
        }

        Assert.ThrowsAny<ArgumentException>(() => RendererProfilerTraceJson.Serialize(Payload("value", float.NaN)));
        Assert.ThrowsAny<ArgumentException>(
            () => RendererProfilerTraceJson.Serialize(Payload("value", double.PositiveInfinity)));
    }

    [Fact]
    public void Serialize_WritesNumericsVectorsAsTheEmptyObjectTheReflectionSerializerWrites()
    {
        object[] vectors =
        [
            Vector2.One, new Vector2(-1.5f, 2f), default(Vector2),
            Vector3.UnitZ, new Vector3(78320f, 51000f, 2600f), default(Vector3),
            Vector4.One, new Vector4(0.25f, 0.5f, 0.75f, 1f), default(Vector4)
        ];

        foreach (var vector in vectors)
        {
            var payload = Payload("direction", vector);
            Assert.Equal("""wrote {"direction":{}}""", ReflectionOutcome(payload));
            Assert.Equal(ReflectionOutcome(payload), WriterOutcome(payload));
        }

        var sequences = Payload("sequences", new object?[]
        {
            new[] { Vector3.UnitX, Vector3.UnitY },
            new List<Vector2> { Vector2.Zero },
            new Dictionary<string, Vector4>(StringComparer.Ordinal) { ["w"] = Vector4.UnitW }
        });
        Assert.Equal(ReflectionOutcome(sequences), WriterOutcome(sequences));
    }

    [Fact]
    public void Serialize_RefusesUnsupportedValuesNamingTheirKeyPath()
    {
        object[] refused =
        [
            new Uri("file:///C:/traces/profile.jsonl"),
            new { Hdr = true, Bloom = false },
            new RendererProfilerClimateTimingSnapshot(6f, 8f, 18f, 20f),
            ("Day", 0.5f),
            new Dictionary<int, string> { [1] = "one" },
            Quaternion.Identity,
            Matrix3x2.Identity,
            Matrix4x4.Identity,
            new Plane(Vector3.UnitY, 2f),
            new[,] { { 1, 2 }, { 3, 4 } }
        ];

        foreach (var value in refused)
        {
            var named = value is Dictionary<int, string> ? typeof(int).FullName! : value.GetType().FullName!;

            var nested = Payload("actual", Payload("Off", Payload("Position", value)));
            var nestedFailure =
                Assert.Throws<NotSupportedException>(() => RendererProfilerTraceJson.Serialize(nested));
            Assert.Contains("'actual.Off.Position'", nestedFailure.Message, StringComparison.Ordinal);
            Assert.Contains(named, nestedFailure.Message, StringComparison.Ordinal);

            var listed = Payload("expected", new object?[] { 1, "two", value });
            var listedFailure =
                Assert.Throws<NotSupportedException>(() => RendererProfilerTraceJson.Serialize(listed));
            Assert.Contains("'expected[2]'", listedFailure.Message, StringComparison.Ordinal);
            Assert.Contains(named, listedFailure.Message, StringComparison.Ordinal);
        }

        // The writer refuses these because the serializer writes their properties, which a {} arm would lose.
        object[] withProperties = [Quaternion.Identity, Matrix3x2.Identity, Matrix4x4.Identity];
        Assert.All(withProperties, static numeric => Assert.StartsWith(
            "{\"",
            JsonSerializer.Serialize(numeric, ReflectionSerializerOptions),
            StringComparison.Ordinal));

        // A multi-dimensional array is refused by the serializer too.
        Assert.Throws<NotSupportedException>(() =>
            JsonSerializer.Serialize(Payload("grid", new[,] { { 1 } }), ReflectionSerializerOptions));
    }

    /// <summary>
    ///     The serializer refuses a value inside 64 open objects and arrays, the root object counted, but skips the
    ///     check for an element its array, list and dictionary converters write directly (one whose element type has a
    ///     built-in value converter). Each family nests 60 to 70 containers around a leaf and requires the writer's
    ///     outcome at every depth to equal the serializer's: the deepest success and the shallowest refusal both match.
    ///     An int[], a List&lt;string&gt; or a Dictionary&lt;string, double&gt; fits one container deeper than a
    ///     HashSet&lt;int&gt; or an object[], which is what lets the probe tell a writer that checks every value from
    ///     one that follows the serializer's direct path.
    /// </summary>
    [Fact]
    public void Serialize_DepthBoundary_MatchesTheReflectionSerializer()
    {
        var families = new (string Name, Func<int, Dictionary<string, object?>> Build)[]
        {
            ("objects around a scalar", static count => Nest(count, InObject, 1)),
            ("arrays around a scalar", static count => Nest(count, static inner => new object?[] { inner }, 1)),
            ("objects around an int[]", static count => Nest(count, InObject, DepthProbeIntArrayLeaf)),
            ("objects around a List<string>", static count => Nest(count, InObject, new List<string> { "a" })),
            ("objects around a Dictionary<string, double>",
                static count => Nest(
                    count,
                    InObject,
                    new Dictionary<string, double>(StringComparer.Ordinal) { ["d"] = 0.5 })),
            ("objects around a HashSet<int>", static count => Nest(count, InObject, new HashSet<int> { 1 })),
            ("objects around an object[]", static count => Nest(count, InObject, new object?[] { 1, null }))
        };

        var deepestWritten = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (name, build) in families)
        {
            var deepest = -1;
            for (var levels = 60; levels <= 70; levels++)
            {
                var payload = build(levels);
                var expected = ReflectionOutcome(payload);
                Assert.Equal($"{name}, {levels}: {expected}", $"{name}, {levels}: {WriterOutcome(payload)}");
                if (expected.StartsWith("wrote ", StringComparison.Ordinal))
                {
                    deepest = levels;
                }
                else
                {
                    Assert.Equal("threw " + typeof(JsonException).FullName, expected);
                }
            }

            deepestWritten[name] = deepest;
        }

        // Every family crosses the limit inside the probed range.
        Assert.All(deepestWritten, static entry => Assert.InRange(entry.Value, 60, 69));
        Assert.Equal(deepestWritten["objects around a scalar"], deepestWritten["arrays around a scalar"]);

        // A HashSet's elements and an object[]'s are checked; an int[]'s, a List<string>'s and a Dictionary's
        // doubles are written directly, so they fit one container deeper.
        var checkedDepth = deepestWritten["objects around a HashSet<int>"];
        Assert.Equal(checkedDepth, deepestWritten["objects around an object[]"]);
        Assert.Equal(checkedDepth + 1, deepestWritten["objects around an int[]"]);
        Assert.Equal(checkedDepth + 1, deepestWritten["objects around a List<string>"]);
        Assert.Equal(checkedDepth + 1, deepestWritten["objects around a Dictionary<string, double>"]);
    }

    /// <summary>
    ///     Every field <see cref="RendererProfilerTrace.StatsFields" /> emits, each holding a value other than its
    ///     type's default (so every numeric, boolean and string arm writes a real value), must serialize as it did.
    /// </summary>
    [Fact]
    public void Serialize_StatsFieldsOfAFullyPopulatedWorldRenderStats_MatchesTheReflectionSerializer()
    {
        var stats = new WorldRenderStats();
        var seed = 1;
        foreach (var property in typeof(WorldRenderStats).GetProperties(
                     BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            if (property.CanWrite && property.GetIndexParameters().Length == 0
                && ScalarValue(property.PropertyType, seed) is { } value)
            {
                property.SetValue(stats, value);
            }

            seed++;
        }

        var fields = RendererProfilerTrace.StatsFields("<refs>.", stats);

        Assert.True(fields.Count > 100, $"StatsFields emitted only {fields.Count} fields.");
        var unpopulated = fields.Where(static field => IsDefaultScalar(field.Value))
            .Select(static field => field.Key)
            .ToArray();
        Assert.True(
            unpopulated.Length == 0,
            "These fields kept their default value, so the comparison would not exercise them: " +
            string.Join(", ", unpopulated));
        Assert.StartsWith("wrote ", ReflectionOutcome(fields), StringComparison.Ordinal);
        Assert.Equal(ReflectionOutcome(fields), WriterOutcome(fields));
    }

    [Fact]
    public void Serialize_CaptureTelemetryProjections_MatchTheReflectionSerializer()
    {
        var aliases = new GpuTextureCache12.LegacyAliasTrace(@"SetDressing\NewsStand\NewStand01_n.dds");
        aliases.Observe(@"textures\SetDressing\NewsStand\NewStand01_n.dds");
        var aliasSummary = GpuTextureCache12.BuildAliasTraceSummary(
        [
            new GpuTextureCache12.AliasTraceEntry(
                @"textures\setdressing\newsstand\newstand01_n.dds", true, 4_096, aliases),
            new GpuTextureCache12.AliasTraceEntry(@"textures\pending.dds", false, 0, null)
        ]);
        var textureCacheSummary = GpuTextureCache12.BuildCacheSummaryTraceFields(
            "reference",
            new ResourceStats
            {
                EstimatedBytes = 4_096,
                EntryCount = 2,
                Hits = 7,
                Misses = 2,
                Evictions = 1,
                QueueDepth = 3,
                InFlight = 4
            },
            5,
            6,
            3,
            aliasSummary);

        const uint volumetricFormId = 0x00064D26;
        const uint cloudFormId = 0x00117A28;
        const uint rootAtmosphereFormId = 0x0020CDD3;
        const uint earthAtmosphereFormId = 0x0000C9D1;
        var volumetricLighting = new Dictionary<uint, StarfieldVolumetricLightingRecord>
        {
            [volumetricFormId] = new()
            {
                FormId = volumetricFormId,
                EditorId = "EarthVolumetricLighting",
                Settings = VolumetricSettings()
            }
        };
        var cloudForms = new Dictionary<uint, StarfieldCloudFormRecord>
        {
            [cloudFormId] = new()
            {
                FormId = cloudFormId,
                EditorId = "CloudyMistClouds",
                Definition = CloudDefinition()
            }
        };
        var atmospheres = new Dictionary<uint, StarfieldAtmosphereRecord>
        {
            [rootAtmosphereFormId] = new()
            {
                FormId = rootAtmosphereFormId,
                EditorId = "AtmosphereMedium",
                PayloadKind = StarfieldAtmospherePayloadKind.FullObject,
                Patch = new StarfieldAtmospherePatch
                {
                    ParentFormId = 0,
                    SunPresetOverrideFormId = 0,
                    ClimateOverrideFormId = 0
                }
            },
            [earthAtmosphereFormId] = new()
            {
                FormId = earthAtmosphereFormId,
                EditorId = "EarthAtmosphere",
                ParentFormId = rootAtmosphereFormId,
                PayloadKind = StarfieldAtmospherePayloadKind.Diff,
                Patch = new StarfieldAtmospherePatch
                {
                    ParentFormId = rootAtmosphereFormId,
                    ClimateOverrideFormId = 0x00064D14
                }
            }
        };

        var projections = new Dictionary<string, Dictionary<string, object?>>(StringComparer.Ordinal)
        {
            ["textureCacheSummary"] = textureCacheSummary,
            ["volumetricDecoded"] =
                StarfieldEnvironmentCaptureTelemetry.ProjectVolumetricLighting(volumetricFormId, volumetricLighting),
            ["volumetricMissing"] =
                StarfieldEnvironmentCaptureTelemetry.ProjectVolumetricLighting(0x00064D27, volumetricLighting),
            ["cloudDecoded"] = StarfieldEnvironmentCaptureTelemetry.ProjectCloudForm(cloudFormId, cloudForms),
            ["cloudNotReferenced"] = StarfieldEnvironmentCaptureTelemetry.ProjectCloudForm(null, cloudForms),
            ["atmosphereResolved"] =
                StarfieldEnvironmentCaptureTelemetry.ProjectAtmosphere(earthAtmosphereFormId, atmospheres),
            ["atmosphereIndexUnavailable"] =
                StarfieldEnvironmentCaptureTelemetry.ProjectAtmosphere(earthAtmosphereFormId, null),
            ["cameraPose"] = RendererProfilerTrace.CameraPoseFields(new RendererProfilerCameraPose(
                new Vector3(78320.5f, -51000.25f, 2600.125f), 1.5707964f, -0.25f, 16384f))
        };

        foreach (var (name, fields) in projections)
        {
            Assert.Equal($"{name}: {ReflectionOutcome(fields)}", $"{name}: {WriterOutcome(fields)}");
            var nested = Payload(name, fields);
            Assert.Equal($"{name}: {ReflectionOutcome(nested)}", $"{name}: {WriterOutcome(nested)}");
        }

        Assert.Contains("\"residentAliasDetails\":[{", WriterOutcome(textureCacheSummary), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Serialize_EveryScenarioAssertionPayload_MatchesTheReflectionSerializer()
    {
        var compared = 0;
        foreach (var name in RendererProfilerScenarioCatalog.Names)
        {
            var result = await RunScenarioAsync(name);
            Assert.NotEmpty(result.Assertions);
            foreach (var assertion in result.Assertions)
            {
                // The fields RendererProfilerScenarioTraceSink.AssertionCompleted writes for one assertion.
                var payload = new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["elapsedMilliseconds"] = 40L,
                    ["stepIndex"] = assertion.StepIndex,
                    ["stepId"] = assertion.StepId,
                    ["assertionId"] = assertion.AssertionId,
                    ["passed"] = assertion.Passed,
                    ["expected"] = assertion.Expected,
                    ["actual"] = assertion.Actual,
                    ["details"] = assertion.Details
                };
                var label = $"{name} {assertion.AssertionId} (step {assertion.StepId ?? "none"})";
                Assert.Equal($"{label}: {ReflectionOutcome(payload)}", $"{label}: {WriterOutcome(payload)}");
                compared++;
            }
        }

        Assert.True(compared >= 85, $"Compared {compared} assertion payloads; the scenarios hold at least 85 ids.");
    }

    private static Dictionary<string, object?> Payload(string key, object? value)
    {
        return new Dictionary<string, object?>(StringComparer.Ordinal) { [key] = value };
    }

    /// <summary>One object-typed container level: a dictionary holding <paramref name="inner" />.</summary>
    private static object InObject(object? inner)
    {
        return Payload("v", inner);
    }

    /// <summary>Wraps <paramref name="leaf" /> in <paramref name="levels" /> containers under one root field.</summary>
    private static Dictionary<string, object?> Nest(int levels, Func<object?, object> wrap, object? leaf)
    {
        var value = leaf;
        for (var level = 0; level < levels; level++)
        {
            value = wrap(value);
        }

        return Payload("root", value);
    }

    /// <summary>The reflection serializer's text for the payload, or the exception type it threw.</summary>
    private static string ReflectionOutcome(Dictionary<string, object?> payload)
    {
        return Outcome(() => JsonSerializer.Serialize(payload, ReflectionSerializerOptions));
    }

    /// <summary>The trace writer's text for the payload, or the exception type it threw.</summary>
    private static string WriterOutcome(Dictionary<string, object?> payload)
    {
        return Outcome(() => RendererProfilerTraceJson.Serialize(payload));
    }

    private static string Outcome(Func<string> serialize)
    {
        try
        {
            return "wrote " + serialize();
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException
                                              or JsonException or NotSupportedException)
        {
            return "threw " + exception.GetType().FullName;
        }
    }

    /// <summary>A non-default value for each scalar property type of <see cref="WorldRenderStats" />.</summary>
    private static object? ScalarValue(Type type, int seed)
    {
        if (type == typeof(int))
        {
            return seed * 7;
        }

        if (type == typeof(uint))
        {
            return (uint)seed * 1_000_003u;
        }

        if (type == typeof(long))
        {
            return seed * 10_000_000_019L;
        }

        if (type == typeof(float))
        {
            return seed / 3f;
        }

        if (type == typeof(double))
        {
            return seed / 7d;
        }

        if (type == typeof(bool))
        {
            return true;
        }

        return type == typeof(string) ? $"<reason {seed}> \"quoted\" & +" : null;
    }

    private static bool IsDefaultScalar(object? value)
    {
        return value is null or false or 0 or 0u or 0L or 0f or 0d;
    }

    private static async Task<RendererProfilerScenarioRunResult> RunScenarioAsync(string name)
    {
        Assert.True(RendererProfilerScenarioCatalog.TryCreate(name, out var plan), name);
        Assert.NotNull(plan);
        var output = Path.Combine(Path.GetTempPath(), $"renderer-trace-json-tests-{Guid.NewGuid():N}");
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

    private static StarfieldVolumetricLightingSettings VolumetricSettings()
    {
        return new StarfieldVolumetricLightingSettings(
            new StarfieldVolumetricExteriorAndInteriorSettings(0.1f, 0.2f, 0.3f, 1e-6f),
            new StarfieldVolumetricExteriorSettings(
                new StarfieldVolumetricFogThicknessSettings(0.5f, -0.6f, 0.7f, 8.25f),
                new StarfieldVolumetricFogDensitySettings(0.9f, 1.1f, 1.2f, 13f, 1400f, 15000.5f, 1.6f),
                new StarfieldVolumetricHorizonFogSettings(0.17f, 0.18f, 1900f, 20000f),
                new StarfieldVolumetricFogMapSettings(
                    21.5f,
                    0.22f,
                    new StarfieldVolumetricFloat4(0.23f, 0.24f, 0.25f, 1f),
                    -0.26f,
                    27f,
                    280f,
                    2.9f,
                    3e4f)),
            new StarfieldVolumetricDistantLightingSettings(0.31f, 3.2e5f));
    }

    private static StarfieldCloudFormDefinition CloudDefinition()
    {
        return new StarfieldCloudFormDefinition(
            new StarfieldCloudShadowParams(true, "textures/clouds/shadow.dds", 0.1f, 2.5f, 0.3f, 4f),
            [
                new StarfieldCloudLayer(
                    "Layer",
                    "layer-color.dds",
                    "layer-thickness.dds",
                    "layer-normal.dds",
                    "layer-opacity.dds",
                    0.1f,
                    2f,
                    3.3f,
                    0.4f,
                    -0.5f,
                    0.6f,
                    0.7f,
                    8,
                    9,
                    10.1f,
                    11f,
                    0.12f,
                    13f,
                    1.4f,
                    0.15f,
                    0.16f,
                    -0.17f,
                    1.8f,
                    new StarfieldCloudTint(255, 0, 128, 7))
            ],
            [
                new StarfieldCloudPlane(
                    "Plane",
                    "plane-color.dds",
                    "plane-thickness.dds",
                    "plane-normal.dds",
                    "plane-opacity.dds",
                    0.1f,
                    2f,
                    3.3f,
                    0.4f,
                    -0.5f,
                    0.6f,
                    0.7f,
                    8.5f,
                    0.9f,
                    0.11f,
                    1.2f,
                    -0.13f,
                    1.4f,
                    new StarfieldCloudTint(23, 24, 25, 26))
            ],
            0x00ABCDEF);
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
