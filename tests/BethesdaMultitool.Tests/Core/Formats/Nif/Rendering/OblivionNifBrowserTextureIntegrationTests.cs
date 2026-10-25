using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Media.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering;

/// <summary>
///     End-to-end coverage of the NifConverter tab's texture pipeline against retail Oblivion archives:
///     (1) opening a meshes BSA auto-discovers the texture BSAs by content classification, and
///     (2) the GLB export/preview extractor resolves a diffuse for TES4-era NIFs, which texture through
///     the legacy <c>NiTexturingProperty</c> → <c>NiSourceTexture</c> chain rather than a
///     <c>BSShader*</c> property. (2) was the actual "Oblivion NIFs don't load their textures even if
///     the BSA is automatically selected" bug — the raster path had the fallback, the export path didn't.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public class OblivionNifBrowserTextureIntegrationTests
{
    // Known-shipping retail entries; the test uses the first one present in the archive.
    private static readonly string[] CandidateNifPaths =
    [
        @"meshes\architecture\chorrol\chorrolhousemiddle06interior.nif",
        @"meshes\architecture\chorrol\chorrollodhouse01.nif",
        @"meshes\architecture\cathedral\cathedralstendarr01.nif"
    ];

    private static string? ResolveOblivionDataDir()
    {
        var root = Environment.GetEnvironmentVariable("BETHESDA_TEST_DATA_ROOT");
        if (!string.IsNullOrEmpty(root) && File.Exists(Path.Combine(root, "Oblivion - Meshes.bsa")))
        {
            return root;
        }

        var steam = RealAssetPaths.SteamGameDirectory("Oblivion", @"Data");
        if (steam is null)
        {
            return null;
        }

        return File.Exists(Path.Combine(steam, "Oblivion - Meshes.bsa")) ? steam : null;
    }

    [Fact]
    public void OblivionMeshesBsa_AutoDiscoversRetailTextureArchives()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var dataDir = ResolveOblivionDataDir();
        Assert.SkipUnless(dataDir is not null,
            "Oblivion Data folder not found (set BETHESDA_TEST_DATA_ROOT or install Oblivion).");

        using var service = NifBrowserService.CreateFromBsa(Path.Combine(dataDir, "Oblivion - Meshes.bsa"));

        Assert.Contains(service.TexturePaths,
            p => p.EndsWith("Oblivion - Textures - Compressed.bsa", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(service.TexturePaths,
            p => p.EndsWith("DLCShiveringIsles - Textures.bsa", StringComparison.OrdinalIgnoreCase));
        // Sound/voice archives carry no texture content and must not be pulled in.
        Assert.DoesNotContain(service.TexturePaths,
            p => p.Contains("Sounds", StringComparison.OrdinalIgnoreCase) ||
                 p.Contains("Voices", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void OblivionNif_GlbExportScene_ResolvesDiffuseViaTexturingPropertyFallback()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var dataDir = ResolveOblivionDataDir();
        Assert.SkipUnless(dataDir is not null,
            "Oblivion Data folder not found (set BETHESDA_TEST_DATA_ROOT or install Oblivion).");

        using var service = NifBrowserService.CreateFromBsa(Path.Combine(dataDir, "Oblivion - Meshes.bsa"));

        byte[]? nifData = null;
        string? nifPath = null;
        foreach (var candidate in CandidateNifPaths)
        {
            nifData = service.ReadNifData(candidate);
            if (nifData is not null)
            {
                nifPath = candidate;
                break;
            }
        }

        Assert.SkipUnless(nifData is not null,
            $"None of the candidate NIFs found in Oblivion - Meshes.bsa: {string.Join(", ", CandidateNifPaths)}");

        var nif = NifParser.Parse(nifData);
        Assert.NotNull(nif);

        var scene = NifExportSceneBuilder.Build(nifData, nif, nifPath!);
        Assert.NotNull(scene);
        Assert.NotEmpty(scene.MeshParts);

        // TES4 architecture meshes texture every visible shape; without the NiTexturingProperty
        // fallback every part came back with a null diffuse and the preview rendered white.
        Assert.Contains(scene.MeshParts,
            p => !string.IsNullOrEmpty(p.Submesh.DiffuseTexturePath));
    }

    /// <summary>A named S4-passed asset takes the shared writer only through explicit production export.</summary>
    [Fact]
    public void S4QualifiedAsset_ExplicitProductionExportUsesSharedBytesAndPreviewStaysNative()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var dataDir = ResolveOblivionDataDir();
        Assert.SkipUnless(dataDir is not null, "Oblivion Data folder not found.");
        const string path = @"meshes\dungeons\fortruins\dungeon\decorubble\rfrubblehallschunk02.nif";
        var token = TestContext.Current.CancellationToken;
        using var service = NifBrowserService.CreateFromBsa(Path.Combine(dataDir, "Oblivion - Meshes.bsa"));
        var raw = Assert.IsType<byte[]>(service.ReadNifData(path));
        var viewer = Assert.IsType<BethesdaViewerScene>(service.BuildViewerSceneWithDiagnostics(raw, path).Scene);
        using var resolver = new NifTextureResolver(service.TexturePaths);
        Assert.True(NifNeutralSceneAdapter.TryAdapt(
            BethesdaViewerSceneGlbAdapter.ToGlbScene(viewer), resolver, Path.GetFileNameWithoutExtension(path),
            out var neutral, out var reason, token), reason);
        var expectedShared = GltfExporter.Encode(
            SceneGltfBuilder.Build(neutral!, GltfExportIntent.Interchange, token), token);
        var expectedNative = GlbWriter.WriteToBytes(BethesdaViewerSceneGlbAdapter.ToGlbScene(viewer), resolver);

        var actual = service.BuildExportGlbWithDiagnostics(raw, path, token);

        Assert.True(actual.ExternalGeometry.IsComplete);
        Assert.Equal(expectedShared, actual.GlbBytes);
        Assert.NotEqual(expectedNative, actual.GlbBytes);
        Assert.Equal(expectedNative, service.BuildGlbWithDiagnostics(raw, path).GlbBytes);
    }

    /// <summary>S4's retained skin, invalid-UV and no-scene cases keep their original native behavior.</summary>
    /// <param name="path">An exact source asset recorded by the S4 acceptance gate.</param>
    /// <param name="hasScene">Whether the original assembly contains exportable geometry.</param>
    [Theory]
    [InlineData(@"meshes\clothes\lowerclass\02\f\pants.nif", true)]
    [InlineData(@"meshes\clutter\candleskinny04.nif", true)]
    [InlineData(@"meshes\dungeons\misc\killbox01.nif", false)]
    public void S4NativeFallbacks_PreserveTheOriginalOutput(string path, bool hasScene)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var dataDir = ResolveOblivionDataDir();
        Assert.SkipUnless(dataDir is not null, "Oblivion Data folder not found.");
        using var service = NifBrowserService.CreateFromBsa(Path.Combine(dataDir, "Oblivion - Meshes.bsa"));
        var raw = Assert.IsType<byte[]>(service.ReadNifData(path));
        var viewer = service.BuildViewerSceneWithDiagnostics(raw, path).Scene;
        Assert.Equal(hasScene, viewer is not null);
        using var resolver = new NifTextureResolver(service.TexturePaths);
        var expected = viewer is null
            ? null
            : GlbWriter.WriteToBytes(BethesdaViewerSceneGlbAdapter.ToGlbScene(viewer), resolver);

        var actual = service.BuildExportGlbWithDiagnostics(raw, path, TestContext.Current.CancellationToken);

        Assert.True(actual.ExternalGeometry.IsComplete);
        Assert.Equal(expected, actual.GlbBytes);
    }
}
