using System.Text.Json.Nodes;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>The two independently refreshed K1/K2 pins; other K1 fixtures still require a payload refresh.</summary>
internal static class Cut2NifK3MigrationExpectations
{
    /// <summary>The sole K1 scene pin present in the 46-file K3 measurement.</summary>
    public const string BearSha256 = "16cd824550aad91ae0b88e19d9e0945d4c49248b1971f250ed530188cc5df58a";

    /// <summary>The selected, unchanged records from the independently validated K3 collection.</summary>
    public const string RelativePath =
        "tests/BethesdaMultitool.Tests/Core/Modeling/Samples/cut2-nif-k3-migration-expectations.jsonl";

    private static readonly Lazy<IReadOnlyDictionary<string, JsonObject>> LazyRecords = new(Load);

    /// <summary>Requires a measured pin with every source block retained and the K3 payload contract.</summary>
    public static JsonObject Require(Cut1aCoverFile file)
    {
        var found = LazyRecords.Value.TryGetValue(file.Sha256, out var record);
        Assert.SkipUnless(found, $"{file}: no independently refreshed record in {RelativePath}.");
        Assert.Equal(file.Sha256, record!["sha256"]!.GetValue<string>());
        Assert.Equal(file.Size, record["size"]!.GetValue<long>());
        Assert.Equal(file.Key, record["key"]!.GetValue<string>());
        Assert.Equal("cut2", record["probeScope"]!.GetValue<string>());
        Assert.True(record["probePayloads"]!.GetValue<bool>());
        Assert.Equal(1, record["k3OracleVersion"]!.GetValue<int>());
        Assert.Null(record["declined"]);
        Assert.Empty(record["errors"]!.AsArray());
        Assert.Empty(record["unparsedTypes"]!.AsArray());
        Assert.Equal(record["header"]!["blockCount"]!.GetValue<int>(), record["sourceFields"]!.AsObject().Count);
        return record;
    }

    private static IReadOnlyDictionary<string, JsonObject> Load()
    {
        var records = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        if (Cut1aCoverManifest.RepoFile(RelativePath) is not { } path || !File.Exists(path))
        {
            return records;
        }

        foreach (var line in File.ReadLines(path).Where(static line => !string.IsNullOrWhiteSpace(line)))
        {
            var record = JsonNode.Parse(line)!.AsObject();
            var digest = record["sha256"]!.GetValue<string>();
            if (!records.TryAdd(digest, record))
            {
                throw new InvalidDataException($"Duplicate K3 migration expectation SHA-256 {digest}.");
            }
        }

        return records;
    }
}
