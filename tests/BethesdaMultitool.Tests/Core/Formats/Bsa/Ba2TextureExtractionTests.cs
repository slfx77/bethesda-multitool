using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using BethesdaMultitool.Core.Formats.Bsa.Ba2;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Bsa;

/// <summary>Exercises final DDS assembly with independent, noncontiguous stored and compressed mip chunks.</summary>
public sealed class Ba2TextureExtractionTests
{
    [Theory]
    [InlineData("zlib")]
    [InlineData("deflate")]
    [InlineData("lz4")]
    public void MixedChunksKeepRecordOrderAndExactPayloadAtNonzeroOffsets(string codec)
    {
        var chunks = new[] { Pattern(65536, 1), Pattern(16384, 2), Pattern(4096, 3), Pattern(1024, 4) };
        var stored = new[] { chunks[0], Compress(chunks[1], codec), chunks[2], Compress(chunks[3], codec) };
        var path = WriteArchive(codec, chunks, stored, [false, true, false, true]);
        try
        {
            using var extractor = new Ba2Extractor(path);
            var entry = Assert.Single(extractor.Archive.Files);
            var actual = extractor.ExtractFile(entry);
            AssertDds(chunks, actual);

            // Returned bytes must stay independently owned after packed scratch is reused.
            var second = extractor.ExtractFile(entry);
            Assert.NotSame(actual, second);
            Assert.Equal(actual, second);
            actual[^1] ^= 0xFF;
            AssertDds(chunks, second);
            AssertDds(chunks, extractor.ExtractFile(entry));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("zlib")]
    [InlineData("lz4")]
    public async Task ConcurrentExtractionsDoNotShareReturnedOrScratchBytes(string codec)
    {
        var chunks = new[] { Pattern(65536, 7), Pattern(16384, 8) };
        var stored = chunks.Select(chunk => Compress(chunk, codec)).ToArray();
        var path = WriteArchive(codec, chunks, stored, [true, true]);
        try
        {
            using var extractor = new Ba2Extractor(path);
            var entry = Assert.Single(extractor.Archive.Files);
            var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ =>
                Task.Run(() => extractor.ExtractFile(entry), TestContext.Current.CancellationToken)));
            Assert.All(results, result => AssertDds(chunks, result));
            for (var index = 1; index < results.Length; index++)
            {
                Assert.NotSame(results[0], results[index]);
            }
            results[0][148] ^= 0xFF;
            AssertDds(chunks, results[^1]);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Lz4MatchCannotUseTheDdsHeaderOrPrecedingChunkAsHistory()
    {
        var chunks = new[] { Pattern(65536, 9), Pattern(16384, 10) };
        // No literals, then an offset-1 match. Invalid at the start of an independent BA2 block.
        var path = WriteArchive("lz4", chunks, [chunks[0], [0, 1, 0]], [false, true]);
        try
        {
            using var extractor = new Ba2Extractor(path);
            var error = Assert.Throws<InvalidDataException>(() => extractor.ExtractFile(extractor.Archive.Files[0]));
            Assert.Contains("match offset out of range", error.Message, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("zlib")]
    [InlineData("deflate")]
    public void ShortDecodedChunkStillFailsInsteadOfReturningPartialDds(string codec)
    {
        var chunks = new[] { Pattern(65536, 11), Pattern(16384, 12) };
        var path = WriteArchive(codec, chunks, [chunks[0], Compress(chunks[1][..32], codec)], [false, true]);
        try
        {
            using var extractor = new Ba2Extractor(path);
            var error = Record.Exception(() => extractor.ExtractFile(extractor.Archive.Files[0]));
            Assert.NotNull(error);
            Assert.True(error is InvalidDataException or EndOfStreamException, error.ToString());
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void StoredChunksAllocateTheReturnedDdsWithoutAnotherPayloadCopy()
    {
        var chunks = new[] { Pattern(1024 * 1024, 13), Pattern(256 * 1024, 14) };
        var path = WriteArchive("zlib", chunks, chunks, [false, false], width: 1024);
        try
        {
            using var extractor = new Ba2Extractor(path);
            var entry = extractor.Archive.Files[0];
            _ = extractor.ExtractFile(entry); // Warm header/extraction code before the allocation observation.
            var before = GC.GetAllocatedBytesForCurrentThread();
            var result = extractor.ExtractFile(entry);
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            AssertDds(chunks, result);
            Assert.InRange(allocated, result.Length, (long)result.Length + 128 * 1024);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static void AssertDds(byte[][] chunks, byte[] actual)
    {
        Assert.Equal(148 + chunks.Sum(static chunk => chunk.Length), actual.Length);
        Assert.True(actual.AsSpan(0, 4).SequenceEqual("DDS "u8));
        Assert.Equal(98u, BinaryPrimitives.ReadUInt32LittleEndian(actual.AsSpan(128, 4)));
        var offset = 148;
        foreach (var chunk in chunks)
        {
            Assert.True(actual.AsSpan(offset, chunk.Length).SequenceEqual(chunk));
            offset += chunk.Length;
        }
    }

    private static byte[] Pattern(int length, int seed)
    {
        var result = new byte[length];
        for (var index = 0; index < length; index++)
        {
            result[index] = (byte)((index * 17) ^ (index >> 3) ^ seed);
        }
        return result;
    }

    private static byte[] Compress(byte[] input, string codec)
    {
        using var output = new MemoryStream();
        if (codec == "lz4")
        {
            // A documented raw-LZ4 literal sequence, with no dependency on the production decoder.
            output.WriteByte((byte)(Math.Min(15, input.Length) << 4));
            if (input.Length >= 15)
            {
                var remaining = input.Length - 15;
                while (remaining >= 255)
                {
                    output.WriteByte(255);
                    remaining -= 255;
                }
                output.WriteByte((byte)remaining);
            }
            output.Write(input);
        }
        else
        {
            using Stream compressor = codec == "deflate"
                ? new DeflateStream(output, CompressionLevel.Fastest, true)
                : new ZLibStream(output, CompressionLevel.Fastest, true);
            compressor.Write(input);
        }
        return output.ToArray();
    }

    private static string WriteArchive(string codec, byte[][] chunks, byte[][] stored, bool[] compressed,
        ushort width = 256)
    {
        var version = codec == "lz4" ? 3u : 1u;
        var archiveHeaderSize = version == 3 ? 36 : 24;
        var offsets = new ulong[chunks.Length];
        var end = archiveHeaderSize + 24 + chunks.Length * 24;
        // Reverse physical order and leave gaps: logical mip order comes only from the chunk table.
        for (var index = chunks.Length - 1; index >= 0; index--)
        {
            end += 19;
            offsets[index] = (ulong)end;
            end += stored[index].Length;
        }
        using var stream = new MemoryStream(new byte[end], true);
        using (var writer = new BinaryWriter(stream, Encoding.ASCII, true))
        {
            writer.Write("BTDX"u8);
            writer.Write(version);
            writer.Write("DX10"u8);
            writer.Write(1u);
            writer.Write(0ul); // Name table is optional.
            if (version == 3)
            {
                writer.Write(1u);
                writer.Write(0u);
                writer.Write(3u); // Raw-LZ4 archive codec.
            }
            writer.Write(0x1111u);
            writer.Write("dds\0"u8);
            writer.Write(0x2222u);
            writer.Write((byte)0);
            writer.Write((byte)chunks.Length);
            writer.Write((ushort)24);
            writer.Write(width);
            writer.Write(width);
            writer.Write((byte)chunks.Length);
            writer.Write((byte)98); // BC7_UNORM: 148-byte DDS header.
            writer.Write((byte)0);
            writer.Write((byte)8);
            for (var index = 0; index < chunks.Length; index++)
            {
                writer.Write(offsets[index]);
                writer.Write(compressed[index] ? (uint)stored[index].Length : 0u);
                writer.Write((uint)chunks[index].Length);
                writer.Write((ushort)index);
                writer.Write((ushort)index);
                writer.Write(0xBAADF00Du);
            }
            for (var index = 0; index < chunks.Length; index++)
            {
                stream.Position = (long)offsets[index];
                writer.Write(stored[index]);
            }
        }
        var path = Path.Combine(Path.GetTempPath(), $"ba2-texture-{Guid.NewGuid():N}.ba2");
        File.WriteAllBytes(path, stream.ToArray());
        return path;
    }
}
