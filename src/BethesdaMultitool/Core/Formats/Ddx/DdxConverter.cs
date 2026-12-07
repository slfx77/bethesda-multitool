using System.Collections.Concurrent;
using BethesdaMultitool.Core.Orchestration;
using DDXConv;

namespace BethesdaMultitool.Core.Formats.Ddx;

/// <summary>
///     Converts DDX files using DDXConv as a compiled-in library. A PlayStation 3 3PZO container (New Vegas's
///     <c>.ddx</c> on that console) is rebuilt into its PC DDS by <see cref="Ps3TextureContainer" /> at every entry
///     point here instead, never handed to DDXConv; a refused one fails with the refusal's sentence as its message.
/// </summary>
public class DdxConverter(bool verbose = false, bool saveAtlas = false)
{
    /// <summary>
    ///     Callback for batch conversion progress updates.
    /// </summary>
    /// <param name="inputPath">The input file path that was converted.</param>
    /// <param name="status">Status: OK, FAIL, or UNSUPPORTED.</param>
    /// <param name="error">Error message if conversion failed.</param>
    public delegate void BatchProgressCallback(string inputPath, string status, string? error);

    private readonly bool _saveAtlas = saveAtlas;
    private readonly bool _verbose = verbose;

    public int Processed { get; private set; }
    public int Succeeded { get; private set; }
    public int Failed { get; private set; }


    /// <summary>
    ///     Converts a single DDX file on disk to a DDS file and updates the running counters.
    /// </summary>
    public bool ConvertFile(string inputPath, string outputPath)
    {
        Processed++;
        try
        {
            WriteConvertedFile(inputPath, outputPath);

            Succeeded++;
            return true;
        }
        catch (Exception ex)
        {
            if (_verbose)
            {
                Console.WriteLine(
                    $"[DdxConverter] Exception converting {inputPath}: {ex.GetType().Name}: {ex.Message}");
            }

            Failed++;
            return false;
        }
    }

    /// <summary>Writes the converted texture and optional atlas, preserving a decoder failure for per-file reporting.</summary>
    internal void WriteConvertedFile(string inputPath, string outputPath)
    {
        if (TryRebuildNativeFile(inputPath, outputPath)) return;
        var parser = new DdxParser(_verbose);
        parser.ConvertDdxToDds(inputPath, outputPath, new ConversionOptions { SaveAtlas = _saveAtlas });
    }

    /// <summary>
    ///     Converts in-memory DDX bytes to DDS, returning the result and decoded bytes rather than writing a file.
    /// </summary>
    public ConversionResult ConvertFromMemoryWithResult(byte[] ddxData)
    {
        Processed++;
        try
        {
            var ddsData = Ps3TextureContainer.IsContainer(ddxData)
                ? Ps3TextureContainer.Rebuild(ddxData)
                : ConvertXbox(ddxData, new ConversionOptions { SaveAtlas = _saveAtlas }, _verbose);

            Succeeded++;
            return new ConversionResult
            {
                Success = true,
                OutputData = ddsData
            };
        }
        catch (Exception ex)
        {
            Failed++;
            return ConversionResult.Failure($"Exception: {ex.Message}");
        }
    }

    /// <summary>
    ///     Converts all DDX files in the input directory to DDS using parallel in-process conversion.
    /// </summary>
    /// <param name="inputDir">Input directory containing DDX files.</param>
    /// <param name="outputDir">Output directory for DDS files.</param>
    /// <param name="progressCallback">Callback invoked for each file as it completes.</param>
    /// <param name="cancellationToken">Cancellation token to stop the conversion.</param>
    /// <param name="pcFriendly">
    ///     If true, enables PC-friendly normal map conversion. This post-processes normal maps (_n.dds)
    ///     to merge with specular maps (_s.dds), converting Xbox 360 2-channel BC5 normals to
    ///     3-channel DXT5 format with specular in alpha for PC compatibility.
    /// </param>
    /// <returns>Batch conversion result with statistics.</returns>
#pragma warning disable CA1068 // CancellationToken parameter ordering - reordering would break existing callers
    public Task<BatchConversionResult> ConvertBatchAsync(
        string inputDir,
        string outputDir,
        BatchProgressCallback? progressCallback = null,
        CancellationToken cancellationToken = default,
        bool pcFriendly = false)
#pragma warning restore CA1068
    {
        return Task.Run(() =>
        {
            var result = new BatchConversionResult();
            Directory.CreateDirectory(outputDir);

            var ddxFiles = Directory.GetFiles(inputDir, "*.ddx", SearchOption.AllDirectories);
            result.TotalFiles = ddxFiles.Length;

            var converted = 0;
            var failed = 0;
            var unsupported = 0;
            // Preserve the native BC payload of rebuilt PS3 and version-five Xbox textures during PC-friendly export.
            var rebuilt = new ConcurrentDictionary<string, byte>(OutputPathComparer);

            ParallelWork.ForEach("ddx-convert", ddxFiles, ConcurrencyPolicy.FullCores, ddxFile =>
            {
                var relativePath = Path.GetRelativePath(inputDir, ddxFile);
                var outputPath = Path.Combine(outputDir, Path.ChangeExtension(relativePath, ".dds"));
                Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);

                try
                {
                    if (TryRebuildNativeFile(ddxFile, outputPath))
                    {
                        rebuilt.TryAdd(Path.GetFullPath(outputPath), 0);
                    }
                    else
                    {
                        var parser = new DdxParser(_verbose);
                        parser.ConvertDdxToDds(ddxFile, outputPath, new ConversionOptions { SaveAtlas = _saveAtlas });
                    }

                    Interlocked.Increment(ref converted);
                    progressCallback?.Invoke(ddxFile, "OK", null);
                }
                catch (NotSupportedException)
                {
                    Interlocked.Increment(ref unsupported);
                    progressCallback?.Invoke(ddxFile, "UNSUPPORTED", null);
                }
                catch (Exception ex)
                {
                    Interlocked.Increment(ref failed);
                    progressCallback?.Invoke(ddxFile, "FAIL", ex.Message);
                }
            }, cancellationToken: cancellationToken);

            result.Converted = converted;
            result.Failed = failed;
            result.Unsupported = unsupported;

            if (pcFriendly)
            {
                var normalMaps = Directory.GetFiles(outputDir, "*_n.dds", SearchOption.AllDirectories);
                ParallelWork.ForEach("ddx-pc-merge", normalMaps, ConcurrencyPolicy.FullCores, normalMap =>
                {
                    var specMap = normalMap.Replace("_n.dds", "_s.dds", StringComparison.Ordinal);
                    if (rebuilt.ContainsKey(Path.GetFullPath(normalMap)) ||
                        rebuilt.ContainsKey(Path.GetFullPath(specMap)))
                    {
                        return;
                    }

                    try
                    {
                        DdsPostProcessor.MergeNormalSpecularMaps(normalMap, File.Exists(specMap) ? specMap : null);
                    }
                    catch (Exception ex)
                    {
                        if (_verbose)
                        {
                            Console.WriteLine($"[DdxConverter] PC-friendly merge failed for {normalMap}: {ex.Message}");
                        }
                    }
                });
            }

            return result;
        }, cancellationToken);
    }

    /// <summary>
    /// Converts only the captured files, in their supplied order, preserving each successful output if another file fails.
    /// Unlike directory conversion, this route honors the gallery's structure and overwrite choices.
    /// </summary>
    /// <param name="inputDir">The root used to calculate relative output paths.</param>
    /// <param name="outputDir">The independent output directory.</param>
    /// <param name="selectedFiles">Selected source paths; copied before background work starts.</param>
    /// <param name="preserveStructure">Whether to retain source subdirectories.</param>
    /// <param name="overwrite">Whether to replace existing DDS files, including earlier flattened name collisions.</param>
    /// <param name="progressCallback">One notification per completed file: OK, FAIL, UNSUPPORTED, or SKIP.</param>
    /// <param name="cancellationToken">Stops between files or before publishing the current file.</param>
    /// <returns>Counts for the captured selection; skipped files are the remainder of TotalFiles.</returns>
    /// <exception cref="NotSupportedException">
    /// Atlas sidecars were requested. This selected-file route publishes DDS files only; directory conversion retains atlas support.
    /// </exception>
    public Task<BatchConversionResult> ConvertSelectedFilesAsync(
        string inputDir,
        string outputDir,
        IReadOnlyList<string> selectedFiles,
        bool preserveStructure,
        bool overwrite,
        BatchProgressCallback? progressCallback = null,
        CancellationToken cancellationToken = default)
    {
        if (_saveAtlas)
        {
            throw new NotSupportedException("Selected DDX conversion does not support atlas sidecars. Use directory conversion for atlas output.");
        }
        ArgumentNullException.ThrowIfNull(selectedFiles);
        var inputRoot = Path.GetFullPath(inputDir);
        var outputRoot = Path.GetFullPath(outputDir);
        var files = selectedFiles.Select(Path.GetFullPath).ToArray();
        return Task.Run(() =>
        {
            var result = new BatchConversionResult { TotalFiles = files.Length };
            foreach (var inputPath in files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string status;
                string? error = null;
                try
                {
                    status = ConvertSelectedFile(inputRoot, outputRoot, inputPath,
                        preserveStructure, overwrite, cancellationToken);
                    if (status == "OK") { result.Converted++; }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (NotSupportedException exception)
                {
                    status = "UNSUPPORTED";
                    error = exception.Message;
                    result.Unsupported++;
                }
                catch (Exception exception)
                {
                    status = "FAIL";
                    error = exception.Message;
                    result.Failed++;
                    result.Errors.Add($"{inputPath}: {error}");
                }

                progressCallback?.Invoke(inputPath, status, error);
            }

            cancellationToken.ThrowIfCancellationRequested();
            return result;
        }, cancellationToken);
    }

    /// <summary>Converts one selected file to a private sibling before publishing it at the chosen destination.</summary>
    private string ConvertSelectedFile(string inputRoot, string outputRoot, string inputPath,
        bool preserveStructure, bool overwrite, CancellationToken cancellationToken)
    {
        var relativePath = Path.GetRelativePath(inputRoot, inputPath);
        if (Path.IsPathRooted(relativePath) || relativePath == ".." ||
            relativePath.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
        {
            throw new ArgumentException("The selected DDX file is outside the input directory.", nameof(inputPath));
        }

        var outputPath = Path.Combine(outputRoot,
            Path.ChangeExtension(preserveStructure ? relativePath : Path.GetFileName(inputPath), ".dds"));
        if (string.Equals(inputPath, outputPath,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
        {
            throw new ArgumentException("The DDS destination must not replace its source file.", nameof(outputRoot));
        }
        if (!overwrite && File.Exists(outputPath)) { return "SKIP"; }
        var directory = Path.GetDirectoryName(outputPath)!;
        Directory.CreateDirectory(directory);
        var temporaryPath = Path.Combine(directory, $".{Path.GetFileName(outputPath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            if (!TryRebuildNativeFile(inputPath, temporaryPath))
            {
                var parser = new DdxParser(_verbose);
                parser.ConvertDdxToDds(inputPath, temporaryPath, new ConversionOptions { SaveAtlas = _saveAtlas });
            }

            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                File.Move(temporaryPath, outputPath, overwrite);
            }
            catch (IOException) when (!overwrite && File.Exists(outputPath))
            {
                // Another writer won the destination after the initial existence check; retain its file.
                return "SKIP";
            }
            return "OK";
        }
        finally
        {
            if (File.Exists(temporaryPath)) { File.Delete(temporaryPath); }
        }
    }

    /// <summary>
    ///     Asynchronous wrapper over <see cref="ConvertFromMemoryWithResult" /> that runs the conversion on a thread-pool
    ///     thread.
    /// </summary>
    public Task<ConversionResult> ConvertFromMemoryWithResultAsync(byte[] ddxData)
    {
        return Task.Run(() => ConvertFromMemoryWithResult(ddxData));
    }

    internal static bool IsXboxVersionFive(ReadOnlySpan<byte> bytes) =>
        SkyrimXboxDdx.IsVersionFive(bytes) || SkyrimXboxCompactDdx.IsVersionFive(bytes);

    internal static bool TryReadVersionFiveLayout(ReadOnlySpan<byte> bytes, out SkyrimXboxDdxLayout layout) =>
        SkyrimXboxDdx.IsVersionFive(bytes)
            ? SkyrimXboxDdx.TryReadLayout(bytes, out layout)
            : SkyrimXboxCompactDdx.TryReadLayout(bytes, out layout);

    internal static byte[] ConvertXbox(byte[] bytes, ConversionOptions? options = null, bool verbose = false)
    {
        if (SkyrimXboxDdx.IsVersionFive(bytes))
            return SkyrimXboxDdx.Rebuild(bytes, options?.Diagnostics);
        if (SkyrimXboxCompactDdx.IsVersionFive(bytes))
            return SkyrimXboxCompactDdx.Rebuild(bytes, options?.Diagnostics);
        return new DdxParser(verbose).ConvertDdxToDds(bytes, options);
    }

    /// <summary>The comparer of output paths on this file system: ignoring case on Windows.</summary>
    private static StringComparer OutputPathComparer =>
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    /// <summary>
    ///     Rebuilds the BMT-supported console containers from their stored surfaces at <paramref name="outputPath" />.
    /// </summary>
    /// <param name="inputPath">The source file.</param>
    /// <param name="outputPath">Where the DDS is written.</param>
    /// <returns>True when the source container was recognized and its DDS was written.</returns>
    /// <exception cref="InvalidDataException">The container was refused; the message is the reason.</exception>
    private static bool TryRebuildNativeFile(string inputPath, string outputPath)
    {
        byte[] dds;
        using (var stream = File.OpenRead(inputPath))
        {
            Span<byte> head = stackalloc byte[8];
            var count = stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
            var ps3 = Ps3TextureContainer.IsContainer(head[..count]);
            if (!ps3 && !IsXboxVersionFive(head[..count])) return false;
            if (!ps3 && stream.Length > 2L * OblivionXboxTextureContainer.MaximumOutputBytes)
                throw new InvalidDataException("Version-five Xbox DDX exceeds the compressed input limit.");
            var bytes = new byte[checked((int)stream.Length)];
            stream.Position = 0;
            stream.ReadExactly(bytes);
            dds = ps3 ? Ps3TextureContainer.Rebuild(bytes) : ConvertXbox(bytes);
        }
        File.WriteAllBytes(outputPath, dds);
        return true;
    }
}
