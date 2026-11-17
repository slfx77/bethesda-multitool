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

namespace BethesdaMultitool.CLI.Rendering.Npc;

internal static class NpcRenderPipeline
{
    /// <summary>Renders selected NPCs and creatures through the existing native or sprite pipeline.</summary>
    /// <returns>One for handled input or ESM-load failures; otherwise the existing batch-success result.</returns>
    internal static int Run(NpcRenderSettings settings, CancellationToken cancellationToken = default)
    {
        var previewError = NpcPreviewInventory.ValidateOptions(settings.PreviewPlayerLevel, settings.InventorySeed,
            false, settings.DmpPath is not null || settings.DmpEquip, settings.NpcFilters is { Length: > 0 });
        if (previewError is not null) { throw new ArgumentException(previewError); }
        NpcNativeCapturePolicy.ValidateHavokOptions(settings);
        if (settings.DmpPath is null && GameDetector.DetectFromFile(settings.EsmPath).Game == BethesdaGame.Morrowind)
        {
            // MW-ACTORS-VIEW: a Morrowind actor is its plan drawn by the native capture; the CPU sprite route and the
            // options it has no meaning for print one sentence and return 1 (MorrowindActorCapture.Run).
            return MorrowindActorCapture.Run(settings, cancellationToken);
        }

        var error = NpcPipelineHelpers.ValidateInputPaths(
            settings.MeshesBsaPath,
            settings.ExtraMeshesBsaPaths,
            settings.EsmPath,
            settings.ExplicitTexturesBsaPaths,
            settings.DmpPath,
            false,
            out var texturesBsaPaths);
        if (error != null)
        {
            AnsiConsole.MarkupLine("[red]Error:[/] {0}", error);
            return 1;
        }

        Directory.CreateDirectory(settings.OutputDir);
        ConfigureRenderer(settings);

        AnsiConsole.MarkupLine(
            "Loading ESM: [cyan]{0}[/]",
            Path.GetFileName(settings.EsmPath));
        NpcAppearanceResolver resolver;
        LoadOrderSelectionView? selectedSources = null;
        ActorInventoryGeneration? generation = null;
        if (settings.InventorySeed.HasValue)
        {
            var prepared = NpcPreviewInventory.Load(settings, cancellationToken);
            resolver = prepared.Resolver;
            selectedSources = prepared.Selection;
            generation = prepared.Generation;
            if (prepared.Order is { } order) { WriteAppearanceSources(settings.OutputDir, order, resolver); }
            AnsiConsole.MarkupLine(Markup.Escape(CliText.Format("Cli_NpcPreviewGenerated",
                generation.Seed, generation.Level, generation.Items.Count)));
            if (!generation.Complete)
            {
                AnsiConsole.MarkupLine(Markup.Escape(CliText.Format("Cli_NpcPreviewIncomplete",
                    string.Join(", ", generation.Notices))));
            }
        }
        else if (settings.LoadOrder is { Length: > 0 })
        {
            if (settings.DmpPath != null)
                throw new ArgumentException("Explicit load-order appearance and captured DMP appearance are separate views.");
            var order = PluginLoadOrder.Open(LoadOrderOptions.ResolvePaths(settings.EsmPath, settings.LoadOrder),
                settings.AllowMissingMasters);
            resolver = NpcAppearanceResolver.Build(
                order,
                LoadOrderRecordIndex.Build(order, cancellationToken),
                cancellationToken);
            WriteAppearanceSources(settings.OutputDir, order, resolver);
        }
        else if (settings.DmpPath is null && GameDetector.DetectFromFile(settings.EsmPath).Game == BethesdaGame.Skyrim)
        {
            if (settings.AllowMissingMasters) throw new ArgumentException("--allow-missing-masters requires --load-order.");
            var prepared = NpcOriginalSkyrimSources.Load(settings.EsmPath, cancellationToken);
            resolver = prepared.Resolver;
            selectedSources = prepared.Selection;
        }
        else
        {
            if (settings.AllowMissingMasters) throw new ArgumentException("--allow-missing-masters requires --load-order.");
            var esm = EsmFileLoader.Load(settings.EsmPath, false);
            if (esm == null)
            {
                AnsiConsole.MarkupLine("[red]Error:[/] Failed to load ESM file");
                return 1;
            }
            resolver = NpcAppearanceResolver.Build(esm.Data, esm.IsBigEndian, esm.FilePath);
        }

        AnsiConsole.MarkupLine("Scanning NPC_, CREA, and RACE records...");
        NpcNativeCapturePolicy.ValidateAnimationGame(settings, resolver.Game);
        AnsiConsole.MarkupLine(
            "Found [green]{0}[/] NPCs, [green]{1}[/] creatures, [green]{2}[/] races",
            resolver.NpcCount,
            resolver.CreatureCount,
            resolver.RaceCount);

        if (NpcNativeCapturePolicy.ShouldUseNativeCapture(resolver.Game, settings.ForceGpu))
        {
            NpcNativeCapturePolicy.Validate(settings);
#if WINDOWS_GUI
            return RenderNativeActors(settings, resolver, texturesBsaPaths, generation, cancellationToken, selectedSources);
#else
            throw new PlatformNotSupportedException(
                "Native actor capture requires the Windows application and Direct3D 12.");
#endif
        }

        if (settings.Portrait)
        {
            throw new NotSupportedException("--portrait requires --gpu and a qualified native actor source profile.");
        }

        AnsiConsole.MarkupLine(
            "Parsing meshes BSA: [cyan]{0}[/]",
            Path.GetFileName(settings.MeshesBsaPath));
        using var meshArchives = MeshArchiveSet.Open(settings.MeshesBsaPath, settings.ExtraMeshesBsaPaths);
        foreach (var extraMeshesBsaPath in meshArchives.ArchivePaths.Skip(1))
        {
            AnsiConsole.MarkupLine(
                "Loading fallback meshes BSA: [cyan]{0}[/]",
                Path.GetFileName(extraMeshesBsaPath));
        }

        foreach (var path in texturesBsaPaths)
        {
            AnsiConsole.MarkupLine(
                "Loading textures BSA: [cyan]{0}[/]",
                Path.GetFileName(path));
        }

        using var textureResolver = new NifTextureResolver(texturesBsaPaths);
        var pluginName = Path.GetFileName(settings.EsmPath);

        var appearances = ResolveAppearances(settings, resolver, pluginName, generation);
        var creatures = ResolveCreatures(settings, resolver);

        var npcCount = appearances?.Count ?? 0;
        var creatureCount = creatures?.Count ?? 0;
        if (npcCount == 0 && creatureCount == 0)
        {
            if (settings.NpcFilters is { Length: > 0 })
            {
                AnsiConsole.MarkupLine(
                    "[red]Error:[/] None of the specified NPCs or creatures found in ESM");
                AnsiConsole.MarkupLine(
                    "  Filters: {0}",
                    string.Join(", ", settings.NpcFilters));
            }

            return 0;
        }

        if (appearances != null && settings.CompareRaceTextureFgts)
        {
            appearances = BuildTextureComparisonVariants(appearances);
            AnsiConsole.MarkupLine(
                "Expanded to [green]{0}[/] NPC render variants ([cyan]npc_only[/] + [cyan]npc_plus_race[/])",
                appearances.Count);
        }

        var caches = new NpcRenderCaches();
        var rendered = 0;
        var skipped = 0;
        var failed = 0;

        using var gpuResources = NpcGpuRenderResources.Create(settings);
        if (gpuResources.ShouldAbort)
        {
            return 0;
        }

        // Render NPCs
        if (appearances is { Count: > 0 })
        {
            if (gpuResources.Renderer != null)
            {
                RenderNpcsPipelinedGpu(
                    appearances,
                    gpuResources.Renderer,
                    meshArchives,
                    textureResolver,
                    caches,
                    settings,
                    ref rendered,
                    ref skipped,
                    ref failed);
            }
            else
            {
                RenderNpcsCpu(
                    appearances,
                    meshArchives,
                    textureResolver,
                    caches,
                    settings,
                    ref rendered,
                    ref skipped,
                    ref failed);
            }
        }

        // Render creatures
        if (creatures is { Count: > 0 })
        {
            NpcCreatureRenderer.RenderCreaturesCpu(
                creatures,
                meshArchives,
                textureResolver,
                resolver,
                settings,
                ref rendered,
                ref skipped,
                ref failed);
        }

        AnsiConsole.MarkupLine(
            "\nRendered: [green]{0}[/]  Skipped: [yellow]{1}[/]  Failed: [red]{2}[/]",
            rendered,
            skipped,
            failed);
        return 0;
    }

#if WINDOWS_GUI
    /// <summary>Captures admitted original actors and creatures through the live native scene renderer.</summary>
    /// <param name="settings">Existing command options admitted by the native capture policy.</param>
    /// <param name="resolver">The already decoded source-aware appearance index.</param>
    /// <param name="texturePaths">Validated texture archives in their original resolution order.</param>
    /// <param name="generation">The selected NPC's concrete inventory, prepared once before opening graphics.</param>
    /// <param name="cancellationToken">The existing command cancellation signal.</param>
    /// <param name="selectedSources">Original setting records retained with the prepared appearance source.</param>
    /// <returns>Sequence commands fail when no complete sequence was written or an actor failed; still captures retain their existing batch policy.</returns>
    private static int RenderNativeActors(NpcRenderSettings settings, NpcAppearanceResolver resolver,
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
#endif

    /// <summary>Streams ordered actor frames to separate directories, retaining completed frames after cancellation or failure.</summary>
    /// <param name="appearances">Actors in source order.</param>
    /// <param name="settings">Explicit deltas, image size and output directory.</param>
    /// <param name="capture">Emits the initial frame and each update after GPU retirement; false means no geometry.</param>
    /// <param name="canContinue">Whether another actor may safely reuse the native owner.</param>
    /// <param name="rendered">Number of complete actor sequences.</param>
    /// <param name="skipped">Number of actors with no geometry.</param>
    /// <param name="failed">Number of incomplete or failed actor sequences.</param>
    /// <param name="cancellationToken">Stops before capture or another output write.</param>
    internal static void RenderCapturedNpcSequences(IReadOnlyList<NpcAppearance> appearances, NpcRenderSettings settings,
        Func<NpcAppearance, Action<int, SpriteResult>, bool> capture, Func<bool> canContinue,
        ref int rendered, ref int skipped, ref int failed, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(appearances);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(capture);
        ArgumentNullException.ThrowIfNull(canContinue);
        NpcNativeCapturePolicy.ValidateAnimationStepsOptions(settings);
        var steps = settings.AnimationSteps ?? throw new ArgumentException(CliText.Get("Cli_AnimationFramesStepsRequired"));
        foreach (var npc in appearances)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (SaveNpcSequence(npc, settings, steps, capture, cancellationToken)) { rendered++; }
                else { skipped++; }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                failed++;
                AnsiConsole.MarkupLine("[red]FAIL:[/] 0x{0:X8} {1}: {2}", npc.NpcFormId,
                    npc.EditorId ?? "?", Markup.Escape(exception.Message));
                if (!canContinue()) { throw; }
            }
        }
    }

    /// <summary>Writes one sequence and an invariant elapsed-time table without retaining prior frame buffers or overwriting files.</summary>
    private static bool SaveNpcSequence(NpcAppearance npc, NpcRenderSettings settings, float[] steps,
        Func<NpcAppearance, Action<int, SpriteResult>, bool> capture, CancellationToken cancellationToken)
    {
        var name = NpcTextureHelpers.BuildNpcRenderName(npc);
        var directory = Path.Combine(settings.OutputDir, $"{name}-{npc.NpcFormId:X8}-animation");
        if (File.Exists(directory) || Directory.Exists(directory) && Directory.EnumerateFileSystemEntries(directory).Any())
        {
            throw new IOException(CliText.Format("Cli_AnimationFramesOutputExists", directory));
        }
        Directory.CreateDirectory(directory);
        using var timeline = new StreamWriter(new FileStream(Path.Combine(directory, "timeline.csv"),
            FileMode.CreateNew, FileAccess.Write, FileShare.Read));
        timeline.WriteLine("Frame,ElapsedSeconds,DeltaSeconds");
        var count = 0;
        double elapsed = 0;
        var hasGeometry = capture(npc, (index, frame) =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (index != count || index > steps.Length || frame.Width != settings.SpriteSize ||
                frame.Height != settings.SpriteSize || frame.Width <= 0 ||
                frame.Pixels.LongLength != (long)frame.Width * frame.Height * 4)
            {
                throw new InvalidDataException(CliText.Get("Cli_AnimationFramesInvalidFrame"));
            }
            var delta = index == 0 ? 0 : steps[index - 1];
            var path = Path.Combine(directory, $"frame{index:D6}.png");
            using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                PngWriter.WriteRgba(frame.Pixels, frame.Width, frame.Height, output);
            }
            elapsed += delta;
            timeline.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{index},{elapsed:R},{delta:R}"));
            timeline.Flush();
            count++;
        });
        cancellationToken.ThrowIfCancellationRequested();
        if (!hasGeometry && count == 0) { return false; }
        if (!hasGeometry || count != steps.Length + 1)
        {
            throw new InvalidDataException(CliText.Get("Cli_AnimationFramesIncomplete"));
        }
        AnsiConsole.MarkupLine(CliText.Format("Cli_AnimationFramesComplete", npc.NpcFormId,
            Markup.Escape(npc.FullName ?? npc.EditorId ?? "?"), Markup.Escape(directory), count));
        return true;
    }

    /// <summary>Preserves per-actor source and output failures while refusing reuse after an unretired native operation.</summary>
    /// <param name="appearances">Selected actors in output order.</param>
    /// <param name="settings">Existing output names, dimensions, and destination settings.</param>
    /// <param name="capture">Prepares the actor and returns owned pixels only after its GPU work has completed.</param>
    /// <param name="canContinue">Reports whether the capture owner's native uses are safely retired after an error.</param>
    /// <param name="rendered">Accumulates successfully written images.</param>
    /// <param name="skipped">Accumulates actors with no geometry.</param>
    /// <param name="failed">Accumulates individual preparation or output failures.</param>
    /// <param name="cancellationToken">Stops the batch before another capture or publication.</param>
    internal static void RenderCapturedNpcs(IReadOnlyList<NpcAppearance> appearances, NpcRenderSettings settings,
        Func<NpcAppearance, SpriteResult?> capture, Func<bool> canContinue,
        ref int rendered, ref int skipped, ref int failed, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(appearances);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(capture);
        ArgumentNullException.ThrowIfNull(canContinue);
        foreach (var npc in appearances)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var result = capture(npc);
                cancellationToken.ThrowIfCancellationRequested();
                SaveNpcResult(npc, result, settings, appearances.Count, ref rendered, ref skipped, ref failed);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                failed++;
                AnsiConsole.MarkupLine("[red]FAIL:[/] 0x{0:X8} {1}: {2}", npc.NpcFormId,
                    npc.EditorId ?? "?", Markup.Escape(exception.Message));
                if (!canContinue())
                {
                    throw;
                }
            }
        }
    }

    private static void WriteAppearanceSources(string directory, PluginLoadOrder order, NpcAppearanceResolver resolver)
    {
        using var writer = new StreamWriter(new FileStream(Path.Combine(directory, "appearance_sources.csv"), FileMode.CreateNew));
        writer.WriteLine("LoadOrderFormID,Type,Plugin,FileLocalFormID,Offset,Source,SHA256");
        var hashes = order.Entries.ToDictionary(entry => entry.Path, entry =>
        {
            using var file = File.OpenRead(entry.Path);
            return Convert.ToHexStringLower(SHA256.HashData(file));
        }, StringComparer.OrdinalIgnoreCase);
        foreach (var (id, source) in resolver.Sources.OrderBy(pair => pair.Key))
        {
            string[] cells = [id.ToString("X8", CultureInfo.InvariantCulture), source.Signature, source.Plugin,
                source.FileLocalFormId.ToString("X8", CultureInfo.InvariantCulture),
                source.Offset.ToString(CultureInfo.InvariantCulture), source.FilePath, hashes[source.FilePath]];
            writer.WriteLine(string.Join(',', cells.Select(Fmt.CsvEscape)));
        }
        using var inputs = new StreamWriter(new FileStream(Path.Combine(directory, "appearance_inputs.csv"), FileMode.CreateNew));
        inputs.WriteLine("State,Plugin,Source,SHA256");
        foreach (var entry in order.Entries)
            inputs.WriteLine(string.Join(',', new[] { "Selected", entry.Name, entry.Path, hashes[entry.Path] }.Select(Fmt.CsvEscape)));
        foreach (var master in order.MissingMasters)
            inputs.WriteLine(string.Join(',', new[] { "Unavailable", master, "", "" }.Select(Fmt.CsvEscape)));
    }

    private static void ConfigureRenderer(NpcRenderSettings settings)
    {
        if (settings.ExportEgt)
        {
            var egtDir = Path.Combine(settings.OutputDir, "egt_debug");
            FaceGenTextureMorpher.DebugExportDir = egtDir;
            AnsiConsole.MarkupLine(
                "EGT debug export enabled -> [cyan]{0}[/]",
                egtDir);
        }
        else
        {
            FaceGenTextureMorpher.DebugExportDir = null;
        }

        NifSpriteRenderer.DisableBilinear = settings.NoBilinear;
        if (settings.NoBilinear)
        {
            AnsiConsole.MarkupLine(
                "Texture bilinear sampling [yellow]disabled[/]");
        }

        NifSpriteRenderer.DisableBumpMapping = settings.NoBump;
        if (settings.NoBump)
        {
            AnsiConsole.MarkupLine(
                "Normal map / bump mapping [yellow]disabled[/]");
        }

        NifSpriteRenderer.DisableTextures = settings.NoTex;
        if (settings.NoTex)
        {
            AnsiConsole.MarkupLine(
                "Textures [yellow]disabled[/] (flat white lighting only)");
        }

        NifSpriteRenderer.DrawWireframeOverlay = settings.Wireframe;
        if (settings.Wireframe)
        {
            AnsiConsole.MarkupLine(
                "Wireframe overlay [yellow]enabled[/] (eyes highlighted in cyan)");
        }

        if (settings.BumpStrength.HasValue)
        {
            NifSpriteRenderer.BumpStrength = settings.BumpStrength.Value;
            AnsiConsole.MarkupLine(
                "Bump strength set to [cyan]{0:F2}[/]",
                settings.BumpStrength.Value);
        }
    }

    private static List<NpcAppearance>? ResolveAppearances(
        NpcRenderSettings settings,
        NpcAppearanceResolver resolver,
        string pluginName,
        ActorInventoryGeneration? generation)
    {
        var result = NpcPipelineHelpers.ResolveAppearances(
            resolver, pluginName, settings.DmpPath, settings.NpcFilters, settings.DmpEquip);

        if (settings.PreviewPlayerLevel.HasValue)
        {
            var creatures = NpcPipelineHelpers.ResolveCreatures(resolver, settings.DmpPath, settings.NpcFilters);
            NpcPreviewInventory.ValidateSelection(result?.Count ?? 0, creatures?.Count ?? 0);
            var selected = resolver.ResolveHeadOnly(result![0].NpcFormId, pluginName,
                settings.PreviewPlayerLevel, generation) ??
                throw new InvalidOperationException(CliText.Get("Cli_NpcPreviewActorUnavailable"));
            result = [selected];
        }

        if (result == null)
        {
            if (settings.DmpPath != null)
            {
                AnsiConsole.MarkupLine("[yellow]No NPCs resolved from DMP[/]");
            }

            return null;
        }

        if (settings.NpcFilters is { Length: > 0 } && result.Count > 0)
        {
            AnsiConsole.MarkupLine(
                "Matched [green]{0}[/] NPCs from {1} filter(s)",
                result.Count,
                settings.NpcFilters.Length);
        }
        else if (settings.NpcFilters == null || settings.NpcFilters.Length == 0)
        {
            AnsiConsole.MarkupLine(
                "Resolved [green]{0}[/] named NPCs",
                result.Count);
        }

        return result;
    }

    private static List<(uint FormId, CreatureScanEntry Creature)>? ResolveCreatures(
        NpcRenderSettings settings,
        NpcAppearanceResolver resolver)
    {
        var result = NpcPipelineHelpers.ResolveCreatures(
            resolver, settings.DmpPath, settings.NpcFilters);

        if (result is { Count: > 0 })
        {
            if (settings.NpcFilters is { Length: > 0 })
            {
                AnsiConsole.MarkupLine(
                    "Matched [green]{0}[/] creatures from filter(s)",
                    result.Count);
            }
            else
            {
                AnsiConsole.MarkupLine(
                    "Resolved [green]{0}[/] named creatures",
                    result.Count);
            }
        }

        return result;
    }

    private static void RenderNpcsCpu(
        List<NpcAppearance> appearances,
        MeshArchiveSet meshArchives,
        NifTextureResolver textureResolver,
        NpcRenderCaches caches,
        NpcRenderSettings settings,
        ref int rendered,
        ref int skipped,
        ref int failed)
    {
        var views = settings.Camera.ResolveViews(90f);

        foreach (var npc in appearances)
        {
            try
            {
                foreach (var (suffix, azimuth, elevation) in views)
                {
                    var result = settings.HeadOnly
                        ? RenderNpcHead(npc, meshArchives, textureResolver, caches, settings, azimuth, elevation)
                        : RenderNpcFullBody(npc, meshArchives, textureResolver, caches, settings, azimuth, elevation);

                    SaveNpcResult(npc, result, settings, appearances.Count, ref rendered, ref skipped, ref failed,
                        suffix);
                }
            }
            catch (Exception ex)
            {
                failed++;
                AnsiConsole.MarkupLine(
                    "[red]FAIL:[/] 0x{0:X8} {1}: {2}",
                    npc.NpcFormId,
                    npc.EditorId ?? "?",
                    Markup.Escape(ex.Message));
            }
            finally
            {
                EvictNpcTextures(textureResolver, npc);
            }
        }
    }

    private static void RenderNpcsPipelinedGpu(
        List<NpcAppearance> appearances,
        GpuSpriteRenderer12 gpuRenderer,
        MeshArchiveSet meshArchives,
        NifTextureResolver textureResolver,
        NpcRenderCaches caches,
        NpcRenderSettings settings,
        ref int rendered,
        ref int skipped,
        ref int failed)
    {
        var views = settings.Camera.ResolveViews(90f);

        NifRenderableModel? currentModel = null;
        var currentModelPrepared = false;
        for (var i = 0; i < appearances.Count; i++)
        {
            var npc = appearances[i];
            NifRenderableModel? nextModel = null;
            var nextModelPrepared = false;

            try
            {
                if (!currentModelPrepared)
                {
                    currentModel = BuildNpcModel(npc, meshArchives, textureResolver, caches, settings);
                }

                for (var viewIndex = 0; viewIndex < views.Length; viewIndex++)
                {
                    var (suffix, azimuth, elevation) = views[viewIndex];
                    GpuSpriteRenderer12.PendingRender? pending = null;

                    if (currentModel is { HasGeometry: true })
                    {
                        var renderModel = viewIndex < views.Length - 1
                            ? NpcMeshHelpers.DeepCloneModel(currentModel)
                            : currentModel;
                        pending = gpuRenderer.SubmitRender(
                            renderModel, textureResolver, 1.0f, 32,
                            settings.SpriteSize, azimuth, elevation, settings.SpriteSize);
                    }

                    if (viewIndex == views.Length - 1 && i + 1 < appearances.Count)
                    {
                        nextModel = BuildNpcModel(appearances[i + 1], meshArchives, textureResolver, caches, settings);
                        nextModelPrepared = true;
                    }

                    var result = pending != null ? gpuRenderer.CompleteRender(pending) : null;
                    SaveNpcResult(npc, result, settings, appearances.Count, ref rendered, ref skipped, ref failed,
                        suffix);
                }
            }
            catch (Exception ex)
            {
                failed++;
                AnsiConsole.MarkupLine(
                    "[red]FAIL:[/] 0x{0:X8} {1}: {2}",
                    npc.NpcFormId,
                    npc.EditorId ?? "?",
                    Markup.Escape(ex.Message));
            }
            finally
            {
                EvictNpcTextures(textureResolver, npc);
                foreach (var textureKey in NpcTextureHelpers.BuildNpcGeneratedTextureKeys(npc))
                {
                    gpuRenderer.EvictTexture(textureKey);
                }

                currentModel = nextModel;
                currentModelPrepared = nextModelPrepared;
            }
        }
    }

    private static NifRenderableModel? BuildNpcModel(
        NpcAppearance npc,
        MeshArchiveSet meshArchives,
        NifTextureResolver textureResolver,
        NpcRenderCaches caches,
        NpcRenderSettings settings)
    {
        if (!settings.HeadOnly && settings.Skeleton && npc.SkeletonNifPath != null)
        {
            return NpcSkeletonLoader.BuildSkeletonVisualization(npc.SkeletonNifPath, meshArchives, settings.BindPose);
        }

        var plan = NpcCompositionPlanner.CreatePlan(
            npc, meshArchives, textureResolver, caches.Composition, NpcCompositionOptions.From(settings));
        return NpcCompositionRenderAdapter.BuildNpc(plan, meshArchives, textureResolver, caches.Composition,
            caches.RenderModels);
    }

    private static SpriteResult? RenderNpcHead(
        NpcAppearance npc,
        MeshArchiveSet meshArchives,
        NifTextureResolver textureResolver,
        NpcRenderCaches caches,
        NpcRenderSettings settings,
        float azimuth,
        float elevation)
    {
        var model = BuildNpcModel(npc, meshArchives, textureResolver, caches, settings);
        if (model == null || !model.HasGeometry) return null;
        return NifSpriteRenderer.Render(model, textureResolver, 1.0f, 32, settings.SpriteSize, azimuth, elevation,
            settings.SpriteSize);
    }

    private static SpriteResult? RenderNpcFullBody(
        NpcAppearance npc,
        MeshArchiveSet meshArchives,
        NifTextureResolver textureResolver,
        NpcRenderCaches caches,
        NpcRenderSettings settings,
        float azimuth,
        float elevation)
    {
        var model = BuildNpcModel(npc, meshArchives, textureResolver, caches, settings);
        if (model == null) return null;
        return NifSpriteRenderer.Render(model, textureResolver, 1.0f, 32, settings.SpriteSize, azimuth, elevation,
            settings.SpriteSize);
    }

    private static void SaveNpcResult(
        NpcAppearance npc,
        SpriteResult? result,
        NpcRenderSettings settings,
        int totalCount,
        ref int rendered,
        ref int skipped,
        ref int failed,
        string viewSuffix = "")
    {
        if (result == null)
        {
            skipped++;
            if (settings.NpcFilters != null)
            {
                AnsiConsole.MarkupLine(
                    "[yellow]Skipped:[/] 0x{0:X8} {1} -- no geometry",
                    npc.NpcFormId,
                    npc.FullName ?? npc.EditorId ?? "unknown");
            }

            return;
        }

        var name = NpcTextureHelpers.BuildNpcRenderName(npc);
        var fileName = $"{name}{viewSuffix}.png";
        var outputPath = Path.Combine(settings.OutputDir, fileName);
        var expectedLength = result.Width * result.Height * 4;

        if (result.Pixels.Length != expectedLength)
        {
            failed++;
            AnsiConsole.MarkupLine(
                "[red]FAIL:[/] 0x{0:X8} {1}: pixel buffer mismatch ({2} bytes, expected {3} for {4}x{5})",
                npc.NpcFormId,
                npc.EditorId ?? "?",
                result.Pixels.Length,
                expectedLength,
                result.Width,
                result.Height);
            return;
        }

        PngWriter.SaveRgba(result.Pixels, result.Width, result.Height, outputPath);
        rendered++;

        if (settings.NpcFilters != null || totalCount <= 20)
        {
            AnsiConsole.MarkupLine(
                "[green]OK:[/] 0x{0:X8} {1} -> {2} ({3}x{4})",
                npc.NpcFormId,
                npc.FullName ?? "?",
                fileName,
                result.Width,
                result.Height);
        }
    }

    internal static List<NpcAppearance> BuildTextureComparisonVariants(
        IReadOnlyList<NpcAppearance> appearances)
    {
        var variants = new List<NpcAppearance>(appearances.Count * 2);
        foreach (var appearance in appearances)
        {
            variants.Add(appearance.CloneWithTextureVariant(
                appearance.NpcFaceGenTextureCoeffs,
                "npc_only"));
            variants.Add(appearance.CloneWithTextureVariant(
                NpcFaceGenCoefficientMerger.Merge(
                    appearance.NpcFaceGenTextureCoeffs,
                    appearance.RaceFaceGenTextureCoeffs),
                "npc_plus_race"));
        }

        return variants;
    }

    private static void EvictNpcTextures(
        NifTextureResolver textureResolver,
        NpcAppearance npc)
    {
        foreach (var textureKey in NpcTextureHelpers.BuildNpcGeneratedTextureKeys(npc))
        {
            textureResolver.EvictTexture(textureKey);
        }
    }

    private sealed class NpcGpuRenderResources : IDisposable
    {
        private NpcGpuRenderResources(
            GpuDevice12? device,
            GpuSpriteRenderer12? renderer,
            bool shouldAbort)
        {
            Device = device;
            Renderer = renderer;
            ShouldAbort = shouldAbort;
        }

        internal GpuDevice12? Device { get; }
        internal GpuSpriteRenderer12? Renderer { get; }
        internal bool ShouldAbort { get; }

        public void Dispose()
        {
            Renderer?.Dispose();
            Device?.Dispose();
        }

        internal static NpcGpuRenderResources Create(NpcRenderSettings settings)
        {
            if (settings.CompareRaceTextureFgts)
            {
                var selection = SpriteRenderBackendSelector.Create(
                    settings.ForceCpu, settings.ForceGpu,
                    "Using [yellow]CPU software renderer[/] (--compare-race-fgts)",
                    "[yellow]--compare-race-fgts currently uses the CPU renderer; ignoring --gpu[/]",
                    null);
                return new NpcGpuRenderResources(selection.Device, selection.Renderer, selection.ShouldAbort);
            }

            if (settings.Wireframe)
            {
                var selection = SpriteRenderBackendSelector.Create(
                    settings.ForceCpu, settings.ForceGpu,
                    "Using [yellow]CPU software renderer[/] (--wireframe)",
                    "[yellow]Wireframe overlay currently uses the CPU renderer; ignoring --gpu[/]",
                    null);
                return new NpcGpuRenderResources(selection.Device, selection.Renderer, selection.ShouldAbort);
            }

            var defaultSelection = SpriteRenderBackendSelector.Create(settings.ForceCpu, settings.ForceGpu);
            return new NpcGpuRenderResources(defaultSelection.Device, defaultSelection.Renderer,
                defaultSelection.ShouldAbort);
        }
    }
}
