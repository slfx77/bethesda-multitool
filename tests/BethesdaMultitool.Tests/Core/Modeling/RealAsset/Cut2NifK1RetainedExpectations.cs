using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>Twenty exact retained K1 pins whose independently measured source has only a typed node graph.</summary>
internal static class Cut2NifK1RetainedExpectations
{
    private const string RelativePath =
        "tests/BethesdaMultitool.Tests/Core/Modeling/Samples/cut2-nif-k1-retained-expectations.jsonl";
    private const string FileSha256 = "39406cb5a4abd6473061df308d8ad734e198c77e1bcede404b45d2aa6247fb21";

    // This is an exact measured set, not permission to classify another source merely by matching its families.
    internal static IReadOnlyDictionary<string, (int Blocks, int Nodes)> Pins { get; } =
        new Dictionary<string, (int Blocks, int Nodes)>(StringComparer.Ordinal)
    {
        ["8adf0df255cc926a01e68fcec51766a789df05a1e7758edd674f23076f65b77f"] = (217, 39),
        ["dcbeea4d94bccea8eae9a4456007b07c4bce600e1f20afe947bc0849dd73e2c0"] = (273, 51),
        ["5aa706a5384049dd4822b3ecb291373f5da6c54ca554f7bf7c914ee875b19702"] = (313, 63),
        ["bdabbfbccd28afa5224c226aef7400e3c81810470df0048fde70b3a9cee22f48"] = (282, 49),
        ["2ab0b0a6aa6cb63253d8d2c2557fc831de138ab162088c736b5c4aebac76d1e7"] = (268, 46),
        ["41c8b569d90b0cdc5d4b74c3c9837f57466ce7377edfff9ed0844b3ea5414cc8"] = (264, 58),
        ["343bfbb82e1450caf821fe42c32741a04353ba1987b135f6c44e6ef51e86236c"] = (292, 55),
        ["210448bc163eeb120639dc9db975c9202b6e1d6b3df56d1ff66f32fcf372f685"] = (369, 90),
        ["82ab7ae8b7bf0159812c6f14e08d4fbff8249f2a5bbfba44c2b72dcdb1360332"] = (359, 62),
        ["b46f45dec5e75808b10f0b2f663d8e03868b695aa60775f1f699a496217f6f9f"] = (334, 80),
        ["600e3482ac9c3cf79f88da67c348d2dcced6311e9b62408b251c781ee7b15fc9"] = (321, 67),
        ["9095d8f13357e0b9d3c5d44ff6d6951869975c90d3471d6ed19d2180af2beb9a"] = (265, 40),
        ["6586543e8149c7db597e017a0bccdbf5c122ef99a417761c041c74540394df10"] = (322, 48),
        ["81b7ebe4c736f709ae92a970b560f6bf35cf2f1b035f5ca91b5fa8c541361656"] = (277, 66),
        ["e2223dded41f72792387f2c42163a5318d5f005b02851bd55de65a00df77d0fc"] = (314, 70),
        ["1569f1b6007cc2e26706710fbec2c4ec74a82a72545e1786614eb455b1f34883"] = (285, 62),
        ["d6ddba8f2d6fc403334c44171918774d85215c28b476752759a37f5f33d5cc27"] = (232, 46),
        ["2b20eb7c173d3b8cf20c22f4952f93f2fdb8769768f9546dd35fde8a9b6f2abc"] = (285, 68),
        ["b45be966ebf2241086d27da0577334bd4ae2ea639e6f1b2c45eb656f71eca705"] = (540, 102),
        ["baae26eea2ff43d9391ca611b059e1b9f5c04432468c4f9703c9d65bd74fad10"] = (285, 67),
    };

    private static readonly Lazy<IReadOnlyDictionary<string, JsonObject>> LazyRecords = new(Load);

    /// <summary>Requires a complete retained independent record; missing migration evidence is a failure, never a skip.</summary>
    public static JsonObject Require(Cut1aCoverFile file)
    {
        Assert.True(Pins.ContainsKey(file.Sha256), "Source is outside the twenty reviewed K1 pins.");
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
