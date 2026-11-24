using BethesdaMultitool.Core.Formats.Esm.Analysis.FileAnalysis;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.FaceGen;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Rasterization;
using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Core.Games;
using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Actors;
using Spectre.Console;
using static BethesdaMultitool.CLI.Rendering.Npc.NpcRenderPipeline;

namespace BethesdaMultitool.CLI.Rendering.Npc;

/// <summary>
///     The native branch of <c>render npc --gpu</c> (CORE-SPLIT): the text that was
///     <see cref="NpcRenderPipeline" />'s <c>#if WINDOWS_GUI</c> RenderNativeActors, moved whole into the Windows
///     executable, which reaches it through <c>IWindowsNativeCapture</c>.
/// </summary>
internal static class NpcNativeActorsRunner
{
    /// <summary>Captures admitted original actors and creatures through the live native scene renderer.</summary>
    /// <param name="settings">Existing command options admitted by the native capture policy.</param>
    /// <param name="resolver">The already decoded source-aware appearance index.</param>
    /// <param name="texturePaths">Validated texture archives in their original resolution order.</param>
    /// <param name="generation">The selected NPC's concrete inventory, prepared once before opening graphics.</param>
    /// <param name="cancellationToken">The existing command cancellation signal.</param>
    /// <param name="selectedSources">Original setting records retained with the prepared appearance source.</param>
    /// <returns>Sequence commands fail when no complete sequence was written or an actor failed; still captures retain their existing batch policy.</returns>
    internal static int RenderNativeActors(NpcRenderSettings settings, NpcAppearanceResolver resolver,
        string[] texturePaths, ActorInventoryGeneration? generation, CancellationToken cancellationToken,
        LoadOrderSelectionView? selectedSources)
    {
        var appearances = ResolveAppearances(settings, resolver, Path.GetFileName(settings.EsmPath), generation);
        var creatures = ResolveCreatures(settings, resolver);
        NpcNativeCapturePolicy.ValidateSelection(resolver.Game, appearances is { Count: > 0 }, creatures is { Count: > 0 });
        if (creatures is { Count: > 0 })
        {
            NpcNativeCapturePolicy.ValidateCreatureOptions(settings);
        }
        if (appearances is not { Count: > 0 } && creatures is not { Count: > 0 })
        {
            if (settings.NpcFilters is { Length: > 0 })
            {
                AnsiConsole.MarkupLine("[red]Error:[/] None of the specified NPCs or creatures found in ESM");
                AnsiConsole.MarkupLine("  Filters: {0}", string.Join(", ", settings.NpcFilters));
            }
            return settings.AnimationFrames ? 1 : 0;
        }

        var options = NpcCompositionOptions.From(settings);
        var creatureOptions = CreatureCompositionOptions.From(settings);
        var rendered = 0;
        var skipped = 0;
        var failed = 0;
        try
        {
            NpcNativeCapture12.Run(settings, resolver, texturePaths, capture =>
            {
                if (appearances is { Count: > 0 })
                {
                    if (settings.AnimationFrames)
                    {
                        RenderCapturedNpcSequences(appearances, settings,
                            (npc, onFrame) => capture.CaptureSequence(npc.NpcFormId, options, onFrame,
                                settings.PreviewPlayerLevel, generation),
                            () => capture.CanContinue, ref rendered, ref skipped, ref failed, cancellationToken);
                    }
                    else
                    {
                        RenderCapturedNpcs(appearances, settings,
                            npc => capture.Capture(npc.NpcFormId, options, settings.PreviewPlayerLevel, generation),
                            () => capture.CanContinue, ref rendered, ref skipped, ref failed, cancellationToken);
                    }
                }
                if (creatures is { Count: > 0 })
                {
                    NpcCreatureRenderer.RenderCapturedCreatures(creatures, settings, resolver.Game,
                        formId => capture.CaptureCreature(formId, creatureOptions), () => capture.CanContinue,
                        ref rendered, ref skipped, ref failed, cancellationToken);
                }
            }, cancellationToken, selectedSources);
        }
        finally
        {
            AnsiConsole.MarkupLine(
                "\nRendered: [green]{0}[/]  Skipped: [yellow]{1}[/]  Failed: [red]{2}[/]",
                rendered, skipped, failed);
        }
        return settings.AnimationFrames && (rendered == 0 || failed != 0) ? 1 : 0;
    }
}
