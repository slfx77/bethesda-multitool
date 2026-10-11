using BethesdaMultitool.Core.Resources;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     Stores each actor tile's dependency manifest (its <see cref="ActorTileDependencySet" />) under the tile's manifest
///     key (plan slice A4), so a later open can verify the dependencies, compute the full tile key and serve the stored
///     pixels without composing. Shared's thumbnail cache holds pixels only and its generic disk engine is internal to
///     Shared, so the manifests live in this repository's <see cref="DiskBlobCache" /> (atomic writes, key echo, corrupt
///     or foreign entries deleted and reported as misses, pruned oldest first past its byte cap), beside the thumbnail
///     cache under the same per-user cache root. A manifest is a pointer, never a verdict: every dependency in it is
///     verified against the current sources before its tile is served.
/// </summary>
internal sealed class ActorTileManifestStore : DiskBlobCache
{
    /// <summary>The cache category: the per-user directory's name and the diagnostics row.</summary>
    internal const string CategoryName = "ActorTileManifests";

    /// <summary>The on-disk cap; a manifest is a few kilobytes, so this holds tens of thousands of actors.</summary>
    internal const long DefaultMaximumBytes = 64L * 1024 * 1024;

    private const string FileExtension = ".btm";
    private const int FormatVersion = 1;
    private const int PayloadVersion = 1;
    private const int MaximumPathBytes = 4 * ActorTileDependencySet.MaximumPathLength;
    private const int Sha256Bytes = 32;
    private static readonly byte[] FileMagic = "BMTATM01"u8.ToArray();

    /// <summary>Retains a dedicated directory without creating or reading it.</summary>
    /// <param name="directory">The store's own directory.</param>
    /// <param name="maximumBytes">The soft on-disk cap enforced by pruning.</param>
    internal ActorTileManifestStore(string directory, long maximumBytes = DefaultMaximumBytes)
        : base(CategoryName, directory, maximumBytes, FileMagic, FormatVersion, PayloadVersion, FileExtension)
    {
    }

    /// <summary>Reads the manifest stored under a key.</summary>
    /// <param name="manifestKey">The key text from ActorTilePersistentKeys.ManifestKeyText.</param>
    /// <returns>The stated dependencies, or null for a miss, a corrupt entry or a non-canonical list.</returns>
    internal ActorTileDependencySet? TryLoad(string manifestKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(manifestKey);
        return TryLoadCore(manifestKey, ReadPayload, out var dependencies, out var negative) && !negative
            ? dependencies
            : null;
    }

    /// <summary>Stores a manifest atomically, replacing any earlier one under the same key.</summary>
    /// <param name="manifestKey">The key text from ActorTilePersistentKeys.ManifestKeyText.</param>
    /// <param name="dependencies">The composition's stated inputs.</param>
    internal void Store(string manifestKey, ActorTileDependencySet dependencies)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(manifestKey);
        ArgumentNullException.ThrowIfNull(dependencies);
        StoreCore(manifestKey, dependencies, WritePayload);
    }

    /// <summary>Deletes every stored manifest; tiles already drawn and the thumbnail pixels are untouched.</summary>
    /// <param name="cancellationToken">Observed between files; manifests already deleted stay deleted.</param>
    /// <returns>Whether every manifest was deleted.</returns>
    internal bool Clear(CancellationToken cancellationToken)
    {
        var directory = new DirectoryInfo(CacheDirectory);
        if (!directory.Exists)
        {
            return true;
        }

        var cleared = true;
        foreach (var file in directory.EnumerateFiles("*" + FileExtension, SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                file.Delete();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                cleared = false;
            }
        }

        return cleared;
    }

    /// <summary>Writes the count, then each dependency's kind, path, limit, outcome and optional 32-byte hash.</summary>
    private static void WritePayload(BinaryWriter writer, ActorTileDependencySet dependencies)
    {
        writer.Write(dependencies.Items.Count);
        foreach (var dependency in dependencies.Items)
        {
            writer.Write((int)dependency.Kind);
            WriteString(writer, dependency.RequestedPath, MaximumPathBytes);
            writer.Write(dependency.MaximumBytes);
            writer.Write((int)dependency.Outcome);
            writer.Write(dependency.PayloadSha256 is not null);
            if (dependency.PayloadSha256 is { } sha256)
            {
                writer.Write(Convert.FromHexString(sha256));
            }
        }
    }

    /// <summary>Reads what <see cref="WritePayload" /> wrote; anything else throws and becomes a deleted miss.</summary>
    private static ActorTileDependencySet ReadPayload(BinaryReader reader)
    {
        var count = ReadInt32(reader, 1, ActorTileDependencySet.MaximumItems);
        var items = new ActorTileDependency[count];
        for (var index = 0; index < count; index++)
        {
            var kind = (ActorTileDependencyKind)ReadInt32(reader, 0, (int)ActorTileDependencyKind.MeshBoundedRead);
            var path = ReadString(reader, MaximumPathBytes);
            var maximumBytes = ReadInt32(reader, 0, int.MaxValue);
            var outcome = (ActorTileDependencyOutcome)ReadInt32(reader, 0, (int)ActorTileDependencyOutcome.Present);
            string? sha256 = null;
            if (reader.ReadBoolean())
            {
                var hash = reader.ReadBytes(Sha256Bytes);
                if (hash.Length != Sha256Bytes)
                {
                    throw new EndOfStreamException();
                }

                sha256 = Convert.ToHexStringLower(hash);
            }

            items[index] = new ActorTileDependency(kind, path, maximumBytes, outcome, sha256);
        }

        if (reader.BaseStream.Position != reader.BaseStream.Length)
        {
            throw new InvalidDataException("An actor tile manifest has trailing bytes.");
        }

        return ActorTileDependencySet.FromCanonical(items) ??
               throw new InvalidDataException("An actor tile manifest is not a canonical dependency set.");
    }
}
