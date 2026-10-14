using System.Text.Json.Nodes;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     The checked-in oracle expectations of cut-2 package K9 (<c>cut2-nif-k9-expectations.jsonl</c>): one JSON object per
///     pinned Oblivion 10.x file (archive, path, key, SHA-256, byte length, block count, the decline it predicts (<c>kf</c>
///     or <c>bound:</c> and the first type outside the key's bound) or the corrupt-input refusal, or null, the placed
///     billboard modes, the blocks the K9 animation rule keeps native, the words before the blocks that are not 0, the
///     placed shapes with no drawable triangle or not placed, and one record per typed shape), written by
///     <c>TestOutput/cut2-k9-oblivion-10x-reader-20261013/scratch/k9_oracle.py records</c> from K9's own Oblivion BSA reader
///     and nif.xml 10.x interpreter: no BMT code and no NifSchema decode. Each shape record carries its type, data block,
///     counts, the first vertex's stored position, normal, UV and color, the skin facts (typed or not, the bone count, the
///     NiSkinInstance's and NiSkinData's Skin Partition links, the stride and the first vertex's joints and weights), the
///     morph targets and the base texture: the authored name, the archive path it resolves to and the archive holding it,
///     and its clamp and filter modes.
/// </summary>
/// <remarks>
///     A missing file or record is an unavailable fixture and skips the theory row with the reason; it is never an
///     early return.
/// </remarks>
internal static class Cut2NifK9Expectations
{
    /// <summary>The expectation file's repository-relative path.</summary>
    public const string RelativePath =
        "tests/BethesdaMultitool.Tests/Core/Modeling/Samples/cut2-nif-k9-expectations.jsonl";

    private static readonly Lazy<IReadOnlyDictionary<string, JsonObject>> LazyRecords = new(Load);

    /// <summary>Every record by entry path (empty when the file is not present).</summary>
    public static IReadOnlyDictionary<string, JsonObject> Records => LazyRecords.Value;

    /// <summary>The record for one pinned entry path, or a skip when there is none.</summary>
    public static JsonObject Require(string path)
    {
        var file = Cut1aCoverManifest.RepoFile(RelativePath);
        Assert.SkipWhen(file is null || !File.Exists(file),
            $"{RelativePath} is not present; run TestOutput/cut2-k9-oblivion-10x-reader-20261013/scratch/k9_oracle.py.");
        var found = Records.TryGetValue(path, out var record);
        Assert.SkipWhen(!found, $"{path}: no expectation record in {RelativePath}.");
        return record!;
    }

    private static Dictionary<string, JsonObject> Load()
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
            records[record["path"]!.GetValue<string>()] = record;
        }

        return records;
    }
}
