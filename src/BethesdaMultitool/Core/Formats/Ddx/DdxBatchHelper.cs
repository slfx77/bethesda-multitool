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

    /// <summary>
    ///     The <c>.ddx</c> files of one extraction to convert: all but a PlayStation 3 3PZO container whose <c>.dds</c>
    ///     twin (the same path with the extension <c>.dds</c>) is among the same extraction's outputs. Such a pair is
    ///     kept as the archive holds it, in every mode (the New Vegas PS3 archive holds two, <c>pipboyarm01</c> and
    ///     <c>_n</c>, whose <c>.dds</c> is a different, PS3-only picture). An Xbox 360 <c>.ddx</c> with a twin, or a
    ///     file whose mark cannot be read, goes to the converter exactly as before (four bytes are read, nothing more).
    /// </summary>
    /// <param name="ddxPaths">The extracted <c>.ddx</c> files.</param>
    /// <param name="extractedPaths">Every file the same extraction wrote or kept.</param>
    /// <param name="kept">Each <c>.ddx</c> left as it is, with its <c>.dds</c> twin.</param>
    /// <returns>The <c>.ddx</c> files to convert, in their order.</returns>
    internal static string[] WithoutArchiveTwins(string[] ddxPaths, IEnumerable<string> extractedPaths,
        out List<(string Ddx, string Dds)> kept)
    {
        ArgumentNullException.ThrowIfNull(ddxPaths);
        ArgumentNullException.ThrowIfNull(extractedPaths);
        var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var outputs = new HashSet<string>(extractedPaths.Select(Path.GetFullPath), comparer);
        var convert = new List<string>(ddxPaths.Length);
        kept = [];
        foreach (var ddx in ddxPaths)
        {
            var dds = Path.ChangeExtension(ddx, ".dds");
            if (outputs.Contains(Path.GetFullPath(dds)) && IsPs3ContainerFile(ddx))
            {
                kept.Add((ddx, dds));
            }
            else
            {
                convert.Add(ddx);
            }
        }

        return [.. convert];
    }

    /// <summary>Whether the file opens with the 3PZO mark; false when its four bytes cannot be read.</summary>
    private static bool IsPs3ContainerFile(string path)
    {
        try
        {
            return Ps3TextureContainer.IsContainerFile(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or
                                          NotSupportedException)
        {
            return false;
        }
    }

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
            var (texture, rebuilt) = await DecodeAsync(source, token);
            var (spec, specRebuilt) = specular == null ? ((byte[]?)null, false) : await DecodeAsync(specular, token);
            // DDS height and width occupy bytes 12 through 19. A differently sized specular
            // cannot supply per-texel alpha and must be published as a separate texture.
            // A texture rebuilt from a PS3 container is the PC file already: never merged, never paired.
            var combine = !rebuilt && !specRebuilt && texture != null && spec != null &&
                          texture.AsSpan(12, 8).SequenceEqual(spec.AsSpan(12, 8));
            if (texture != null && !rebuilt && source.EndsWith("_n.ddx", StringComparison.OrdinalIgnoreCase))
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

        /// <summary>
        ///     The decoded DDS, and whether it was rebuilt from a PlayStation 3 3PZO container (the one PS3 check of
        ///     this batch: such a file is never handed to DDXConv); null, with the reason reported, when nothing
        ///     decoded.
        /// </summary>
        private async Task<(byte[]? Dds, bool Rebuilt)> DecodeAsync(string source, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!overwrite && File.Exists(Path.ChangeExtension(source, ".dds")))
            {
                Report(source, "SKIP", null);
                return (null, false);
            }
            try
            {
                var input = await File.ReadAllBytesAsync(source, token);
                return Ps3TextureContainer.IsContainer(input)
                    ? (Ps3TextureContainer.Rebuild(input), true)
                    : (DdxConverter.ConvertXbox(input), SkyrimXboxDdx.IsVersionFive(input));
            }
            catch (NotSupportedException ex) { Report(source, "UNSUPPORTED", ex.Message); }
            catch (Exception ex) when (ex is not OperationCanceledException) { Report(source, "FAIL", ex.Message); }
            return (null, false);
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
