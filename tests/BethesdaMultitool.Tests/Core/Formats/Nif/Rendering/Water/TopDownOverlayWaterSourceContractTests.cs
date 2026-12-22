using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Water;

/// <summary>
///     Pins the 2D map's Rendered models overlay water and light (sweep items R1 and R2, owner decisions of
///     December 2). The overlay hands its water its OWN scene depth through a dedicated early slot under the read-only
///     DSV, the water reads that depth as the orthographic depth it is and sees every pixel along the view, the
///     blended references split around the water, the light is the map's at its hour (not the 3D view's toggles),
///     and no water is drawn for a game whose water is not read or where no ground depth is drawn. App code is not
///     compiled in this project, so these are source contracts; the depth arithmetic itself is pinned in
///     TopDownViewProjBuilderTests.
/// </summary>
public sealed class TopDownOverlayWaterSourceContractTests
{
    [Fact]
    public void OverlayHandsTheWaterItsOwnDepthAndSplitsTheBlendsAroundIt()
    {
        var topDown = SourceContract.ReadAppSource("WorldView3DControl.TopDown.cs");

        SourceContract.AssertOrder(topDown,
            "_topDownWaterDepth.TryPrepare(_gpu12!, target, out waterDepthIndex)",
            "recorder.BeginFrame();",
            "target.TonemapSettings = tonemap;",
            "followViewToggles: false);",
            "_references.SetTransparencyStreamActive(false);",
            "_references.SetSceneDepth(NoDepthSrv,",
            "deferBlended: true,",
            "_references.RenderBlendedDeferredBelowWater(_water, cylinder.Position.Z);",
            "_topDownWaterDepth.TryBeginWaterPass(cmd, target)",
            "_water.SetOrthographicSceneDepth(waterDepthIndex, depthRange.ZNear, depthRange.ZFar,",
            "_water.SetWaterReflection(null, 0, 0);",
            "_water.RenderAtTime(viewProj, cylinder, default, 0f, isPerspectiveProjection: false);",
            "_topDownWaterDepth.EndWaterPass(cmd, target);",
            "_water.SetSceneDepth(NoDepthSrv, topDownInputs.CameraNearPlane, _camera.FarPlane);",
            "_references.RenderBlendedDeferredAtOrAboveWater(_water, cylinder.Position.Z);",
            "_topDownWaterDepth.Restore(cmd, target);",
            "target.RecordReadback(recorder);",
            "_topDownWaterDepth.Restore(recorder.CommandList, target);",
            "recorder.EndFrame();");
        Assert.DoesNotContain("deferBlended: false", topDown, StringComparison.Ordinal);
        Assert.Contains("_references.RenderBlendedDeferred();", topDown, StringComparison.Ordinal);
        // Never the capture slot: an overlay list can still be in flight while a capture rewrites it.
        Assert.DoesNotContain("_captureDepthSrv", topDown, StringComparison.Ordinal);
    }

    [Fact]
    public void OverlayHandsTheWaterItsOrthographicRangeAndForward()
    {
        var topDown = SourceContract.ReadAppSource("WorldView3DControl.TopDown.cs");

        Assert.Contains("depthRange = (tri.ZNear, tri.ZFar);", topDown, StringComparison.Ordinal);
        Assert.Contains("depthRange = TopDownViewProjBuilder.DepthRange(ceilingClipZ);", topDown,
            StringComparison.Ordinal);
        Assert.Contains("_topDownWaterDepth.SampleCount, sceneCameraForward);", topDown, StringComparison.Ordinal);
    }

    [Fact]
    public void OverlayDepthSlotIsReservedEarlyAndForgottenWithTheHeap()
    {
        var lifecycle = SourceContract.ReadAppSource("WorldView3DControl.Lifecycle.cs");
        SourceContract.AssertOrder(lifecycle,
            "_depthSrv ??= _cbvSrvUavHeap12.AllocatePersistent();",
            "_captureDepthSrv ??= _cbvSrvUavHeap12.AllocatePersistent();",
            "_topDownWaterDepth.Reserve(_cbvSrvUavHeap12);");

        var device = SourceContract.ReadAppSource("WorldView3DControl.Device.cs");
        SourceContract.AssertOrder(device, "_cbvSrvUavHeap12?.Dispose();", "_topDownWaterDepth.Forget();");
        // A 3D view never laid out has no surface, so the overlay reserves the slot itself before its first use.
        SourceContract.AssertOrder(SourceContract.ReadAppSource("WorldView3DControl.TopDown.cs"),
            "_topDownWaterDepth.Reserve(_cbvSrvUavHeap12!);",
            "_topDownWaterDepth.TryPrepare(_gpu12!, target, out waterDepthIndex)");

        var depth = SourceContract.ReadAppSource("TopDownWaterDepth.cs");
        // The view is written once per target (an earlier overlay list may still read the slot), over the
        // MAX-resolved single-sample copy on MSAA, which the pass resolves before the water reads it.
        SourceContract.AssertOrder(depth,
            "if (!ReferenceEquals(_viewTarget, target))",
            "target.TryEnsureResolvedDepthResource()",
            "gpu.Device.CreateShaderResourceView(depthResource, srvDesc, slot.Cpu);");
        SourceContract.AssertOrder(depth,
            "public bool TryBeginWaterPass(",
            "if (_viewUsesResolvedCopy && !target.TryRecordDepthMaxResolve(cmd))",
            "target.BindColorReadOnlyDepth(cmd);");
        SourceContract.AssertOrder(depth,
            "public void EndWaterPass(",
            "cmd.ResourceBarrierTransition(target.DepthResource, SampledDepthState, ResourceStates.DepthWrite);",
            "target.Rebind(cmd);");
        SourceContract.AssertOrder(depth,
            "public void Restore(",
            "EndWaterPass(cmd, target);",
            "target.RestoreResolvedDepth(cmd);");
    }

    [Fact]
    public void WaterShadersReadAnOrthographicViewAsOne()
    {
        var common = SourceContract.ReadShaderSource("water_common.hlsli");
        Assert.Contains("return any(uReflectionParams.yzw != 0u);", common, StringComparison.Ordinal);
        SourceContract.AssertOrder(common,
            "float LinearizeDepth(float ndcZ, float near, float far)",
            "if (WaterViewIsOrthographic())",
            "return near + (1.0 - ndcZ) * (far - near);",
            "return (near * far) / max(near + ndcZ * (far - near), 1e-4);");
        SourceContract.AssertOrder(common,
            "float3 WaterEyeVector(float3 worldPos)",
            "return -asfloat(uReflectionParams.yzw);",
            "return uCamPosTime.xyz - worldPos;");
        SourceContract.AssertOrder(common,
            "float3 WaterScenePoint(float3 worldPos, float sceneDist, float waterDist)",
            "return worldPos + WaterOrthographicForward() * (sceneDist - waterDist);",
            "return uCamPosTime.xyz + (worldPos - uCamPosTime.xyz) * rayScale;");
        SourceContract.AssertOrder(common,
            "float WaterVerticalColumn(float column, float3 worldPos, float waterDist)",
            "return column * abs(WaterOrthographicForward().z);",
            "return column * abs(worldPos.z - uCamPosTime.z) / max(waterDist, 1e-3);");

        foreach (var name in new[] { "water_fnv.frag.hlsl", "water_oblivion.frag.hlsl" })
        {
            var shader = SourceContract.ReadShaderSource(name);
            Assert.Contains("float3 eye = WaterEyeVector(input.vWorldPos);", shader, StringComparison.Ordinal);
            Assert.DoesNotContain("float3 eye = uCamPosTime.xyz - input.vWorldPos;", shader,
                StringComparison.Ordinal);
        }

        Assert.Contains("float3 scenePoint = WaterScenePoint(input.vWorldPos, sceneDist, waterDist);",
            SourceContract.ReadShaderSource("water_fnv.frag.hlsl"), StringComparison.Ordinal);
        Assert.Contains("float verticalColumn = WaterVerticalColumn(column, input.vWorldPos, waterDist);",
            SourceContract.ReadShaderSource("water_oblivion.frag.hlsl"), StringComparison.Ordinal);
    }

    [Fact]
    public void WaterRendererCarriesTheOrthographicLaneOnlyUntilTheNextPerspectiveBinding()
    {
        var renderer = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12", "WaterRenderer12.cs");

        var setSceneDepth = SourceContract.Extract(renderer,
            "public void SetSceneDepth(", "public void SetOrthographicSceneDepth(");
        Assert.Contains("_depthOrthographicForward = Vector3.Zero;", setSceneDepth, StringComparison.Ordinal);
        var orthographic = SourceContract.Extract(renderer, "public void SetOrthographicSceneDepth(", "/// <summary>");
        SourceContract.AssertOrder(orthographic,
            "SetSceneDepth(depthBindlessIndex, near, far, sampleCount);",
            "_depthOrthographicForward = viewForward * framingDistance;");
        // The 2D map's overlay leaves the framing distance at one unit: its ripples fade by its own zoom.
        Assert.Contains("Vector3 viewForward, float framingDistance = 1f)", orthographic, StringComparison.Ordinal);

        // Every uniform fill uploads the lane (uReflectionParams.yzw, the former padding).
        Assert.Equal(
            SourceContract.CountOccurrences(renderer, "new WaterFrameUniforms"),
            SourceContract.CountOccurrences(renderer, "OrthographicForwardZ = _depthOrthographicForward.Z,"));
        Assert.DoesNotContain("ReflectionPad", renderer, StringComparison.Ordinal);
    }

    [Fact]
    public void OverlayLightingAndSkyFollowTheMapNotTheThreeDViewToggles()
    {
        var frame = SourceContract.ReadAppSource("WorldView3DControl.Frame.cs");
        var bind = SourceContract.Extract(frame,
            "private void BindAtmosphereConstants(", "private void ResetShadowPassTelemetry()");
        Assert.Contains("bool followViewToggles = true)", bind, StringComparison.Ordinal);
        Assert.Contains("var lightingOn = enableLighting && (_showLighting || !followViewToggles);", bind,
            StringComparison.Ordinal);
        // The overlay's water reflects the sky only when the map is lit, as the 2D water does (MapWaterLook's unlit
        // sky with Lighting off): one rule for both tiers. Near miss: the sky on whatever the map's switch says.
        Assert.Contains(
            "var waterSkyReflectionEnabled = (followViewToggles ? _showSky : enableLighting) && _selectedInterior is null;",
            bind, StringComparison.Ordinal);

        var topDown = SourceContract.ReadAppSource("WorldView3DControl.TopDown.cs");
        var bindCall = SourceContract.Extract(topDown,
            "BindAtmosphereConstants(cmd, recorder.FrameIndex, topDownInputs.World", "target.Bind(cmd);");
        Assert.Contains("enableLighting: enableLighting, gameHourOverride: gameHour", bindCall,
            StringComparison.Ordinal);
        Assert.Contains("tonemapOverride: tonemap", bindCall, StringComparison.Ordinal);
        Assert.Contains("followViewToggles: false", bindCall, StringComparison.Ordinal);

        // The overlay is shown through the plain clamp, as the map's ground is (MapGroundLight runs no image space).
        // Near miss (owner report of December 18): the weather's image space tinted the meshes and not the ground.
        var overlay = SourceContract.Extract(topDown, "_topDownWaterDepth.TryPrepare(", "target.Bind(cmd);");
        SourceContract.AssertOrder(overlay, "var tonemap = GpuTonemapSettings.ClampDefaults;",
            "target.TonemapSettings = tonemap;");
        Assert.DoesNotContain("ResolveTonemapSettings(", overlay, StringComparison.Ordinal);
    }

    [Fact]
    public void MapLightingIsOnByDefaultAndEveryHourChangeRedrawsTheOverlay()
    {
        var lighting = SourceContract.ReadAppSource("WorldMapControl.Lighting.cs");
        Assert.Contains("private bool _gameLightingEnabled = true;", lighting, StringComparison.Ordinal);
        var timeChanged = SourceContract.Extract(lighting,
            "private void LightingPanel_TimeChanged(", "private void LightingPanel_WeatherChanged(");
        // At the method body's own indent: outside the lit-only ground rebuild.
        Assert.Contains("\n        InvalidateTopDownOverlay();", timeChanged, StringComparison.Ordinal);
        var weatherChanged = SourceContract.Extract(lighting,
            "private void LightingPanel_WeatherChanged(", "CurrentHillshadeZScale");
        Assert.Contains("_gameWeather = selection.IsClimateDefault ? null : selection.Weather;", weatherChanged,
            StringComparison.Ordinal);
        Assert.Contains("\n        InvalidateTopDownOverlay();", weatherChanged, StringComparison.Ordinal);

        // The live overlay is lit by the map's switch, hour and weather; the export's by its own Lighting rows.
        var live = SourceContract.ReadAppSource("WorldMapControl.TopDown.cs");
        Assert.Contains("enableLighting: _gameLightingEnabled, gameHour: _gameHour,", live, StringComparison.Ordinal);
        Assert.Contains("var mapWeather = interiorCellFormId is null ? CurrentMapWeather() : null;", live,
            StringComparison.Ordinal);
        Assert.Contains("mapWeather: mapWeather);", live, StringComparison.Ordinal);
        var export = SourceContract.ReadAppSource("WorldMapControl.Export.cs");
        Assert.Contains("enableLighting: req.LightingEnabled, gameHour: req.LightingHour,", export,
            StringComparison.Ordinal);
        Assert.Contains("mapWeather: MapWeatherFor(req.LightingWeather));", export, StringComparison.Ordinal);
        Assert.Contains("var shading = TerrainShadingFor(exportGroundLight, req.ShadedRelief);", export,
            StringComparison.Ordinal);
        Assert.DoesNotContain("CurrentWaterLook()", export, StringComparison.Ordinal);
    }

    [Fact]
    public void TheMapsWeatherReplacesTheThreeDViewsWeatherOnlyWhenGiven()
    {
        // Owner request of December 18: the overlay takes the 2D map's weather. Null keeps the 3D view's selection
        // (the profilers' route), so the interface default and the atmosphere fallback must both stay.
        var contract = SourceContract.ReadAppSource("ITopDownSceneRenderer.cs");
        Assert.Contains("WeatherRecord? mapWeather = null);", contract, StringComparison.Ordinal);
        var bindCall = SourceContract.Extract(SourceContract.ReadAppSource("WorldView3DControl.TopDown.cs"),
            "BindAtmosphereConstants(cmd, recorder.FrameIndex, topDownInputs.World", "target.Bind(cmd);");
        Assert.Contains("weatherOverride: mapWeather,", bindCall, StringComparison.Ordinal);
        var atmosphere = SourceContract.ReadAppSource("WorldView3DControl.Atmosphere.cs");
        Assert.Contains(
            "var weather = weatherOverride is not null\n", atmosphere, StringComparison.Ordinal);
        Assert.Contains("WeatherTransitionSelectionResolver.Atomic(weatherOverride, \"map-weather\", false)", atmosphere,
            StringComparison.Ordinal);
        Assert.Contains(": ResolveSelectedWeatherTransition(world);", atmosphere, StringComparison.Ordinal);
    }

    [Fact]
    public void OverlayDrawsNoWaterWhereTheWaterIsNotReadOrNoGroundDepthIsDrawn()
    {
        var topDown = SourceContract.ReadAppSource("WorldView3DControl.TopDown.cs");
        SourceContract.AssertOrder(topDown,
            "var terrainDepthEnabled = includeTerrainColor",
            ": ZenithWater.NotReadReason(waterGame)",
            "?? (terrainDepthEnabled ? null : TopDownWaterNeedsGroundDepthReason);",
            "var drawWater = showWater && _water is not null && waterNotDrawnReason is null;",
            "if (drawWater && _water is not null)",
            "waterNotDrawnReason, groundCellsPending, referencesAbandoned, referencesToShow);");

        var contract = SourceContract.ReadAppSource("ITopDownSceneRenderer.cs");
        Assert.Contains("string? WaterNotDrawnReason = null,", contract, StringComparison.Ordinal);
        var map = SourceContract.ReadAppSource("WorldMapControl.TopDown.cs");
        Assert.Contains("if (render.WaterNotDrawnReason is { } waterNote)", map, StringComparison.Ordinal);
    }
}
