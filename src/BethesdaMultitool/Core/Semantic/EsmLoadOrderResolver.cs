using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Semantic;

/// <summary>
///     Resolves ESM load order from MAST dependencies.
/// </summary>
internal static class EsmLoadOrderResolver
{
    /// <summary>
    ///     Reads every .esm in a directory and topologically sorts them into load order from their MAST master
    ///     dependencies.
    /// </summary>
    internal static async Task<IReadOnlyList<EsmLoadOrderFile>> ResolveDirectoryAsync(
        string baseDirPath,
        CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(baseDirPath))
        {
            throw new DirectoryNotFoundException($"Base directory not found: {baseDirPath}");
        }

        var esmFiles = Directory.GetFiles(baseDirPath, "*.esm").ToList();
        if (esmFiles.Count == 0)
        {
            return [];
        }

        var files = new List<(string Path, string FileName, EsmFileHeader Header)>();
        var tes3Count = 0;
        foreach (var esmFile in esmFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var (header, isTes3) = await ReadHeaderAsync(esmFile, cancellationToken);
            if (header != null)
            {
                files.Add((esmFile, Path.GetFileName(esmFile), header));
                tes3Count += isTes3 ? 1 : 0;
            }
        }

        // Morrowind (TES3) only, when every master of the folder has a TES3 header: our rule (Tes3LoadOrderRule:
        // dependency, then modification time in whole seconds, then the release order of the game's own masters,
        // then name; what Morrowind's loader does is unread, R5). Every other game keeps the MAST order below,
        // unchanged.
        if (files.Count > 0 && tes3Count == files.Count)
        {
            return await ResolveTes3DirectoryAsync(baseDirPath, files, cancellationToken);
        }

        var knownFileNames = files
            .Select(file => file.FileName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var remaining = files.ToDictionary(file => file.FileName, StringComparer.OrdinalIgnoreCase);
        var ordered = new List<(string Path, string FileName, EsmFileHeader Header)>();
        var orderedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        while (remaining.Count > 0)
        {
            var ready = remaining.Values
                .Where(file => file.Header.Masters.All(master =>
                    !knownFileNames.Contains(master) || orderedNames.Contains(master)))
                .OrderBy(file => file.Header.Masters.Count)
                .ThenBy(file => file.FileName, StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (ready.Count == 0)
            {
                ready = remaining.Values
                    .OrderBy(file => file.Header.Masters.Count)
                    .ThenBy(file => file.FileName, StringComparer.OrdinalIgnoreCase)
                    .Take(1)
                    .ToList();
            }

            foreach (var file in ready)
            {
                ordered.Add(file);
                orderedNames.Add(file.FileName);
                remaining.Remove(file.FileName);
            }
        }

        return ordered
            .Select((file, index) => new EsmLoadOrderFile(file.Path, file.FileName, file.Header, index))
            .ToList();
    }

    /// <summary>
    ///     True when the folder holds at least one .esm and every .esm has a TES3 (Morrowind) header. Reads the headers
    ///     only, so another game's folder is refused before anything is loaded.
    /// </summary>
    internal static async Task<bool> IsTes3DirectoryAsync(string baseDirPath,
        CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(baseDirPath))
        {
            return false;
        }

        var found = false;
        foreach (var esmFile in Directory.GetFiles(baseDirPath, "*.esm"))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (_, isTes3) = await ReadHeaderAsync(esmFile, cancellationToken);
            if (!isTes3)
            {
                return false;
            }

            found = true;
        }

        return found;
    }

    private static async Task<IReadOnlyList<EsmLoadOrderFile>> ResolveTes3DirectoryAsync(string baseDirPath,
        List<(string Path, string FileName, EsmFileHeader Header)> masters, CancellationToken cancellationToken)
    {
        var plugins = new List<(string Path, string FileName, EsmFileHeader Header)>();
        foreach (var espFile in Directory.GetFiles(baseDirPath, "*.esp"))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (header, isTes3) = await ReadHeaderAsync(espFile, cancellationToken);
            if (header != null && isTes3)
            {
                plugins.Add((espFile, Path.GetFileName(espFile), header));
            }
        }

        var all = masters.Concat(plugins).ToList();
        var result = Tes3LoadOrderRule.Resolve(all
            .Select(file => new Tes3LoadOrderCandidate(file.FileName,
                file.FileName.EndsWith(".esm", StringComparison.OrdinalIgnoreCase), file.Header.Masters,
                File.GetLastWriteTimeUtc(file.Path)))
            .ToList());
        var byName = all.ToDictionary(file => file.FileName, StringComparer.OrdinalIgnoreCase);
        return result.Order
            .Select((candidate, index) =>
            {
                var file = byName[candidate.FileName];
                return new EsmLoadOrderFile(file.Path, file.FileName, file.Header, index);
            })
            .ToList();
    }

    private static async Task<(EsmFileHeader? Header, bool IsTes3)> ReadHeaderAsync(string esmFile,
        CancellationToken cancellationToken)
    {
        var fileInfo = new FileInfo(esmFile);
        var headerBytes = new byte[Math.Min(8192, fileInfo.Length)];
        await using var fs = File.OpenRead(esmFile);
        var bytesRead = await fs.ReadAsync(headerBytes.AsMemory(0, headerBytes.Length), cancellationToken);
        // ParseFileHeader is TES4-only; without the TES3 fallback a Morrowind Data Files directory
        // resolved EMPTY ("No ESM/ESP sources found") because every header read returned null.
        if (EsmParser.ParseFileHeader(headerBytes.AsSpan(0, bytesRead)) is { } tes4)
        {
            return (tes4, false);
        }

        var tes3 = ParseTes3FileHeader(headerBytes.AsSpan(0, bytesRead));
        return (tes3, tes3 is not null);
    }

    /// <summary>Reads the entire TES3 header so an explicit selection cannot omit a dependency beyond the folder probe's prefix.</summary>
    internal static IReadOnlyList<string> ReadTes3Masters(string path)
    {
        using var stream = File.OpenRead(path);
        Span<byte> prefix = stackalloc byte[16];
        stream.ReadExactly(prefix);
        if (!prefix[..4].SequenceEqual("TES3"u8))
            throw new InvalidDataException($"Expected a TES3 plugin in the Morrowind load order: {path}");
        var size = BinaryPrimitives.ReadUInt32LittleEndian(prefix[4..]);
        if (size > 64 * 1024 * 1024 || size + 16L > stream.Length)
            throw new InvalidDataException($"Invalid or truncated TES3 header: {path}");
        var header = new byte[16 + (int)size];
        prefix.CopyTo(header);
        stream.ReadExactly(header.AsSpan(16));
        return ParseTes3FileHeader(header, requireComplete: true)!.Masters;
    }

    /// <summary>
    ///     Minimal TES3 (Morrowind) file-header parse — just what load-order resolution needs.
    ///     TES3 record header = 16 bytes (signature + u32 dataSize + u32 + u32 flags); subrecords are
    ///     sig[4] + u32 size + payload. Masters are MAST zstrings (Tribunal/Bloodmoon master
    ///     Morrowind.esm, so the MAST topological sort applies unchanged); HEDR = float version,
    ///     u32 fileType, char[32] author, char[256] description, u32 record count.
    /// </summary>
    private static EsmFileHeader? ParseTes3FileHeader(ReadOnlySpan<byte> data, bool requireComplete = false)
    {
        const int recordHeaderSize = 16;
        if (data.Length < recordHeaderSize) return null;
        if (data[0] != (byte)'T' || data[1] != (byte)'E' || data[2] != (byte)'S' || data[3] != (byte)'3')
        {
            return null;
        }

        var dataSize = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        // Callers pass a file PREFIX (~8 KB) — clamp like the TES4 path so a large header (many
        // masters) truncates cleanly instead of overrunning the buffer.
        var end = Math.Min(data.Length, recordHeaderSize + (int)Math.Min(dataSize, int.MaxValue));

        var masters = new List<string>();
        var version = 0f;
        string? author = null;
        string? description = null;

        var pos = recordHeaderSize;
        while (pos + 8 <= end)
        {
            var sig = Encoding.ASCII.GetString(data.Slice(pos, 4));
            var size = BinaryPrimitives.ReadUInt32LittleEndian(data[(pos + 4)..]);
            pos += 8;
            if (size > (uint)(end - pos))
            {
                if (requireComplete) throw new InvalidDataException("Truncated TES3 header subrecord.");
                break;
            }
            var payload = data.Slice(pos, (int)size);
            switch (sig)
            {
                case "HEDR":
                    if (payload.Length >= 4)
                    {
                        version = BinaryPrimitives.ReadSingleLittleEndian(payload);
                    }

                    if (payload.Length >= 40)
                    {
                        author = ReadFixedString(payload.Slice(8, 32));
                    }

                    if (payload.Length >= 296)
                    {
                        description = ReadFixedString(payload.Slice(40, 256));
                    }

                    break;
                case "MAST":
                    masters.Add(ReadFixedString(payload));
                    break;
            }

            pos += (int)size;
        }

        if (requireComplete && pos != end)
            throw new InvalidDataException("Incomplete TES3 header subrecord signature or size.");
        return new EsmFileHeader
        {
            Version = version,
            Author = author,
            Description = description,
            Masters = masters,
            IsBigEndian = false
        };
    }

    /// <summary>
    ///     The text up to the first NUL (TES3 fixed-size and zstring fields are both NUL-padded), decoded as
    ///     Windows-1252 like every other Morrowind string (EsmStringUtils.DecodeGameText).
    /// </summary>
    private static string ReadFixedString(ReadOnlySpan<byte> data)
    {
        var nul = data.IndexOf((byte)0);
        return EsmStringUtils.DecodeGameText(nul >= 0 ? data[..nul] : data);
    }
}
