using System.Text.Json.Nodes;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     The checked-in oracle expectations of cut-2 slice K2 (<c>cut2-nif-k2-expectations.jsonl</c>): one JSON object per
///     file of <see cref="Cut2NifK2CoverManifest" />, keyed by the manifest SHA-256, written by
///     <c>tools/scripts/nif_cover_expectations.py --manifest .../cut2-nif-k2-cover-manifest.json --scope cut2
///     --payloads --no-fallback</c> from the independent Python probe (<c>tools/scripts/nif_feature_probe.py</c> at its scope
///     <c>cut2</c>, whose LEGACY SCENE GRAPHS walk is transcribed by hand from nif.xml at 20.0.0.4): the cut-1a record
///     members (the header block table, the decline reason, the per-family field facts, <c>avObjects</c> among them) plus
///     the two families written only at scope <c>cut2</c>, <c>nodeGraph</c> with <c>footerRoots</c> (every parsed
///     NiAVObject's type, inline name, stored flags, translation, nine rotation floats, scale, references and children)
///     and <c>sequences</c> (every NiControllerSequence with its palette-resolved controlled blocks and text keys).
/// </summary>
/// <remarks>
///     A missing file or record, or one the generator marked <c>unresolved</c>, is an unavailable fixture and skips the
///     theory row with the reason; it is never an early return. A record generated at another scope fails loudly: its
///     walk is not the one this oracle compares against.
/// </remarks>
internal static class Cut2NifK2Expectations
{
    /// <summary>The expectation file's repository-relative path.</summary>
    public const string RelativePath =
        "tests/BethesdaMultitool.Tests/Core/Modeling/Samples/cut2-nif-k2-expectations.jsonl";

    /// <summary>The probe scope every record must have been generated at.</summary>
    public const string Scope = "cut2";

    private static readonly Lazy<IReadOnlyDictionary<string, JsonObject>> LazyRecords = new(Load);

    /// <summary>Every record by SHA-256 (empty when the file is not present).</summary>
    public static IReadOnlyDictionary<string, JsonObject> Records => LazyRecords.Value;

    /// <summary>
    ///     The record for one manifest file, or a skip when there is none or the generator could not resolve it; a record
    ///     generated at a scope other than <see cref="Scope" /> fails the calling test.
    /// </summary>
    public static JsonObject Require(Cut1aCoverFile file)
    {
        var path = Cut1aCoverManifest.RepoFile(RelativePath);
        Assert.SkipWhen(path is null || !File.Exists(path),
            $"{RelativePath} is not present; run tools/scripts/nif_cover_expectations.py --scope {Scope} to generate it.");
        var found = Records.TryGetValue(file.Sha256, out var record);
        Assert.SkipWhen(!found, $"{file}: no expectation record for SHA-256 {file.Sha256} in {RelativePath}.");
        var unresolved = record!["unresolved"];
        Assert.SkipWhen(unresolved is not null,
            $"{file}: the expectation generator could not resolve the file, so there is nothing to compare against " +
            $"({unresolved}).");
        var scope = record["probeScope"]?.GetValue<string>();
        Assert.True(string.Equals(scope, Scope, StringComparison.Ordinal),
            $"{file}: the record was generated at probe scope '{scope ?? "cut1a"}'; the K2 oracle needs --scope {Scope}.");
        Assert.True(record["probePayloads"]?.GetValue<bool>() == true,
            $"{file}: K2 field comparisons require --payloads.");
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
            var digest = record["sha256"]!.GetValue<string>();
            if (!records.TryAdd(digest, record))
            {
                throw new InvalidDataException($"Duplicate K2 expectation SHA-256 {digest}.");
            }
        }

        return records;
    }
}
