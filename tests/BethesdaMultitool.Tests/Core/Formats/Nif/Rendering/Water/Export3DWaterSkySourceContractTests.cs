using BethesdaMultitool.Core.WorldData.Water;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Water;

/// <summary>
///     The 3D export's water reflects the sky like the 2D map's overlay (owner report of December 19: an orthographic
///     export's water came out near black at REPCONN). The export turns the sky dome off, since a parallel view never
///     shows it, and with this view's Sky toggle that also turned the water's sky reflection off.
/// </summary>
public sealed class Export3DWaterSkySourceContractTests
{
    [Fact]
    public void TheExportBindsItsOwnLightingSoLitWaterReflectsTheSky()
    {
        var export = SourceContract.ReadAppSource("WorldView3DControl.Export3D.cs");

        SourceContract.AssertOrder(export,
            "_showSky = false;",
            "BindAtmosphereConstants(",
            "enableLighting: opts.EnableLighting,",
            "followViewToggles: false);");
        Assert.DoesNotContain("enableFog: false, enableLighting: true,", export, StringComparison.Ordinal);

        // The sky lane follows the call's lighting once the view's toggles are not followed.
        var frame = SourceContract.ReadAppSource("WorldView3DControl.Frame.cs");
        Assert.Contains(
            "var waterSkyReflectionEnabled = (followViewToggles ? _showSky : enableLighting) && _selectedInterior is null;",
            frame, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Owner report of December 21: the export's water looked drawn fully opaque, its surface pattern far stronger
    ///     than in the 3D view. With no scene depth each water shader takes its no-depth branch and writes alpha 1; the
    ///     export now hands its water its own orthographic depth slot, as the 2D map's overlay does, for the games and
    ///     ground the overlay draws its water over, and returns the depth and the water's lane afterwards.
    /// </summary>
    [Fact]
    public void TheExportHandsItsWaterItsOwnOrthographicDepth()
    {
        var export = SourceContract.ReadAppSource("WorldView3DControl.Export3D.cs");

        Assert.Contains("private readonly TopDownWaterDepth _export3DWaterDepth = new();", export, StringComparison.Ordinal);
        Assert.Contains("opts.ShowWater && opts.ShowTerrain && _water is not null &&", export, StringComparison.Ordinal);
        Assert.Contains("ZenithWater.IsRead(_data?.Game ?? Core.Games.BethesdaGame.Unknown);", export,
            StringComparison.Ordinal);
        SourceContract.AssertOrder(export,
            "_export3DWaterDepth.TryPrepare(_gpu12!, target, out waterDepthIndex)",
            "recorder.BeginFrame();",
            "if (opts.ShowTerrain) _terrain!.Render(viewProj, cylinder);",
            "_references.RenderBlendedDeferredBelowWater(_water, exportInputs.CameraPosition.Z);",
            "_export3DWaterDepth.TryBeginWaterPass(cmd, target)",
            "_water.SetOrthographicSceneDepth(waterDepthIndex, OrthoViewProjBuilder.DepthRange.ZNear,",
            "OrthoViewProjBuilder.DepthRange.ZFar, _export3DWaterDepth.SampleCount,",
            "Vector3.Normalize(Vector3.Cross(leafUp, leafRight)), mirroredSky.FramingDistance);",
            "_water.SetWaterReflection(waterMirrorsSky ?",
            "_water.RenderAtTime(viewProj, cylinder, default, 0f, isPerspectiveProjection: false);",
            "_export3DWaterDepth.EndWaterPass(cmd, target);",
            "_water.SetSceneDepth(NoDepthSrv, exportInputs.CameraNearPlane, _camera.FarPlane);",
            "_references.RenderBlendedDeferredAtOrAboveWater(_water, exportInputs.CameraPosition.Z);",
            "_export3DWaterDepth.Restore(cmd, target);",
            "target.RecordReadback(recorder);",
            "_export3DWaterDepth.Restore(recorder.CommandList, target);",
            "recorder.EndFrame();");
        // Never the overlay's or the capture's slot: their lists can be in flight while an export rewrites its own.
        Assert.DoesNotContain("_topDownWaterDepth", export, StringComparison.Ordinal);
        Assert.DoesNotContain("_captureDepthSrv", export, StringComparison.Ordinal);

        var lifecycle = SourceContract.ReadAppSource("WorldView3DControl.Lifecycle.cs");
        Assert.Contains("_export3DWaterDepth.Reserve(_cbvSrvUavHeap12);", lifecycle, StringComparison.Ordinal);
        var device = SourceContract.ReadAppSource("WorldView3DControl.Device.cs");
        Assert.Contains("_export3DWaterDepth.Forget();", device, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Owner report of December 21: the surface pattern of the export's water was far stronger than in the 3D view.
    ///     With no mirrored target a parallel view reflects the sky along the flat surface's mirror direction, moved by a
    ///     ripple only as far as it moves the live view's lookup (the 0.04 of a screen WaterRenderer12 uploads), not along
    ///     the ripple's own reflection, which swung toward the horizon colour on every wave.
    /// </summary>
    [Fact]
    public void AParallelViewsRipplesMoveTheReflectedSkyOnlyAsFarAsTheLiveViews()
    {
        var common = SourceContract.ReadShaderSource("water_common.hlsli");

        SourceContract.AssertOrder(common,
            "bool WaterViewIsOrthographic()",
            "static const float kMirrorUvToRaySlope = 1.1547;",
            "float3 SampleSkyReflection(float2 screenPos, float3 N, float3 R, float2 worldXY)",
            "if (WaterViewIsOrthographic())",
            "skyRay = reflect(WaterOrthographicForward(), float3(0.0, 0.0, 1.0));",
            "skyRay.xy += N.xy * asfloat(uWaterReflection.w) * kMirrorUvToRaySlope;",
            "float3 gradient = lerp(uSkyHorizon.rgb, uSkyTopSkyEnabled.rgb, saturate(skyRay.z));",
            "uv += N.xy * asfloat(uWaterReflection.w);");
        // 2 tan(30 degrees), the live view's 60 degree vertical field of view.
        Assert.Equal(1.1547, 2 * Math.Tan(Math.PI / 6), 1e-4);
    }

    /// <summary>
    ///     Owner report of December 22: the isometric export's water was barely visible, one flat color with no sky in it.
    ///     Each tile draws the sky its water mirrors, through the camera that frames the same picture, with the live
    ///     route's own pass; and the ripples fade with that camera's distance.
    /// </summary>
    [Fact]
    public void TheExportsWaterMirrorsTheSkyOfTheCameraThatFramesThePicture()
    {
        var button = SourceContract.ReadAppSource("WorldView3DControl.ExportButton.cs");
        SourceContract.AssertOrder(button,
            "OrthoViewProjBuilder.BuildViewProjTile(",
            "new ExportTileMirroredSky(",
            "OrthoViewProjBuilder.BuildFramingSkyViewProjTile(",
            "ti, tj, plan.Cols, plan.Rows, OrthoSkyFarPlane)",
            "OrthoViewProjBuilder.FramingDistance(plan.OrthoHalfHeight, plan.Aspect)");

        var export = SourceContract.ReadAppSource("WorldView3DControl.Export3D.cs");
        SourceContract.AssertOrder(export,
            "target.Bind(cmd);",
            "var waterMirrorsSky = waterDepthReady && opts.EnableLighting && TryRenderCaptureWaterReflection(",
            "cmd, mirroredSky.ViewProj,",
            "target, exportInputs.World, (leafRight, leafUp));",
            "if (opts.ShowTerrain) _terrain!.Render(viewProj, cylinder);");

        var common = SourceContract.ReadShaderSource("water_common.hlsli");
        SourceContract.AssertOrder(common,
            "return normalize(asfloat(uReflectionParams.yzw));",
            "return -asfloat(uReflectionParams.yzw);",
            "return WaterViewIsOrthographic() ? length(eye) : length(eye.xy);");
        Assert.Contains("(8192.0 - WaterRippleDistance(eye)) / 4096.0", SourceContract.ReadShaderSource("water_fnv.frag.hlsl"),
            StringComparison.Ordinal);
        Assert.Contains("1.0 - WaterRippleDistance(eye) * 0.0001220703125",
            SourceContract.ReadShaderSource("water_oblivion.frag.hlsl"), StringComparison.Ordinal);
    }

    /// <summary>
    ///     Without its mirrored sky (the 2D map's overlay, or an export with Water Reflections off) a parallel body hands
    ///     its water the clouds of the weather that lights it, and the shader lays them on the world with the 2D map's own
    ///     numbers.
    /// </summary>
    [Fact]
    public void AParallelViewsWaterMirrorsTheWeathersCloudsWhereTheMapLaysThem()
    {
        var export = SourceContract.ReadAppSource("WorldView3DControl.Export3D.cs");
        SourceContract.AssertOrder(export,
            "_water.SetWaterReflection(waterMirrorsSky ?",
            "BindMirroredClouds(exportInputs.World, null, _gameHour);",
            "_water.RenderAtTime(viewProj, cylinder, default, 0f, isPerspectiveProjection: false);");
        var overlay = SourceContract.ReadAppSource("WorldView3DControl.TopDown.cs");
        SourceContract.AssertOrder(overlay,
            "BindMirroredClouds(topDownInputs.World, mapWeather, gameHour);",
            "_water.RenderAtTime(viewProj, cylinder, default, 0f, isPerspectiveProjection: false);");

        var common = SourceContract.ReadShaderSource("water_common.hlsli");
        SourceContract.AssertOrder(common,
            "uint4 uOblivionDisplacement;",
            "uint4 uCloudSheets;",
            "float4 uCloudSheetTints[4];",
            "float3 MirrorCloudSheets(float3 sky, float2 worldXY, float2 slope)",
            "if (WaterViewIsOrthographic())",
            "gradient = MirrorCloudSheets(gradient, worldXY, N.xy);");

        var map = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "WorldData", "Water", "MapWaterClouds.cs");
        Assert.Equal(57344f, MapWaterClouds.SheetSpan);
        Assert.Contains("static const float kCloudSheetSpan = 57344.0;", common, StringComparison.Ordinal);
        Assert.Contains("CopySpan = SheetSpan * 0.61f;", map, StringComparison.Ordinal);
        Assert.Contains("static const float kCloudCopySpan = 34979.84;", common, StringComparison.Ordinal);
        Assert.Equal(34979.84, 57344 * 0.61, 1e-6);
        Assert.Contains("CopyShare = 0.4f;", map, StringComparison.Ordinal);
        Assert.Contains("static const float kCloudCopyShare = 0.4;", common, StringComparison.Ordinal);
        Assert.Contains("CopyAxis = new(MathF.Cos(0.7f), MathF.Sin(0.7f));", map, StringComparison.Ordinal);
        Assert.Contains("float2(0.764842187, 0.644217687)", common, StringComparison.Ordinal);
        Assert.Equal(0.764842187, Math.Cos(0.7), 1e-8);
        Assert.Equal(0.644217687, Math.Sin(0.7), 1e-8);
        Assert.Contains("RippleShift = 1100f;", map, StringComparison.Ordinal);
        Assert.Contains("static const float kCloudRippleShift = 1100.0;", common, StringComparison.Ordinal);
        Assert.Contains("(MathF.Log2(pixelsPerCell) - 2.6f) / 1.4f", map, StringComparison.Ordinal);
        Assert.Contains("(log2(4096.0 / unitsPerPixel) - 2.6) / 1.4", common, StringComparison.Ordinal);
    }

    [Fact]
    public void TheExportNeverMirrorsTheLiveWindowsSky()
    {
        var export = SourceContract.ReadAppSource("WorldView3DControl.Export3D.cs");

        SourceContract.AssertOrder(export,
            "_water.SetWaterReflection(waterMirrorsSky ? _waterReflectionSrv!.Value.BindlessIndex : null,",
            "(uint)target.Width, (uint)target.Height);",
            "_water.RenderAtTime(viewProj, cylinder, default, 0f, isPerspectiveProjection: false);");
    }
}
