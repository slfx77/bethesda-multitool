using System.IO.MemoryMappedFiles;
using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Games.Sources;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Core.Semantic.LoadOrder;

namespace BethesdaMultitool.CLI.Rendering.Npc;

/// <summary>Resolves an install with the existing Explore and Actors source policies, without inferring active mods.</summary>
internal static class ActorThumbnailInstall
{
    /// <summary>Accepts the same install wrappers as Explore and maps classic data folders to their install root.</summary>
    internal static GameSourceResolution ResolveFolder(string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var directory = new DirectoryInfo(Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)));
        if (!directory.Exists) throw new DirectoryNotFoundException($"Game installation not found: {path}");
        if (directory.Parent is { } parent &&
            (directory.Name.Equals("DATA", StringComparison.OrdinalIgnoreCase) ||
             directory.Name.Equals("ARENA2", StringComparison.OrdinalIgnoreCase)) &&
            ClassicGameLocator.DetectFromDirectory(parent.FullName) is { } profile &&
            directory.Name.Equals(profile.ClassicLooseRoot, StringComparison.OrdinalIgnoreCase))
        {
            return GameSourceResolver.DescribeClassic(directory.FullName, profile, parent.FullName);
        }

        return GameSourceResolver.ResolveFolder(directory.FullName, token);
    }

    /// <summary>Uses the existing game profile's master-name hints solely to recognize base-master filenames.</summary>
    internal static string SelectPrimary(IReadOnlyList<string> candidates)
    {
        var names = Enum.GetValues<BethesdaGame>().SelectMany(game => GameProfiles.For(game).MasterFileHints)
            .Select(name => name + ".esm").ToHashSet(StringComparer.OrdinalIgnoreCase);
        var matches = candidates.Where(path => names.Contains(Path.GetFileName(path))).ToArray();
        if (matches.Length == 0)
            throw new NotSupportedException("No recognized base master was found in this installation or its Data directory.");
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
        ActorThumbnailBatchOptions options, CancellationToken cancellationToken, GameSourceResolution? install = null)
    {
        install ??= ResolveFolder(options.Install, cancellationToken);
        if (install is { Kind: GameSourceKind.Install, DataDirectory: null })
            throw new NotSupportedException($"{install.Game} does not have a supported native actor assembly route.");
        var primary = SelectPrimary(install.RecordCandidates);
        var records = CaptureRecordSources(primary, options.LoadOrder);
        var game = GameDetector.DetectFromFile(primary).Game;
        if (game == BethesdaGame.Morrowind)
        {
            IReadOnlyList<string> paths = [primary];
            if (options.LoadOrder is { Length: > 0 } order)
            {
                paths = LoadOrderOptions.ResolvePaths(primary, order);
                // Reuse dependency validation. The TES3 merge supplies its own synthetic IDs.
                PluginLoadOrder.Create(paths, allowMissingMasters: false, EsmLoadOrderResolver.ReadTes3Masters);
            }
            var morrowind = await OpenMorrowindAsync(primary, paths, cancellationToken).ConfigureAwait(false);
            return (morrowind, primary, paths, records);
        }
        if (!NpcNativeCapturePolicy.ShouldUseNativeCapture(game, forceGpu: true))
            throw new NotSupportedException($"{game} does not support native actor thumbnails.");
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
        else if (game == BethesdaGame.Skyrim)
        {
            // Original Skyrim also needs the winning game settings from the semantic view.
            using var loaded = await SemanticFileLoader.LoadAsync(primary, cancellationToken: cancellationToken).ConfigureAwait(false);
            if (loaded.FileType != AnalysisFileType.EsmFile || loaded.Accessor is null || loaded.RawResult.EsmRecords is not { } scan)
                throw new InvalidDataException("The selected master has no analyzed actor record source.");
            var originalSkyrim = NpcOriginalSkyrimSources.FromParsedSource(loaded, cancellationToken);
            service = NpcBrowserService.TryCreateFromAnalyzedEsm(new MmfMemoryAccessor(loaded.Accessor),
                loaded.RawResult.FileSize, scan, scan.BigEndianRecords > 0, primary, assets,
                cancellationToken: cancellationToken, selectedSources: originalSkyrim);
        }
        else
        {
            service = OpenStandaloneActors(primary, game, assets, cancellationToken);
        }
        return (service ?? throw new NotSupportedException("No actor mesh sources or appearance records are available in the selected installation."), primary, sources, records);
    }

    /// <summary>Indexes appearance records in place; the returned service owns its decoded actors and archives.</summary>
    private static NpcBrowserService? OpenStandaloneActors(string primary, BethesdaGame game, BsaDiscoveryResult assets,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var file = File.OpenRead(primary);
        var length = file.Length;
        Span<byte> prefix = stackalloc byte[(int)Math.Min(length, 64)];
        file.ReadExactly(prefix);
        var bigEndian = EsmParser.IsBigEndian(prefix);
        var format = PluginFormat.Detect(prefix);
        if (EsmParser.ParseRecordHeader(prefix, bigEndian, format)?.Signature != "TES4")
        {
            throw new InvalidDataException("The selected master has no TES4 plugin header.");
        }

        using var mapping = MemoryMappedFile.CreateFromFile(file, null, 0, MemoryMappedFileAccess.Read,
            HandleInheritability.None, leaveOpen: true);
        using var view = mapping.CreateViewAccessor(0, length, MemoryMappedFileAccess.Read);
        var accessor = new MmfMemoryAccessor(view);
        var scan = EsmDescriptorScanner.ScanSelectedHeaders(accessor, length, format, bigEndian, game,
            signature => NpcAppearanceIndexBuilder.IsAppearanceRecord(signature, game), token);
        return NpcBrowserService.TryCreateFromAnalyzedEsm(accessor, length, scan, bigEndian, primary, assets,
            cancellationToken: token);
    }

    /// <summary>Reads TES3 NPCs and creatures from the selected files and mounts the same assets as the Actors tab.</summary>
    private static async Task<NpcBrowserService> OpenMorrowindAsync(string primary, IReadOnlyList<string> paths,
        CancellationToken cancellationToken)
    {
        var assets = AssetSourceDiscovery.Discover(primary, paths, includeLooseFiles: true,
            cancellationToken: cancellationToken);
        var records = await LoadMorrowindRecordsAsync(paths, cancellationToken).ConfigureAwait(false);
        return NpcBrowserService.TryCreateMorrowind(records, primary, assets, cancellationToken: cancellationToken)
            ?? throw new NotSupportedException("No Morrowind actor meshes were found in the selected installation.");
    }

    private static async Task<RecordCollection> LoadMorrowindRecordsAsync(
        IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        if (paths.Count == 1)
        {
            using var loaded = await SemanticFileLoader.LoadAsync(paths[0],
                new SemanticFileLoadOptions { Tes3DefinitionTypes = MorrowindActorSource.DefinitionTypes },
                cancellationToken: cancellationToken).ConfigureAwait(false);
            return loaded.Records;
        }
        var requests = paths.Select(path => new SemanticSourceRequest
            { FilePath = path, Tes3DefinitionTypes = MorrowindActorSource.DefinitionTypes });
        var sources = await SemanticSourceSetBuilder.LoadSourcesAsync(requests,
            cancellationToken: cancellationToken).ConfigureAwait(false);
        return sources.BuildMergedRecords() ?? throw new InvalidDataException("No Morrowind plugin records were loaded.");
    }
}
