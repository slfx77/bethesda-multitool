using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic;

namespace BethesdaMultitool.CLI.Rendering.Npc;

/// <summary>Resolves an install with the existing Explore and Actors source policies, without inferring active mods.</summary>
internal static class ActorThumbnailInstall
{
    /// <summary>Chooses a unique known base master; unrelated installed plugins never become active implicitly.</summary>
    internal static string ResolvePrimary(string install, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!Directory.Exists(install)) throw new DirectoryNotFoundException($"Game installation not found: {install}");
        if (ClassicGameLocator.DetectFromDirectory(install) is { } classic)
            throw new NotSupportedException($"{classic.Game} does not have a supported native actor assembly route.");
        var source = ExploreSourcePlanner.Create(install, cancellationToken);
        return SelectPrimary(source.RecordCandidates);
    }

    /// <summary>Uses the existing game profile's master-name hints solely to recognize base-master filenames.</summary>
    internal static string SelectPrimary(IReadOnlyList<string> candidates)
    {
        var names = Enum.GetValues<BethesdaGame>().SelectMany(game => GameProfiles.For(game).MasterFileHints)
            .Select(name => name + ".esm").ToHashSet(StringComparer.OrdinalIgnoreCase);
        var matches = candidates.Where(path => names.Contains(Path.GetFileName(path))).ToArray();
        if (matches.Length == 0)
            throw new NotSupportedException("No recognized base master was found in this installation or its Data directory. Native actor assembly supports Oblivion, Fallout 3, Fallout: New Vegas, and Skyrim.");
        if (matches.Length != 1)
            throw new ArgumentException("The installation contains multiple game base masters; select one game's Data directory.");
        return matches[0];
    }

    /// <summary>States the exact requested record order before parsing, preserving explicit single-plugin load orders.</summary>
    internal static ActorRecordSources CaptureRecordSources(string primary, string[]? loadOrder)
    {
        var explicitOrder = loadOrder is { Length: > 0 };
        IReadOnlyList<string> paths = explicitOrder
            ? LoadOrderOptions.ResolvePaths(primary, loadOrder!) : [Path.GetFullPath(primary)];
        return ActorRecordSources.Capture(explicitOrder ? ActorThumbnailSourceKind.LoadOrder : ActorThumbnailSourceKind.Plugin,
            paths);
    }

    /// <summary>Prepares detached appearance data and owns archive leases exactly as the existing Actors service does.</summary>
    internal static async Task<(NpcBrowserService Service, string Primary, IReadOnlyList<string> Sources,
        ActorRecordSources Records)> OpenAsync(
        ActorThumbnailBatchOptions options, CancellationToken cancellationToken)
    {
        var primary = ResolvePrimary(options.Install, cancellationToken);
        var records = CaptureRecordSources(primary, options.LoadOrder);
        var game = GameDetector.DetectFromFile(primary).Game;
        if (!NpcNativeCapturePolicy.ShouldUseNativeCapture(game, forceGpu: true))
            throw new NotSupportedException($"{game} does not have a qualified native actor assembly route. Supported games: Oblivion, Fallout 3, Fallout: New Vegas, and Skyrim.");
        var selection = await SelectedViewCli.LoadAsync(primary, options.LoadOrder, false, cancellationToken).ConfigureAwait(false);
        var sources = selection?.Order.Entries.Select(entry => entry.Path).ToArray() ?? [primary];
        var assets = AssetSourceDiscovery.Discover(primary, sources, includeLooseFiles: true,
            cancellationToken: cancellationToken);
        NpcBrowserService? service;
        if (selection is not null)
        {
            var resolver = NpcAppearanceResolver.Build(selection.Order, selection.Index, cancellationToken);
            service = NpcBrowserService.TryCreateFromResolver(resolver, primary, assets,
                cancellationToken: cancellationToken, selectedSources: selection);
        }
        else
        {
            using var loaded = await SemanticFileLoader.LoadAsync(primary, cancellationToken: cancellationToken).ConfigureAwait(false);
            if (loaded.FileType != AnalysisFileType.EsmFile || loaded.Accessor is null || loaded.RawResult.EsmRecords is not { } scan)
                throw new InvalidDataException("The selected master has no analyzed actor record source.");
            var originalSkyrim = game == BethesdaGame.Skyrim
                ? NpcOriginalSkyrimSources.FromParsedSource(loaded, cancellationToken) : null;
            service = NpcBrowserService.TryCreateFromAnalyzedEsm(new MmfMemoryAccessor(loaded.Accessor),
                loaded.RawResult.FileSize, scan, scan.BigEndianRecords > 0, primary, assets,
                cancellationToken: cancellationToken, selectedSources: originalSkyrim);
        }
        return (service ?? throw new NotSupportedException("No actor mesh sources or appearance records are available in the selected installation."), primary, sources, records);
    }
}
