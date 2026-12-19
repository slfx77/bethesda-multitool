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

    [Fact]
    public void TheExportClearsTheLiveWindowsReflectionBeforeItsWater()
    {
        var export = SourceContract.ReadAppSource("WorldView3DControl.Export3D.cs");

        SourceContract.AssertOrder(export,
            "_water.SetWaterReflection(null, 0, 0);",
            "_water.RenderAtTime(viewProj, cylinder, default, 0f, isPerspectiveProjection: false);");
    }
}
