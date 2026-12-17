// Extraction follows the public BA2 format and fo76utils (extractBA2Texture / extractBlock in
// libfo76utils/src/ba2file.cpp). Decompression uses the framework's zlib and this repo's own
// LZ4 block decoder. Not derived from any copyleft source.

using System.Buffers;
using System.IO.Compression;
using System.IO.MemoryMappedFiles;
using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using BethesdaMultitool.Core.Orchestration;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Bsa.Ba2;

/// <summary>
///     Extracts files from BA2 (Fallout 4 / Fallout 76) archives. Thread-safe: a memory-mapped file
///     backs lock-free concurrent reads, mirroring <see cref="BsaExtractor" />. GNRL entries
///     decompress to their stored bytes; DX10 entries are prefixed with a synthesized DDS header
///     (<see cref="Ba2DdsHeaderWriter" />) and followed by their decompressed mip chunks to form a
///     standard .dds file.
/// </summary>
public sealed class Ba2Extractor : IDisposable
{
    // Four bounds the simultaneous extraction + file-write buffers for large DX10 entries.
    // Keep this aligned with BsaExtractionEngine's established archive-extraction fan-out.
    internal const int MaxConcurrentBulkExtractions = 4;
    private const int MaxPooledPackedBytes = 4 * 1024 * 1024;
    private static readonly ArrayPool<byte> PackedBuffers =
        ArrayPool<byte>.Create(MaxPooledPackedBytes, MaxConcurrentBulkExtractions);
    private readonly Ba2CompressionFormat _compression;

    private readonly MemoryMappedFile _mappedFile;
    private readonly uint _version;

    // ONE read-only view over the whole file, reused for every region read. Creating a view accessor is a
    // real MapViewOfFile (page-aligned, allocates a SafeHandle + view) — the old per-chunk accessor made a
    // DX10 texture pay N of those, which is why BA2 streamed much slower than BSA. A single read-only view
    // is safe for concurrent ReadArray from the resolve-queue workers (each reads into its own buffer at an
    // explicit absolute position; no shared mutable state).
    private readonly MemoryMappedViewAccessor _view;
    private bool _disposed;

    /// <summary>Open an extractor for a BA2 archive file.</summary>
    public Ba2Extractor(string filePath)
    {
        Archive = Ba2Parser.Parse(filePath);
        _compression = Archive.Header.CompressionFormat;
        _version = Archive.Header.Version;
        _mappedFile = MemoryMappedFile.CreateFromFile(filePath, FileMode.Open, null, 0, MemoryMappedFileAccess.Read);
        _view = _mappedFile.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
    }

    /// <summary>Open an extractor over an already-parsed archive backed by a <see cref="FileStream" />.</summary>
    public Ba2Extractor(Ba2Archive archive, FileStream stream)
    {
        Archive = archive;
        _compression = archive.Header.CompressionFormat;
        _version = archive.Header.Version;
        _mappedFile = MemoryMappedFile.CreateFromFile(
            stream, null, 0, MemoryMappedFileAccess.Read, HandleInheritability.None, false);
        _view = _mappedFile.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
    }

    /// <summary>The parsed archive.</summary>
    public Ba2Archive Archive { get; }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _view.Dispose();
        _mappedFile.Dispose();
        _disposed = true;
    }

    /// <summary>
    ///     Extract a single entry to a byte array. DX10 textures get a synthesized DDS header so the
    ///     result is a valid .dds. Thread-safe: each call reads absolute regions from the shared
    ///     read-only view into call-local buffers.
    /// </summary>
    public byte[] ExtractFile(Ba2FileRecord file)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        return file.Kind == Ba2HeaderType.Texture
            ? ExtractTexture(file)
            : ExtractGeneral(file);
    }

    /// <summary>
    ///     The first <paramref name="count" /> bytes of a general file stored unpacked (fewer when it is shorter), read
    ///     where they lie. Thread-safe as <see cref="ExtractFile" />.
    /// </summary>
    /// <exception cref="NotSupportedException">
    ///     The file is packed or a texture: its head cannot be read without the rest (the BSA prefix read refuses a
    ///     whole LZ4 frame the same way).
    /// </exception>
    internal byte[] ExtractPrefix(Ba2FileRecord file, int count)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (file.Kind == Ba2HeaderType.Texture || file.Compressed)
        {
            throw new NotSupportedException("Only a BA2 general file stored unpacked can be read in part.");
        }

        return ReadRegion((long)file.Offset, (int)Math.Min(count, file.RealSize));
    }

    private byte[] ExtractGeneral(Ba2FileRecord file)
    {
        if (!file.Compressed)
        {
            return ReadRegion((long)file.Offset, (int)file.RealSize);
        }

        var packed = ReadRegion((long)file.Offset, (int)file.PackedSize);
        return Decompress(packed, (int)file.RealSize);
    }

    private byte[] ExtractTexture(Ba2FileRecord file) => ExtractTexture(TextureOf(file));

    private static Ba2TextureInfo TextureOf(Ba2FileRecord file) => file.Texture
        ?? throw new InvalidDataException($"DX10 entry '{file.FullPath}' has no texture metadata.");

    /// <summary>
    ///     Extracts a DX10 texture as the .dds of its smaller mips, reading none of the chunks that hold only larger
    ///     ones. A chunk is read whole or not at all, so the result can start at a larger mip than asked for. Cube maps,
    ///     and entries whose chunks do not cover the mips in order, come whole.
    /// </summary>
    /// <param name="file">The texture's entry.</param>
    /// <param name="omission">Answers how many of the largest mips the caller does without.</param>
    /// <returns>The .dds, how many mips it leaves out and the texture's own size.</returns>
    internal TextureFileRead ExtractSmallerMips(Ba2FileRecord file, TextureMipOmission omission)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var tex = TextureOf(file);
        var first = FirstChunkToRead(tex, omission(tex.Width, tex.Height, tex.MipCount));
        if (first == 0)
        {
            return new TextureFileRead(ExtractTexture(tex));
        }

        int omitted = tex.Chunks[first].StartMip;
        var rest = tex with
        {
            Width = (ushort)Math.Max(1, tex.Width >> omitted),
            Height = (ushort)Math.Max(1, tex.Height >> omitted),
            MipCount = (byte)(tex.MipCount - omitted),
            ChunkCount = (byte)(tex.Chunks.Count - first),
            Chunks = tex.Chunks.GetRange(first, tex.Chunks.Count - first)
        };
        return new TextureFileRead(ExtractTexture(rest), omitted, tex.Width, tex.Height);
    }

    private static int FirstChunkToRead(Ba2TextureInfo tex, int mipsToOmit)
    {
        if (mipsToOmit <= 0 || tex.IsCubemap != 0)
        {
            return 0;
        }

        var first = 0;
        var nextMip = 0;
        for (var i = 0; i < tex.Chunks.Count; i++)
        {
            var chunk = tex.Chunks[i];
            if (chunk.StartMip != nextMip || chunk.EndMip < chunk.StartMip)
            {
                return 0;
            }

            if (chunk.StartMip <= mipsToOmit)
            {
                first = i;
            }

            nextMip = chunk.EndMip + 1;
        }

        return nextMip == tex.MipCount ? first : 0;
    }

    private byte[] ExtractTexture(Ba2TextureInfo tex)
    {
        var header = Ba2DdsHeaderWriter.BuildHeader(tex, _version);
        var surfaceBytes = tex.Chunks.Sum(c => c.FullSize);

        // Read/decode each mip chunk into its final range. Only packed input needs scratch storage;
        // no full decoded chunk is allocated and copied into this separately owned DDS result.
        var result = new byte[header.Length + (int)surfaceBytes];
        Buffer.BlockCopy(header, 0, result, 0, header.Length);
        var pos = header.Length;

        foreach (var chunk in tex.Chunks)
        {
            var fullSize = (int)chunk.FullSize;
            if (chunk.Compressed)
            {
                ReadCompressedChunk(chunk, result.AsSpan(pos, fullSize));
            }
            else
            {
                ReadRegion((long)chunk.Offset, result, pos, fullSize);
            }
            pos += fullSize;
        }

        return result;
    }

    private void ReadCompressedChunk(Ba2TextureChunk chunk, Span<byte> destination)
    {
        var packedSize = (int)chunk.PackedSize;
        var pooled = packedSize is > 0 and <= MaxPooledPackedBytes;
        var packed = pooled ? PackedBuffers.Rent(packedSize) : new byte[Math.Max(0, packedSize)];
        try
        {
            ReadRegion((long)chunk.Offset, packed, 0, packedSize);
            Decompress(packed, Math.Max(0, packedSize), destination);
        }
        finally
        {
            if (pooled)
            {
                PackedBuffers.Return(packed);
            }
        }
    }

    /// <summary>Reads <paramref name="length" /> bytes from the archive at absolute <paramref name="offset" />.</summary>
    private byte[] ReadRegion(long offset, int length)
    {
        if (length <= 0)
        {
            return [];
        }

        var buffer = new byte[length];
        ReadRegion(offset, buffer, 0, length);
        return buffer;
    }

    private void ReadRegion(long offset, byte[] buffer, int bufferOffset, int length)
    {
        if (length <= 0)
        {
            return;
        }
        // Absolute position into the whole-file view (no per-call MapViewOfFile). Preserve the old
        // fresh-array zero tail on a short mapped read, including when packed scratch was pooled.
        var read = _view.ReadArray(offset, buffer, bufferOffset, length);
        if (read < length)
        {
            Array.Clear(buffer, bufferOffset + read, length - read);
        }
    }

    /// <summary>
    ///     Decompress one packed region to exactly <paramref name="realSize" /> bytes using the
    ///     archive's codec: the shared <see cref="Lz4BlockDecoder" /> for raw-LZ4 (v3) archives,
    ///     otherwise zlib with a raw-deflate fallback (FO4 and most FO76).
    /// </summary>
    private byte[] Decompress(byte[] packed, int realSize)
    {
        if (realSize <= 0)
        {
            return [];
        }

        var result = new byte[realSize];
        Decompress(packed, packed.Length, result);
        return result;
    }

    private void Decompress(byte[] packed, int packedSize, Span<byte> destination)
    {
        if (destination.IsEmpty)
        {
            return;
        }

        if (_compression == Ba2CompressionFormat.Lz4)
        {
            // Each BA2 chunk is independent. A destination slice keeps an invalid match from
            // reaching the DDS header or a preceding mip chunk as linked LZ4 frame history.
            Lz4BlockDecoder.DecodeBlock(packed.AsSpan(0, packedSize), destination);
            return;
        }

        using var compressedStream = new MemoryStream(packed, 0, packedSize, false);
        try
        {
            using var zlib = new ZLibStream(compressedStream, CompressionMode.Decompress, true);
            zlib.ReadExactly(destination);
        }
        catch
        {
            compressedStream.Position = 0;
            using var deflate = new DeflateStream(compressedStream, CompressionMode.Decompress);
            deflate.ReadExactly(destination);
        }
    }

    /// <summary>Extract one entry to disk under <paramref name="outputDir" /> at its virtual path.</summary>
    public async Task<bool> ExtractFileToDiskAsync(
        Ba2FileRecord file,
        string outputDir,
        bool overwrite = false,
        CancellationToken cancellationToken = default)
    {
        // The record's virtual path is backslash-spelled; re-spell it for the host, or a Unix
        // extraction writes one file literally named "data\plain.txt" in the output directory.
        var outputPath = HostPath.Combine(outputDir, file.FullPath);
        if (!overwrite && File.Exists(outputPath))
        {
            return true;
        }

        var dir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var data = ExtractFile(file);
        await File.WriteAllBytesAsync(outputPath, data, cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <summary>Extract every entry to <paramref name="outputDir" />, reporting progress per file.</summary>
    public async Task<int> ExtractAllAsync(
        string outputDir,
        bool overwrite = false,
        IProgress<(int current, int total, string fileName)>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var files = Archive.AllFiles.ToList();
        var extracted = 0;
        var started = 0;
        await ParallelWork.ForEachAsync(
            "ba2-extract",
            files,
            ConcurrencyPolicy.Fixed(MaxConcurrentBulkExtractions),
            async (file, ct) =>
            {
                var current = Interlocked.Increment(ref started);
                progress?.Report((current, files.Count, file.FullPath));
                if (await ExtractFileToDiskAsync(file, outputDir, overwrite, ct).ConfigureAwait(false))
                {
                    Interlocked.Increment(ref extracted);
                }
            },
            cancellationToken: cancellationToken).ConfigureAwait(false);

        return extracted;
    }

    /// <summary>File-extension histogram (parity with <c>BsaExtractor.GetExtensionStats</c>).</summary>
    public Dictionary<string, int> GetExtensionStats()
    {
        var stats = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Archive.AllFiles)
        {
            var ext = Path.GetExtension(file.FullPath);
            if (string.IsNullOrEmpty(ext))
            {
                ext = string.IsNullOrEmpty(file.Extension) ? "(no extension)" : "." + file.Extension;
            }

            stats.TryGetValue(ext, out var count);
            stats[ext] = count + 1;
        }

        return stats.OrderByDescending(kv => kv.Value).ToDictionary(kv => kv.Key, kv => kv.Value);
    }
}
