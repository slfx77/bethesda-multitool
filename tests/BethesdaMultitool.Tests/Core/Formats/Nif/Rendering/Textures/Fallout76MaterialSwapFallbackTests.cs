using System.Numerics;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Textures;

/// <summary>Exercises FO76 whole-material fallback through the real NIF extractor and material resolver.</summary>
public sealed class Fallout76MaterialSwapFallbackTests
{
    private const string Original = @"materials\test\original.bgsm";
    private const string Target = @"materials\test\target.bgsm";
    private const string AuthoredOriginal = @"C:\Projects\76\Build\PC\Materials\test\original.bgsm";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingOrUnparseableTarget_RetainsOriginalWholeMaterial(bool malformed)
    {
        var files = new Dictionary<string, byte[]> { [Original] = MaterialBytes("original", true) };
        if (malformed) files[Target] = new byte[64]; // Invalid BGSM magic: resolver's ordinary null result.
        using var resolver = new NifTextureResolver([new MaterialSource(files)]);
        var submesh = Extract(resolver);

        Assert.Equal("textures/test/original_d.dds", submesh.DiffuseTexturePath);
        Assert.Equal("textures/test/original_n.dds", submesh.NormalMapTexturePath);
        Assert.Equal("textures/test/original_r.dds", submesh.SpecularMapTexturePath);
        Assert.Equal("textures/test/original_g.dds", submesh.BgsmGlowMapTexturePath);
        Assert.Equal(new Vector3(0.25f, 0.5f, 1f), submesh.BgsmEmissionColor);
        Assert.True(submesh.HasAlphaBlend);
        Assert.True(submesh.HasAlphaTest);
        Assert.Equal((byte)73, submesh.AlphaTestThreshold);
        Assert.True(submesh.IsDoubleSided);
        Assert.Equal(0.25f, submesh.MaterialAlpha);
        Assert.Equal((0.25f, 0.5f, 0.75f), submesh.SpecularColor);
    }

    [Fact]
    public void SuccessfulTarget_ReplacesOriginalMaterialState()
    {
        var files = new Dictionary<string, byte[]>
        {
            [Original] = MaterialBytes("original", true),
            [Target] = MaterialBytes("target", false)
        };
        using var resolver = new NifTextureResolver([new MaterialSource(files)]);
        var submesh = Extract(resolver);

        Assert.Equal("textures/test/target_d.dds", submesh.DiffuseTexturePath);
        Assert.Equal("textures/test/target_n.dds", submesh.NormalMapTexturePath);
        Assert.False(submesh.HasAlphaBlend);
        Assert.False(submesh.HasAlphaTest);
        Assert.False(submesh.IsDoubleSided);
        Assert.Equal(1f, submesh.MaterialAlpha);
        Assert.Equal((0f, 0f, 0f), submesh.SpecularColor);
        Assert.Equal(Vector3.Zero, submesh.BgsmEmissionColor);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TargetReadException_PropagatesWithoutFallback(bool canceled)
    {
        Exception failure = canceled ? new OperationCanceledException() : new InvalidDataException("material read failed");
        using var resolver = new NifTextureResolver([new MaterialSource(
            new Dictionary<string, byte[]> { [Original] = MaterialBytes("original", true) }, failure)]);

        var actual = Record.Exception(() => { _ = Extract(resolver); });
        Assert.Same(failure, actual);
    }

    /// <summary>Uses the existing independent BS155 fixture with an absolute authored material name.</summary>
    private static RenderableSubmesh Extract(NifTextureResolver resolver)
    {
        var bytes = NifK7Fallout76Fixtures.Scene(shader: new NifK7Lighting { Name = AuthoredOriginal });
        var nif = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var model = NifGeometryExtractor.Extract(bytes, nif, resolver,
            materialSwaps: MaterialSwapTable.Create([new MaterialSwapPair(Original, Target)]));
        Assert.NotNull(model);
        return Assert.Single(model.Submeshes);
    }

    /// <summary>Uses the existing field-written v22 BGSM fixture with discriminating original/target state.</summary>
    private static byte[] MaterialBytes(string name, bool original)
    {
        return NifK7MaterialFiles.Bgsm(new NifK6MaterialHeader
        {
            Alpha = original ? 0.25f : 1f, Blend = original, Test = original,
            TestThreshold = 73, TwoSided = original
        }, textures:
        [
            $"textures/test/{name}_d.dds", $"textures/test/{name}_n.dds", "", "",
            $"textures/test/{name}_g.dds", "", $"textures/test/{name}_r.dds", "", "", ""
        ], specular: original, specularColor: (0.25f, 0.5f, 0.75f), specularMult: 0.5f,
            emit: original, emitColor: (0.125f, 0.25f, 0.5f), emitMult: 2f, glowmap: original);
    }

    /// <summary>Supplies original material bytes through the production raw-source resolver seam.</summary>
    private sealed class MaterialSource(IReadOnlyDictionary<string, byte[]> files, Exception? targetFailure = null)
        : INifTextureSource
    {
        public DecodedTexture? TryLoad(string path) => null;

        public byte[]? TryLoadRaw(string path)
        {
            if (path == Target && targetFailure is not null) throw targetFailure;
            return files.TryGetValue(path, out var bytes) ? bytes : null;
        }

        public bool Exists(string path) => files.ContainsKey(path);
        public bool TryGetAssetMetadata(string path, out NifTextureSourceAssetMetadata metadata)
        {
            metadata = default;
            return false;
        }
        public void Dispose() { }
    }
}
