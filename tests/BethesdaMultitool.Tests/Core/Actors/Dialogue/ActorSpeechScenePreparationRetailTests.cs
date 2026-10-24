using BethesdaMultitool.Core.Actors;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.FaceGen.Tri;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Actors.Dialogue;

/// <summary>One opt-in installed FNV actor through the real selected service, without a native device or output copy.</summary>
[Trait("Category", BucketBTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class ActorSpeechScenePreparationRetailTests
{
    [Fact]
    public async Task SelectedBooneRetainsFullActorAndBindsHeadMouthAndBothEyes()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var master = RealAssetPaths.Masters.FalloutNv();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed FalloutNV.esm"));
        var archives = BsaDiscovery.Discover(master!);
        Assert.SkipWhen(!archives.HasMeshes, RealAssetPaths.SkipMessage("Installed FNV meshes archive"));
        var loaded = await RealAssetEsmCache.LoadAsync(master!, token);
        Assert.NotNull(loaded.Accessor);
        var scan = Assert.IsType<EsmRecordScanResult>(loaded.RawResult.EsmRecords);
        var accessor = new MmfMemoryAccessor(loaded.Accessor);
        var resolver = NpcAppearanceResolver.Build(accessor, loaded.RawResult.FileSize, scan.MainRecords,
            scan.BigEndianRecords > 0, scan.Game, cancellationToken: token);
        const uint boone = 0x00092BD2;
        var inspection = Assert.IsType<ActorInspection>(new ActorInspector(loaded.Records).Inspect(boone, false, 5, 7, token));
        var inventory = Assert.IsType<ActorInventoryGeneration>(inspection.Generation);
        var appearance = Assert.IsType<NpcAppearance>(resolver.ResolveHeadOnly(boone, Path.GetFileName(master),
            generation: inventory));
        Assert.Equal("CraigBoone", appearance.EditorId);
        using var service = NpcBrowserService.TryCreateFromResolver(resolver, master!, archives,
            cancellationToken: token);
        Assert.NotNull(service);
        var prepared = Assert.IsType<ActorSpeechScenePreparation>(service.BuildSpeechViewerScene(boone, 73,
            FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility, generation: inventory, cancellationToken: token));
        Assert.Equal(73, prepared.SourceGeneration);
        var kinds = prepared.Bindings.Values.Select(binding => binding.Kind).ToHashSet();
        Assert.Contains(ActorSpeechPartKind.Head, kinds);
        Assert.Contains(ActorSpeechPartKind.Mouth, kinds);
        Assert.Contains(ActorSpeechPartKind.EyeLeft, kinds);
        Assert.Contains(ActorSpeechPartKind.EyeRight, kinds);
        Assert.NotEmpty(appearance.EquippedItems!);
        Assert.True(prepared.Scene.MeshParts.Any(part =>
            appearance.UpperBodyNifPath is { } body && ActorSpeechScenePreparation.SamePath(part.Submesh.SourceNifPath, body) ||
            appearance.EquippedItems!.Any(item => (item.BipedFlags & 0x04) != 0 &&
                ActorSpeechScenePreparation.SamePath(part.Submesh.SourceNifPath, item.MeshPath))),
            "Neither the selected body nor its slot-4 equipped replacement reached the full scene.");
        Assert.Contains(prepared.Scene.MeshParts, part => appearance.EquippedItems!.Any(item =>
            ActorSpeechScenePreparation.SamePath(part.Submesh.SourceNifPath, item.MeshPath)));
        var head = Assert.Single(prepared.Rig.Parts, part => part.Kind == ActorSpeechPartKind.Head);
        Assert.True(head.Document!.Header.StatisticalVertexCount > 0);
        Assert.Contains("complete V+K", head.ShapeProvenance!, StringComparison.Ordinal);
        var neutral = prepared.Rig.EvaluateForSource(new float[33], 73, token);
        var sample = prepared.Rig.EvaluateForSource(SpeechRigFixture.Sample(("BigAah", 1), ("LookLeft", 1)), 73, token);
        var aah = prepared.Rig.EvaluateForSource(SpeechRigFixture.Sample(("Aah", 1)), 73, token);
        foreach (var (index, binding) in prepared.Bindings)
        {
            var mesh = prepared.Scene.MeshParts[index].Submesh;
            var rest = ActorSpeechScenePreparation.Positions(mesh.Positions);
            binding.ValidateDestination(rest, mesh.Triangles.Select(value => (int)value).ToArray(), token);
            Assert.Equal(rest, binding.GetPose(neutral, token));
            if (binding.Kind == ActorSpeechPartKind.Mouth)
            {
                // The original human Mouth.Aah record is mapped but contains zero deltas; BigAah moves it.
                Assert.Equal(rest, binding.GetPose(aah, token));
            }
            var pose = binding.GetPose(sample, token);
            Assert.All(pose, point => Assert.True(float.IsFinite(point.X) && float.IsFinite(point.Y) && float.IsFinite(point.Z)));
            if (binding.Kind is ActorSpeechPartKind.Head or ActorSpeechPartKind.Mouth or ActorSpeechPartKind.EyeLeft)
            {
                Assert.False(rest.AsSpan().SequenceEqual(pose), $"{binding.Kind} did not move under its known channel.");
            }
        }
        // The native body-clip/gesture/presentation gates are deliberately not exercised by this managed test.
        Assert.True(prepared.Scene.MeshParts.Count > prepared.Bindings.Count);
    }
}
