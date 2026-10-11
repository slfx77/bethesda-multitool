using System.Buffers.Binary;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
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
