using BethesdaMultitool.Core.Formats.Ddx;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Operations;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>Exports an immutable selection through the same portable service for GUI and CLI.</summary>
public static class AssetExportService
{
    internal const long MaximumPayloadBytes = 512L * 1024 * 1024;

    /// <summary>Exports selected files once, retaining relative paths and successful results after individual failures.</summary>
    /// <param name="source">The filesystem retained by the caller for the entire operation.</param>
    /// <param name="selectedPaths">The captured selection; duplicate normalized paths are collapsed.</param>
    /// <param name="outputDirectory">The destination root.</param>
    /// <param name="mode">Original extraction or DDX conversion.</param>
    /// <param name="overwrite">Whether existing output files may be replaced.</param>
    /// <param name="progress">Receives a result after each completed item.</param>
    /// <param name="expectedProvenance">Optional captured source layers that must supply the selected payloads.</param>
    /// <param name="cancellationToken">Cancels between reads and before publishing an output.</param>
    /// <returns>Per-item results. Cancellation throws while preserving already published files.</returns>
    /// <remarks>Unretired output cleanup is never reduced to display text: the thrown original failure retains its
    /// exact Shared staging owner. Retire it before releasing the borrowed source.</remarks>
    public static Task<IReadOnlyList<AssetExportResult>> ExportAsync(IGameFileSystem source,
        IEnumerable<string> selectedPaths, string outputDirectory, AssetExportMode mode,
        bool overwrite = false, IProgress<AssetExportResult>? progress = null,
        IReadOnlyDictionary<string, string>? expectedProvenance = null,
        CancellationToken cancellationToken = default) =>
        ExportCoreAsync(source, selectedPaths, outputDirectory, mode, overwrite, progress, expectedProvenance, null,
            cancellationToken);

    /// <summary>Exports through the same public policy while retaining original staging failures for its admitted owner.</summary>
    /// <param name="source">The exact borrowed filesystem retained by the workflow.</param>
    /// <param name="selectedPaths">The captured original paths, deduplicated in caller order.</param>
    /// <param name="outputDirectory">The selected destination root.</param>
    /// <param name="mode">Original extraction or DDX conversion.</param>
    /// <param name="overwrite">Whether complete output may replace an existing file.</param>
    /// <param name="progress">Per-item completion observations.</param>
    /// <param name="expectedProvenance">Optional exact original source layers.</param>
    /// <param name="captureFailure">The failure receiver captured before processing can leave the owning context.</param>
    /// <param name="cancellationToken">The independent export token.</param>
    /// <returns>Unchanged ordered results after complete output publication or per-item failure.</returns>
    internal static Task<IReadOnlyList<AssetExportResult>> ExportRetainedAsync(IGameFileSystem source,
        IEnumerable<string> selectedPaths, string outputDirectory, AssetExportMode mode, bool overwrite,
        IProgress<AssetExportResult>? progress, IReadOnlyDictionary<string, string>? expectedProvenance,
        Action<Exception> captureFailure, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(captureFailure);
        return ExportCoreAsync(source, selectedPaths, outputDirectory, mode, overwrite, progress, expectedProvenance,
            captureFailure, cancellationToken);
    }

    /// <summary>Executes the shared GUI/CLI policy without taking ownership of its source.</summary>
    /// <param name="source">The borrowed filesystem.</param>
    /// <param name="selectedPaths">Original selected paths.</param>
    /// <param name="outputDirectory">Destination root.</param>
    /// <param name="mode">Original or DDX output.</param>
    /// <param name="overwrite">Existing-output policy.</param>
    /// <param name="progress">Completed-item observer.</param>
    /// <param name="expectedProvenance">Optional expected source layers.</param>
    /// <param name="captureFailure">Optional retained output-failure receiver.</param>
    /// <param name="cancellationToken">The independent job token.</param>
    /// <returns>Ordered results, retaining earlier published files on cancellation.</returns>
    private static Task<IReadOnlyList<AssetExportResult>> ExportCoreAsync(IGameFileSystem source,
        IEnumerable<string> selectedPaths, string outputDirectory, AssetExportMode mode, bool overwrite,
        IProgress<AssetExportResult>? progress, IReadOnlyDictionary<string, string>? expectedProvenance,
        Action<Exception>? captureFailure, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(selectedPaths);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);
        if (!Enum.IsDefined(mode)) { throw new ArgumentOutOfRangeException(nameof(mode)); }
        var paths = selectedPaths.ToArray();
        var provenance = expectedProvenance?.ToDictionary(pair => AssetPath.Normalize(pair.Key), pair => pair.Value,
            StringComparer.OrdinalIgnoreCase);
        var outputRoot = Path.GetFullPath(outputDirectory);
        return Task.Run<IReadOnlyList<AssetExportResult>>(async () =>
        {
            var results = new List<AssetExportResult>();
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var path in paths)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string? destination = null;
                AssetExportResult result;
                try
                {
                    var normalized = AssetPath.Normalize(path);
                    if (normalized.Length == 0) { throw new InvalidDataException("A selected asset path cannot be empty."); }
                    if (!visited.Add(normalized)) { continue; }
                    if (mode == AssetExportMode.DdxToDds && !normalized.EndsWith(".ddx", StringComparison.OrdinalIgnoreCase))
                    {
                        throw new NotSupportedException("The selected file is not a DDX texture.");
                    }
                    var outputRelative = mode == AssetExportMode.DdxToDds ? Path.ChangeExtension(normalized, ".dds") : normalized;
                    destination = ResolveDestination(outputRoot, outputRelative);
                    ThrowIfInputReplacement(source.TryStat(path), normalized, destination);
                    if (!overwrite && File.Exists(destination)) { throw new IOException("The output already exists."); }
                    var read = source.TryReadAllBytesBounded(path, MaximumPayloadBytes)
                               ?? throw new InvalidDataException("The asset is unavailable, unreadable, or exceeds the 512 MiB read limit.");
                    if (provenance?.TryGetValue(normalized, out var expectedSource) == true &&
                        !string.Equals(read.Entry.Source, expectedSource, StringComparison.Ordinal))
                    {
                        throw new InvalidDataException("The resolved source layer did not supply this payload. Refresh or select its actual provenance explicitly.");
                    }
                    cancellationToken.ThrowIfCancellationRequested();
                    // A layered read can fall through an unreadable override. Protect the source
                    // that actually supplied the bytes as well as the earlier metadata winner.
                    ThrowIfInputReplacement(read.Entry, normalized, destination);
                    var data = read.Data;
                    if (mode == AssetExportMode.DdxToDds)
                    {
                        var converted = new DdxConverter().ConvertFromMemoryWithResult(data);
                        if (!converted.Success || converted.OutputData is null)
                        {
                            throw new InvalidDataException(converted.Notes ?? "DDX conversion failed.");
                        }
                        data = converted.OutputData;
                    }
                    cancellationToken.ThrowIfCancellationRequested();
                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    // Recheck existing path components after directory creation.
                    destination = ResolveDestination(outputRoot, outputRelative);
                    await StagedStreamExport.WriteGeneratedAsync(destination,
                        (stream, token) => stream.WriteAsync(data, token).AsTask(),
                        StagedStreamPublicationPolicy.Move, overwrite,
                        validateBeforePublish: () =>
                        {
                            _ = ResolveDestination(outputRoot, outputRelative);
                            ThrowIfInputReplacement(read.Entry, normalized, destination);
                        }, cancellationToken: cancellationToken).ConfigureAwait(false);
                    result = new AssetExportResult(path, destination, true, null);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    if (captureFailure is null && StagedStreamExport.GetOutputRetirement(exception) is not null)
                    {
                        throw; // A legacy caller must receive the actual retryable owner, never just its display text.
                    }
                    captureFailure?.Invoke(exception);
                    result = new AssetExportResult(path, destination, false, exception.Message);
                }
                results.Add(result);
                progress?.Report(result);
            }
            return results;
        }, cancellationToken);
    }

    /// <summary>Protects either a containing archive or a loose-file payload from becoming its own output.</summary>
    /// <param name="entry">Metadata from the selected layer or the layer that actually supplied the bytes.</param>
    /// <param name="normalized">The original normalized virtual path, before any output extension change.</param>
    /// <param name="destination">The already resolved output path.</param>
    internal static void ThrowIfInputReplacement(GameFileEntry? entry, string normalized, string destination)
    {
        if (entry is not null && Path.IsPathFullyQualified(entry.Source) &&
            (Path.GetFullPath(entry.Source).Equals(destination, StringComparison.OrdinalIgnoreCase) ||
             Directory.Exists(entry.Source) && Path.GetFullPath(Path.Combine(entry.Source,
                 normalized.Replace('/', Path.DirectorySeparatorChar))).Equals(destination, StringComparison.OrdinalIgnoreCase)))
        {
            throw new IOException("An export cannot replace its original input.");
        }
    }

    /// <summary>Resolves a destination within its root and rejects unsafe host paths and linked components.</summary>
    internal static string ResolveDestination(string root, string relative)
    {
        var destination = root;
        if (Directory.Exists(root) && (File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0)
        {
            throw new IOException("The export root cannot be a filesystem link.");
        }
        foreach (var segment in relative.Split('/'))
        {
            ValidateSegment(segment);
            destination = Path.Combine(destination, segment);
            if ((Directory.Exists(destination) || File.Exists(destination)) &&
                (File.GetAttributes(destination) & FileAttributes.ReparsePoint) != 0)
            {
                throw new IOException("An export cannot follow filesystem links.");
            }
        }
        return destination;
    }

    /// <summary>
    ///     The stem of the file a converted member is written to: its name without the extension, or the whole name when
    ///     that leaves nothing, as for a numbered archive entry. Where an archive repeats a name, the ordinal stands
    ///     after the extension (a clump's <c>name.vag~1</c>) and is kept, so no copy takes another one's file name.
    /// </summary>
    /// <param name="name">The member's file name.</param>
    /// <returns>The stem.</returns>
    internal static string OutputStem(string name)
    {
        var stem = Path.GetFileNameWithoutExtension(name);
        if (stem.Length == 0)
        {
            return name;
        }

        var extension = Path.GetExtension(name);
        var ordinal = extension.LastIndexOf('~');
        return ordinal > 0 && ordinal + 1 < extension.Length &&
               extension.AsSpan(ordinal + 1).IndexOfAnyExceptInRange('0', '9') < 0
            ? stem + extension[ordinal..]
            : stem;
    }

    internal static void ValidateRelativePath(string relative)
    {
        foreach (var segment in relative.Split('/')) ValidateSegment(segment);
    }

    private static void ValidateSegment(string segment)
    {
        var device = segment.Split('.', 2)[0].ToUpperInvariant();
        if (segment.Length == 0 || segment is "." or ".." || segment.Contains(':') ||
            segment.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || segment.EndsWith(' ') || segment.EndsWith('.') ||
            device is "CON" or "AUX" or "NUL" or "PRN" or "CONIN$" or "CONOUT$" ||
            device.Length == 4 && (device.StartsWith("COM", StringComparison.Ordinal) || device.StartsWith("LPT", StringComparison.Ordinal))
                && "123456789¹²³".Contains(device[3]))
            throw new IOException("The asset name cannot be represented safely in the output directory.");
    }
}
