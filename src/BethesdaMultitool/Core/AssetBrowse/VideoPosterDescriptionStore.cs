using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Resources;
using Slfx77.Multitool.Core.Caching;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Stores each movie poster's <see cref="VideoPosterDescription" /> under the poster's own persistent identity, so a
///     gallery visit that finds both the stored poster and its description shows the tile without opening the movie.
///     Shared's thumbnail cache holds pixels only and its generic disk engine is internal to Shared, so the descriptions
///     live in this repository's <see cref="DiskBlobCache" /> (atomic writes, key echo, corrupt or foreign entries deleted
///     and reported as misses, pruned oldest first past its byte cap), beside the thumbnail cache under the same per-user
///     cache root, as the actor tile manifests do.
///     <para>
///         The key is <see cref="Rule" /> and the poster identity's digest, which covers the poster recipe, the source
///         occurrence and the SHA-256 of the movie's bytes (<see cref="PersistentThumbnailKey" />), so a description can
///         only ever describe the exact bytes and decoders its poster came from. A description is a convenience, never a
///         verdict: a miss, a corrupt entry or a pruned one only costs one opening of the movie.
///     </para>
/// </summary>
internal sealed class VideoPosterDescriptionStore : DiskBlobCache
{
    /// <summary>The cache category: the per-user directory's name and the diagnostics row.</summary>
    internal const string CategoryName = "VideoPosterDescriptions";

    /// <summary>
    ///     The first field of every key. Raised with <see cref="PayloadVersion" /> when the description's fields or their
    ///     meaning change; a decoder change that alters a movie's duration, size or frame count raises the poster recipe
    ///     instead, which changes the poster identity this key ends with.
    /// </summary>
    internal const string Rule = "bmt-video-poster-description/v1";

    /// <summary>
    ///     The on-disk cap. An entry is under 200 bytes, so this holds every description the shared thumbnail cache's
    ///     16,384 entries could ever need several times over.
    /// </summary>
    internal const long DefaultMaximumBytes = 8L * 1024 * 1024;

    private const string FileExtension = ".bvpd";
    private const int FormatVersion = 1;
    private const int PayloadVersion = 1;
    private static readonly byte[] FileMagic = "BMTVPD01"u8.ToArray();

    /// <summary>Retains a dedicated directory without creating or reading it.</summary>
    /// <param name="directory">The store's own directory.</param>
    /// <param name="maximumBytes">The soft on-disk cap enforced by pruning.</param>
    internal VideoPosterDescriptionStore(string directory, long maximumBytes = DefaultMaximumBytes)
        : base(CategoryName, directory, maximumBytes, FileMagic, FormatVersion, PayloadVersion, FileExtension)
    {
    }

    /// <summary>The key text a poster's description is stored under: the rule and the poster identity's digest.</summary>
    /// <param name="posterKey">The poster's persistent identity.</param>
    /// <returns>A short, culture-invariant key.</returns>
    internal static string KeyText(ThumbnailCacheKey posterKey)
    {
        ArgumentNullException.ThrowIfNull(posterKey);
        return Rule + ";" + posterKey.Digest;
    }

    /// <summary>Reads the description stored beside a poster. Touches no directory when there is none.</summary>
    /// <param name="posterKey">The poster's persistent identity.</param>
    /// <returns>The description, or null for a miss or a corrupt entry (which is deleted).</returns>
    internal VideoPosterDescription? TryLoad(ThumbnailCacheKey posterKey)
    {
        return TryLoadCore(KeyText(posterKey), ReadPayload, out var description, out var negative) && !negative
            ? description
            : null;
    }

    /// <summary>
    ///     Stores a poster's description atomically, replacing any earlier one under the same key. Best effort: storage
    ///     that cannot be written is logged and skipped, never thrown to the gallery.
    /// </summary>
    /// <param name="posterKey">The poster's persistent identity.</param>
    /// <param name="description">The description the movie's decoder gave when the poster was drawn or found.</param>
    internal void Store(ThumbnailCacheKey posterKey, VideoPosterDescription description)
    {
        ArgumentNullException.ThrowIfNull(description);
        var key = KeyText(posterKey);
        try
        {
            StoreCore(key, description, WritePayload);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // StoreCore guards its own write, but creating the entry's directory can still fail. A poster without its
            // description is only a slower hit, so the failure is logged as StoreCore logs its own.
            Logger.Instance.Warn("{0}: cache write failed: {1}", ResourceName, error.Message);
        }
    }

    /// <summary>Deletes every stored description; the posters themselves are untouched.</summary>
    /// <param name="cancellationToken">Observed between files; descriptions already deleted stay deleted.</param>
    /// <returns>Whether every description was deleted.</returns>
    internal bool Clear(CancellationToken cancellationToken) => DeleteAllEntries(cancellationToken);

    /// <summary>Writes the size, the frame count, the optional duration in ticks and the audio track count.</summary>
    private static void WritePayload(BinaryWriter writer, VideoPosterDescription description)
    {
        writer.Write(description.Width);
        writer.Write(description.Height);
        writer.Write(description.FrameCount);
        writer.Write(description.Duration.HasValue);
        if (description.Duration is { } duration)
        {
            writer.Write(duration.Ticks);
        }

        writer.Write(description.AudioTrackCount);
    }

    /// <summary>Reads what <see cref="WritePayload" /> wrote; anything else throws and becomes a deleted miss.</summary>
    private static VideoPosterDescription ReadPayload(BinaryReader reader)
    {
        var width = ReadInt32(reader, 1, int.MaxValue);
        var height = ReadInt32(reader, 1, int.MaxValue);
        var frameCount = ReadInt32(reader, 1, int.MaxValue);
        TimeSpan? duration = reader.ReadByte() switch
        {
            0 => null,
            1 => TimeSpan.FromTicks(ReadTicks(reader)),
            _ => throw new InvalidDataException("A video poster description's duration flag is not a boolean.")
        };
        var audioTrackCount = ReadInt32(reader, 0, int.MaxValue);
        if (reader.BaseStream.Position != reader.BaseStream.Length)
        {
            throw new InvalidDataException("A video poster description has trailing bytes.");
        }

        return new VideoPosterDescription(width, height, frameCount, duration, audioTrackCount);
    }

    /// <summary>Reads a running time in ticks, which is never negative.</summary>
    private static long ReadTicks(BinaryReader reader)
    {
        var ticks = reader.ReadInt64();
        return ticks >= 0
            ? ticks
            : throw new InvalidDataException("A video poster description's running time is negative.");
    }
}
