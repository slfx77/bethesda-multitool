// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

/// <summary>Fallout actor framing uses verified human anatomy and resolved static bind-pose sources.</summary>
public sealed class BethesdaFalloutActorPortraitTests
{
    private const string HeadPath = @"actors\character\FaceGenData\FaceGeom\Fallout4.esm\00002F1E.nif";
    private const string BodyPath = @"clothes\piper\PiperBodyF.nif";
    private const string SkeletonPath = @"actors\character\characterassets\skeleton.nif";

    /// <summary>Authored body slots qualify baked geometry without fabricating a viewer skin.</summary>
    /// <param name="bodyFlags">A verified outfit or naked-body armature mask.</param>
    [Theory]
    [InlineData(0x40000008u)]
    [InlineData(0x00C00008u)]
    public void StaticBodyAndEveryFaceGenPrimitiveHaveExactOwnership(uint bodyFlags)
    {
        var (scene, appearance) = Fixture(bodyFlags: bodyFlags);
        var binding = Assert.IsType<BethesdaActorPortraitBinding>(BethesdaActorPortraitPolicy.Bind(scene, appearance));

        Assert.Equal([0, 1], binding.HeadParts.Order().ToArray());
        Assert.Equal([2], binding.TorsoParts.Order().ToArray());
        Assert.All(scene.MeshParts, part => Assert.Null(part.Skin));
        Assert.Equal("HEAD", scene.Nodes[binding.HeadNode].LookupName);
        Assert.Equal("Chest", scene.Nodes[binding.ChestNode].LookupName);
        Assert.Equal("LArm_UpperArm", scene.Nodes[binding.LeftShoulderNode].LookupName);
        Assert.Equal("RArm_UpperArm", scene.Nodes[binding.RightShoulderNode].LookupName);
    }

    /// <summary>A deliberate head-only build keeps its anatomical framing without a fabricated torso.</summary>
    [Fact]
    public void HeadOnlyDoesNotRequireAComposedBody()
    {
        var (scene, appearance) = Fixture(headOnly: true);
        var binding = Assert.IsType<BethesdaActorPortraitBinding>(BethesdaActorPortraitPolicy.Bind(scene, appearance));
        Assert.Empty(binding.TorsoParts);
        Assert.Equal(scene.MeshParts.Count, binding.HeadParts.Count);
    }

    /// <summary>The original Duchess clothing and human skeleton use the same verified anatomical crop.</summary>
    /// <param name="headOnly">Whether the assembly intentionally omits her clothing and hands.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Fallout76DuchessUsesItsOwnFaceGenAndArmatureSources(bool headOnly)
    {
        var (scene, appearance) = Fixture(bodyFlags: 0x4800F808, headOnly: headOnly, game: BethesdaGame.Fallout76);
        if (!headOnly)
        {
            const string hands = @"Actors\Character\CharacterAssets\FemaleHands.nif";
            scene.MeshParts.Add(Part(hands, [-30, 0, 70, 30, 0, 70, 0, 0, 80]));
            appearance.EquippedItems!.Add(Item(hands, 0x30));
        }
        var binding = Assert.IsType<BethesdaActorPortraitBinding>(BethesdaActorPortraitPolicy.Bind(scene, appearance));
        Assert.Equal([0, 1], binding.HeadParts.Order().ToArray());
        Assert.Equal(headOnly ? 0 : 1, binding.TorsoParts.Count);
        Assert.Equal(@"actors\character\FaceGenData\FaceGeom\SeventySix.esm\00405EA1.nif", appearance.FaceGenNifPath);
        Assert.Equal(new Vector3(-0.00016728052f, -0.881763f, 120.84366f),
            scene.Nodes[binding.HeadNode].WorldTransform.Translation);
    }

    /// <summary>The compatible anatomical names do not override the scene's original game identity.</summary>
    [Fact]
    public void Fallout76SceneRefusesAFallout4Appearance()
    {
        var (scene, _) = Fixture(game: BethesdaGame.Fallout76);
        Assert.Null(BethesdaActorPortraitPolicy.Bind(scene, new NpcAppearance { Game = BethesdaGame.Fallout4 }));
    }

    /// <summary>Only the actual composed cap contributes to the head; gloves retain their ordinary body role.</summary>
    /// <param name="handFlags">The ordinary hand mask or the original Piper gloves mask.</param>
    [Theory]
    [InlineData(0x30u)]
    [InlineData(0x00200030u)]
    public void CapIsIncludedAndHandsAreExcludedWithoutChangingGeometry(uint handFlags)
    {
        var (scene, appearance) = Fixture();
        scene.MeshParts.Add(Part("cap.nif", [-12, 0, 128, 12, 0, 137, 0, 10, 133]));
        scene.MeshParts.Add(Part("hands.nif", [-40, 0, 70, 40, 0, 70, 0, 0, 80]));
        appearance.EquippedItems!.Add(Item("cap.nif", 1));
        appearance.EquippedItems.Add(Item("hands.nif", handFlags));
        appearance.EquippedItems.Add(Item("absent-cap.nif", 1));
        var binding = Assert.IsType<BethesdaActorPortraitBinding>(BethesdaActorPortraitPolicy.Bind(scene, appearance));

        Assert.Equal([0, 1, 3], binding.HeadParts.Order().ToArray());
        Assert.Equal([2], binding.TorsoParts.Order().ToArray());
        Assert.Equal(5, scene.MeshParts.Count);
        Assert.Equal(-40f, scene.MeshParts[4].Submesh.Positions[0]);
    }

    /// <summary>Lookalike names, helper nodes and flat FaceGen parenting never substitute for the human skeleton.</summary>
    /// <param name="defect">One exact identity or topology defect.</param>
    [Theory]
    [InlineData("duplicate")]
    [InlineData("helper")]
    [InlineData("parent")]
    [InlineData("role")]
    public void UnverifiedHeadTopologyRetainsFullFrame(string defect)
    {
        var (scene, appearance) = Fixture();
        const int headIndex = 3;
        var head = scene.Nodes[headIndex];
        if (defect == "duplicate")
        {
            scene.AddNode("Duplicate", head.ParentIndex, head.LocalTransform, head.WorldTransform,
                head.Role, head.LookupName);
        }
        else
        {
            scene.Nodes[headIndex] = new BethesdaViewerNode
            {
                Name = head.Name,
                LookupName = defect == "helper" ? "Head_skin" : head.LookupName,
                ParentIndex = defect == "parent" ? 0 : head.ParentIndex,
                LocalTransform = head.LocalTransform,
                WorldTransform = head.WorldTransform,
                Role = defect == "role" ? BethesdaViewerNodeRole.Attachment : head.Role
            };
        }
        Assert.Null(BethesdaActorPortraitPolicy.Bind(scene, appearance));
    }

    /// <summary>The exact known human source is required even when an unrelated rig copies its bone names.</summary>
    [Fact]
    public void ForeignSkeletonWithMatchingNamesRetainsFullFrame()
    {
        var (scene, appearance) = Fixture(skeleton: @"actors\supermutant\skeleton.nif");
        Assert.Null(BethesdaActorPortraitPolicy.Bind(scene, appearance));
    }

    /// <summary>A creature purpose cannot acquire the humanoid portrait simply through a familiar source.</summary>
    [Fact]
    public void CreaturePurposeRetainsFullFrame()
    {
        var (scene, appearance) = Fixture(purpose: BethesdaViewerScenePurpose.CreatureAppearance);
        Assert.Null(BethesdaActorPortraitPolicy.Bind(scene, appearance));
    }

    /// <summary>Another FaceGen source with the same leaf name cannot qualify the head.</summary>
    [Fact]
    public void HeadRequiresTheCompleteFaceGenSourcePath()
    {
        var (scene, appearance) = Fixture();
        scene.MeshParts[0].Submesh.SourceNifPath = @"other\00002F1E.nif";
        scene.MeshParts[1].Submesh.SourceNifPath = @"other\00002F1E.nif";
        Assert.Null(BethesdaActorPortraitPolicy.Bind(scene, appearance));
    }

    /// <summary>Missing body ownership cannot silently turn a partial assembly into a head-only portrait.</summary>
    [Fact]
    public void UnresolvedBodySourceRetainsFullFrame()
    {
        var (scene, appearance) = Fixture();
        scene.MeshParts[2].Submesh.SourceNifPath = "unresolved-body.nif";
        Assert.Null(BethesdaActorPortraitPolicy.Bind(scene, appearance));
    }

    /// <summary>Ambiguous slot combinations and unverified attachments keep complete-model framing.</summary>
    /// <param name="flags">The non-admitted equipment slot mask.</param>
    [Theory]
    [InlineData(0u)]
    [InlineData(0x11u)]
    [InlineData(0x00010200u)]
    public void UnknownOrMixedEquipmentSlotsRetainFullFrame(uint flags)
    {
        var (scene, appearance) = Fixture();
        scene.MeshParts.Add(Part("unknown.nif", [0, 0, 0, 1, 0, 0, 0, 0, 1]));
        appearance.EquippedItems!.Add(Item("unknown.nif", flags));
        Assert.Null(BethesdaActorPortraitPolicy.Bind(scene, appearance));
    }

    /// <summary>A hood, glasses or a mask belongs to the head; a scarf or an armor piece leaves the crop alone.</summary>
    /// <param name="flags">The slots of the worn mesh.</param>
    /// <param name="head">Whether it widens the head region.</param>
    [Theory]
    [InlineData(0x3u, true)]
    [InlineData(0x00020000u, true)]
    [InlineData(0x00180000u, true)]
    [InlineData(0x00100000u, false)]
    [InlineData(0x200u, false)]
    public void EveryPartOfTheHeadGivesThePortraitItsFrame(uint flags, bool head)
    {
        var (scene, appearance) = Fixture();
        scene.MeshParts.Add(Part("worn.nif", [0, 0, 125, 1, 0, 125, 0, 0, 130]));
        appearance.EquippedItems!.Add(Item("worn.nif", flags));
        var binding = Assert.IsType<BethesdaActorPortraitBinding>(BethesdaActorPortraitPolicy.Bind(scene, appearance));
        Assert.Equal(head, binding.HeadParts.Contains(3));
        Assert.DoesNotContain(3, binding.TorsoParts);
    }

    /// <summary>A cap drawn from its model on face bones still belongs to the head.</summary>
    [Fact]
    public void AFittedCapBelongsToTheHead()
    {
        var (scene, appearance) = Fixture();
        var cap = scene.MeshParts.Count;
        scene.MeshParts.Add(Part(@"clothes\piper\PiperHat_faceBones.nif", [-8, 0, 125, 8, 0, 125, 0, 0, 130]));
        appearance.EquippedItems!.Add(Item(@"clothes\piper\PiperHat.nif", 1));
        var binding = Assert.IsType<BethesdaActorPortraitBinding>(BethesdaActorPortraitPolicy.Bind(scene, appearance));
        Assert.Contains(cap, binding.HeadParts);
    }

    /// <summary>A suit with its own cap is a body part; only what sits above the head joint widens the frame.</summary>
    /// <param name="flags">The slots of a squire's uniform, or of a body with a hood.</param>
    [Theory]
    [InlineData(0x9u)]
    [InlineData(0xAu)]
    public void ASuitAddsOnlyItsCapToTheFrame(uint flags)
    {
        var (scene, appearance) = Fixture();
        scene.MeshParts.Add(Part("suit.nif", [-60, 0, 100, 60, 0, 0, 0, 2, 140]));
        appearance.EquippedItems!.Add(Item("suit.nif", flags));
        var binding = Assert.IsType<BethesdaActorPortraitBinding>(BethesdaActorPortraitPolicy.Bind(scene, appearance));
        Assert.Equal([0, 1], binding.HeadParts.Order().ToArray());
        Assert.Equal([2, 3], binding.TorsoParts.Order().ToArray());

        Assert.True(Resolve(scene, binding, out var bounds));
        Assert.Equal(new Vector3(-10, -10, 108), bounds.Minimum);
        Assert.Equal(new Vector3(8, 9, 140), bounds.Maximum);
    }

    /// <summary>The stored head of an old synth is only its eyes; the frame still reaches from the neck to the skull.</summary>
    [Fact]
    public void ASuitWithTheSkullFramesTheHeadDownToTheNeck()
    {
        var (scene, appearance) = Fixture(bodyFlags: 0xF83F);
        scene.MeshParts[0] = Part(HeadPath, [-3, 8, 122, 3, 8, 122, 0, 8, 124]);
        scene.MeshParts[1] = Part(HeadPath, [-2, 8, 122, 2, 8, 122, 0, 8, 123]);
        scene.MeshParts[2] = Part(BodyPath, [-30, 0, 0, 30, 0, 108, 0, 5, 131]);
        var binding = Assert.IsType<BethesdaActorPortraitBinding>(BethesdaActorPortraitPolicy.Bind(scene, appearance));

        Assert.True(Resolve(scene, binding, out var bounds));
        Assert.Equal(113.22651f, bounds.Minimum.Z);
        Assert.Equal(131f, bounds.Maximum.Z);
    }

    /// <summary>A stored head file may hold a hand and a chest too, as Nick Valentine's does.</summary>
    [Fact]
    public void ABodyShapeOfTheStoredHeadLeavesTheFrameAlone()
    {
        var (scene, appearance) = Fixture();
        scene.MeshParts.Add(Part(HeadPath, [-12, 0, 124, 45, 0, 70, 0, 10, 110]));
        var binding = Assert.IsType<BethesdaActorPortraitBinding>(BethesdaActorPortraitPolicy.Bind(scene, appearance));
        Assert.Equal([0, 1], binding.HeadParts.Order().ToArray());

        Assert.True(Resolve(scene, binding, out var bounds));
        Assert.Equal(new Vector3(-10, -10, 108), bounds.Minimum);
        Assert.Equal(new Vector3(8, 9, 132), bounds.Maximum);
    }

    /// <summary>Slot metadata alone cannot qualify a missing ARMA identity or power-armor frame.</summary>
    /// <param name="powerArmor">Whether the source is a power-armor part instead of a missing armature.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UnverifiedArmatureRetainsFullFrame(bool powerArmor)
    {
        var (scene, appearance) = Fixture();
        scene.MeshParts.Add(Part("cap.nif", [0, 0, 125, 1, 0, 125, 0, 0, 130]));
        appearance.EquippedItems!.Add(new EquippedItem
        {
            MeshPath = "cap.nif", BipedFlags = 1, IsPowerArmor = powerArmor,
            FalloutArmature = powerArmor ? new FalloutActorArmature(1, 2, null, null) : null
        });
        Assert.Null(BethesdaActorPortraitPolicy.Bind(scene, appearance));
    }

    /// <summary>The real decoder frames the baked head and hair while retaining the entire static actor.</summary>
    [Fact]
    public void MaterializedStaticHeadFitsTheExistingFrontPortraitCamera()
    {
        var (scene, appearance) = Fixture();
        var binding = Assert.IsType<BethesdaActorPortraitBinding>(BethesdaActorPortraitPolicy.Bind(scene, appearance));
        var posed = BethesdaViewerScenePoseMaterializer12.Materialize(BethesdaViewerSceneDecoder12.Decode(scene));
        var vertices = posed.Mesh.Submeshes.SelectMany((part, index) =>
            part.Vertices.Select(vertex => (index, vertex.Position))).ToArray();
        Assert.True(BethesdaActorPortraitPolicy.TryResolveBounds(binding,
            index => posed.Source.Nodes[index].WorldTransform, vertices, out var bounds));
        Assert.Equal(new Vector3(-10, -10, 108), bounds.Minimum);
        Assert.Equal(new Vector3(8, 9, 132), bounds.Maximum);
        Assert.Equal(3, posed.Mesh.Submeshes.Count);
        Assert.Contains(vertices, vertex => vertex.Position.Z == 0);

        var full = new BethesdaViewerBounds(new Vector3(-30, -10, 0), new Vector3(30, 9, 132));
        var camera = new BethesdaSceneViewerCamera();
        camera.FrameActorPortrait(full, bounds, BethesdaGame.Fallout4);
        var frame = camera.GetFrame(1);
        var towardCamera = Vector3.Normalize(frame.Position - bounds.Center);
        Assert.Equal(15f, camera.AzimuthDegrees);
        Assert.InRange(Vector3.Dot(towardCamera, Vector3.UnitY), 0.965f, 0.967f);
        Assert.InRange(Vector3.Dot(towardCamera, Vector3.UnitX), 0.258f, 0.260f);
    }

    /// <summary>Measures the frame from the decoded scene in its bind pose.</summary>
    /// <param name="scene">The composed scene.</param>
    /// <param name="binding">The parts and joints that own the frame.</param>
    /// <param name="bounds">The measured head region.</param>
    /// <returns>Whether the region is usable.</returns>
    private static bool Resolve(BethesdaViewerScene scene, BethesdaActorPortraitBinding binding,
        out BethesdaViewerBounds bounds)
    {
        var posed = BethesdaViewerScenePoseMaterializer12.Materialize(BethesdaViewerSceneDecoder12.Decode(scene));
        return BethesdaActorPortraitPolicy.TryResolveBounds(binding, index => posed.Source.Nodes[index].WorldTransform,
            posed.Mesh.Submeshes.SelectMany((part, index) => part.Vertices.Select(vertex => (index, vertex.Position))),
            out bounds);
    }

    /// <summary>Creates baked meshes with original human names, topology and representative source coordinates.</summary>
    /// <param name="bodyFlags">The source body armature slots.</param>
    /// <param name="headOnly">Whether composition intentionally omitted body sources.</param>
    /// <param name="skeleton">The race-selected skeleton path.</param>
    /// <param name="purpose">The requested scene purpose.</param>
    /// <param name="game">The original human skeleton and FaceGen family.</param>
    /// <returns>A complete scene and its source appearance.</returns>
    private static (BethesdaViewerScene Scene, NpcAppearance Appearance) Fixture(uint bodyFlags = 0x40000008,
        bool headOnly = false, string skeleton = SkeletonPath,
        BethesdaViewerScenePurpose purpose = BethesdaViewerScenePurpose.NpcAppearance,
        BethesdaGame game = BethesdaGame.Fallout4)
    {
        var is76 = game == BethesdaGame.Fallout76;
        var headPath = is76 ? @"actors\character\FaceGenData\FaceGeom\SeventySix.esm\00405EA1.nif" : HeadPath;
        var bodyPath = is76 ? @"Clothes\Duchess\Duchess_F.nif" : BodyPath;
        var scene = new BethesdaViewerScene("human-bind-pose", purpose, game: game);
        AddBone(scene, "Chest", 0, is76 ? new Vector3(0.000024290857f, 0.5393749f, 91.284805f) :
            new Vector3(0.0000242908f, 0.5393754f, 91.284805f));
        AddBone(scene, "Neck", 1, is76 ? new Vector3(0.000041583487f, -3.9832516f, 113.2265f) :
            new Vector3(0.0000415847f, -3.9832606f, 113.22651f));
        AddBone(scene, "HEAD", 2, is76 ? new Vector3(-0.00016728052f, -0.881763f, 120.84366f) :
            new Vector3(-0.000156312f, -0.88177824f, 120.84364f));
        AddBone(scene, "LArm_Collarbone", 1, is76 ? new Vector3(-1.6950458f, -0.62792915f, 110.40924f) :
            new Vector3(-1.695046f, -0.6279379f, 110.40924f));
        AddBone(scene, "LArm_UpperArm", 4, is76 ? new Vector3(-12.669548f, -3.7624633f, 105.22265f) :
            new Vector3(-12.6695385f, -3.7624612f, 105.22264f));
        AddBone(scene, "RArm_Collarbone", 1, is76 ? new Vector3(1.6951542f, -0.62792414f, 110.40923f) :
            new Vector3(1.6951543f, -0.6279329f, 110.409225f));
        AddBone(scene, "RArm_UpperArm", 6, is76 ? new Vector3(12.667006f, -3.7624795f, 105.22263f) :
            new Vector3(12.666992f, -3.7624707f, 105.2226f));
        scene.MeshParts.Add(Part("Meshes/" + headPath.ToUpperInvariant(), [-6, 0, 108, 6, 0, 130, 0, 9, 119]));
        scene.MeshParts.Add(Part(headPath, [-10, -10, 110, 8, -10, 132, 0, 8, 125]));
        if (!headOnly)
        {
            scene.MeshParts.Add(Part(bodyPath, [-30, 0, 0, 30, 0, 108, 0, 5, 70]));
        }
        return (scene, new NpcAppearance
        {
            Game = game, SkeletonNifPath = skeleton, FaceGenNifPath = headPath,
            SkinParts = [Item(bodyPath, bodyFlags)], EquippedItems = []
        });
    }

    /// <summary>Adds the original skeleton identity and authored world anchor.</summary>
    /// <param name="scene">The scene being composed.</param>
    /// <param name="name">The exact original source node name.</param>
    /// <param name="parent">Its immediate source parent.</param>
    /// <param name="position">Its bind-pose world origin.</param>
    private static void AddBone(BethesdaViewerScene scene, string name, int parent, Vector3 position) =>
        scene.AddNode(name + "_source", parent, Matrix4x4.Identity, Matrix4x4.CreateTranslation(position),
            BethesdaViewerNodeRole.Skeleton, name);

    /// <summary>Creates one resolved ordinary ARMA ownership record.</summary>
    /// <param name="path">The exact selected mesh path.</param>
    /// <param name="flags">The source armature's slots.</param>
    /// <returns>The resolved equipment identity.</returns>
    private static EquippedItem Item(string path, uint flags) => new()
    {
        MeshPath = path, BipedFlags = flags, FalloutArmature = new FalloutActorArmature(1, 2, null, null)
    };

    /// <summary>Creates a static baked primitive exactly as the Fallout 4 assembly publishes it.</summary>
    /// <param name="path">The part's complete source identity.</param>
    /// <param name="positions">Baked world-space positions.</param>
    /// <returns>The static part without fabricated skin influences.</returns>
    private static BethesdaViewerMeshPart Part(string path, float[] positions) => new()
    {
        Name = path,
        Submesh = new RenderableSubmesh { SourceNifPath = path, Positions = positions, Triangles = [0, 1, 2] }
    };
}
