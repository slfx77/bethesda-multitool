using System.Buffers.Binary;
using System.Diagnostics;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Tests.Helpers;
using Vortice.Direct3D12;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>
///     The GPU texture cache rebuilds its admission key on every acquisition and asks for
///     <see cref="AssetProbeFreshness.Recent" /> probes. Inside one revalidation epoch a key sibling that appears on disk
///     therefore does not split the entry, while the resolver's default Current key sees it at once.
/// </summary>
[Trait("Category", GpuTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class GpuTextureCacheRecentKeyIntegrationTests
{
    private const string TexturePath = "textures\\fixture.dds";
    private static readonly string[] ArchivedPaths = [TexturePath];

    /// <summary>
    ///     The .ddx sibling is part of every .dds key and is never read while the .dds decodes, so the background
    ///     resolve cannot refresh it. A run slower than half an epoch cannot show the reuse and is skipped.
    /// </summary>
    [Fact]
    public void AcquisitionKeepsItsEntryInsideOneEpochWhileTheCurrentKeyMoves()
    {
        GpuTestGuard.SkipUnlessEnabled();
        var root = Directory.CreateTempSubdirectory("bmt-recent-gpu-key-").FullName;
        try
        {
            var archive = Path.Combine(root, "textures.bsa");
            using (var writer = BsaWriter.CreateWithAutoFlags(ArchivedPaths, compressFiles: false))
            {
                writer.AddFile(TexturePath, OneTexelDds());
                writer.Write(archive, TestContext.Current.CancellationToken);
            }

            // The loose folder exists from the start, so the only change between the acquisitions is the sibling file.
            var sibling = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "textures")).FullName, "fixture.ddx");

            using var gpu = GpuDevice12.Create(adapterPolicy: GpuAdapterPolicy.WarpOnly);
            Assert.NotNull(gpu);
            using var heap = new GpuDescriptorHeapAllocator12(
                gpu, DescriptorHeapType.ConstantBufferViewShaderResourceViewUnorderedAccessView, 16, 2, 8);
            using var queue = new GpuDeletionQueue12(2);
            using var recorder = new GpuCommandRecorder12(gpu);
            var started = Stopwatch.GetTimestamp();
            using var resolver = new NifGpuTextureResolver(new AssetSourcePlan([
                new(root, AssetMountKind.LooseDirectory, "explicit-loose"),
                new(archive, AssetMountKind.Archive, "explicit")
            ]));
            using var cache = new GpuTextureCache12(gpu, recorder, heap, resolver, queue);

            var first = cache.GetOrUpload(TexturePath);
            Assert.Equal(resolver.GetCacheKey(TexturePath), first.CacheKey);
            File.WriteAllBytes(sibling, OneTexelDds());
            var second = cache.GetOrUpload(TexturePath);
            var current = resolver.GetCacheKey(TexturePath);
            Assert.SkipWhen(Stopwatch.GetElapsedTime(started) >= AssetSelectionSession.RevalidationEpochLength / 2,
                "This run took longer than half a revalidation epoch, so reuse inside one epoch cannot be observed.");

            Assert.Same(first, second);
            Assert.Equal(2, first.RefCount);
            Assert.NotEqual(first.CacheKey, current);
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
        bytes[128] = 96; bytes[129] = 120; bytes[130] = 144; bytes[131] = 255;
        return bytes;

        void Word(int offset, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset, 4), value);
    }
}
