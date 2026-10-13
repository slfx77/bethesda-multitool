using System.Text.Json.Nodes;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     The checked-in oracle expectations of cut-2 package K7 (<c>cut2-nif-k7-expectations.jsonl</c>): one JSON object
///     per pinned Fallout 76 file (archive, path, SHA-256, byte length, the corrupt-input refusal its stored bytes
///     predict or null, the NativeOnly shapes by reason, and one record per typed shape), written by
///     <c>TestOutput/cut2-k7-fallout76-reader-20261012/scratch/k7_oracle.py records</c> from K7's own BA2 reader,
///     nif.xml interpreter, hand-transcribed BSVertexData unpacking and BGSM/BGEM walker: no BMT code and no NifSchema
///     decode. Each shape record carries its counts, the first vertex's decoded position, normal, UV and color, the
///     skin facts (whether a skin is typed, its bone count and the first vertex's lanes) and the material expectation:
///     the material file the shader's Name names and the archive holding it (when it exists and its kind matches), the
///     base texture, the opacity, whether the normal map binds and whether culling is off.
/// </summary>
/// <remarks>
///     A missing file or record is an unavailable fixture and skips the theory row with the reason; it is never an
///     early return.
/// </remarks>
internal static class Cut2NifK7Expectations
{
    /// <summary>The expectation file's repository-relative path.</summary>
    public const string RelativePath =
        "tests/BethesdaMultitool.Tests/Core/Modeling/Samples/cut2-nif-k7-expectations.jsonl";

    private static readonly Lazy<IReadOnlyDictionary<string, JsonObject>> LazyRecords = new(Load);

    /// <summary>Every record by entry path (empty when the file is not present).</summary>
    public static IReadOnlyDictionary<string, JsonObject> Records => LazyRecords.Value;

    /// <summary>The record for one pinned entry path, or a skip when there is none.</summary>
    public static JsonObject Require(string path)
    {
        var file = Cut1aCoverManifest.RepoFile(RelativePath);
        Assert.SkipWhen(file is null || !File.Exists(file),
            $"{RelativePath} is not present; run TestOutput/cut2-k7-fallout76-reader-20261012/scratch/k7_oracle.py.");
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
