using System.Security.Cryptography;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>One independently measured source graph and exactly six original texture resources.</summary>
internal static class Cut2NifK1GhostExpectations
{
    public const string Sha256 = "7981804aee0a823dd3af1b3840afc20a3e2fde8997448b3a627df4fa905f3af2";
    private const string RecordPath = "tests/BethesdaMultitool.Tests/Core/Modeling/Samples/cut2-nif-k1-ghost-expectations.jsonl";
    private const string RecordSha256 = "972d5ce1c1c5bb7bb3e69070ce8ae3f0fc24d3075e79f164c90d747221e895e9";
    private const string ArchivePath = "Builds/The Elder Scrolls IV - Oblivion (2022-6-18, Steam - Final)/Data/Oblivion - Textures - Compressed.bsa";

    // These are independent selected-entry measurements, not hashes or identities copied from ModelDocument output.
    internal static readonly (string Path, int Size, string Sha256)[] Textures =
    [
        ("textures/creatures/ghost/invisible.dds", 22000, "f39e180bfbe051c8ad6e82d9b44598f3c000cd3d8cae0fcfd9cee5d5c5fa4805"),
        ("textures/creatures/ghost/invisible_n.dds", 152, "a5580f0e49216749bde20c8c48ff8f16a7d2005199f0d86f914ea0bb9074dbd1"),
        ("textures/creatures/ghost/ghost03.dds", 349680, "25d8040d236aef54cec9f329665675ef226db0891324be753a6bad4fe75c201b"),
        ("textures/creatures/ghost/ghost03_n.dds", 152, "a5580f0e49216749bde20c8c48ff8f16a7d2005199f0d86f914ea0bb9074dbd1"),
        ("textures/creatures/ghost/ghosttop02.dds", 349680, "7efec7f2cdcdb7eb565336cf6e98bb0cbdba0b49fe6f1e33cc4972f2ce68feaa"),
        ("textures/creatures/ghost/ghosttop02_n.dds", 152, "a5580f0e49216749bde20c8c48ff8f16a7d2005199f0d86f914ea0bb9074dbd1")
    ];

    /// <summary>Requires the exact complete independent source record before making source-derived decisions.</summary>
    public static JsonObject Require(Cut1aCoverFile file)
    {
        Assert.Equal(Sha256, file.Sha256);
        var path = Cut1aCoverManifest.RepoFile(RecordPath)
            ?? throw new InvalidDataException("The pinned ghost source record is missing.");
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
        Assert.Equal(752, record["sourceFields"]!.AsObject().Count);
        return record;
    }

    /// <summary>Reads only the six pinned entries of the measured archive, with no folder, DLC or edition fallback.</summary>
    /// <remarks>
    ///     The entries keep the archive's stored names, which are all lowercase, and are matched ignoring case as the
    ///     archive is: blocks 700 and 734 author <c>Ghost03.dds</c> and <c>GhostTop02.dds</c>, which an ordinal store
    ///     leaves unresolved (measured: zero ordinal and exactly one case-insensitive match each).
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
