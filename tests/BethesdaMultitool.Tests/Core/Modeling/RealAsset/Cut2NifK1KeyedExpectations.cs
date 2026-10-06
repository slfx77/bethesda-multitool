using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>Two exact retained K1 graphs with keyed transforms and explicit source value, identity and clock obligations.</summary>
internal static class Cut2NifK1KeyedExpectations
{
    private const string RelativePath =
        "tests/BethesdaMultitool.Tests/Core/Modeling/Samples/cut2-nif-k1-keyed-expectations.jsonl";
    private const string FileSha256 = "9a53b28852c333db8bdb780fc7e77a815dd52473a64a8e73dfc4c1a252922d20";

    // This is an exact measured set, not permission to classify another source merely by matching its families.
    internal static IReadOnlyDictionary<string, (int Blocks, int Nodes, int LinkedControllers, int DataBlocks, int EulerTracks)> Pins { get; } =
        new Dictionary<string, (int Blocks, int Nodes, int LinkedControllers, int DataBlocks, int EulerTracks)>(StringComparer.Ordinal)
    {
        ["37f615fc0409daa2eced9971cdd870882e08fd743ea2c804cd422bd03641d225"] = (351, 67, 63, 2, 2),
        ["acbbcfdedbe2771975e554e0acef51e40a4d399b26a6ef62d30621106f7b9fc7"] = (154, 26, 18, 18, 13),
    };

    private static readonly Lazy<IReadOnlyDictionary<string, JsonObject>> LazyRecords = new(Load);

    /// <summary>Requires a complete retained independent record; missing migration evidence is a failure, never a skip.</summary>
    public static JsonObject Require(Cut1aCoverFile file)
    {
        Assert.True(Pins.ContainsKey(file.Sha256), "Source is outside the two reviewed keyed-transform pins.");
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
