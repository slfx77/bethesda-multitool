// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Original Lydia/RACE and animation-BSA oracle; no GPU, behavior evaluation, or extracted fixture copy.</summary>
[Trait("Category", BucketBTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class SkyrimActorBehaviorProjectRetailTests
{
    [Fact]
    public async Task LydiaUsesAuthoredMaleAnimationProjectWithoutChangingFemaleGeometrySkeleton()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var master = RealAssetPaths.Masters.Skyrim();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed original Skyrim.esm"));
        Assert.Equal(249371467L, new FileInfo(master!).Length);
        var archives = BsaDiscovery.Discover(master!);
        Assert.SkipWhen(!archives.HasMeshes, RealAssetPaths.SkipMessage("Installed original Skyrim meshes/animations"));
        var loaded = await RealAssetEsmCache.LoadAsync(master!, token);
        Assert.NotNull(loaded.Accessor);
        var scan = Assert.IsType<EsmRecordScanResult>(loaded.RawResult.EsmRecords);
        Assert.Equal(BethesdaGame.Skyrim, scan.Game);
        const uint lydia = 0x000A2C8E;
        const uint nordRace = 0x00013746;
        var original = Assert.Single(scan.MainRecords, record => record.FormId == lydia && record.RecordType == "NPC_");
        Assert.Equal(0xA09D5AL, original.Offset);
        var race = Assert.Single(scan.MainRecords, record => record.FormId == nordRace && record.RecordType == "RACE");
        Assert.Equal(0x16A24CL, race.Offset);
        // Only these two existing descriptors are needed for this independent source relationship.
        var resolver = NpcAppearanceResolver.Build(new MmfMemoryAccessor(loaded.Accessor), loaded.RawResult.FileSize,
            [original, race], scan.BigEndianRecords > 0, scan.Game, cancellationToken: token);
        resolver.DescribeSingleSource(master!);
        var appearance = Assert.IsType<NpcAppearance>(resolver.ResolveHeadOnly(lydia, "Skyrim.esm"));
        Assert.Equal("HousecarlWhiterun", appearance.EditorId);
        Assert.True(appearance.IsFemale);
        Assert.True(appearance.UsesOppositeGenderAnimations); // ACBS 0x000808B1, independently read from original NPC_.
        Assert.Equal(100f, appearance.Weight); // Not assumed to be the runtime weapAdj graph variable.
        Assert.Equal(@"meshes\actors\Character\Character Assets Female\skeleton_female.nif", appearance.SkeletonNifPath);
        Assert.Equal(@"meshes\Actors\Character\DefaultMale.hkx", appearance.BehaviorProjectPath);
        Assert.Empty(appearance.BehaviorProjectIssues);
        using var service = NpcBrowserService.TryCreateFromResolver(resolver, master!, archives, cancellationToken: token);
        Assert.NotNull(service);
        var project = service.ResolveAuthoredHavokProject(lydia, token);
        Assert.Equal("meshes/Actors/Character/Characters/DefaultMale.hkx", project.CharacterPath, ignoreCase: true);
        Assert.Equal("meshes/Actors/Character/Character Assets/skeleton.HKX", project.RigPath, ignoreCase: true);
        Assert.Equal("meshes/Actors/Character/Behaviors/0_Master.hkx", project.BehaviorPath, ignoreCase: true);
        Assert.Equal(1349, project.Animations.Length);
        Assert.Equal(890, Assert.Single(project.Animations,
            animation => animation.BindingName.Equals(@"Animations\male\MT_Idle.HKX", StringComparison.OrdinalIgnoreCase)).Index);
        Assert.Equal("meshes/Actors/Character/Animations/male/MT_Idle.HKX",
            project.ResolveAnimationPath(@"Animations\male\MT_Idle.HKX"), ignoreCase: true);
        Assert.Equal(new[]
        {
            "e9d6f2de5400c224a648a53753477f66751d866704a3fc81554894539538ee89",
            "23b975e934da1aec2fda84b6feac1852f06b240ad2065d3e1fe2aac59fac7e5c"
        }, project.SourceReceipts.Select(receipt => receipt.PayloadSha256));
        Assert.All(project.SourceReceipts, receipt =>
        {
            Assert.EndsWith("Skyrim - Animations.bsa", receipt.Selected!.SourcePath, StringComparison.OrdinalIgnoreCase);
            Assert.Single(receipt.Attempts);
        });
        Assert.Empty(project.ProjectFile.SplineAnimations);
        Assert.Empty(project.CharacterFile.SplineAnimations);
        // This proves authored project/character binding only. No idle or body-weight layers were applied.
    }
}
