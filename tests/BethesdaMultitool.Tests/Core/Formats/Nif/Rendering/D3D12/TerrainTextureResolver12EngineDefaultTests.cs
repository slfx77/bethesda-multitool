using System.Buffers.Binary;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Vortice.Direct3D12;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     <see cref="TerrainTextureResolver12.EngineDefault" /> is asked for once per unauthored terrain slot. It hands back
///     one streamed entry, acquired once, with one bindless index, also through a broken LTEX chain; a replacement
///     resolver, which is what an asset-revision rebuild creates, resolves its own.
/// </summary>
[Trait("Category", GpuTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class TerrainTextureResolver12EngineDefaultTests
{
    /// <summary>FormID of an LTEX the resolver has no record for, so its chain breaks to the engine default.</summary>
    private const uint UnknownLandscapeTexture = 0x00012345;

    /// <summary>
    ///     Before the cache, every access went back through the texture cache and took another reference that terrain
    ///     never releases, so the reference count grew with every call.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EngineDefaultIsOneEntryAcquiredOnceUntilTheResolverIsReplaced(bool texturePresent)
    {
        GpuTestGuard.SkipUnlessEnabled();
        var root = Directory.CreateTempSubdirectory("bmt-terrain-engine-default-").FullName;
        try
        {
            if (texturePresent)
            {
                var texture = Path.Combine(root, "textures", "landscape", "DirtWasteland01.dds");
                Directory.CreateDirectory(Path.GetDirectoryName(texture)!);
                File.WriteAllBytes(texture, OneTexelDds());
            }

            var plan = AssetSourcePlan.FromPaths([root]);
            var landscapeTextures = new Dictionary<uint, LandscapeTextureRecord>();
            var textureSets = new Dictionary<uint, TextureSetRecord>();
            using var gpu = GpuDevice12.Create(adapterPolicy: GpuAdapterPolicy.WarpOnly);
            Assert.NotNull(gpu);
            using var heap = new GpuDescriptorHeapAllocator12(
                gpu, DescriptorHeapType.ConstantBufferViewShaderResourceViewUnorderedAccessView, 16, 2, 8);
            using var queue = new GpuDeletionQueue12(2);
            using var recorder = new GpuCommandRecorder12(gpu);

            GpuTextureCache12.Entry first;
            using (var resolver = new TerrainTextureResolver12(gpu, recorder, heap, queue, landscapeTextures,
                       textureSets, [], BethesdaGame.FalloutNewVegas, plan))
            {
                first = resolver.EngineDefault;
                var again = resolver.EngineDefault;
                var fallback = resolver.Resolve(UnknownLandscapeTexture);

                Assert.Same(first, again);
                Assert.Same(first, fallback);
                Assert.Equal(first.BindlessIndex, fallback.BindlessIndex);
                Assert.NotNull(first.CacheKey);
                Assert.Equal(1, first.RefCount);
            }

            using var replacement = new TerrainTextureResolver12(gpu, recorder, heap, queue, landscapeTextures,
                textureSets, [], BethesdaGame.FalloutNewVegas, plan);
            var resolved = replacement.EngineDefault;
            Assert.NotSame(first, resolved);
            Assert.Same(resolved, replacement.EngineDefault);
            Assert.Equal(1, resolved.RefCount);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>One RGBA8 texel with explicit byte-order masks.</summary>
    private static byte[] OneTexelDds()
    {
        var bytes = new byte[132];
        "DDS "u8.CopyTo(bytes);
        Word(4, 124); Word(8, 0x100F); Word(12, 1); Word(16, 1); Word(20, 4); Word(28, 1);
        Word(76, 32); Word(80, 0x41); Word(88, 32);
        Word(92, 0x000000FF); Word(96, 0x0000FF00); Word(100, 0x00FF0000); Word(104, 0xFF000000);
        Word(108, 0x1000);
        bytes[128] = 120; bytes[129] = 96; bytes[130] = 72; bytes[131] = 255;
        return bytes;

        void Word(int offset, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset, 4), value);
    }
}
