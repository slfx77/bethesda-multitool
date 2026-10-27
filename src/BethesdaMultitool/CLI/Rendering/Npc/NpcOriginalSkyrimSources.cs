// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Localization;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Core.Semantic.LoadOrder;

namespace BethesdaMultitool.CLI.Rendering.Npc;

/// <summary>Retains original Skyrim appearance and setting evidence from one standalone semantic load.</summary>
internal static class NpcOriginalSkyrimSources
{
    /// <summary>Closes the plugin mapping after decoding both inputs; the returned snapshots own no file handle.</summary>
    internal static (NpcAppearanceResolver Resolver, LoadOrderSelectionView Selection) Load(
        string path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var loaded = SemanticFileLoader.LoadAsync(path, cancellationToken: cancellationToken)
            .GetAwaiter().GetResult();
        if (loaded.FileType != AnalysisFileType.EsmFile || loaded.Accessor is null ||
            loaded.RawResult.EsmRecords is not { Game: BethesdaGame.Skyrim } scan)
        {
            throw new NotSupportedException("Original Skyrim actor preparation requires an analyzed original Skyrim plugin.");
        }
        var resolver = NpcAppearanceResolver.Build(new MmfMemoryAccessor(loaded.Accessor), loaded.RawResult.FileSize,
            scan.MainRecords, scan.BigEndianRecords > 0, scan.Game, cancellationToken: cancellationToken,
            localizedStrings: LocalizedStringTables.TryLoad(path));
        resolver.DescribeSingleSource(path);
        return (resolver, FromParsedSource(loaded, cancellationToken));
    }

    /// <summary>Reuses original GMST records and their physical headers; missing masters remain explicit.</summary>
    internal static LoadOrderSelectionView FromParsedSource(UnifiedAnalysisResult loaded, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(loaded);
        cancellationToken.ThrowIfCancellationRequested();
        if (loaded.FileType != AnalysisFileType.EsmFile || loaded.Records.Game != BethesdaGame.Skyrim ||
            loaded.RawResult.EsmRecords is not { Game: BethesdaGame.Skyrim } scan)
        {
            throw new NotSupportedException("Original Skyrim setting evidence requires the retained original plugin parse.");
        }
        var order = PrimaryPluginOrder.Create(loaded.FilePath, [], PluginLoadOrder.ReadMasters);
        var selected = LoadOrderSelectionView.FromParsedSources(order, [(order.Entries[0], loaded.Records, scan)]);
        cancellationToken.ThrowIfCancellationRequested();
        return selected;
    }
}
