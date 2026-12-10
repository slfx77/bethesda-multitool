// SPDX-License-Identifier: 0BSD

using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool;

/// <summary>
///     Builds, on the calling warm-up thread, the window-independent pipelines every first native viewer scene
///     builds, and releases them there at once: the display family (<see cref="GpuTonemapPass12" />, made by each
///     swap-chain surface) and the base reference families (<see cref="ReferencePipelineFactory12" />, made per game
///     by the viewer context). Nothing built here is handed over: these objects refuse use from any thread but their
///     creator, and the tonemap pass belongs to one surface. What stays is in the existing process-wide caches the
///     viewer reads when it builds its own: the DXBC cache of <see cref="GpuShaderCompiler12" /> and the display
///     driver's pipeline cache, which outlives the released pipelines (and their device).
/// </summary>
/// <remarks>
///     Every object is built from the same constructors, arguments and device the viewer uses, so the viewer's own
///     pipelines, and its pictures, are unchanged; only their build time is. No command is recorded or submitted:
///     both constructors create pipelines, two 1x1 history textures and descriptor heaps, nothing else, so release
///     needs no GPU wait.
/// </remarks>
internal static class BethesdaViewerDriverPipelineWarmer
{
    /// <summary>
    ///     The game whose factory builds every base reference family without a FALLOUT_VIEWER_* override: the base
    ///     opaque, alpha-to-coverage, shadow and mirror families, identical for every game. The game-specific families
    ///     (the Oblivion classic-skin pair, 2 PSOs, and the Starfield diffuse-lit set, 8 PSOs) are left to the first
    ///     viewer of those games, or to a later mount-time warm in BMT, so no user warms families of games they
    ///     never open.
    /// </summary>
    private static readonly BethesdaGame[] ReferenceFamilies =
    [
        BethesdaGame.FalloutNewVegas
    ];

    /// <summary>Steps <see cref="Warm" /> runs when nothing stops it: the display family, then the factory.</summary>
    internal static int StepCount => 1 + ReferenceFamilies.Length;

    /// <summary>Builds and releases the display family, then the base reference families; stops when asked.</summary>
    /// <param name="gpu">The device the first viewer will adopt; borrowed, never released here.</param>
    /// <param name="stop">Checked before each step; a waiting viewer or the closing window sets it.</param>
    /// <returns>The number of steps completed, from 0 to <see cref="StepCount" />.</returns>
    /// <exception cref="Exception">A constructor or release failed; the caller drops the device.</exception>
    internal static int Warm(GpuDevice12 gpu, CancellationToken stop)
    {
        ArgumentNullException.ThrowIfNull(gpu);
        var completed = 0;
        if (stop.IsCancellationRequested)
        {
            return completed;
        }

        using (new GpuTonemapPass12(gpu))
        {
            completed++;
        }

        // The root the factory borrows, released after it.
        using var rootSignature = GpuRootSignature12.Create(gpu);
        foreach (var game in ReferenceFamilies)
        {
            if (stop.IsCancellationRequested)
            {
                return completed;
            }

            using (new ReferencePipelineFactory12(gpu, rootSignature, game))
            {
                completed++;
            }
        }

        return completed;
    }
}
