using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>Six exact retained K1 graphs with unkeyed transform interpolators and explicit component/clock obligations.</summary>
internal static class Cut2NifK1ConstantExpectations
{
    private const string RelativePath =
        "tests/BethesdaMultitool.Tests/Core/Modeling/Samples/cut2-nif-k1-constant-expectations.jsonl";
    private const string FileSha256 = "5ac51b7845a221675c97f3c01a181be8fb3c7f82348b7d60645c352882ac97cb";

    // This is an exact measured set, not permission to classify another source merely by matching its families.
    internal static IReadOnlyDictionary<string, (int Blocks, int Nodes, int LinkedControllers, uint StopBits)> Pins { get; } =
        new Dictionary<string, (int Blocks, int Nodes, int LinkedControllers, uint StopBits)>(StringComparer.Ordinal)
    {
        ["43de349062d2f57b1e581353f1907f8f70bcd3c92b4fe3bd049989b93572d435"] = (370, 71, 68, 1096460971U),
        ["f7c889f6a0c42b493c312fbd8dc0e0e84d74a6710647190dae15f9408783d92c"] = (426, 80, 77, 1096460971U),
        ["287c2c3a3ba544c583c00cecec035ffdfff38d9f3ea0a2ad3a8938b74f4e639c"] = (314, 58, 56, 1092196762U),
        ["71228ee04643294d0124128271048ec437e74be8fe68a007d51f2234b60e1485"] = (354, 75, 53, 1087583028U),
        ["b7ab61beef19435deeede29caf2a100419850d3a4e6ef5304ecdff87bfd597eb"] = (396, 88, 47, 1087722838U),
        ["73caa872746742e8ce747e4d4a4f67377be161dff0aa8feb17e5841d3efb0aed"] = (346, 69, 54, 1077936128U),
    };

    private static readonly Lazy<IReadOnlyDictionary<string, JsonObject>> LazyRecords = new(Load);

    /// <summary>Requires a complete retained independent record; missing migration evidence is a failure, never a skip.</summary>
    public static JsonObject Require(Cut1aCoverFile file)
    {
        Assert.True(Pins.ContainsKey(file.Sha256), "Source is outside the six reviewed constant-interpolator pins.");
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
