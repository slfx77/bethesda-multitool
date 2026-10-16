using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Media.Models;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifMaterialFixtures;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Owner ruling D-2 (2026-10-14) through BMT's Fallout 4 reader and the Shared GLB writer: a texture set whose slot 7
///     smooth/spec map (a Specular layer reading red as its alpha, which the writer packs into the normal map's alpha) or
///     whose slot 1 normal map does not resolve is planned with Dropped rows instead of the writer's former refusal,
///     <c>material.unresolved-companion-unavailable</c>. Synthetic: the K6 scene and in-memory DDS companions. Each test
///     fails at a Shared pin without the D-2 change, which plans that refusal row; its control is the same scene with
///     every texture resolved, which packs, so the omission assertions cannot pass on a material that never packed.
/// </summary>
public sealed class NifPackedCompanionDropTests
{
    private const string SpecularPath = @"textures\k6\base_s.dds";
    private const string RefusalCode = "material.unresolved-companion-unavailable";

    /// <summary>
    ///     A missing smooth/spec map is Dropped as an unresolved image (binding and layer) and the normal map stays
    ///     bound. Control: with the map resolved, its layer is routed into the normal map's alpha
    ///     (<c>material.scalar-channel-routed</c>) and no specular binding is dropped.
    /// </summary>
    [Fact]
    public async Task MissingSmoothSpecMapIsDroppedAndTheNormalMapStays()
    {
        var (plan, _) = await PlanAsync((NifK6Lighting.BasePath, Dds(1)), (NifK6Lighting.NormalPath, Dds(2)));
        var (control, _) = await PlanAsync((NifK6Lighting.BasePath, Dds(1)), (NifK6Lighting.NormalPath, Dds(2)),
            (SpecularPath, Dds(3)));

        Assert.DoesNotContain(plan.Fidelity.Rows, row => row.ReasonCode == RefusalCode);
        var specular = MaterialRow(plan, "material/bindings/specular");
        Assert.Equal(ModelFidelityOutcome.Dropped, specular.Outcome);
        Assert.Equal("material.unresolved-image-omitted", specular.ReasonCode);
        Assert.Contains("'" + SpecularPath + "' (unresolved content: ", specular.Description, StringComparison.Ordinal);
        Assert.DoesNotContain(plan.Fidelity.Rows,
            row => row.Target.Kind == SceneElementKind.Material && row.FeatureId == "material/bindings/normal");
        Assert.DoesNotContain(plan.Fidelity.Rows, row => row.ReasonCode == "material.scalar-channel-routed");

        Assert.Contains(control.Fidelity.Rows, row => row.ReasonCode == "material.scalar-channel-routed");
        Assert.DoesNotContain(control.Fidelity.Rows,
            row => row.Target.Kind == SceneElementKind.Material && row.FeatureId == "material/bindings/specular");
    }

    /// <summary>
    ///     A missing normal map leaves the existing smooth/spec map without its only carrier (glTF's specular texture reads
    ///     alpha, and only normal preparation routes the red channel there): both bindings are Dropped, the smooth/spec
    ///     binding as <c>material.companion-carrier-unresolved</c> naming its own image, and that image is not planned
    ///     (<c>draw.image-unsampled</c>). Control: with the normal map resolved the smooth/spec image is planned.
    /// </summary>
    [Fact]
    public async Task MissingNormalMapDropsTheSmoothSpecMapWithIt()
    {
        var (plan, document) = await PlanAsync((NifK6Lighting.BasePath, Dds(1)), (SpecularPath, Dds(3)));
        var (control, controlDocument) = await PlanAsync((NifK6Lighting.BasePath, Dds(1)),
            (NifK6Lighting.NormalPath, Dds(2)), (SpecularPath, Dds(3)));

        Assert.DoesNotContain(plan.Fidelity.Rows, row => row.ReasonCode == RefusalCode);
        Assert.Equal("material.unresolved-image-omitted", MaterialRow(plan, "material/bindings/normal").ReasonCode);
        var specular = MaterialRow(plan, "material/bindings/specular");
        Assert.Equal(ModelFidelityOutcome.Dropped, specular.Outcome);
        Assert.Equal("material.companion-carrier-unresolved", specular.ReasonCode);
        Assert.Contains("'" + SpecularPath + "' (original SHA-256 ", specular.Description, StringComparison.Ordinal);
        Assert.Equal("draw.image-unsampled", ImageRow(plan, SpecularImage(document)).ReasonCode);

        Assert.DoesNotContain(control.Fidelity.Rows, row => row.Target.Kind == SceneElementKind.Image &&
                                                            row.Target.Index == SpecularImage(controlDocument) &&
                                                            row.FeatureId == "draw/image");
    }

    /// <summary>Plans the Shared GLB writer over the K6 scene whose texture set names slots 0, 1 and 7.</summary>
    /// <param name="files">The companions that resolve (virtual path, bytes); every other slot is missing.</param>
    /// <returns>The writer's plan, supported or not, and the document it planned.</returns>
    private static async Task<(ModelWritePlan Plan, ModelDocument Document)> PlanAsync(
        params (string Path, byte[] Bytes)[] files)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var shader = new NifK6Lighting
        {
            Slots = [NifK6Lighting.BasePath, NifK6Lighting.NormalPath, "", "", "", "", "", SpecularPath, "", ""]
        };
        var document = NifModelTextureSourceTests
            .ReadTextures(NifK6Fallout4Fixtures.Scene(shader: shader), files).Document;
        var writer = new ModelGlbWriter();
        var environment = await writer.PreflightAsync(new Dictionary<string, string>(), cancellationToken);
        return (writer.Plan(document, environment, new ModelConvertOptions("glb"), cancellationToken), document);
    }

    /// <summary>A distinct 4x4 DXT1 DDS per seed, so the reader never merges two companions by content.</summary>
    private static byte[] Dds(byte seed)
    {
        return SyntheticDds.FourCc("DXT1", 4, 4, [0xFF, 0xFF, 0x00, 0x00, seed, seed, seed, seed]);
    }

    /// <summary>The document image the material's Specular layer samples.</summary>
    private static int SpecularImage(ModelDocument document)
    {
        return Assert.Single(MaterialOf(document).Layers, layer => layer.Role == SceneTextureLayerRole.Specular)
            .Binding.ImageIndex;
    }

    /// <summary>The single material row with the feature identifier.</summary>
    private static ModelFidelityRow MaterialRow(ModelWritePlan plan, string feature)
    {
        return Assert.Single(plan.Fidelity.Rows,
            row => row.Target.Kind == SceneElementKind.Material && row.FeatureId == feature);
    }

    /// <summary>The single draw-selection row of one image.</summary>
    private static ModelFidelityRow ImageRow(ModelWritePlan plan, int image)
    {
        return Assert.Single(plan.Fidelity.Rows, row => row.Target.Kind == SceneElementKind.Image &&
                                                        row.Target.Index == image && row.FeatureId == "draw/image");
    }
}
