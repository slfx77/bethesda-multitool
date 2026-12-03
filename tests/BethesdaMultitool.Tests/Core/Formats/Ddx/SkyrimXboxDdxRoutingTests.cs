// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using BethesdaMultitool.Core.Carving;
using BethesdaMultitool.Core.Formats.Ddx;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Ddx;

public sealed class SkyrimXboxDdxRoutingTests
{
    [Theory]
    [InlineData(false, 32, 6, 1)]
    [InlineData(true, 512, 10, 3)]
    public void CarveUsesTheEmbeddedStreamBoundaries(bool expanded, int edge, int levels, int streams)
    {
        var source = expanded ? SyntheticSkyrimDdx.Expanded() : SyntheticSkyrimDdx.Compact();
        byte[] heap = [0x11, 0x22, .. source, .. "DDS "u8, .. source];
        var format = new DdxFormat();
        var hit = format.Parse(heap, 2);
        Assert.NotNull(hit);
        Assert.Equal(source.Length, hit.EstimatedSize);
        Assert.Equal(0x4C, hit.Metadata["dataOffset"]);
        Assert.Equal(edge, hit.Metadata["width"]);
        Assert.Equal(edge, hit.Metadata["height"]);
        Assert.Equal(levels, hit.Metadata["mipCount"]);
        Assert.Equal(streams, hit.Metadata["lzxStreamCount"]);
        Assert.Equal(true, hit.Metadata["isTiled"]);
        Assert.DoesNotContain("boundaryFallback", hit.Metadata.Keys);
        Assert.NotNull(format.AssessGaps(source, [new CarveHole(0x48, 1)], hit.Metadata));
        Assert.Null(format.Parse(source.AsSpan(0, source.Length - 1)));
        Assert.False(new DdxConverter().ConvertFromMemoryWithResult(heap[2..]).Success);
    }

    [Theory]
    [InlineData(false, 32)]
    [InlineData(true, 512)]
    public async Task MemoryDiskAndArchiveExtractionUseTheSameOriginalMipChain(bool expanded, int edge)
    {
        var token = TestContext.Current.CancellationToken;
        var source = expanded ? SyntheticSkyrimDdx.Expanded() : SyntheticSkyrimDdx.Compact();
        var converter = new DdxConverter();
        var dds = Assert.IsType<byte[]>((await converter.ConvertFromMemoryWithResultAsync(source)).OutputData);
        Assert.Equal(edge, BinaryPrimitives.ReadInt32LittleEndian(dds.AsSpan(16)));
        var root = Directory.CreateTempSubdirectory("bmt-skyrim-ddx-routes-");
        try
        {
            var input = Path.Combine(root.FullName, "test_n.ddx");
            var direct = Path.Combine(root.FullName, "direct.dds");
            await File.WriteAllBytesAsync(input, source, token);
            Assert.True(converter.ConvertFile(input, direct));
            Assert.Equal(dds, await File.ReadAllBytesAsync(direct, token));
            var batch = await DdxBatchHelper.ConvertExtractedAsync([input], true, cancellationToken: token);
            Assert.Equal(1, batch.Converted);
            Assert.Equal(dds, await File.ReadAllBytesAsync(Path.ChangeExtension(input, ".dds"), token));
        }
        finally
        {
            root.Delete(true);
        }
    }
}
