using System.Numerics;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>
///     The human mouth, teeth and tongue meshes carry a rotated root that a head attachment must compensate.
///     Fixtures load through <see cref="NifSampleLoader" />: the unpacked PC Final tree when it holds the file, else
///     the Steam Final archives, else the test skips.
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
}
