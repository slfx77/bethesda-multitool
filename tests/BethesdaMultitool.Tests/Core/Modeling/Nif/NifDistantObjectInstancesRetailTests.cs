using System.Numerics;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>One retained Fallout 76 BTO through ordinary model preparation and the winning archive companion resolver.</summary>
[Trait("Category", BucketBTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class NifDistantObjectInstancesRetailTests
{
    private const string ArchiveName = "SeventySix - GeneratedMeshes02.ba2";
    private const string BlockPath = "meshes/terrain/appalachia/objects/appalachia.8.-102.19.bto";

    /// <summary>
    ///     The three independently matched REFRs in design/pins.json produce real indexed tree geometry at their
    ///     authored positions and scales. Only this BTO and its resolved companions are read; no plugin is loaded.
    /// </summary>
    [Fact]
    public async Task SmallestPinnedBlockProducesThreePlacedTrees()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var data = Environment.GetEnvironmentVariable("FALLOUT76_DATA_DIR") ??
            RealAssetPaths.SteamGameDirectory("Fallout76", "Data");
        Assert.SkipWhen(data is null || !Directory.Exists(data), RealAssetPaths.SkipMessage("Fallout 76 Data"));
        var archivePath = Path.Combine(data, ArchiveName);
        Assert.SkipWhen(!File.Exists(archivePath), RealAssetPaths.SkipMessage(ArchiveName));
        byte[] bytes;
        using (var archive = ArchiveReader.Open(archivePath))
        {
            bytes = Assert.IsType<byte[]>(archive.ReadFile(BlockPath));
        }

        await using var companions = BethesdaTextureCompanions.OpenDataRoots([data]);
        await using var cache = new NifModelReadCache();
        var result = NifDistantObjectInstancesTests.Read(bytes, companions.ResolveAsync, cache,
            TestContext.Current.CancellationToken, BlockPath);
        var document = result.Document;
        SceneValidation.ValidateStructure(document);
        Assert.NotEmpty(document.Meshes);
        Assert.DoesNotContain(document.Diagnostics, row => row.Code == NifDistantObjectInstances.UnresolvedDiagnostic);
        Assert.Contains(document.Diagnostics, row => row.Code == NifDistantObjectInstances.ExpansionDiagnostic);
        Vector3[] positions =
        [
            new(-385530.9375f, 85568.421875f, 17777.90234375f),
            new(-385362.34375f, 86020.125f, 17700.44140625f),
            new(-385471.875f, 86623.09375f, 17718.24609375f)
        ];
        float[] scales = [0.719999969f, 1.079999924f, 1.129999995f];
        for (var i = 0; i < positions.Length; i++)
        {
            var placement = Assert.Single(document.Nodes, node => node.Name == $"bmt.nif.object-lod/{i}/0");
            var world = NifDistantObjectInstancesTests.WorldOf(document, placement);
            Assert.InRange(Vector3.Distance(positions[i], world.Translation), 0f, 0.001f);
            Assert.True(Matrix4x4.Decompose(world, out var scale, out _, out _));
            Assert.InRange(Vector3.Distance(new Vector3(scales[i]), scale), 0f, 0.00001f);
            var visible = Descendants(document, placement).Where(node => node.MeshIndex is not null).ToArray();
            Assert.NotEmpty(visible);
            Assert.Contains(visible, node => document.Meshes[node.MeshIndex!.Value].Primitives.Any(
                primitive => primitive.Vertices.Count > 0 && primitive.Indices.Count >= 3));
        }

        Assert.InRange(cache.AccountedBytes, 1L, NifModelReadCache.DefaultMaximumCompanionBytes);
        await companions.DisposeAsync();
        await cache.DisposeAsync();
        SceneValidation.ValidateStructure(document);
        Assert.NotEmpty(document.Meshes);
    }

    private static IEnumerable<SceneNode> Descendants(ModelDocument document, SceneNode parent)
    {
        var pending = new Stack<int>(parent.Children);
        var seen = new HashSet<int>();
        while (pending.TryPop(out var index))
        {
            if (!seen.Add(index))
            {
                continue;
            }

            var node = document.Nodes[index];
            yield return node;
            foreach (var child in node.Children)
            {
                pending.Push(child);
            }
        }
    }
}
