using BethesdaMultitool.Core.Orchestration;
using DDXConv;
using Slfx77.Multitool.Core.Operations;

namespace BethesdaMultitool.Core.Formats.Ddx;

/// <summary>Publishes PC textures for DDX files written by the current archive extraction.</summary>
internal static class DdxBatchHelper
{
    /// <summary>
    /// Converts each selected source beside its original. A compatible normal and specular map
    /// share one published DDS. A failure in one pair leaves other textures available for conversion.
    /// </summary>
    internal static async Task<BatchConversionResult> ConvertExtractedAsync(IReadOnlyList<string> inputPaths,
        bool overwrite, DdxConverter.BatchProgressCallback? progressCallback = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var inputs = inputPaths.Select(Path.GetFullPath).Distinct(comparer).ToArray();
        var batch = new ArchiveBatch(overwrite, progressCallback, inputs.Length);
        var selected = new List<string>(inputs.Length);
        foreach (var group in inputs.GroupBy(path => Path.ChangeExtension(path, ".dds"), comparer))
        {
            if (group.Count() == 1 && IsDdx(group.First()))
            {
                selected.Add(group.First());
                continue;
            }
            foreach (var source in group)
            {
                batch.Report(source, "FAIL", "Expected one DDX source for this destination.");
            }
        }

        var pairs = PairTextures(selected, comparer);
        await ParallelWork.ForEachAsync("ddx-archive-convert", pairs, ConcurrencyPolicy.HalfCoresClamped(1, 4),
            (pair, token) => batch.ConvertAsync(pair.Source, pair.Specular, token), cancellationToken: cancellationToken);
        return batch.Result;
    }

    internal static bool IsDdx(string path) =>
        string.Equals(Path.GetExtension(path), ".ddx", StringComparison.OrdinalIgnoreCase);

    // Suffixes are engine labels. Keep the spelling of the actual host paths for I/O.
    private static IEnumerable<(string Source, string? Specular)> PairTextures(
        List<string> selected, StringComparer comparer)
    {
        static bool Normal(string path) => path.EndsWith("_n.ddx", StringComparison.OrdinalIgnoreCase);
        static bool Specular(string path) => path.EndsWith("_s.ddx", StringComparison.OrdinalIgnoreCase);
        foreach (var family in selected.GroupBy(path => Normal(path) || Specular(path) ? path[..^6] : null, comparer))
        {
            if (family.Key != null && family.Count() == 2 &&
                family.FirstOrDefault(Normal) is { } normal && family.FirstOrDefault(Specular) is { } specular)
            {
                yield return (normal, specular);
                continue;
            }
            foreach (var source in family) { yield return (source, null); }
        }
    }

    private sealed class ArchiveBatch(bool overwrite, DdxConverter.BatchProgressCallback? progress, int total)
    {
        internal BatchConversionResult Result { get; } = new() { TotalFiles = total };

        internal async ValueTask ConvertAsync(string source, string? specular, CancellationToken token)
        {
            var texture = await DecodeAsync(source, token);
            var spec = specular == null ? null : await DecodeAsync(specular, token);
            // DDS height and width occupy bytes 12 through 19. A differently sized specular
            // cannot supply per-texel alpha and must be published as a separate texture.
            var combine = texture != null && spec != null && texture.AsSpan(12, 8).SequenceEqual(spec.AsSpan(12, 8));
            if (texture != null && source.EndsWith("_n.ddx", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    texture = DdsPostProcessor.MergeNormalSpecularMapsFromMemory(texture, combine ? spec : null);
                }
                catch (Exception ex)
                {
                    Report(source, "FAIL", ex.Message);
                    texture = null;
                    combine = false;
                }
            }
            if (texture != null)
            {
                var published = await PublishAsync(source, texture, token);
                if (combine)
                {
                    if (published) { Retire(specular!); }
                    else { Report(specular!, "FAIL", "The combined normal map could not be published."); }
                }
            }
            if (!combine && spec != null) { await PublishAsync(specular!, spec, token); }
        }

        private async Task<byte[]?> DecodeAsync(string source, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!overwrite && File.Exists(Path.ChangeExtension(source, ".dds")))
            {
                Report(source, "SKIP", null);
                return null;
            }
            try
            {
                var input = await File.ReadAllBytesAsync(source, token);
                return new DdxParser(false).ConvertDdxToDds(input);
            }
            catch (NotSupportedException ex) { Report(source, "UNSUPPORTED", ex.Message); }
            catch (Exception ex) when (ex is not OperationCanceledException) { Report(source, "FAIL", ex.Message); }
            return null;
        }

        private async Task<bool> PublishAsync(string source, byte[] bytes, CancellationToken token)
        {
            var destination = Path.ChangeExtension(source, ".dds");
            try
            {
                await StagedStreamExport.WriteGeneratedAsync(destination,
                    (stream, ct) => stream.WriteAsync(bytes, ct).AsTask(), overwrite: overwrite, cancellationToken: token);
            }
            catch (IOException) when (!overwrite && File.Exists(destination))
            {
                Report(source, "SKIP", null);
                return false;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Report(source, "FAIL", ex.Message);
                return false;
            }
            Retire(source);
            return true;
        }

        private void Retire(string source)
        {
            try { File.Delete(source); }
            catch (Exception ex)
            {
                Report(source, "FAIL", $"DDS saved. Could not remove DDX: {ex.Message}");
                return;
            }
            Report(source, "OK", null);
        }

        internal void Report(string source, string status, string? error)
        {
            lock (Result)
            {
                switch (status)
                {
                    case "OK": Result.Converted++; break;
                    case "UNSUPPORTED": Result.Unsupported++; break;
                    case "FAIL": Result.Failed++; break;
                }
                if (error != null) { Result.Errors.Add($"{source}: {error}"); }
            }
            progress?.Invoke(source, status, error);
        }
    }
}
