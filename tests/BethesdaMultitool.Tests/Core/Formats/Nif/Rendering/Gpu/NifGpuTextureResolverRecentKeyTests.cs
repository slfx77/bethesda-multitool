using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using BethesdaMultitool.Core.Orchestration;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>
///     <see cref="NifGpuTextureResolver.GetCacheKey" /> with <see cref="AssetProbeFreshness.Recent" />, which the GPU
///     texture cache asks for on every acquisition, builds the same key as the default Current probes while nothing
///     changes on disk: for every path shape the key covers, before the texture loads, after it, and on a repeat.
/// </summary>
public sealed class NifGpuTextureResolverRecentKeyTests
{
    private static readonly string[] ArchivedPaths =
        ["textures\\clutter\\cup.dds", "textures\\clutter\\cup_n.dds", "textures\\clutter\\cup_s.ddx"];

    [Theory]
    [InlineData("textures\\clutter\\cup.dds")]
    [InlineData("textures\\clutter\\cup_n.dds")]
    [InlineData("textures\\clutter\\cup.tga")]
    [InlineData("textures/Clutter/Cup.dds|leafmips")]
    public void RecentKeyMatchesCurrentKeyWhileNothingChanges(string request)
    {
        var root = Directory.CreateTempSubdirectory("bmt-recent-texture-key-").FullName;
        try
        {
            var archive = Path.Combine(root, "textures.bsa");
            using (var writer = BsaWriter.CreateWithAutoFlags(ArchivedPaths, compressFiles: false))
            {
                foreach (var path in ArchivedPaths)
                {
                    writer.AddFile(path, OneTexelDds());
                }

                writer.Write(archive, TestContext.Current.CancellationToken);
            }

            // A loose .ddx sibling, which every .dds key also covers.
            var sibling = Path.Combine(root, "textures", "clutter", "cup.ddx");
            Directory.CreateDirectory(Path.GetDirectoryName(sibling)!);
            File.WriteAllBytes(sibling, OneTexelDds());
            using var resolver = new NifGpuTextureResolver(new AssetSourcePlan([
                new(root, AssetMountKind.LooseDirectory, "explicit-loose"),
                new(archive, AssetMountKind.Archive, "explicit")
            ]));

            Assert.Equal(resolver.GetCacheKey(request), resolver.GetCacheKey(request, AssetProbeFreshness.Recent));
            Assert.NotNull(resolver.GetTexture(request));
            Assert.Equal(resolver.GetCacheKey(request), resolver.GetCacheKey(request, AssetProbeFreshness.Recent));
            Assert.Equal(resolver.GetCacheKey(request), resolver.GetCacheKey(request, AssetProbeFreshness.Recent));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>A warm decode contributes its original read hash to both the current capture and its enclosing scope.</summary>
    [Fact]
    public void WarmDecodeReplaysItsReadIntoNestedCaptures()
    {
        var root = Directory.CreateTempSubdirectory("bmt-native-tile-replay-").FullName;
        try
        {
            var bytes = OneTexelDds();
            Directory.CreateDirectory(Path.Combine(root, "textures"));
            File.WriteAllBytes(Path.Combine(root, "textures", "cup.dds"), bytes);
            using var resolver = new NifGpuTextureResolver(AssetSourcePlan.FromPaths([root]));
            // The first read discovers companion dependencies and changes the qualified key.
            Assert.NotNull(resolver.GetTexture("cup.dds"));
            Assert.NotNull(resolver.GetTexture("cup.dds"));
            var hits = resolver.CacheHits;
            using var outer = resolver.AssetSelection!.CaptureReads();
            using (var inner = resolver.AssetSelection.CaptureReads())
            {
                Assert.NotNull(resolver.GetTexture("cup.dds"));
                Assert.Contains(inner.Receipts, receipt => receipt.PayloadSha256 ==
                    Convert.ToHexStringLower(SHA256.HashData(bytes)));
            }
            Assert.True(resolver.CacheHits > hits);
            Assert.Contains(outer.Receipts, receipt => receipt.PayloadSha256 ==
                Convert.ToHexStringLower(SHA256.HashData(bytes)));
            Assert.True(resolver.HasCompleteReadReceipts);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>The real resolve queue carries nested captures onto its pool workers and retains clean missing lookups.</summary>
    [Fact]
    public void AsyncResolveWorkersReturnCompleteReadAndMissReceipts()
    {
        var root = Directory.CreateTempSubdirectory("bmt-native-tile-async-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "textures"));
            File.WriteAllBytes(Path.Combine(root, "textures", "cup.dds"), OneTexelDds());
            using var resolver = new NifGpuTextureResolver(AssetSourcePlan.FromPaths([root]));
            using var capture = resolver.AssetSelection!.CaptureReads();
            var queue = new BoundedResolveQueue<string, GpuTexturePayload>(
                "NativeTileReceiptTest", 2, resolver.GetTexture);
            Assert.True(queue.Enqueue("cup.dds"));
            Assert.True(queue.Enqueue("missing.dds"));
            queue.Pump();
            Assert.True(queue.WaitForDrain(TimeSpan.FromSeconds(30)));

            var results = new Dictionary<string, GpuTexturePayload?>();
            while (queue.TryDequeueCompleted(out var key, out var payload))
            {
                results.Add(key, payload);
            }
            Assert.NotNull(results["cup.dds"]);
            Assert.Null(results["missing.dds"]);
            Assert.True(resolver.HasCompleteReadReceipts);
            var dependencies = ActorTileDependencySet.TryCreate([], capture.Receipts, [], out var refusal);
            Assert.Equal(ActorTileRefusal.None, refusal);
            Assert.Contains(dependencies!.Items, item => item.Outcome == ActorTileDependencyOutcome.Read);
            Assert.Contains(dependencies.Items, item => item.RequestedPath == @"textures\missing.dds" &&
                item.Outcome == ActorTileDependencyOutcome.Missing);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>Generated scene textures need no additional source read; a failed generated decode cannot persist fallback pixels.</summary>
    [Fact]
    public void GeneratedTextureFailureMakesTheCaptureIncomplete()
    {
        using var resolver = new NifGpuTextureResolver(new AssetSourcePlan([]),
            new Dictionary<string, DecodedTexture>
            {
                [@"textures\generated.dds"] = DecodedTexture.FromBaseLevel([1, 2, 3, 255], 1, 1),
                [@"textures\broken.dds"] = new() { MipLevels = [] }
            });
        using var capture = resolver.AssetSelection!.CaptureReads();
        Assert.NotNull(resolver.GetTexture("generated.dds"));
        Assert.True(resolver.HasCompleteReadReceipts);
        Assert.Empty(capture.Receipts);
        Assert.ThrowsAny<Exception>(() => resolver.GetTexture("broken.dds"));
        Assert.False(resolver.HasCompleteReadReceipts);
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
        bytes[128] = 24; bytes[129] = 48; bytes[130] = 72; bytes[131] = 255;
        return bytes;

        void Word(int offset, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset, 4), value);
    }
}
