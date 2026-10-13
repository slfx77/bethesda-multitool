using System.Text.Json.Nodes;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     The checked-in oracle expectations of cut-2 package K4 (<c>cut2-nif-k4-expectations.jsonl</c>): one JSON object per
///     pinned Skyrim LE file (archive, path, SHA-256, byte length, the corrupt-input refusal its stored bytes predict or
///     null, and one record per placed drawable geometry block), written by
///     <c>TestOutput/cut2-k4-skyrim-le-reader-20261012/scripts/k4_oracle.py</c> from the hand-transcribed BS 83 walkers of
///     <c>k4_census.py</c>: no BMT code and no NifSchema decode. Each geometry record carries its data counts, skin type,
///     the linked shader's stored values, texture-set slots, alpha flags, and the material the rules derive from them
///     (layers as role, slot, authored path and swizzle; omitted slots; base color; specular; emission; depth; culling;
///     vertex colors; the predicted skin and dismember-face typing). Since cut-2 package K4b the materials follow the
///     TESV.exe rules: <c>TestOutput/cut2-k4b-skyrim-shader-semantics-20261012/scripts/k4b_oracle.py</c> re-derives each
///     one from the same stored values (the loaded technique, the 'uncarried' and 'approximated' rows by field, and slot
///     2's soft or rim role included), reading no game file.
/// </summary>
/// <remarks>
///     A missing file or record is an unavailable fixture and skips the theory row with the reason; it is never an early
///     return.
/// </remarks>
internal static class Cut2NifK4Expectations
{
    /// <summary>The expectation file's repository-relative path.</summary>
    public const string RelativePath =
        "tests/BethesdaMultitool.Tests/Core/Modeling/Samples/cut2-nif-k4-expectations.jsonl";

    private static readonly Lazy<IReadOnlyDictionary<string, JsonObject>> LazyRecords = new(Load);

    /// <summary>Every record by entry path (empty when the file is not present).</summary>
    public static IReadOnlyDictionary<string, JsonObject> Records => LazyRecords.Value;

    /// <summary>The record for one pinned entry path, or a skip when there is none.</summary>
    public static JsonObject Require(string path)
    {
        var file = Cut1aCoverManifest.RepoFile(RelativePath);
        Assert.SkipWhen(file is null || !File.Exists(file),
            $"{RelativePath} is not present; run TestOutput/cut2-k4-skyrim-le-reader-20261012/scripts/k4_oracle.py.");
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
