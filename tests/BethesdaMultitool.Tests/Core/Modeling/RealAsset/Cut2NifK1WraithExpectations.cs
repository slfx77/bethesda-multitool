using System.Security.Cryptography;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>One independently measured source graph and exactly two original texture resources.</summary>
internal static class Cut2NifK1WraithExpectations
{
    public const string Sha256 = "3c0715ce518f4fb82a1c4d6b3d16d30540d9c2f5213e3a03ec019b5480107a3d";
    public const string BasePath = "textures/creatures/wraith/wraith.dds";
    public const string NormalPath = "textures/creatures/wraith/wraith_n.dds";
    private const string RecordPath = "tests/BethesdaMultitool.Tests/Core/Modeling/Samples/cut2-nif-k1-wraith-expectations.jsonl";
    private const string RecordSha256 = "6530e262c2cbd5de9f19e14b27729c7aa5aebecafd36da6950fa70b46f09af92";
    private const string ArchivePath = "Builds/The Elder Scrolls IV - Oblivion (2022-6-18, Steam - Final)/Data/Oblivion - Textures - Compressed.bsa";

    // These are independent selected-entry measurements, not hashes or identities copied from ModelDocument output.
    internal static readonly (string Path, int Size, string Sha256)[] Textures =
    [
        (BasePath, 1398256, "700bd546c52270c7b4ff78fcf35436b469eb8ebfdd03fae91b7501933fedb116"),
        (NormalPath, 1398256, "a4b0888cb8b6e629c80d8481acdd81b8ffd0cfa4ef599d8bc1a731e1ac90b895")
    ];

    /// <summary>Requires the exact complete independent source record before making source-derived decisions.</summary>
    public static JsonObject Require(Cut1aCoverFile file)
    {
        Assert.Equal(Sha256, file.Sha256);
        var path = Cut1aCoverManifest.RepoFile(RecordPath)
            ?? throw new InvalidDataException("The pinned wraith source record is missing.");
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
        Assert.Equal(421, record["sourceFields"]!.AsObject().Count);
        return record;
    }

    /// <summary>Reads only the two pinned entries of the measured archive, with no folder, DLC or edition fallback.</summary>
    /// <remarks>
    ///     The entries keep the archive's stored names, which are all lowercase, and are matched ignoring case as the
    ///     archive is: block 408 authors <c>Wraith.dds</c>, which an ordinal store leaves unresolved (measured: zero
    ///     ordinal and exactly one case-insensitive match).
    /// </remarks>
    public static async Task<ModelReadResult> ReadAsync(byte[] bytes, Cut1aCoverFile file)
    {
        var archivePath = RealAssetPaths.SampleFile(ArchivePath);
        Assert.SkipWhen(archivePath is null, RealAssetPaths.SkipMessage("the measured Oblivion texture archive"));
        var memory = new InMemoryAssetSource("memory", StringComparer.OrdinalIgnoreCase);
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
