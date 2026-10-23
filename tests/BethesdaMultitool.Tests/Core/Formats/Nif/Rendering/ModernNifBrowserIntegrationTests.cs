using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Tests.Helpers;
using SharpGLTF.Schema2;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering;

/// <summary>
///     End-to-end coverage for the Mesh Viewer tab's native modern geometry path. Fallout 76 keeps
///     vertex/index data inside <c>BSTriShape</c>; Starfield's <c>BSGeometry</c> instead points at a
///     sibling <c>geometries\*.mesh</c> archive entry. Merely parsing/listing either NIF is not enough:
///     the exact GLB backend consumed by the WebView preview must produce a reloadable mesh.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class ModernNifBrowserIntegrationTests(ITestOutputHelper output)
{
    [Fact]
    public void Fallout76NativeBsTriShape_BuildsReloadableMeshViewerGlb()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var dataDir = RealAssetPaths.SteamGameDirectory("Fallout76", "Data");
        Assert.SkipUnless(dataDir is not null, RealAssetPaths.SkipMessage("Fallout 76 Data folder"));

        AssertMeshViewerGlb(
            Path.Combine(dataDir, "SeventySix - Meshes.ba2"),
            @"meshes\architecture\warehouse\wrhsplatfloor01.nif",
            "fo76-warehouse-floor",
            true);
    }

    [Fact]
    public void Fallout76RetailVegetation_BuildsTexturedMeshViewerGlb()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var dataDir = RealAssetPaths.SteamGameDirectory("Fallout76", "Data");
        Assert.SkipUnless(dataDir is not null, RealAssetPaths.SkipMessage("Fallout 76 Data folder"));

        AssertMeshViewerGlb(
            Path.Combine(dataDir, "SeventySix - Meshes.ba2"),
            @"meshes\landscape\trees\mtntoppinetree_med01.nif",
            "fo76-mountaintop-pine",
            true);
    }

    [Fact]
    public void StarfieldExternalBsGeometry_BuildsReloadableMeshViewerGlb()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var dataDir = RealAssetPaths.SteamGameDirectory("Starfield", "Data");
        Assert.SkipUnless(dataDir is not null, RealAssetPaths.SkipMessage("Starfield Data folder"));

        // The catwalk pins complete external geometry and the constant-lerp bake, not sibling resolution: of the
        // LOD-0 blobs of its seven BSGeometry shapes the only one absent from Meshes01.ba2 belongs to EditorMarker:9
        // (geometries\decfc6759d77d8adb666\70b50d5a70a08c90bed6.mesh, in Meshes02 and MeshesPatch), a shape the scene
        // walker drops (NifBlockParsers.IsEditorHelperShape), so every blob it loads resolves from the opened archive.
        // The helmet below is the sibling fixture: its LOD-0 blob e3d4fa501b135f015ef8 is in Meshes02.ba2 only.
        AssertMeshViewerGlb(
            Path.Combine(dataDir, "Starfield - Meshes01.ba2"),
            @"meshes\architecture\catwalks\industrial\walks\catindwalksm2waya01.nif",
            "starfield-industrial-catwalk",
            true,
            true,
            true);
    }

    [Fact]
    public void StarfieldRetailSpacesuitHelmet_BuildsTexturedMeshViewerGlb()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var dataDir = RealAssetPaths.SteamGameDirectory("Starfield", "Data");
        Assert.SkipUnless(dataDir is not null, RealAssetPaths.SkipMessage("Starfield Data folder"));

        AssertMeshViewerGlb(
            Path.Combine(dataDir, "Starfield - Meshes01.ba2"),
            @"meshes\animobjects\animobjectspacesuit_constellation_helmet.nif",
            "starfield-constellation-helmet",
            true,
            requireCompleteExternalGeometry: true,
            requireSiblingExternalGeometry: true);
    }

    private void AssertMeshViewerGlb(
        string archivePath,
        string nifPath,
        string artifactName,
        bool requireNormalMap,
        bool requireConstantLerpBake = false,
        bool requireCompleteExternalGeometry = false,
        bool requireSiblingExternalGeometry = false)
    {
        Assert.SkipUnless(File.Exists(archivePath), RealAssetPaths.SkipMessage(Path.GetFileName(archivePath)));

        using var service = NifBrowserService.CreateFromBsa(archivePath);
        var nifData = service.ReadNifData(nifPath);
        Assert.SkipUnless(nifData is not null,
            $"Retail fixture is absent from {Path.GetFileName(archivePath)}: {nifPath}");

        var build = service.BuildGlbWithDiagnostics(nifData, nifPath);
        var glb = build.GlbBytes;

        Assert.NotNull(glb);
        if (requireCompleteExternalGeometry)
        {
            Assert.True(build.ExternalGeometry.ReferencedCount > 0);
            Assert.Equal(
                build.ExternalGeometry.ReferencedCount,
                build.ExternalGeometry.ResolvedCount);
            Assert.True(
                build.ExternalGeometry.IsComplete,
                $"External geometry was incomplete: resolved " +
                $"{build.ExternalGeometry.ResolvedCount}/{build.ExternalGeometry.ReferencedCount}; " +
                $"missing=[{string.Join(", ", build.ExternalGeometry.MissingPaths())}]; " +
                $"decodeFailed=[{string.Join(", ", build.ExternalGeometry.DecodeFailedPaths)}]");

            Assert.All(
                build.ExternalGeometry.Resolutions,
                static resolution => Assert.False(string.IsNullOrWhiteSpace(resolution.SourcePath)));
        }

        if (requireSiblingExternalGeometry)
        {
            var openedArchivePath = Path.GetFullPath(archivePath);
            Assert.Contains(
                build.ExternalGeometry.Resolutions,
                resolution => !string.Equals(
                    resolution.SourcePath,
                    openedArchivePath,
                    StringComparison.OrdinalIgnoreCase));
        }

        Assert.True(glb.Length > 1_000, $"Mesh Viewer GLB was unexpectedly small ({glb.Length} bytes).");
        var artifactDirectory = Path.Combine(
            SourceContract.RepoRoot,
            "TestOutput",
            "fo76-starfield-parity",
            "mesh-viewer");
        Directory.CreateDirectory(artifactDirectory);
        var artifactPath = Path.Combine(artifactDirectory, artifactName + ".glb");
        File.WriteAllBytes(artifactPath, glb);
        output.WriteLine("Mesh Viewer review artifact: {0}", artifactPath);
        using var stream = new MemoryStream(glb, false);
        var model = ModelRoot.ReadGLB(stream);
        Assert.NotEmpty(model.LogicalMeshes);
        Assert.Contains(model.LogicalMeshes, mesh => mesh.Primitives.Count > 0);
        Assert.NotEmpty(model.LogicalMaterials);
        Assert.Contains(model.LogicalMaterials,
            material => material.FindChannel("BaseColor")?.Texture is not null);
        if (requireNormalMap)
        {
            Assert.Contains(model.LogicalMaterials,
                material => material.FindChannel("BaseColor")?.Texture is not null &&
                            material.FindChannel("Normal")?.Texture is not null);
        }

        if (requireConstantLerpBake)
        {
            Assert.Contains(model.LogicalImages,
                image => (image.Name ?? image.AlternateWriteFileName ?? string.Empty)
                    .Contains("starfieldLerp", StringComparison.Ordinal));
        }
    }
}