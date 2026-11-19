using System.Buffers.Binary;
using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>Owned DDS storage must remove mip copies without changing native upload or persistent bytes.</summary>
public sealed class DdsGpuTexturePayloadOwnershipTests
{
    [Theory]
    [InlineData(71u, 8)]
    [InlineData(74u, 16)]
    [InlineData(77u, 16)]
    [InlineData(80u, 8)]
    [InlineData(81u, 8)]
    [InlineData(83u, 16)]
    [InlineData(84u, 16)]
    [InlineData(98u, 16)]
    public void OwnedOddSizedCubeRetainsExactFaceMajorSlicesAndUploadRowPitch(uint format, int blockBytes)
    {
        var data = Dds(7, 5, 3, blockBytes, format, faces: 6);
        var payload = Assert.IsType<GpuTexturePayload>(DdsGpuTexturePayloadParser.ParseOwned(data));
        Assert.True(payload.IsCubemap);
        Assert.Equal(18, payload.MipLevels.Count);
        Assert.Equal(data.Length - 148, payload.ByteSize);
        Assert.Equal(data.Length, payload.RetainedByteSize);
        var offset = 148;
        for (var i = 0; i < payload.MipLevels.Count; i++)
        {
            var mip = payload.MipLevels[i];
            var width = Math.Max(1, 7 >> (i % 3));
            var height = Math.Max(1, 5 >> (i % 3));
            var pitch = ((width + 3) / 4) * blockBytes;
            var rows = (height + 3) / 4;
            Assert.Equal((width, height), (mip.Width, mip.Height));
            Assert.Equal((uint)pitch, GpuTextureFormatHelpers12.GetSourceRowPitch(payload, mip));
            Assert.Equal((uint)rows, GpuTextureFormatHelpers12.GetSourceRowCount(payload, mip));
            Assert.True(MemoryMarshal.TryGetArray(mip.Bytes, out var storage));
            Assert.Same(data, storage.Array);
            Assert.Equal(offset, storage.Offset);
            Assert.Equal(pitch * rows, storage.Count);
            Assert.All(mip.Bytes.ToArray(), value => Assert.Equal((byte)(i + 1), value));
            offset += storage.Count;
        }
        Assert.Equal(data.Length, offset);
    }

    [Fact]
    public void BorrowedInputStillCopiesAndSurvivesCallerMutation()
    {
        var data = Dds(8, 8, 4);
        var payload = Assert.IsType<GpuTexturePayload>(DdsGpuTexturePayloadParser.Parse(data));
        data.AsSpan().Fill(0);
        for (var i = 0; i < payload.MipLevels.Count; i++)
        {
            Assert.All(payload.MipLevels[i].Bytes.ToArray(), value => Assert.Equal((byte)(i + 1), value));
            Assert.NotSame(data, payload.MipLevels[i].StorageIdentity);
        }
        Assert.Equal(payload.ByteSize, payload.RetainedByteSize);
    }

    [Fact]
    public void OwnedParsingAllocatesMetadataInsteadOfAnotherCompleteTexture()
    {
        var data = Dds(2048, 2048, 12);
        _ = DdsGpuTexturePayloadParser.ParseOwned(data);
        _ = DdsGpuTexturePayloadParser.Parse(data);
        var beforeOwned = GC.GetAllocatedBytesForCurrentThread();
        var owned = DdsGpuTexturePayloadParser.ParseOwned(data);
        var ownedBytes = GC.GetAllocatedBytesForCurrentThread() - beforeOwned;
        var beforeCopied = GC.GetAllocatedBytesForCurrentThread();
        var copied = DdsGpuTexturePayloadParser.Parse(data);
        var copiedBytes = GC.GetAllocatedBytesForCurrentThread() - beforeCopied;
        Assert.NotNull(owned);
        Assert.NotNull(copied);
        Assert.True(ownedBytes < 16 * 1024, $"Owned parse allocated {ownedBytes} bytes.");
        Assert.True(copiedBytes >= owned.ByteSize);
        Assert.Equal(copied.ByteSize, owned.ByteSize);
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"DDS {owned.ByteSize} mip bytes: owned parse {ownedBytes} allocated bytes; copied parse {copiedBytes}.");
    }

    [Fact]
    public void LargeUnusedTailIsCompactedRatherThanRetainingItsParent()
    {
        var data = Dds(4, 4, 1);
        Array.Resize(ref data, data.Length + 1024 * 1024);
        var payload = Assert.IsType<GpuTexturePayload>(DdsGpuTexturePayloadParser.ParseOwned(data));
        var mip = Assert.Single(payload.MipLevels);
        Assert.NotSame(data, mip.StorageIdentity);
        Assert.Equal(8, payload.ByteSize);
        Assert.Equal(8, payload.RetainedByteSize);
        Assert.All(mip.Bytes.ToArray(), value => Assert.Equal((byte)1, value));
    }

    [Fact]
    public void MipSubsetCannotUnderstateTheBackingArrayItRetains()
    {
        var data = Dds(64, 64, 7);
        var original = Assert.IsType<GpuTexturePayload>(DdsGpuTexturePayloadParser.ParseOwned(data));
        var tail = original with { Width = 1, Height = 1, MipLevels = [original.MipLevels[^1]] };
        Assert.Equal(8, tail.ByteSize);
        Assert.Equal(data.Length, tail.RetainedByteSize);
        // Consumers that discard top mips must detach the selected bytes before caching them.
        var detached = tail with { MipLevels = [new GpuTextureMipPayload(1, 1, tail.MipLevels[0].Bytes.ToArray())] };
        Assert.Equal(8, detached.RetainedByteSize);
    }

    [Fact]
    public void Truncated2DStillKeepsCompleteMipsButCubemapRemainsRejected()
    {
        var texture = Dds(8, 8, 4);
        Array.Resize(ref texture, 148 + 32 + 7); // Entire 8x8 BC1 mip, incomplete 4x4 mip.
        var partial = Assert.IsType<GpuTexturePayload>(DdsGpuTexturePayloadParser.ParseOwned(texture));
        Assert.Equal(32, Assert.Single(partial.MipLevels).Bytes.Length);
        Assert.Equal(texture.Length, partial.RetainedByteSize);
        var cube = Dds(8, 8, 4, faces: 6);
        Array.Resize(ref cube, cube.Length - 1);
        Assert.Null(DdsGpuTexturePayloadParser.ParseOwned(cube));
        Assert.Null(DdsGpuTexturePayloadParser.ParseOwned(texture[..148]));
    }

    [Theory]
    [InlineData(33u)]
    [InlineData(0x7fffffffu)]
    [InlineData(0xffffffffu)]
    public void UntrustedMipCountCannotSizeAnAllocation(uint count)
    {
        var data = Dds(4, 4, 1);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(28), count);
        Assert.Null(DdsGpuTexturePayloadParser.ParseOwned(data));
        Assert.Null(DdsGpuTexturePayloadParser.Parse(data));
    }

    [Fact]
    public void SharedSlicesSerializeExactlyLikeCopiedMipsAndSurviveCacheRead()
    {
        var root = Directory.CreateTempSubdirectory("bmt-owned-dds-");
        try
        {
            var data = Dds(7, 5, 3, faces: 6);
            var copied = Assert.IsType<GpuTexturePayload>(DdsGpuTexturePayloadParser.Parse(data));
            var owned = Assert.IsType<GpuTexturePayload>(DdsGpuTexturePayloadParser.ParseOwned(data));
            var cache = new ReferenceDecodedTextureDiskCache12(root.FullName);
            const string key = "owned-dds|same-texture";
            cache.Store(key, copied with { StoredSrgb = true });
            var file = Assert.Single(Directory.GetFiles(root.FullName, "*.fdtc", SearchOption.AllDirectories));
            var copiedSerialization = File.ReadAllBytes(file);
            cache.Store(key, owned with { StoredSrgb = true });
            Assert.Equal(copiedSerialization, File.ReadAllBytes(file));
            Assert.True(cache.TryLoad(key, out var restored, out var negative));
            Assert.False(negative);
            Assert.NotNull(restored);
            Assert.True(restored.StoredSrgb);
            Assert.Equal(owned.MipCount, restored.MipCount);
            Assert.Equal(owned.ArraySize, restored.ArraySize);
            for (var i = 0; i < owned.MipLevels.Count; i++)
            {
                Assert.Equal(owned.MipLevels[i].Bytes.ToArray(), restored.MipLevels[i].Bytes.ToArray());
            }
            Assert.Equal(restored.ByteSize, restored.RetainedByteSize);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private static byte[] Dds(int width, int height, int mipCount, int blockBytes = 8, uint format = 71, int faces = 1)
    {
        var faceBytes = 0;
        for (var mip = 0; mip < mipCount; mip++)
        {
            faceBytes += ((Math.Max(1, width >> mip) + 3) / 4) *
                         ((Math.Max(1, height >> mip) + 3) / 4) * blockBytes;
        }
        var data = new byte[148 + faceBytes * faces];
        "DDS "u8.CopyTo(data);
        Write(data, 4, 124);
        Write(data, 12, (uint)height);
        Write(data, 16, (uint)width);
        Write(data, 28, (uint)mipCount);
        Write(data, 76, 32);
        Write(data, 80, 4);
        "DX10"u8.CopyTo(data.AsSpan(84));
        Write(data, 128, format);
        Write(data, 132, 3);
        Write(data, 136, faces == 6 ? 4u : 0u);
        Write(data, 140, 1);
        var offset = 148;
        for (var face = 0; face < faces; face++)
        {
            for (var mip = 0; mip < mipCount; mip++)
            {
                var size = ((Math.Max(1, width >> mip) + 3) / 4) *
                           ((Math.Max(1, height >> mip) + 3) / 4) * blockBytes;
                data.AsSpan(offset, size).Fill((byte)(face * mipCount + mip + 1));
                offset += size;
            }
        }
        return data;
    }

    private static void Write(byte[] data, int offset, uint value) =>
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset), value);
}
