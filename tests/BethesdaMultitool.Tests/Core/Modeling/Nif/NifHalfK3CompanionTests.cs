using System.Buffers.Binary;
using System.Text.Json;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>Exercises original legacy companion placement, HALF ownership and sequential budget composition through the real reader.</summary>
public sealed class NifHalfK3CompanionTests
{
    /// <summary>The original companion graph is unchanged by read purpose; only Conversion invokes the real HALF encoder.</summary>
    [Theory]
    [InlineData(ModelReadPurpose.Inspection, 0, true)]
    [InlineData(ModelReadPurpose.Preview, 0, true)]
    [InlineData(ModelReadPurpose.Conversion, 1, true)]
    [InlineData(ModelReadPurpose.Inspection, 0, false)]
    [InlineData(ModelReadPurpose.Preview, 0, false)]
    [InlineData(ModelReadPurpose.Conversion, 1, false)]
    public async Task NormalCompanionKeepsOriginalIdentityAndPurpose(ModelReadPurpose purpose, int encodes, bool specular)
    {
        var diffuse = SyntheticDds.Dxt1Single(SyntheticDds.OpaqueDxt1Block);
        var normalBytes = NifHalfSeamFixtures.Dds();
        var original = normalBytes.ToArray();
        var fileSystem = new MemoryGameFileSystem("half-k3-layer", ("textures/a.dds", diffuse), ("textures/a_n.dds", normalBytes));
        await using var companions = new BethesdaTextureCompanions(fileSystem, fileSystem.Label);
        await using var cache = new NifModelReadCache(4096);
        var codec = new NifHalfSeamCodec();
        var document = await ReadAsync(NifK3SceneFixtures.Build(materialName: specular ? "Ordinary" : "skin"),
            companions.ResolveAsync, cache, codec, purpose);
        Assert.Equal(2, document.Images.Count);
        Assert.Equal(encodes, codec.Encodes);
        Assert.Equal(2, fileSystem.Reads);
        Assert.Equal(348 + encodes * 427, cache.AccountedBytes);
        var material = Assert.Single(document.Materials).Source!;
        var baseLayer = Assert.Single(material.Layers, layer => layer.Role == SceneTextureLayerRole.BaseColor);
        var normal = Assert.Single(material.Layers, layer => layer.Role == SceneTextureLayerRole.Normal);
        Assert.Equal(0, baseLayer.Binding.ImageIndex);
        Assert.Equal(1, normal.Binding.ImageIndex);
        Assert.Equal(0, normal.Binding.SamplerIndex);
        Assert.Equal(baseLayer.Binding.SamplerIndex, normal.Binding.SamplerIndex);
        Assert.Equal(1, baseLayer.Binding.TextureCoordinateSet);
        Assert.Equal(1, normal.Binding.TextureCoordinateSet);
        Assert.Null(baseLayer.Binding.Transform);
        Assert.Equal(baseLayer.Binding.Transform, normal.Binding.Transform);
        Assert.Equal(new SceneSampler(SceneTextureWrap.Repeat, SceneTextureWrap.ClampToEdge,
            SceneTextureFilter.LinearMipmapNearest, SceneTextureFilter.Linear), Assert.Single(document.Samplers));
        Assert.Equal(specular, material.Layers.Any(layer => layer.Role == SceneTextureLayerRole.Specular));
        if (specular)
        {
            Assert.Equal(normal.Binding, Assert.Single(material.Layers, layer => layer.Role == SceneTextureLayerRole.Specular).Binding);
        }
        var image = document.Images[1].Source!;
        AssertOriginal(image, original, companions.Id, "textures/a_n.dds", "2", SceneImageOrigin.PlatformCompanion);
        Assert.Equal(encodes == 1, image.StandardPayload is not null);
        if (encodes == 1)
        {
            NifHalfSeamFixtures.AssertExr(image.StandardPayload!.Payload.Content);
            Assert.Null(image.StandardPayload.Descriptor.Compression);
        }
        using var facts = TextureFacts(document, 1);
        Assert.Contains("Assumed", facts.RootElement.GetProperty("engineConvention").GetString(), StringComparison.Ordinal);
        AssertRequest(Assert.Single(facts.RootElement.GetProperty("requests").EnumerateArray()), "textures/a_n.dds", 6);
        Assert.Equal(encodes == 1, facts.RootElement.GetProperty("dds").TryGetProperty("halfFallback", out _));
        Assert.DoesNotContain(document.Diagnostics, row => row.Code == NifModelTextureSource.HalfFallbackDiagnostic);
        normalBytes.AsSpan().Clear();
        Assert.Equal(original, image.Original!.CopyContent());
        if (encodes == 1)
        {
            NifHalfSeamFixtures.AssertExr(image.StandardPayload!.Payload.Content);
        }
    }

    /// <summary>Equal diffuse bytes retain each authored sibling path; equal normal bytes deduplicate only after original resolution.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AuthoredPathsSurviveContentDeduplication(bool equalNormalBytes)
    {
        var diffuse = SyntheticDds.Dxt1Single(SyntheticDds.OpaqueDxt1Block);
        var firstBytes = NifHalfSeamFixtures.Dds();
        var secondBytes = NifHalfSeamFixtures.Dds(swapped: !equalNormalBytes);
        var fileSystem = new MemoryGameFileSystem("half-k3-layer", ("textures/a.dds", diffuse), ("textures/b.dds", diffuse),
            ("textures/a_n.dds", firstBytes), ("textures/b_n.dds", secondBytes));
        await using var companions = new BethesdaTextureCompanions(fileSystem, fileSystem.Label);
        await using var cache = new NifModelReadCache(4096);
        var codec = new NifHalfSeamCodec();
        var document = await ReadAsync(NifK3SceneFixtures.Build(twoTextures: true), companions.ResolveAsync, cache, codec);
        var secondImage = equalNormalBytes ? 1 : 2;
        Assert.Equal(equalNormalBytes ? 2 : 3, document.Images.Count);
        Assert.Equal(equalNormalBytes ? 1 : 2, codec.Encodes);
        Assert.Equal(4, fileSystem.Reads);
        Assert.Equal(equalNormalBytes ? 1123L : 1550L, cache.AccountedBytes);
        Assert.Equal(4, cache.Digests.Count);
        Assert.Equal(2, document.Materials.Count);
        for (var index = 0; index < 2; index++)
        {
            var layers = document.Materials[index].Layers;
            Assert.Equal(0, Assert.Single(layers, layer => layer.Role == SceneTextureLayerRole.BaseColor).Binding.ImageIndex);
            Assert.Equal(index == 0 ? 1 : secondImage, Assert.Single(layers, layer => layer.Role == SceneTextureLayerRole.Normal).Binding.ImageIndex);
            Assert.Equal(Assert.Single(layers, layer => layer.Role == SceneTextureLayerRole.Normal).Binding,
                Assert.Single(layers, layer => layer.Role == SceneTextureLayerRole.Specular).Binding);
        }
        AssertOriginal(document.Images[1].Source!, firstBytes, companions.Id, "textures/a_n.dds", "2", SceneImageOrigin.PlatformCompanion);
        Assert.Equal(secondBytes, document.Images[secondImage].Source!.Original!.CopyContent());
        NifHalfSeamFixtures.AssertExr(document.Images[1].Source!.StandardPayload!.Payload.Content);
        NifHalfSeamFixtures.AssertExr(document.Images[secondImage].Source!.StandardPayload!.Payload.Content, !equalNormalBytes);
        using var baseFacts = TextureFacts(document, 0);
        var paths = baseFacts.RootElement.GetProperty("oblivionNormalCompanions").EnumerateArray().ToArray();
        Assert.Equal(2, paths.Length);
        Assert.Equal("textures/a.dds", paths[0].GetProperty("basePath").GetString());
        Assert.Equal("textures/a_n.dds", paths[0].GetProperty("path").GetString());
        Assert.Equal(1, paths[0].GetProperty("image").GetInt32());
        Assert.Equal("textures/b.dds", paths[1].GetProperty("basePath").GetString());
        Assert.Equal("textures/b_n.dds", paths[1].GetProperty("path").GetString());
        Assert.Equal(secondImage, paths[1].GetProperty("image").GetInt32());
        using var secondFacts = TextureFacts(document, secondImage);
        var requests = secondFacts.RootElement.GetProperty("requests").EnumerateArray().ToArray();
        Assert.Equal(equalNormalBytes ? 2 : 1, requests.Length);
        AssertRequest(requests[^1], "textures/b_n.dds", 10);
        if (equalNormalBytes)
        {
            var alias = Assert.Single(secondFacts.RootElement.GetProperty("sameContent").EnumerateArray());
            Assert.Equal("textures/b_n.dds", alias.GetProperty("path").GetString());
            Assert.Equal("4", alias.GetProperty("occurrenceId").GetString());
        }
        else
        {
            AssertOriginal(document.Images[2].Source!, secondBytes, companions.Id, "textures/b_n.dds", "4", SceneImageOrigin.PlatformCompanion);
        }
    }

    /// <summary>Identical bytes in authored Base and convention-derived Normal occurrences retain their distinct origins.</summary>
    [Fact]
    public async Task ContentDeduplicationDoesNotEraseSourceOrigin()
    {
        var bytes = NifHalfSeamFixtures.Dds();
        await using var companions = NifModelTestSupport.Companions(("textures/a.dds", bytes), ("textures/a_n.dds", bytes));
        await using var cache = new NifModelReadCache(4096);
        var codec = new NifHalfSeamCodec();
        var document = await ReadAsync(NifK3SceneFixtures.Build(), companions.ResolveAsync, cache, codec);
        Assert.Equal(2, document.Images.Count);
        Assert.Equal(2, codec.Encodes);
        Assert.Equal(1278L, cache.AccountedBytes);
        AssertOriginal(document.Images[0].Source!, bytes, companions.Id, "textures/a.dds", "1", SceneImageOrigin.SourceReference);
        AssertOriginal(document.Images[1].Source!, bytes, companions.Id, "textures/a_n.dds", "2", SceneImageOrigin.PlatformCompanion);
        Assert.Equal(document.Images[0].Source!.Original!.Sha256, document.Images[1].Source!.Original!.Sha256);
        NifHalfSeamFixtures.AssertExr(document.Images[0].Source!.StandardPayload!.Payload.Content);
        NifHalfSeamFixtures.AssertExr(document.Images[1].Source!.StandardPayload!.Payload.Content);
        Assert.Equal(0, Assert.Single(Assert.Single(document.Materials).Layers, layer => layer.Role == SceneTextureLayerRole.BaseColor).Binding.ImageIndex);
        Assert.Equal(1, Assert.Single(document.Materials[0].Layers, layer => layer.Role == SceneTextureLayerRole.Normal).Binding.ImageIndex);
    }

    /// <summary>The first optional output is charged before the next companion read, preserving the explicit source-availability boundary.</summary>
    [Theory]
    [InlineData(ModelReadPurpose.Inspection, 1656L, 4)]
    [InlineData(ModelReadPurpose.Conversion, 911L, 3)]
    public async Task RetainedFallbackReducesLaterCompanionHeadroom(ModelReadPurpose purpose, long accounted, int reads)
    {
        var diffuse = SyntheticDds.Dxt1Single(SyntheticDds.OpaqueDxt1Block);
        var first = NifHalfSeamFixtures.Dds();
        var second = NifHalfSeamFixtures.Dds(width: 64);
        Assert.Equal(1172, second.Length);
        var fileSystem = new MemoryGameFileSystem("half-k3-layer", ("textures/a.dds", diffuse), ("textures/b.dds", diffuse),
            ("textures/a_n.dds", first), ("textures/b_n.dds", second));
        await using var companions = new BethesdaTextureCompanions(fileSystem, fileSystem.Label);
        await using var cache = new NifModelReadCache(1800);
        var codec = new NifHalfSeamCodec();
        var document = await ReadAsync(NifK3SceneFixtures.Build(twoTextures: true), companions.ResolveAsync, cache, codec, purpose);
        var conversion = purpose == ModelReadPurpose.Conversion;
        Assert.Equal(conversion ? 2 : 3, document.Images.Count);
        Assert.Equal(conversion ? 1 : 0, codec.Encodes);
        Assert.Equal(accounted, cache.AccountedBytes);
        Assert.Equal(reads, fileSystem.Reads);
        Assert.Equal(reads, cache.Digests.Count);
        Assert.Equal(first, document.Images[1].Source!.Original!.CopyContent());
        Assert.DoesNotContain(document.Diagnostics, row => row.Code == NifModelTextureSource.HalfFallbackDiagnostic);
        using var facts = TextureFacts(document, 0);
        var last = facts.RootElement.GetProperty("oblivionNormalCompanions").EnumerateArray().Last();
        Assert.Equal("textures/b_n.dds", last.GetProperty("path").GetString());
        if (conversion)
        {
            NifHalfSeamFixtures.AssertExr(document.Images[1].Source!.StandardPayload!.Payload.Content);
            Assert.DoesNotContain(document.Materials[1].Layers, layer => layer.Role == SceneTextureLayerRole.Normal);
            Assert.DoesNotContain(cache.Digests.Keys, reference => reference.Path == "textures/b_n.dds");
            Assert.Equal(JsonValueKind.Null, last.GetProperty("image").ValueKind);
            Assert.Equal("no unique readable companion", last.GetProperty("outcome").GetString());
        }
        else
        {
            Assert.Equal(2, Assert.Single(document.Materials[1].Layers, layer => layer.Role == SceneTextureLayerRole.Normal).Binding.ImageIndex);
            Assert.Equal(second, document.Images[2].Source!.Original!.CopyContent());
            Assert.Equal(2, last.GetProperty("image").GetInt32());
            Assert.All(document.Images, image => Assert.Null(image.Source!.StandardPayload));
        }
    }

    /// <summary>
    ///     A refused first fallback retains no encoded charge, allowing the next exact HALF output under the same fixed
    ///     allowance. Each case publishes exactly one output, but the refusals happen at different places: a valid first
    ///     leaves no peak room, so the second is refused by the adapter before any encoder entry; a nonfinite first is
    ///     refused inside its own counted entry, because Shared's DDS view keeps nonfinite words as source data and the
    ///     encoder owns the finite-only policy.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RefusedFirstOutputLeavesTheNextEncodingAllowance(bool nonfiniteFirst)
    {
        var diffuse = SyntheticDds.Dxt1Single(SyntheticDds.OpaqueDxt1Block);
        var first = NifHalfSeamFixtures.Dds();
        if (nonfiniteFirst)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(first.AsSpan(148), 0x7c00);
        }
        var second = NifHalfSeamFixtures.Dds(swapped: true);
        await using var companions = NifModelTestSupport.Companions(("textures/a.dds", diffuse), ("textures/b.dds", diffuse),
            ("textures/a_n.dds", first), ("textures/b_n.dds", second));
        await using var cache = new NifModelReadCache(1800);
        var codec = new NifHalfSeamCodec();
        var document = await ReadAsync(NifK3SceneFixtures.Build(twoTextures: true), companions.ResolveAsync, cache, codec);
        Assert.Equal(3, document.Images.Count);
        // Entries, not outputs. DdsRgbaHalfSurface.Read admits nonfinite words unmodified ("encoders set their own
        // policy"), and OpenExrHalfEncoder.EncodeRgbaHalf throws NotSupportedException for an exponent-31 word before
        // allocating output. The nonfinite original therefore enters the real encoder once and leaves with that type.
        Assert.Equal(nonfiniteFirst ? 2 : 1, codec.Encodes);
        Assert.Equal(1, codec.Outputs);
        if (nonfiniteFirst)
        {
            var refusal = Assert.Single(codec.Failures);
            Assert.Equal(1, refusal.Entry);
            Assert.IsType<NotSupportedException>(refusal.Failure);
        }
        else
        {
            Assert.Empty(codec.Failures);
        }
        Assert.Equal(1123L, cache.AccountedBytes);
        Assert.Equal(first, document.Images[1].Source!.Original!.CopyContent());
        Assert.Equal(second, document.Images[2].Source!.Original!.CopyContent());
        Assert.Single(document.Diagnostics, row => row.Code == NifModelTextureSource.HalfFallbackDiagnostic);
        var selectedIndex = nonfiniteFirst ? 2 : 1;
        var refusedIndex = nonfiniteFirst ? 1 : 2;
        NifHalfSeamFixtures.AssertExr(document.Images[selectedIndex].Source!.StandardPayload!.Payload.Content, nonfiniteFirst);
        Assert.Null(document.Images[refusedIndex].Source!.StandardPayload);
        using var refused = TextureFacts(document, refusedIndex);
        Assert.Equal("refused", refused.RootElement.GetProperty("dds").GetProperty("halfFallback").GetProperty("status").GetString());
    }

    /// <summary>Pre-cancel or cancellation at the second encoder never returns a partially completed document or charges its second output.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancellationAfterTheFirstOutputDoesNotChargeTheSecond(bool duringSecond)
    {
        var diffuse = SyntheticDds.Dxt1Single(SyntheticDds.OpaqueDxt1Block);
        var first = NifHalfSeamFixtures.Dds();
        var second = NifHalfSeamFixtures.Dds(swapped: true);
        await using var companions = NifModelTestSupport.Companions(("textures/a.dds", diffuse), ("textures/b.dds", diffuse),
            ("textures/a_n.dds", first), ("textures/b_n.dds", second));
        await using var cache = new NifModelReadCache(4096);
        using var cancel = new CancellationTokenSource();
        var codec = new NifHalfSeamCodec { BeforeEncode = count => { if (count == 2) { cancel.Cancel(); } } };
        if (!duringSecond)
        {
            cancel.Cancel();
        }
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ReadAsync(NifK3SceneFixtures.Build(twoTextures: true),
            companions.ResolveAsync, cache, codec, cancellationToken: cancel.Token));
        Assert.Equal(duringSecond ? 2 : 0, codec.Encodes);
        Assert.Equal(duringSecond ? 1123L : 0L, cache.AccountedBytes);
        Assert.Equal(duringSecond ? 4 : 0, cache.Digests.Count);
        Assert.Equal(NifHalfSeamFixtures.Dds(), first);
        Assert.Equal(NifHalfSeamFixtures.Dds(swapped: true), second);
    }

    /// <summary>Supplies an actual reader context with a cancellable shared cache and a production-forwarding codec.</summary>
    private static async Task<ModelDocument> ReadAsync(byte[] bytes, ModelCompanionResolver resolver,
        NifModelReadCache cache, INifTextureCodec codec, ModelReadPurpose purpose = ModelReadPurpose.Conversion,
        CancellationToken cancellationToken = default)
    {
        await using var source = new InMemoryAssetSource("half-k3-seam");
        var item = new ModelSourceItem(source, source.Add("meshes/half-k3.nif", bytes));
        using var input = new MemoryStream(bytes, false);
        var context = new ModelReadContext(item, input, cache, ModelNativeDetail.Metadata,
            companionResolver: resolver, purpose: purpose);
        return new NifModelReader(codec).Read(item, context, cancellationToken).Document;
    }

    /// <summary>Checks original source ownership and the precise packed-format descriptor without normalizing source values.</summary>
    private static void AssertOriginal(SceneImageSource source, byte[] bytes, string sourceId, string path,
        string occurrence, SceneImageOrigin origin)
    {
        Assert.Equal(origin, source.Origin);
        Assert.Equal(bytes, source.Original!.CopyContent());
        Assert.Equal(sourceId, source.Location!.SourceIdentity);
        Assert.Equal(sourceId, source.Location.AssetReference!.SourceId);
        Assert.Equal(path, source.Location.AssetReference.Path);
        Assert.Equal(occurrence, source.Location.AssetReference.OccurrenceId);
        Assert.Equal("DXGI", source.Descriptor.PixelFormatNamespace);
        Assert.Equal("10", source.Descriptor.PixelFormatCode);
        Assert.Equal("none", source.Descriptor.Compression);
        Assert.Equal(SceneColorSpace.Unknown, source.Descriptor.ColorSpace);
        Assert.Equal(SceneValueProvenance.Unknown, source.Descriptor.ColorSpaceProvenance);
        Assert.Equal(SceneAlphaMeaning.Unknown, source.Descriptor.AlphaMeaning);
        Assert.Equal(SceneTextureMipPresence.Unknown, Assert.Single(source.Descriptor.MipLevels).Presence);
        Assert.Null(source.Derivation);
        Assert.Empty(source.DisplayTransforms);
    }

    /// <summary>Returns source facts for one exact image identity, never by name or counts alone.</summary>
    private static JsonDocument TextureFacts(ModelDocument document, int image) => JsonDocument.Parse(
        Assert.Single(document.NativeStates, row => row.Kind == NifModelTextureSource.TextureKind &&
            row.Target.Kind == SceneElementKind.Image && row.Target.Index == image).PayloadJson);

    /// <summary>Checks the original path, block identity, inferred role and reused Base image relationship.</summary>
    private static void AssertRequest(JsonElement request, string path, int block)
    {
        Assert.Equal(path, request.GetProperty("authored").GetString());
        Assert.Equal(block, request.GetProperty("sourceBlock").GetInt32());
        Assert.Equal("NiSourceTexture", request.GetProperty("sourceType").GetString());
        Assert.Equal("Normal", request.GetProperty("role").GetString());
        Assert.Equal(0, request.GetProperty("companionOf").GetInt32());
    }
}
