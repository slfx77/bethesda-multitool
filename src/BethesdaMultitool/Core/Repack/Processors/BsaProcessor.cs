using System.Collections.Concurrent;
using BethesdaMultitool.Core.Formats;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using BethesdaMultitool.Core.Formats.Ddx;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Conversion;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Xma;
using BethesdaMultitool.Core.Orchestration;
using DDXConv;

namespace BethesdaMultitool.Core.Repack.Processors;

/// <summary>
///     Processor for BSA files - extracts, converts contents, and repacks.
/// </summary>
public sealed class BsaProcessor : IRepackProcessor
{
    /// <summary>
    ///     Number of audio encoding threads.
    ///     Dynamically calculated based on CPU cores (half of logical processors, min 2, max 8).
    /// </summary>
    private static readonly int AudioEncodingThreads = Math.Clamp(Environment.ProcessorCount / 2, 2, 8);

    public string Name => "BSA";

    public async Task<int> ProcessAsync(
        RepackerOptions options,
        IProgress<RepackerProgress> progress,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var sourceDataDir = Path.Combine(options.SourceFolder, "Data");
        var outputDataDir = Path.Combine(options.OutputFolder, "Data");

        if (!Directory.Exists(sourceDataDir))
        {
            progress.Report(new RepackerProgress
            {
                Phase = RepackPhase.Bsa,
                Message = "Data folder not found, skipping",
                IsComplete = true,
                Success = true
            });
            return 0;
        }

        // Every BSA in Data, or only the selected ones: a selection, empty included, is a filter.
        var bsaFiles = Directory.GetFiles(sourceDataDir, "*.bsa", SearchOption.TopDirectoryOnly);
        if (options.SelectedBsaFiles is { } selected)
        {
            bsaFiles =
            [
                .. bsaFiles.Where(path => selected.Contains(Path.GetFileName(path), StringComparer.OrdinalIgnoreCase))
            ];
        }

        if (bsaFiles.Length == 0)
        {
            progress.Report(new RepackerProgress
            {
                Phase = RepackPhase.Bsa,
                Message = options.SelectedBsaFiles is null ? "No BSA files found" : "No selected BSA files found",
                IsComplete = true,
                Success = true
            });
            return 0;
        }

        Directory.CreateDirectory(outputDataDir);

        var processed = 0;
        var failed = 0;

        foreach (var sourceBsa in bsaFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var bsaName = Path.GetFileName(sourceBsa);
            var destBsa = Path.Combine(outputDataDir, bsaName);

            progress.Report(new RepackerProgress
            {
                Phase = RepackPhase.Bsa,
                ItemsProcessed = processed,
                TotalItems = bsaFiles.Length,
                Message = $"Processing {bsaName}..."
            });

            try
            {
                // Run BSA processing on thread pool to keep UI responsive
                await Task.Run(
                    () => ProcessBsaAsync(sourceBsa, destBsa, progress, cancellationToken),
                    cancellationToken);
                processed++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                failed++;
                progress.Report(new RepackerProgress
                {
                    Phase = RepackPhase.Bsa,
                    Message = $"Failed: {bsaName}: {ex.Message}"
                });
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        progress.Report(new RepackerProgress
        {
            Phase = RepackPhase.Bsa,
            ItemsProcessed = processed,
            TotalItems = bsaFiles.Length,
            Message = failed > 0
                ? $"Processed {processed} BSA files ({failed} failed)"
                : $"Processed {processed} BSA files",
            IsComplete = true,
            Success = failed == 0
        });

        return processed;
    }

    private static async Task ProcessBsaAsync(
        string sourceBsaPath,
        string destBsaPath,
        IProgress<RepackerProgress> progress,
        CancellationToken cancellationToken)
    {
        var bsaName = Path.GetFileName(sourceBsaPath);

        // Phase 1: Extract all files from BSA
        progress.Report(new RepackerProgress
        {
            Phase = RepackPhase.Bsa,
            Message = $"{bsaName}: Extracting..."
        });

        cancellationToken.ThrowIfCancellationRequested();
        using var extractor = new BsaExtractor(sourceBsaPath);
        var archive = extractor.Archive;

        // Retain sealed file regions, not every extracted/converted payload array. Each
        // phase owns its spool until the deferred writer has consumed all registrations.
        using var originals = new AssetSpool();
        using var audio = new AssetSpool();
        using var textures = new AssetSpool();
        using var meshes = new AssetSpool();
        var allFiles = new List<PackedAsset>();
        var xmaFiles = new List<(int Index, PackedAsset Input)>();
        var ddxFiles = new List<(int Index, PackedAsset Input)>();
        var nifFiles = new List<(int Index, PackedAsset Input)>();
        // Paths whose conversion failed; the archive keeps their original bytes.
        var unconverted = new ConcurrentBag<string>();

        var extractIndex = 0;
        var totalFiles = archive.TotalFiles;

        foreach (var folder in archive.Folders)
        {
            foreach (var file in folder.Files)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var relativePath = file.FullPath;
                var input = originals.Append(relativePath, extractor.ExtractFile(file), cancellationToken);

                var extension = Path.GetExtension(relativePath).ToLowerInvariant();
                if (extension == ".xma")
                {
                    // Queue XMA for parallel conversion
                    xmaFiles.Add((allFiles.Count, input));
                }
                else if (extension == ".ddx")
                {
                    // Queue DDX for parallel conversion
                    ddxFiles.Add((allFiles.Count, input));
                }
                else if (extension is ".nif" or ".kf" or ".psa")
                {
                    // Queue NIF/KF/PSA for parallel conversion (big-endian to little-endian)
                    // All three are Gamebryo format files
                    nifFiles.Add((allFiles.Count, input));
                }
                allFiles.Add(input);

                extractIndex++;

                // Report extraction progress every 500 files
                if (extractIndex % 500 == 0 || extractIndex == totalFiles)
                {
                    progress.Report(new RepackerProgress
                    {
                        Phase = RepackPhase.Bsa,
                        CurrentItem = $"{extractIndex}/{totalFiles} files",
                        Message = $"{bsaName}: Extracting {extractIndex}/{totalFiles}"
                    });
                }
            }
        }
        originals.Seal();

        // Phase 2a: Convert XMA audio in memory, per file, in parallel.
        //
        // This used to shell out to Windows PowerShell 5.1 with a `ForEach-Object -Parallel`
        // script — a PowerShell 7+ feature. The script failed instantly (AmbiguousParameterSet),
        // produced zero .wav files, and the read-back loop silently kept every original .xma.
        // That is exactly how the shipped Sound.bsa and Voices1-4.bsa ended up 100% XMA2 —
        // total in-game silence. FFmpeg absence is now a hard error instead of a silent keep.
        if (xmaFiles.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!XmaWavConverter.IsAvailable)
            {
                var error = $"FFmpeg is required to convert the {xmaFiles.Count} XMA audio files in {bsaName}. " +
                            "Install ffmpeg and make sure it is on PATH — repacking without it would ship a silent archive.";
                progress.Report(new RepackerProgress
                {
                    Phase = RepackPhase.Bsa,
                    Message = $"{bsaName}: FFmpeg not found",
                    Error = error
                });
                throw new InvalidOperationException(error);
            }

            progress.Report(new RepackerProgress
            {
                Phase = RepackPhase.Bsa,
                Message = $"{bsaName}: Converting {xmaFiles.Count} audio files..."
            });

            var convertedCount = 0;
            var convertedAudio = new ConcurrentDictionary<int, PackedAsset>();
            var looseSongs = new ConcurrentDictionary<int, PackedAsset>();

            var failedAudio = await RetriedWork.ForEachAsync("bsa-xma-convert", xmaFiles,
                ConcurrencyPolicy.Fixed(AudioEncodingThreads), async (xmaFile, workerToken) =>
                {
                    workerToken.ThrowIfCancellationRequested();
                    var (index, input) = xmaFile;
                    var relativePath = input.Path;
                    // Staging I/O is not a codec failure and must not silently fall back.
                    var xmaData = ReadPayload(input, workerToken);

                    // Retail conventions: voice BSAs ship OGG Vorbis dialogue; sound fx are WAV
                    // (the engine always probes .wav first for one-shots). Radio songs are
                    // NEITHER: the ESM's MUSC records reference them as "songs\...\x.mp3", FNV
                    // cannot read MP3 out of a BSA, and retail ships them as loose files under
                    // Data\sound\songs\. They also weigh ~1.8 GB as PCM, which pushed Sound.bsa
                    // past the 4 GiB u32 offset limit. So: transcode to MP3, deliver loose,
                    // exclude from the archive.
                    var isVoice = relativePath.StartsWith(@"sound\voice\", StringComparison.OrdinalIgnoreCase);
                    var isSong = relativePath.StartsWith(@"sound\songs\", StringComparison.OrdinalIgnoreCase);

                    // Voice ships as Ogg, songs as MP3 (delivered loose — FNV cannot read MP3
                    // from a BSA), everything else as WAV.
                    static async Task<ConversionResult> ConvertAsync(
                        byte[] data, bool voice, bool song, CancellationToken token)
                    {
                        if (voice) return await XmaOggConverter.ConvertAsync(data, cancellationToken: token);
                        if (song) return await XmaMp3Converter.ConvertAsync(data, cancellationToken: token);
                        return await XmaWavConverter.ConvertAsync(data, token);
                    }

                    static string ExtensionFor(bool voice, bool song)
                    {
                        if (voice) return ".ogg";
                        return song ? ".mp3" : ".wav";
                    }

                    byte[]? outputData = null;
                    try
                    {
                        var result = await ConvertAsync(xmaData, isVoice, isSong, workerToken);
                        workerToken.ThrowIfCancellationRequested();

                        if (result is { Success: true, OutputData.Length: > 0 })
                        {
                            outputData = result.OutputData;
                        }
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        // Keep the original region on codec errors; cancellation escapes.
                    }

                    workerToken.ThrowIfCancellationRequested();
                    if (outputData is null)
                    {
                        return false;
                    }

                    var newPath = BuildConvertedAudioPath(relativePath, ExtensionFor(isVoice, isSong));
                    var output = audio.Append(newPath, outputData, workerToken);
                    if (isSong) looseSongs[index] = output;
                    else convertedAudio[index] = output;

                    var count = Interlocked.Increment(ref convertedCount);
                    if (count % 100 == 0 || count == xmaFiles.Count)
                    {
                        progress.Report(new RepackerProgress
                        {
                            Phase = RepackPhase.Bsa,
                            CurrentItem = Path.GetFileName(relativePath),
                            Message = $"{bsaName}: Audio {count}/{xmaFiles.Count}"
                        });
                    }

                    return true;
                }, cancellationToken);

            audio.Seal();
            foreach (var (index, input) in failedAudio)
            {
                convertedAudio[index] = input;
                unconverted.Add(input.Path);
            }

            foreach (var kvp in convertedAudio)
            {
                allFiles[kvp.Key] = kvp.Value;
            }

            // Write loose songs to the output Data folder and mark their archive slots for
            // removal (empty path sentinel, filtered before the BSA write).
            var outputDataDir = Path.GetDirectoryName(destBsaPath)!;
            foreach (var (index, song) in looseSongs)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var loosePath = Path.Combine(outputDataDir, song.Path);
                Directory.CreateDirectory(Path.GetDirectoryName(loosePath)!);
                using (var output = File.Create(loosePath)) song.CopyTo(output, cancellationToken);
                allFiles[index] = song with { Path = string.Empty };
            }

            progress.Report(new RepackerProgress
            {
                Phase = RepackPhase.Bsa,
                Message = $"{bsaName}: Audio {xmaFiles.Count - failedAudio.Count - looseSongs.Count} converted in archive, " +
                          $"{looseSongs.Count} songs delivered loose (MP3)" +
                          (failedAudio.Count > 0 ? $", {failedAudio.Count} failed (kept as .xma)" : "")
            });
        }

        // Phase 2b: Convert DDX files in memory.
        //
        // This used to stage every DDX into a FLAT temp directory named "{index:D6}_{filename}"
        // and let ConvertBatchAsync(pcFriendly: true) do the specular merge on disk. That merge
        // pairs a normal map with its specular companion by filename ("x_n.dds" -> "x_s.dds"),
        // so the index prefix made the companion name unresolvable for EVERY texture: the pair
        // "001234_rock_n.dds" / "005678_rock_s.dds" never matched. The merge then fell back to a
        // flat gray-128 alpha, and since FNV reads the specular mask out of the normal map's
        // alpha channel, every converted surface rendered with a uniform 50% specular.
        //
        // Keep the logical path intact while staging file regions, so the companion is
        // resolved against the archive rather than a flattened temporary filename.
        if (ddxFiles.Count > 0)
        {
            progress.Report(new RepackerProgress
            {
                Phase = RepackPhase.Bsa,
                Message = $"{bsaName}: Converting {ddxFiles.Count} texture files..."
            });

            // Full archive path -> original region. Preserve the last matching companion.
            var ddxByPath = new Dictionary<string, PackedAsset>(StringComparer.OrdinalIgnoreCase);
            foreach (var (_, input) in ddxFiles)
            {
                ddxByPath[input.Path] = input;
            }

            var convertedCount = 0;
            var converted = new ConcurrentDictionary<int, PackedAsset>();

            ParallelWork.ForEach("bsa-ddx-convert", ddxFiles, ConcurrencyPolicy.FullCores, ddxFile =>
            {
                var (index, input) = ddxFile;
                var relativePath = input.Path;
                var ddxData = ReadPayload(input, cancellationToken);
                // DdxParser holds per-conversion state, so give each work item its own.
                var converter = new DdxConverter();

                byte[]? ddsData = null;
                var mergeNormal = false;
                try
                {
                    var result = converter.ConvertFromMemoryWithResult(ddxData);
                    if (result.Success)
                    {
                        ddsData = result.OutputData;
                        mergeNormal = ddsData is not null && NormalMapMerge.IsNormalMapPath(relativePath) &&
                                      NormalMapMerge.IsAti2(ddsData);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // Keep the original region on codec errors; cancellation escapes.
                    ddsData = null;
                }

                if (ddsData is not null)
                {
                    byte[]? specRaw = null;
                    if (mergeNormal && NormalMapMerge.ComputeSpecularPath(relativePath) is { } specPath &&
                        ddxByPath.TryGetValue(specPath, out var specInput))
                    {
                        specRaw = ReadPayload(specInput, cancellationToken);
                    }

                    try
                    {
                        // FNV cannot bind ATI2/BC5; merge the path-qualified specular mask.
                        if (mergeNormal) ddsData = MergeSpecularIntoNormal(converter, ddsData, specRaw);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        ddsData = null;
                    }
                }

                cancellationToken.ThrowIfCancellationRequested();
                if (ddsData is null) unconverted.Add(relativePath);
                converted[index] = ddsData is null ? input
                    : textures.Append(Path.ChangeExtension(relativePath, ".dds"), ddsData, cancellationToken);

                var count = Interlocked.Increment(ref convertedCount);
                if (count % 100 == 0 || count == ddxFiles.Count)
                {
                    progress.Report(new RepackerProgress
                    {
                        Phase = RepackPhase.Bsa,
                        CurrentItem = Path.GetFileName(relativePath),
                        Message = $"{bsaName}: Textures {count}/{ddxFiles.Count}"
                    });
                }
            }, cancellationToken: cancellationToken);

            textures.Seal();
            foreach (var kvp in converted)
            {
                allFiles[kvp.Key] = kvp.Value;
            }
        }

        // Phase 2c: Convert NIF files in parallel (big-endian to little-endian)
        if (nifFiles.Count > 0)
        {
            progress.Report(new RepackerProgress
            {
                Phase = RepackPhase.Bsa,
                Message = $"{bsaName}: Converting {nifFiles.Count} mesh files..."
            });

            var convertedCount = 0;
            var convertedFiles = new ConcurrentDictionary<int, PackedAsset>();

            // Use more threads for NIF since it's CPU-bound in-process conversion
            await ParallelWork.ForEachAsync("bsa-repack", nifFiles, ConcurrencyPolicy.CoresMinusOne,
                async (nifFile, workerToken) =>
                {
                    var (index, input) = nifFile;
                    var relativePath = input.Path;
                    var nifData = ReadPayload(input, workerToken);
                    var fileName = Path.GetFileName(relativePath);

                    byte[]? outputData = null;
                    var alreadyLittleEndian = false;
                    try
                    {
                        // Parse NIF to check if it's big-endian
                        var nifInfo = NifParser.Parse(nifData);
                        alreadyLittleEndian = nifInfo is { IsBigEndian: false };
                        if (nifInfo != null && nifInfo.IsBigEndian)
                        {
                            // Convert big-endian NIF to little-endian
                            var result = NifConverter.Convert(nifData);

                            if (result.Success && result.OutputData != null)
                            {
                                outputData = result.OutputData;
                            }
                        }
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        // Keep original on conversion errors; cancellation must reach the caller.
                    }

                    workerToken.ThrowIfCancellationRequested();
                    if (outputData is null && !alreadyLittleEndian) unconverted.Add(relativePath);
                    convertedFiles[index] = outputData is null ? input
                        : meshes.Append(relativePath, outputData, workerToken);

                    var count = Interlocked.Increment(ref convertedCount);

                    // Report progress every 100 files to avoid flooding
                    if (count % 100 == 0 || count == nifFiles.Count)
                    {
                        progress.Report(new RepackerProgress
                        {
                            Phase = RepackPhase.Bsa,
                            CurrentItem = fileName,
                            Message = $"{bsaName}: Meshes {count}/{nifFiles.Count}"
                        });
                    }

                    await Task.CompletedTask; // Satisfy async signature
                }, cancellationToken: cancellationToken);

            meshes.Seal();
            // Apply converted files
            foreach (var kvp in convertedFiles)
            {
                allFiles[kvp.Key] = kvp.Value;
            }
        }

        // Phase 3: Write output BSA. Empty-path entries are slots whose content was
        // delivered loose instead (radio songs) — they must not enter the archive.
        var archiveFiles = allFiles.Where(f => f.Path.Length > 0).ToList();

        progress.Report(new RepackerProgress
        {
            Phase = RepackPhase.Bsa,
            Message = $"{bsaName}: Writing {archiveFiles.Count} files..."
        });

        using var writer = BsaWriter.CreateWithAutoFlags(archiveFiles.Select(f => f.Path));

        var writeIndex = 0;
        foreach (var asset in archiveFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();

            asset.AddTo(writer);
            writeIndex++;

            // Report write progress every 1000 files
            if (writeIndex % 1000 == 0 || writeIndex == archiveFiles.Count)
            {
                progress.Report(new RepackerProgress
                {
                    Phase = RepackPhase.Bsa,
                    CurrentItem = $"{writeIndex}/{archiveFiles.Count}",
                    Message = $"{bsaName}: Writing {writeIndex}/{archiveFiles.Count}"
                });
            }
        }

        writer.Write(destBsaPath, cancellationToken);

        progress.Report(new RepackerProgress
        {
            Phase = RepackPhase.Bsa,
            Message = $"{bsaName}: Done ({archiveFiles.Count} files in archive)",
            UnconvertedFiles = [.. unconverted.Order(StringComparer.OrdinalIgnoreCase).Select(path => $@"{bsaName}\{path}")]
        });
    }

    /// <summary>
    ///     Builds the renamed archive path for a converted audio entry. Trims trailing whitespace
    ///     from the basename: ~25 source entries carry a trailing space before the extension
    ///     ("..._2 .xma"), and the engine could never request "..._2 .ogg".
    /// </summary>
    private static string BuildConvertedAudioPath(string relativePath, string newExtension)
    {
        var directory = Path.GetDirectoryName(relativePath) ?? string.Empty;
        var baseName = Path.GetFileNameWithoutExtension(relativePath).TrimEnd();
        var newName = baseName + newExtension;
        return directory.Length > 0 ? Path.Combine(directory, newName) : newName;
    }

    /// <summary>Materializes only the active codec input, outside its fallback catch.</summary>
    private static byte[] ReadPayload(PackedAsset asset, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var data = new byte[checked((int)asset.Length)];
        using var output = new MemoryStream(data, writable: true);
        asset.CopyTo(output, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return data;
    }

    /// <summary>
    ///     Re-encodes a converted ATI2/BC5 normal map with the companion specular mask,
    ///     preserving the existing merge fallback when that companion is absent or invalid.
    /// </summary>
    private static byte[] MergeSpecularIntoNormal(
        DdxConverter converter,
        byte[] normalDds,
        byte[]? specRaw)
    {
        byte[]? specDds = null;

        if (specRaw is not null)
        {
            try
            {
                var specResult = converter.ConvertFromMemoryWithResult(specRaw);
                if (specResult.Success)
                {
                    specDds = specResult.OutputData;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Leave specDds null so the existing merge fallback is preserved.
            }
        }

        return DdsPostProcessor.MergeNormalSpecularMapsFromMemory(normalDds, specDds);
    }
}
