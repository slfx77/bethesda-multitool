using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>
///     Bounded extraction from the map's one borrowed ROB. It validates the whole directory and final terminator before
///     allocating selected payloads, never reads unplaced payloads, never decodes meshes and never searches other ROBs.
/// </summary>
/// <remarks>
///     The per-mesh and aggregate ceilings are reviewed against the independent October 5 retail source collection
///     (<c>TestOutput/adopted-plan-20261005/redguard-s2-source-collection-2</c>, all 27 maps): the largest selected
///     segment is 105,358 bytes, the most one map selects is 3,548,284 bytes and the largest directory holds 579
///     segments. The ceilings keep roughly ten and four and a half times that headroom; they are admission refusals, not
///     a measurement of the managed heap.
/// </remarks>
internal static class RedguardSceneRob
{
    /// <summary>Assumed archive length ceiling; seeking does not allocate this amount.</summary>
    internal const long MaximumArchiveBytes = 512L * 1024 * 1024;

    /// <summary>Directory entry ceiling (retail maximum 579 segments).</summary>
    internal const int MaximumSegments = 8192;

    /// <summary>Bytes in a segment header, the block that precedes every payload.</summary>
    internal const int SegmentHeaderBytes = 80;

    /// <summary>The longest segment name the 8-byte NUL-padded name field holds.</summary>
    internal const int MaximumNameLength = 8;

    /// <summary>Per-selected-mesh byte ceiling, enforced before allocation (retail maximum 105,358).</summary>
    internal const int MaximumMeshBytes = 1024 * 1024;

    /// <summary>Aggregate selected payload ceiling, enforced before any payload is read (retail maximum 3,548,284).</summary>
    internal const long MaximumSelectedBytes = 16L * 1024 * 1024;

    /// <summary>
    ///     Reads selected segment bytes. Missing names are absent, zero-sized segments retain their header and identify a
    ///     loose .3DC request, and duplicates in the source are refused. Restores the borrowed stream's original position.
    /// </summary>
    /// <param name="stream">The borrowed, readable and seekable ROB; it stays open and keeps its position.</param>
    /// <param name="requestedNames">The archive-local segment names to copy (case-insensitive, repeats allowed).</param>
    /// <param name="token">Cancels between and inside every bounded read.</param>
    /// <returns>The selected segments by name (case-insensitive).</returns>
    /// <exception cref="InvalidDataException">The directory does not tile, a request is unsafe, or a ceiling is exceeded.</exception>
    /// <exception cref="NotSupportedException">The stream cannot be read and sought.</exception>
    internal static IReadOnlyDictionary<string, RedguardSceneMeshBytes> ReadSelected(Stream stream,
        IReadOnlyList<string> requestedNames, CancellationToken token)
    {
        return ReadDirectory(stream, requestedNames, token).Selected;
    }

    /// <summary>
    ///     Validates the whole directory and reads the selected segments (<see cref="ReadSelected" />), also returning
    ///     the directory's segment count and its first segment's header, whose container facts name the map's ROB.
    /// </summary>
    /// <param name="stream">The borrowed, readable and seekable ROB; it stays open and keeps its position.</param>
    /// <param name="requestedNames">The archive-local segment names to copy (case-insensitive, repeats allowed).</param>
    /// <param name="token">Cancels between and inside every bounded read.</param>
    /// <returns>The directory facts and the selected segments.</returns>
    /// <exception cref="InvalidDataException">The directory does not tile, a request is unsafe, or a ceiling is exceeded.</exception>
    /// <exception cref="NotSupportedException">The stream cannot be read and sought.</exception>
    internal static RedguardSceneRobDirectory ReadDirectory(Stream stream, IReadOnlyList<string> requestedNames,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(requestedNames);
        token.ThrowIfCancellationRequested();
        if (!stream.CanRead || !stream.CanSeek)
        {
            throw new NotSupportedException("ROB scene preparation requires a readable, seekable borrowed stream.");
        }

        if (requestedNames.Count > RedguardSceneSource.MaximumPlacements)
        {
            throw new InvalidDataException("Too many selected ROB names.");
        }

        var requested = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in requestedNames)
        {
            token.ThrowIfCancellationRequested();
            ValidateName(name);
            requested.Add(name);
        }

        var originalPosition = stream.Position;
        try
        {
            return ReadCore(stream, requested, token);
        }
        finally
        {
            stream.Position = originalPosition;
        }
    }

    /// <summary>Whether a name can be an archive-local segment name (1 to 8 printable ASCII bytes, no path syntax).</summary>
    /// <param name="name">The candidate name.</param>
    /// <returns>True when a ROB directory could hold the name.</returns>
    internal static bool IsSegmentName(string? name)
    {
        return !string.IsNullOrEmpty(name) && name.Length <= MaximumNameLength && name is not ("." or "..") &&
               !name.Any(static value => value < 0x20 || value > 0x7e || value is '/' or '\\' or ':' or '*' or '?');
    }

    private static RedguardSceneRobDirectory ReadCore(Stream stream, HashSet<string> requested,
        CancellationToken token)
    {
        var length = stream.Length;
        if (length < 24 || length > MaximumArchiveBytes)
        {
            throw new InvalidDataException("The ROB companion exceeds its length allowance or is truncated.");
        }

        stream.Position = 0;
        Span<byte> prologue = stackalloc byte[20];
        RedguardSceneBytes.ReadExactly(stream, prologue, token);
        var count = BinaryPrimitives.ReadUInt32LittleEndian(prologue[8..]);
        var dataLength = BinaryPrimitives.ReadUInt32BigEndian(prologue[16..]);
        if (!prologue[..4].SequenceEqual("OARC"u8) || !prologue[12..16].SequenceEqual("OARD"u8) ||
            BinaryPrimitives.ReadUInt32BigEndian(prologue[4..]) != 4 || count == 0 || count > MaximumSegments ||
            24L + dataLength != length || (long)SegmentHeaderBytes * count > dataLength)
        {
            throw new InvalidDataException("The ROB prologue or directory count is invalid.");
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var selected = new List<(string Name, long Offset, int Size, byte[] Header, int Index)>();
        RedguardSceneRobHeader? first = null;
        long totalBytes = 0;
        long at = 20;
        var end = length - 4;
        Span<byte> header = stackalloc byte[SegmentHeaderBytes];
        for (var i = 0; i < count; i++)
        {
            token.ThrowIfCancellationRequested();
            if (at > end - SegmentHeaderBytes)
            {
                throw new InvalidDataException("The ROB segment header exceeds OARD.");
            }

            stream.Position = at;
            RedguardSceneBytes.ReadExactly(stream, header, token);
            var size = BinaryPrimitives.ReadUInt32LittleEndian(header[76..]);
            if (BinaryPrimitives.ReadUInt32LittleEndian(header) != SegmentHeaderBytes + (long)size ||
                size > end - at - SegmentHeaderBytes)
            {
                throw new InvalidDataException("The ROB forward pointer or payload does not tile OARD.");
            }

            var name = ReadName(header.Slice(4, MaximumNameLength));
            if (!names.Add(name))
            {
                throw new InvalidDataException("Duplicate ROB segment names are ambiguous.");
            }

            if (i == 0)
            {
                first = new RedguardSceneRobHeader(name, 0, at, (int)size, header.ToArray());
            }

            if (requested.Contains(name))
            {
                if (size > MaximumMeshBytes || totalBytes + size > MaximumSelectedBytes)
                {
                    throw new InvalidDataException("Selected ROB meshes exceed their byte allowance.");
                }

                totalBytes += size;
                selected.Add((name, at, (int)size, header.ToArray(), i));
            }

            at += SegmentHeaderBytes + (long)size;
        }

        if (at != end)
        {
            throw new InvalidDataException("The ROB directory does not cover OARD exactly.");
        }

        stream.Position = at;
        Span<byte> tail = stackalloc byte[4];
        RedguardSceneBytes.ReadExactly(stream, tail, token);
        if (!tail.SequenceEqual("END "u8) || stream.Length != length)
        {
            throw new InvalidDataException("ROB segments do not end exactly at the final END terminator.");
        }

        var result = new Dictionary<string, RedguardSceneMeshBytes>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in selected)
        {
            token.ThrowIfCancellationRequested();
            var payload = new byte[entry.Size];
            stream.Position = entry.Offset + SegmentHeaderBytes;
            RedguardSceneBytes.ReadExactly(stream, payload, token);
            result.Add(entry.Name, new RedguardSceneMeshBytes(entry.Name, entry.Offset, entry.Header, payload,
                entry.Index, (int)count));
        }

        token.ThrowIfCancellationRequested();
        if (stream.Length != length)
        {
            throw new InvalidDataException("The ROB companion changed length during the read.");
        }

        return new RedguardSceneRobDirectory((int)count, first!, result);
    }

    private static string ReadName(ReadOnlySpan<byte> field)
    {
        var end = field.IndexOf((byte)0);
        if (end < 0)
        {
            end = field.Length;
        }

        for (var i = 0; i < field.Length; i++)
        {
            if ((i < end && (field[i] < 0x20 || field[i] > 0x7e)) || (i >= end && field[i] != 0))
            {
                throw new InvalidDataException("A ROB segment name is not printable ASCII with NUL padding.");
            }
        }

        var name = Encoding.ASCII.GetString(field[..end]);
        ValidateName(name);
        return name;
    }

    private static void ValidateName(string name)
    {
        if (!IsSegmentName(name))
        {
            throw new InvalidDataException("A ROB request is not a safe archive-local segment name.");
        }
    }
}
