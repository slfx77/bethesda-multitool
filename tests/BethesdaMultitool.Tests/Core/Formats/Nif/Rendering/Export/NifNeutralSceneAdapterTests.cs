using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Export;

/// <summary>
///     Pins the neutral NIF snapshot against the native writer's own rules.
/// </summary>
/// <remarks>
///     An earlier attempt at this adapter is kept under <c>docs/failed-attempts/</c>. It adapted the writer's
///     input rather than its prepared output, so it never crossed the Z-up to Y-up basis, and it emitted zero
///     normals that the shared validator rejects — yet all fifteen of its cases passed, because none of them
///     asserted either property. The first three cases here exist specifically so that class of defect fails.
/// </remarks>
public sealed class NifNeutralSceneAdapterTests
{
    private static NifTextureResolver Resolver() => new(_ => null);

    /// <summary>A unit triangle on the NIF Z-up axes, with explicit normals so the fallback is not what is measured.</summary>
    private static GlbScene Triangle(
        float[]? normals = null,
        float[]? tangents = null,
        float[]? bitangents = null,
        GlbSkinBinding? skin = null,
        Action<RenderableSubmesh>? mutate = null)
    {
        var scene = new GlbScene();
        var node = scene.AddNode("Shape", GlbScene.RootNodeIndex, Matrix4x4.Identity, Matrix4x4.Identity,
            GlbNodeKind.Attachment, "Shape");
        var submesh = new RenderableSubmesh
        {
            ShapeName = "Shape",
            // Z-up source: the third component is height.
            Positions = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 1f],
            Triangles = [0, 1, 2],
            Normals = normals ?? [0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 1f],
            UVs = [0f, 0f, 1f, 0f, 0f, 1f],
            Tangents = tangents,
            Bitangents = bitangents
        };
        mutate?.Invoke(submesh);
        scene.MeshParts.Add(new GlbMeshPart { Name = "Shape", NodeIndex = node, Submesh = submesh, Skin = skin });
        return scene;
    }

    private static SceneDocument Adapt(GlbScene scene)
    {
        using var resolver = Resolver();
        Assert.True(NifNeutralSceneAdapter.TryAdapt(scene, resolver, "fixture", out var document,
            out var reason, TestContext.Current.CancellationToken));
        Assert.Null(reason);
        return document;
    }

    private static string? Decline(GlbScene scene)
    {
        using var resolver = Resolver();
        Assert.False(NifNeutralSceneAdapter.TryAdapt(scene, resolver, "fixture", out var document,
            out var reason, TestContext.Current.CancellationToken));
        Assert.Null(document);
        return reason;
    }

    [Fact]
    public void Positions_CrossTheZUpToYUpBasis()
    {
        // The source authored (0,0,1), which is "up" in the NIF basis. glTF is Y-up, so the adapter must
        // report (0,1,0). An adapter that forgets the basis reports (0,0,1) and every export is rotated.
        var primitive = Adapt(Triangle()).Meshes[0].Primitives[0];
        var up = primitive.Vertices[2].Position;

        Assert.Equal(0f, up.X, 5);
        Assert.Equal(1f, up.Y, 5);
        Assert.Equal(0f, up.Z, 5);
    }

    [Fact]
    public void Normals_CrossTheBasisAndAreNeverZero()
    {
        var primitive = Adapt(Triangle()).Meshes[0].Primitives[0];

        foreach (var vertex in primitive.Vertices)
        {
            Assert.True(vertex.Normal.LengthSquared() > 0.9f,
                "A zero normal is what the shared validator rejects and what the earlier attempt emitted.");
            Assert.Equal(1f, vertex.Normal.Y, 5);
        }
    }

    [Fact]
    public void AbsentNormals_FallBackToUnitYRatherThanZero()
    {
        var scene = new GlbScene();
        var node = scene.AddNode("Shape", GlbScene.RootNodeIndex, Matrix4x4.Identity, Matrix4x4.Identity,
            GlbNodeKind.Attachment, "Shape");
        scene.MeshParts.Add(new GlbMeshPart
        {
            Name = "Shape",
            NodeIndex = node,
            Submesh = new RenderableSubmesh
            {
                ShapeName = "Shape",
                Positions = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 1f],
                Triangles = [0, 1, 2],
                Normals = null,
                UVs = [0f, 0f, 1f, 0f, 0f, 1f]
            }
        });

        foreach (var vertex in Adapt(scene).Meshes[0].Primitives[0].Vertices)
        {
            Assert.Equal(Vector3.UnitY, vertex.Normal);
        }
    }

    [Fact]
    public void TheDocumentSatisfiesTheSharedValidator()
    {
        // TryAdapt calls SceneValidation.Validate itself, so reaching here already proves it. Asserting it
        // again independently keeps the guarantee explicit if that call is ever moved.
        var document = Adapt(Triangle());
        SceneValidation.Validate(document, TestContext.Current.CancellationToken);
    }

    [Fact]
    public void Tangents_CarryUnitDirectionsAndExactHandedness()
    {
        var document = Adapt(Triangle(
            tangents: [1f, 0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f],
            bitangents: [0f, 1f, 0f, 0f, 1f, 0f, 0f, 1f, 0f]));
        var tangents = document.Meshes[0].Primitives[0].Tangents;

        Assert.NotNull(tangents);
        Assert.Equal(3, tangents.Values.Count);
        foreach (var tangent in tangents.Values)
        {
            var direction = new Vector3(tangent.X, tangent.Y, tangent.Z);
            Assert.Equal(1f, direction.Length(), 4);
            Assert.True(tangent.W is 1f or -1f, "glTF handedness must be exactly +1 or -1, never 0.");
        }
    }

    [Fact]
    public void AbsentTangents_AreOmittedRatherThanInvented()
    {
        Assert.Null(Adapt(Triangle()).Meshes[0].Primitives[0].Tangents);
    }

    [Fact]
    public void SkinInfluences_AreCarriedBeyondTheNativeFourInfluenceCap()
    {
        // SceneSkin.JointNodeIndices are node indices, not free-standing bone ids, so the fixture has to
        // put five real joints in the hierarchy. The shared validator enforces this, which is how the
        // first version of this test was caught inventing indices the scene did not contain.
        var scene = new GlbScene();
        var shape = scene.AddNode("Shape", GlbScene.RootNodeIndex, Matrix4x4.Identity, Matrix4x4.Identity,
            GlbNodeKind.Attachment, "Shape");
        var joints = new int[5];
        for (var index = 0; index < joints.Length; index++)
        {
            joints[index] = scene.AddNode($"Bone{index}", GlbScene.RootNodeIndex, Matrix4x4.Identity,
                Matrix4x4.Identity, GlbNodeKind.Skeleton, $"Bone{index}");
        }

        scene.MeshParts.Add(new GlbMeshPart
        {
            Name = "Shape",
            NodeIndex = shape,
            Submesh = new RenderableSubmesh
            {
                ShapeName = "Shape",
                Positions = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 1f],
                Triangles = [0, 1, 2],
                Normals = [0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 1f],
                UVs = [0f, 0f, 1f, 0f, 0f, 1f]
            },
            Skin = new GlbSkinBinding
            {
                JointNodeIndices = joints,
                InverseBindMatrices =
                [
                    Matrix4x4.Identity, Matrix4x4.Identity, Matrix4x4.Identity, Matrix4x4.Identity,
                    Matrix4x4.Identity
                ],
                PerVertexInfluences =
                [
                    [(0, 0.2f), (1, 0.2f), (2, 0.2f), (3, 0.2f), (4, 0.2f)],
                    [(0, 1f)],
                    [(1, 1f)]
                ]
            }
        });

        var document = Adapt(scene);
        var influences = document.Meshes[0].Primitives[0].SkinInfluences;

        Assert.NotNull(influences);
        // Five influences on one vertex, where the native writer's packed joint vertex caps at four.
        Assert.Equal(5, influences.InfluencesPerVertex);
        Assert.Equal(15, influences.JointIndices.Count);
        Assert.Single(document.Skins);
        Assert.Equal(5, document.Skins[0].JointNodeIndices.Count);
    }

    [Fact]
    public void InverseBindMatrices_AlsoCrossTheBasis()
    {
        var translation = Matrix4x4.CreateTranslation(0f, 0f, 1f);
        var skin = new GlbSkinBinding
        {
            JointNodeIndices = [0],
            InverseBindMatrices = [translation],
            PerVertexInfluences = [[(0, 1f)], [(0, 1f)], [(0, 1f)]]
        };

        var bind = Adapt(Triangle(skin: skin)).Skins[0].InverseBindMatrices[0];

        // The source translated one unit along Z, which is "up" in the NIF basis. After crossing to
        // Y-up that unit must appear in M42, and M43 must be zero. Asserting it the other way round
        // would pass against an adapter that never crossed the basis at all.
        Assert.Equal(1f, bind.M42, 5);
        Assert.Equal(0f, bind.M43, 5);
    }

    [Fact]
    public void NodeHierarchy_PreservesIndicesAndTheSyntheticRoot()
    {
        var document = Adapt(Triangle());

        Assert.Equal("SceneRoot", document.Nodes[0].Name);
        Assert.Contains(1, document.Nodes[0].Children);
        Assert.Equal("Shape", document.Nodes[1].Name);
        Assert.NotNull(document.Nodes[1].MeshIndex);
    }

    [Theory]
    [InlineData("EmptyGeometry")]
    [InlineData("BadPositionStride")]
    [InlineData("NormalCountMismatch")]
    [InlineData("IndexOutOfRange")]
    [InlineData("TangentCountMismatch")]
    public void MalformedGeometry_Declines(string shape)
    {
        var scene = new GlbScene();
        var node = scene.AddNode("Shape", GlbScene.RootNodeIndex, Matrix4x4.Identity, Matrix4x4.Identity,
            GlbNodeKind.Attachment, "Shape");
        scene.MeshParts.Add(new GlbMeshPart { Name = "Shape", NodeIndex = node, Submesh = Malformed(shape) });

        Assert.False(string.IsNullOrWhiteSpace(Decline(scene)));
    }

    private static RenderableSubmesh Malformed(string shape) => shape switch
    {
        "EmptyGeometry" => new RenderableSubmesh { Positions = [], Triangles = [] },
        "BadPositionStride" => new RenderableSubmesh
        {
            Positions = [0f, 0f, 0f, 1f], Triangles = [0, 1, 2]
        },
        "NormalCountMismatch" => new RenderableSubmesh
        {
            Positions = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 1f], Triangles = [0, 1, 2], Normals = [0f, 0f, 1f]
        },
        "IndexOutOfRange" => new RenderableSubmesh
        {
            Positions = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 1f], Triangles = [0, 1, 9]
        },
        "TangentCountMismatch" => new RenderableSubmesh
        {
            Positions = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 1f], Triangles = [0, 1, 2], Tangents = [1f, 0f, 0f]
        },
        _ => throw new ArgumentOutOfRangeException(nameof(shape), shape, null)
    };

    [Fact]
    public void UnrepresentedSeparateSpecularMap_Declines()
    {
        var reason = Decline(Triangle(mutate: submesh => submesh.SpecularMapTexturePath = "s.dds"));
        Assert.Equal("Maps beyond diffuse retain the native material writer.", reason);
    }

    [Fact]
    public void DecalBehavior_Declines()
    {
        Assert.Equal("Decal behavior retains the native material writer.",
            Decline(Triangle(mutate: submesh => submesh.IsDecal = true)));
    }

    [Fact]
    public void ExternalEmittance_Declines()
    {
        Assert.Equal("Emissive and external-emittance state retains the native material writer.",
            Decline(Triangle(mutate: submesh => submesh.UsesExternalEmittance = true)));
    }

    [Fact]
    public void AuthoredOblivionInputs_Decline()
    {
        Assert.Equal("Authored Oblivion shader inputs retain the native material writer.",
            Decline(Triangle(mutate: submesh => submesh.HasAuthoredOblivionOrdinaryInputs = true)));
    }

    [Fact]
    public void EffectTint_Declines()
    {
        Assert.Equal("Effect tint retains the native material writer.",
            Decline(Triangle(mutate: submesh => submesh.EffectTint = (0.5f, 0.5f, 0.5f))));
    }

    [Fact]
    public void SkinInfluenceOutsideTheJointPalette_Declines()
    {
        var skin = new GlbSkinBinding
        {
            JointNodeIndices = [0],
            InverseBindMatrices = [Matrix4x4.Identity],
            PerVertexInfluences = [[(7, 1f)], [(0, 1f)], [(0, 1f)]]
        };

        Assert.Equal("A skin influence outside the joint palette retains the native writer.",
            Decline(Triangle(skin: skin)));
    }

    [Fact]
    public void Cancellation_IsObserved()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        using var resolver = Resolver();

        Assert.Throws<OperationCanceledException>(() =>
            NifNeutralSceneAdapter.TryAdapt(Triangle(), resolver, "fixture", out _, out _, cancellation.Token));
    }

    [Fact]
    public void SourceFormatAndSceneIdentity_AreRecorded()
    {
        var document = Adapt(Triangle());

        Assert.Equal("nif", document.SourceFormat);
        Assert.Equal("fixture", document.Name);
        Assert.Single(document.Scenes);
    }
}
