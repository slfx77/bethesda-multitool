// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Ddx;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using DDXConv;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Ddx;

[Collection(SequentialIntegrationGroup.Name)]
public sealed class SkyrimXboxCompactDdxTests
{
    [Theory]
    [InlineData(32, 0x52, 6, "ac4e2cc7aae9b2141fff5c1a382765653fc53305aced8396ea8622e8829d0126")]
    [InlineData(32, 0x53, 6, "87f729bdf142bc40d93dd5517060d8ef72cb6df2b5de542c2ad4275ba7d24029")]
    [InlineData(64, 0x54, 7, "d45b5aa6e794e4b6571bfb47442b78335ac0382f698f2070b82553a770cd8f85")]
    public void CompleteCompactStreamYieldsTheOriginalBlockOrder(int edge, int format, int levels, string digest)
    {
        var bytes = Compact(edge, format);
        var diagnostics = new DecodeDiagnostics();
        var dds = DdxConverter.ConvertXbox(bytes, new ConversionOptions { Diagnostics = diagnostics });
        Assert.Equal(levels, BinaryPrimitives.ReadInt32LittleEndian(dds.AsSpan(28)));
        Assert.Equal(digest, Convert.ToHexStringLower(SHA256.HashData(dds.AsSpan(128))));
        Assert.Equal(DdxXdrRoute.EngineChain, diagnostics.ThreeXdrRoute);
        Assert.True(diagnostics.IsLossless);
        Assert.True(SkyrimXboxCompactDdx.TryReadLayout([.. bytes, 0xDE, 0xAD], out var layout));
        Assert.Equal((edge, edge, levels, format, bytes.Length, 1, bytes.Length - 0x4C),
            (layout.Width, layout.Height, layout.Levels, layout.FormatByte, layout.StoredLength,
                layout.StreamCount, layout.FirstCompressedBytes));
        Assert.Throws<InvalidDataException>(() => SkyrimXboxCompactDdx.Rebuild([.. bytes, 0xDE, 0xAD], null));
    }

    [Theory]
    [InlineData(0x3F)] // GPU footprint size
    [InlineData(0x43)] // Compressed span
    [InlineData(0x47)] // A second stream would be a different layout
    [InlineData(0x4B)] // A third stream
    [InlineData(0x4C)] // Terminal frame marker
    [InlineData(0x4E)] // Output byte count
    [InlineData(0x50)] // Packed byte count
    [InlineData(-1)]   // Five-byte XMem trailer
    public void InconsistentFramingCannotYieldAPartialTexture(int offset)
    {
        var bytes = Compact(32, 0x52);
        bytes[offset < 0 ? bytes.Length - 1 : offset] ^= 1;
        Assert.False(SkyrimXboxCompactDdx.TryReadLayout(bytes, out _));
        Assert.Throws<InvalidDataException>(() => SkyrimXboxCompactDdx.Rebuild(bytes, null));
    }

    [Fact]
    public void AnUnrecognizedGpuPitchCannotUseTheCompactScatter()
    {
        var bytes = Compact(32, 0x52);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(0x24), 0x82000002);
        Assert.False(SkyrimXboxCompactDdx.TryReadLayout(bytes, out _));
        Assert.Throws<NotSupportedException>(() => SkyrimXboxCompactDdx.Rebuild(bytes, null));
    }

    [Fact]
    public void AZeroByteCompressedBlockCannotClaimAnImage()
    {
        var bytes = Compact(32, 0x52)[..(0x4C + 10)];
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(0x40), 10);
        bytes.AsSpan(0x4F).Clear();
        Assert.False(SkyrimXboxCompactDdx.TryReadLayout(bytes, out _));
        Assert.Throws<InvalidDataException>(() => SkyrimXboxCompactDdx.Rebuild(bytes, null));
    }

    [Theory]
    [Trait("Category", TestCategories.BucketB)]
    [InlineData("textures/clutter/genericpotion01_em.ddx",
        "691c1686df7b8782f2dd5b5c983010369866f87c61f275dc5d5898bf892c458d")]
    [InlineData("textures/architecture/whiterun/naildecal.ddx",
        "3f2fdc96b3c46688101c8a9d2ace397977b085f4c5b943f62d552ca8c23f1145")]
    [InlineData("textures/effects/fxglowysparks.ddx",
        "4808070800d225b66890a7cba868125a6477525f4d020f71d8c106f1235ad055")]
    public void ArchivedOriginalMatchesIndependentlyReconstructedBcChain(string path, string digest)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        const string sample = "Builds/The Elder Scrolls V - Skyrim (2011-9-27, X360 - Final)/extracted/Data";
        var root = RealAssetPaths.SampleDirectory(sample);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage(sample));
        using var files = GameFileSystem.OpenDataFolder(root!);
        var bytes = Assert.IsType<byte[]>(files.TryReadAllBytes(path));
        var result = new DdxConverter().ConvertFromMemoryWithResult(bytes);
        Assert.True(result.Success, result.Notes);
        Assert.Equal(digest, Convert.ToHexStringLower(SHA256.HashData(result.OutputData!.AsSpan(128))));
    }

    private static byte[] Compact(int edge, int format)
    {
        var blockBytes = format == 0x52 ? 8 : 16;
        var payload = new byte[((edge == 64 ? 256 : 0) + 64 + 32) * blockBytes];
        for (var i = 0; i < payload.Length; i++)
        {
            payload[i] = (byte)((i / 8 * 5 + i) % 251);
        }

        var stream = SyntheticDdxPayload.FrameStream(payload);
        var advance = 32 * 32 * blockBytes;
        var total = (edge == 32 ? 2 : 3) * advance;
        var header = SyntheticDdxPayload.BuildHeader("3XDR", edge, edge, (byte)format, 5, (uint)total,
            (uint)stream.Length);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0x24), 0x81000002);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0x30), 0xD10);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0x34), edge == 32 ? 0x140u : 0x180u);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0x38), (uint)(advance | 0xA00));
        return [.. header, .. new byte[8], .. stream];
    }
}
