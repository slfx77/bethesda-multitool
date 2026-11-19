using System.Buffers.Binary;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Tests.Core.Formats.Nif.Materials;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>Exercises authored opacity paths and persistent-cache compatibility through both real resolvers.</summary>
[Collection(ProcessEnvironmentGroup.Name)]
public sealed class StarfieldOpacityTextureResolverTests : IDisposable
{
    private const string MaterialPath = @"materials\test\cutout.mat";
    private const string CacheEnabledVariable = "FALLOUT_VIEWER_PERSISTENT_TEXTURE_CACHE";
    private const string CacheDirectoryVariable = "FALLOUT_VIEWER_TEXTURE_CACHE_DIR";
    private static readonly byte[] _opacityPixels = [19, 61, 103, 255, 231, 47, 89, 255];
    private readonly string _root = Directory.CreateTempSubdirectory("bmt-sf-opacity-resolver-").FullName;
    private readonly string? _previousCacheEnabled = Environment.GetEnvironmentVariable(CacheEnabledVariable);
    private readonly string? _previousCacheDirectory = Environment.GetEnvironmentVariable(CacheDirectoryVariable);

    /// <summary>Isolates persistent entries from the user's cache while retaining the original environment.</summary>
    public StarfieldOpacityTextureResolverTests()
    {
        Environment.SetEnvironmentVariable(CacheEnabledVariable, "1");
        Environment.SetEnvironmentVariable(CacheDirectoryVariable, CacheDirectory);
    }

    /// <summary>Gets the loose source root, separate from every persistent-cache write.</summary>
    private string SourceDirectory => Path.Combine(_root, "source");

    /// <summary>Gets the private persistent-cache root.</summary>
    private string CacheDirectory => Path.Combine(_root, "cache");

    /// <summary>Restores process settings and removes only this case's private fixture directory.</summary>
    public void Dispose()
    {
        Environment.SetEnvironmentVariable(CacheEnabledVariable, _previousCacheEnabled);
        Environment.SetEnvironmentVariable(CacheDirectoryVariable, _previousCacheDirectory);
        Directory.Delete(_root, recursive: true);
    }

    /// <summary>Resolves the authored Data prefix and preserves distinct red coverage with opaque alpha.</summary>
    /// <param name="selectedSources">Whether to use explicit source selection rather than the legacy path list.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AuthoredOpacityPathDecodesThroughCpuAndGpuResolvers(bool selectedSources)
    {
        WriteSource();
        var request = MaterialTexturePathResolver.BuildStarfieldOpacityMapRequest(MaterialPath);
        using var cpu = CreateCpuResolver(selectedSources);
        using var gpu = CreateGpuResolver(selectedSources);

        var decoded = cpu.GetTexture(request);
        Assert.NotNull(decoded);
        Assert.Equal(2, decoded.Width);
        Assert.Equal(1, decoded.Height);
        Assert.Equal(_opacityPixels, decoded.Pixels);
        AssertOpacityPixels(gpu.GetTexture(request));
    }

    /// <summary>Does not substitute a texture when the admitted material's authored image is absent.</summary>
    /// <param name="selectedSources">Whether to use explicit source selection rather than the legacy path list.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingOpacityImageRemainsMissing(bool selectedSources)
    {
        WriteSource(includeImage: false);
        var request = MaterialTexturePathResolver.BuildStarfieldOpacityMapRequest(MaterialPath);
        using var cpu = CreateCpuResolver(selectedSources);
        using var gpu = CreateGpuResolver(selectedSources);

        Assert.Null(cpu.GetTexture(request));
        Assert.Null(gpu.GetTexture(request));
    }

    /// <summary>Refuses unsupported UV or flipbook policy even when the normalized image exists.</summary>
    /// <param name="selectedSources">Whether to use explicit source selection rather than the legacy path list.</param>
    /// <param name="flipbook">Selects flipbook refusal; false selects a nonidentity UV transform.</param>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void UnsupportedOpacityPolicyRemainsMissing(bool selectedSources, bool flipbook)
    {
        WriteSource(flipbook: flipbook, uv: flipbook
            ? StarfieldMaterialAlphaPolicyTests.AlphaUvFixture.None
            : StarfieldMaterialAlphaPolicyTests.AlphaUvFixture.Scaled);
        var request = MaterialTexturePathResolver.BuildStarfieldOpacityMapRequest(MaterialPath);
        using var cpu = CreateCpuResolver(selectedSources);
        using var gpu = CreateGpuResolver(selectedSources);

        Assert.Null(cpu.GetTexture(request));
        Assert.Null(gpu.GetTexture(request));
    }

    /// <summary>Bypasses an old opacity miss while consuming unchanged positive diffuse and normal entries.</summary>
    [Fact]
    public void FreshResolverBypassesOldOpacityNegativeWithoutInvalidatingOtherRoles()
    {
        WriteSource();
        var opacityRequest = MaterialTexturePathResolver.BuildStarfieldOpacityMapRequest(MaterialPath);
        var normalRequest = MaterialTexturePathResolver.BuildStarfieldNormalMapRequest(MaterialPath);
        string identity;
        using (var first = new NifGpuTextureResolver(SourceDirectory))
        {
            identity = first.SourceSetIdentity;
        }

        var cache = new ReferenceDecodedTextureDiskCache12(CacheDirectory);
        var oldOpacityKey = identity + "|" + opacityRequest;
        var diffuse = SinglePixel(37, 73, 109);
        var normal = SinglePixel(149, 181, 211);
        cache.Store(oldOpacityKey, null);
        cache.Store(identity + "|" + MaterialPath, diffuse);
        cache.Store(identity + "|" + normalRequest, normal);
        Assert.True(cache.TryLoad(oldOpacityKey, out var previous, out var wasNegative));
        Assert.True(wasNegative);
        Assert.Null(previous);

        using var fresh = new NifGpuTextureResolver(SourceDirectory);
        Assert.Equal(identity, fresh.SourceSetIdentity);
        AssertOpacityPixels(fresh.GetTexture(opacityRequest));
        var retainedDiffuse = fresh.GetTexture(MaterialPath);
        var retainedNormal = fresh.GetTexture(normalRequest);
        Assert.NotNull(retainedDiffuse);
        Assert.NotNull(retainedNormal);
        Assert.Equal(Assert.Single(diffuse.MipLevels).Bytes.ToArray(), Assert.Single(retainedDiffuse.MipLevels).Bytes.ToArray());
        Assert.Equal(Assert.Single(normal.MipLevels).Bytes.ToArray(), Assert.Single(retainedNormal.MipLevels).Bytes.ToArray());

        Assert.True(cache.TryLoad(oldOpacityKey + "|sf-opacity-path-v1", out var corrected, out var isNegative));
        Assert.False(isNegative);
        AssertOpacityPixels(corrected);
        Assert.True(cache.TryLoad(oldOpacityKey, out var stillMissing, out var stillNegative));
        Assert.True(stillNegative);
        Assert.Null(stillMissing);
    }

    /// <summary>Creates the requested actual CPU source route; the caller owns its disposal.</summary>
    /// <param name="selectedSources">Whether to retain explicit source-selection provenance.</param>
    /// <returns>A new CPU texture resolver over this case's loose fixture.</returns>
    private NifTextureResolver CreateCpuResolver(bool selectedSources) => selectedSources
        ? new NifTextureResolver(AssetSourcePlan.FromPaths([SourceDirectory]))
        : new NifTextureResolver(SourceDirectory);

    /// <summary>Creates the requested actual GPU-payload route without requiring a graphics device.</summary>
    /// <param name="selectedSources">Whether to retain explicit source-selection provenance.</param>
    /// <returns>A new resolver whose sources and in-memory cache the caller disposes.</returns>
    private NifGpuTextureResolver CreateGpuResolver(bool selectedSources) => selectedSources
        ? new NifGpuTextureResolver(AssetSourcePlan.FromPaths([SourceDirectory]))
        : new NifGpuTextureResolver(SourceDirectory);

    /// <summary>Writes the existing authored material fixture and an optional literal RGBA DDS.</summary>
    /// <param name="includeImage">Whether the material's image is available.</param>
    /// <param name="flipbook">Whether the selected opacity layer uses unsupported flipbook behavior.</param>
    /// <param name="uv">The existing fixture's authored UV policy.</param>
    private void WriteSource(bool includeImage = true, bool flipbook = false,
        StarfieldMaterialAlphaPolicyTests.AlphaUvFixture uv = StarfieldMaterialAlphaPolicyTests.AlphaUvFixture.None)
    {
        var materials = Directory.CreateDirectory(Path.Combine(SourceDirectory, "materials")).FullName;
        File.WriteAllBytes(Path.Combine(materials, "materialsbeta.cdb"),
            StarfieldMaterialAlphaPolicyTests.BuildDatabase(layerIsFlipbook: flipbook, alphaUvFixture: uv));
        if (includeImage)
        {
            var textures = Directory.CreateDirectory(Path.Combine(SourceDirectory, "textures", "test")).FullName;
            File.WriteAllBytes(Path.Combine(textures, "fence_opacity.dds"), TwoPixelDds());
        }
    }

    /// <summary>Checks literal uploaded bytes, including coverage in red rather than opaque alpha.</summary>
    /// <param name="payload">The actual resolver or persistent-cache output.</param>
    private static void AssertOpacityPixels(GpuTexturePayload? payload)
    {
        Assert.NotNull(payload);
        Assert.Equal(GpuTexturePayloadFormat.Rgba8, payload.Format);
        Assert.Equal(2, payload.Width);
        Assert.Equal(1, payload.Height);
        Assert.Equal(_opacityPixels, payload.MipLevels[0].Bytes.ToArray());
    }

    /// <summary>Builds a distinctive preexisting cache entry whose source material has no matching role image.</summary>
    /// <param name="red">Stored red byte.</param>
    /// <param name="green">Stored green byte.</param>
    /// <param name="blue">Stored blue byte.</param>
    /// <returns>One opaque RGBA texel.</returns>
    private static GpuTexturePayload SinglePixel(byte red, byte green, byte blue) =>
        new(GpuTexturePayloadFormat.Rgba8, 1, 1, [new GpuTextureMipPayload(1, 1, [red, green, blue, 255])]);

    /// <summary>Builds a two-by-one uncompressed DDS with explicit byte masks and literal sample values.</summary>
    /// <returns>A complete DDS containing the two opacity samples.</returns>
    private static byte[] TwoPixelDds()
    {
        var bytes = new byte[136];
        "DDS "u8.CopyTo(bytes);
        Word(4, 124);
        Word(8, 0x100F);
        Word(12, 1);
        Word(16, 2);
        Word(20, 8);
        Word(28, 1);
        Word(76, 32);
        Word(80, 0x41);
        Word(88, 32);
        Word(92, 0x000000FF);
        Word(96, 0x0000FF00);
        Word(100, 0x00FF0000);
        Word(104, 0xFF000000);
        Word(108, 0x1000);
        _opacityPixels.CopyTo(bytes, 128);
        return bytes;

        // Writes a fixed DDS header field in its specified little-endian byte order.
        void Word(int offset, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset, 4), value);
    }
}
