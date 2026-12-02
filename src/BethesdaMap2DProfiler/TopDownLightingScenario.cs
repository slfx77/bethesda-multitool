using BethesdaMultitool;
using BethesdaMultitool.Core.Diagnostics;
using Microsoft.UI.Dispatching;

namespace BethesdaMap2DProfiler;

/// <summary>
///     Same-geometry A/B gate for the 2D lighting control: the default lit noon, the diagnostic flat shade, and lit
///     midnight must retain geometry coverage while producing materially different pixels and luma.
/// </summary>
internal sealed class TopDownLightingScenario : TopDownScenarioBase
{
    internal TopDownLightingScenario() : base("topdown-lighting")
    {
    }

    public override async Task RunAsync(WorldMapControl control, DispatcherQueue queue)
    {
        await PrepareExteriorAsync(control, queue);

        // The map is lit at noon by default (owner decision of December 2). This initial converged capture is frame A.
        var noon = await WaitForQuiescentAsync(
            control, queue,
            IsConverged,
            ConvergenceTimeout,
            "default noon overlay convergence");
        AssertNonempty(noon, "default noon overlay");
        AssertReferenceGeometry(noon, "default noon overlay");
        LogSnapshot("lighting-on-hour-12", noon);

        await UiAsync(queue, () => control.Profiler_SetLighting(false, 12f));
        var flat = await WaitForNewConvergedRenderAsync(
            control, queue, noon, "diagnostic flat-shade overlay");
        AssertNonempty(flat, "diagnostic flat-shade overlay");
        AssertReferenceGeometry(flat, "diagnostic flat-shade overlay");
        AssertStableGeometryCoverage(noon, flat, "enabled noon -> lighting off");
        AssertMaterialColorChange(noon, flat, "enabled noon -> lighting off");
        LogSnapshot("lighting-off", flat);

        await UiAsync(queue, () => control.Profiler_SetLighting(true, 0f));
        var midnight = await WaitForNewConvergedRenderAsync(
            control, queue, flat, "enabled-midnight overlay");
        AssertNonempty(midnight, "enabled-midnight overlay");
        AssertReferenceGeometry(midnight, "enabled-midnight overlay");
        AssertStableGeometryCoverage(flat, midnight, "lighting off -> enabled midnight");
        AssertStableGeometryCoverage(noon, midnight, "enabled noon -> enabled midnight");
        AssertMaterialColorChange(flat, midnight, "lighting off -> enabled midnight");
        AssertMaterialColorChange(noon, midnight, "enabled noon -> enabled midnight");
        LogSnapshot("lighting-on-hour-00", midnight);

        Logger.Instance.Info(
            "Scenario(topdown-lighting): PASS — same geometry retained stable coverage while " +
            "noon/off/midnight hashes and mean luma changed materially.");
    }
}
