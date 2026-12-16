using System.Globalization;
using System.Numerics;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>
///     Skyrim's Xbox 360 disc must draw the PC disc's people: the same parts, materials, textures and pose, from its
///     own big-endian master, models and Havok files. Its positions are half floats, so they are compared to a tenth
///     of a unit (about 1.4 mm).
/// </summary>
[Trait("Category", BucketBTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class SkyrimXboxActorTwinRetailTests
{
    private const string PcMaster =
        @"Builds\The Elder Scrolls V - Skyrim (2011-10-6, Steam Disc - Final)\Game\Data\Skyrim.esm";

    /// <summary>
    ///     Lydia, Addvar, Brelyna, Faendal, Ralof, Cicero, Aela, Ulfric, Farengar and Elenwen: six races, with shields,
    ///     swords, daggers, a staff and bows. The app draws no creature of the original Skyrim yet.
    /// </summary>
    private static readonly uint[] Actors =
    [
        0x000A2C8E, 0x00013255, 0x0001C196, 0x00013480, 0x0002BF9D, 0x0001BDB1, 0x0001A696, 0x0001414D, 0x00013BBB,
        0x00013269
    ];

    [Fact]
    public async Task TheXboxDiscDrawsThePcDiscsActors()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        using var xbox = await OpenAsync(RealAssetPaths.Consoles.SkyrimX360Master(), token);
        using var pc = await OpenAsync(RealAssetPaths.SampleFile(PcMaster), token);
        foreach (var actor in Actors)
        {
            var (first, firstPose) = Build(xbox, actor, token);
            var (second, secondPose) = Build(pc, actor, token);

            Assert.Equal(Describe(second), Describe(first));
            Assert.Equal(second.Nodes.Select(node => node.Name), first.Nodes.Select(node => node.Name));
            Assert.Equal(second.InitialHavokPose is null, first.InitialHavokPose is null);
            for (var node = 0; node < second.Nodes.Count; node++)
            {
                var distance = Vector3.Distance(World(second, secondPose, node), World(first, firstPose, node));
                Assert.True(distance < .001f, $"{actor:X8} {second.Nodes[node].Name}: {distance}");
            }

            for (var part = 0; part < second.MeshParts.Count; part++)
            {
                var name = $"{actor:X8} {second.MeshParts[part].Name}";
                var expected = Extent(secondPose, part);
                var actual = Extent(firstPose, part);
                Assert.True(Vector3.Distance(expected.Low, actual.Low) < .1f, $"{name}: {expected} {actual}");
                Assert.True(Vector3.Distance(expected.High, actual.High) < .1f, $"{name}: {expected} {actual}");
            }
        }
    }

    private static async Task<NpcBrowserService> OpenAsync(string? master, CancellationToken token)
    {
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Skyrim.esm of the Xbox 360 and PC discs"));
        var loaded = await RealAssetEsmCache.LoadAsync(master!, token);
        var scan = Assert.IsType<EsmRecordScanResult>(loaded.RawResult.EsmRecords);
        var resolver = NpcAppearanceResolver.Build(new MmfMemoryAccessor(loaded.Accessor!), loaded.RawResult.FileSize,
            scan.MainRecords, scan.BigEndianRecords > 0, scan.Game, cancellationToken: token);
        resolver.DescribeSingleSource(master!);
        var service = NpcBrowserService.TryCreateFromResolver(resolver, master!, BsaDiscovery.Discover(master!),
            cancellationToken: token, selectedSources: NpcOriginalSkyrimSources.FromParsedSource(loaded, token));
        Assert.NotNull(service);
        return service;
    }

    private static (BethesdaViewerScene Scene, BethesdaViewerPosedScene12 Pose) Build(NpcBrowserService service,
        uint actor, CancellationToken token)
    {
        var scene = service.BuildViewerScene(actor, new NpcCompositionOptions(), cancellationToken: token);
        Assert.NotNull(scene);
        return (scene, BethesdaViewerScenePoseMaterializer12.Materialize(BethesdaViewerSceneDecoder12.Decode(scene)));
    }

    private static string[] Describe(BethesdaViewerScene scene)
    {
        return
        [
            .. scene.MeshParts.Select(part => string.Create(CultureInfo.InvariantCulture,
                $"{part.Name}|{part.Submesh.TriangleCount}|{part.Submesh.ShaderMetadata?.ShaderFlags:X8}|" +
                $"{part.Submesh.ShaderMetadata?.ShaderFlags2:X8}|{part.Submesh.DiffuseTexturePath}|" +
                $"{part.Submesh.NormalMapTexturePath}|{part.Skin?.JointNodeIndices.Length}"))
        ];
    }

    private static Vector3 World(BethesdaViewerScene scene, BethesdaViewerPosedScene12 pose, int node)
    {
        return (pose.InitialNodeWorlds is { } worlds ? worlds[node] : scene.Nodes[node].WorldTransform).Translation;
    }

    private static (Vector3 Low, Vector3 High) Extent(BethesdaViewerPosedScene12 pose, int part)
    {
        var positions = pose.Mesh.Submeshes[part].Vertices.Select(vertex => vertex.Position).ToArray();
        return (positions.Aggregate(Vector3.Min), positions.Aggregate(Vector3.Max));
    }
}
