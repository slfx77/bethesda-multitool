using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     The packed vertex decode on retail files (Steam installs, resolved as <see cref="RealAssetPaths.SteamGameFile" />
///     resolves them): every BSTriShape-family block and NiSkinPartition of the cut-2 K5 (Skyrim SE), K6 (Fallout 4) and
///     K7 (Fallout 76) pinned files, and of the first five .bto files of <c>SeventySix - GeneratedMeshes02.ba2</c> by
///     name, decodes on the production decoder (packed) to the tree, spans, consumed bytes, failure, problems and digest
///     of the element-by-element decoder. Control: each group holds at least one packed array, so the comparison is
///     not between two unpacked decodes.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class NifPackedStructRetailIdentityTests
{
    private const string Fallout76Folder = "Fallout76";

    private const string GeneratedMeshes02 = "SeventySix - GeneratedMeshes02.ba2";

    private const int LodObjectFiles = 5;

    /// <summary>The pinned files of one cut-2 package decode alike on both paths.</summary>
    [Theory]
    [InlineData("K5")]
    [InlineData("K6")]
    [InlineData("K7")]
    public void PinnedFiles_DecodeTheGenericTree(string package)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var (records, gameFolder) = package switch
        {
            "K5" => (Cut2NifK5Expectations.Records, "Skyrim Special Edition"),
            "K6" => (Cut2NifK6Expectations.Records, "Fallout 4"),
            _ => (Cut2NifK7Expectations.Records, Fallout76Folder)
        };
        Assert.SkipWhen(records.Count == 0, $"The {package} expectation records are not present.");
        var packed = 0;
        foreach (var group in records.Values.GroupBy(record => record["archive"]!.GetValue<string>(),
                     StringComparer.Ordinal))
        {
            var archivePath = RealAssetPaths.SteamGameFile(gameFolder, @"Data\" + group.Key);
            Assert.SkipWhen(archivePath is null, RealAssetPaths.SkipMessage(group.Key));
            using var reader = ArchiveReader.Open(archivePath);
            foreach (var record in group)
            {
                TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
                var path = record["path"]!.GetValue<string>();
                packed += CompareFile(Assert.IsType<byte[]>(reader.ReadFile(path)), path);
            }
        }

        Assert.True(packed > 0, $"No {package} pinned file held a packed vertex array.");
    }

    /// <summary>The first five .bto files of GeneratedMeshes02, by name, decode alike on both paths.</summary>
    [Fact]
    public void GeneratedMeshes02_FirstLodObjects_DecodeTheGenericTree()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var archivePath = RealAssetPaths.SteamGameFile(Fallout76Folder, @"Data\" + GeneratedMeshes02);
        Assert.SkipWhen(archivePath is null, RealAssetPaths.SkipMessage(GeneratedMeshes02));
        using var reader = ArchiveReader.Open(archivePath);
        var entries = reader.EnumerateFilePaths()
            .Where(entry => entry.EndsWith(".bto", StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal)
            .Take(LodObjectFiles)
            .ToList();
        Assert.Equal(LodObjectFiles, entries.Count);

        var packed = 0;
        foreach (var entry in entries)
        {
            TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
            packed += CompareFile(Assert.IsType<byte[]>(reader.ReadFile(entry)), entry);
        }

        Assert.True(packed > 0, "No GeneratedMeshes02 file held a packed vertex array.");
    }

    /// <summary>Compares every vertex-bearing block of one file; returns how many packed arrays it held.</summary>
    private static int CompareFile(byte[] bytes, string path)
    {
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var production = NifPackedStructTestSupport.OpenPacked(bytes);
        var generic = NifPackedStructTestSupport.OpenGeneric(bytes);
        var packed = 0;
        for (var index = 0; index < info.Blocks.Count; index++)
        {
            var type = info.Blocks[index].TypeName;
            if (!NifSkyrimSeShapeData.IsVertexDataShape(type) &&
                !string.Equals(type, "NiSkinPartition", StringComparison.Ordinal))
            {
                continue;
            }

            var expected = generic.Decode(index, NifDecodeMode.Tolerant);
            var actual = production.Decode(index, NifDecodeMode.Tolerant);
            var difference = NifPackedStructTestSupport.FirstDifference(expected.Root, actual.Root, "");
            Assert.True(difference is null, $"{path} block {index} ({type}): {difference}");
            NifPackedStructTestSupport.AssertSameBlock(expected, actual);
            Assert.Equal(NifModelNativeValues.Sha256(expected.Root), NifModelNativeValues.Sha256(actual.Root));
            if (actual.Root.TryGet("Vertex Data", out var value) &&
                value is NifArrayValue { Items: NifPackedStructArray })
            {
                packed++;
            }
        }

        return packed;
    }
}
