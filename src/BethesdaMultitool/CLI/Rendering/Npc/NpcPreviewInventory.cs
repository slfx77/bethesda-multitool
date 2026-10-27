using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.Core.Actors;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Localization;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Core.Semantic.LoadOrder;

namespace BethesdaMultitool.CLI.Rendering.Npc;

/// <summary>Prepares one source-bound inventory preview before either renderer opens graphics resources.</summary>
internal static class NpcPreviewInventory
{
    /// <summary>Refuses incomplete preview requests and routes that cannot consume their selected inventory.</summary>
    internal static string? ValidateOptions(ushort? level, uint? seed, bool exportGlb, bool capturedSource,
        bool hasFilter)
    {
        if (level is null && seed is null) { return null; }
        if (level == 0) { return CliText.Get("Cli_NpcPreviewLevelInvalid"); }
        if (seed.HasValue && level is null) { return CliText.Get("Cli_NpcPreviewSeedRequiresLevel"); }
        if (exportGlb) { return CliText.Get("Cli_NpcPreviewExportUnsupported"); }
        if (capturedSource) { return CliText.Get("Cli_NpcPreviewPluginRequired"); }
        return hasFilter ? null : CliText.Get("Cli_NpcPreviewSingleNpcRequired");
    }

    /// <summary>Requires one selected NPC and no creature before resolving or generating its equipment.</summary>
    internal static void ValidateSelection(int npcCount, int creatureCount)
    {
        if (npcCount != 1 || creatureCount != 0)
        {
            throw new ArgumentException(CliText.Get("Cli_NpcPreviewSingleNpcRequired"));
        }
    }

    /// <summary>Generates once from the retained actor snapshot; empty or incomplete results remain authoritative.</summary>
    internal static ActorInventoryGeneration Generate(ActorInspector inspector, uint formId, ushort level, uint seed,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inspector);
        cancellationToken.ThrowIfCancellationRequested();
        return inspector.Inspect(formId, false, level, seed, cancellationToken)?.Generation ??
            throw new InvalidOperationException(CliText.Get("Cli_NpcPreviewActorUnavailable"));
    }

    /// <summary>Uses the GUI's semantic source and physical-winner contracts only when a seed requests generation.</summary>
    /// <returns>The appearance resolver, once-generated inventory, optional explicit order, and retained setting evidence.</returns>
    internal static (NpcAppearanceResolver Resolver, ActorInventoryGeneration Generation, PluginLoadOrder? Order,
        LoadOrderSelectionView? Selection) Load(
        NpcRenderSettings settings, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (settings.LoadOrder is { Length: > 0 })
        {
            var order = PluginLoadOrder.Open(LoadOrderOptions.ResolvePaths(settings.EsmPath, settings.LoadOrder),
                settings.AllowMissingMasters);
            var selected = LoadOrderSelectionView.LoadAsync(order, cancellationToken: cancellationToken)
                .GetAwaiter().GetResult();
            var resolver = NpcAppearanceResolver.Build(order, selected.Index, cancellationToken);
            var inspector = new ActorInspector(selected.Records, ActorSourceIdentity.FromSelectedView(selected));
            return (resolver, GenerateSelected(settings, resolver, inspector, cancellationToken), order, selected);
        }

        if (settings.AllowMissingMasters)
        {
            throw new ArgumentException("--allow-missing-masters requires --load-order.");
        }
        using var loaded = SemanticFileLoader.LoadAsync(settings.EsmPath, cancellationToken: cancellationToken)
            .GetAwaiter().GetResult();
        var scan = loaded.RawResult.EsmRecords;
        if (loaded.FileType != AnalysisFileType.EsmFile || loaded.Accessor is null || scan is null)
        {
            throw new InvalidOperationException(CliText.Get("Cli_NpcPreviewPluginRequired"));
        }
        var standalone = NpcAppearanceResolver.Build(new MmfMemoryAccessor(loaded.Accessor),
            loaded.RawResult.FileSize, scan.MainRecords, scan.BigEndianRecords > 0, scan.Game,
            cancellationToken: cancellationToken, localizedStrings: LocalizedStringTables.TryLoad(settings.EsmPath));
        standalone.DescribeSingleSource(settings.EsmPath);
        var identity = new ActorSourceIdentity
        {
            PrimaryFileName = Path.GetFileName(settings.EsmPath),
            Masters = PluginLoadOrder.ReadMasters(settings.EsmPath)
                .Select(name => new ActorMasterStatus(name, false)).ToArray()
        }.WithPluginRecordSource(scan);
        var standaloneInspector = new ActorInspector(loaded.Records, identity);
        var selectedSource = scan.Game == BethesdaGame.Skyrim
            ? NpcOriginalSkyrimSources.FromParsedSource(loaded, cancellationToken) : null;
        return (standalone, GenerateSelected(settings, standalone, standaloneInspector, cancellationToken), null, selectedSource);
    }

    /// <summary>Resolves the same filter namespace as rendering before drawing any random inventory choices.</summary>
    private static ActorInventoryGeneration GenerateSelected(NpcRenderSettings settings,
        NpcAppearanceResolver resolver, ActorInspector inspector, CancellationToken cancellationToken)
    {
        var appearances = NpcPipelineHelpers.ResolveAppearances(resolver, Path.GetFileName(settings.EsmPath),
            null, settings.NpcFilters);
        var creatures = NpcPipelineHelpers.ResolveCreatures(resolver, null, settings.NpcFilters);
        ValidateSelection(appearances?.Count ?? 0, creatures?.Count ?? 0);
        return Generate(inspector, appearances![0].NpcFormId, settings.PreviewPlayerLevel!.Value,
            settings.InventorySeed!.Value, cancellationToken);
    }
}
