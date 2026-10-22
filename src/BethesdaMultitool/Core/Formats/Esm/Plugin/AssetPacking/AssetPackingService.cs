using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Formats.Esm.Reporting;
using BethesdaMultitool.Core.Orchestration;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;

/// <summary>
///     Orchestrates the prototype asset packer:
///     <list type="number">
///         <item>
///             <description>Loads the converted ESP into a <see cref="Models.RecordCollection" />.</description>
///         </item>
///         <item>
///             <description>Collects every referenced asset path from records + raw DMP bytes.</description>
///         </item>
///         <item>
///             <description>Builds a <see cref="DataFolderIndex" /> for the FNV baseline and each secondary folder.</description>
///         </item>
///         <item>
///             <description>Resolves each requested path through <see cref="DataFolderResolver" />.</description>
///         </item>
///         <item>
///             <description>Converts 360-format bytes to PC format on the fly via <see cref="PrototypeAssetConverter" />.</description>
///         </item>
///         <item>
///             <description>Writes the resolved set to a new BSA via <see cref="BsaWriter" />.</description>
///         </item>
///     </list>
/// </summary>
public sealed class AssetPackingService
{
    private const long DefaultMaxBsaBytes = 1_900_000_000L;

    /// <summary>Run an asset packing job end-to-end.</summary>
    public static async Task<AssetPackingResult> PackAsync(
        AssetPackingOptions options,
        IConversionProgressSink sink,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(sink);

        var stopwatch = Stopwatch.StartNew();
        var resolutions = new ConcurrentBag<AssetResolution>();
        var requests = new AssetRequestCatalog();
        var lookups = new ConcurrentDictionary<string, DataFolderResolution>(StringComparer.OrdinalIgnoreCase);
        var preparedPaths = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var requestAuditStatus = "Failed";
        DialogueAudioPackingAudit? audioAudit = null;
        var completedArchives = new List<string>();

        sink.OnPhaseStart("AssetPacking", null);

        try
        {
            // 1) Parse the converted ESP back into a RecordCollection.
            sink.Info("AssetPacking", $"Loading converted ESM: {Path.GetFileName(options.ConvertedEsmPath)}");
            using var espResult = await SemanticFileLoader
                .LoadAsync(options.ConvertedEsmPath, cancellationToken: cancellationToken)
                .ConfigureAwait(false);

            // 2) Collect every referenced asset path.
            var requested = AssetPathCollector.Collect(espResult.Records, options.DmpPath, sink, requests, options.ConvertedEsmPath);
            IReadOnlyDictionary<string, string>? packPathRenames = null;
            var forcedPackPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var unboundAudioPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (options.DialogueAudioCsvPaths.Count > 0)
            {
                var dialogueAudio = await DialogueAudioCsvAssetCollector
                    .CollectAsync(
                        espResult.Records,
                        options.DmpPath,
                        options.DialogueAudioCsvPaths,
                        sink,
                        cancellationToken,
                        options.NewRecordSourceToAllocatedFormIds.Count > 0
                            ? options.NewRecordSourceToAllocatedFormIds
                            : null,
                        Path.GetFileName(options.ConvertedEsmPath),
                        options.EmittedDialogueAudioBindings.Count > 0
                            ? options.EmittedDialogueAudioBindings
                            : null,
                        options.IncludeUnboundDialogueAudio)
                    .ConfigureAwait(false);

                audioAudit = new DialogueAudioPackingAudit(dialogueAudio.AuditRows ?? []);
                foreach (var row in dialogueAudio.AuditRows ?? [])
                {
                    foreach (var request in row.Requests)
                    {
                        if (!dialogueAudio.Paths.Contains(request.RequestedPath)) continue;
                        requests.Add(request.RequestedPath, new AssetRequestEvidence(
                            row.IsBound ? "dialogue-audio-bound" : "dialogue-audio-unbound", row.FormId, "INFO",
                            $"response:{row.ResponseNumber}; row:{row.RowOrdinal}", SourcePath: row.CsvPath));
                        if (!row.IsBound) unboundAudioPaths.Add(request.RequestedPath);
                    }
                }

                foreach (var path in dialogueAudio.Paths)
                {
                    requested.Add(path);
                }

                packPathRenames = dialogueAudio.PackPathRenames;
            }

            // NPC FaceGen body/face textures use a runtime-derived plugin namespace and
            // therefore never appear in record fields for AssetPathCollector to find.
            // Rebase every resolvable emitted NPC sidecar from its source FormID/path to
            // the output plugin's filename + local FormID. These are forced packs because
            // a baseline hit under falloutnv.esm cannot satisfy the plugin-shaped lookup.
            var npcFaceAssets = NpcFaceAssetCollector.Collect(
                espResult.Records,
                options.NewRecordSourceToAllocatedFormIds,
                Path.GetFileName(options.ConvertedEsmPath), requests);
            if (npcFaceAssets.SourcePaths.Count > 0)
            {
                var mergedRenames = packPathRenames is null
                    ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                    : new Dictionary<string, string>(packPathRenames, StringComparer.OrdinalIgnoreCase);

                foreach (var sourcePath in npcFaceAssets.SourcePaths)
                {
                    requested.Add(sourcePath);
                    forcedPackPaths.Add(sourcePath);
                }

                foreach (var (sourcePath, packPath) in npcFaceAssets.PackPathRenames)
                {
                    mergedRenames.TryAdd(sourcePath, packPath);
                }

                packPathRenames = mergedRenames;
                sink.Info("AssetPacking",
                    $"NPC FaceGen sidecars requested: {npcFaceAssets.SourcePaths.Count:N0}");
            }

            sink.Info("AssetPacking", $"Total unique asset paths to resolve: {requested.Count}");

            foreach (var path in requested) requests.Ensure(path);

            if (requested.Count == 0)
            {
                audioAudit?.Write(options.OutputBsaPath, "Complete", completedArchives);
                requestAuditStatus = "Complete";
                return BuildEmptyResult(options, sink, resolutions.Select(requests.Annotate).ToList(), stopwatch, null, requests);
            }

            // 3) Build baseline and secondary folder indexes.
            sink.Info("AssetPacking", $"Indexing baseline data folder: {options.BaselineDataFolder}");
            // Shared handles: the rename phase indexed these same folders moments earlier; under a
            // KeepWarm scope (dmp to-esm wraps the conversion) the archive parses are reused.
            using var baseline = new DataFolderIndex(options.BaselineDataFolder, false, ArchiveHandleRegistry.Shared);
            baseline.Build();
            sink.Info("AssetPacking", $"Baseline indexed {baseline.EntryCount} entries");
            WarnIfTruncated(sink, baseline, "Baseline");

            var secondaryDisposables = new List<DataFolderIndex>();
            try
            {
                foreach (var secondary in options.SecondaryDataFolders)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    sink.Info("AssetPacking",
                        $"Indexing secondary folder ({(secondary.IsXbox360Format ? "Xbox 360" : "PC")}): {secondary.Path}");
                    var idx = new DataFolderIndex(secondary.Path, secondary.IsXbox360Format,
                        ArchiveHandleRegistry.Shared);
                    idx.Build();
                    sink.Info("AssetPacking",
                        $"  → {idx.EntryCount} entries");
                    WarnIfTruncated(sink, idx, Path.GetFileName(secondary.Path.TrimEnd('\\', '/')));
                    secondaryDisposables.Add(idx);
                }

                var resolver = new DataFolderResolver(
                    baseline, secondaryDisposables, options.OverrideVanillaBaseline);
                var unboundAudioResolver = new DataFolderResolver(
                    baseline, secondaryDisposables, options.OverrideVanillaBaseline, enableFuzzy: false);
                // Companion fetcher lets the converter pull the `_s.ddx` specular companion
                // for any `_n.ddx` normal map it's processing. The merge step packs the spec
                // map into the normal map's alpha channel so the runtime gets vanilla-shape
                // DXT5 normals instead of BC5/ATI2 (which FNV's loader rejects).
                var converter = new PrototypeAssetConverter(companionSourcePath =>
                {
                    var normalized = AssetPathRules.TryNormalizeRequestPath(companionSourcePath);
                    if (normalized is null)
                    {
                        return null;
                    }

                    // Exact-only: a specular companion must be the literal `_s` sibling.
                    // The full fuzzy resolver would otherwise match an unrelated sibling
                    // (the diffuse / normal) at a different resolution, breaking the merge.
                    var companionResolution = resolver.ResolveExactOnly(normalized);
                    if (companionResolution.Source is null)
                    {
                        return null;
                    }

                    try
                    {
                        return companionResolution.Source.Read();
                    }
                    catch
                    {
                        return null;
                    }
                });

                // 4a) NIF embedded-texture pre-pass. NIF blocks store texture paths as
                // SizedString (length-prefix + ASCII, no null terminator), so the DMP
                // raw-byte scanner can't find them — and the engine then renders missing
                // textures with whatever stale memory occupies the texture slot. Open every
                // .nif source we plan to pack, scan the bytes for embedded texture paths,
                // and feed them back into the request set so the resolver picks them up.
                await CollectNifEmbeddedTexturesAsync(
                    requested,
                    requests,
                    resolver,
                    sink,
                    cancellationToken).ConfigureAwait(false);

                // 4b) Resolve + convert + collect bytes to pack. Parallelized — XMA→OGG/
                // DDX→DDS conversion is CPU-heavy and dominates wall time on real
                // workloads (6000+ assets per BSA). DataFolderResolver.Resolve and
                // PrototypeAssetConverter.ConvertAsync are reentrant (read-only index
                // lookups + per-call temp state), so we fan out across all cores.
                using var spool = new AssetSpool();
                var packedFiles = new ConcurrentBag<PackedAsset>();
                var stats = new RunningStats();

                await ParallelWork.ForEachAsync(
                    "asset-pack-resolve", requested, ConcurrencyPolicy.FullCores,
                    async (requestedPath, ct) =>
                    {
                        var resolution = unboundAudioPaths.Contains(requestedPath)
                            ? unboundAudioResolver.ResolveForForcedPack(requestedPath)
                            : forcedPackPaths.Contains(requestedPath)
                                ? resolver.ResolveForForcedPack(requestedPath)
                                : resolver.Resolve(requestedPath);
                        resolution = requests.RequireExactMorphParent(requestedPath, resolution, resolver);
                        lookups[requestedPath] = resolution;
                        Interlocked.Increment(ref stats.Total);

                        switch (resolution.Kind)
                        {
                            case AssetResolutionKind.AlreadyInBaseline:
                                Interlocked.Increment(ref stats.AlreadyInBaseline);
                                audioAudit?.Record(requestedPath, resolution, "AlreadyInBaseline");
                                // Don't emit a resolution entry for these — would balloon the log.
                                break;

                            case AssetResolutionKind.ResolvedExact:
                            case AssetResolutionKind.ResolvedFuzzy:
                                await TryPackAsync(
                                    converter,
                                    requestedPath,
                                    resolution,
                                    options,
                                    packedFiles,
                                    spool,
                                    stats,
                                    resolutions,
                                    preparedPaths,
                                    sink,
                                    packPathRenames,
                                    audioAudit,
                                    unboundAudioPaths.Contains(requestedPath),
                                    ct).ConfigureAwait(false);
                                break;

                            case AssetResolutionKind.Missing:
                                Interlocked.Increment(ref stats.Missing);
                                audioAudit?.Record(requestedPath, resolution, "Missing");
                                resolutions.Add(new AssetResolution
                                {
                                    RequestedPath = requestedPath,
                                    Kind = AssetResolutionKind.Missing,
                                    UnresolvedReason = resolution.UnresolvedReason,
                                    UnverifiedCandidates = resolution.UnverifiedCandidates
                                });
                                if (options.VerbosePerAsset)
                                {
                                    sink.Warn("AssetPacking", $"Missing: {requestedPath}");
                                }

                                break;
                        }
                    }, cancellationToken: cancellationToken).ConfigureAwait(false);

                sink.Info("AssetPacking",
                    $"Summary: already-in-baseline={stats.AlreadyInBaseline}, " +
                    $"resolved-exact={stats.ResolvedExact}, resolved-fuzzy={stats.ResolvedFuzzy}, " +
                    $"converted-360={stats.Converted360}, conversion-failed={stats.ConversionFailed}, " +
                    $"missing={stats.Missing}");

                // Snapshot ConcurrentBag → List once so all downstream consumers (BSA
                // writer, audit, result) see a stable enumeration order.
                spool.Seal();
                var packedSnapshot = PackedAsset.CoalesceOutputPaths(packedFiles, cancellationToken);
                var resolutionsSnapshot = resolutions.Select(requests.Annotate).ToList();
                AssetPackAuditWriter.ReportVoiceLipPairDiagnostics(
                    packedSnapshot,
                    resolutionsSnapshot,
                    packPathRenames,
                    sink);

                if (packedSnapshot.Count == 0)
                {
                    audioAudit?.Write(options.OutputBsaPath, "Complete", completedArchives);
                    requestAuditStatus = "Complete";
                    return BuildEmptyResult(options, sink, resolutionsSnapshot, stopwatch, stats, requests);
                }

                // 5) Write output BSAs. FO3/FNV archives are safest when no file data
                // offset crosses the signed 2 GB boundary; the vanilla game also sorts
                // meshes/textures/sounds/voices into separate BSA files. Treat the user's
                // --pack-assets path as a base name when multiple asset classes exist.
                Directory.CreateDirectory(Path.GetDirectoryName(options.OutputBsaPath)!);

                // Some assets cannot live in an archive at all — the FNV engine's MP3 path
                // does not read from a BSA (see AssetPathRules.RequiresLooseDelivery). Split
                // those off and write them Data-relative beside the archives so the output
                // directory is a drop-in mod folder.
                var looseFiles = packedSnapshot
                    .Where(f => AssetPathRules.RequiresLooseDelivery(f.Path))
                    .ToList();
                var archiveFiles = looseFiles.Count == 0
                    ? packedSnapshot
                    : packedSnapshot
                        .Where(f => !AssetPathRules.RequiresLooseDelivery(f.Path))
                        .ToList();

                var (looseDirectory, looseBytes) = WriteLooseAssets(
                    options.OutputBsaPath, looseFiles, sink, cancellationToken);

                var outputPlans = AssetPackBsaPlanner.Plan(options.OutputBsaPath, archiveFiles, DefaultMaxBsaBytes);
                AssetPackBsaPlanner.DeleteStaleBsaOutputs(options.OutputBsaPath, outputPlans, sink);

                var outputPaths = new List<string>(outputPlans.Count);
                long totalOutputSize = 0;
                foreach (var plan in outputPlans)
                {
                    sink.Info("AssetPacking",
                        $"Writing {plan.Files.Count:N0} {plan.BucketLabel} asset(s) to " +
                        $"{Path.GetFileName(plan.OutputPath)}");

                    using var writer = BsaWriter.CreateWithAutoFlags(plan.Files.Select(p => p.Path));
                    foreach (var file in plan.Files)
                    {
                        file.AddTo(writer);
                    }

                    writer.Write(plan.OutputPath, cancellationToken);

                    var size = new FileInfo(plan.OutputPath).Length;
                    totalOutputSize += size;
                    outputPaths.Add(plan.OutputPath);
                    completedArchives.Add(plan.OutputPath);

                    if (size > int.MaxValue)
                    {
                        sink.Warn("AssetPacking",
                            $"{Path.GetFileName(plan.OutputPath)} is {size:N0} bytes, above the " +
                            "signed 2 GB boundary. Split rules should be tightened before in-game use.");
                    }
                }

                stopwatch.Stop();

                // Drop a per-asset audit next to the BSA so the user can review what
                // resolved, what fuzzy-matched, and what stayed missing. Sorted, deduped,
                // one path per line within each section. Opt-in via WriteAuditFile.
                if (options.WriteAuditFile)
                {
                    AssetPackAuditWriter.TryWriteAuditFile(options.OutputBsaPath, resolutionsSnapshot, stats, sink);
                }

                sink.OnPhaseEnd("AssetPacking", new ConversionPipelineStats());
                sink.Info("AssetPacking",
                    $"BSA output written: {outputPaths.Count:N0} archive(s), " +
                    $"{totalOutputSize:N0} total bytes in {stopwatch.Elapsed.TotalSeconds:F2}s");
                audioAudit?.Write(options.OutputBsaPath, "Complete", completedArchives);

                requestAuditStatus = "Complete";
                return new AssetPackingResult
                {
                    Success = true,
                    OutputPath = outputPaths.FirstOrDefault(),
                    OutputPaths = outputPaths,
                    LooseOutputDirectory = looseDirectory,
                    Stats = new AssetPackingStats
                    {
                        TotalPathsScanned = stats.Total,
                        AlreadyInBaseline = stats.AlreadyInBaseline,
                        ResolvedExact = stats.ResolvedExact,
                        ResolvedFuzzy = stats.ResolvedFuzzy,
                        Converted360 = stats.Converted360,
                        ConversionFailed = stats.ConversionFailed,
                        Missing = stats.Missing,
                        PackedAssetCount = packedSnapshot.Count,
                        OutputBsaSizeBytes = totalOutputSize,
                        LooseAssetCount = looseFiles.Count,
                        LooseOutputSizeBytes = looseBytes,
                        Elapsed = stopwatch.Elapsed
                    },
                    Resolutions = resolutionsSnapshot,
                    Requests = requests.Snapshot()
                };
            }
            finally
            {
                foreach (var idx in secondaryDisposables)
                {
                    idx.Dispose();
                }
            }
        }
        catch (OperationCanceledException)
        {
            requestAuditStatus = "Cancelled";
            WriteIncompleteAudioAudit("Cancelled");
            stopwatch.Stop();
            sink.Warn("AssetPacking", "Asset packing canceled");
            return new AssetPackingResult
            {
                Success = false,
                IsCanceled = true,
                ErrorMessage = "Asset packing canceled",
                Stats = EmptyStats(stopwatch.Elapsed),
                Resolutions = resolutions.Select(requests.Annotate).ToList(),
                Requests = requests.Snapshot()
            };
        }
        catch (Exception ex)
        {
            requestAuditStatus = "Failed";
            WriteIncompleteAudioAudit("Failed");
            stopwatch.Stop();
            sink.Error("AssetPacking", $"Asset packing failed: {ex.Message}");
            return new AssetPackingResult
            {
                Success = false,
                ErrorMessage = ex.Message,
                Stats = EmptyStats(stopwatch.Elapsed),
                Resolutions = resolutions.Select(requests.Annotate).ToList(),
                Requests = requests.Snapshot()
            };
        }

        finally
        {
            if (options.WriteAuditFile)
                AssetRequestAuditWriter.TryWrite(options, requests.Snapshot(), lookups,
                    resolutions.Select(requests.Annotate).ToList(), preparedPaths, completedArchives,
                    requestAuditStatus, sink);
        }

        void WriteIncompleteAudioAudit(string status)
        {
            try { audioAudit?.Write(options.OutputBsaPath, status, completedArchives); }
            catch (Exception error)
            {
                sink.Warn("AssetPacking", $"Could not write dialogue audio audit: {error.Message}");
            }
        }
    }

    /// <summary>
    ///     Pre-pass: for each .nif in the requested set, resolve it through the resolver,
    ///     read the bytes, and feed any embedded texture-path references back into the
    ///     requested set. The main pack loop then resolves and packs the newly-discovered
    ///     textures alongside the originally-requested ones.
    /// </summary>
    private static async Task CollectNifEmbeddedTexturesAsync(
        HashSet<string> requested,
        AssetRequestCatalog requests,
        DataFolderResolver resolver,
        IConversionProgressSink sink,
        CancellationToken cancellationToken)
    {
        var nifPaths = requested
            .Where(static p => p.EndsWith(".nif", StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (nifPaths.Count == 0)
        {
            return;
        }

        var discovered = new ConcurrentBag<(string Path, string Parent, string Source)>();
        var scanned = 0;
        var scanFailures = 0;

        await ParallelWork.ForEachAsync(
            "asset-pack-nif-scan", nifPaths, ConcurrencyPolicy.FullCores,
            (nifPath, ct) =>
            {
                ct.ThrowIfCancellationRequested();

                var resolution = resolver.Resolve(nifPath);
                if (resolution.Source is null)
                {
                    // AlreadyInBaseline / Missing — either the engine finds it via vanilla
                    // (and any textures the vanilla NIF references are also vanilla, so they
                    // don't need packing) or there's nothing to scan. Either way: skip.
                    return ValueTask.CompletedTask;
                }

                byte[] bytes;
                try
                {
                    bytes = resolution.Source.Read();
                }
                catch
                {
                    Interlocked.Increment(ref scanFailures);
                    return ValueTask.CompletedTask;
                }

                foreach (var path in NifEmbeddedAssetCollector.ScanBytes(bytes))
                {
                    discovered.Add((path, nifPath, resolution.Source.NormalizedPath));
                }

                Interlocked.Increment(ref scanned);
                return ValueTask.CompletedTask;
            }, cancellationToken: cancellationToken).ConfigureAwait(false);

        var added = 0;
        foreach (var (path, parentPath, selectedPath) in discovered)
        {
            requests.Ensure(path);
            foreach (var parent in requests.Get(parentPath))
                requests.Add(path, parent with
                {
                    Basis = "nif-embedded-path", ParentPath = parentPath, ParentBasis = parent.Basis,
                    SelectedParentPath = selectedPath
                });
            if (requested.Add(path))
            {
                added++;
            }
        }

        sink.Info("AssetPacking",
            $"NIF embedded-texture scan: read {scanned} NIFs, " +
            $"added {added} new texture paths" +
            (scanFailures > 0 ? $" ({scanFailures} read failures)" : string.Empty));
    }

    private static async Task TryPackAsync(
        PrototypeAssetConverter converter,
        string requestedPath,
        DataFolderResolution resolution,
        AssetPackingOptions options,
        ConcurrentBag<PackedAsset> packedFiles,
        AssetSpool spool,
        RunningStats stats,
        ConcurrentBag<AssetResolution> resolutions,
        ConcurrentDictionary<string, string> preparedPaths,
        IConversionProgressSink sink,
        IReadOnlyDictionary<string, string>? packPathRenames,
        DialogueAudioPackingAudit? audioAudit,
        bool exactUnboundAudio,
        CancellationToken cancellationToken)
    {
        if (resolution.Source is null || resolution.ResolvedPath is null)
        {
            audioAudit?.Record(requestedPath, resolution, "Missing");
            Interlocked.Increment(ref stats.Missing);
            resolutions.Add(new AssetResolution
            {
                RequestedPath = requestedPath,
                Kind = AssetResolutionKind.Missing,
                UnresolvedReason = "source-unavailable"
            });
            return;
        }

        if (resolution.Kind == AssetResolutionKind.ResolvedFuzzy && !options.IncludeFuzzyMatches && !exactUnboundAudio)
        {
            audioAudit?.Record(requestedPath, resolution, "ExcludedFuzzy");
            // User opted out of fuzzy packing.
            Interlocked.Increment(ref stats.Missing);
            resolutions.Add(new AssetResolution
            {
                RequestedPath = requestedPath,
                Kind = AssetResolutionKind.Missing,
                UnresolvedReason = "fuzzy-excluded"
            });
            return;
        }

        byte[] rawBytes;
        try
        {
            rawBytes = resolution.Source.Read();
        }
        catch (Exception ex)
        {
            audioAudit?.Record(requestedPath, resolution, "ReadFailed", error: ex.Message);
            sink.Warn("AssetPacking", $"Read failed for {resolution.ResolvedPath}: {ex.Message}");
            Interlocked.Increment(ref stats.Missing);
            resolutions.Add(new AssetResolution
            {
                RequestedPath = requestedPath,
                Kind = AssetResolutionKind.Missing,
                UnresolvedReason = "source-read-failed"
            });
            return;
        }

        // Defense in depth: a zero-filled payload (e.g. a record in a partial-recovery
        // BSA's zero tail that slipped past index-time truncation detection, or a mid-file
        // zero hole) must never be packed — it would ship garbage the runtime can't load.
        // Report it as Missing so the audit surfaces it honestly. Cheap: the bytes are
        // already in memory and the check short-circuits on the first non-zero byte.
        if (rawBytes.Length == 0 || BinaryUtils.IsAllZero(rawBytes))
        {
            audioAudit?.Record(requestedPath, resolution, "EmptyOrZeroFilled");
            Interlocked.Increment(ref stats.Missing);
            resolutions.Add(new AssetResolution
            {
                RequestedPath = requestedPath,
                Kind = AssetResolutionKind.Missing,
                UnresolvedReason = "empty-or-zero-source"
            });
            if (options.VerbosePerAsset)
            {
                sink.Warn("AssetPacking",
                    $"Zero-filled source skipped: {resolution.ResolvedPath} (requested {requestedPath})");
            }

            return;
        }

        // 360-format sources go through PrototypeAssetConverter; PC-format ones pass through.
        var outputPath = resolution.Source.NormalizedPath;
        var outputBytes = rawBytes;
        var wasConverted = false;
        string? conversionError = null;

        if (resolution.Source.IsXbox360)
        {
            var conversionClock = Stopwatch.StartNew();
            var metadata = new Dictionary<string, string?>
            {
                ["requestedPath"] = requestedPath,
                ["sourcePath"] = resolution.Source.NormalizedPath,
                ["resolvedPath"] = resolution.ResolvedPath,
                ["sourceFolderIndex"] = resolution.SourceFolderIndex.ToString(CultureInfo.InvariantCulture),
                ["inputBytes"] = rawBytes.Length.ToString(CultureInfo.InvariantCulture)
            };
            sink.Info("AssetPacking", $"Converting {resolution.Source.NormalizedPath}",
                code: "asset-conversion-start", metadata: new Dictionary<string, string?>(metadata));
            ConvertedAsset converted;
            try
            {
                converted = await converter.ConvertAsync(rawBytes, resolution.Source.NormalizedPath, cancellationToken)
                    .ConfigureAwait(false);
                metadata["outcome"] = !converted.Success ? "failed" : converted.WasConverted ? "converted" : "pass-through";
                metadata["outputPath"] = converted.OutputPath;
                metadata["outputBytes"] = converted.Success ? converted.Data.Length.ToString(CultureInfo.InvariantCulture) : null;
                metadata["error"] = converted.FailureReason;
            }
            catch (OperationCanceledException)
            {
                audioAudit?.Record(requestedPath, resolution, "Cancelled");
                metadata["outcome"] = "canceled";
                throw;
            }
            catch (Exception exception)
            {
                audioAudit?.Record(requestedPath, resolution, "ConversionFailed", error: exception.Message);
                metadata["outcome"] = "failed";
                metadata["error"] = exception.Message;
                throw;
            }
            finally
            {
                metadata["elapsedMilliseconds"] = conversionClock.Elapsed.TotalMilliseconds.ToString("F3", CultureInfo.InvariantCulture);
                sink.Info("AssetPacking", $"Conversion {metadata.GetValueOrDefault("outcome")}: {resolution.Source.NormalizedPath}",
                    code: "asset-conversion-end", metadata: metadata);
            }

            if (!converted.Success)
            {
                audioAudit?.Record(requestedPath, resolution, "ConversionFailed", error: converted.FailureReason);
                Interlocked.Increment(ref stats.ConversionFailed);
                conversionError = converted.FailureReason;
                resolutions.Add(new AssetResolution
                {
                    RequestedPath = requestedPath,
                    Kind = AssetResolutionKind.ConversionFailed,
                    ResolvedPath = resolution.ResolvedPath,
                    SourceFolder = $"#{resolution.SourceFolderIndex}",
                    ConversionError = conversionError
                });
                if (options.VerbosePerAsset)
                {
                    sink.Warn("AssetPacking",
                        $"Conversion failed: {resolution.ResolvedPath} — {conversionError}");
                }

                return;
            }

            outputPath = converted.OutputPath;
            outputBytes = converted.Data;
            wasConverted = converted.WasConverted;
        }

        // We always pack under the REQUESTED path, not the resolved path. The runtime asked
        // for X, so we deliver bytes at X. (This is what makes fuzzy-match meaningful — we
        // re-home the candidate to satisfy the missing reference.)
        var packedPath = requestedPath;

        // Dialogue audio rewrite: when a CSV-derived voice path is for a remapped INFO,
        // the engine looks up the file under our ESP's directory using the allocated
        // FormID's bottom 24 bits in the filename. The collector built (resolveAs, packAs)
        // pairs; resolveAs is `requestedPath` (master shape) and packAs is the engine's
        // runtime shape. Apply the rename HERE so the resolver still found the master
        // bytes but the BSA entry lands at the engine path.
        if (packPathRenames is not null
            && packPathRenames.TryGetValue(requestedPath, out var renamedPackPath))
        {
            packedPath = renamedPackPath;
        }

        // The entry lands under whatever container the source actually yields (.ddx → .dds,
        // .xma → .wav/.ogg, a PC .ogg donor answering a .wav request → .ogg). This must stay
        // the SAME call AssetPathRewriter makes when it decides what to write into the record:
        // the two used to derive this independently and drifted, which is how records ended up
        // naming files no archive contained.
        packedPath = PrototypeAssetConverter.PredictPackedPath(
            packedPath, resolution.Source.NormalizedPath, resolution.Source.IsXbox360);

        try
        {
            packedFiles.Add(spool.Append(packedPath, outputBytes, cancellationToken));
            preparedPaths[requestedPath] = packedPath;
            audioAudit?.Record(requestedPath, resolution, "Prepared", packedPath, outputBytes);
        }
        catch (OperationCanceledException)
        {
            audioAudit?.Record(requestedPath, resolution, "Cancelled", packedPath);
            throw;
        }
        catch (Exception error)
        {
            audioAudit?.Record(requestedPath, resolution, "SpoolFailed", packedPath, error: error.Message);
            throw;
        }

        var kind = (resolution.Kind, wasConverted) switch
        {
            (AssetResolutionKind.ResolvedExact, true) => AssetResolutionKind.ResolvedExactConverted,
            (AssetResolutionKind.ResolvedFuzzy, true) => AssetResolutionKind.ResolvedFuzzyConverted,
            _ => resolution.Kind
        };

        switch (kind)
        {
            case AssetResolutionKind.ResolvedExact:
                Interlocked.Increment(ref stats.ResolvedExact);
                break;
            case AssetResolutionKind.ResolvedFuzzy:
                Interlocked.Increment(ref stats.ResolvedFuzzy);
                break;
            case AssetResolutionKind.ResolvedExactConverted:
                Interlocked.Increment(ref stats.ResolvedExact);
                Interlocked.Increment(ref stats.Converted360);
                break;
            case AssetResolutionKind.ResolvedFuzzyConverted:
                Interlocked.Increment(ref stats.ResolvedFuzzy);
                Interlocked.Increment(ref stats.Converted360);
                break;
        }

        resolutions.Add(new AssetResolution
        {
            RequestedPath = requestedPath,
            Kind = kind,
            ResolvedPath = outputPath,
            SourceFolder = $"#{resolution.SourceFolderIndex}",
            FuzzySuffixTokens = resolution.FuzzySuffixTokens
        });

        if (options.VerbosePerAsset)
        {
            sink.Info("AssetPacking",
                $"{kind}: {requestedPath} ← {outputPath} (folder #{resolution.SourceFolderIndex}" +
                (resolution.FuzzySuffixTokens > 0 ? $", suffix={resolution.FuzzySuffixTokens}" : "") + ")");
        }
    }

    private static AssetPackingResult BuildEmptyResult(
        AssetPackingOptions options,
        IConversionProgressSink sink,
        List<AssetResolution> resolutions,
        Stopwatch stopwatch,
        RunningStats? runningStats,
        AssetRequestCatalog requests)
    {
        stopwatch.Stop();
        sink.Info("AssetPacking", "No assets needed packing — output BSA not written");

        // Even when no BSA is written, drop the audit file next to where it would have
        // gone so the user can still review the resolution outcome (especially missing
        // paths — those are the most important diagnostic). Opt-in via WriteAuditFile.
        if (runningStats is not null && options.WriteAuditFile)
        {
            AssetPackAuditWriter.TryWriteAuditFile(options.OutputBsaPath, resolutions, runningStats, sink);
        }

        sink.OnPhaseEnd("AssetPacking", new ConversionPipelineStats());
        var stats = runningStats is null
            ? new AssetPackingStats { Elapsed = stopwatch.Elapsed }
            : new AssetPackingStats
            {
                TotalPathsScanned = runningStats.Total,
                AlreadyInBaseline = runningStats.AlreadyInBaseline,
                ResolvedExact = runningStats.ResolvedExact,
                ResolvedFuzzy = runningStats.ResolvedFuzzy,
                Converted360 = runningStats.Converted360,
                ConversionFailed = runningStats.ConversionFailed,
                Missing = runningStats.Missing,
                PackedAssetCount = 0,
                OutputBsaSizeBytes = 0,
                Elapsed = stopwatch.Elapsed
            };
        return new AssetPackingResult
        {
            Success = true,
            OutputPath = null,
            OutputPaths = [],
            Stats = stats,
            Resolutions = resolutions,
            Requests = requests.Snapshot()
        };
    }

    /// <summary>
    ///     Plans the output BSA archives for a set of packed files: classifies into asset
    ///     buckets, chunks oversized buckets, and assigns sidecar paths. Delegates to
    ///     <see cref="AssetPackBsaPlanner" />.
    /// </summary>
    internal static IReadOnlyList<BsaOutputPlan> PlanBsaOutputs(
        string outputBsaPath,
        IReadOnlyList<(string Path, byte[] Data)> packedFiles,
        long maxArchiveBytes = DefaultMaxBsaBytes)
    {
        return AssetPackBsaPlanner.Plan(outputBsaPath, packedFiles.Select(file => PackedAsset.FromBytes(file.Path, file.Data)).ToList(), maxArchiveBytes);
    }

    /// <summary>
    ///     Writes assets that cannot live in an archive as loose files, Data-relative to the
    ///     directory holding the output BSAs. Placing them there rather than in a sidecar
    ///     folder means that directory IS the installable mod: plugin, archives, and loose
    ///     tree in the layout the game (and a mod manager) expects.
    /// </summary>
    internal static (string? Directory, long Bytes) WriteLooseAssets(
        string outputBsaPath,
        IReadOnlyList<(string Path, byte[] Data)> looseFiles,
        IConversionProgressSink sink) => WriteLooseAssets(outputBsaPath,
            looseFiles.Select(file => PackedAsset.FromBytes(file.Path, file.Data)).ToList(), sink, CancellationToken.None);

    private static (string? Directory, long Bytes) WriteLooseAssets(
        string outputBsaPath, IReadOnlyList<PackedAsset> looseFiles, IConversionProgressSink sink,
        CancellationToken cancellationToken)
    {
        if (looseFiles.Count == 0)
        {
            return (null, 0);
        }

        var root = Path.GetDirectoryName(Path.GetFullPath(outputBsaPath));
        if (string.IsNullOrEmpty(root))
        {
            sink.Warn("AssetPacking",
                $"Cannot place {looseFiles.Count:N0} loose asset(s): output path has no directory.");
            return (null, 0);
        }

        long bytes = 0;
        var written = 0;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var file in looseFiles)
        {
            var relative = file.Path.Replace('/', '\\').TrimStart('\\');
            if (!seen.Add(relative))
            {
                continue;
            }

            // `relative` is engine-spelled; re-spell it for the host, or a Unix run writes one file
            // literally named "music\endgame\endgame_02.mp3" beside the archives.
            var absolute = HostPath.Combine(root, relative);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(absolute)!);
                using var destination = File.Create(absolute);
                file.CopyTo(destination, cancellationToken);
                bytes += file.Length;
                written++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                sink.Warn("AssetPacking",
                    $"Could not write loose asset {relative}: {ex.GetType().Name}: {ex.Message}");
            }
        }

        sink.Info("AssetPacking",
            $"Loose output written: {written:N0} file(s), {bytes:N0} bytes under {root} " +
            "(the FNV engine cannot read these from a BSA)");
        return (root, bytes);
    }

    private static AssetPackingStats EmptyStats(TimeSpan elapsed)
    {
        return new AssetPackingStats { Elapsed = elapsed };
    }

    private static void WarnIfTruncated(IConversionProgressSink sink, DataFolderIndex index, string label)
    {
        if (index.TruncatedEntrySkipCount > 0)
        {
            sink.Warn("AssetPacking",
                $"  → {label}: skipped {index.TruncatedEntrySkipCount:N0} zero-filled entries " +
                "(truncated / partial-recovery BSA); resolution will fall through to other sources");
        }
    }

    /// <summary>Mutable counters used while iterating; copied into the immutable Stats record at the end.</summary>
    internal sealed class RunningStats
    {
        public int AlreadyInBaseline;
        public int ConversionFailed;
        public int Converted360;
        public int Missing;
        public int ResolvedExact;
        public int ResolvedFuzzy;
        public int Total;
    }
}
