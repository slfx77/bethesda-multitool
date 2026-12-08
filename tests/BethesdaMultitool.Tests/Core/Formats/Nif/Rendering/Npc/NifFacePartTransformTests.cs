using System.Numerics;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>
///     The human mouth, teeth and tongue meshes carry a rotated root that a head attachment must compensate.
///     Fixtures load through <see cref="NifSampleLoader" />: the Steam Final build's archives, else the test skips.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class NifFacePartTransformTests
{
    public NifFacePartTransformTests()
    {
        BucketBTestGuard.SkipUnlessEnabled();
    }

    [Theory]
    [InlineData(@"head\mouthhuman.nif")]
    [InlineData(@"head\teethlowerhuman.nif")]
    [InlineData(@"head\teethupperhuman.nif")]
    [InlineData(@"head\tonguehuman.nif")]
    public void HumanFacePart_RotatedRoot_RequiresCompensatedHeadAttachment(string relativePath)
    {
        var nif = NifSampleLoader.LoadCharacterNif(relativePath);

        Assert.True(
            NpcRenderHelpers.TryGetRootRotationCompensation(
                nif.Data,
                nif.Info,
                out var rootCompensation),
            $"Expected rotated root for '{relativePath}'");
        Assert.False(MatrixAssert.NearlyEqual(rootCompensation, Matrix4x4.Identity, 0.001f));

        var nifBones = NifGeometryExtractor.ExtractNamedBoneTransforms(nif.Data, nif.Info);
        Assert.True(nifBones.ContainsKey(NifGeometryExtractor.RootTransformKey));
        Assert.Contains(
            nifBones.Keys,
            name => !string.Equals(name, NifGeometryExtractor.RootTransformKey, StringComparison.OrdinalIgnoreCase));

        var targetHeadTransform =
            Matrix4x4.CreateRotationX(0.1f) *
            Matrix4x4.CreateRotationY(-0.2f) *
            Matrix4x4.CreateTranslation(3f, 5f, 7f);
        var bonelessAttachmentTransform = Matrix4x4.CreateTranslation(20f, 30f, 40f);

        var preserved = NpcRenderHelpers.GetHeadAttachmentCorrection(
            nifBones,
            targetHeadTransform,
            bonelessAttachmentTransform);
        var compensated = NpcRenderHelpers.GetHeadAttachmentCorrection(
            nifBones,
            targetHeadTransform,
            bonelessAttachmentTransform,
            NpcRenderHelpers.HeadAttachmentRootPolicy.CompensateRotatedRoot);

        MatrixAssert.Equal(bonelessAttachmentTransform, preserved.Correction);
        MatrixAssert.Equal(rootCompensation * bonelessAttachmentTransform, compensated.Correction);
    }

    /// <summary>
    ///     The Fallout 3 and New Vegas order: the root compensation comes before the EGM. The EGM delta is authored in
    ///     the geometry-data frame, so the morph must see each shape's data vertices, read here independently of the
    ///     code under test by taking the extracted positions back through the shape's world transform. The delta then
    ///     reaches the result only through the head attachment, and the captured transforms are the root compensation
    ///     followed by the attachment with no second root inverse. Wrong readings rejected: a morph run before the
    ///     compensation (the old order) sees the root-rotated positions, which differ from the data frame by more than
    ///     0.1 units on every one of these parts, and ends with its delta turned by the inverse root rotation; an
    ///     attachment that compensates the root again turns the whole part a second time.
    /// </summary>
    [Theory]
    [InlineData(@"head\mouthhuman.nif")]
    [InlineData(@"head\teethlowerhuman.nif")]
    [InlineData(@"head\teethupperhuman.nif")]
    [InlineData(@"head\tonguehuman.nif")]
    public void HumanFacePart_EngineOrder_CompensatesTheRootBeforeTheMorph(string relativePath)
    {
        var nif = NifSampleLoader.LoadCharacterNif(relativePath);
        Assert.True(NpcRenderHelpers.TryGetRootRotationCompensation(nif.Data, nif.Info, out var rootCompensation));
        var extracted = Assert.IsType<NifRenderableModel>(NifGeometryExtractor.Extract(nif.Data, nif.Info));
        var model = Assert.IsType<NifRenderableModel>(NifGeometryExtractor.Extract(nif.Data, nif.Info));

        var children = new Dictionary<int, List<int>>();
        var geometry = new Dictionary<int, int>();
        NifSceneGraphWalker.ClassifyBlocks(nif.Data, nif.Info, children, geometry);
        var world = new Dictionary<int, Matrix4x4>();
        NifSceneGraphWalker.ComputeWorldTransforms(nif.Data, nif.Info, children, world);
        var dataFrame = extracted.Submeshes.Select(submesh =>
        {
            Assert.True(Matrix4x4.Invert(world.GetValueOrDefault(submesh.SourceBlockIndex, Matrix4x4.Identity),
                out var inverseWorld));
            return Transform(Points(submesh.Positions), inverseWorld);
        }).ToArray();
        Assert.Contains(
            Enumerable.Range(0, dataFrame.Length),
            index => MaxDistance(Points(extracted.Submeshes[index].Positions), dataFrame[index]) > 0.1f);

        var headBoneTransform =
            Matrix4x4.CreateRotationX(0.1f) *
            Matrix4x4.CreateRotationY(-0.2f) *
            Matrix4x4.CreateTranslation(3f, 5f, 7f);
        var bonelessAttachmentTransform = Matrix4x4.CreateRotationZ(0.3f) * Matrix4x4.CreateTranslation(20f, 30f, 40f);
        var delta = new Vector3(0.25f, -0.5f, 0.75f);
        Vector3[][]? seenByMorph = null;
        var applied = NpcFacePartGeometryBuilder.PlaceInEngineOrder(
            model,
            nif.Data,
            nif.Info,
            relativePath,
            morphed =>
            {
                seenByMorph = morphed.Submeshes.Select(submesh => Points(submesh.Positions)).ToArray();
                foreach (var submesh in morphed.Submeshes)
                {
                    for (var i = 0; i < submesh.Positions.Length; i += 3)
                    {
                        submesh.Positions[i] += delta.X;
                        submesh.Positions[i + 1] += delta.Y;
                        submesh.Positions[i + 2] += delta.Z;
                    }
                }
            },
            headBoneTransform,
            bonelessAttachmentTransform);

        Assert.NotNull(seenByMorph);
        Assert.Equal(dataFrame.Length, seenByMorph.Length);
        Assert.Equal(dataFrame.Length, model.Submeshes.Count);
        for (var index = 0; index < dataFrame.Length; index++)
        {
            Assert.True(MaxDistance(dataFrame[index], seenByMorph[index]) <= 0.001f,
                $"Submesh {index} of '{relativePath}' was not in the geometry-data frame when the morph ran.");
            var expected = Transform(dataFrame[index].Select(point => point + delta).ToArray(),
                bonelessAttachmentTransform);
            Assert.True(MaxDistance(expected, Points(model.Submeshes[index].Positions)) <= 0.002f,
                $"Submesh {index} of '{relativePath}' is not (data + delta) placed by the head attachment.");
        }

        Assert.Equal(2, applied.Count);
        MatrixAssert.Equal(rootCompensation, applied[0]);
        MatrixAssert.Equal(bonelessAttachmentTransform, applied[1]);
    }

    private static Vector3[] Points(float[] positions)
    {
        var points = new Vector3[positions.Length / 3];
        for (var i = 0; i < points.Length; i++)
        {
            points[i] = new Vector3(positions[i * 3], positions[i * 3 + 1], positions[i * 3 + 2]);
        }

        return points;
    }

    private static Vector3[] Transform(Vector3[] points, Matrix4x4 transform)
    {
        return points.Select(point => Vector3.Transform(point, transform)).ToArray();
    }

    private static float MaxDistance(Vector3[] left, Vector3[] right)
    {
        Assert.Equal(left.Length, right.Length);
        var max = 0f;
        for (var i = 0; i < left.Length; i++)
        {
            max = MathF.Max(max, Vector3.Distance(left[i], right[i]));
        }

        return max;
    }
}
