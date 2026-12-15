using System.Text;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>Reads of a texture level through the asset selection: which mips are read, and what the payload says.</summary>
public sealed class GpuTextureLevelReadTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void ALevelHoldsTheWholeTexturesSmallerMipsAndSaysSo(int level)
    {
        using var archive = new LevelTextureArchive(1024);
        using var resolver = archive.Resolver();

        var part = resolver.GetTextureLevel(LevelTextureArchive.TexturePath, level);
        var whole = resolver.GetTexture(LevelTextureArchive.TexturePath); // Never served from the level's read.

        Assert.NotNull(part);
        Assert.NotNull(whole);
        Assert.Equal((1024, 1024, 11, 0), (whole.Width, whole.Height, whole.MipCount, whole.OmittedMips));
        Assert.Null(whole.FileSize);
        Assert.Equal((1024 >> level, 1024 >> level, 11 - level, level),
            (part.Width, part.Height, part.MipCount, part.OmittedMips));
        Assert.Equal((1024, 1024), part.FileSize);
        Assert.Equal(whole.Format, part.Format);
        for (var mip = 0; mip < part.MipCount; mip++)
        {
            Assert.Equal(whole.MipLevels[mip + level].Bytes.ToArray(), part.MipLevels[mip].Bytes.ToArray());
        }

        var receipt = Assert.Single(part.AssetReadReceipts, static item => item.PayloadSha256 is not null);
        Assert.Equal(level, receipt.OmittedMips);
        Assert.Contains("omittedMips", AssetSelectionJson.Serialize(part.AssetReadReceipts),
            StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("omittedMips", AssetSelectionJson.Serialize(whole.AssetReadReceipts),
            StringComparison.OrdinalIgnoreCase);
        Assert.True(resolver.HasCompleteReadReceipts);
    }

    /// <summary>A texture too small to lose detail, and a file outside an archive, are read whole at every level.</summary>
    [Fact]
    public void ASmallTextureAndALooseFileAreReadWhole()
    {
        using var small = new LevelTextureArchive(256);
        using (var resolver = small.Resolver())
        {
            var payload = resolver.GetTextureLevel(LevelTextureArchive.TexturePath, 2);
            Assert.Equal((256, 9, 0), (payload!.Width, payload.MipCount, payload.OmittedMips));
        }

        using var large = new LevelTextureArchive(1024);
        using var loose = large.LooseResolver();
        var file = loose.GetTextureLevel(LevelTextureArchive.TexturePath, 2);
        Assert.Equal((1024, 11, 0), (file!.Width, file.MipCount, file.OmittedMips));
    }
}

/// <summary>
///     A Fallout 4 texture archive with one square BC7 texture, stored as the game stores a large one: a chunk for each
///     of the two largest mips and one for the rest.
/// </summary>
internal sealed class LevelTextureArchive : IDisposable
{
    internal const string TexturePath = "textures\\level.dds";
    private readonly string _root = Directory.CreateTempSubdirectory("bmt-texture-level-").FullName;

    internal LevelTextureArchive(int side)
    {
        var mips = new List<byte[]>();
        for (var size = side; size > 0; size /= 2)
        {
            var blocks = Math.Max(1, size / 4);
            mips.Add(Enumerable.Range(0, blocks * blocks * 16).Select(i => (byte)((i * 31) ^ mips.Count)).ToArray());
        }

        byte[][] chunks = [mips[0], mips[1], mips.Skip(2).SelectMany(static mip => mip).ToArray()];
        (int Start, int End)[] ranges = [(0, 0), (1, 1), (2, mips.Count - 1)];
        using var writer = new BinaryWriter(File.Create(ArchivePath), Encoding.ASCII);
        var dataStart = 24 + 24 + (24 * chunks.Length);
        writer.Write("BTDX"u8);
        writer.Write(1u);
        writer.Write("DX10"u8);
        writer.Write(1u);
        writer.Write((ulong)(dataStart + chunks.Sum(static chunk => chunk.Length)));
        writer.Write(0x1111u);
        writer.Write("dds\0"u8);
        writer.Write(0x2222u);
        writer.Write((byte)0);
        writer.Write((byte)chunks.Length);
        writer.Write((ushort)24);
        writer.Write((ushort)side);
        writer.Write((ushort)side);
        writer.Write((byte)mips.Count);
        writer.Write((byte)98); // BC7_UNORM
        writer.Write((byte)0);
        writer.Write((byte)8);
        var offset = dataStart;
        for (var i = 0; i < chunks.Length; i++)
        {
            writer.Write((ulong)offset);
            writer.Write(0u); // stored without compression
            writer.Write((uint)chunks[i].Length);
            writer.Write((ushort)ranges[i].Start);
            writer.Write((ushort)ranges[i].End);
            writer.Write(0xBAADF00Du);
            offset += chunks[i].Length;
        }

        foreach (var chunk in chunks)
        {
            writer.Write(chunk);
        }

        writer.Write((ushort)TexturePath.Length);
        writer.Write(Encoding.ASCII.GetBytes(TexturePath));
    }

    private string ArchivePath => Path.Combine(_root, "textures.ba2");

    internal NifGpuTextureResolver Resolver() => new(AssetSourcePlan.FromPaths([ArchivePath]));

    /// <summary>The same texture as a file in a data folder.</summary>
    internal NifGpuTextureResolver LooseResolver()
    {
        var folder = Path.Combine(_root, "loose");
        Directory.CreateDirectory(Path.Combine(folder, "textures"));
        using (var selection = new AssetSelectionSession(AssetSourcePlan.FromPaths([ArchivePath])))
        {
            File.WriteAllBytes(Path.Combine(folder, "textures", "level.dds"), selection.Read(TexturePath).Value!);
        }

        return new NifGpuTextureResolver(AssetSourcePlan.FromPaths([folder]));
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);
}
