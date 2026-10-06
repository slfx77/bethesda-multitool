using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>Exact retained source records for Mehrunesdagon and collisionboxstatic.</summary>
internal static class Cut2NifK1SimpleExpectations
{
    private const string RelativePath =
        "tests/BethesdaMultitool.Tests/Core/Modeling/Samples/cut2-nif-k1-simple-expectations.jsonl";
    private const string FileSha256 = "0c4e3e3e7e4a52399e6518c16c0a68811d6b90ce1a63dda6cb608ee54902edb8";

    // This is an exact measured set, not permission to classify another source merely by matching its families.
    internal static IReadOnlyDictionary<string, (int Blocks, int Nodes, int LinkedControllers, uint StopBits)> Pins { get; } =
        new Dictionary<string, (int Blocks, int Nodes, int LinkedControllers, uint StopBits)>(StringComparer.Ordinal)
    {
        ["4b48a44626279f66ccb72565dc7fef8d36ebd1c3bc384cb8d76257d062b736c7"] = (486, 106, 55, 1073741824U),
        ["c2cf45ddec22991fa627bd84b9a3da0b44ddb05ea03c8fdc50f97af80d5fc39d"] = (13, 4, 0, 0U),
    };

    public const string ParticleSha256 = "4b48a44626279f66ccb72565dc7fef8d36ebd1c3bc384cb8d76257d062b736c7";
    public const string CollisionSha256 = "c2cf45ddec22991fa627bd84b9a3da0b44ddb05ea03c8fdc50f97af80d5fc39d";

    private static readonly Lazy<IReadOnlyDictionary<string, JsonObject>> LazyRecords = new(Load);

    /// <summary>Requires a complete retained independent record; missing migration evidence is a failure, never a skip.</summary>
    public static JsonObject Require(Cut1aCoverFile file)
    {
        Assert.True(Pins.ContainsKey(file.Sha256), "Source is outside the two reviewed simple-migration pins.");
        Assert.True(LazyRecords.Value.TryGetValue(file.Sha256, out var record), "Pinned K1 evidence is missing.");
        Assert.Equal(file.Entry, record!["entry"]!.GetValue<string>());
        Assert.Equal(file.Size, record["size"]!.GetValue<long>());
        Assert.Equal(file.Key, record["key"]!.GetValue<string>());
        Assert.Equal("cut2", record["probeScope"]!.GetValue<string>());
        Assert.True(record["probePayloads"]!.GetValue<bool>());
        Assert.Equal(1, record["k3OracleVersion"]!.GetValue<int>());
        Assert.Null(record["declined"]);
        Assert.Empty(record["errors"]!.AsArray());
        Assert.Empty(record["unparsedTypes"]!.AsArray());
        Assert.Equal(Pins[file.Sha256].Blocks, record["sourceFields"]!.AsObject().Count);
        return record;
    }

    private static IReadOnlyDictionary<string, JsonObject> Load()
    {
        var path = Cut1aCoverManifest.RepoFile(RelativePath)
            ?? throw new InvalidDataException("The retained K1 expectation file is missing.");
        using var stream = File.OpenRead(path);
        if (Convert.ToHexStringLower(SHA256.HashData(stream)) != FileSha256)
        {
            throw new InvalidDataException("The retained K1 expectation bytes differ from the reviewed collection.");
        }

        var records = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        foreach (var line in File.ReadLines(path))
        {
            var record = JsonNode.Parse(line)!.AsObject();
            var sha256 = record["sha256"]!.GetValue<string>();
            if (!Pins.ContainsKey(sha256) || !records.TryAdd(sha256, record))
            {
                throw new InvalidDataException("Unexpected or repeated retained K1 source identity.");
            }
        }

        if (records.Count != Pins.Count)
        {
            throw new InvalidDataException("The retained K1 set is incomplete.");
        }

        return records;
    }
}
