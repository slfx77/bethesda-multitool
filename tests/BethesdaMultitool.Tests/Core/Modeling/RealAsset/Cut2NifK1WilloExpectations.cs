using System.Security.Cryptography;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>One independently measured source graph and four original textures and two archive-scoped unresolved normal requests.</summary>
internal static class Cut2NifK1WilloExpectations
{
    public const string Sha256 = "0b1c33cd62e4d74fea1a16837a67dade643ad84a972be25a839b5cfe58a264c1";
    private const string RecordPath = "tests/BethesdaMultitool.Tests/Core/Modeling/Samples/cut2-nif-k1-willo-expectations.jsonl";
    private const string RecordSha256 = "57cabeb883a16e91411c4380814cae5981abc8a6519486c79346970eb21ae030";
    private const string ArchivePath = "Builds/The Elder Scrolls IV - Oblivion (2022-6-18, Steam - Final)/Data/Oblivion - Textures - Compressed.bsa";

    // These are independent selected-entry measurements, not hashes or identities copied from ModelDocument output.
    internal static readonly (string Path, int Size, string Sha256)[] Textures =
    [
        ("textures/creatures/willofthewisp/null.dds", 132, "1b58a5a8fbd607f0633e61210a22cb58cb59a9a76e9df9d282fd7832184fd708"),
        ("textures/creatures/willofthewisp/willowispglow01.dds", 5616, "8bca00cb2c28ea5116da0b5c02ca738aca61db61104c5106872312f2ff43ce56"),
        ("textures/creatures/willofthewisp/willowispcontainer.dds", 5616, "fd50e55146dc5c69fd1c4fb54e4f1b976e37641462e277327e01e27d5609fd42"),
        ("textures/creatures/willofthewisp/willowispcontainer_n.dds", 2872, "a219b6ff7b9cb96a2f27519ea648177fd45664547792a65e2b2ad78ea5c45381")
    ];
    // Absence applies only to this exact selected archive; no global absence or synthesized normal is implied.
    internal static readonly string[] MissingNormals =
    ["textures/creatures/willofthewisp/null_n.dds", "textures/creatures/willofthewisp/willowispglow01_n.dds"];
    /// <summary>Requires the exact complete independent source record before making source-derived decisions.</summary>
    public static JsonObject Require(Cut1aCoverFile file)
    {
        Assert.Equal(Sha256, file.Sha256);
        var path = Cut1aCoverManifest.RepoFile(RecordPath)
            ?? throw new InvalidDataException("The pinned willo source record is missing.");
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
        Assert.Equal(541, record["sourceFields"]!.AsObject().Count);
        return record;
    }

    /// <summary>Reads only the six pinned paths of the measured archive, with no folder, DLC or edition fallback.</summary>
    /// <remarks>
    ///     The entries keep the archive's stored names, which are all lowercase, and are matched ignoring case as the
    ///     archive is: blocks 46 and 324 author <c>willowispGlow01.dds</c> and <c>willowispContainer.dds</c>, which an
    ///     ordinal store leaves unresolved (measured: zero ordinal and exactly one case-insensitive match each).
    /// </remarks>
    public static async Task<ModelReadResult> ReadAsync(byte[] bytes, Cut1aCoverFile file)
    {
        var archivePath = RealAssetPaths.SampleFile(ArchivePath);
        Assert.SkipWhen(archivePath is null, RealAssetPaths.SkipMessage("the measured Oblivion texture archive"));
        var memory = new InMemoryAssetSource("memory", StringComparer.OrdinalIgnoreCase);
        using (var archive = GameFileSystem.OpenArchive(archivePath!))
        {
            foreach (var missing in MissingNormals) Assert.Null(archive.TryReadAllBytesBounded(missing, 2 * 1024 * 1024));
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
