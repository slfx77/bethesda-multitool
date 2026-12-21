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
            "Vector3.Normalize(Vector3.Cross(leafUp, leafRight)));",
            "_water.SetWaterReflection(null, 0, 0);",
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
            "float3 SampleSkyReflection(float2 screenPos, float3 N, float3 R)",
            "if (WaterViewIsOrthographic())",
            "skyRay = reflect(WaterOrthographicForward(), float3(0.0, 0.0, 1.0));",
            "skyRay.xy += N.xy * asfloat(uWaterReflection.w) * kMirrorUvToRaySlope;",
            "float3 gradient = lerp(uSkyHorizon.rgb, uSkyTopSkyEnabled.rgb, saturate(skyRay.z));",
            "uv += N.xy * asfloat(uWaterReflection.w);");
        // 2 tan(30 degrees), the live view's 60 degree vertical field of view.
        Assert.Equal(1.1547, 2 * Math.Tan(Math.PI / 6), 1e-4);
    }

    [Fact]
    public void TheExportClearsTheLiveWindowsReflectionBeforeItsWater()
    {
        var export = SourceContract.ReadAppSource("WorldView3DControl.Export3D.cs");

        SourceContract.AssertOrder(export,
            "_water.SetWaterReflection(null, 0, 0);",
            "_water.RenderAtTime(viewProj, cylinder, default, 0f, isPerspectiveProjection: false);");
    }
}
