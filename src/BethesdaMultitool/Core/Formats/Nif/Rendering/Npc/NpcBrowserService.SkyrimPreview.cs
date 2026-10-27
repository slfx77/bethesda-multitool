// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;

internal sealed partial class NpcBrowserService
{
    // Resolved before the service is published. No plugin mapping or selected-view lifetime is borrowed.
    private readonly OriginalSkyrimWeaponAdjustmentMultiplierResolution? _originalSkyrimMultiplier;

    /// <summary>Prepares the composed actor's inputs from its exact assembly biped and retained setting proof.</summary>
    internal OriginalSkyrimPreviewContextResult ResolveOriginalSkyrimPreviewContext(
        NpcCompositionPlan plan, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        cancellationToken.ThrowIfCancellationRequested();
        if (_originalSkyrimMultiplier is null)
        {
            return new(null, "Original Skyrim preview pose requires the retained selected plugin GMST evidence; no multiplier is inferred.");
        }
        if (plan.OriginalSkyrimBiped is not { } biped)
        {
            return new(null, "Original Skyrim preview pose requires an original Skyrim composition plan.");
        }
        return OriginalSkyrimPreviewContextPreparation.Prepare(plan, biped, _originalSkyrimMultiplier, cancellationToken);
    }
}
