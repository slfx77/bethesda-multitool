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
    /// <summary>A part's vertex center on its thigh: the re-read's 2.10 and 2.11, with a margin.</summary>
    private const float OnThighDistance = 3f;

    /// <summary>The foot of the center on the thigh segment: the re-read's 48%, the hip joint (0%) excluded.</summary>
    private const float MinimumAlongThigh = 0.25f;

    private const float MaximumAlongThigh = 0.75f;

    /// <summary>The right center mirrored across x = 0 against the left: the re-read's 3.37, with a margin.</summary>
    private const float MirrorTolerance = 5f;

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
    ///     The portrait over the shipped skeletons, through the Actors service: a man (braynas hlervu, base_anim.nif),
    ///     a woman (farusea salas, base_anim_female.nif), an Argonian (huleeya, base_animKnA.nif) and the helmeted
    ///     ordinator bind "Bip01 Head", "Bip01 Neck", "Bip01 Spine2", both clavicles and both upper arms by exact name
    ///     and parent (ours, not read: the Character Studio biped hierarchy MorrowindActorPortraitPolicy assumes), with
    ///     head and chest parts; the mudcrab keeps the complete frame. Near miss: clavicles under "Bip01 Spine2", or
    ///     no "Bip01 Spine2", which would bind nobody and leave every portrait the whole standing figure.
    /// </summary>
    [Fact]
    public async Task HumanoidsBindThePortraitAndACreatureDoesNot()
    {
        var (records, discovery) = await MasterAsync();
        using var service = NpcBrowserService.TryCreateMorrowind(records, RealAssetPaths.Masters.Morrowind()!,
            discovery, cancellationToken: TestContext.Current.CancellationToken);
        Assert.NotNull(service);
        string[] actors = ["braynas hlervu", "farusea salas", "huleeya", "ordinator wander"];
        foreach (var actorId in actors)
        {
            var scene = service.BuildViewerScene(Resolve(records, actorId), headOnly: false, noEquip: false,
                noWeapon: false, cancellationToken: TestContext.Current.CancellationToken);

            Assert.NotNull(scene);
            var binding = Assert.IsType<BethesdaActorPortraitBinding>(scene.ActorPortrait);
            Assert.Equal("Bip01 Head", scene.Nodes[binding.HeadNode].LookupName);
            Assert.Equal("Bip01 Spine2", scene.Nodes[binding.ChestNode].LookupName);
            Assert.NotEmpty(binding.HeadParts);
            Assert.NotEmpty(binding.TorsoParts);
        }

        var creature = service.BuildCreatureViewerScene(Resolve(records, "mudcrab"),
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(creature);
        Assert.Null(creature.ActorPortrait);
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

    /// <summary>
    ///     MW-ACTORS-PLACE on braynas hlervu (FormID 0x000017A2, a Dark Elf man, race scale 1): his pants' upper leg
    ///     piece, C_M_Pants_UL_common01.nif, is a shape-rooted part on "Right Upper Leg" and "Left Upper Leg". By the
    ///     re-read's arithmetic (MW-ACTORS-LEFT reread/scripts/rr_place.out, on base_anim.nif) each piece's vertex
    ///     center lies on its thigh (thigh joint to calf joint): right 2.10 from the segment at 48% of its length,
    ///     left 2.11 at 48%; the right center mirrored across x = 0 lies 3.37 from the left one (the stored pose is
    ///     not symmetric). Bounds: within 3.0 of the segment, between 25% and 75% along it, and the mirror within
    ///     5.0. Near miss, the code before MW-ACTORS-PLACE: the right piece at the hip joint, lying sideways, 2.26
    ///     from the segment but at 2% of its length, and 14.12 from the mirrored left one (the distance alone would
    ///     not catch it; the position along the thigh and the mirror do). The left piece is the same in both. The
    ///     readers' numbers are on base_anim.nif, but the builder loads meshes\xbase_anim.nif first: the thigh bounds
    ///     measure against the skeleton the part hangs on, while the mirror bound assumes xbase_anim's stored pose is
    ///     as symmetric as base_anim's, which only the build's run settles.
    /// </summary>
    [Fact]
    public async Task BraynasHlervusUpperLegPiecesLieOnTheirThighsAsMirrorImages()
    {
        var (records, discovery) = await MasterAsync();
        using var archives = Open(discovery);
        var formId = Resolve(records, "braynas hlervu");
        Assert.Equal(0x000017A2u, formId);
        var plan = MorrowindActorComposer.Compose(records, formId);

        var scene = Assert.IsType<GlbScene>(MorrowindActorSceneBuilder.Build(plan, archives).Scene);

        var right = VertexCenter(Assert.Single(scene.MeshParts,
            part => string.Equals(part.FollowBoneName, "Right Upper Leg", StringComparison.Ordinal)));
        var left = VertexCenter(Assert.Single(scene.MeshParts,
            part => string.Equals(part.FollowBoneName, "Left Upper Leg", StringComparison.Ordinal)));
        var (rightDistance, rightAlong) =
            ToSegment(right, Joint(scene, "Bip01 R Thigh"), Joint(scene, "Bip01 R Calf"));
        var (leftDistance, leftAlong) =
            ToSegment(left, Joint(scene, "Bip01 L Thigh"), Joint(scene, "Bip01 L Calf"));
        Assert.InRange(rightDistance, 0f, OnThighDistance);
        Assert.InRange(rightAlong, MinimumAlongThigh, MaximumAlongThigh);
        Assert.InRange(leftDistance, 0f, OnThighDistance);
        Assert.InRange(leftAlong, MinimumAlongThigh, MaximumAlongThigh);
        Assert.InRange(Vector3.Distance(new Vector3(-right.X, right.Y, right.Z), left), 0f, MirrorTolerance);
    }

    private static Vector3 VertexCenter(GlbMeshPart part)
    {
        var positions = part.Submesh.Positions;
        Assert.True(positions.Length >= 3, part.Name);
        var sum = Vector3.Zero;
        for (var index = 0; index + 2 < positions.Length; index += 3)
        {
            sum += new Vector3(positions[index], positions[index + 1], positions[index + 2]);
        }

        return sum / (positions.Length / 3);
    }

    private static Vector3 Joint(GlbScene scene, string name)
    {
        return scene.Nodes.First(node => string.Equals(node.LookupName, name, StringComparison.OrdinalIgnoreCase))
            .WorldTransform.Translation;
    }

    /// <summary>The distance of a point to the segment a..b, and where along it (0 at a, 1 at b) it lies.</summary>
    private static (float Distance, float Along) ToSegment(Vector3 point, Vector3 a, Vector3 b)
    {
        var axis = b - a;
        var along = Math.Clamp(Vector3.Dot(point - a, axis) / axis.LengthSquared(), 0f, 1f);
        return (Vector3.Distance(point, a + along * axis), along);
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
