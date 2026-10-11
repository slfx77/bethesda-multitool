using System.Buffers;
using System.Security.Cryptography;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     The full content identity of an actor service's record sources, the records half of an actor tile's persistent
///     identity (plan slice A4): every file in order by full path, length and the SHA-256 of all of its bytes. It is
///     computed once per open, in the background (the installed FalloutNV.esm is 245,650,747 bytes), because a tile
///     composed from a plugin must never be served for a different plugin that happens to keep its length and write
///     time. The stat identity the session cache keys by (<see cref="ActorThumbnailSourceIdentity" />) never reaches
///     the disk.
///     <para>
///         A memory dump is refused before a byte is read: its NPC appearances come from runtime memory, whose identity
///         would be the whole dump, and its archives are opened without read receipts.
///     </para>
///     <para>
///         Each file is stated again before and after it is read and must still have the length and write time the
///         service was attached with, and its length must equal the bytes read; otherwise the open is refused. A change
///         that keeps both the length and the write time of a file while it is being hashed cannot be seen; a normal save
///         always moves the write time.
///     </para>
/// </summary>
internal sealed class ActorSourceContent
{
    private const int BufferBytes = 1024 * 1024;

    private ActorSourceContent(ActorThumbnailSourceKind kind, IReadOnlyList<ActorRecordFile> files)
    {
        Kind = kind;
        Files = files;
    }

    /// <summary>What the service was built from.</summary>
    internal ActorThumbnailSourceKind Kind { get; }

    /// <summary>Every record file in order, each with its <see cref="ActorRecordFile.Sha256" />.</summary>
    internal IReadOnlyList<ActorRecordFile> Files { get; }

    /// <summary>The total bytes hashed, for diagnostics.</summary>
    internal long TotalBytes => Files.Sum(static file => file.Length);

    /// <summary>Reads every record file in full and hashes it, or states why the open cannot persist.</summary>
    /// <param name="sources">The files as the service was attached with them.</param>
    /// <param name="cancellationToken">Observed between files and between 1 MiB reads.</param>
    /// <param name="refusal">
    ///     <see cref="ActorTileRefusal.None" /> on success; otherwise MemoryDump, SourceUnstated, SourceUnreadable or
    ///     SourceChanged.
    /// </param>
    /// <returns>The content identity, or null with the refusal.</returns>
    /// <exception cref="OperationCanceledException">The open was retired.</exception>
    internal static ActorSourceContent? TryCompute(ActorRecordSources sources, CancellationToken cancellationToken,
        out ActorTileRefusal refusal)
    {
        ArgumentNullException.ThrowIfNull(sources);
        if (sources.Kind == ActorThumbnailSourceKind.MemoryDump)
        {
            refusal = ActorTileRefusal.MemoryDump;
            return null;
        }

        if (!sources.IsStated)
        {
            refusal = ActorTileRefusal.SourceUnstated;
            return null;
        }

        var hashed = new ActorRecordFile[sources.Files.Count];
        for (var index = 0; index < hashed.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var file = sources.Files[index];
            if (!IsUnchanged(file))
            {
                refusal = ActorTileRefusal.SourceChanged;
                return null;
            }

            string? sha256;
            try
            {
                sha256 = Hash(file, cancellationToken);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                refusal = ActorTileRefusal.SourceUnreadable;
                return null;
            }

            if (sha256 is null || !IsUnchanged(file))
            {
                refusal = ActorTileRefusal.SourceChanged;
                return null;
            }

            hashed[index] = file with { Sha256 = sha256 };
        }

        refusal = ActorTileRefusal.None;
        return new ActorSourceContent(sources.Kind, hashed);
    }

    /// <summary>Whether the file still has the length and write time it was stated with.</summary>
    /// <param name="file">The stated file.</param>
    /// <returns>True when both match.</returns>
    private static bool IsUnchanged(ActorRecordFile file)
    {
        var info = new FileInfo(file.FullPath);
        return info.Exists && info.Length == file.Length && info.LastWriteTimeUtc.Ticks == file.LastWriteTicks;
    }

    /// <summary>Hashes every byte of the file, sharing it with the analysis session that has it mapped.</summary>
    /// <param name="file">The stated file.</param>
    /// <param name="cancellationToken">Observed after each 1 MiB read.</param>
    /// <returns>The lowercase hexadecimal SHA-256, or null when the bytes read do not total the stated length.</returns>
    private static string? Hash(ActorRecordFile file, CancellationToken cancellationToken)
    {
        using var stream = new FileStream(file.FullPath, new FileStreamOptions
        {
            Mode = FileMode.Open,
            Access = FileAccess.Read,
            Share = FileShare.ReadWrite | FileShare.Delete,
            BufferSize = 0,
            Options = FileOptions.SequentialScan
        });
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = ArrayPool<byte>.Shared.Rent(BufferBytes);
        try
        {
            long total = 0;
            int read;
            while ((read = stream.Read(buffer.AsSpan(0, BufferBytes))) > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                hash.AppendData(buffer.AsSpan(0, read));
                total += read;
            }

            return total == file.Length ? Convert.ToHexStringLower(hash.GetHashAndReset()) : null;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}
