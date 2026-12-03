using System.Security.Cryptography;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class InstallerPluginRetailTests
{
    private const string Morrowind = "The Elder Scrolls III - Morrowind (2002-4-26, PC - Final)";
    private const string Oblivion = "The Elder Scrolls IV - Oblivion (2006-5-4, PC - Final)";

    [Theory]
    [InlineData(Morrowind, "Morrowind.esm", "00ff29bb3943dc6599c785406476c022f223b9fafc7655e311937073b9a26c36",
        @"textures\menu_rightbuttonup_top.dds", "2b53ad35a3538a559877d830af2418e63b322765670964623a1b68a8d6fe3263")]
    [InlineData(Oblivion, "Oblivion.esm", "947971d205ad0232b6d798ac9e7b273c8aed7465b82f59532c89b250a533378e",
        @"meshes\architecture\cathedral\cathedralcloisterrec01.nif", "d7f385b500b2c2680442ac310ddc441419e933e08fc9737effbef8047340dcba")]
    public async Task ExploreReadsTheMasterItsLinkedDialogueAndASiblingAsset(
        string build, string plugin, string pluginDigest, string asset, string assetDigest)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var header = RealAssetPaths.SampleFile(Path.Combine("Builds", build, "data1.hdr"));
        Assert.SkipWhen(header is null, RealAssetPaths.SkipMessage(build));
        var root = Path.GetDirectoryName(header)!;
        var before = DiscFiles(root);
        var token = TestContext.Current.CancellationToken;
        var plan = ExploreSourcePlanner.Create(header, token);
        var source = Assert.IsType<InstallerPluginSource>(plan.MountedPrimary);
        Assert.Equal(plugin, source.Name);
        Assert.Equal(source.Identity, ExploreSourcePlanner.Create(root, token).MountedPrimary?.Identity);
        Assert.False(File.Exists(source.Identity));

        using var result = await UnifiedAnalyzer.AnalyzeMountedPluginAsync(source.Identity, source.OpenRead,
            cancellationToken: token);
        Assert.Equal(source.Length, result.RawResult.FileSize);
        var bytes = Assert.IsType<byte[]>(result.RawResult.MountedPluginBytes);
        Assert.Equal(pluginDigest, Convert.ToHexStringLower(SHA256.HashData(bytes)));
        var records = result.Records;
        var isTes3 = build == Morrowind;
        var topic = Assert.Single(records.DialogTopics, dial => dial.EditorId ==
            (isTes3 ? "A1_6_AddhiranirrInformant" : "ADMIREHATE"));
        var info = Assert.Single(records.Dialogues, line => isTes3
            ? line.EditorId == "30643123741319511643" && line.TopicFormId == topic.FormId
            : line.FormId == 0x0018B2A8);
        Assert.Equal((uint?)topic.FormId, info.TopicFormId);
        Assert.Contains(info.Responses, response => response.Text?.StartsWith(
            isTes3 ? "I'm told that Addhiranirr is hiding" : "Don't talk such rot.", StringComparison.Ordinal) == true);
        Assert.Contains(records.Cells, cell => isTes3
            ? cell.FullName == "Holamayan" || cell.EditorId == "Holamayan"
            : cell.FormId == 0x000149B0 && cell.EditorId == "SageGlenHollow");

        // The Oblivion NIF's payload itself crosses data2.cab and data3.cab. The plugin starts in data7.cab.
        using var files = source.OpenAssets();
        var read = Assert.IsType<GameFileReadResult>(files.TryReadAllBytesBounded(asset, 4 * 1024 * 1024));
        Assert.Equal(assetDigest, Convert.ToHexStringLower(SHA256.HashData(read.Data)));
        Assert.Equal(before, DiscFiles(root));
    }

    private static string[] DiscFiles(string root) => Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
        .Select(path => new FileInfo(path))
        .Select(file => $"{file.FullName}|{file.Length}|{file.LastWriteTimeUtc.Ticks}")
        .Order(StringComparer.Ordinal).ToArray();
}
