using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Morrowind;

/// <summary>
///     The Morrowind scene builder on tiny 4.0.0.2 files (<see cref="MorrowindNif4002Fixture" />). Every expected point
///     is worked by hand below from the reads (MW-ACTORS-READS A R1.2 to R1.7, R2.1 to R2.8, B R7, R8, R10) for corner
///     0 of the fixture triangle, (1, 0, 0); a quarter turn about Z takes X to Y. Each test also asserts the value the
///     first design's rule (ACTORS-MW-BODYPARTS 6.1: shape x mirror x slot-node world, the part root composed) gives,
///     and that it is not produced.
/// </summary>
public sealed class MorrowindActorSceneBuilderTests
{
    private const string SkeletonPath = @"meshes\base_anim.nif";
    private const string XSkeletonPath = @"meshes\xbase_anim.nif";
    private const string RigidModel = @"meshes\a\rigid.nif";
    private const string RootShapeModel = @"meshes\a\rootshape.nif";
    private const string TurnedUnderRootModel = @"meshes\a\turnedunderroot.nif";
    private const string TurnedRootShapeModel = @"meshes\a\turnedrootshape.nif";
    private const string SkinnedModel = @"meshes\b\skins.nif";

    private static readonly ushort[] ReversedTriangle = [0, 2, 1];

    private static readonly string[] CreatureDrawnShapes = ["Body", "Tri Bounding Box"];

    /// <summary>
    ///     A R1.2 to R1.6: the left forearm part hangs under "Bip01 L Forearm" (world (5, 0, 10)) with "Left Forearm"'s
    ///     stored translation (1, 0, 0) and quarter turn, its scale 2 left out, the part root's (0, 0, 3) replaced, and
    ///     an X mirror in the slot frame: (1, 0, 0) -> (-1, 0, 0) -> turn (0, -1, 0) -> + (1, 0, 0) -> + (5, 0, 10) =
    ///     (6, -1, 10). The right one: (1, 0, 0) -> (0, 1, 0) -> + (-1, 0, 0) -> + (-5, 0, 10) = (-6, 1, 10). Near
    ///     misses: no mirror on the left (6, 1, 10); the first design's product with the node's world and the root's
    ///     translation composed, (1, 0, 3) x mirror x scale 2 x turn + (1, 0, 0) + (5, 0, 10) = (6, -2, 16).
    /// </summary>
    [Fact]
    public void RigidPartsHangUnderTheSlotParentWithTheLeftMirrored()
    {
        using var folder = Folder();
        folder.Write(RigidModel, MorrowindNif4002Fixture.RigidPart());
        using var archives = folder.Open();

        var build = MorrowindActorSceneBuilder.Build(
            Plan(Part(MorrowindPartSlot.LeftForearm, RigidModel), Part(MorrowindPartSlot.RightForearm, RigidModel)),
            archives);

        var scene = Assert.IsType<GlbScene>(build.Scene);
        Assert.Equal(2, scene.MeshParts.Count);
        var left = Corner(scene.MeshParts[0]);
        AssertClose(new Vector3(6, -1, 10), left);
        Assert.NotEqual(new Vector3(6, 1, 10), Round(left));
        Assert.NotEqual(new Vector3(6, -2, 16), Round(left));
        AssertClose(new Vector3(-6, 1, 10), Corner(scene.MeshParts[1]));
    }

    /// <summary>
    ///     A R1.8 / A open 6 (ours): a mirrored rigid part's triangles are wound the other way, (0, 1, 2) -> (0, 2, 1);
    ///     the right one keeps its winding. Near miss: the mirror leaving the winding as stored (the first design
    ///     reversed it too, so no first-design value differs here; the rule stays ours).
    /// </summary>
    [Fact]
    public void MirroredRigidPartsAreRewound()
    {
        using var folder = Folder();
        folder.Write(RigidModel, MorrowindNif4002Fixture.RigidPart());
        using var archives = folder.Open();

        var build = MorrowindActorSceneBuilder.Build(
            Plan(Part(MorrowindPartSlot.LeftForearm, RigidModel), Part(MorrowindPartSlot.RightForearm, RigidModel)),
            archives);

        var scene = Assert.IsType<GlbScene>(build.Scene);
        Assert.Equal(ReversedTriangle, scene.MeshParts[0].Submesh.Triangles);
        Assert.Equal(MorrowindNif4002Fixture.Triangle, scene.MeshParts[1].Submesh.Triangles);
    }

    /// <summary>
    ///     A R1.2, R1.7: a shield hangs under "Shield Bone" itself with identity, never mirrored (Shield Bone is side
    ///     0, though it hangs on the left arm): bone world = scale 2, turn, (0, 3, 0), then (5, 0, 10); (1, 0, 0) ->
    ///     (2, 0, 0) -> (0, 2, 0) -> (0, 5, 0) -> (5, 5, 10). Near misses: mirrored (5, 1, 10); the root's (0, 0, 3)
    ///     composed (5, 5, 16).
    /// </summary>
    [Fact]
    public void ShieldHangsOnShieldBoneUnmirrored()
    {
        using var folder = Folder();
        folder.Write(RigidModel, MorrowindNif4002Fixture.RigidPart());
        using var archives = folder.Open();

        var build = MorrowindActorSceneBuilder.Build(Plan(Part(MorrowindPartSlot.Shield, RigidModel)), archives);

        var corner = Corner(Assert.Single(Assert.IsType<GlbScene>(build.Scene).MeshParts));
        AssertClose(new Vector3(5, 5, 10), corner);
        Assert.NotEqual(new Vector3(5, 1, 10), Round(corner));
        Assert.NotEqual(new Vector3(5, 5, 16), Round(corner));
        Assert.Equal(MorrowindNif4002Fixture.Triangle, Assert.Single(build.Scene!.MeshParts).Submesh.Triangles);
    }

    /// <summary>
    ///     MW-ACTORS-PLACE (read: the model loader wraps a shape root in a new identity node, 0x4ed6c0, and the attach
    ///     writes the slot's N on that wrapper, 0x474160..0x474205): a part whose root is the shape S = (0, 2, 0) hangs
    ///     in the slot with S below N, rows S x N x P, on both sides. Right: (1, 0, 0) + (0, 2, 0) = (1, 2, 0) -> turn
    ///     (-2, 1, 0) -> + (-1, 0, 0) -> + (-5, 0, 10) = (-8, 1, 10). Left, S x D x N x P: (1, 2, 0) -> (-1, 2, 0) ->
    ///     turn (-2, -1, 0) -> + (1, 0, 0) -> + (5, 0, 10) = (4, -1, 10). Near misses on the right: the code before
    ///     MW-ACTORS-PLACE, N dropped (S x P) (-4, 2, 10); S replaced by N (N x P) (-6, 1, 10); the wrong order
    ///     (N x S x P) (-6, 3, 10).
    /// </summary>
    [Fact]
    public void ARootShapeHangsInItsSlotWithItsOwnTransformBelow()
    {
        using var folder = Folder();
        folder.Write(RootShapeModel, MorrowindNif4002Fixture.RootShapePart());
        using var archives = folder.Open();

        var build = MorrowindActorSceneBuilder.Build(
            Plan(Part(MorrowindPartSlot.RightForearm, RootShapeModel),
                Part(MorrowindPartSlot.LeftForearm, RootShapeModel)),
            archives);

        var scene = Assert.IsType<GlbScene>(build.Scene);
        var right = Corner(scene.MeshParts[0]);
        AssertClose(new Vector3(-8, 1, 10), right);
        Assert.NotEqual(new Vector3(-4, 2, 10), Round(right));
        Assert.NotEqual(new Vector3(-6, 1, 10), Round(right));
        Assert.NotEqual(new Vector3(-6, 3, 10), Round(right));
        AssertClose(new Vector3(4, -1, 10), Corner(scene.MeshParts[1]));
    }

    /// <summary>
    ///     MW-ACTORS-PLACE, a node root on the right (read: the per-use loader resets the root to scale 1, identity
    ///     and zero, 0x4efb18..0x4efb50, before the attach writes N): the root "Root" (0, 0, 3), a quarter turn about
    ///     Z and scale 3 (not the slot node's 2, so the two scale faults differ) is dropped whole; the shape's own
    ///     quarter turn about Y and (3, 2, 0) stays below N, rows S x N x P. (1, 0, 0) -> turn Y (0, 0, -1) -> +
    ///     (3, 2, 0) = (3, 2, -1) -> turn Z (-2, 3, -1) -> + (-1, 0, 0) -> + (-5, 0, 10) = (-8, 3, 9), the same point
    ///     as the shape-root cell. Near misses: the code before MW-ACTORS-PLACE, the root's scale 3 kept (-12, 9, 7);
    ///     the slot node's scale 2 kept (-10, 6, 8); the root composed (S x Root x N x P) (-15, -6, 10); the shape's
    ///     own turn lost (-8, 4, 10); the wrong order (N x S x P) (-2, 3, 11).
    /// </summary>
    [Fact]
    public void ANodeRootOnTheRightIsDroppedWithItsScale()
    {
        using var folder = Folder();
        folder.Write(TurnedUnderRootModel, MorrowindNif4002Fixture.TurnedShapeUnderRootPart(3f));
        using var archives = folder.Open();

        var build = MorrowindActorSceneBuilder.Build(Plan(Part(MorrowindPartSlot.RightForearm, TurnedUnderRootModel)),
            archives);

        var corner = Corner(Assert.Single(Assert.IsType<GlbScene>(build.Scene).MeshParts));
        AssertClose(new Vector3(-8, 3, 9), corner);
        Assert.NotEqual(new Vector3(-12, 9, 7), Round(corner));
        Assert.NotEqual(new Vector3(-10, 6, 8), Round(corner));
        Assert.NotEqual(new Vector3(-15, -6, 10), Round(corner));
        Assert.NotEqual(new Vector3(-8, 4, 10), Round(corner));
        Assert.NotEqual(new Vector3(-2, 3, 11), Round(corner));
    }

    /// <summary>
    ///     MW-ACTORS-PLACE, a node root on the left (read, A R1.4 to R1.6 and the re-read): the root (0, 0, 3), a
    ///     quarter turn about Z, scale 1 (the left root's scale is an open read, so this cell does not pin it) is
    ///     dropped; the mirror sits between the shape's own transform and N, rows S x D x N x P. (3, 2, -1) -> (-3, 2,
    ///     -1) -> turn Z (-2, -3, -1) -> + (1, 0, 0) -> + (5, 0, 10) = (4, -3, 9). Unchanged by MW-ACTORS-PLACE. Near
    ///     misses: no mirror (4, 3, 9); the mirror before the shape's transform (D x S x N x P) (4, 3, 11); the root
    ///     composed (S x Root x D x N x P) (3, 2, 12).
    /// </summary>
    [Fact]
    public void ANodeRootOnTheLeftIsMirroredBetweenTheShapeAndTheSlot()
    {
        using var folder = Folder();
        folder.Write(TurnedUnderRootModel, MorrowindNif4002Fixture.TurnedShapeUnderRootPart(1f));
        using var archives = folder.Open();

        var build = MorrowindActorSceneBuilder.Build(Plan(Part(MorrowindPartSlot.LeftForearm, TurnedUnderRootModel)),
            archives);

        var corner = Corner(Assert.Single(Assert.IsType<GlbScene>(build.Scene).MeshParts));
        AssertClose(new Vector3(4, -3, 9), corner);
        Assert.NotEqual(new Vector3(4, 3, 9), Round(corner));
        Assert.NotEqual(new Vector3(4, 3, 11), Round(corner));
        Assert.NotEqual(new Vector3(3, 2, 12), Round(corner));
    }

    /// <summary>
    ///     MW-ACTORS-PLACE, a shape root with a ROTATION of its own on the right (read, the loader's wrapper): S, a
    ///     quarter turn about Y and (3, 2, 0), does not commute with N's quarter turn about Z, so S x N and N x S
    ///     differ. Rows S x N x P: (3, 2, -1) -> turn Z (-2, 3, -1) -> + (-1, 0, 0) -> + (-5, 0, 10) = (-8, 3, 9).
    ///     Near misses: the code before MW-ACTORS-PLACE, N dropped (S x P) (-2, 2, 9); S replaced by N (-6, 1, 10);
    ///     the wrong order (N x S x P) (-2, 3, 11); the shape's own turn lost, its translation kept (-8, 4, 10).
    /// </summary>
    [Fact]
    public void ATurnedRootShapeOnTheRightComposesBelowTheSlot()
    {
        using var folder = Folder();
        folder.Write(TurnedRootShapeModel, MorrowindNif4002Fixture.TurnedRootShapePart());
        using var archives = folder.Open();

        var build = MorrowindActorSceneBuilder.Build(Plan(Part(MorrowindPartSlot.RightForearm, TurnedRootShapeModel)),
            archives);

        var corner = Corner(Assert.Single(Assert.IsType<GlbScene>(build.Scene).MeshParts));
        AssertClose(new Vector3(-8, 3, 9), corner);
        Assert.NotEqual(new Vector3(-2, 2, 9), Round(corner));
        Assert.NotEqual(new Vector3(-6, 1, 10), Round(corner));
        Assert.NotEqual(new Vector3(-2, 3, 11), Round(corner));
        Assert.NotEqual(new Vector3(-8, 4, 10), Round(corner));
    }

    /// <summary>
    ///     MW-ACTORS-PLACE, a shape root with a rotation of its own on the left (read, the re-read's Q4: the mirror
    ///     node is built from the wrapper): rows S x D x N x P, (3, 2, -1) -> (-3, 2, -1) -> turn Z (-2, -3, -1) -> +
    ///     (1, 0, 0) -> + (5, 0, 10) = (4, -3, 9). Unchanged by MW-ACTORS-PLACE. Near misses: the mirror before the
    ///     shape's transform (D x S x N x P) (4, 3, 11); S replaced (D x N x P) (6, -1, 10); no mirror (4, 3, 9).
    /// </summary>
    [Fact]
    public void ATurnedRootShapeOnTheLeftIsMirroredBetweenTheShapeAndTheSlot()
    {
        using var folder = Folder();
        folder.Write(TurnedRootShapeModel, MorrowindNif4002Fixture.TurnedRootShapePart());
        using var archives = folder.Open();

        var build = MorrowindActorSceneBuilder.Build(Plan(Part(MorrowindPartSlot.LeftForearm, TurnedRootShapeModel)),
            archives);

        var corner = Corner(Assert.Single(Assert.IsType<GlbScene>(build.Scene).MeshParts));
        AssertClose(new Vector3(4, -3, 9), corner);
        Assert.NotEqual(new Vector3(4, 3, 11), Round(corner));
        Assert.NotEqual(new Vector3(6, -1, 10), Round(corner));
        Assert.NotEqual(new Vector3(4, 3, 9), Round(corner));
    }

    /// <summary>
    ///     B R10-1 to R10-3: an Orc man's race scale, width 1.35 and height 1.05, enters at the skeleton root
    ///     (identity), so the right forearm part's (-6, 1, 10) becomes (-8.1, 1.35, 10.5). Near misses: no scale (-6,
    ///     1, 10); width and height swapped (-6.3, 1.05, 13.5).
    /// </summary>
    [Fact]
    public void RaceScaleWidensAndLengthensTheActor()
    {
        using var folder = Folder();
        folder.Write(RigidModel, MorrowindNif4002Fixture.RigidPart());
        using var archives = folder.Open();

        var plan = Plan(Part(MorrowindPartSlot.RightForearm, RigidModel)) with
        {
            RaceScale = new MorrowindRaceScale(1.35f, 1.05f, 128, 120)
        };
        var build = MorrowindActorSceneBuilder.Build(plan, archives);

        var corner = Corner(Assert.Single(Assert.IsType<GlbScene>(build.Scene).MeshParts));
        AssertClose(new Vector3(-8.1f, 1.35f, 10.5f), corner);
        Assert.NotEqual(new Vector3(-6, 1, 10), Round(corner));
        Assert.NotEqual(new Vector3(-6.3f, 1.05f, 13.5f), Round(corner));
    }

    /// <summary>
    ///     A R2.6, R2.8, B R10-5: the skinned "Tri Chest" binds by bone name to the SKELETON's "Bip01" (0, 0, 10),
    ///     scaled like every bone (height 1.05: (0, 0, 10.5)); the part's own "Bip01" (0, 0, 99) is not in the scene.
    ///     Near misses: the skin bound to the part's own bone (99 high); the bone unscaled (10 high).
    /// </summary>
    [Fact]
    public void SkinnedShapesBindToTheScaledSkeletonByName()
    {
        using var folder = Folder();
        folder.Write(SkinnedModel, MorrowindNif4002Fixture.SkinnedPart(("Tri Chest", true)));
        using var archives = folder.Open();

        var plan = Plan(Part(MorrowindPartSlot.Chest, SkinnedModel, "Tri Chest")) with
        {
            RaceScale = new MorrowindRaceScale(1.35f, 1.05f, 128, 120)
        };
        var build = MorrowindActorSceneBuilder.Build(plan, archives);

        var scene = Assert.IsType<GlbScene>(build.Scene);
        var part = Assert.Single(scene.MeshParts);
        var skin = Assert.IsType<GlbSkinBinding>(part.Skin);
        var joint = scene.Nodes[Assert.Single(skin.JointNodeIndices)];
        Assert.Equal("Bip01", joint.LookupName);
        AssertClose(new Vector3(0, 0, 10.5f), joint.WorldTransform.Translation);
        Assert.DoesNotContain(scene.Nodes, node => Math.Abs(node.WorldTransform.Translation.Z - 99f) < 1e-3f);
    }

    /// <summary>
    ///     B rule 4, A R1.1, A R5.4, ruling 3: the skeleton's placeholder "Tri Left Forearm" is never drawn; a part on
    ///     "Tail", which this skeleton lacks, and a part whose NIF is missing are skipped and counted, and the actor is
    ///     still drawn. Near misses: the placeholder drawn (3 shapes); a refusal for the missing node or model.
    /// </summary>
    [Fact]
    public void MissingNodeAndModelSkipTheSlotOnly()
    {
        using var folder = Folder();
        folder.Write(RigidModel, MorrowindNif4002Fixture.RigidPart());
        using var archives = folder.Open();

        var build = MorrowindActorSceneBuilder.Build(
            Plan(Part(MorrowindPartSlot.Tail, RigidModel), Part(MorrowindPartSlot.RightForearm, @"meshes\a\none.nif"),
                Part(MorrowindPartSlot.LeftForearm, RigidModel)),
            archives);

        Assert.Equal(MorrowindActorRefusal.None, build.Refusal);
        var scene = Assert.IsType<GlbScene>(build.Scene);
        Assert.Single(scene.MeshParts);
        Assert.DoesNotContain(scene.MeshParts,
            part => part.Name.Contains("Tri Left Forearm", StringComparison.Ordinal));
        Assert.Contains(new MorrowindSceneSkip(MorrowindSceneSkipKind.SlotNodeMissing, "Tail", "item"), build.Skips);
        Assert.Contains(
            new MorrowindSceneSkip(MorrowindSceneSkipKind.PartModelMissing, @"meshes\a\none.nif", "item"),
            build.Skips);
    }

    /// <summary>
    ///     B R7-3 and B rule 3 (the x file first: ours): with only the plain skeleton present it is loaded; with both,
    ///     the x file (its "Bip01" 20 high) wins; with neither, the actor is refused with the skeleton's path. Near
    ///     miss: the plain file preferred when the x file exists (10 high).
    /// </summary>
    [Fact]
    public void TheXSkeletonComesFirstAndAMissingSkeletonRefuses()
    {
        using (var folder = Folder())
        {
            folder.Write(XSkeletonPath, MorrowindNif4002Fixture.Skeleton(bip01Height: 20f));
            folder.Write(SkinnedModel, MorrowindNif4002Fixture.SkinnedPart(("Tri Chest", true)));
            using var archives = folder.Open();
            var scene = Assert.IsType<GlbScene>(MorrowindActorSceneBuilder.Build(
                Plan(Part(MorrowindPartSlot.Chest, SkinnedModel, "Tri Chest")), archives).Scene);
            var joint = scene.Nodes[Assert.Single(Assert.Single(scene.MeshParts).Skin!.JointNodeIndices)];
            AssertClose(new Vector3(0, 0, 20), joint.WorldTransform.Translation);
        }

        using var empty = new MorrowindMeshFolder();
        using var none = empty.Open();
        var refused = MorrowindActorSceneBuilder.Build(Plan(Part(MorrowindPartSlot.Chest, SkinnedModel)), none);
        Assert.Null(refused.Scene);
        Assert.Equal(MorrowindActorRefusal.SkeletonNotFound, refused.Refusal);
        Assert.Equal(SkeletonPath, refused.RefusalSubject);
    }

    /// <summary>
    ///     B rule 5: a creature is its one NIF; its "Tri Shadow..." and "Tri Bip..." shapes are hidden, "Tri Bounding
    ///     Box" and its body are drawn. Near miss: the first design's helper rule, which also hid "Tri Bounding Box".
    /// </summary>
    [Fact]
    public void CreatureHidesShadowAndBipShapesOnly()
    {
        using var folder = Folder();
        const string Model = @"meshes\r\crab.nif";
        folder.Write(Model,
            MorrowindNif4002Fixture.Creature("Body", "Tri Shadow", "Tri Bip01 Dummy", "Tri Bounding Box"));
        using var archives = folder.Open();

        var plan = new MorrowindActorPlan
        {
            ActorId = "crab",
            FormId = 0x200,
            IsCreature = true,
            SkeletonPath = Model,
            SkeletonFiles = [Model]
        };
        var build = MorrowindActorSceneBuilder.Build(plan, archives);

        var names = Assert.IsType<GlbScene>(build.Scene).MeshParts.Select(part => part.Name)
            .OrderBy(name => name, StringComparer.Ordinal).ToArray();
        Assert.Equal(CreatureDrawnShapes, names);
    }

    /// <summary>
    ///     A refused plan draws nothing and keeps its refusal (ruling 3: a refusal is stated, never drawn). It has no
    ///     first-design value to differ from: it fails only if a refused plan is drawn.
    /// </summary>
    [Fact]
    public void ARefusedPlanIsNotDrawn()
    {
        using var folder = Folder();
        using var archives = folder.Open();

        var plan = Plan() with
        {
            Refusal = MorrowindActorRefusal.RaceNotFound,
            RefusalSubject = "Nobody"
        };
        var build = MorrowindActorSceneBuilder.Build(plan, archives);

        Assert.Null(build.Scene);
        Assert.Equal(MorrowindActorRefusal.RaceNotFound, build.Refusal);
        Assert.Equal("Nobody", build.RefusalSubject);
    }

    /// <summary>
    ///     Fix B1: the skeleton loaded but the NPC's one part (on "Tail", which this skeleton lacks) could not be
    ///     drawn: refused with its own reason, the count of planned parts, and the skip kept. Near miss: the earlier
    ///     package's PartModelNotFound naming the skeleton that was found (meshes\base_anim.nif).
    /// </summary>
    [Fact]
    public void AnNpcWithNothingDrawableSaysSoWithoutNamingAFoundFile()
    {
        using var folder = Folder();
        folder.Write(RigidModel, MorrowindNif4002Fixture.RigidPart());
        using var archives = folder.Open();

        var build = MorrowindActorSceneBuilder.Build(Plan(Part(MorrowindPartSlot.Tail, RigidModel)), archives);

        Assert.Null(build.Scene);
        Assert.Equal(MorrowindActorRefusal.NoPartDrawable, build.Refusal);
        Assert.Equal("1", build.RefusalSubject);
        Assert.NotEqual(SkeletonPath, build.RefusalSubject);
        Assert.Contains(build.Skips, skip => skip.Kind == MorrowindSceneSkipKind.SlotNodeMissing);
    }

    /// <summary>
    ///     Fix B1: a creature whose model loads but holds only hidden shapes ("Tri Shadow") is refused as holding
    ///     nothing to draw, with no file named. Near miss: PartModelNotFound naming the model that was loaded.
    /// </summary>
    [Fact]
    public void ACreatureModelWithOnlyHiddenShapesHoldsNothingToDraw()
    {
        using var folder = Folder();
        const string Model = @"meshes\r\shadow.nif";
        folder.Write(Model, MorrowindNif4002Fixture.Creature("Tri Shadow"));
        using var archives = folder.Open();

        var build = MorrowindActorSceneBuilder.Build(new MorrowindActorPlan
        {
            ActorId = "shade",
            FormId = 0x201,
            IsCreature = true,
            SkeletonPath = Model,
            SkeletonFiles = [Model]
        }, archives);

        Assert.Null(build.Scene);
        Assert.Equal(MorrowindActorRefusal.CreatureNothingDrawable, build.Refusal);
        Assert.Null(build.RefusalSubject);
    }

    /// <summary>
    ///     A R2.6 and fix B2/B13: a skinned part whose search finds no shape for its name ("Tri Neck" asked, only "Tri
    ///     Chest" stored) draws nothing of it, and the skip is counted with the part's label. Near miss: the first
    ///     design's "all shapes when none names the slot" (the chest drawn).
    /// </summary>
    [Fact]
    public void ASkinnedPartWithoutItsShapeIsCountedAndNotDrawn()
    {
        using var folder = Folder();
        folder.Write(SkinnedModel, MorrowindNif4002Fixture.SkinnedPart(("Tri Chest", true)));
        folder.Write(RigidModel, MorrowindNif4002Fixture.RigidPart());
        using var archives = folder.Open();

        var build = MorrowindActorSceneBuilder.Build(
            Plan(Part(MorrowindPartSlot.Chest, SkinnedModel, "Tri Neck"), Part(MorrowindPartSlot.RightForearm,
                RigidModel)),
            archives);

        var scene = Assert.IsType<GlbScene>(build.Scene);
        Assert.DoesNotContain(scene.MeshParts, part => part.Skin is not null);
        Assert.Contains(new MorrowindSceneSkip(MorrowindSceneSkipKind.NoShapeSelected,
            SkinnedModel + ":Tri Neck", "item"), build.Skips);
    }

    /// <summary>
    ///     Fix B3, read A R2.6 and B R10-5: a skinned part with no "Bip01" object is drawn whole on its OWN bone
    ///     ("Chest" at (0, 0, 5) under its identity root), hung under the slot node's parent ("Bip01", (0, 0, 10)), its
    ///     root counter-scaled. With the Orc's W 1.35 and H 1.05 the parent world is (0, 0, 10) then diag(1.35, 1.35,
    ///     1.05); (1, 0, 0) on the bone: (1, 0, 5) -> counter-scale (1/1.35, 0, 5/1.05) -> + (0, 0, 10) -> scale (1, 0,
    ///     15.5). Near misses: the earlier package's rebind by name to the skeleton's "Chest" ((0, 0, 10) scaled:
    ///     (1.35, 0, 10.5)); no counter-scale (1.35, 0, 15.75).
    /// </summary>
    [Fact]
    public void ASkinnedPartWithoutBip01HangsWholeOnItsOwnBones()
    {
        using var folder = Folder();
        folder.Write(SkinnedModel, MorrowindNif4002Fixture.SkinnedPartOnBone("Chest", new Vector3(0, 0, 5)));
        using var archives = folder.Open();

        var plan = Plan(Part(MorrowindPartSlot.Chest, SkinnedModel, "Tri Chest")) with
        {
            RaceScale = new MorrowindRaceScale(1.35f, 1.05f, 128, 120)
        };
        var build = MorrowindActorSceneBuilder.Build(plan, archives);

        var scene = Assert.IsType<GlbScene>(build.Scene);
        var part = Assert.Single(scene.MeshParts);
        var skin = Assert.IsType<GlbSkinBinding>(part.Skin);
        var joint = Assert.Single(skin.JointNodeIndices);
        var corner = Vector3.Transform(new Vector3(1, 0, 0),
            skin.InverseBindMatrices[0] * scene.Nodes[joint].WorldTransform);
        AssertClose(new Vector3(1f, 0f, 15.5f), corner);
        Assert.NotEqual(new Vector3(1.35f, 0f, 10.5f), Round(corner));
        Assert.NotEqual(new Vector3(1.35f, 0f, 15.75f), Round(corner));
    }

    /// <summary>
    ///     The portrait's part ownership: each mesh part records the planned part that placed it, in mesh-part order,
    ///     a skipped slot ("Tail", which this skeleton lacks) recording none. Near miss: owners by model path, which
    ///     cannot tell the skins NIF's chest from its other shapes.
    /// </summary>
    [Fact]
    public void EachMeshPartRecordsThePlannedPartThatPlacedIt()
    {
        using var folder = Folder();
        folder.Write(RigidModel, MorrowindNif4002Fixture.RigidPart());
        folder.Write(SkinnedModel, MorrowindNif4002Fixture.SkinnedPart(("Tri Chest", true)));
        using var archives = folder.Open();
        var right = Part(MorrowindPartSlot.RightForearm, RigidModel);
        var tail = Part(MorrowindPartSlot.Tail, RigidModel);
        var chest = Part(MorrowindPartSlot.Chest, SkinnedModel, "Tri Chest");

        var build = MorrowindActorSceneBuilder.Build(Plan(right, tail, chest), archives);

        var scene = Assert.IsType<GlbScene>(build.Scene);
        Assert.Equal(scene.MeshParts.Count, build.PartOwners.Count);
        Assert.Collection(build.PartOwners,
            owner => Assert.Same(right, owner),
            owner => Assert.Same(chest, owner));
        Assert.NotNull(scene.MeshParts[1].Skin);
    }

    private static MorrowindMeshFolder Folder()
    {
        var folder = new MorrowindMeshFolder();
        folder.Write(SkeletonPath, MorrowindNif4002Fixture.Skeleton());
        return folder;
    }

    private static MorrowindPlannedPart Part(MorrowindPartSlot slot, string model, string shapeName = "")
    {
        return new MorrowindPlannedPart(slot, MorrowindSlotTable.NodeName(slot), MorrowindSlotTable.Side(slot),
            MorrowindPartLayer.Armor, "body", 0, model, shapeName, MorrowindPartSource.Armor, "item");
    }

    private static MorrowindActorPlan Plan(params MorrowindPlannedPart[] parts)
    {
        return new MorrowindActorPlan
        {
            ActorId = "actor",
            FormId = 0x100,
            IsCreature = false,
            SkeletonPath = SkeletonPath,
            SkeletonFiles = [XSkeletonPath, SkeletonPath],
            Parts = parts
        };
    }

    private static Vector3 Corner(GlbMeshPart part)
    {
        var positions = part.Submesh.Positions;
        return new Vector3(positions[0], positions[1], positions[2]);
    }

    private static Vector3 Round(Vector3 value)
    {
        return new Vector3(MathF.Round(value.X, 3), MathF.Round(value.Y, 3), MathF.Round(value.Z, 3));
    }

    private static void AssertClose(Vector3 expected, Vector3 actual)
    {
        Assert.InRange(Vector3.Distance(expected, actual), 0f, 1e-4f);
    }
}
