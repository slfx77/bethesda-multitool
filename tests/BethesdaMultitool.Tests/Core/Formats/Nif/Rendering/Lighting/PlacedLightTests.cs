using System.Numerics;
using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Lighting;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Lighting;

public sealed class PlacedLightTests
{
    [Fact]
    public void Tes3UploadUsesBaseRadiusAndOriginalIniAttenuation()
    {
        const string ini = """
            [LightAttenuation]
            UseConstant=1
            ConstantValue=.36
            UseLinear=1
            LinearMethod=1
            LinearValue=0
            UseQuadratic=1
            QuadraticMethod=2
            QuadraticValue=3.25
            """;
        var placement = new PlacedReference { FormId = 1, Scale = 2f };
        var light = new LightRecord { FormId = 2, Radius = 100 };
        var tes3 = MorrowindLightAttenuation.Read(ini);
        var selected = PlacedLight.TryBuild(placement, light, game: BethesdaGame.Morrowind)!.Value;
        var gpu = new GpuPointLight(selected, Vector3.Zero, tes3);
        Assert.Equal(200f, gpu.PositionRadius.W); // current viewer selection radius
        Assert.Equal(new Vector4(.36f, 0f, .000325f, 1f), gpu.Reserved);
        var other = PlacedLight.TryBuild(placement, light, game: BethesdaGame.Oblivion)!.Value;
        Assert.Equal(Vector4.Zero, new GpuPointLight(other, Vector3.Zero, tes3).Reserved);
        Assert.Equal(new Vector4(0f, 0f, .0016f, 1f), MorrowindLightAttenuation.Read(null).Coefficients(100));
    }

    [Fact]
    public void Tes3QuadraticMethodOneUsesUnscaledRadiusAndZeroStoresPointZeroOne()
    {
        const string ini = """
            [LightAttenuation]
            UseLinear=1
            LinearValue=9
            LinearMethod=2
            LinearRadiusMult=3
            UseQuadratic=1
            QuadraticMethod=1
            QuadraticValue=20
            QuadraticRadiusMult=4
            """;
        var tes3 = MorrowindLightAttenuation.Read(ini);
        Assert.Equal(new Vector4(0f, .01f, 2f, 1f), tes3.Coefficients(10));
        Assert.Equal(new Vector4(0f, .01f, .01f, 1f), tes3.Coefficients(0));
        Assert.Equal(Vector4.Zero, MorrowindLightAttenuation.Read("[LightAttenuation]\nOutQuadInLin=1").Coefficients(10));
    }

    [Fact]
    public void TryBuild_PreservesAuthoredDataAndAppliesPlacementState()
    {
        var placement = new PlacedReference
        {
            FormId = 0x100,
            BaseFormId = 0x200,
            RecordType = "REFR",
            X = 10f,
            Y = 20f,
            Z = 30f,
            Scale = 1.5f
        };
        var light = new LightRecord
        {
            FormId = placement.BaseFormId,
            Radius = 120,
            Color = 0x0033_2211,
            Flags = PlacedLight.NegativeFlag | PlacedLight.OffByDefaultFlag | PlacedLight.SpotLightFlag,
            FalloffExponent = 2.5f,
            Fov = 60f,
            Fade = 0.4f
        };

        var result = PlacedLight.TryBuild(placement, light);

        Assert.NotNull(result);
        var built = result.Value;
        Assert.Equal(placement.FormId, built.FormId);
        Assert.Equal(light.FormId, built.BaseFormId);
        Assert.Equal(new Vector3(10f, 20f, 30f), built.Position);
        Assert.Equal(180f, built.Radius);
        Assert.Equal(0x11 / 255f, built.Color.X, 5);
        Assert.Equal(0x22 / 255f, built.Color.Y, 5);
        Assert.Equal(0x33 / 255f, built.Color.Z, 5);
        Assert.Equal(2.5f, built.FalloffExponent);
        Assert.Equal(60f, built.FieldOfView);
        Assert.Equal(-0.4f, built.Intensity);
        Assert.True(built.IsInitiallyDisabled);
        Assert.Equal(light.Flags, built.Flags);

        // FNV's recovered dynamic-light path always creates an NiPointLight. Keep the parsed
        // spotlight fields as metadata, but do not invent a cone that the executable never uses.
        Assert.True(built.HasSpotFlag);
        var gpu = new GpuPointLight(built, Vector3.Zero);
        Assert.Equal(2.5f, gpu.AuthoredMetadata.X);
        Assert.Equal(60f, gpu.AuthoredMetadata.Y);
        Assert.Equal(light.Flags, gpu.AuthoredMetadata.Z);
        Assert.Equal(Vector4.Zero, gpu.Reserved);
    }

    [Fact]
    public void TryBuild_XespDisabledMarksOtherwiseEnabledLightDisabled()
    {
        var placement = Placement(0x101, 0x201, null);
        var light = new LightRecord { FormId = placement.BaseFormId, Radius = 64, Fade = 0.75f };

        var result = PlacedLight.TryBuild(placement, light, true);

        Assert.NotNull(result);
        Assert.True(result.Value.IsInitiallyDisabled);
        Assert.Equal(0.75f, result.Value.Intensity);
    }

    [Fact]
    public void TryBuild_FnvUsesBasePlusExtraRadiusAndIgnoresPlacementScale()
    {
        var placement = Placement(0x111, 0x211, null) with
        {
            Scale = 0.84f,
            Radius = -500f
        };
        var light = new LightRecord
        {
            FormId = placement.BaseFormId,
            Radius = 1500
        };

        var result = PlacedLight.TryBuild(
            placement,
            light,
            game: BethesdaGame.FalloutNewVegas);

        Assert.NotNull(result);
        Assert.Equal(1000f, result.Value.Radius);
    }

    [Fact]
    public void TryBuild_FnvExtraRadiusCanSupplyAnOtherwiseZeroBaseRadius()
    {
        var placement = Placement(0x112, 0x212, null) with
        {
            Scale = 4f,
            Radius = 30f
        };
        var light = new LightRecord
        {
            FormId = placement.BaseFormId,
            Radius = 0
        };

        var result = PlacedLight.TryBuild(
            placement,
            light,
            game: BethesdaGame.FalloutNewVegas);

        Assert.NotNull(result);
        Assert.Equal(30f, result.Value.Radius);
    }

    [Fact]
    public void TryBuild_ZeroRadiusReturnsNull()
    {
        var placement = Placement(0x102, 0x202, null);
        var light = new LightRecord { FormId = placement.BaseFormId, Radius = 0 };

        Assert.Null(PlacedLight.TryBuild(placement, light));
    }

    [Fact]
    public void TryBuild_ZeroFadeRetainsMetadataButAdvertisesNoEmission()
    {
        var placement = Placement(0x103, 0x203, null);
        var light = new LightRecord { FormId = placement.BaseFormId, Radius = 64, Fade = 0f };

        var result = Assert.IsType<PlacedLight>(PlacedLight.TryBuild(placement, light));

        Assert.False(result.HasEmission);
    }

    [Theory]
    [InlineData(0f, 100f, 1f)]
    [InlineData(50f, 100f, 0.75f)]
    [InlineData(100f, 100f, 0f)]
    [InlineData(150f, 100f, 0f)]
    [InlineData(10f, 0f, 0f)]
    public void RadialAttenuation_UsesRecoveredOneMinusDistanceSquaredCurve(
        float distance,
        float radius,
        float expected)
    {
        Assert.Equal(expected, PlacedLight.RadialAttenuation(distance, radius), 5);
    }

    [Fact]
    public void Selector_CapsByDistanceThenFormIdAndFiltersDisabledOrZeroIntensityLights()
    {
        var source = new[]
        {
            Emitter(1, new Vector3(0.1f, 0f, 0f), true),
            Emitter(2, new Vector3(0.2f, 0f, 0f), intensity: 0f),
            Emitter(30, Vector3.UnitX),
            Emitter(10, -Vector3.UnitX),
            Emitter(20, Vector3.UnitY)
        };
        var destination = new List<PlacedLight>();
        var scratch = new List<PlacedLight>();
        var enabledOverrides = new ReferenceEnabledOverrideStore();

        var clipped = PlacedLightSelector.AppendNearest(
            source,
            Vector3.Zero,
            2,
            enabledOverrides,
            false,
            destination,
            scratch);

        Assert.Equal(1, clipped);
        Assert.Collection(
            destination,
            first => Assert.Equal(10u, first.FormId),
            second => Assert.Equal(20u, second.FormId));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Selector_PerReferenceOverrideWinsOverAuthoredAndGlobalDisabledState(
        bool includeInitiallyDisabled)
    {
        const uint authoredEnabled = 0x10;
        const uint authoredDisabled = 0x20;
        const uint authoredSibling = 0x30;
        var source = new[]
        {
            Emitter(authoredEnabled, Vector3.UnitX),
            Emitter(authoredDisabled, Vector3.UnitY, true),
            Emitter(authoredSibling, Vector3.UnitZ, true)
        };
        var enabledOverrides = new ReferenceEnabledOverrideStore();
        enabledOverrides.Set(authoredEnabled, ReferenceEnabledOverride.Off);
        enabledOverrides.Set(authoredDisabled, ReferenceEnabledOverride.On);
        var destination = new List<PlacedLight>();

        var clipped = PlacedLightSelector.AppendNearest(
            source,
            Vector3.Zero,
            source.Length,
            enabledOverrides,
            includeInitiallyDisabled,
            destination,
            []);

        Assert.Equal(0, clipped);
        Assert.DoesNotContain(destination, static light => light.FormId == authoredEnabled);
        Assert.Contains(destination, static light => light.FormId == authoredDisabled);
        Assert.Equal(
            includeInitiallyDisabled,
            destination.Any(static light => light.FormId == authoredSibling));
    }

    /// <summary>
    ///     A flickering New Vegas lamp moves along its placement's turned and scaled axes and scales its brightness; a
    ///     steady lamp, and a game whose lamps were not read, keep the light as it is.
    /// </summary>
    [Fact]
    public void FlickeringLampMovesAlongItsAxesAndScalesItsBrightness()
    {
        var placement = new PlacedReference { FormId = 0x1234, X = 10f, Y = 20f, Z = 30f, RotZ = MathF.PI / 2f, Scale = 2f };
        var record = new LightRecord { FormId = 2, Radius = 100, Flags = LampFlicker.FlickerFlag, Fade = 0.8f };
        var light = PlacedLight.TryBuild(placement, record, game: BethesdaGame.FalloutNewVegas)!.Value;
        var moved = false;
        var dimmed = false;

        for (var seconds = 0d; seconds < 4d; seconds += 0.25d)
        {
            var moment = LampFlicker.At(BethesdaGame.FalloutNewVegas, record.Flags, light.Lamp, 0.8f, 0x1234, seconds);
            var now = light.At(BethesdaGame.FalloutNewVegas, seconds);
            var offset = now.Position - light.Position;

            Assert.Equal(0.8f * moment.Brightness, now.Intensity, 5);
            Assert.True(MathF.Abs(2f * moment.Offset.Length() - offset.Length()) < 1e-3f);
            Assert.Equal(light.Radius, now.Radius);
            moved |= offset.Length() > 0.01f;
            dimmed |= MathF.Abs(moment.Brightness - 1f) > 0.01f;
        }

        Assert.True(moved);
        Assert.True(dimmed);
        var steady = PlacedLight.TryBuild(placement, new LightRecord { FormId = 2, Radius = 100, Fade = 0.8f },
            game: BethesdaGame.FalloutNewVegas)!.Value;
        Assert.Equal(steady, steady.At(BethesdaGame.FalloutNewVegas, 1.5d));
        Assert.Equal(light, light.At(BethesdaGame.Morrowind, 1.5d));
    }

    /// <summary>
    ///     With a view's animations switched off a flickering lamp holds one moment of its flicker, below its set
    ///     brightness as in the game; a steady lamp, and a game whose lamps were not read, keep the light as it is.
    /// </summary>
    [Theory]
    [InlineData(LampFlicker.FlickerFlag)]
    [InlineData(LampFlicker.FlickerSlowFlag)]
    public void LampAtRestHoldsOneMomentOfItsFlickerBelowItsSetBrightness(uint flags)
    {
        var placement = new PlacedReference { FormId = 0x1234, X = 10f, Y = 20f, Z = 30f, Scale = 1f };
        var record = new LightRecord { FormId = 2, Radius = 100, Flags = flags, Fade = 0.8f };
        var light = PlacedLight.TryBuild(placement, record, game: BethesdaGame.FalloutNewVegas)!.Value;

        var rest = light.AtRest(BethesdaGame.FalloutNewVegas);

        Assert.InRange(rest.Intensity, 0.8f * 0.76f, 0.8f * 0.907f);
        Assert.True((rest.Position - light.Position).Length() < 4f * MathF.Sqrt(3f));
        Assert.Equal(rest, light.AtRest(BethesdaGame.FalloutNewVegas));
        Assert.Equal(light.Radius, rest.Radius);
        var steady = PlacedLight.TryBuild(placement, new LightRecord { FormId = 2, Radius = 100, Fade = 0.8f },
            game: BethesdaGame.FalloutNewVegas)!.Value;
        Assert.Equal(steady, steady.AtRest(BethesdaGame.FalloutNewVegas));
        Assert.Equal(light, light.AtRest(BethesdaGame.Morrowind));
    }

    [Fact]
    public void GpuPointLight_HasFourContiguousFloat4Fields()
    {
        Assert.Equal(64u, GpuPointLight.ByteSize);
        Assert.Equal(64, Marshal.SizeOf<GpuPointLight>());
        Assert.Equal(0, Marshal.OffsetOf<GpuPointLight>(nameof(GpuPointLight.PositionRadius)).ToInt32());
        Assert.Equal(16, Marshal.OffsetOf<GpuPointLight>(nameof(GpuPointLight.ColorIntensity)).ToInt32());
        Assert.Equal(32, Marshal.OffsetOf<GpuPointLight>(nameof(GpuPointLight.AuthoredMetadata)).ToInt32());
        Assert.Equal(48, Marshal.OffsetOf<GpuPointLight>(nameof(GpuPointLight.Reserved)).ToInt32());
    }

    [Fact]
    public void WorldRenderCache_BakesMeshlessAndModeledLightsAsEmittersButOnlyModeledAsGeometry()
    {
        const uint baseLightId = 0x500;
        var meshless = Placement(0x301, baseLightId, null);
        var modeled = Placement(0x302, baseLightId, "meshes\\lights\\fixture.nif");
        var cell = new CellRecord
        {
            FormId = 0x300,
            Flags = 0x01,
            PlacedObjects = [meshless, modeled]
        };
        var cache = new WorldRenderCache
        {
            LightIndex = new Dictionary<uint, LightRecord>
            {
                [baseLightId] = new() { FormId = baseLightId, Radius = 256, Color = 0x00ff_ffff }
            }
        };

        var geometry = cache.GetPlacementList(cell);
        var emitters = cache.GetPlacedLights(cell);

        var rendered = Assert.Single(geometry);
        Assert.Equal(modeled.FormId, rendered.FormId);
        Assert.Collection(
            emitters,
            first => Assert.Equal(meshless.FormId, first.FormId),
            second => Assert.Equal(modeled.FormId, second.FormId));
    }

    private static PlacedReference Placement(uint formId, uint baseFormId, string? modelPath)
    {
        return new PlacedReference
        {
            FormId = formId,
            BaseFormId = baseFormId,
            RecordType = "REFR",
            ModelPath = modelPath,
            Scale = 1f
        };
    }

    private static PlacedLight Emitter(
        uint formId,
        Vector3 position,
        bool disabled = false,
        float intensity = 1f)
    {
        return new PlacedLight(
            formId,
            0x900 + formId,
            position,
            100f,
            Vector3.One,
            1f,
            0f,
            intensity,
            0,
            disabled);
    }
}