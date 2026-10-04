using System.Text.Json.Nodes;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     The checked-in oracle expectations of the cut-2 camera cover (<c>cut2-nif-camera-expectations.jsonl</c>): one JSON
///     object per manifest file, keyed by the manifest SHA-256, written by
///     <c>tools/scripts/nif_cover_expectations.py --manifest .../cut2-nif-camera-cover-manifest.json --no-fallback</c>
///     from the independent Python probe (<c>tools/scripts/nif_feature_probe.py</c>, default scope, no payloads): the
///     cut-1a record members plus the <c>cameras</c> family (every stored camera field, every occurrence with the
///     engine's world view direction, up and right, every BSFrustumFOVController) and the probe's <c>camera:*</c> tags.
/// </summary>
/// <remarks>
///     A missing file or record, or one the generator marked <c>unresolved</c>, is an unavailable fixture and skips the
///     theory row with the reason; it is never an early return.
/// </remarks>
internal static class Cut2NifCameraExpectations
{
    /// <summary>The expectation file's repository-relative path.</summary>
    public const string RelativePath =
        "tests/BethesdaMultitool.Tests/Core/Modeling/Samples/cut2-nif-camera-expectations.jsonl";

    private static readonly Lazy<IReadOnlyDictionary<string, JsonObject>> LazyRecords = new(Load);

    /// <summary>Every record by SHA-256 (empty when the file is not present).</summary>
    public static IReadOnlyDictionary<string, JsonObject> Records => LazyRecords.Value;

    /// <summary>The record for one manifest file, or a skip when there is none or the generator could not resolve it.</summary>
    public static JsonObject Require(Cut1aCoverFile file)
    {
        var path = Cut1aCoverManifest.RepoFile(RelativePath);
        Assert.SkipWhen(path is null || !File.Exists(path),
            $"{RelativePath} is not present; run tools/scripts/nif_cover_expectations.py to generate it.");
        var found = Records.TryGetValue(file.Sha256, out var record);
        Assert.SkipWhen(!found, $"{file}: no expectation record for SHA-256 {file.Sha256} in {RelativePath}.");
        var unresolved = record!["unresolved"];
        Assert.SkipWhen(unresolved is not null,
            $"{file}: the expectation generator could not resolve the file, so there is nothing to compare against " +
            $"({unresolved}).");
        return record;
    }

    private static IReadOnlyDictionary<string, JsonObject> Load()
    {
        var records = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        if (Cut1aCoverManifest.RepoFile(RelativePath) is not { } path || !File.Exists(path))
        {
            return records;
        }

        foreach (var line in File.ReadLines(path))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            var record = JsonNode.Parse(line)!.AsObject();
            records[record["sha256"]!.GetValue<string>()] = record;
        }

        return records;
    }
}
