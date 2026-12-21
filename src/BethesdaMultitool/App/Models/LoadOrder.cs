using System.Collections.ObjectModel;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Export;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Subtitles;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool;

/// <summary>
///     Manages the ordered collection of supplementary load order entries.
///     Provides methods for merging resolvers and finding the best RecordCollection
///     for world map terrain.
/// </summary>
internal sealed class LoadOrder : IDisposable
{
    public ObservableCollection<LoadOrderEntry> Entries { get; } = [];

    /// <summary>Optional subtitles CSV path, loaded separately from the file-based load order.</summary>
    public string? SubtitleCsvPath { get; set; }

    /// <summary>Subtitle index loaded from CSV, if any.</summary>
    public SubtitleIndex? Subtitles { get; set; }

    public bool HasData => Entries.Count > 0 || Subtitles != null;
    private Task<LoadOrderSelectionView?>? _selectionTask;
    private RecordCollection? _selectionPrimary;
    internal LoadOrderSelectionView? SelectedView => _selectionTask is { IsCompletedSuccessfully: true } ? _selectionTask.Result : null;
    private Task<(RecordCollection Records, FormIdResolver Resolver)>? _tes3ViewTask;
    internal (RecordCollection Records, FormIdResolver Resolver)? Tes3View =>
        _tes3ViewTask is { IsCompletedSuccessfully: true } ? _tes3ViewTask.Result : null;

    /// <summary>
    ///     Games whose physical plugin winners can supply the selected-record view.
    /// </summary>
    private static bool SupportsSelectedRecords(BethesdaGame game) =>
        game is BethesdaGame.Oblivion or BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas or BethesdaGame.Skyrim;

    /// <summary>Keeps the physical headers and group evidence used to select records once a supplementary parse finishes.</summary>
    internal static EsmRecordScanResult? CaptureSelectionEvidence(BethesdaGame game, EsmRecordScanResult? scan) =>
        scan is null || !SupportsSelectedRecords(game) ? null : new EsmRecordScanResult
        {
            Game = scan.Game,
            MainRecords = scan.MainRecords,
            EditorIds = scan.EditorIds,
            PlacementGroups = scan.PlacementGroups,
            LandRecords = scan.LandRecords
        };

    /// <summary>Called on the UI thread; parse snapshots are selected once off-thread for every consumer.</summary>
    /// <remarks>Dialogue explicitly requests standalone Fallout source ownership when opened. Other Fallout
    /// consumers keep their existing lightweight default until that selection or supplementary files are requested.
    /// Native actor profile and timeline admission remain the responsibility of speech preparation.</remarks>
    internal Task<LoadOrderSelectionView?> GetSelectedViewAsync(string? primaryPath, AnalysisFileType primaryType,
        RecordCollection? primaryRecords, EsmRecordScanResult? primaryScan, bool forDialogue = false)
    {
        if (primaryType != AnalysisFileType.EsmFile || primaryPath == null || primaryRecords == null ||
            !SupportsSelectedRecords(primaryRecords.Game))
        {
            return Task.FromResult<LoadOrderSelectionView?>(null);
        }
        if (_selectionTask != null && ReferenceEquals(primaryRecords, _selectionPrimary)) { return _selectionTask; }
        var game = primaryRecords.Game;
        if (Entries.Count == 0 && game != BethesdaGame.Skyrim &&
            !(forDialogue && game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas))
        {
            return Task.FromResult<LoadOrderSelectionView?>(null);
        }
        // The physical winner view opens standalone full plugins. Keep the merged view for other Oblivion sources.
        if (game == BethesdaGame.Oblivion && (!File.Exists(primaryPath) ||
            Entries.Any(entry => entry.MountedSource is not null || entry.FileType != AnalysisFileType.EsmFile ||
                entry.Records?.Game != BethesdaGame.Oblivion)))
        {
            return Task.FromResult<LoadOrderSelectionView?>(null);
        }
        var entries = Entries.Select(e => (e.FilePath, e.FileType, e.Records, e.SelectionEvidence)).ToArray();
        _selectionPrimary = primaryRecords;
        _selectionTask = Task.Run<LoadOrderSelectionView?>(() =>
        {
            if (primaryScan == null || entries.Any(e => e.FileType != AnalysisFileType.EsmFile ||
                    e.Records?.Game != primaryRecords.Game || e.SelectionEvidence == null))
            {
                throw new InvalidOperationException("A plugin load order requires parsed plugins from the same game. Open a capture separately for a master-backed preview.");
            }
            var order = PrimaryPluginOrder.Create(primaryPath, entries.Select(e => e.FilePath).ToArray(), PluginLoadOrder.ReadMasters);
            var sources = order.Entries.Select(entry =>
            {
                if (entry.Path.Equals(Path.GetFullPath(primaryPath), StringComparison.OrdinalIgnoreCase))
                {
                    return (entry, primaryRecords, primaryScan);
                }
                var source = entries.Single(e => Path.GetFullPath(e.FilePath).Equals(entry.Path, StringComparison.OrdinalIgnoreCase));
                return (entry, source.Records!, source.SelectionEvidence!);
            }).ToArray();
            // The active session holds the primary file open while its Records and Dialogue views use it.
            return LoadOrderSelectionView.FromParsedSources(order, sources, keepSingleMasterSchemaTreesLazy: true);
        });
        return _selectionTask;
    }

    /// <summary>Builds one TES3 view for the tabs that work with synthetic FormIDs.</summary>
    internal Task PrepareTes3ViewAsync(string? primaryPath, AnalysisFileType primaryType,
        RecordCollection? primary, IReadOnlyList<string>? mountedPrimaryMasters)
    {
        if (primaryPath is null || primaryType != AnalysisFileType.EsmFile || primary is not { IsTes3: true } ||
            Entries.Count == 0 || Entries.Any(entry => entry.FileType != AnalysisFileType.EsmFile ||
                entry.Records is not { IsTes3: true }))
        {
            return Task.CompletedTask;
        }

        if (_tes3ViewTask is not null)
        {
            return _tes3ViewTask;
        }

        // Capture the parsed records and mounted headers before leaving the UI thread.
        (string Path, RecordCollection Records, IReadOnlyList<string>? Masters)[] sources =
        [
            (primaryPath, primary, mountedPrimaryMasters),
            .. Entries.Select(entry => (entry.FilePath, entry.Records!, entry.MountedAnalysis?.MountedPluginMasters))
        ];

        _tes3ViewTask = Task.Run(() =>
        {
            var records = MergeTes3Plugins(sources);
            return (records, records.CreateResolver());
        });
        return _tes3ViewTask;
    }

    private static RecordCollection MergeTes3Plugins(
        IReadOnlyList<(string Path, RecordCollection Records, IReadOnlyList<string>? Masters)> sources)
    {
        if (sources.Count > Tes3FormIdScheme.MaxLoadIndex + 1)
        {
            throw new InvalidDataException("The Morrowind selection has more than 255 plugins.");
        }

        var byName = sources.ToDictionary(source => Path.GetFileName(source.Path), StringComparer.OrdinalIgnoreCase);
        var ordered = new List<(string Path, RecordCollection Records)>(sources.Count);
        var pending = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var placed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in sources)
        {
            AddWithMasters(source);
        }

        void AddWithMasters((string Path, RecordCollection Records, IReadOnlyList<string>? Masters) source)
        {
            var name = Path.GetFileName(source.Path);
            if (placed.Contains(name)) return;
            if (!pending.Add(name))
            {
                throw new InvalidDataException($"Morrowind plugin dependencies form a cycle at {name}.");
            }

            foreach (var master in source.Masters ?? EsmLoadOrderResolver.ReadTes3Masters(source.Path))
            {
                if (byName.TryGetValue(master, out var dependency))
                {
                    AddWithMasters(dependency);
                }
            }
            pending.Remove(name);
            placed.Add(name);
            ordered.Add((source.Path, source.Records));
        }

        var merged = ordered[0].Records;
        for (var index = 1; index < ordered.Count; index++)
        {
            merged = merged.MergeWith(Tes3LoadOrderNamespacer.Namespaced(ordered[index].Records, index));
        }

        // The fold can retain cells from individual sources. Copy their lists before filling missing models.
        merged = merged with
        {
            Cells = merged.Cells.Select(cell => cell with { PlacedObjects = [.. cell.PlacedObjects] }).ToList()
        };
        merged.RelinkWorldspaceCells().ResolvePlacedModels();
        Tes3PluginNames.Register(merged, [.. ordered.Select(source => Path.GetFileName(source.Path))]);
        return merged;
    }

    /// <summary>
    ///     Builds a merged resolver from all loaded entries, folded in load order.
    ///     Later entries override earlier ones (higher index wins).
    /// </summary>
    public FormIdResolver? BuildMergedResolver()
    {
        FormIdResolver? merged = null;
        foreach (var entry in Entries)
        {
            if (entry.Resolver == null) continue;
            merged = merged == null
                ? entry.Resolver
                : entry.Resolver.MergeWith(merged);
        }

        return merged;
    }

    /// <summary>
    ///     Builds a single RecordCollection by merging all loaded entry records in load order.
    ///     Later entries override earlier ones for duplicate FormIDs.
    ///     Returns null if no entries have records.
    ///     <paramref name="primaryFilePath" /> is the FULL PATH of the session's externally-merged
    ///     primary plugin — its MAST list anchors the load-order slots so TES4-family entries'
    ///     master references resolve where the unstamped primary's raw FormIDs already point
    ///     (see <see cref="Tes4LoadOrderFormIdMapper" />).
    /// </summary>
    public RecordCollection? BuildMergedRecords(string? primaryFilePath = null) =>
        BuildMergedRecordsFrom([.. Entries], primaryFilePath);

    /// <summary>
    ///     Snapshot-based variant for WORKER threads: <see cref="Entries" /> is an
    ///     ObservableCollection the UI thread mutates, so callers snapshot it on the UI thread
    ///     (<c>Entries.ToList()</c>) and run this allocation-heavy merge/rebase off-thread — it costs
    ///     seconds with a DLC-sized load order and used to hard-freeze the UI from the data-browser
    ///     and world-map populates.
    /// </summary>
    public static RecordCollection? BuildMergedRecordsFrom(
        IReadOnlyList<LoadOrderEntry> entries, string? primaryFilePath = null,
        IReadOnlyList<string>? mountedPrimaryMasters = null)
    {
        // TES4-family plugins carry file-local mod indices in their FormID high bytes (every DLC's own
        // records are raw 0x01xxxxxx); rebase them into shared load-order slots so unrelated records
        // from different plugins stop colliding on merge (see Tes4LoadOrderFormIdMapper).
        IReadOnlyList<string> ReadMasters(string path)
        {
            if (mountedPrimaryMasters is not null && string.Equals(primaryFilePath, path, StringComparison.OrdinalIgnoreCase))
                return mountedPrimaryMasters;
            var mounted = entries.FirstOrDefault(entry => entry.MountedSource is not null &&
                string.Equals(entry.FilePath, path, StringComparison.OrdinalIgnoreCase));
            return mounted is null ? Tes4LoadOrderFormIdMapper.ReadMasters(path)
                : mounted.MountedAnalysis?.MountedPluginMasters ?? [];
        }

        var tes4Mapper = Tes4LoadOrderFormIdMapper.TryCreate(
            entries.Select(entry => entry.FilePath).ToList(),
            primaryFilePath, ReadMasters);

        RecordCollection? merged = null;
        for (var i = 0; i < entries.Count; i++)
        {
            var records = entries[i].Records;
            if (records == null) continue;

            // TES3 plugins carry only file-local synthetic FormIDs; stamp each entry with a load index so
            // distinct records from different plugins don't collide on merge (no-op for other games). The
            // Load Order is supplementary to the externally-loaded primary file, which holds the unstamped
            // 0x00 range, so entries start at index 1 to stay clear of it (see Tes3LoadOrderNamespacer).
            records = Tes3LoadOrderNamespacer.Namespaced(records, i + 1);
            if (tes4Mapper is not null)
            {
                records = tes4Mapper.Namespaced(records, entries[i].FilePath);
            }

            merged = merged == null ? records : merged.MergeWith(records);
        }

        return merged;
    }

    /// <summary>
    ///     Returns the RecordCollection from the last loaded entry that has one.
    ///     This provides the "winning" terrain data for world map rendering,
    ///     matching game behavior where the last-loaded ESM's worldspace data wins.
    /// </summary>
    public RecordCollection? GetTerrainRecords()
    {
        for (var i = Entries.Count - 1; i >= 0; i--)
        {
            if (Entries[i].Records != null)
                return Entries[i].Records;
        }

        return null;
    }

    /// <summary>
    ///     Returns the file path of the entry providing terrain records.
    /// </summary>
    public string? GetTerrainFilePath()
    {
        for (var i = Entries.Count - 1; i >= 0; i--)
        {
            if (Entries[i].Records != null)
                return Entries[i].FilePath;
        }

        return null;
    }

    public void Dispose()
    {
        _selectionTask = null;
        _selectionPrimary = null;
        _tes3ViewTask = null;
        foreach (var entry in Entries)
            entry.Dispose();
        Entries.Clear();
        Subtitles = null;
        SubtitleCsvPath = null;
    }
}
