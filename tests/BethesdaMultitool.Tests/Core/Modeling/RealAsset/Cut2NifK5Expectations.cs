using System.Text.Json.Nodes;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     The checked-in oracle expectations of cut-2 package K5 (<c>cut2-nif-k5-expectations.jsonl</c>): one JSON object per
///     pinned Skyrim SE file (archive, path, SHA-256, byte length, the corrupt-input refusal its stored bytes predict or
///     null, and one record per placed drawable shape), written by
///     <c>TestOutput/cut2-k5-skyrim-se-reader-20261012/scratch/k5_oracle.py records</c> from the hand-transcribed BS 100
///     walkers of <c>k5_common.py</c>: no BMT code and no NifSchema decode. Each shape record carries its source (the shape,
///     its NiSkinPartition, or a BSDynamicTriShape's Vertices), counts, the first vertex's decoded position, normal, UV and
///     color, the skin facts, the linked shader's stored values and texture-set slots, and the material K4b's TESV.exe
///     derivation (<c>TestOutput/cut2-k4b-skyrim-shader-semantics-20261012/scripts/k4b_materials.py</c>) gives those stored
///     values, which K5 applies to Skyrim SE as Assumed.
/// </summary>
/// <remarks>
///     A missing file or record is an unavailable fixture and skips the theory row with the reason; it is never an early
///     return.
/// </remarks>
internal static class Cut2NifK5Expectations
{
    /// <summary>The expectation file's repository-relative path.</summary>
    public const string RelativePath =
        "tests/BethesdaMultitool.Tests/Core/Modeling/Samples/cut2-nif-k5-expectations.jsonl";

    private static readonly Lazy<IReadOnlyDictionary<string, JsonObject>> LazyRecords = new(Load);

    /// <summary>Every record by entry path (empty when the file is not present).</summary>
    public static IReadOnlyDictionary<string, JsonObject> Records => LazyRecords.Value;

    /// <summary>The record for one pinned entry path, or a skip when there is none.</summary>
    public static JsonObject Require(string path)
    {
        var file = Cut1aCoverManifest.RepoFile(RelativePath);
        Assert.SkipWhen(file is null || !File.Exists(file),
            $"{RelativePath} is not present; run TestOutput/cut2-k5-skyrim-se-reader-20261012/scratch/k5_oracle.py.");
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
