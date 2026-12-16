// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

/// <summary>Portraits retain the assembled actor and use exact source and posed geometry instead of height fractions.</summary>
public sealed class BethesdaActorPortraitTests
{
    /// <summary>Missing, duplicate or incorrectly parented anatomical nodes cannot select a portrait.</summary>
    /// <param name="game">The source profile whose exact skeleton ancestry must remain recognizable.</param>
    /// <param name="change">The deliberate identity or topology defect.</param>
    [Theory]
    [InlineData(BethesdaGame.Skyrim, "duplicate")]
    [InlineData(BethesdaGame.Skyrim, "missing")]
    [InlineData(BethesdaGame.Skyrim, "wrong-parent")]
    [InlineData(BethesdaGame.Fallout3, "duplicate")]
    [InlineData(BethesdaGame.Fallout3, "missing")]
    [InlineData(BethesdaGame.Fallout3, "wrong-parent")]
    [InlineData(BethesdaGame.Oblivion, "duplicate")]
    [InlineData(BethesdaGame.Oblivion, "missing")]
    [InlineData(BethesdaGame.Oblivion, "wrong-parent")]
    public void AmbiguousOrUnrecognizedAnatomyRetainsFullFrame(BethesdaGame game, string change)
    {
        var (scene, appearance) = Fixture(game);
        Assert.NotNull(BethesdaActorPortraitPolicy.Bind(scene, appearance));
        var headName = game == BethesdaGame.Skyrim ? "NPC Head [Head]" : "Bip01 Head";
        var headIndex = scene.Nodes.FindIndex(node => node.LookupName == headName);
        var head = scene.Nodes[headIndex];
        if (change == "duplicate")
        {
            scene.AddNode("AnotherHead", head.ParentIndex, head.LocalTransform, head.WorldTransform,
                head.Role, head.LookupName);
        }
        else
        {
            scene.Nodes[headIndex] = new BethesdaViewerNode
            {
                Name = head.Name,
                LookupName = change == "missing" ? "UnqualifiedHead" : head.LookupName,
                ParentIndex = change == "wrong-parent" ? 0 : head.ParentIndex,
                LocalTransform = head.LocalTransform,
                WorldTransform = head.WorldTransform,
                Role = head.Role
            };
        }
        Assert.Null(BethesdaActorPortraitPolicy.Bind(scene, appearance));
    }

    /// <summary>The larger skeletons of mods put further bones between neck and head; the portrait stays.</summary>
    [Fact]
    public void ABoneBetweenNeckAndHeadKeepsThePortrait()
    {
        var (scene, appearance) = Fixture(BethesdaGame.Skyrim);
        var headIndex = scene.Nodes.FindIndex(node => node.LookupName == "NPC Head [Head]");
        var head = scene.Nodes[headIndex];
        // The new bone takes the head's place in the list, as parents come before their children.
        scene.Nodes[headIndex] = new BethesdaViewerNode
        {
            Name = "CME Neck [Neck]",
            LookupName = "CME Neck [Neck]",
            ParentIndex = head.ParentIndex,
            LocalTransform = Matrix4x4.Identity,
            WorldTransform = head.WorldTransform,
            Role = head.Role
        };
        var moved = scene.AddNode(head.Name, headIndex, head.LocalTransform, head.WorldTransform, head.Role, head.LookupName);
        foreach (var part in scene.MeshParts.Where(part => part.Skin is not null))
        {
            for (var joint = 0; joint < part.Skin!.JointNodeIndices.Length; joint++)
            {
                if (part.Skin.JointNodeIndices[joint] == headIndex)
                {
                    part.Skin.JointNodeIndices[joint] = moved;
                }
            }
        }
        Assert.Equal(moved, Assert.IsType<BethesdaActorPortraitBinding>(BethesdaActorPortraitPolicy.Bind(scene, appearance)).HeadNode);
    }

    /// <summary>Creature purpose preserves whole-body framing even when node names resemble a humanoid.</summary>
    [Fact]
    public void CreatureNeverUsesHumanoidPortraitAnchors()
    {
        var (scene, appearance) = Fixture(BethesdaGame.Skyrim, BethesdaViewerScenePurpose.CreatureAppearance);
        Assert.Null(BethesdaActorPortraitPolicy.Bind(scene, appearance));
    }

    /// <summary>Actual Skyrim shield ancestry wins over the same raw bit used by legacy head equipment.</summary>
    [Fact]
    public void SkyrimShieldAttachmentDoesNotBecomeHeadwearUnderLegacySlotMask()
    {
        var (scene, appearance) = Fixture(BethesdaGame.Skyrim);
        var shield = scene.AddNode("AuthoredShield", 0, Matrix4x4.Identity, Matrix4x4.Identity,
            BethesdaViewerNodeRole.Skeleton, "Shield");
        var attachment = scene.AddNode("ShieldMesh", shield, Matrix4x4.Identity, Matrix4x4.Identity,
            BethesdaViewerNodeRole.Attachment);
        scene.MeshParts.Add(Part("shield.nif", attachment));
        appearance.EquippedItems!.Add(new EquippedItem { MeshPath = "shield.nif", BipedFlags = 0x200 });
        var binding = Assert.IsType<BethesdaActorPortraitBinding>(BethesdaActorPortraitPolicy.Bind(scene, appearance));
        Assert.DoesNotContain(2, binding.HeadParts);
        Assert.Equal(3, scene.MeshParts.Count);
    }

    /// <summary>Both legacy headwear sources remain included after full actor assembly.</summary>
    [Fact]
    public void NewVegasBeretAndGlassesUseTheirComposedSourceParts()
    {
        var (scene, appearance) = Fixture(BethesdaGame.FalloutNewVegas);
        scene.MeshParts.Add(Part("beret.nif", 0));
        scene.MeshParts.Add(Part("glasses.nif", 0));
        appearance.EquippedItems!.Add(new EquippedItem { MeshPath = "beret.nif", BipedFlags = 0x600 });
        appearance.EquippedItems.Add(new EquippedItem { MeshPath = "glasses.nif", BipedFlags = 0x4800 });
        var binding = Assert.IsType<BethesdaActorPortraitBinding>(BethesdaActorPortraitPolicy.Bind(scene, appearance));
        Assert.Contains(2, binding.HeadParts);
        Assert.Contains(3, binding.HeadParts);
        Assert.Equal(4, scene.MeshParts.Count);
    }

    /// <summary>FO3 includes every exact head-source primitive and headwear while retaining body equipment and weapons.</summary>
    [Fact]
    public void Fallout3PortraitUsesExactHeadSourcesWithoutCapturingBodyEquipment()
    {
        var (scene, _) = Fixture(BethesdaGame.Fallout3);
        var chest = scene.Nodes.FindIndex(node => node.LookupName == "Bip01 Spine2");
        scene.MeshParts.Add(Part("meshes/characters/hair/HairBase.nif", 0));
        scene.MeshParts.Add(Part(@"MESHES\CHARACTERS\HAIR\HAIRBASE.NIF", 0));
        scene.MeshParts.Add(Part(@"meshes\characters\hair\EyebrowM.nif", 0));
        scene.MeshParts.Add(Part(@"meshes\characters\hair\BeardFull.nif", 0));
        scene.MeshParts.Add(Part("eyes.nif", 0));
        scene.MeshParts.Add(Part("hat.nif", 0));
        scene.MeshParts.Add(Part("coat.nif", null, chest));
        scene.MeshParts.Add(Part(@"other\BeardFull.nif", 0));
        scene.MeshParts.Add(Part("weapon.nif", 0));
        var appearance = new NpcAppearance
        {
            Game = BethesdaGame.Fallout3,
            BaseHeadNifPath = "head.nif",
            HairNifPath = @"meshes\characters\hair\HairBase.nif",
            HeadPartNifPaths = [@"meshes\characters\hair\EyebrowM.nif", @"meshes\characters\hair\BeardFull.nif"],
            LeftEyeNifPath = "eyes.nif",
            EquippedItems =
            [
                new EquippedItem { MeshPath = "hat.nif", BipedFlags = 0x01 },
                new EquippedItem { MeshPath = "coat.nif", BipedFlags = 0x04 }
            ]
        };

        var binding = Assert.IsType<BethesdaActorPortraitBinding>(BethesdaActorPortraitPolicy.Bind(scene, appearance));

        Assert.Equal([0, 2, 3, 4, 5, 6, 7], binding.HeadParts.Order().ToArray());
        Assert.Equal([1, 8], binding.TorsoParts.Order().ToArray());
        Assert.Equal(11, scene.MeshParts.Count);
    }

    /// <summary>TES4 includes the exact composed Orc face parts without including armor, a shield or another source's ears.</summary>
    [Fact]
    public void OblivionPortraitUsesExactOrcHeadSourcesAndRetainsCompleteEquipment()
    {
        // Original skeleton: DLCShiveringIsles - Meshes.bsa::meshes\characters\_male\skeleton.nif,
        // SHA256 b822b6b9ec5959f076bd35b58f83b67f28ea3477d05d6095fe6a6122998a4ad9.
        // Head -> Neck1 -> Neck -> Spine2; both clavicles parent to Neck, then their upper arms.
        var (scene, _) = Fixture(BethesdaGame.Oblivion);
        var head = scene.Nodes.FindIndex(node => node.LookupName == "Bip01 Head");
        var chest = scene.Nodes.FindIndex(node => node.LookupName == "Bip01 Spine2");
        scene.MeshParts[0] = Part(@"meshes\Characters\Orc\HeadOrc.NIF", null, head);
        scene.MeshParts.Add(Part(@"meshes\Characters\Hair\OrcMaleStubs.NIF", head));
        scene.MeshParts.Add(Part(@"meshes\Characters\Imperial\EyeLeftHuman.nif", head));
        scene.MeshParts.Add(Part(@"meshes\Characters\Imperial\EyeRightHuman.nif", head));
        scene.MeshParts.Add(Part("MESHES/CHARACTERS/ORC/EARSORC.NIF", head));
        scene.MeshParts.Add(Part(@"meshes\Characters\Orc\OrcMouth.NIF", head));
        scene.MeshParts.Add(Part(@"meshes\Characters\Orc\OrcTeethLower.NIF", head));
        scene.MeshParts.Add(Part(@"meshes\Characters\Orc\OrcTeethUpper.NIF", head));
        scene.MeshParts.Add(Part(@"meshes\Characters\Orc\OrcTongue.NIF", head));
        scene.MeshParts.Add(Part(@"meshes\Armor\Iron\Shield.NIF", 0));
        scene.MeshParts.Add(Part(@"meshes\Armor\Iron\F\Cuirass.NIF", null, chest));
        scene.MeshParts.Add(Part(@"meshes\Armor\Iron\F\Greaves.NIF", 0));
        scene.MeshParts.Add(Part(@"meshes\Armor\Iron\F\Boots.NIF", 0));
        scene.MeshParts.Add(Part(@"other\EarsOrc.NIF", head));
        var appearance = new NpcAppearance
        {
            Game = BethesdaGame.Oblivion,
            BaseHeadNifPath = @"meshes\Characters\Orc\HeadOrc.NIF",
            HairNifPath = @"meshes\Characters\Hair\OrcMaleStubs.NIF",
            LeftEyeNifPath = @"meshes\Characters\Imperial\EyeLeftHuman.nif",
            RightEyeNifPath = @"meshes\Characters\Imperial\EyeRightHuman.nif",
            EarNifPath = @"meshes\Characters\Orc\EarsOrc.NIF",
            MouthNifPath = @"meshes\Characters\Orc\OrcMouth.NIF",
            LowerTeethNifPath = @"meshes\Characters\Orc\OrcTeethLower.NIF",
            UpperTeethNifPath = @"meshes\Characters\Orc\OrcTeethUpper.NIF",
            TongueNifPath = @"meshes\Characters\Orc\OrcTongue.NIF",
            EquippedItems =
            [
                new EquippedItem { MeshPath = @"meshes\Armor\Iron\Shield.NIF", BipedFlags = 0x2000 },
                new EquippedItem { MeshPath = @"meshes\Armor\Iron\F\Cuirass.NIF", BipedFlags = 0x04 },
                new EquippedItem { MeshPath = @"meshes\Armor\Iron\F\Greaves.NIF", BipedFlags = 0x08 },
                new EquippedItem { MeshPath = @"meshes\Armor\Iron\F\Boots.NIF", BipedFlags = 0x20 }
            ],
            WeaponVisual = new WeaponVisual { SourceKind = WeaponVisualSourceKind.OmittedLeveledContextRequired }
        };

        var binding = Assert.IsType<BethesdaActorPortraitBinding>(BethesdaActorPortraitPolicy.Bind(scene, appearance));

        Assert.Equal([0, 2, 3, 4, 5, 6, 7, 8, 9], binding.HeadParts.Order().ToArray());
        Assert.Equal([1, 11], binding.TorsoParts.Order().ToArray());
        Assert.Equal(15, scene.MeshParts.Count);
        var weapon = Assert.IsType<WeaponVisual>(appearance.WeaponVisual);
        Assert.False(weapon.IsVisible);
        Assert.Equal(WeaponVisualSourceKind.OmittedLeveledContextRequired, weapon.SourceKind);
    }

    /// <summary>TES4's Head/Hair slots qualify headwear; Fallout headwear bits are TES4 weapon and torch slots.</summary>
    /// <param name="slots">Raw TES4 BMDT slots, separate from its general flags.</param>
    /// <param name="headwear">Whether the authored slot belongs in the portrait region.</param>
    [Theory]
    [InlineData(0x0001u, true)]
    [InlineData(0x0002u, true)]
    [InlineData(0x0004u, false)]
    [InlineData(0x0200u, false)]
    [InlineData(0x0400u, false)]
    [InlineData(0x0800u, false)]
    [InlineData(0x2000u, false)]
    [InlineData(0x4000u, false)]
    public void OblivionHeadwearUsesOnlyTes4HeadAndHairSlots(uint slots, bool headwear)
    {
        var (scene, appearance) = Fixture(BethesdaGame.Oblivion);
        scene.MeshParts.Add(Part("equipment.nif", 0));
        appearance.EquippedItems!.Add(new EquippedItem { MeshPath = "equipment.nif", BipedFlags = slots });

        var binding = Assert.IsType<BethesdaActorPortraitBinding>(BethesdaActorPortraitPolicy.Bind(scene, appearance));

        Assert.Equal(headwear, binding.HeadParts.Contains(2));
        Assert.Equal(3, scene.MeshParts.Count);
    }

    /// <summary>A Skyrim hat follows head and neck and belongs to the head; a hood lies on the shoulders too and counts above them.</summary>
    /// <param name="bones">What the piece follows besides the head.</param>
    /// <param name="faceHidden">Whether the piece stands in for the whole head, as an executioner's hood does.</param>
    [Theory]
    [InlineData("NPC Neck [Neck]", false)]
    [InlineData("NPC Spine2 [Spn2]", false)]
    [InlineData("NPC Spine2 [Spn2]", true)]
    public void SkyrimHatsAndHoodsKeepThePortrait(string bones, bool faceHidden)
    {
        var (scene, appearance) = Fixture(BethesdaGame.Skyrim);
        var head = scene.Nodes.FindIndex(node => node.LookupName == "NPC Head [Head]");
        var other = scene.Nodes.FindIndex(node => node.LookupName == bones);
        var part = Part("hat.nif", null, head);
        scene.MeshParts.Add(new BethesdaViewerMeshPart
        {
            Name = part.Name,
            Submesh = part.Submesh,
            Skin = new BethesdaViewerSkinBinding
            {
                JointNodeIndices = [other, head],
                InverseBindMatrices = [Matrix4x4.Identity, Matrix4x4.Identity],
                PerVertexInfluences = [[(1, 1f)], [(1, 1f)], [(1, 1f)]]
            }
        });
        appearance.EquippedItems!.Add(new EquippedItem { MeshPath = "hat.nif", BipedFlags = 2 });
        if (faceHidden)
        {
            scene.MeshParts.RemoveAt(0);
        }
        var index = scene.MeshParts.Count - 1;
        var hood = bones != "NPC Neck [Neck]";

        var binding = Assert.IsType<BethesdaActorPortraitBinding>(BethesdaActorPortraitPolicy.Bind(scene, appearance));
        Assert.Equal(!hood, binding.HeadParts.Contains(index));
        Assert.Equal(hood, binding.SuitParts!.Contains(index));
        Assert.Equal(faceHidden, binding.NeckNode is not null);

        scene.MeshParts.RemoveAt(index);
        Assert.Equal(faceHidden, BethesdaActorPortraitPolicy.Bind(scene, appearance) is null);
    }

    /// <summary>An unsupported rigid equipment owner cannot be omitted from a guessed portrait.</summary>
    [Fact]
    public void UnclassifiedSkyrimRigidEquipmentRetainsFullFrame()
    {
        var (scene, appearance) = Fixture(BethesdaGame.Skyrim);
        scene.MeshParts.Add(Part("unclassified.nif", 0));
        appearance.EquippedItems!.Add(new EquippedItem { MeshPath = "unclassified.nif", BipedFlags = 0x200 });
        Assert.Null(BethesdaActorPortraitPolicy.Bind(scene, appearance));
    }

    /// <summary>Actual posed head geometry determines the close crop while the complete actor survives.</summary>
    [Fact]
    public void BoundsUseMaterializedHeadWithoutWideningForArmsOrRemovingGeometry()
    {
        var (scene, appearance) = Fixture(BethesdaGame.Skyrim);
        var binding = Assert.IsType<BethesdaActorPortraitBinding>(BethesdaActorPortraitPolicy.Bind(scene, appearance));
        var posed = BethesdaViewerScenePoseMaterializer12.Materialize(BethesdaViewerSceneDecoder12.Decode(scene));
        var vertices = posed.Mesh.Submeshes.SelectMany((part, index) =>
            part.Vertices.Select(vertex => (index, vertex.Position))).ToArray();

        Assert.True(BethesdaActorPortraitPolicy.TryResolveBounds(binding,
            index => posed.Source.Nodes[index].WorldTransform, vertices, out var bounds));

        AssertClose(new Vector3(38f, 9f, 120f), bounds.Minimum);
        AssertClose(new Vector3(42f, 11f, 130f), bounds.Maximum);
        Assert.Equal(2, posed.Mesh.Submeshes.Count);
        Assert.Equal(6, vertices.Length);
        Assert.Contains(vertices, vertex => vertex.Position.Z == 40f);
        Assert.True(posed.Source.Nodes[binding.LeftShoulderNode].WorldTransform.Translation.X < bounds.Minimum.X);
        Assert.True(posed.Source.Nodes[binding.RightShoulderNode].WorldTransform.Translation.X > bounds.Maximum.X);
    }

    /// <summary>A translated sample uses its matching vertices and anchors, and cannot invent a crop for a hidden head.</summary>
    /// <param name="headVisible">Whether the sampled visibility includes the authored head parts.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PortraitBoundsUseSamePosedAnchorsAndVisibleGeometry(bool headVisible)
    {
        var (scene, appearance) = Fixture(BethesdaGame.Skyrim);
        var binding = Assert.IsType<BethesdaActorPortraitBinding>(BethesdaActorPortraitPolicy.Bind(scene, appearance));
        var posed = BethesdaViewerScenePoseMaterializer12.Materialize(BethesdaViewerSceneDecoder12.Decode(scene));
        var displacement = new Vector3(7, -3, 11);
        var vertices = posed.Mesh.Submeshes.SelectMany((part, index) =>
            part.Vertices.Select(vertex => (Part: index, Position: vertex.Position + displacement)))
            .Where(vertex => headVisible || !binding.HeadParts.Contains(vertex.Part)).ToArray();
        var resolved = BethesdaActorPortraitPolicy.TryResolveBounds(binding,
            index => posed.Source.Nodes[index].WorldTransform * Matrix4x4.CreateTranslation(displacement),
            vertices, out var bounds);

        Assert.Equal(headVisible, resolved);
        Assert.Equal(2, posed.Mesh.Submeshes.Count);
        Assert.Contains(vertices, vertex => vertex.Position.Z == 51f);
        if (headVisible)
        {
            AssertClose(new Vector3(45, 6, 131), bounds.Minimum);
            AssertClose(new Vector3(49, 8, 141), bounds.Maximum);
        }
    }

    /// <summary>The real camera fits the requested region fifteen degrees off-front, facing image-right, with complete-scene depth.</summary>
    [Fact]
    public void PortraitCameraFitsRegionAndProjectsActorFrontTowardImageRight()
    {
        var full = new BethesdaViewerBounds(new Vector3(-40f, -20f, 0f), new Vector3(40f, 20f, 160f));
        var portrait = new BethesdaViewerBounds(new Vector3(-18f, -10f, 95f), new Vector3(18f, 10f, 145f));
        var camera = new BethesdaSceneViewerCamera();
        camera.FrameActorPortrait(full, portrait, BethesdaGame.FalloutNewVegas);
        var frame = camera.GetFrame(1f);
        var center = Project(portrait.Center, frame.ViewProjection);
        var front = Project(portrait.Center + Vector3.UnitY, frame.ViewProjection);

        Assert.True(front.X > center.X);
        Assert.Equal(15f, camera.AzimuthDegrees);
        var towardCamera = Vector3.Normalize(frame.Position - portrait.Center);
        Assert.InRange(Vector3.Dot(towardCamera, Vector3.UnitY), 0.965f, 0.967f);
        Assert.InRange(Vector3.Dot(towardCamera, Vector3.UnitX), 0.258f, 0.260f);
        foreach (var point in Corners(portrait))
        {
            var projected = Project(point, frame.ViewProjection);
            Assert.InRange(projected.X, -1f, 1f);
            Assert.InRange(projected.Y, -1f, 1f);
        }
        foreach (var point in Corners(full))
        {
            var depth = -Vector3.Transform(point, frame.View).Z;
            Assert.InRange(depth, frame.NearPlane, frame.FarPlane);
        }
    }

    /// <summary>Front-facing skin receives a readable key while unlit surfaces retain neutral fill.</summary>
    [Fact]
    public void PortraitLightIlluminatesActorFrontWithoutReplacingMaterialShading()
    {
        var key = BethesdaActorPortraitPolicy.StudioKeyDirection;
        var fill = BethesdaActorPortraitPolicy.StudioAmbientStrength;
        var front = fill + BethesdaActorPortraitPolicy.StudioKeyStrength * Math.Max(0f, Vector3.Dot(Vector3.UnitY, key));
        var back = fill + BethesdaActorPortraitPolicy.StudioKeyStrength * Math.Max(0f, Vector3.Dot(-Vector3.UnitY, key));
        Assert.InRange(key.Length(), 0.999f, 1.001f);
        Assert.InRange(front, 1f, 1.1f);
        Assert.InRange(back, 0.4f, 0.6f);
        Assert.True(front > back);
        Assert.True(key.Z > 0f);
    }

    /// <summary>A weapon outside the portrait must not pull the camera away from the face.</summary>
    [Fact]
    public void PortraitCropIsUnchangedByExtendedEquipment()
    {
        var ordinary = new BethesdaViewerBounds(new Vector3(-20f, -20f, 0f), new Vector3(20f, 20f, 160f));
        var extended = new BethesdaViewerBounds(new Vector3(-20f, -20f, 0f), new Vector3(10000f, 10000f, 160f));
        var portrait = new BethesdaViewerBounds(new Vector3(-10f, -5f, 100f), new Vector3(10f, 5f, 130f));
        var camera = new BethesdaSceneViewerCamera();
        camera.FrameActorPortrait(ordinary, portrait, BethesdaGame.Skyrim);
        var baseline = camera.GetFrame(1f);
        var distance = camera.Distance;
        camera.FrameActorPortrait(extended, portrait, BethesdaGame.Skyrim);
        var frame = camera.GetFrame(1f);
        Assert.Equal(distance, camera.Distance);
        Assert.Equal(baseline.NearPlane, frame.NearPlane);
        Assert.True(frame.FarPlane > baseline.FarPlane);
        foreach (var point in Corners(portrait))
        {
            var depth = -Vector3.Transform(point, frame.View).Z;
            Assert.InRange(depth, frame.NearPlane, frame.FarPlane);
            var projected = Project(point, frame.ViewProjection);
            Assert.InRange(projected.X, -1f, 1f);
            Assert.InRange(projected.Y, -1f, 1f);
        }
    }

    /// <summary>Creates a complete synthetic source profile whose posed coordinates differ from local vertices.</summary>
    /// <param name="game">The qualified source family.</param>
    /// <param name="purpose">The scene purpose used for framing admission.</param>
    /// <returns>A scene and its exact source appearance.</returns>
    private static (BethesdaViewerScene Scene, NpcAppearance Appearance) Fixture(BethesdaGame game,
        BethesdaViewerScenePurpose purpose = BethesdaViewerScenePurpose.NpcAppearance)
    {
        var scene = new BethesdaViewerScene("synthetic-complete-actor", purpose, game: game);
        var skyrim = game == BethesdaGame.Skyrim;
        var chest = Node(skyrim ? "NPC Spine2 [Spn2]" : "Bip01 Spine2", 0, new Vector3(40, 10, 90));
        var neck = Node(skyrim ? "NPC Neck [Neck]" : "Bip01 Neck", chest, new Vector3(40, 10, 112));
        var headParent = skyrim ? neck : Node("Bip01 Neck1", neck, new Vector3(40, 10, 114));
        var head = Node(skyrim ? "NPC Head [Head]" : "Bip01 Head", headParent, new Vector3(40, 10, 120));
        var clavicleParent = skyrim ? chest : neck;
        var leftClavicle = Node(skyrim ? "NPC L Clavicle [LClv]" : "Bip01 L Clavicle", clavicleParent, new Vector3(38, 10, 110));
        Node(skyrim ? "NPC L UpperArm [LUar]" : "Bip01 L UpperArm", leftClavicle, new Vector3(27, 10, 106));
        var rightClavicle = Node(skyrim ? "NPC R Clavicle [RClv]" : "Bip01 R Clavicle", clavicleParent, new Vector3(42, 10, 110));
        Node(skyrim ? "NPC R UpperArm [RUar]" : "Bip01 R UpperArm", rightClavicle, new Vector3(53, 10, 106));
        scene.MeshParts.Add(Part("head.nif", null, head, [-2, -1, 0, 2, -1, 0, 0, 1, 10]));
        scene.MeshParts.Add(Part("outfit.nif", null, chest, [-18, -5, -50, -18, -5, 15, 18, 5, 15]));
        return (scene, new NpcAppearance
        {
            Game = game,
            BaseHeadNifPath = "head.nif",
            FaceGenNifPath = skyrim ? "head.nif" : null,
            EquippedItems = []
        });

        int Node(string name, int parent, Vector3 position) => scene.AddNode(name + "_source", parent,
            Matrix4x4.Identity, Matrix4x4.CreateTranslation(position), BethesdaViewerNodeRole.Skeleton, name);
    }

    /// <summary>Creates one exact source primitive with optional current-pose skinning.</summary>
    /// <param name="source">Source identity used by composition.</param>
    /// <param name="node">Optional rigid attachment node.</param>
    /// <param name="joint">Optional skin joint receiving full vertex influence.</param>
    /// <param name="positions">Three local-space vertex positions.</param>
    /// <returns>A stable mesh part for the actual decoder and materializer.</returns>
    private static BethesdaViewerMeshPart Part(string source, int? node, int? joint = null, float[]? positions = null)
    {
        return new BethesdaViewerMeshPart
        {
            Name = source,
            NodeIndex = node,
            Submesh = new RenderableSubmesh
            {
                Positions = positions ?? [0, 0, 0, 1, 0, 0, 0, 1, 0],
                Triangles = [0, 1, 2],
                SourceNifPath = source
            },
            Skin = joint is { } index ? new BethesdaViewerSkinBinding
            {
                JointNodeIndices = [index],
                InverseBindMatrices = [Matrix4x4.Identity],
                PerVertexInfluences = [[(0, 1f)], [(0, 1f)], [(0, 1f)]]
            } : null
        };
    }

    /// <summary>Enumerates the complete box for independent clip-space assertions.</summary>
    /// <param name="bounds">The box to inspect.</param>
    /// <returns>All eight corners.</returns>
    private static IEnumerable<Vector3> Corners(BethesdaViewerBounds bounds)
    {
        for (var i = 0; i < 8; i++)
        {
            yield return new Vector3((i & 1) == 0 ? bounds.Minimum.X : bounds.Maximum.X,
                (i & 2) == 0 ? bounds.Minimum.Y : bounds.Maximum.Y,
                (i & 4) == 0 ? bounds.Minimum.Z : bounds.Maximum.Z);
        }
    }

    /// <summary>Projects a world-space point through the real camera matrix.</summary>
    /// <param name="point">The test point.</param>
    /// <param name="matrix">The camera view-projection matrix.</param>
    /// <returns>Normalized device coordinates after perspective divide.</returns>
    private static Vector3 Project(Vector3 point, Matrix4x4 matrix)
    {
        var clip = Vector4.Transform(new Vector4(point, 1f), matrix);
        return new Vector3(clip.X, clip.Y, clip.Z) / clip.W;
    }

    /// <summary>Compares independently specified posed coordinates within floating-point precision.</summary>
    /// <param name="expected">The literal expected coordinate.</param>
    /// <param name="actual">The computed coordinate.</param>
    private static void AssertClose(Vector3 expected, Vector3 actual)
    {
        Assert.InRange(Vector3.Distance(expected, actual), 0f, 1e-4f);
    }
}
