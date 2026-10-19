using BethesdaMultitool.Core.Formats;
using BethesdaMultitool.Core.Formats.Xma;

namespace BethesdaMultitool.Core.Repack.Processors;

/// <summary>
///     Processor for Music folder - converts XMA files to MP3.
/// </summary>
public sealed class MusicProcessor : IRepackProcessor
{
    private readonly Func<bool> _isAvailable;
    private readonly Func<byte[], CancellationToken, Task<ConversionResult>> _convert;

    public MusicProcessor()
        : this(static () => XmaMp3Converter.IsAvailable,
            static (data, token) => XmaMp3Converter.ConvertAsync(data, cancellationToken: token))
    {
    }

    internal MusicProcessor(Func<bool> isAvailable,
        Func<byte[], CancellationToken, Task<ConversionResult>> convert)
    {
        ArgumentNullException.ThrowIfNull(isAvailable);
        ArgumentNullException.ThrowIfNull(convert);
        _isAvailable = isAvailable;
        _convert = convert;
    }

    public string Name => "Music";

    public async Task<int> ProcessAsync(
        RepackerOptions options,
        IProgress<RepackerProgress> progress,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxConcurrentAudioConversions);
        var sourceMusicDir = Path.Combine(options.SourceFolder, "Data", "Music");
        var outputMusicDir = Path.Combine(options.OutputFolder, "Data", "Music");

        if (!Directory.Exists(sourceMusicDir))
        {
            progress.Report(new RepackerProgress
            {
                Phase = RepackPhase.Music,
                Message = "Music folder not found, skipping",
                IsComplete = true,
                Success = true
            });
            return 0;
        }

        // Find all XMA files
        var xmaFiles = Directory.GetFiles(sourceMusicDir, "*.xma", SearchOption.AllDirectories);

        if (xmaFiles.Length == 0)
        {
            progress.Report(new RepackerProgress
            {
                Phase = RepackPhase.Music,
                Message = "No XMA files found",
                IsComplete = true,
                Success = true
            });
            return 0;
        }

        if (!_isAvailable())
        {
            progress.Report(new RepackerProgress
            {
                Phase = RepackPhase.Music,
                Message = "FFmpeg not available - cannot convert music files",
                IsComplete = true,
                Success = false,
                Error = "FFmpeg is required for music conversion"
            });
            return 0;
        }

        Directory.CreateDirectory(outputMusicDir);

        var processed = 0;
        var failed = 0;

        // The framework owns the complete worker set and drains every started body before
        // returning, including cancellation during admission or a failed sibling conversion.
        await Parallel.ForEachAsync(xmaFiles, new ParallelOptions
        {
            MaxDegreeOfParallelism = options.MaxConcurrentAudioConversions,
            CancellationToken = cancellationToken
        }, async (sourceFile, workerToken) =>
        {
            var relativePath = Path.GetRelativePath(sourceMusicDir, sourceFile);
            var destFile = Path.Combine(outputMusicDir, Path.ChangeExtension(relativePath, ".mp3"));
            progress.Report(new RepackerProgress
            {
                Phase = RepackPhase.Music,
                CurrentItem = relativePath,
                ItemsProcessed = Volatile.Read(ref processed),
                TotalItems = xmaFiles.Length,
                Message = $"Converting {relativePath}"
            });
            var destDir = Path.GetDirectoryName(destFile);
            if (destDir != null)
            {
                Directory.CreateDirectory(destDir);
            }
            var xmaData = await File.ReadAllBytesAsync(sourceFile, workerToken);
            var result = await _convert(xmaData, workerToken);
            workerToken.ThrowIfCancellationRequested();
            if (result.Success && result.OutputData != null)
            {
                await File.WriteAllBytesAsync(destFile, result.OutputData, workerToken);
                Interlocked.Increment(ref processed);
            }
            else
            {
                Interlocked.Increment(ref failed);
            }
        });

        progress.Report(new RepackerProgress
        {
            Phase = RepackPhase.Music,
            ItemsProcessed = processed,
            TotalItems = xmaFiles.Length,
            Message = failed > 0
                ? $"Converted {processed} music files ({failed} failed)"
                : $"Converted {processed} music files",
            IsComplete = true,
            Success = failed == 0
        });

        return processed;
    }
}
