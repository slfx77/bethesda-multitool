using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Nif;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Tests.Helpers;
using SharpGLTF.Schema2;
using Slfx77.Multitool.Media.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Export;

/// <summary>Requires textured rigid and skinned retail fixtures to pass both complete export paths.</summary>
[Trait("Category", BucketBTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class NifNeutralSceneRetailCorpusTests
{
    private const string DataDirectory = "Unpacked_Builds/PC_Final_Unpacked/Data";

    /// <summary>Checks actual texture pixels, geometry corners, source skins and encoded material behavior.</summary>
    /// <param name="relativePath">The deterministic model below the external FNV data directory.</param>
    /// <param name="expectedHash">The exact private fixture content identity.</param>
    /// <param name="requiresSkin">Whether this fixture must exercise a nonempty skin palette.</param>
    [Theory]
    [InlineData("meshes/clutter/junk/tincan01.nif",
        "E928406FDE567A4C933A0F9CB5344B7F5E9F70E66B76A2C65B45FC4E62D79BF1", false)]
    [InlineData("meshes/characters/_male/upperbody.nif",
        "65064044AAA4B2EE40D720921E633E57E25E4B9118E01B3F90F94CE83B73AC1A", true)]
    public void TexturedRetailFixture_PreservesGeometryMaterialsAndCompleteSkin(
        string relativePath, string expectedHash, bool requiresSkin)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var dataDirectory = RealAssetPaths.SampleDirectory(DataDirectory);
        Assert.SkipWhen(dataDirectory is null, RealAssetPaths.SkipMessage(DataDirectory));
        var path = Path.Combine(dataDirectory, relativePath);
        Assert.True(File.Exists(path), $"The named retail fixture is missing: {path}");
        Assert.InRange(new FileInfo(path).Length, 1, 4 * 1024 * 1024);
        var token = TestContext.Current.CancellationToken;
        token.ThrowIfCancellationRequested();
        var data = File.ReadAllBytes(path);
        Assert.Equal(expectedHash, Convert.ToHexString(SHA256.HashData(data)));
        var nif = Assert.IsType<NifInfo>(NifParser.Parse(data));
        var source = Assert.IsType<GlbScene>(NifExportSceneBuilder.Build(data, nif, relativePath));
        var original = new NifCorpusSourceSnapshot(source);
        var maximumInfluences = source.MeshParts.Where(static part => part.Skin is not null)
            .SelectMany(static part => part.Skin!.PerVertexInfluences)
            .Select(static influences => influences.Count(static influence => influence.Weight > 0))
            .DefaultIfEmpty(0).Max();
        Assert.InRange(maximumInfluences, requiresSkin ? 1 : 0, requiresSkin ? 4 : 0);
        // The legacy writer truncates above four influences. These named parity fixtures must not
        // acquire that limitation silently; complete source-to-neutral influence checks remain separate.
        using var resolver = new NifTextureResolver(dataDirectory);
        Assert.True(NifNeutralSceneAdapter.TryAdapt(source, resolver, relativePath, out var neutral,
            out var reason, token), $"{relativePath}: {reason}");
        original.AssertUnchanged(source);
        Assert.NotEmpty(neutral.Images);
        Assert.Contains(neutral.Materials, static material => material.Texture is not null);
        Assert.Contains(neutral.Materials, static material => material.NormalTexture is not null);
        Assert.Equal(requiresSkin, neutral.Skins.Count > 0);
        NifNeutralSceneCorpusTests.AssertOriginalNodesAndSkinPlacements(source, neutral, resolver);

        var nativeBytes = GlbWriter.WriteToBytes(source, resolver);
        var sharedBytes = GltfExporter.Encode(SceneGltfBuilder.Build(neutral, GltfExportIntent.Interchange, token), token);
        var native = ModelRoot.ParseGLB(nativeBytes);
        var shared = ModelRoot.ParseGLB(sharedBytes);
        NifCorpusExportAssertions.Equivalent(native, shared);
        Assert.Equal(expectedHash, Convert.ToHexString(SHA256.HashData(data)));
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{relativePath}: {neutral.Meshes.Count} meshes, {neutral.Skins.Count} skins, {neutral.Images.Count} images, " +
            $"maximum {maximumInfluences} positive influences; " +
            $"native {nativeBytes.Length} bytes, shared {sharedBytes.Length} bytes; SHA-256 {expectedHash}");

        var output = Environment.GetEnvironmentVariable("BMT_NEUTRAL_CORPUS_OUTPUT");
        if (string.IsNullOrWhiteSpace(output)) return;
        Directory.CreateDirectory(output);
        var stem = Path.GetFileNameWithoutExtension(relativePath);
        File.WriteAllBytes(Path.Combine(output, stem + ".native.glb"), nativeBytes);
        File.WriteAllBytes(Path.Combine(output, stem + ".shared.glb"), sharedBytes);
    }
}
