using System.Diagnostics;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.FileFormat;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Coverage;
using BethesdaMultitool.Core.Formats.Esm.Enums;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Esm.Utilities;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Esm.Analysis.FileAnalysis;

/// <summary>
///     Analyzes complete ESM/ESP files for the Single File Analysis tab.
///     Uses EsmParser directly instead of fragment scanning.
///     Data extraction helpers live in <see cref="EsmDataExtractor" />.
/// </summary>
public static class EsmFileAnalyzer
{
    /// <summary>
    ///     Analyzes an ESM/ESP file and returns results compatible with the existing UI.
    ///     All heavy work runs on a thread-pool thread to keep the UI responsive.
    ///     <see cref="IProgress{T}.Report" /> marshals progress updates back to the UI thread automatically.
    /// </summary>
    public static async Task<AnalysisResult> AnalyzeAsync(
        string filePath,
        IProgress<AnalysisProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        return await AnalyzeAsync(filePath, progress, false, cancellationToken);
    }

    /// <summary>
    ///     Analyzes an ESM/ESP file with an explicit verbose-logging flag. All heavy work runs
    ///     on a thread-pool thread.
    /// </summary>
    public static async Task<AnalysisResult> AnalyzeAsync(
        string filePath,
        IProgress<AnalysisProgress>? progress,
        bool verbose,
        CancellationToken cancellationToken = default)
    {
        return await Task.Run(() => AnalyzeCore(filePath, progress, verbose, cancellationToken), cancellationToken);
    }

    internal static async Task<EsmAnalysisArtifacts> AnalyzeWithArtifactsAsync(
        string filePath,
        IProgress<AnalysisProgress>? progress,
        bool verbose,
        CancellationToken cancellationToken = default)
    {
        return await Task.Run(() => AnalyzeArtifactsCore(filePath, progress, verbose, true, cancellationToken),
            cancellationToken);
    }

    /// <summary>Tries a definition lookup and uses the same input for full analysis if needed.</summary>
    internal static Task<AnalysisResult> AnalyzeWithDefinitionLookupAsync(
        string filePath, IReadOnlyList<string> ids, IProgress<AnalysisProgress>? progress,
        bool verbose, CancellationToken cancellationToken)
    {
        return Task.Run(() => AnalyzeArtifactsCore(filePath, progress, verbose, false, cancellationToken,
            definitionIds: ids).Result, cancellationToken);
    }

    /// <summary>Reads and closes one seekable cabinet member. Its snapshot also backs deferred record reads.</summary>
    internal static Task<EsmAnalysisArtifacts> AnalyzeMountedWithArtifactsAsync(
        string sourceIdentity, Func<Stream> openRead, IProgress<AnalysisProgress>? progress,
        bool verbose, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(openRead);
        return Task.Run(() => AnalyzeArtifactsCore(sourceIdentity, progress, verbose, true, cancellationToken, openRead),
            cancellationToken);
    }

    /// <summary>
    ///     Synchronous core of ESM analysis. Runs entirely on the calling thread (expected to be a thread-pool thread).
    /// </summary>
    private static AnalysisResult AnalyzeCore(
        string filePath,
        IProgress<AnalysisProgress>? progress,
        bool verbose,
        CancellationToken cancellationToken)
    {
        return AnalyzeArtifactsCore(filePath, progress, verbose, false, cancellationToken).Result;
    }

    private static byte[] ReadPluginBytes(string filePath, Func<Stream>? openRead,
        IProgress<AnalysisProgress>? progress, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var input = openRead is null ? File.OpenRead(filePath) : openRead();
        if (!input.CanRead || !input.CanSeek)
        {
            throw new InvalidDataException($"A readable, seekable plugin stream is required: {filePath}");
        }

        var length = input.Length;
        progress?.Report(new AnalysisProgress { Phase = "Loading", PercentComplete = 4, TotalBytes = length });
        cancellationToken.ThrowIfCancellationRequested();
        if (length > Array.MaxLength)
        {
            throw new IOException($"Plugin exceeds the in-memory parser capacity: {filePath}");
        }

        input.Position = 0;
        var bytes = GC.AllocateUninitializedArray<byte>(checked((int)length));
        var position = 0;
        while (position < bytes.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = input.Read(bytes, position, Math.Min(bytes.Length - position, 1024 * 1024));
            if (count == 0)
            {
                throw new EndOfStreamException($"Plugin ended at byte {position} of {length}: {filePath}");
            }
            position += count;
        }
        return bytes;
    }

    private static EsmAnalysisArtifacts AnalyzeArtifactsCore(
        string filePath,
        IProgress<AnalysisProgress>? progress,
        bool verbose,
        bool retainFileBuffer,
        CancellationToken cancellationToken,
        Func<Stream>? openRead = null,
        IReadOnlyList<string>? definitionIds = null)
    {
        var logger = Logger.Instance;
        var previousLevel = logger.Level;
        if (verbose && previousLevel < LogLevel.Debug)
        {
            logger.Level = LogLevel.Debug;
        }

        try
        {
            if (verbose)
            {
                logger.Info($"[ESM Analysis] Starting analysis of: {filePath}");
            }

            var stopwatch = Stopwatch.StartNew();
            var fileData = ReadPluginBytes(filePath, openRead, progress, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            if (definitionIds is { Count: > 0 } &&
                EsmDefinitionScanner.TryAnalyze(filePath, fileData, definitionIds, progress, cancellationToken)
                    is { } definitions)
            {
                definitions.AnalysisTime = stopwatch.Elapsed;
                return new EsmAnalysisArtifacts(definitions, retainFileBuffer ? fileData : null);
            }

            var fileName = Path.GetFileName(filePath);
            var result = new AnalysisResult { FilePath = filePath, FileSize = fileData.LongLength };

            // Phase 2: Parse file header (8%)
            progress?.Report(new AnalysisProgress
            {
                Phase = "Parsing Header",
                PercentComplete = 8,
                TotalBytes = result.FileSize
            });

            var header = EsmParser.ParseFileHeader(fileData);
            if (openRead != null)
            {
                // ParseFileHeader also serves prefix-only sniffers and accepts partial headers. All
                // master slots used to resolve linked records must come from a complete header here.
                if (header != null)
                {
                    var format = PluginFormat.Detect(fileData);
                    var record = EsmParser.ParseRecordHeader(fileData, header.IsBigEndian, format);
                    if (record == null || record.DataSize > fileData.LongLength - format.RecordHeaderSize)
                    {
                        throw new InvalidDataException($"Truncated plugin header in cabinet member: {filePath}");
                    }
                }
                result.MountedPluginMasters = header?.Masters ?? Tes3PluginMasters.Read(fileData)
                    ?? throw new InvalidDataException($"Cabinet member has no valid plugin header: {filePath}");
                result.MountedPluginBytes = fileData;
            }
            var isBigEndian = EsmParser.IsBigEndian(fileData);
            result.BuildType = isBigEndian ? "Big-endian ESM" : "Little-endian ESM";

            cancellationToken.ThrowIfCancellationRequested();

            // Phase 3: Enumerate all records (10-55%)
            progress?.Report(new AnalysisProgress
            {
                Phase = "Scanning Records",
                PercentComplete = 10,
                TotalBytes = result.FileSize
            });

            // Drive the 10→55% band smoothly off the scanner's top-level progress instead of jumping in
            // one step (seconds of dead air on ~1 GB ESMs). Throttle in the producer (~1% / 30 ms) so the
            // UI DispatcherQueue is never flooded regardless of how fast the scan walks.
            var scanTotal = result.FileSize;
            var lastReportedPct = 10.0;
            var reportTimer = Stopwatch.StartNew();
            var descriptorScan = EsmDescriptorScanner.Scan(fileData, bytesScanned =>
            {
                var pct = scanTotal <= 0
                    ? 10.0
                    : 10.0 + Math.Min(bytesScanned, scanTotal) / (double)scanTotal * 45.0;
                if (pct - lastReportedPct < 1.0 || reportTimer.ElapsedMilliseconds < 30)
                {
                    return;
                }

                lastReportedPct = pct;
                reportTimer.Restart();
                progress?.Report(new AnalysisProgress
                {
                    Phase = "Scanning Records",
                    PercentComplete = pct,
                    BytesProcessed = bytesScanned,
                    TotalBytes = scanTotal
                });
            }, extractLandRecords: true, cancellationToken);
            var grupHeaders = descriptorScan.GrupHeaders;
            var mainRecords = descriptorScan.ScanResult.MainRecords;

            // Report progress during record processing
            progress?.Report(new AnalysisProgress
            {
                Phase = "Scanning Records",
                PercentComplete = 55,
                FilesFound = mainRecords.Count,
                TotalBytes = result.FileSize
            });

            if (verbose)
            {
                logger.Info($"[ESM Analysis] Parsed {grupHeaders.Count:N0} GRUP headers");
            }

            cancellationToken.ThrowIfCancellationRequested();

            // Phase 4: Convert to EsmRecordScanResult (58-68%)
            progress?.Report(new AnalysisProgress
            {
                Phase = "Building Index",
                PercentComplete = 58,
                FilesFound = mainRecords.Count
            });

            var consoleWorldRegions = descriptorScan.ScanResult.ConsoleWorldRegions;
            var (cellToWorldspace, landToWorldspace, cellToRefrMap, topicToInfoMap, landToCellMap,
                    pathgridToCellMap) =
                BuildAllMaps(mainRecords, grupHeaders, consoleWorldRegions, cancellationToken);
            if (verbose)
            {
                logger.Info($"[ESM Analysis] Cell\u2192Worldspace map: {cellToWorldspace.Count} cells mapped " +
                            $"(from {grupHeaders.Count(g => g.GroupType == 1)} World Children GRUPs and " +
                            $"{consoleWorldRegions.Count} console world regions)");
                logger.Info($"[ESM Analysis] LAND\u2192Worldspace map: {landToWorldspace.Count} LAND records mapped");
                logger.Info($"[ESM Analysis] Cell\u2192REFR map: {cellToRefrMap.Count} cells with " +
                            $"{cellToRefrMap.Values.Sum(v => v.Count)} placed references");
                logger.Info($"[ESM Analysis] Topic\u2192INFO map: {topicToInfoMap.Count} topics with " +
                            $"{topicToInfoMap.Values.Sum(v => v.Count)} child INFOs");
                logger.Info($"[ESM Analysis] LAND\u2192Cell map: {landToCellMap.Count} LAND records mapped " +
                            "to parent cell (structural)");
            }

            // The detector names the game of a file with a TES4 header, or of one the scan walked as TES3 framing
            // (ScanTes3, the "TES3" magic GameDetector answers Morrowind for): a TES3 load is Morrowind from here
            // on, its scan and its parsed collection alike. Anything else (a "TES4" too short for a record header, a
            // file that is no plugin) stays Unknown: ungated, the detector would name it New Vegas
            // (PluginFormat.Detect's fallback).
            result.EsmRecords = descriptorScan.ScanResult with
            {
                Game = header != null || descriptorScan.ScanResult.IsTes3
                    ? GameDetector.DetectFromBytes(fileData, fileName).Game
                    : BethesdaGame.Unknown,
                PluginMasterCount = header?.Masters.Count,
                PluginFileName = fileName,
                PluginMasterFileNames = header?.Masters,
                CellToWorldspaceMap = cellToWorldspace,
                LandToWorldspaceMap = landToWorldspace,
                CellToRefrMap = cellToRefrMap,
                TopicToInfoMap = topicToInfoMap,
                LandToCellMap = landToCellMap,
                PathgridToCellMap = pathgridToCellMap,
                PersistentCellContainerFormIds = BuildPersistentCellContainerSet(
                    mainRecords.Where(r => r.RecordType == "CELL").Select(r => (r.Offset, r.FormId)),
                    grupHeaders, cancellationToken)
            };

            // Extract LAND records for heightmap rendering in World tab. A TES4 scan parsed them while it had each
            // payload inflated; only TES3 framing still reads them here.
            if (descriptorScan.LandRecords is { } scannedLands)
            {
                EsmWorldExtractor.PublishLandRecords(scannedLands, result.EsmRecords, cancellationToken);
            }
            else
            {
                EsmWorldExtractor.ExtractLandRecords(new ByteArrayMemoryAccessor(fileData), result.FileSize,
                    result.EsmRecords, cancellationToken);
            }

            // Log record counts for debugging
            if (verbose)
            {
                var npcCount = mainRecords.Count(r => r.RecordType == "NPC_");
                logger.Info(
                    $"[ESM Analysis] Total records: {mainRecords.Count}, NPC_: {npcCount}");
            }

            cancellationToken.ThrowIfCancellationRequested();

            // Phase 5: Build FormID map (68-72%)
            progress?.Report(new AnalysisProgress
            {
                Phase = "Mapping FormIDs",
                PercentComplete = 68,
                FilesFound = mainRecords.Count
            });

            result.FormIdMap = descriptorScan.FormIdMap;
            if (verbose)
            {
                logger.Info($"[FormIdMap] Built map: {result.FormIdMap.Count} entries.");
            }

            // Phase 6: Populate carved files for Memory Map (72-78%)
            progress?.Report(new AnalysisProgress
            {
                Phase = "Building Memory Map",
                PercentComplete = 72,
                FilesFound = mainRecords.Count
            });

            PopulateCarvedFiles(result, mainRecords, grupHeaders, header, isBigEndian);

            stopwatch.Stop();
            result.AnalysisTime = stopwatch.Elapsed;

            progress?.Report(new AnalysisProgress
            {
                Phase = "Analysis Complete",
                PercentComplete = 80,
                FilesFound = mainRecords.Count
            });

            if (verbose)
            {
                logger.Info($"[ESM Analysis] Complete. Time: {stopwatch.Elapsed}, Records: {mainRecords.Count}");
            }

            return new EsmAnalysisArtifacts(result, retainFileBuffer ? fileData : null);
        }
        finally
        {
            if (verbose)
            {
                logger.Level = previousLevel;
            }
        }
    }

    /// <summary>
    ///     CELLs that sit directly under a worldspace's Type-1 World Children GRUP without an enclosing
    ///     Type-4/5 exterior block — the worldspace persistent-cell containers ("dummy" cells). This is
    ///     structural, not heuristic: a TES4 dummy can carry XCLC (0,0) (SETheFringe) while a TES4 real
    ///     exterior cell can omit XCLC entirely (Toddland), so grid presence alone cannot tell them apart.
    /// </summary>
    internal static HashSet<uint> BuildPersistentCellContainerSet(
        IEnumerable<(long Offset, uint FormId)> cellRecords,
        List<GrupHeaderInfo> grupHeaders,
        CancellationToken cancellationToken = default)
    {
        var worldChildren = new SortedIntervalMap(
            grupHeaders.Where(g => g.GroupType == 1).ToList());
        var exteriorBlocks = new SortedIntervalMap(
            grupHeaders.Where(g => g.GroupType is 4 or 5).ToList());

        var containers = new HashSet<uint>();
        foreach (var (offset, formId) in cellRecords)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (worldChildren.FindContainingInterval(offset) >= 0 &&
                exteriorBlocks.FindContainingInterval(offset) < 0)
            {
                containers.Add(formId);
            }
        }

        return containers;
    }

    /// <summary>
    ///     Builds the record-to-GRUP mapping dictionaries in a single pass over the records list.
    ///     Uses <see cref="SortedIntervalMap" /> for O(log n) GRUP lookups per record instead of O(n) linear scans.
    ///     A CELL or LAND takes its world from a World Children GRUP or from one of <paramref name="worldRegions" />
    ///     (the Oblivion Xbox 360 master's moved exterior blocks, <see cref="OblivionConsoleWorldRegions" />; empty
    ///     for every other plugin).
    /// </summary>
    internal static (
        Dictionary<uint, uint> CellToWorldspace,
        Dictionary<uint, uint> LandToWorldspace,
        Dictionary<uint, List<uint>> CellToRefr,
        Dictionary<uint, List<uint>> TopicToInfo,
        Dictionary<uint, uint> LandToCell,
        Dictionary<uint, uint> PathgridToCell)
        BuildAllMaps(List<DetectedMainRecord> records, List<GrupHeaderInfo> grupHeaders,
            IReadOnlyList<GrupHeaderInfo> worldRegions, CancellationToken cancellationToken = default)
    {
        var cellToWorldspace = new Dictionary<uint, uint>();
        var landToWorldspace = new Dictionary<uint, uint>();
        var cellToRefr = new Dictionary<uint, List<uint>>();
        var topicToInfo = new Dictionary<uint, List<uint>>();
        var landToCell = new Dictionary<uint, uint>();
        var pathgridToCell = new Dictionary<uint, uint>();

        var worldChildren = OblivionConsoleWorldRegions.WorldChildren(grupHeaders, worldRegions);
        var cellChildren = new SortedIntervalMap(
            grupHeaders.Where(g => g.GroupType is 8 or 9 or 10).ToList());
        var topicChildren = new SortedIntervalMap(
            grupHeaders.Where(g => g.GroupType == 7).ToList());

        foreach (var record in records)
        {
            cancellationToken.ThrowIfCancellationRequested();
            switch (record.RecordType)
            {
                case "CELL":
                {
                    var idx = worldChildren.FindContainingInterval(record.Offset);
                    if (idx >= 0)
                    {
                        cellToWorldspace[record.FormId] = worldChildren.GetLabelAsFormId(idx);
                    }

                    break;
                }
                case "LAND":
                {
                    var worldIdx = worldChildren.FindContainingInterval(record.Offset);
                    if (worldIdx >= 0)
                    {
                        landToWorldspace[record.FormId] = worldChildren.GetLabelAsFormId(worldIdx);
                    }

                    var cellIdx = cellChildren.FindContainingInterval(record.Offset);
                    if (cellIdx >= 0)
                    {
                        landToCell[record.FormId] = cellChildren.GetLabelAsFormId(cellIdx);
                    }

                    break;
                }
                case "PGRD":
                {
                    // TES4-era pathgrids live in the cell's Temporary Children GRUP like LAND and
                    // carry no cell linkage of their own — structural parentage is the only source.
                    var cellIdx = cellChildren.FindContainingInterval(record.Offset);
                    if (cellIdx >= 0)
                    {
                        pathgridToCell[record.FormId] = cellChildren.GetLabelAsFormId(cellIdx);
                    }

                    break;
                }
                case { } type when PlacedRecordTypes.IsPlaced(type):
                {
                    var idx = cellChildren.FindContainingInterval(record.Offset);
                    if (idx >= 0)
                    {
                        var cellFormId = cellChildren.GetLabelAsFormId(idx);
                        if (!cellToRefr.TryGetValue(cellFormId, out var list))
                        {
                            list = [];
                            cellToRefr[cellFormId] = list;
                        }

                        list.Add(record.FormId);
                    }

                    break;
                }
                case "INFO":
                {
                    var idx = topicChildren.FindContainingInterval(record.Offset);
                    if (idx >= 0)
                    {
                        var dialFormId = topicChildren.GetLabelAsFormId(idx);
                        if (!topicToInfo.TryGetValue(dialFormId, out var list))
                        {
                            list = [];
                            topicToInfo[dialFormId] = list;
                        }

                        list.Add(record.FormId);
                    }

                    break;
                }
            }
        }

        return (cellToWorldspace, landToWorldspace, cellToRefr, topicToInfo, landToCell, pathgridToCell);
    }

    internal static (
        Dictionary<uint, uint> CellToWorldspace,
        Dictionary<uint, uint> LandToWorldspace,
        Dictionary<uint, List<uint>> CellToRefr,
        Dictionary<uint, List<uint>> TopicToInfo,
        Dictionary<uint, uint> LandToCell)
        BuildAllMaps(List<ParsedMainRecord> records, List<GrupHeaderInfo> grupHeaders)
    {
        var cellToWorldspace = new Dictionary<uint, uint>();
        var landToWorldspace = new Dictionary<uint, uint>();
        var cellToRefr = new Dictionary<uint, List<uint>>();
        var topicToInfo = new Dictionary<uint, List<uint>>();

        // LAND FormID -> parent CELL FormID, resolved STRUCTURALLY from the Cell Children GRUPs
        // (same source REFR/ACHR/ACRE use). This is the authoritative parentage; the proximity
        // heuristic in EsmWorldExtractor is only a fallback for structure-less inputs (DMP).
        var landToCell = new Dictionary<uint, uint>();

        // Build interval maps for each GRUP type (sorts internally)
        // Type 1 = World Children — label is parent WRLD FormID
        var worldChildren = new SortedIntervalMap(
            grupHeaders.Where(g => g.GroupType == 1).ToList());

        // Types 8/9/10 = Cell Persistent/Temporary/VWD Children — label is parent CELL FormID
        var cellChildren = new SortedIntervalMap(
            grupHeaders.Where(g => g.GroupType is 8 or 9 or 10).ToList());

        // Type 7 = Topic Children — label is parent DIAL FormID
        var topicChildren = new SortedIntervalMap(
            grupHeaders.Where(g => g.GroupType == 7).ToList());

        // Single pass over all records
        foreach (var record in records)
        {
            switch (record.Header.Signature)
            {
                case "CELL":
                {
                    var idx = worldChildren.FindContainingInterval(record.Offset);
                    if (idx >= 0)
                    {
                        cellToWorldspace[record.Header.FormId] = worldChildren.GetLabelAsFormId(idx);
                    }

                    break;
                }

                case "LAND":
                {
                    var idx = worldChildren.FindContainingInterval(record.Offset);
                    if (idx >= 0)
                    {
                        landToWorldspace[record.Header.FormId] = worldChildren.GetLabelAsFormId(idx);
                    }

                    // Structural parent CELL: LAND lives in the cell's Temporary Children GRUP
                    // (type 9), exactly like the placed objects handled below. The GRUP label is
                    // the parent CELL FormID, so this is exact — no offset-proximity guessing.
                    var cellIdx = cellChildren.FindContainingInterval(record.Offset);
                    if (cellIdx >= 0)
                    {
                        landToCell[record.Header.FormId] = cellChildren.GetLabelAsFormId(cellIdx);
                    }

                    break;
                }

                case { } type when PlacedRecordTypes.IsPlaced(type):
                {
                    var idx = cellChildren.FindContainingInterval(record.Offset);
                    if (idx >= 0)
                    {
                        var cellFormId = cellChildren.GetLabelAsFormId(idx);
                        if (!cellToRefr.TryGetValue(cellFormId, out var list))
                        {
                            list = [];
                            cellToRefr[cellFormId] = list;
                        }

                        list.Add(record.Header.FormId);
                    }

                    break;
                }

                case "INFO":
                {
                    var idx = topicChildren.FindContainingInterval(record.Offset);
                    if (idx >= 0)
                    {
                        var dialFormId = topicChildren.GetLabelAsFormId(idx);
                        if (!topicToInfo.TryGetValue(dialFormId, out var list))
                        {
                            list = [];
                            topicToInfo[dialFormId] = list;
                        }

                        list.Add(record.Header.FormId);
                    }

                    break;
                }
            }
        }

        return (cellToWorldspace, landToWorldspace, cellToRefr, topicToInfo, landToCell);
    }

    /// <summary>
    ///     Builds a FormID to EditorID/FullName map from parsed records.
    /// </summary>
    internal static Dictionary<uint, string> BuildFormIdMap(List<ParsedMainRecord> records, bool verbose)
    {
        var map = new Dictionary<uint, string>();
        var npcCount = 0;
        var npcWithName = 0;
        var npcSubrecordTotal = 0;

        foreach (var record in records)
        {
            var formId = record.Header.FormId;
            if (formId == 0 || map.ContainsKey(formId))
            {
                continue;
            }

            // Use EDID (editor ID) only — this map is passed to RecordParser as
            // formIdCorrelations which populates _formIdToEditorId. Using FULL (display name)
            // here would cause EditorId == FullName on parsed records.
            var editorId = record.Subrecords.FirstOrDefault(s => s.Signature == "EDID")?.DataAsString;

            // Track NPC_ records specifically
            if (record.Header.Signature == "NPC_")
            {
                npcCount++;
                npcSubrecordTotal += record.Subrecords.Count;
                if (!string.IsNullOrEmpty(editorId))
                {
                    npcWithName++;
                }
            }

            if (!string.IsNullOrEmpty(editorId))
            {
                map[formId] = editorId;
            }
        }

        if (verbose)
        {
            Logger.Instance.Info(
                $"[FormIdMap] Built map: {map.Count} entries. NPC_: {npcCount} total, {npcWithName} with names, avg subrecords: {(npcCount > 0 ? npcSubrecordTotal / npcCount : 0)}");
        }

        return map;
    }

    /// <summary>
    ///     Populates carved files list for Memory Map visualization.
    ///     Groups consecutive records by type to reduce region count for better performance.
    ///     Includes GRUP headers for complete file coverage.
    /// </summary>
    private static void PopulateCarvedFiles(
        AnalysisResult result,
        List<DetectedMainRecord> records,
        List<GrupHeaderInfo> grupHeaders,
        EsmFileHeader? header,
        bool bigEndian)
    {
        if (header != null)
        {
            result.CarvedFiles.Add(new CarvedFileInfo
            {
                Offset = 0,
                Length = EsmParser.MainRecordHeaderSize + (long)header.RecordFlags,
                FileType = "ESM File Header",
                FileName = $"TES4 ({(bigEndian ? "Big-endian" : "Little-endian")})",
                Category = FileCategory.Header,
                SignatureId = "esm_header"
            });
        }

        var allRegions = new List<(long offset, long end, string signature, bool isGrup)>();

        foreach (var record in records)
        {
            var end = record.Offset + EsmParser.MainRecordHeaderSize + record.DataSize;
            allRegions.Add((record.Offset, end, record.RecordType, false));
        }

        allRegions.AddRange(grupHeaders.Select(grup =>
            (grup.Offset, grup.Offset + GrupHeaderInfo.HeaderSize, "GRUP", true)));

        AddGroupedRegions(result, allRegions);

        var typeCounts = records
            .GroupBy(r => r.RecordType)
            .ToDictionary(g => g.Key, g => g.Count());

        foreach (var (type, count) in typeCounts)
        {
            result.TypeCounts[$"ESM:{type}"] = count;
        }
    }

    internal static void PopulateCarvedFiles(
        AnalysisResult result,
        List<ParsedMainRecord> records,
        List<GrupHeaderInfo> grupHeaders,
        EsmFileHeader? header,
        bool bigEndian)
    {
        // Add TES4 header as first entry
        if (header != null)
        {
            result.CarvedFiles.Add(new CarvedFileInfo
            {
                Offset = 0,
                Length = EsmParser.MainRecordHeaderSize + (long)header.RecordFlags, // RecordFlags contains data size
                FileType = "ESM File Header",
                FileName = $"TES4 ({(bigEndian ? "Big-endian" : "Little-endian")})",
                Category = FileCategory.Header,
                SignatureId = "esm_header"
            });
        }

        // Build unified list of all file regions (records + GRUP headers)
        var allRegions = new List<(long offset, long end, string signature, bool isGrup)>();

        // Add all records
        foreach (var record in records)
        {
            var end = record.Offset + EsmParser.MainRecordHeaderSize + record.Header.DataSize;
            allRegions.Add((record.Offset, end, record.Header.Signature, false));
        }

        // Add all GRUP headers (24 bytes each)
        allRegions.AddRange(grupHeaders.Select(grup =>
            (grup.Offset, grup.Offset + GrupHeaderInfo.HeaderSize, "GRUP", true)));

        AddGroupedRegions(result, allRegions);

        // Update type counts
        var typeCounts = records
            .GroupBy(r => r.Header.Signature)
            .ToDictionary(g => g.Key, g => g.Count());

        foreach (var (type, count) in typeCounts)
        {
            result.TypeCounts[$"ESM:{type}"] = count;
        }
    }

    private static void AddGroupedRegions(
        AnalysisResult result,
        List<(long offset, long end, string signature, bool isGrup)> allRegions)
    {
        // Group consecutive regions by type to reduce region count.
        // This dramatically improves hex viewer scrolling performance.
        if (allRegions.Count == 0)
        {
            return;
        }

        var sortedRegions = allRegions.OrderBy(r => r.offset).ToList();
        var currentSig = sortedRegions[0].signature;
        var regionStart = sortedRegions[0].offset;
        var regionEnd = sortedRegions[0].end;
        var regionCount = 1;

        for (var i = 1; i < sortedRegions.Count; i++)
        {
            var region = sortedRegions[i];

            // Check if this region continues the current group (same type, gap < 4KB)
            var gap = region.offset - regionEnd;
            if (region.signature == currentSig && gap < 4096)
            {
                regionEnd = Math.Max(regionEnd, region.end);
                regionCount++;
            }
            else
            {
                AddGroupedRegion(result, currentSig, regionStart, regionEnd, regionCount);

                currentSig = region.signature;
                regionStart = region.offset;
                regionEnd = region.end;
                regionCount = 1;
            }
        }

        AddGroupedRegion(result, currentSig, regionStart, regionEnd, regionCount);
    }

    private static void AddGroupedRegion(
        AnalysisResult result,
        string signature,
        long start,
        long end,
        int recordCount)
    {
        var displayName = recordCount > 1
            ? $"{signature} ({recordCount} records)"
            : signature;

        result.CarvedFiles.Add(new CarvedFileInfo
        {
            Offset = start,
            Length = end - start,
            FileType = "ESM Record Group",
            FileName = displayName,
            Category = FileCategory.EsmData,
            SignatureId = $"esm_{signature.ToLowerInvariant()}"
        });
    }
}
