using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>
///     The persistent decoded-texture cache carries <see cref="GpuTexturePayload.StoredSrgb" /> as an optional
///     trailing byte (SF-LAYERS Part B, test 45): both values round-trip with the payload unchanged; an entry without
///     the byte (as every entry written before it) loads as false; a byte other than 0 or 1 is a miss. No decoder
///     version is pinned.
/// </summary>
public sealed class ReferenceDecodedTextureDiskCache12Tests
{
    private const string SrgbKey = "test-source-set|textures\\sf\\albedo_color.dds";
    private const string UnormKey = "test-source-set|textures\\sf\\albedo_mask.dds";

    /// <summary>
    ///     True under one key and false under another; each loads back with its own flag and the payload's format,
    ///     sizes and level bytes unchanged. Near misses: a writer that drops the byte (true reads back false), a reader
    ///     that ignores it (true reads back false).
    /// </summary>
    [Fact]
    public void StoredSrgb_SurvivesThePersistentCache()
    {
        var root = Directory.CreateTempSubdirectory("bmt-texture-cache-srgb-").FullName;
        try
        {
            var cache = new ReferenceDecodedTextureDiskCache12(root);
            cache.Store(SrgbKey, TwoLevelBc1Payload() with { StoredSrgb = true });
            cache.Store(UnormKey, TwoLevelBc1Payload());

            Assert.Equal(2, Directory.EnumerateFiles(root, "*.fdtc", SearchOption.AllDirectories).Count());

            Assert.True(cache.TryLoad(SrgbKey, out var srgb, out var srgbNegative));
            Assert.False(srgbNegative);
            AssertSamePixels(srgb);
            Assert.True(srgb!.StoredSrgb);

            Assert.True(cache.TryLoad(UnormKey, out var unorm, out var unormNegative));
            Assert.False(unormNegative);
            AssertSamePixels(unorm);
            Assert.False(unorm!.StoredSrgb);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    ///     The flag is the file's last byte. Cut off, the entry loads as a hit with <c>StoredSrgb</c> false (an entry
    ///     written before the byte existed); rewritten as 2, it is a miss and the file is deleted. Near misses: a
    ///     reader that requires the byte makes the cut file a miss; a reader that takes any nonzero byte as true loads
    ///     the 2.
    /// </summary>
    [Fact]
    public void StoredSrgb_IsAnOptionalTrailingByte()
    {
        var root = Directory.CreateTempSubdirectory("bmt-texture-cache-srgb-byte-").FullName;
        try
        {
            var cache = new ReferenceDecodedTextureDiskCache12(root);
            cache.Store(SrgbKey, TwoLevelBc1Payload() with { StoredSrgb = true });
            var file = Assert.Single(Directory.EnumerateFiles(root, "*.fdtc", SearchOption.AllDirectories));
            var stored = File.ReadAllBytes(file);
            Assert.Equal((byte)1, stored[^1]);

            // An entry without the byte: the levels end the file.
            File.WriteAllBytes(file, stored[..^1]);
            Assert.True(cache.TryLoad(SrgbKey, out var cut, out var cutNegative));
            Assert.False(cutNegative);
            AssertSamePixels(cut);
            Assert.False(cut!.StoredSrgb);
            Assert.True(File.Exists(file));

            // A flag byte that is neither 0 nor 1: corruption, a miss that deletes the file.
            var corrupt = (byte[])stored.Clone();
            corrupt[^1] = 2;
            File.WriteAllBytes(file, corrupt);
            Assert.False(cache.TryLoad(SrgbKey, out var missed, out var missedNegative));
            Assert.Null(missed);
            Assert.False(missedNegative);
            Assert.False(File.Exists(file));

            // The writer puts 0 there for false (the last level byte is 0xEF), so a false entry is not one that merely
            // lacks the byte. Near miss: a writer that appends the byte only when it is true.
            cache.Store(UnormKey, TwoLevelBc1Payload());
            var unormFile = Assert.Single(Directory.EnumerateFiles(root, "*.fdtc", SearchOption.AllDirectories));
            Assert.Equal((byte)0, File.ReadAllBytes(unormFile)[^1]);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>A 4 x 4 BC1 payload with two levels (4 x 4 and 2 x 2, eight bytes each), StoredSrgb false.</summary>
    private static GpuTexturePayload TwoLevelBc1Payload()
    {
        return new GpuTexturePayload(
            GpuTexturePayloadFormat.BC1,
            4,
            4,
            [
                new GpuTextureMipPayload(4, 4, [0x10, 0x32, 0x54, 0x76, 0x98, 0xBA, 0xDC, 0xFE]),
                new GpuTextureMipPayload(2, 2, [0x01, 0x23, 0x45, 0x67, 0x89, 0xAB, 0xCD, 0xEF])
            ]);
    }

    private static void AssertSamePixels(GpuTexturePayload? actual)
    {
        var expected = TwoLevelBc1Payload();
        Assert.NotNull(actual);
        Assert.Equal(expected.Format, actual.Format);
        Assert.Equal(expected.Width, actual.Width);
        Assert.Equal(expected.Height, actual.Height);
        Assert.Equal(expected.ArraySize, actual.ArraySize);
        Assert.Equal(expected.MipLevels.Count, actual.MipLevels.Count);
        for (var i = 0; i < expected.MipLevels.Count; i++)
        {
            Assert.Equal(expected.MipLevels[i].Width, actual.MipLevels[i].Width);
            Assert.Equal(expected.MipLevels[i].Height, actual.MipLevels[i].Height);
            Assert.Equal(expected.MipLevels[i].Bytes.ToArray(), actual.MipLevels[i].Bytes.ToArray());
        }
    }
}
