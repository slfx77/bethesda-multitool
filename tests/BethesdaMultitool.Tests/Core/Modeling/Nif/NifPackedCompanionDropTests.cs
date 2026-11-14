using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Media.Models;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifMaterialFixtures;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Missing-image admission through BMT's Fallout 4 reader and the Shared GLB writer. An unresolved slot 7
///     smooth/spec map or slot 1 normal map is reported as Dropped instead of refusing the material (owner ruling D-2).
///     Shared's independent scalar preparation also retains a resolved smooth/spec map when the normal is missing:
///     red-to-alpha conversion uses the scalar image's own pixels and sampling, without a normal-map carrier.
///     Synthetic controls use the same K6 scene with every DDS companion resolved.
/// </summary>
public sealed class NifPackedCompanionDropTests
{
    private const string SpecularPath = @"textures\k6\base_s.dds";
    private const string RefusalCode = "material.unresolved-companion-unavailable";

    /// <summary>
    ///     A missing smooth/spec map is Dropped as an unresolved image (binding and layer) and the normal map stays
    ///     bound. Control: with the map resolved, its layer receives independent scalar-alpha preparation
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
    ///     A missing normal map is Dropped while the resolved smooth/spec map remains sampled. Its red channel requires
    ///     independent alpha preparation, explicitly pending until pixels are converted. Both this case and the complete
    ///     control retain the scalar image; neither may silently bind its original alpha or discard it with the normal.
    /// </summary>
    [Fact]
    public async Task MissingNormalMapRetainsTheIndependentSmoothSpecMap()
    {
        var (plan, document) = await PlanAsync((NifK6Lighting.BasePath, Dds(1)), (SpecularPath, Dds(3)));
        var (control, controlDocument) = await PlanAsync((NifK6Lighting.BasePath, Dds(1)),
            (NifK6Lighting.NormalPath, Dds(2)), (SpecularPath, Dds(3)));

        Assert.DoesNotContain(plan.Fidelity.Rows, row => row.ReasonCode == RefusalCode);
        Assert.Equal("material.unresolved-image-omitted", MaterialRow(plan, "material/bindings/normal").ReasonCode);
        Assert.DoesNotContain(plan.Fidelity.Rows,
            row => row.Target.Kind == SceneElementKind.Material && row.FeatureId == "material/bindings/specular");
        var routed = Assert.Single(plan.Fidelity.Rows,
            row => row.Target.Kind == SceneElementKind.Material && row.ReasonCode == "material.scalar-channel-routed");
        Assert.Equal(ModelFidelityOutcome.Converted, routed.Outcome);
        var scalar = MaterialRow(plan, "specular-map/alpha");
        Assert.True(scalar.IsPending);
        Assert.Equal("specular-map.alpha-pending", scalar.ReasonCode);
        Assert.DoesNotContain(plan.Fidelity.Rows, row => row.Target.Kind == SceneElementKind.Image &&
                                                         row.Target.Index == SpecularImage(document) &&
                                                         row.FeatureId == "draw/image");

        Assert.True(MaterialRow(control, "specular-map/alpha").IsPending);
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

}
