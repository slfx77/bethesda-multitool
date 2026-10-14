using System.Text.Json.Nodes;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     The checked-in oracle expectations of cut-2 package K10 (<c>cut2-nif-k10-expectations.jsonl</c>): one JSON
///     object per pinned Starfield file (archive, path, SHA-256, BS version, the refusal its key predicts or none, the
///     number of placeholder materials and skins, the placed weak-reference facts, the NiAlphaProperty count, and one
///     record per placed BSGeometry), written by
///     <c>TestOutput/cut2-k10-starfield-nif-reader-20261013/scratch/k10_oracle.py pins</c> and
///     <c>k10_expectations.py</c> from K10's own BA2 reader, nif.xml interpreter and <c>.mesh</c> walker: no BMT code
///     and no NifSchema decode. Each geometry record names its block, the slot-0 <c>.mesh</c> and the archive holding
///     it, the shader block and its Name (null when the Name holds no text), whether an alpha property and a skin are
///     linked, the mesh's vertex and index counts, its first vertex (position, normal, UV0, tangent W) and the
///     attribute streams the <c>.mesh</c> reader keeps.
/// </summary>
/// <remarks>
///     A missing file or record is an unavailable fixture and skips the theory row with the reason; it is never an
///     early return.
/// </remarks>
internal static class Cut2NifK10Expectations
{
    /// <summary>The expectation file's repository-relative path.</summary>
    public const string RelativePath =
        "tests/BethesdaMultitool.Tests/Core/Modeling/Samples/cut2-nif-k10-expectations.jsonl";

    private static readonly Lazy<IReadOnlyDictionary<string, JsonObject>> LazyRecords = new(Load);

    /// <summary>Every record by entry path (empty when the file is not present).</summary>
    public static IReadOnlyDictionary<string, JsonObject> Records => LazyRecords.Value;

    /// <summary>The record for one pinned entry path, or a skip when there is none.</summary>
    public static JsonObject Require(string path)
    {
        var file = Cut1aCoverManifest.RepoFile(RelativePath);
        Assert.SkipWhen(file is null || !File.Exists(file),
            $"{RelativePath} is not present; run TestOutput/cut2-k10-starfield-nif-reader-20261013/scratch/k10_oracle.py.");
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
