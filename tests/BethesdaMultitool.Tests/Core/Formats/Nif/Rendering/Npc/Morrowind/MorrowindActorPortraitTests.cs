using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Morrowind;

/// <summary>
///     A Morrowind NPC is framed by its head and upper shoulders from its own biped bones and from the planned part
///     that placed each mesh part (<see cref="MorrowindSceneBuild.PartOwners" />); every unresolved rig keeps the
///     complete-actor frame. The scenes are small and synthetic, laid out as the scene builder lays them out: the
///     skeleton's nodes with the slot nodes among them, and each rigid part baked into world space under its own
///     identity node with the slot node as its follow bone.
/// </summary>
public sealed class MorrowindActorPortraitTests
{
    private const string HeadModel = @"meshes\b\b_n_dark elf_m_head_01.nif";
    private const string HairModel = @"meshes\b\b_n_dark elf_m_hair_01.nif";
    private const string SkinsModel = @"meshes\b\b_n_dark elf_m_skins.nif";
    private const string HelmetModel = @"meshes\a\a_iron_helmet.nif";
    private const string HoodModel = @"meshes\c\c_m_hood_01.nif";

    /// <summary>
    ///     The head, hair and chest slots and the four biped bones bind; the hand cut from the same skins NIF as the
    ///     chest is not torso, and the slot nodes "Head" and "Chest" are never taken for the bones. The crop is the
    ///     head bone and the head and hair geometry: (-5, -4, 116) to (5, 5, 131).
    /// </summary>
    [Fact]
    public void AnNpcBindsItsHeadHairChestAndShoulderBones()
    {
        var (scene, owners) = Fixture();

        var binding = Assert.IsType<BethesdaActorPortraitBinding>(BethesdaActorPortraitPolicy.Bind(scene, owners));

        Assert.Equal("Bip01 Head", scene.Nodes[binding.HeadNode].LookupName);
        Assert.Equal("Bip01 Spine2", scene.Nodes[binding.ChestNode].LookupName);
        Assert.Equal("Bip01 L UpperArm", scene.Nodes[binding.LeftShoulderNode].LookupName);
        Assert.Equal("Bip01 R UpperArm", scene.Nodes[binding.RightShoulderNode].LookupName);
        Assert.Equal([0, 1], binding.HeadParts.Order());
        Assert.Equal([2], binding.TorsoParts.Order());
        var vertices = scene.MeshParts.SelectMany((part, index) =>
            Vertices(part).Select(position => (index, position)));
        Assert.True(BethesdaActorPortraitPolicy.TryResolveBounds(binding,
            index => scene.Nodes[index].WorldTransform, vertices, out var bounds));
        Assert.Equal(new Vector3(-5, -4, 116), bounds.Minimum);
        Assert.Equal(new Vector3(5, 5, 131), bounds.Maximum);
    }

    /// <summary>A missing, duplicated or reparented biped bone cannot select a portrait.</summary>
    /// <param name="bone">The bone changed.</param>
    /// <param name="change">The deliberate identity or topology defect.</param>
    [Theory]
    [InlineData("Bip01 Head", "duplicate")]
    [InlineData("Bip01 Head", "missing")]
    [InlineData("Bip01 Head", "wrong-parent")]
    [InlineData("Bip01 Spine2", "missing")]
    [InlineData("Bip01 L Clavicle", "wrong-parent")]
    [InlineData("Bip01 R UpperArm", "duplicate")]
    public void AnUnresolvedBipedKeepsTheCompleteFrame(string bone, string change)
    {
        var (scene, owners) = Fixture();
        Assert.NotNull(BethesdaActorPortraitPolicy.Bind(scene, owners));
        var index = scene.Nodes.FindIndex(candidate => candidate.LookupName == bone);
        var original = scene.Nodes[index];
        if (change == "duplicate")
        {
            scene.AddNode("Another" + original.Name, original.ParentIndex, original.LocalTransform,
                original.WorldTransform, BethesdaViewerNodeRole.Skeleton, original.LookupName);
        }
        else
        {
            scene.Nodes[index] = new BethesdaViewerNode
            {
                Name = original.Name,
                LookupName = change == "missing" ? "Unqualified" : original.LookupName,
                ParentIndex = change == "wrong-parent" ? scene.Nodes[original.ParentIndex!.Value].ParentIndex
                    : original.ParentIndex,
                LocalTransform = original.LocalTransform,
                WorldTransform = original.WorldTransform,
                Role = original.Role
            };
        }

        Assert.Null(BethesdaActorPortraitPolicy.Bind(scene, owners));
    }

    /// <summary>
    ///     A part NIF drawn whole on its own bones (A R2.6) brings attachment nodes, which may repeat a bone's name;
    ///     they are not the skeleton and do not make it ambiguous.
    /// </summary>
    [Fact]
    public void APartsOwnBonesDoNotMakeTheSkeletonAmbiguous()
    {
        var (scene, owners) = Fixture();
        scene.AddNode("PartHead", 0, Matrix4x4.Identity, Matrix4x4.Identity, BethesdaViewerNodeRole.Attachment,
            "Bip01 Head");

        Assert.NotNull(BethesdaActorPortraitPolicy.Bind(scene, owners));
    }

    /// <summary>
    ///     A creature, another game's scene, a mesh part no planned part owns, an actor whose head and hair were not
    ///     drawn and one whose chest slot was not drawn keep the complete-actor frame.
    /// </summary>
    /// <param name="change">The deliberate defect.</param>
    [Theory]
    [InlineData("creature")]
    [InlineData("oblivion")]
    [InlineData("unowned")]
    [InlineData("no-head")]
    [InlineData("no-chest")]
    public void AnUnqualifiedActorKeepsTheCompleteFrame(string change)
    {
        var (scene, owners) = change switch
        {
            "creature" => Fixture(BethesdaViewerScenePurpose.CreatureAppearance),
            "oblivion" => Fixture(game: BethesdaGame.Oblivion),
            _ => Fixture()
        };
        if (change == "unowned")
        {
            owners.RemoveAt(owners.Count - 1);
        }
        else if (change == "no-head")
        {
            owners[0] = Planned(MorrowindPartSlot.Neck, HeadModel, MorrowindPartSource.RaceSkin);
            owners[1] = Planned(MorrowindPartSlot.Neck, HairModel, MorrowindPartSource.RaceSkin);
        }
        else if (change == "no-chest")
        {
            owners[2] = Planned(MorrowindPartSlot.Groin, SkinsModel, MorrowindPartSource.RaceSkin);
        }

        Assert.Null(BethesdaActorPortraitPolicy.Bind(scene, owners));
    }

    /// <summary>
    ///     A helmet the composer drew in the head slot (an ARMO part of INDX 0, which also empties the hair, A R3.13)
    ///     is the head the portrait frames.
    /// </summary>
    [Fact]
    public void AHelmetInTheHeadSlotIsTheHead()
    {
        var (scene, owners) = Fixture();
        scene.MeshParts[0] = Rigid(scene, HelmetModel, "Head", [-6, -5, 114, 6, -5, 114, 0, 6, 133]);
        owners[0] = Planned(MorrowindPartSlot.Head, HelmetModel, MorrowindPartSource.Armor, "iron_helmet");
        scene.MeshParts.RemoveAt(1);
        owners.RemoveAt(1);

        var binding = Assert.IsType<BethesdaActorPortraitBinding>(BethesdaActorPortraitPolicy.Bind(scene, owners));

        Assert.Equal([0], binding.HeadParts.Order());
        Assert.Equal([1], binding.TorsoParts.Order());
    }

    /// <summary>A hood the composer drew in the hair slot (a CLOT part of INDX 1) joins the head.</summary>
    [Fact]
    public void AHoodInTheHairSlotJoinsTheHead()
    {
        var (scene, owners) = Fixture();
        scene.MeshParts[1] = Rigid(scene, HoodModel, "Head", [-6, -5, 116, 6, -5, 116, 0, 6, 132]);
        owners[1] = Planned(MorrowindPartSlot.Hair, HoodModel, MorrowindPartSource.Clothing, "hood");

        var binding = Assert.IsType<BethesdaActorPortraitBinding>(BethesdaActorPortraitPolicy.Bind(scene, owners));

        Assert.Equal([0, 1], binding.HeadParts.Order());
    }

    /// <summary>
    ///     A skinned head-slot part bound only under "Bip01 Head" is head geometry; one bound to the neck would widen
    ///     the crop to the shoulders and keeps the complete frame instead.
    /// </summary>
    /// <param name="onHead">Whether the skin binds the head bone or the neck bone.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASkinnedHeadPartMustStayOnTheHead(bool onHead)
    {
        var (scene, owners) = Fixture();
        var bone = scene.Nodes.FindIndex(node => node.LookupName == (onHead ? "Bip01 Head" : "Bip01 Neck"));
        scene.MeshParts[1] = Skinned(HairModel, bone);

        var binding = BethesdaActorPortraitPolicy.Bind(scene, owners);

        Assert.Equal(onHead, binding is not null);
    }

    /// <summary>
    ///     A Morrowind NPC as the builder lays it out: "base_anim.NIF" > "Bip01" > "Bip01 Spine2" (the slot node
    ///     "Chest" under it) > "Bip01 Neck" > "Bip01 Head" (the slot node "Head" under it), both clavicles under the
    ///     neck and each upper arm under its clavicle; the rigid head and hair on the "Head" slot, and the skins NIF's
    ///     chest on "Bip01 Spine2" and its right hand on "Bip01 R UpperArm".
    /// </summary>
    /// <param name="purpose">The scene's purpose.</param>
    /// <param name="game">The scene's game.</param>
    /// <returns>The scene and the planned part that placed each of its four mesh parts.</returns>
    private static (BethesdaViewerScene Scene, List<MorrowindPlannedPart> Owners) Fixture(
        BethesdaViewerScenePurpose purpose = BethesdaViewerScenePurpose.NpcAppearance,
        BethesdaGame game = BethesdaGame.Morrowind)
    {
        var scene = new BethesdaViewerScene("synthetic-morrowind-actor", purpose, game: game);
        var root = Node("base_anim.NIF", 0, Vector3.Zero);
        var bip01 = Node("Bip01", root, new Vector3(0, 0, 70));
        var spine2 = Node("Bip01 Spine2", bip01, new Vector3(0, 0, 100));
        Node("Chest", spine2, new Vector3(0, 0, 100));
        var neck = Node("Bip01 Neck", spine2, new Vector3(0, 0, 112));
        var head = Node("Bip01 Head", neck, new Vector3(0, 0, 118));
        Node("Head", head, new Vector3(0, 0, 120));
        var leftClavicle = Node("Bip01 L Clavicle", neck, new Vector3(3, 0, 110));
        Node("Bip01 L UpperArm", leftClavicle, new Vector3(14, 0, 106));
        var rightClavicle = Node("Bip01 R Clavicle", neck, new Vector3(-3, 0, 110));
        var rightUpperArm = Node("Bip01 R UpperArm", rightClavicle, new Vector3(-14, 0, 106));
        scene.MeshParts.Add(Rigid(scene, HeadModel, "Head", [-4, -3, 116, 4, -3, 116, 0, 5, 128]));
        scene.MeshParts.Add(Rigid(scene, HairModel, "Head", [-5, -4, 122, 5, -4, 122, 0, 4, 131]));
        scene.MeshParts.Add(Skinned(SkinsModel, spine2));
        scene.MeshParts.Add(Skinned(SkinsModel, rightUpperArm));
        List<MorrowindPlannedPart> owners =
        [
            Planned(MorrowindPartSlot.Head, HeadModel, MorrowindPartSource.Head),
            Planned(MorrowindPartSlot.Hair, HairModel, MorrowindPartSource.Hair),
            Planned(MorrowindPartSlot.Chest, SkinsModel, MorrowindPartSource.RaceSkin),
            Planned(MorrowindPartSlot.RightHand, SkinsModel, MorrowindPartSource.RaceSkin)
        ];
        return (scene, owners);

        int Node(string name, int parent, Vector3 position) => scene.AddNode(name + "_source", parent,
            Matrix4x4.Identity, Matrix4x4.CreateTranslation(position), BethesdaViewerNodeRole.Skeleton, name);
    }

    /// <summary>A planned part as the composer writes it, in its slot's node and side.</summary>
    /// <param name="slot">The INDX slot.</param>
    /// <param name="model">The part's model path.</param>
    /// <param name="source">Where the part comes from.</param>
    /// <param name="itemId">The item's id for an item part.</param>
    /// <returns>The planned part.</returns>
    private static MorrowindPlannedPart Planned(MorrowindPartSlot slot, string model, MorrowindPartSource source,
        string? itemId = null)
    {
        var layer = source switch
        {
            MorrowindPartSource.Armor => MorrowindPartLayer.Armor,
            MorrowindPartSource.Clothing => MorrowindPartLayer.Clothing,
            _ => MorrowindPartLayer.Skin
        };
        return new MorrowindPlannedPart(slot, MorrowindSlotTable.NodeName(slot), MorrowindSlotTable.Side(slot), layer,
            "body", 0, model, "", source, itemId);
    }

    /// <summary>A rigid part baked into world space under its own identity node, as the builder adds it.</summary>
    /// <param name="scene">The scene receiving the node.</param>
    /// <param name="model">The part's model path.</param>
    /// <param name="slotNode">The slot node the part was placed on (its follow bone).</param>
    /// <param name="positions">Three world-space vertex positions.</param>
    /// <returns>The mesh part.</returns>
    private static BethesdaViewerMeshPart Rigid(BethesdaViewerScene scene, string model, string slotNode,
        float[] positions)
    {
        var node = scene.AddNode(model + "_" + scene.MeshParts.Count, 0, Matrix4x4.Identity, Matrix4x4.Identity,
            BethesdaViewerNodeRole.Attachment);
        return new BethesdaViewerMeshPart
        {
            Name = model,
            NodeIndex = node,
            Submesh = new RenderableSubmesh { Positions = positions, Triangles = [0, 1, 2], SourceNifPath = model },
            FollowBoneName = slotNode
        };
    }

    /// <summary>A skinned part with every vertex on one skeleton bone.</summary>
    /// <param name="model">The part's model path.</param>
    /// <param name="joint">The bone's node index.</param>
    /// <returns>The mesh part.</returns>
    private static BethesdaViewerMeshPart Skinned(string model, int joint)
    {
        return new BethesdaViewerMeshPart
        {
            Name = "Tri Chest",
            Submesh = new RenderableSubmesh
            {
                Positions = [0, 0, 0, 1, 0, 0, 0, 1, 0],
                Triangles = [0, 1, 2],
                SourceNifPath = model
            },
            Skin = new BethesdaViewerSkinBinding
            {
                JointNodeIndices = [joint],
                InverseBindMatrices = [Matrix4x4.Identity],
                PerVertexInfluences = [[(0, 1f)], [(0, 1f)], [(0, 1f)]]
            }
        };
    }

    /// <summary>The stored vertex positions of a mesh part.</summary>
    /// <param name="part">The part.</param>
    /// <returns>Its positions in order.</returns>
    private static IEnumerable<Vector3> Vertices(BethesdaViewerMeshPart part)
    {
        var positions = part.Submesh.Positions;
        for (var index = 0; index + 2 < positions.Length; index += 3)
        {
            yield return new Vector3(positions[index], positions[index + 1], positions[index + 2]);
        }
    }
}
