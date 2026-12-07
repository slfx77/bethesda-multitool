using System.Buffers;
using System.Collections.Concurrent;
using System.IO.Compression;
using System.IO.MemoryMappedFiles;
using BethesdaMultitool.Core.Formats.Bsa.Models;
using BethesdaMultitool.Core.Formats.Bsa.Parsing;
using BethesdaMultitool.Core.Formats.Xma;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Bsa.Extraction;

/// <summary>
///     Extracts files from BSA archives.
///     BSA format is always little-endian, even for Xbox 360 archives.
///     Thread-safe: uses memory-mapped file for lock-free concurrent reads.
///     <para>
///         Xbox 360 conversion (DDX to DDS, XMA to WAV, the NIF endian swap) is opt-in per extractor. The DDX and
///         NIF converters come from the <see cref="IFileConverterResolver" /> handed to the enabling methods, so
///         this format-tier reader never depends on the dispatch-tier format registry (M2.3 layering).
///     </para>
/// </summary>
public sealed class BsaExtractor : IDisposable
{
    // Upper bound for a compressed entry's declared uncompressed size: the size dword is
    // attacker-controlled and would otherwise commit an arbitrary allocation. Real BSA payloads
    // top out well under this (the engine streams nothing close to 256 MiB from a BSA).
    private const long MaxDecompressedFileSize = 256 * 1024 * 1024;

    private readonly long _archiveFileLength;

    // Converter cache - keyed by extension (e.g., ".ddx", ".nif"). Converters come from the
    // IFileConverterResolver bound by EnableDdxConversion/EnableNifConversion (the CLI and the GUI pass
    // the registry-backed resolver). Guarded by _converterLock: converters are resolved lazily on first
    // touch, which can race when conversion-enabled extraction fans out.
    private readonly Dictionary<string, IFileConverter?> _converterCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _converterLock = new();
    private readonly bool _defaultCompressed;

    private readonly bool _embedFileNames;

    // Concurrent set (value unused): Enable* toggles can race conversion-enabled extraction workers.
    private readonly ConcurrentDictionary<string, byte> _enabledExtensions = new(StringComparer.OrdinalIgnoreCase);
    private readonly MemoryMappedFile _mappedFile;

    // One long-lived whole-file read-only view; every read passes an absolute offset per call, so
    // concurrent ExtractFile calls share it without locks (same pattern as Ba2Extractor, which
    // adopted it because per-read CreateViewAccessor is a real MapViewOfFile each time).
    private readonly MemoryMappedViewAccessor _view;

    // The converter source bound by the first Enable*Conversion call that turned DDX or NIF conversion on.
    // Read and written under _converterLock; null until then, so nothing is resolved before a caller chose
    // where converters come from.
    private IFileConverterResolver? _converterResolver;
    private bool _disposed;

    // Set once by ArchiveHandleRegistry when this instance becomes a shared handle; the
    // conversion toggles below are per-instance state and must stay off shared instances.
    private bool _shared;
    private bool _verbose;

    // XMA needs special handling since it uses XmaWavConverter

    /// <summary>
    ///     Create an extractor for a BSA archive.
    /// </summary>
    public BsaExtractor(string filePath)
    {
        Archive = BsaParser.Parse(filePath);
        _archiveFileLength = new FileInfo(filePath).Length;
        _mappedFile = MemoryMappedFile.CreateFromFile(filePath, FileMode.Open, null, 0, MemoryMappedFileAccess.Read);
        _view = _mappedFile.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
        _defaultCompressed = Archive.Header.DefaultCompressed;
        _embedFileNames = Archive.Header.EmbedFileNames;
    }

    /// <summary>
    ///     Create an extractor from an already-parsed archive.
    /// </summary>
    public BsaExtractor(BsaArchive archive, Stream stream)
    {
        Archive = archive;
        if (stream is not FileStream fs)
        {
            throw new ArgumentException("Stream must be a FileStream for memory-mapped access", nameof(stream));
        }

        _archiveFileLength = fs.Length;
        _mappedFile =
            MemoryMappedFile.CreateFromFile(fs, null, 0, MemoryMappedFileAccess.Read, HandleInheritability.None, false);
        _view = _mappedFile.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
        _defaultCompressed = Archive.Header.DefaultCompressed;
        _embedFileNames = Archive.Header.EmbedFileNames;
    }

    /// <summary>The parsed archive.</summary>
    public BsaArchive Archive { get; }

    /// <summary>Whether DDX conversion is enabled and available.</summary>
    public bool DdxConversionEnabled => _enabledExtensions.ContainsKey(".ddx") && GetOrCreateConverter(".ddx") != null;

    /// <summary>Whether XMA conversion is enabled and available.</summary>
    public bool XmaConversionEnabled { get; private set; }

    /// <summary>Whether NIF conversion is enabled and available.</summary>
    public bool NifConversionEnabled => _enabledExtensions.ContainsKey(".nif") && GetOrCreateConverter(".nif") != null;

    public void Dispose()
    {
        if (!_disposed)
        {
            _view.Dispose();
            _mappedFile.Dispose();
            _disposed = true;
        }
    }

    /// <summary>
    ///     Marks this extractor as a shared, registry-owned handle. The raw
    ///     <see cref="ExtractFile(BsaFileRecord)" /> path never consults conversion state, so
    ///     read-only sharing is safe — but the Enable* conversion toggles mutate per-instance
    ///     state visible to every holder, so they throw on a shared instance. Sites that need
    ///     conversion (Xbox→PC extraction flows) must open a private extractor.
    /// </summary>
    internal void MarkShared()
    {
        _shared = true;
    }

    private void ThrowIfShared()
    {
        if (_shared)
        {
            throw new InvalidOperationException(
                "Conversion toggles are per-instance state and this BsaExtractor is a shared " +
                "registry handle; open a private BsaExtractor for conversion-enabled extraction.");
        }
    }

    /// <summary>
    ///     Enable DDX to DDS conversion during extraction.
    /// </summary>
    /// <param name="enable">Whether to enable conversion.</param>
    /// <param name="converters">
    ///     Where the DDX converter comes from: the CLI and the GUI pass the registry-backed resolver
    ///     (<c>FormatRegistry.ConverterResolver</c>). Enabling binds the extractor to the first resolver it is
    ///     given, and a converter, once resolved for an extension, is kept for the extractor's lifetime. Not
    ///     consulted when <paramref name="enable" /> is false.
    /// </param>
    /// <param name="verbose">Whether to enable verbose logging for the converter.</param>
    /// <returns>True if conversion was successfully enabled, false if the resolver has no DDX converter.</returns>
    public bool EnableDdxConversion(bool enable, IFileConverterResolver converters, bool verbose = false)
    {
        ThrowIfShared();
        ArgumentNullException.ThrowIfNull(converters);
        _verbose = verbose;

        if (!enable)
        {
            _enabledExtensions.TryRemove(".ddx", out _);
            return true;
        }

        var converter = BindConverter(".ddx", converters);
        if (converter == null)
        {
            return false;
        }

        _enabledExtensions.TryAdd(".ddx", 0);
        return true;
    }

    /// <summary>
    ///     Convert DDX data to DDS with the converter chosen through <see cref="EnableDdxConversion" />. Before any
    ///     enabling call there is no converter, and the result says so.
    /// </summary>
    /// <param name="ddxData">The DDX file data.</param>
    /// <returns>Conversion result with DDS data if successful.</returns>
    public async Task<ConversionResult> ConvertDdxAsync(byte[] ddxData)
    {
        var converter = GetOrCreateConverter(".ddx");
        if (converter == null)
        {
            return new ConversionResult { Success = false, Notes = "Converter not initialized" };
        }

        return await converter.ConvertAsync(ddxData);
    }

    /// <summary>
    ///     Enable XMA to WAV conversion during extraction.
    ///     Requires FFmpeg to be installed and in PATH.
    /// </summary>
    /// <param name="enable">Whether to enable conversion.</param>
    /// <returns>True if conversion was successfully enabled, false if FFmpeg is not available.</returns>
    public bool EnableXmaConversion(bool enable)
    {
        ThrowIfShared();
        if (!enable)
        {
            _enabledExtensions.TryRemove(".xma", out _);
            XmaConversionEnabled = false;
            return true;
        }

        if (!XmaWavConverter.IsAvailable)
        {
            XmaConversionEnabled = false;
            return false;
        }

        XmaConversionEnabled = true;

        _enabledExtensions.TryAdd(".xma", 0);
        return true;
    }

    /// <summary>
    ///     Convert XMA data to WAV (PC format).
    /// </summary>
    /// <param name="xmaData">The XMA file data.</param>
    /// <returns>Conversion result with WAV data if successful.</returns>
    public async Task<ConversionResult> ConvertXmaAsync(byte[] xmaData)
    {
        if (!XmaConversionEnabled)
        {
            return new ConversionResult { Success = false, Notes = "XMA converter not initialized" };
        }

        return await XmaWavConverter.ConvertAsync(xmaData);
    }

    /// <summary>
    ///     Enable NIF conversion (Xbox 360 big-endian to PC little-endian) during extraction.
    /// </summary>
    /// <param name="enable">Whether to enable conversion.</param>
    /// <param name="converters">
    ///     Where the NIF converter, and the NIF format module whose parse decides whether a file needs converting,
    ///     come from: the CLI and the GUI pass the registry-backed resolver (<c>FormatRegistry.ConverterResolver</c>).
    ///     Enabling binds the extractor to the first resolver it is given, and a converter, once resolved for an
    ///     extension, is kept for the extractor's lifetime. Not consulted when <paramref name="enable" /> is false.
    /// </param>
    /// <param name="verbose">Whether to enable verbose logging for the converter.</param>
    /// <returns>True if conversion was successfully enabled, false if the resolver has no NIF converter.</returns>
    public bool EnableNifConversion(bool enable, IFileConverterResolver converters, bool verbose = false)
    {
        ThrowIfShared();
        ArgumentNullException.ThrowIfNull(converters);
        _verbose = verbose;

        if (!enable)
        {
            _enabledExtensions.TryRemove(".nif", out _);
            return true;
        }

        var converter = BindConverter(".nif", converters);
        if (converter == null)
        {
            return false;
        }

        _enabledExtensions.TryAdd(".nif", 0);
        return true;
    }

    /// <summary>
    ///     Convert Xbox 360 NIF (big-endian) to PC NIF (little-endian) with the converter chosen through
    ///     <see cref="EnableNifConversion" />. Before any enabling call there is no converter, and the result says so.
    /// </summary>
    /// <param name="nifData">The NIF file data.</param>
    /// <returns>Conversion result with PC NIF data if successful.</returns>
    public async Task<ConversionResult> ConvertNifAsync(byte[] nifData)
    {
        var converter = GetOrCreateConverter(".nif");
        if (converter == null)
        {
            return new ConversionResult { Success = false, Notes = "NIF converter not initialized" };
        }

        // The resolver that supplied the converter supplies the NIF format module too; its parse decides
        // whether conversion is needed.
        var format = ResolveFormat(".nif");
        if (format == null)
        {
            return new ConversionResult { Success = false, Notes = "NIF format not found" };
        }

        // Check if the NIF is big-endian (Xbox 360) before converting
        var parseResult = format.Parse(nifData);
        if (parseResult == null)
        {
            return new ConversionResult { Success = false, Notes = "Invalid NIF file" };
        }

        var metadata = parseResult.Metadata;
        if (!converter.CanConvert("nif", metadata))
            // Already little-endian (PC format), no conversion needed
        {
            return new ConversionResult
            {
                Success = true,
                OutputData = nifData,
                Notes = "NIF is already in PC format (little-endian), no conversion needed"
            };
        }

        return await converter.ConvertAsync(nifData, metadata);
    }

    /// <summary>
    ///     Gets the cached converter for <paramref name="extension" />, resolving it through the bound resolver on
    ///     first use.
    /// </summary>
    private IFileConverter? GetOrCreateConverter(string extension)
    {
        lock (_converterLock)
        {
            return GetOrCreateConverterLocked(extension);
        }
    }

    /// <summary>
    ///     Binds <paramref name="converters" /> as this extractor's converter source unless one is already bound,
    ///     then gets the converter for <paramref name="extension" />.
    /// </summary>
    private IFileConverter? BindConverter(string extension, IFileConverterResolver converters)
    {
        lock (_converterLock)
        {
            _converterResolver ??= converters;
            return GetOrCreateConverterLocked(extension);
        }
    }

    /// <summary>Gets a format module from the bound resolver, or null when no resolver is bound.</summary>
    private IFileFormat? ResolveFormat(string extension)
    {
        lock (_converterLock)
        {
            return _converterResolver?.ResolveFormat(extension);
        }
    }

    /// <summary>
    ///     Cache lookup, then resolution through the bound resolver; the caller holds <c>_converterLock</c>. With no
    ///     resolver bound there is nothing to resolve, so the miss is reported and NOT cached, and a later enabling
    ///     call can still resolve the extension. A resolved converter, or a resolved null, is cached, and a converter
    ///     is initialized once, exactly as the registry lookups were before the M2.3 inversion.
    /// </summary>
    private IFileConverter? GetOrCreateConverterLocked(string extension)
    {
        if (_converterCache.TryGetValue(extension, out var cached))
        {
            return cached;
        }

        if (_converterResolver is not { } resolver)
        {
            return null;
        }

        var converter = resolver.ResolveConverter(extension);
        converter?.Initialize(_verbose);
        _converterCache[extension] = converter;
        return converter;
    }

    /// <summary>
    ///     Find the offset just past the last non-zero byte in the underlying archive file.
    ///     Returns the archive length when the file is fully intact.
    ///     <para>
    ///         Partially-recovered ("partial data") BSAs keep an intact header + file table
    ///         but have a zero-filled payload tail: the file is allocated to its full size,
    ///         yet only the leading region was actually written. Any file record whose data
    ///         offset is at or beyond this boundary extracts to all zeros. Callers use the
    ///         boundary to drop those ghost entries so resolution can fall through to a
    ///         complete source instead of silently packing zeros.
    ///     </para>
    ///     <para>
    ///         Detection is a binary search for the last non-zero byte over 4 KB chunks
    ///         (~log2(size) reads), so it costs only a handful of reads even on multi-GB
    ///         archives. It assumes the dead region is a contiguous tail — the observed
    ///         failure mode for truncated recoveries; mid-file holes are not detected here.
    ///     </para>
    /// </summary>
    public long FindDataTruncationBoundary()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        const int ChunkSize = 4096;
        var fileLength = _archiveFileLength;
        if (fileLength <= 0)
        {
            return fileLength;
        }

        // If the final chunk holds any data, the file isn't tail-truncated — common case.
        var lastChunkStart = Math.Max(0, fileLength - ChunkSize);
        if (!IsRegionZero(lastChunkStart, (int)(fileLength - lastChunkStart)))
        {
            return fileLength;
        }

        // Binary search the last chunk that contains a non-zero byte. lo = highest chunk
        // start known to contain data (none yet); hi = lowest chunk start known to be zero.
        long lo = 0;
        var hi = lastChunkStart;
        long lastDataChunkStart = -1;
        while (lo <= hi)
        {
            var midChunk = lo + (hi - lo) / 2 / ChunkSize * ChunkSize;
            var len = (int)Math.Min(ChunkSize, fileLength - midChunk);
            if (IsRegionZero(midChunk, len))
            {
                hi = midChunk - ChunkSize;
            }
            else
            {
                lastDataChunkStart = midChunk;
                lo = midChunk + ChunkSize;
            }
        }

        if (lastDataChunkStart < 0)
        {
            // Whole file is zero (header/table would have failed to parse, but be safe).
            return 0;
        }

        // Find the exact last non-zero byte within the last data-bearing chunk.
        var chunkLen = (int)Math.Min(ChunkSize, fileLength - lastDataChunkStart);
        var buffer = ArrayPool<byte>.Shared.Rent(chunkLen);
        try
        {
            using var accessor =
                _mappedFile.CreateViewAccessor(lastDataChunkStart, chunkLen, MemoryMappedFileAccess.Read);
            accessor.ReadArray(0, buffer, 0, chunkLen);
            for (var i = chunkLen - 1; i >= 0; i--)
            {
                if (buffer[i] != 0)
                {
                    return lastDataChunkStart + i + 1;
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        return lastDataChunkStart;
    }

    private bool IsRegionZero(long offset, int length)
    {
        if (length <= 0)
        {
            return true;
        }

        var buffer = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            using var accessor = _mappedFile.CreateViewAccessor(offset, length, MemoryMappedFileAccess.Read);
            accessor.ReadArray(0, buffer, 0, length);
            return BinaryUtils.IsAllZero(buffer.AsSpan(0, length));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>
    ///     Extract a single file to a byte array.
    ///     Thread-safe without locks: all reads pass absolute offsets to the shared read-only
    ///     view accessor (no cursor state), so concurrent calls never contend.
    /// </summary>
    public byte[] ExtractFile(BsaFileRecord file)
    {
        return ExtractFileCore(file, null);
    }

    /// <summary>
    ///     Extracts only when both the stored entry and declared decompressed payload fit a caller's
    ///     strict allocation bound. The compressed-size prefix is checked before renting or
    ///     allocating payload buffers.
    /// </summary>
    internal byte[] ExtractFileBounded(BsaFileRecord file, long maximumOutputBytes)
    {
        if (maximumOutputBytes < 0 || maximumOutputBytes > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumOutputBytes));
        }

        return ExtractFileCore(file, maximumOutputBytes);
    }

    internal byte[] ReadPrefix(BsaFileRecord file, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        return ExtractFileCore(file, null, count);
    }

    private byte[] ExtractFileCore(BsaFileRecord file, long? maximumOutputBytes, int? prefixLength = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        // Determine if this file is compressed
        var isCompressed = _defaultCompressed != file.CompressionToggle;

        // Calculate data offset and size (use long for offset arithmetic)
        var dataOffset = (long)file.Offset;
        var dataSize = (int)file.Size;
        if (maximumOutputBytes is { } storedLimit && dataSize > storedLimit)
        {
            throw new InvalidDataException(
                $"BSA entry '{file.FullPath}' stores {dataSize} bytes, exceeding the " +
                $"{storedLimit}-byte caller limit");
        }

        // The record's byte range must lie inside the archive, past the header (36 bytes for
        // v103-105, 12 for Morrowind). The MMF view is rounded up to page granularity, so an
        // out-of-range read would silently return zeros instead of failing.
        var headerEnd = Archive.Header.IsMorrowind ? 12 : 36;
        if (dataOffset < headerEnd || dataOffset + dataSize > _archiveFileLength)
        {
            throw new InvalidDataException(
                $"BSA file record '{file.FullPath}' data range [0x{dataOffset:X}..+{dataSize}] " +
                $"lies outside the {_archiveFileLength}-byte archive");
        }

        // Skip embedded file name if present
        if (_embedFileNames)
        {
            var nameLen = dataSize >= 1 ? _view.ReadByte(dataOffset) : (byte)0;
            dataOffset += 1 + nameLen;
            dataSize -= 1 + nameLen;
            if (dataSize < 0)
            {
                throw new InvalidDataException(
                    $"BSA file record '{file.FullPath}' is smaller than its embedded file name");
            }
        }

        if (isCompressed)
        {
            // XMem/LZX-coded entries would otherwise fall into the zlib branch below and surface as
            // a confusing "unsupported compression method" deflate error. Fail with a named one
            // instead: the codec is genuinely unimplemented (see BsaHeader.UsesXMemCodec for why).
            if (Archive.Header.UsesXMemCodec)
            {
                throw new NotSupportedException(
                    $"BSA entry '{file.FullPath}' uses the XMem/LZX codec, which is not supported.");
            }

            if (dataSize < 4)
            {
                throw new InvalidDataException(
                    $"BSA compressed entry '{file.FullPath}' is smaller than its 4-byte size prefix");
            }

            // First 4 bytes are uncompressed size (little-endian)
            var uncompressedSize = _view.ReadUInt32(dataOffset);
            if (uncompressedSize > MaxDecompressedFileSize)
            {
                throw new InvalidDataException(
                    $"BSA compressed entry '{file.FullPath}' declares uncompressed size " +
                    $"{uncompressedSize} bytes, exceeding the {MaxDecompressedFileSize}-byte cap");
            }

            if (maximumOutputBytes is { } outputLimit && uncompressedSize > outputLimit)
            {
                throw new InvalidDataException(
                    $"BSA compressed entry '{file.FullPath}' declares {uncompressedSize} " +
                    $"decompressed bytes, exceeding the {outputLimit}-byte caller limit");
            }

            var compressedSize = dataSize - 4;

            // Edge case: if stored size is exactly 4 bytes, there's no compressed data
            // This means the original file was empty (0 bytes)
            if (compressedSize <= 0)
            {
                return uncompressedSize == 0
                    ? []
                    : throw new InvalidDataException(
                        $"Compressed file has no data but uncompressed size is {uncompressedSize}");
            }

            var resultLength = (int)uncompressedSize;
            if (prefixLength is { } prefix)
            {
                // The v105 block decoder requires the whole frame. Refuse a larger frame on a prefix read.
                if (Archive.Header.Version >= 105 && (resultLength > prefix || compressedSize > (long)prefix + 1024))
                    throw new NotSupportedException("A partial LZ4 block cannot be extracted.");
                resultLength = Math.Min(resultLength, prefix);
                // Bound input as well as output, including malformed deflate streams that never emit a byte.
                compressedSize = (int)Math.Min(compressedSize, 2L * prefix + 1024);
            }
            var compressedData = ArrayPool<byte>.Shared.Rent(compressedSize);
            try
            {
                _view.ReadArray(dataOffset + 4, compressedData, 0, compressedSize);

                // Skyrim Special Edition (BSA v105) compresses with LZ4 block format; v103/v104
                // (Oblivion / FO3 / FNV / Skyrim LE) use zlib (occasionally raw deflate).
                if (Archive.Header.Version >= 105)
                {
                    return Lz4BlockDecoder.DecodeFrame(
                        compressedData.AsSpan(0, compressedSize), (int)uncompressedSize);
                }

                // Decompress using zlib (deflate with 2-byte header)
                var result = new byte[resultLength];
                using var compressedStream = new MemoryStream(compressedData, 0, compressedSize);

                // Skip zlib header (2 bytes) - BSA uses raw deflate sometimes, zlib other times
                // Try zlib first, fall back to raw deflate
                try
                {
                    using var zlibStream = new ZLibStream(compressedStream, CompressionMode.Decompress);
                    zlibStream.ReadExactly(result);
                }
                catch
                {
                    // Try raw deflate
                    compressedStream.Position = 0;
                    using var deflateStream = new DeflateStream(compressedStream, CompressionMode.Decompress);
                    deflateStream.ReadExactly(result);
                }

                return result;
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(compressedData);
            }
        }

        // Uncompressed - just read the data
        if (maximumOutputBytes is { } uncompressedLimit && dataSize > uncompressedLimit)
        {
            throw new InvalidDataException(
                $"BSA entry '{file.FullPath}' contains {dataSize} bytes, exceeding the " +
                $"{uncompressedLimit}-byte caller limit");
        }

        var uncompressedResult = new byte[Math.Min(dataSize, prefixLength ?? dataSize)];
        _view.ReadArray(dataOffset, uncompressedResult, 0, uncompressedResult.Length);
        return uncompressedResult;
    }

    /// <summary>
    ///     Extract a single file to disk, optionally converting Xbox 360 formats to PC.
    ///     Supports: DDX->DDS, XMA->WAV, NIF (big-endian to little-endian).
    /// </summary>
    public async Task<BsaExtractResult> ExtractFileToDiskAsync(BsaFileRecord file, string outputDir,
        bool overwrite = false)
    {
        // The record's virtual path is backslash-spelled; re-spell it for the host, or a Unix
        // extraction writes one file literally named "meshes\x.nif" in the output directory.
        var outputPath = HostPath.Combine(outputDir, file.FullPath);
        var outputDirectory = Path.GetDirectoryName(outputPath)!;
        var extension = Path.GetExtension(file.Name ?? "").ToLowerInvariant();
        var wasCompressed = _defaultCompressed != file.CompressionToggle;

        // Determine conversion - short-circuit on extension first (cheapest check)
        var (conversionType, targetExtension) = GetConversionInfo(extension);
        if (targetExtension != null)
        {
            outputPath = Path.ChangeExtension(outputPath, targetExtension);
        }

        if (!overwrite && File.Exists(outputPath))
        {
            return new BsaExtractResult
            {
                SourcePath = file.FullPath,
                OutputPath = outputPath,
                Success = true,
                OriginalSize = file.Size,
                ExtractedSize = new FileInfo(outputPath).Length,
                WasCompressed = wasCompressed,
                WasConverted = false,
                Error = "File already exists (skipped)"
            };
        }

        try
        {
            Directory.CreateDirectory(outputDirectory);
            var data = ExtractFile(file);

            // Apply conversion if configured
            if (conversionType != null)
            {
                return await TryConvertAndWriteAsync(
                    file, data, outputDir, outputPath, conversionType, wasCompressed);
            }

            // No conversion - write as-is
            await File.WriteAllBytesAsync(outputPath, data);
            return new BsaExtractResult
            {
                SourcePath = file.FullPath,
                OutputPath = outputPath,
                Success = true,
                OriginalSize = file.Size,
                ExtractedSize = data.Length,
                WasCompressed = wasCompressed,
                WasConverted = false
            };
        }
        catch (Exception ex)
        {
            return new BsaExtractResult
            {
                SourcePath = file.FullPath,
                OutputPath = outputPath,
                Success = false,
                OriginalSize = file.Size,
                ExtractedSize = 0,
                WasCompressed = wasCompressed,
                WasConverted = false,
                Error = ex.Message
            };
        }
    }

    /// <summary>
    ///     Determine conversion type and target extension for a file.
    ///     Short-circuits on extension first (cheapest check).
    /// </summary>
    private (string? ConversionType, string? TargetExtension) GetConversionInfo(string extension)
    {
        return extension switch
        {
            ".ddx" when _enabledExtensions.ContainsKey(".ddx") && GetOrCreateConverter(".ddx") != null
                => ("DDX->DDS", ".dds"),
            ".xma" when _enabledExtensions.ContainsKey(".xma") && XmaWavConverter.IsAvailable
                => ("XMA->WAV", ".wav"),
            ".nif" when _enabledExtensions.ContainsKey(".nif") && GetOrCreateConverter(".nif") != null
                => ("NIF BE->LE", null), // NIF keeps same extension
            _ => (null, null)
        };
    }

    /// <summary>
    ///     Try to convert file data and write to disk, falling back to original on failure.
    /// </summary>
    private async Task<BsaExtractResult> TryConvertAndWriteAsync(
        BsaFileRecord file,
        byte[] data,
        string outputDir,
        string outputPath,
        string conversionType,
        bool wasCompressed)
    {
        var conversionResult = conversionType switch
        {
            "DDX->DDS" => await ConvertDdxAsync(data),
            "XMA->WAV" => await ConvertXmaAsync(data),
            "NIF BE->LE" => await ConvertNifAsync(data),
            _ => new ConversionResult { Success = false, Notes = "Unknown conversion type" }
        };

        // Handle NIF "already PC format" case
        var wasConverted = true;
        var actualConversionType = conversionType;
        if (conversionType == "NIF BE->LE" && conversionResult.Notes?.Contains("already") == true)
        {
            wasConverted = false;
            actualConversionType = null;
        }

        if (conversionResult is { Success: true, OutputData: not null })
        {
            await File.WriteAllBytesAsync(outputPath, conversionResult.OutputData);
            return new BsaExtractResult
            {
                SourcePath = file.FullPath,
                OutputPath = outputPath,
                Success = true,
                OriginalSize = file.Size,
                ExtractedSize = conversionResult.OutputData.Length,
                WasCompressed = wasCompressed,
                WasConverted = wasConverted,
                ConversionType = actualConversionType
            };
        }

        // Conversion failed - save as original
        var originalPath = HostPath.Combine(outputDir, file.FullPath);
        await File.WriteAllBytesAsync(originalPath, data);
        return new BsaExtractResult
        {
            SourcePath = file.FullPath,
            OutputPath = originalPath,
            Success = true,
            OriginalSize = file.Size,
            ExtractedSize = data.Length,
            WasCompressed = wasCompressed,
            WasConverted = false,
            Error = $"{conversionType} conversion failed: {conversionResult.Notes}"
        };
    }

    /// <summary>
    ///     Extract all files to a directory.
    /// </summary>
    public async Task<List<BsaExtractResult>> ExtractAllAsync(
        string outputDir,
        bool overwrite = false,
        IProgress<(int current, int total, string fileName)>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var results = new List<BsaExtractResult>();
        var allFiles = Archive.AllFiles.ToList();
        var total = allFiles.Count;

        for (var i = 0; i < total; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var file = allFiles[i];
            progress?.Report((i + 1, total, file.FullPath));

            var result = await ExtractFileToDiskAsync(file, outputDir, overwrite);
            results.Add(result);
        }

        return results;
    }

    /// <summary>
    ///     Extract files matching a filter.
    /// </summary>
    public async Task<List<BsaExtractResult>> ExtractFilteredAsync(
        string outputDir,
        Func<BsaFileRecord, bool> filter,
        bool overwrite = false,
        IProgress<(int current, int total, string fileName)>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var results = new List<BsaExtractResult>();
        var filteredFiles = Archive.AllFiles.Where(filter).ToList();
        var total = filteredFiles.Count;

        for (var i = 0; i < total; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var file = filteredFiles[i];
            progress?.Report((i + 1, total, file.FullPath));

            var result = await ExtractFileToDiskAsync(file, outputDir, overwrite);
            results.Add(result);
        }

        return results;
    }

    /// <summary>
    ///     Get file extension statistics.
    /// </summary>
    public Dictionary<string, int> GetExtensionStats()
    {
        var stats = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Archive.AllFiles)
        {
            var ext = Path.GetExtension(file.Name ?? "").ToLowerInvariant();
            if (string.IsNullOrEmpty(ext))
            {
                ext = "(no extension)";
            }

            stats.TryGetValue(ext, out var count);
            stats[ext] = count + 1;
        }

        return stats.OrderByDescending(kv => kv.Value).ToDictionary(kv => kv.Key, kv => kv.Value);
    }

    /// <summary>
    ///     Get folder statistics.
    /// </summary>
    public Dictionary<string, int> GetFolderStats()
    {
        return Archive.Folders
            .Where(f => f.Name is not null)
            .ToDictionary(f => f.Name!, f => f.Files.Count)
            .OrderByDescending(kv => kv.Value)
            .ToDictionary(kv => kv.Key, kv => kv.Value);
    }
}
