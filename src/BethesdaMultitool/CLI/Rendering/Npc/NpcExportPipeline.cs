using BethesdaMultitool.CLI.Rendering.Gltf;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Analysis.FileAnalysis;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using Slfx77.Multitool.Media.Validation;
using Spectre.Console;

namespace BethesdaMultitool.CLI.Rendering.Npc;

internal static class NpcExportPipeline
{
    internal static int Run(NpcExportSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        // MW-ACTORS-VIEW: Morrowind actors are drawn by render npc --gpu and the Actors tab; this export composes the
        // TES4-family appearance only, so a Morrowind master is refused in one sentence before anything is read.
        if (settings.DmpPath is null &&
            Core.Games.GameDetector.DetectFromFile(settings.EsmPath).Game == Core.Games.BethesdaGame.Morrowind)
        {
            // One refusal path with render npc's Morrowind refusals (MorrowindActorCapture.Refuse).
            return MorrowindActorCapture.Refuse(CLI.Shared.CliText.Get("Cli_ExportNpc_MorrowindUnsupported"));
        }

        if (!ValidateInputPaths(settings, out var texturesBsaPaths))
        {
            return 1;
        }

        if (settings.NoTextures)
        {
            texturesBsaPaths = Array.Empty<string>();
        }

        Directory.CreateDirectory(settings.OutputDir);

        AnsiConsole.MarkupLine(
            "Loading ESM: [cyan]{0}[/]",
            Path.GetFileName(settings.EsmPath));
        var esm = EsmFileLoader.Load(settings.EsmPath, false);
        if (esm == null)
        {
            AnsiConsole.MarkupLine("[red]Error:[/] Failed to load ESM file");
            return 1;
        }

        var resolver = NpcAppearanceResolver.Build(esm.Data, esm.IsBigEndian, esm.FilePath);
        var pluginName = Path.GetFileName(settings.EsmPath);
        var appearances = ResolveAppearances(settings, resolver, pluginName);
        var creatures = ResolveCreatures(settings, resolver);

        if ((appearances == null || appearances.Count == 0) &&
            (creatures == null || creatures.Count == 0))
        {
            if (settings.NpcFilters is { Length: > 0 })
            {
                AnsiConsole.MarkupLine("[red]Error:[/] None of the specified NPCs or creatures found in ESM");
            }

            return 0;
        }

        var meshPlan = AssetSourcePlan.FromPaths(
            new[] { settings.MeshesBsaPath }.Concat(settings.ExtraMeshesBsaPaths ?? []));
        using var meshArchives = MeshArchiveSet.Open(meshPlan);
        foreach (var extraMeshesBsaPath in meshArchives.ArchivePaths.Skip(1))
        {
            AnsiConsole.MarkupLine(
                "Loading fallback meshes BSA: [cyan]{0}[/]",
                Path.GetFileName(extraMeshesBsaPath));
        }

        using var textureResolver = new NifTextureResolver(AssetSourcePlan.FromPaths(texturesBsaPaths));

        var exported = 0;
        var skipped = 0;
        var failed = 0;
        var validated = 0;
        var notValidated = 0;

        // Locate the Khronos validator once for this run; every GLB below is checked with it.
        var validator = GltfExportValidation.Locate(CancellationToken.None);
        if (validator.Status != GltfValidatorLookupStatus.Found)
        {
            var notice = GltfExportValidation.NotValidated(validator);
            AnsiConsole.MarkupLine("[yellow]{0}[/]", Markup.Escape(notice.Summary));
            AnsiConsole.MarkupLine("  {0}", Markup.Escape(notice.Detail ?? string.Empty));
        }
        else if (validator.Location is { } location)
        {
            AnsiConsole.MarkupLine(Markup.Escape(GltfExportValidation.ValidatorLine(location)));
        }

        // Export NPCs
        if (appearances != null)
        {
            foreach (var npc in appearances)
            {
                try
                {
                    using var meshReads = meshArchives.Selection.CaptureReads();
                    using var textureReads = textureResolver.AssetSelection!.CaptureReads();
                    // Parsed morph/skeleton caches have no receipt dependency model. Keep them
                    // local to this export; shared texture caches replay their actual read receipts.
                    var compositionCaches = new NpcCompositionCaches();
                    var plan = NpcCompositionPlanner.CreatePlan(
                        npc,
                        meshArchives,
                        textureResolver,
                        compositionCaches,
                        NpcCompositionOptions.From(settings));
                    var scene = NpcCompositionExportAdapter.BuildNpc(
                        plan,
                        meshArchives,
                        textureResolver,
                        compositionCaches);
                    if (scene == null || scene.MeshParts.Count == 0)
                    {
                        skipped++;
                        continue;
                    }

                    NormalizeSceneWinding(scene);

                    if (settings.DiagnoseNormals)
                    {
                        AnsiConsole.MarkupLine(
                            "\n[cyan]Normal diagnostic for[/] 0x{0:X8} {1}:",
                            npc.NpcFormId,
                            npc.FullName ?? npc.EditorId ?? "?");
                        GltfNormalDiagnostic.Run(scene);
                        GltfNormalDiagnostic.RunWithCoordinateConversion(scene);
                    }

                    var outputPath = Path.Combine(
                        settings.OutputDir,
                        NpcExportFileNaming.BuildFileName(npc));
                    scene.AssetReadReceipts = meshReads.Receipts.Concat(textureReads.Receipts).Distinct().ToArray();
                    GlbWriter.Write(scene.WithoutParticleClouds(), textureResolver, outputPath);
                    var validation = GltfExportValidation.Validate(validator, outputPath, CancellationToken.None);
                    if (validation.ExportFails)
                    {
                        failed++;
                        AnsiConsole.MarkupLine(
                            "[red]FAIL:[/] 0x{0:X8} {1}: {2}",
                            npc.NpcFormId,
                            Markup.Escape(npc.EditorId ?? "?"),
                            Markup.Escape(GltfExportValidation.FailureText(validation, Path.GetFileName(outputPath))));
                        continue;
                    }

                    exported++;
                    if (validation.Kind == GltfExportValidationKind.Validated)
                    {
                        validated++;
                    }
                    else
                    {
                        notValidated++;
                    }

                    if (settings.NpcFilters != null || appearances.Count <= 20)
                    {
                        var suffix = validation.Kind == GltfExportValidationKind.Validated
                            ? Markup.Escape(validation.Summary)
                            : "[yellow]" + Markup.Escape(GltfExportValidation.NotValidatedText) + "[/]";
                        AnsiConsole.MarkupLine(
                            "[green]OK:[/] 0x{0:X8} {1} -> {2}; {3}",
                            npc.NpcFormId,
                            Markup.Escape(npc.FullName ?? npc.EditorId ?? "?"),
                            Markup.Escape(Path.GetFileName(outputPath)),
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
                    foreach (var textureKey in NpcTextureHelpers.BuildNpcGeneratedTextureKeys(npc))
                    {
                        textureResolver.EvictTexture(textureKey);
                    }
                }
            }
        }

        // Export creatures
        if (creatures != null)
        {
            foreach (var (formId, creature) in creatures)
            {
                try
                {
                    using var meshReads = meshArchives.Selection.CaptureReads();
                    using var textureReads = textureResolver.AssetSelection!.CaptureReads();
                    var plan = CreatureCompositionPlanner.CreatePlan(
                        creature,
                        meshArchives,
                        resolver,
                        CreatureCompositionOptions.From(settings));
                    var scene = plan == null
                        ? null
                        : NpcCompositionExportAdapter.BuildCreature(plan, meshArchives);
                    if (scene == null || scene.MeshParts.Count == 0)
                    {
                        skipped++;
                        continue;
                    }

                    NormalizeSceneWinding(scene);

                    var name = creature.EditorId ?? $"{formId:X8}";
                    var outputPath = Path.Combine(settings.OutputDir, $"{name}.glb");
                    scene.AssetReadReceipts = meshReads.Receipts.Concat(textureReads.Receipts).Distinct().ToArray();
                    GlbWriter.Write(scene.WithoutParticleClouds(), textureResolver, outputPath);
                    var validation = GltfExportValidation.Validate(validator, outputPath, CancellationToken.None);
                    if (validation.ExportFails)
                    {
                        failed++;
                        AnsiConsole.MarkupLine(
                            "[red]FAIL:[/] 0x{0:X8} {1}: {2}",
                            formId,
                            Markup.Escape(creature.EditorId ?? "?"),
                            Markup.Escape(GltfExportValidation.FailureText(validation, Path.GetFileName(outputPath))));
                        continue;
                    }

                    exported++;
                    if (validation.Kind == GltfExportValidationKind.Validated)
                    {
                        validated++;
                    }
                    else
                    {
                        notValidated++;
                    }

                    var suffix = validation.Kind == GltfExportValidationKind.Validated
                        ? Markup.Escape(validation.Summary)
                        : "[yellow]" + Markup.Escape(GltfExportValidation.NotValidatedText) + "[/]";
                    AnsiConsole.MarkupLine(
                        "[green]OK:[/] 0x{0:X8} {1} [[{2}]] -> {3}; {4}",
                        formId,
                        Markup.Escape(creature.FullName ?? "?"),
                        Markup.Escape(creature.GetCreatureTypeName(resolver.Game)),
                        Markup.Escape(Path.GetFileName(outputPath)),
                        suffix);
                }
                catch (Exception ex)
                {
                    failed++;
                    AnsiConsole.MarkupLine(
                        "[red]FAIL:[/] 0x{0:X8} {1}: {2}",
                        formId,
                        creature.EditorId ?? "?",
                        Markup.Escape(ex.Message));
                }
            }
        }

        AnsiConsole.MarkupLine(
            "\nExported: [green]{0}[/]  Skipped: [yellow]{1}[/]  Failed: [red]{2}[/]  Validated: [green]{3}[/]  Not validated: [yellow]{4}[/]",
            exported,
            skipped,
            failed,
            validated,
            notValidated);
        return 0;
    }

    private static void NormalizeSceneWinding(GlbScene scene)
    {
        foreach (var meshPart in scene.MeshParts)
        {
            if (meshPart.Submesh.Normals == null || meshPart.Submesh.TriangleCount == 0)
            {
                continue;
            }

            GltfNormalDiagnostic.FixWindingOrder(meshPart.Submesh);
        }
    }

    private static bool ValidateInputPaths(
        NpcExportSettings settings,
        out string[] texturesBsaPaths)
    {
        texturesBsaPaths = Array.Empty<string>();

        if (!File.Exists(settings.MeshesBsaPath))
        {
            AnsiConsole.MarkupLine("[red]Error:[/] Meshes BSA not found: {0}", settings.MeshesBsaPath);
            return false;
        }

        if (settings.ExtraMeshesBsaPaths is { Length: > 0 })
        {
            foreach (var extraMeshesBsaPath in settings.ExtraMeshesBsaPaths)
            {
                if (!File.Exists(extraMeshesBsaPath))
                {
                    AnsiConsole.MarkupLine("[red]Error:[/] Extra meshes BSA not found: {0}", extraMeshesBsaPath);
                    return false;
                }
            }
        }

        if (!File.Exists(settings.EsmPath))
        {
            AnsiConsole.MarkupLine("[red]Error:[/] ESM file not found: {0}", settings.EsmPath);
            return false;
        }

        texturesBsaPaths = NpcTextureHelpers.ResolveTexturesBsaPaths(
            settings.MeshesBsaPath,
            settings.ExplicitTexturesBsaPaths);
        if (texturesBsaPaths.Length == 0 && !settings.NoTextures)
        {
            AnsiConsole.MarkupLine("[red]Error:[/] No texture archives found");
            return false;
        }

        if (settings.DmpPath != null && !File.Exists(settings.DmpPath))
        {
            AnsiConsole.MarkupLine("[red]Error:[/] DMP file not found: {0}", settings.DmpPath);
            return false;
        }

        return true;
    }

    private static List<NpcAppearance>? ResolveAppearances(
        NpcExportSettings settings,
        NpcAppearanceResolver resolver,
        string pluginName)
    {
        if (settings.DmpPath != null)
        {
            var appearances = NpcRenderHelpers.ResolveFromDmp(
                settings.DmpPath,
                resolver,
                pluginName,
                settings.NpcFilters,
                settings.DmpEquip);
            return appearances.Count == 0 ? null : appearances;
        }

        if (settings.NpcFilters is { Length: > 0 })
        {
            var allAppearances = resolver.ResolveAllHeadOnly(pluginName);
            var formIdSet = new HashSet<uint>();
            var editorIdSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var filter in settings.NpcFilters)
            {
                var formId = NpcTextureHelpers.ParseFormId(filter);
                if (formId.HasValue)
                {
                    formIdSet.Add(formId.Value);
                }
                else
                {
                    editorIdSet.Add(filter.Trim());
                }
            }

            var filtered = allAppearances
                .Where(appearance =>
                    formIdSet.Contains(appearance.NpcFormId) ||
                    (appearance.EditorId != null && editorIdSet.Contains(appearance.EditorId)))
                .ToList();
            // Don't error if no NPCs — filters may match creatures instead
            return filtered;
        }

        return resolver.ResolveAllHeadOnly(pluginName, true);
    }

    private static List<(uint FormId, CreatureScanEntry Creature)>? ResolveCreatures(
        NpcExportSettings settings,
        NpcAppearanceResolver resolver)
    {
        if (settings.DmpPath != null)
        {
            return null;
        }

        var allCreatures = resolver.GetAllCreatures();
        if (allCreatures.Count == 0)
        {
            return null;
        }

        if (settings.NpcFilters is { Length: > 0 })
        {
            var formIdSet = new HashSet<uint>();
            var editorIdSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var filter in settings.NpcFilters)
            {
                var formId = NpcTextureHelpers.ParseFormId(filter);
                if (formId.HasValue)
                {
                    formIdSet.Add(formId.Value);
                    continue;
                }

                editorIdSet.Add(filter.Trim());
            }

            var filtered = allCreatures
                .Where(kvp =>
                    formIdSet.Contains(kvp.Key) ||
                    (kvp.Value.EditorId != null && editorIdSet.Contains(kvp.Value.EditorId)))
                .Select(kvp => (kvp.Key, kvp.Value))
                .ToList();

            return filtered.Count > 0 ? filtered : null;
        }

        // No filters: include all named creatures
        return allCreatures
            .Where(kvp => !string.IsNullOrEmpty(kvp.Value.FullName))
            .Select(kvp => (kvp.Key, kvp.Value))
            .ToList();
    }
}
