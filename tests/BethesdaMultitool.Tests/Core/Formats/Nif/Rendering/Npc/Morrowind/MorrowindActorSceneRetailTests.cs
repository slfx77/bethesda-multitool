using System.Numerics;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Morrowind;

/// <summary>
///     The Morrowind scenes over the installed Morrowind.esm and the archives its production Data mount discovers
///     (opt-in: RUN_BUCKET_B=1). Every count is a PREDICTION from the reads and the measurements named, never re-pinned
///     without reading which side is wrong: 2,675 NPC_ and 260 CREA (ACTORS-MW-BODYPARTS census_mw.json); no actor
///     refused, no part model missing, no slot node missing, no skinned shape losing a bone and no skinned part without
///     its shape (every skinned shape of the BODY NIFs hangs under "Bip01", MW-ACTORS-VIEW
///     design/scripts/skin_parentage.py; the skins bind only Bip01 bones present in both skeletons, ACTORS-MW-BODYPARTS
///     M10). Building every actor reads each part NIF once per actor: expect minutes, not seconds.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class MorrowindActorSceneRetailTests
{
    /// <summary>
    ///     Near miss: a regression in any placement, selection or skeleton rule over the whole master (one refusal or
    ///     one counted skip of these kinds fails it, naming the first twenty).
    /// </summary>
    [Fact]
    public async Task EveryActorOfTheMasterBuildsWithoutRefusalOrLostShape()
    {
        var (records, discovery) = await MasterAsync();
        using var archives = Open(discovery);
        var actors = records.GenericRecords
            .Where(record => record.Tes3 is { Deleted: false, Actor: not null })
            .ToList();
        var problems = new List<string>();
        var npcs = 0;
        var creatures = 0;
        foreach (var record in actors)
        {
            TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
            var plan = MorrowindActorComposer.Compose(records, record.FormId);
            var build = MorrowindActorSceneBuilder.Build(plan, archives);
            if (plan.IsCreature)
            {
                creatures++;
            }
            else
            {
                npcs++;
            }

            if (build.Scene is null)
            {
                problems.Add($"{plan.ActorId}: refused {build.Refusal} {build.RefusalSubject}");
            }

            problems.AddRange(build.Skips
                .Where(skip => skip.Kind is not MorrowindSceneSkipKind.LightNotPlaced)
                .Select(skip => $"{plan.ActorId}: {skip.Kind} {skip.Subject}"));
        }

        Assert.Equal(2_675, npcs);
        Assert.Equal(260, creatures);
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems.Take(20)));
    }

    /// <summary>
    ///     The ordinator through the Actors service: a Morrowind NPC scene whose rigid pauldrons hang from the clavicle
    ///     nodes and whose shield hangs from Shield Bone (A R1.1, R1.2: the parts record the node they were placed on).
    ///     Near misses: a pauldron on a "Right Pauldron" node (none exists, the slot would be skipped); the shield left
    ///     out at rest.
    /// </summary>
    [Fact]
    public async Task TheOrdinatorWearsPauldronsAndShield()
    {
        var (records, discovery) = await MasterAsync();
        using var service = NpcBrowserService.TryCreateMorrowind(records, RealAssetPaths.Masters.Morrowind()!,
            discovery, cancellationToken: TestContext.Current.CancellationToken);
        Assert.NotNull(service);
        var formId = Resolve(records, "ordinator wander");

        var scene = service.BuildViewerScene(formId, headOnly: false, noEquip: false, noWeapon: false,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(scene);
        Assert.Equal(BethesdaGame.Morrowind, scene.Game);
        Assert.Equal(BethesdaViewerScenePurpose.NpcAppearance, scene.Purpose);
        var followed = scene.MeshParts.Select(part => part.FollowBoneName).ToHashSet(StringComparer.Ordinal);
        Assert.Contains("Right Clavicle", followed);
        Assert.Contains("Left Clavicle", followed);
        Assert.Contains("Shield Bone", followed);
        Assert.Null(service.MorrowindRefusal(formId));
    }

    /// <summary>
    ///     B R7-3: a woman with no MODL, farusea salas, is built on base_anim_female.nif (its root node is named so, B
    ///     R7-10). Near miss: base_anim.nif for every empty MODL (the first design).
    /// </summary>
    [Fact]
    public async Task AWomanStandsOnTheFemaleSkeleton()
    {
        var (records, discovery) = await MasterAsync();
        using var archives = Open(discovery);
        var plan = MorrowindActorComposer.Compose(records, Resolve(records, "farusea salas"));

        var build = MorrowindActorSceneBuilder.Build(plan, archives);

        Assert.EndsWith("base_anim_female.nif", plan.SkeletonPath, StringComparison.OrdinalIgnoreCase);
        var scene = Assert.IsType<GlbScene>(build.Scene);
        Assert.Contains(scene.Nodes, node =>
            string.Equals(node.LookupName, "base_anim_female.NIF", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     B R10-1 to R10-3: an Orc man (width 1.35, height 1.05, measured RADT) stands on base_anim.nif with "Bip01"
    ///     at the stored (0.016, 1.7967, 76.369) (ACTORS-MW-BODYPARTS slot_transforms_mw.json) scaled by diag(1.35,
    ///     1.35, 1.05) at the identity root: (0.0216, 2.4255, 80.187). Near misses: unscaled (Z 76.369); width and
    ///     height swapped (Z 103.098).
    /// </summary>
    [Fact]
    public async Task AnOrcManIsWiderAndTaller()
    {
        var (records, discovery) = await MasterAsync();
        using var archives = Open(discovery);
        var ids = Tes3IdIndex.For(records);
        var orc = records.GenericRecords.First(record => record.RecordType == "NPC_" &&
            record.Tes3 is { Deleted: false, Actor: { } actor } &&
            string.Equals(actor.Race, "Orc", StringComparison.OrdinalIgnoreCase) &&
            (actor.Flags.GetValueOrDefault() & 0x1) == 0 && string.IsNullOrEmpty(actor.Model) &&
            ids.Resolve(record.EditorId, Tes3ReferenceFields.Actors).FormId == record.FormId);
        var plan = MorrowindActorComposer.Compose(records, orc.FormId);

        var scene = Assert.IsType<GlbScene>(MorrowindActorSceneBuilder.Build(plan, archives).Scene);

        var bip01 = scene.Nodes.First(node =>
            string.Equals(node.LookupName, "Bip01", StringComparison.OrdinalIgnoreCase)).WorldTransform.Translation;
        Assert.InRange(Vector3.Distance(new Vector3(0.0216f, 2.4255f, 80.187f), bip01), 0f, 0.01f);
    }

    /// <summary>
    ///     huleeya (Argonian) stands on base_animKnA.nif and draws his tail: the race "Skins" NIF's skinned "Tri Tail"
    ///     (A R2.3: "Tri " + the BODY's part name, the Tail node's side -1). Near miss: the tail row skipped.
    /// </summary>
    [Fact]
    public async Task ABeastDrawsItsTail()
    {
        var (records, discovery) = await MasterAsync();
        using var archives = Open(discovery);
        var plan = MorrowindActorComposer.Compose(records, Resolve(records, "huleeya"));

        var scene = Assert.IsType<GlbScene>(MorrowindActorSceneBuilder.Build(plan, archives).Scene);

        Assert.EndsWith("base_animkna.nif", plan.SkeletonPath, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(scene.MeshParts, part => part.Skin is not null &&
                                                 part.Name.StartsWith("Tri Tail", StringComparison.OrdinalIgnoreCase));
    }

    private static uint Resolve(RecordCollection records, string actorId)
    {
        var formId = MorrowindActorComposer.ResolveActor(records, actorId);
        Assert.True(formId.HasValue, actorId);
        return formId.GetValueOrDefault();
    }

    private static MeshArchiveSet Open(BsaDiscoveryResult discovery)
    {
        if (discovery.MeshPlan is { } plan)
        {
            return MeshArchiveSet.Open(plan);
        }

        var extra = discovery.MeshesBsaPaths.Length > 1 ? discovery.MeshesBsaPaths[1..] : null;
        return MeshArchiveSet.Open(discovery.MeshesBsaPaths[0], extra);
    }

    private static async Task<(RecordCollection Records, BsaDiscoveryResult Discovery)> MasterAsync()
    {
        var esm = RealAssetPaths.Masters.Morrowind();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(esm is null, RealAssetPaths.SkipMessage("Morrowind.esm"));

        var result = await RealAssetEsmCache.LoadAsync(esm, TestContext.Current.CancellationToken);
        var discovery = AssetSourceDiscovery.Discover(esm, includeLooseFiles: true,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(discovery.HasMeshes, "The production Data mount found no mesh source beside " + esm);
        return (result.Records, discovery);
    }
}
