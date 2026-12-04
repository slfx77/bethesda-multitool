using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

public sealed class NifConverterGeometryCompletenessSourceContractTests
{
    [Fact]
    public void MeshViewerDefaultOrbitIsElevatedForHorizontalRetailMeshes()
    {
        var viewer = SourceContract.ReadAppSource("npc-viewer.html");

        Assert.Contains("camera-orbit=\"180deg 75deg auto\"", viewer, StringComparison.Ordinal);
        Assert.DoesNotContain("camera-orbit=\"180deg 90deg auto\"", viewer, StringComparison.Ordinal);
    }

    [Fact]
    public void MeshViewerWorkflowCarriesExternalGeometryWarningIntoVisibleInfoBar()
    {
        var workflow = SourceContract.ReadAppSource("NifConverterWorkflowService.cs");
        var code = SourceContract.ReadAppSource("NifConverterTab.xaml.cs");
        var xaml = SourceContract.ReadAppSource("NifConverterTab.xaml");

        SourceContract.AssertOrder(
            workflow,
            "service.BuildViewerSceneWithDiagnostics(",
            "item.DisplayName,",
            "item.FullPath);");
        Assert.Contains("build.ExternalGeometry.IncompleteWarningMessage ?? build.ConversionWarning", workflow,
            StringComparison.Ordinal);
        Assert.Contains("x:Name=\"NifViewerGeometryWarning\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Severity=\"Warning\"", xaml, StringComparison.Ordinal);
        Assert.Contains("SetNifViewerGeometryWarning(result.WarningMessage);", code,
            StringComparison.Ordinal);
        Assert.Contains("NifViewerGeometryWarning.IsOpen = !string.IsNullOrWhiteSpace(message);", code,
            StringComparison.Ordinal);
    }

    [Fact]
    public void ModelToolsAssetsPaneAndRenderModelReportPackedConversionDiagnostics()
    {
        var workflow = SourceContract.ReadAppSource("NifConverterWorkflowService.cs");
        SourceContract.AssertOrder(workflow, "file.Status = result.IsPartial", "Converted (partial). {result.Notes}");
        var assets = SourceContract.ReadAppSource("AssetBrowserTab.xaml.cs");
        Assert.Contains("prepared.ExternalGeometry.IncompleteWarningMessage ?? prepared.ConversionWarning", assets,
            StringComparison.Ordinal);
        var render = SourceContract.ReadAppSource("NativeModelCaptureRunner.cs");
        SourceContract.AssertOrder(render, "var prepared = AssetNifPreviewSource.Load(",
            "if (!prepared.ExternalGeometry.IsComplete)", "if (prepared.Scene is not { MeshParts.Count: > 0 }",
            "if (prepared.ConversionWarning is { } warning)", "Console.WriteLine(warning);");
    }

    [Fact]
    public void MeshViewerGlbExportPreservesBestEffortBytesButReportsIncompleteOutput()
    {
        var workflow = SourceContract.ReadAppSource("NifConverterWorkflowService.cs");
        var code = SourceContract.ReadAppSource("NifConverterTab.xaml.cs");

        Assert.Contains("service.BuildExportGlbWithDiagnostics(nifData, nifPath, cancellationToken)", workflow,
            StringComparison.Ordinal);
        SourceContract.AssertOrder(code,
            "var warning = build?.ExternalGeometry.IncompleteWarningMessage ?? build?.ConversionWarning;",
            "SetNifViewerGeometryWarning(warning);",
            "StatusTextBlock.Text = warning is null",
            "Exported incomplete model");
        Assert.Contains("build?.Refusal ?? \"No geometry to export.\"", code, StringComparison.Ordinal);
        Assert.Contains("await File.WriteAllBytesAsync(file.Path, glbBytes);", code,
            StringComparison.Ordinal);
    }
}
