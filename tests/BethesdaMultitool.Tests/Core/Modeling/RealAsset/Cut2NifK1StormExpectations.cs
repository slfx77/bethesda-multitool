using System.Security.Cryptography;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>One independently measured source graph and exactly two original texture resources.</summary>
internal static class Cut2NifK1StormExpectations
{
    public const string Sha256 = "bfd41fdcc70b9435d6893f011fe585b106b170b6b3446d1ddd03295db0966385";
    public const string BasePath = "textures/creatures/stormatronach/texture.dds";
    public const string NormalPath = "textures/creatures/stormatronach/texture_n.dds";
    private const string RecordPath = "tests/BethesdaMultitool.Tests/Core/Modeling/Samples/cut2-nif-k1-storm-expectations.jsonl";
    private const string RecordSha256 = "445568288d8e54dcb4a4879b798235f3c7449b88b7930bb43ad8fe219055a33d";
    private const string ArchivePath = "Builds/The Elder Scrolls IV - Oblivion (2022-6-18, Steam - Final)/Data/Oblivion - Textures - Compressed.bsa";

    // These are independent selected-entry measurements, not hashes or identities copied from ModelDocument output.
    internal static readonly (string Path, int Size, string Sha256)[] Textures =
    [
        (BasePath, 699192, "acea11197c77f15c5e85cb278dce6d0e630546e3e342639091c9b58aad946dc2"),
        (NormalPath, 1398256, "b8a00db89ba36440e8370bed590cebe79022c6013c6744ff5a658a5ba93f62d9")
    ];

    /// <summary>Requires the exact complete independent source record before making source-derived decisions.</summary>
    public static JsonObject Require(Cut1aCoverFile file)
    {
        Assert.Equal(Sha256, file.Sha256);
        var path = Cut1aCoverManifest.RepoFile(RecordPath)
            ?? throw new InvalidDataException("The pinned stormatronach source record is missing.");
        var bytes = File.ReadAllBytes(path);
        Assert.Equal(RecordSha256, Convert.ToHexStringLower(SHA256.HashData(bytes)));
        var record = JsonNode.Parse(bytes)!.AsObject();
        Assert.Equal(file.Entry, record["entry"]!.GetValue<string>());
        Assert.Equal(file.Size, record["size"]!.GetValue<long>());
        Assert.Equal(file.Key, record["key"]!.GetValue<string>());
        Assert.Equal(Sha256, record["sha256"]!.GetValue<string>());
        Assert.Equal("cut2", record["probeScope"]!.GetValue<string>());
        Assert.True(record["probePayloads"]!.GetValue<bool>());
        Assert.Equal(1, record["k3OracleVersion"]!.GetValue<int>());
        Assert.Null(record["declined"]);
        Assert.Empty(record["errors"]!.AsArray());
        Assert.Empty(record["unparsedTypes"]!.AsArray());
        Assert.Equal(757, record["sourceFields"]!.AsObject().Count);
        return record;
    }

    /// <summary>Reads only the two pinned entries of the measured archive, with no folder, DLC or edition fallback.</summary>
    public static async Task<ModelReadResult> ReadAsync(byte[] bytes, Cut1aCoverFile file)
    {
        var archivePath = RealAssetPaths.SampleFile(ArchivePath);
        Assert.SkipWhen(archivePath is null, RealAssetPaths.SkipMessage("the measured Oblivion texture archive"));
        var memory = new InMemoryAssetSource("memory");
        using (var archive = GameFileSystem.OpenArchive(archivePath!))
        {
            foreach (var texture in Textures)
            {
                var read = archive.TryReadAllBytesBounded(texture.Path, 2 * 1024 * 1024);
                Assert.NotNull(read);
                Assert.Equal(texture.Size, read!.Data.Length);
                Assert.Equal(texture.Sha256, Convert.ToHexStringLower(SHA256.HashData(read.Data)));
                memory.Add(texture.Path, read.Data);
            }
        }
        var item = new ModelSourceItem(memory, memory.Add(file.DataRelativePath, bytes));
        using var input = new MemoryStream(bytes, false);
        await using var cache = new NifModelReadCache(4 * 1024 * 1024);
        var context = new ModelReadContext(item, input, cache, ModelNativeDetail.Full);
        return new NifModelReader().Read(item, context, TestContext.Current.CancellationToken);
    }
}
