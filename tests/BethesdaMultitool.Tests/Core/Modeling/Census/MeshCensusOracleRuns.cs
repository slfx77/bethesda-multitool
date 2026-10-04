using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Census;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Census;

/// <summary>
///     Runs <see cref="MeshCensusOperation" /> on verified fixture bytes for the Bucket-B oracle tests (plan section 8):
///     the bytes are one explicitly named entry of an in-memory source at their manifest path, probed through every
///     registered reader and read under an ample memory gate with the read context the oracle row implies (the console
///     platform of a big-endian NIF, a pinned skeleton and its resolver for a <c>.kf</c>).
/// </summary>
internal static class MeshCensusOracleRuns
{
    /// <summary>Censuses one fixture.</summary>
    /// <param name="bytes">The verified bytes.</param>
    /// <param name="path">The source-relative path the bytes live at (their manifest path).</param>
    /// <param name="platform">The console platform (<c>x360</c> or <c>ps3</c>) of a big-endian NIF, or null.</param>
    /// <param name="resolver">The companion resolver, or null for Shared's default.</param>
    /// <param name="skeleton">The <c>bmt.skeleton</c> option a <c>.kf</c> binds to, or null to walk up.</param>
    /// <returns>The census row.</returns>
    public static async Task<MeshCensusRecord> CensusAsync(byte[] bytes, string path, string? platform = null,
        ModelCompanionResolver? resolver = null, string? skeleton = null)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(path);
        await using var source = new InMemoryAssetSource("census-oracle");
        var item = ModelInputItem.ContainerEntry(new ModelSourceItem(source, source.Add(path, bytes)),
            Path.Combine(Path.GetTempPath(), "census-oracle.bsa"), explicitlyNamed: true);
        var operation = new MeshCensusOperation(BethesdaModelWorkflow.CreateReaders(),
            new ModelMemoryGate(() => new ModelMemorySample(64L * 1024 * 1024 * 1024)),
            BethesdaModelWorkflow.CreateAppOptions(null, platform: platform, skeleton: skeleton), resolver, platform);
        return await operation.ExecuteAsync(item, 0, TestContext.Current.CancellationToken);
    }

    /// <summary>The console platform an expectation records for a big-endian file (<c>x360</c>/<c>ps3</c>), else null.</summary>
    /// <param name="platform">The expectation's <c>platform</c> text.</param>
    /// <returns>The census platform.</returns>
    public static string? ConsolePlatform(string? platform)
    {
        return platform is "x360" or "ps3" ? platform : null;
    }

    /// <summary>Writes the per-reader comparison counts to the test output.</summary>
    /// <param name="label">The row label.</param>
    /// <param name="comparison">The comparison.</param>
    public static void Report(string label, MeshCensusTagComparison comparison)
    {
        ArgumentNullException.ThrowIfNull(comparison);
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{label}: compared {comparison.Compared}, skipped absent {comparison.SkippedAbsent}, " +
            $"skipped undecidable {comparison.SkippedUndecidable}");
    }
}
