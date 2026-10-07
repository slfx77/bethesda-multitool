using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Text.Json;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Profiling;
using BethesdaMultitool.Core.Games;
using BethesdaRendererProfiler;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Profiling;

/// <summary>
///     Pins <see cref="RendererProfilerTraceObject.From{T}" /> against the reflection serializer the trace writes
///     through today: for every payload shape the profiler scenario assertions convert, the property dictionary must
///     serialize to exactly the string the original object serializes to under the trace's own options.
/// </summary>
public sealed class RendererProfilerTraceObjectTests
{
    /// <summary>The options <see cref="RendererProfilerTrace.Event" /> serializes with.</summary>
    private static readonly JsonSerializerOptions TraceOptions = new() { WriteIndented = false };

    /// <summary>The float[] payload member of the anonymous-object shapes. Nothing writes to it.</summary>
    private static readonly float[] TintMember = [0.7768509f, 0.6247225f, 0.2386268f, 0.33f];

    /// <summary>The string[] payload member of the anonymous-object shapes. Nothing writes to it.</summary>
    private static readonly string[] HashesMember = ["00", "11"];

    [Fact]
    public void From_AnonymousObject_SerializesLikeTheReflectionSerializer()
    {
        AssertSerializesLikeTheReflectionSerializer(new { Hdr = true, Bloom = false });
        AssertSerializesLikeTheReflectionSerializer(new
        {
            LuminanceP95 = (byte)180,
            LuminanceP99 = (byte)220,
            MaximumLuminance = (byte)240
        });
        AssertSerializesLikeTheReflectionSerializer(new { Full = (int?)80, Partial = (int?)40, New = (int?)null });
        AssertSerializesLikeTheReflectionSerializer(new { Enabled = true, Draws = "> 0", Instances = "> 0" });
        AssertSerializesLikeTheReflectionSerializer(new { Reset = false, Reason = (string?)null });
        AssertSerializesLikeTheReflectionSerializer(new
        {
            TargetLum = 4.4f,
            Tint = TintMember
        });
        AssertSerializesLikeTheReflectionSerializer(new
        {
            ChangedPixelCount = 2L,
            MeanSignedLuminanceDelta = 0.01d,
            AbsoluteLuminanceDeltaP99 = (byte)10,
            ChangedPixelFraction = 0.02d,
            FormId = 0x001009CAu,
            Game = BethesdaGame.FalloutNewVegas,
            Direction = Vector3.UnitZ,
            Hashes = HashesMember
        });

        Assert.Equal(
            """{"Hdr":true,"Bloom":false}""",
            Serialize(RendererProfilerTraceObject.From(new { Hdr = true, Bloom = false })));
    }

    [Fact]
    public void From_Records_SerializeLikeTheReflectionSerializer()
    {
        var applied = new RendererProfilerScenarioAppliedPostProcessSettings(
            true, false, true, true, true, false, "EngineFo3Fnv", "NVDefaultExterior", "worldspace-inam", 1.21f,
            1.21f);
        var isolated = new RendererProfilerScenarioAppliedPostProcessSettings(
            false, false, false, false, false, false, "EngineFo3Fnv", null, "cell-xcim", 1.3f, 1f, false);
        AssertSerializesLikeTheReflectionSerializer(applied);
        AssertSerializesLikeTheReflectionSerializer(isolated);
        AssertSerializesLikeTheReflectionSerializer(
            new RendererProfilerScenarioPostProcessSettings(true, false, true, true));
        AssertSerializesLikeTheReflectionSerializer(new RendererProfilerScenarioImageRegionStatistics(
            "water-band", 1, 3, 8, 1, 8, 20, 28, 12, 24, 24d / 255d, 48, 4));
        AssertSerializesLikeTheReflectionSerializer(new RendererProfilerClimateTimingSnapshot(6f, 8f, 18f, 20f));
        AssertSerializesLikeTheReflectionSerializer(
            new RendererProfilerAtmosphericColorBandSnapshot("Day", "HighNoon", 0.5f));
        AssertSerializesLikeTheReflectionSerializer(new RendererProfilerWeatherImageSpaceContributionSnapshot(
            "Day", 0x00164BA6, "NVJacobstownIS", 0.5f, 0f));
        AssertSerializesLikeTheReflectionSerializer(new RendererProfilerWeatherImageSpaceContributionSnapshot(
            "HighNoon", 0x000CEE18, null, 1f, null));

        // bloom.toggle-isolated nests two settings records, either of which may be null: converting each member
        // and then the object writes what the unconverted graph writes.
        RendererProfilerScenarioAppliedPostProcessSettings? missing = null;
        Assert.Equal(
            Serialize(new { Off = applied, On = missing }),
            Serialize(RendererProfilerTraceObject.From(new
            {
                Off = RendererProfilerTraceObject.From(applied),
                On = RendererProfilerTraceObject.From(missing)
            })));

        // weather-imagespace.imad-contributions converts its record list element by element.
        RendererProfilerWeatherImageSpaceContributionSnapshot[] contributions =
        [
            new("Day", 0x00164BA6, "NVJacobstownIS", 0.5f, 0f),
            new("HighNoon", 0x000CEE18, "NVWastelandIS", 0.5f, 0f)
        ];
        Assert.Equal(
            Serialize(contributions),
            Serialize(contributions.Select(static item => RendererProfilerTraceObject.From(item)).ToArray()));

        Assert.Equal(
            """{"FromBand":"Day","ToBand":"HighNoon","ToWeight":0.5}""",
            Serialize(RendererProfilerTraceObject.From(
                new RendererProfilerAtmosphericColorBandSnapshot("Day", "HighNoon", 0.5f))));
    }

    [Fact]
    public void From_RecordStruct_SerializesLikeTheReflectionSerializer()
    {
        var pose = new RendererProfilerCameraPose(new Vector3(78320f, 51000f, 2600f), 1.5f, -0.25f, 16384f);
        AssertSerializesLikeTheReflectionSerializer(pose);

        // Position is a Vector3, whose only public instance property is its indexer: the serializer writes {}.
        Assert.Equal(
            """{"Position":{},"Yaw":1.5,"Pitch":-0.25,"RenderDistance":16384}""",
            Serialize(RendererProfilerTraceObject.From(pose)));

        // bloom.scene-state-stable and sunlight-dimmer.scene-state-stable nest poses in an anonymous payload.
        var other = pose with { Yaw = 0.5f };
        Assert.Equal(
            Serialize(new { OffCamera = pose, OnCamera = other, OffWeather = "NVWastelandClear", OffHour = 2f }),
            Serialize(RendererProfilerTraceObject.From(new
            {
                OffCamera = RendererProfilerTraceObject.From(pose),
                OnCamera = RendererProfilerTraceObject.From(other),
                OffWeather = "NVWastelandClear",
                OffHour = 2f
            })));
    }

    [Fact]
    public void From_ValueTupleAndTupleList_AreTheEmptyObjectsTheReflectionSerializerWrites()
    {
        // weather-imagespace.atmospheric-color-band passes the expected band as a value tuple, whose elements are
        // fields: the reflection serializer writes {} for it, and the converted form must stay {}.
        (string From, string To, float ToWeight) band = ("Day", "HighNoon", 0.5f);
        Assert.Empty(RendererProfilerTraceObject.From(band));
        Assert.Equal("{}", Serialize(band));
        Assert.Equal(Serialize(band), Serialize(RendererProfilerTraceObject.From(band)));

        // weather-imagespace.imad-contributions passes the expected contributions as a list of value tuples.
        (string Band, uint FormId, string EditorId, float Weight)[] contributions =
        [
            ("Day", 0x00164BA6u, "NVJacobstownIS", 0.5f),
            ("HighNoon", 0x000CEE18u, "NVWastelandIS", 0.5f)
        ];
        Assert.Equal("[{},{}]", Serialize(contributions));
        Assert.Equal(
            Serialize(contributions),
            Serialize(contributions.Select(static item => RendererProfilerTraceObject.From(item)).ToArray()));
    }

    [Fact]
    public void From_Null_IsNull()
    {
        Assert.Null(RendererProfilerTraceObject.From<RendererProfilerScenarioAppliedPostProcessSettings>(null));
        Assert.Null(RendererProfilerTraceObject.From<RendererProfilerScenarioImageRegionStatistics>(null));
        Assert.Equal(
            "null",
            Serialize(RendererProfilerTraceObject.From<RendererProfilerScenarioImageRegionStatistics>(null)));
    }

    [Fact]
    public void From_RefusesAValueWhoseRuntimeTypeIsNotT()
    {
        // StepAdd and add take their payloads as object?. Converting an object-typed value would read the
        // properties of object, none, and write {} for a record.
        object boxed = new RendererProfilerClimateTimingSnapshot(6f, 8f, 18f, 20f);
        var objectTyped = Assert.Throws<ArgumentException>(() => RendererProfilerTraceObject.From(boxed));
        Assert.Equal("value", objectTyped.ParamName);

        // A base or interface type would read only the declared type's properties.
        Exception failure = new InvalidOperationException("synthetic");
        Assert.Throws<ArgumentException>(() => RendererProfilerTraceObject.From(failure));
        IReadOnlyList<int> sequence = [1, 2];
        Assert.Throws<ArgumentException>(() => RendererProfilerTraceObject.From(sequence));

        // A Nullable<T> boxes to its underlying type.
        int? nullable = 3;
        Assert.Throws<ArgumentException>(() => RendererProfilerTraceObject.From<int?>(nullable));

        // The same record passes as its own type.
        Assert.Equal(4, RendererProfilerTraceObject.From((RendererProfilerClimateTimingSnapshot)boxed).Count);
    }

    private static void AssertSerializesLikeTheReflectionSerializer<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(T value)
    {
        Assert.Equal(Serialize(value), Serialize(RendererProfilerTraceObject.From(value)));
    }

    private static string Serialize(object? value)
    {
        return JsonSerializer.Serialize(value, TraceOptions);
    }
}
