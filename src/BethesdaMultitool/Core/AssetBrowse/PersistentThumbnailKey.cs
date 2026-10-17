using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Caching;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Builds the persistent thumbnail identity every producer here stores under: one recipe, the exact source
///     occurrence and the actual winning layer, the scaling bound, and a SHA-256 of the bytes that were read.
///     <para>
///         Shared by <see cref="DdsThumbnailProducer" /> and <see cref="VideoPosterProducer" />, which differ only
///         in their recipe string, so a texture and a poster can never alias and neither can a reopened source
///         with changed bytes. The encoding is the DDS producer's original one, byte for byte, so thumbnails it
///         stored before this type existed still hit.
///     </para>
/// </summary>
internal static class PersistentThumbnailKey
{
    /// <summary>The default source hashing ceiling; DDS retains this limit, while movies supply their own.</summary>
    internal const int MaximumSourceBytes = 64 * 1024 * 1024;

    private const string ResolutionRule = "merged-vfs-first-readable-path/v1";
    private static readonly UTF8Encoding IdentityEncoding = new(false, true);

    /// <summary>Encodes an unambiguous source/occurrence/content/recipe identity without labels or opening generations.</summary>
    /// <param name="recipe">The producer's versioned decode-and-scale recipe; a change to its output needs a new version.</param>
    /// <param name="sourcePath">The stable physical source root/archive, preserving case-sensitive spelling.</param>
    /// <param name="requestedPath">The merged VFS path occurrence; no unavailable archive ordinal is fabricated.</param>
    /// <param name="read">Actual primary metadata and exact bytes returned together by one VFS read.</param>
    /// <param name="cellPixels">The actual scaling bound.</param>
    /// <param name="deviceScale">The captured presentation scale; it does not change the existing pixel scaler.</param>
    /// <param name="maximumSourceBytes">The caller's positive source hashing ceiling, inclusive; DDS uses the default.</param>
    /// <returns>A bounded key, or null when safe persistence is unavailable; decoding remains usable.</returns>
    internal static ThumbnailCacheKey? TryCreate(string recipe, string sourcePath, string requestedPath,
        GameFileReadResult read, int cellPixels, double deviceScale, long maximumSourceBytes = MaximumSourceBytes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(recipe);
        ArgumentNullException.ThrowIfNull(sourcePath);
        ArgumentNullException.ThrowIfNull(requestedPath);
        ArgumentNullException.ThrowIfNull(read);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumSourceBytes);
        if (read.Data.LongLength > maximumSourceBytes || !Path.IsPathFullyQualified(sourcePath) ||
            !Path.IsPathFullyQualified(read.Entry.Source) || string.IsNullOrWhiteSpace(read.Entry.Path))
        {
            return null;
        }
        string[] fields = [recipe, ResolutionRule, sourcePath,
            VfsPath.Normalize(requestedPath), read.Entry.Source, VfsPath.Normalize(read.Entry.Path)];
        try
        {
            // Four-byte lengths, then scalar fields and the fixed SHA-256 digest. Strict UTF-8 avoids
            // replacement-character aliases; oversized/invalid identities simply remain uncached.
            long length = 4 + 8 + 8 + 8 + SHA256.HashSizeInBytes;
            foreach (var field in fields)
            {
                length += 4L + IdentityEncoding.GetByteCount(field);
            }
            if (length > ThumbnailCacheKey.MaximumIdentityBytes)
            {
                return null;
            }
            using var identity = new MemoryStream((int)length);
            using var writer = new BinaryWriter(identity, IdentityEncoding, leaveOpen: true);
            foreach (var field in fields)
            {
                var bytes = IdentityEncoding.GetBytes(field);
                writer.Write(bytes.Length);
                writer.Write(bytes);
            }
            writer.Write(cellPixels);
            writer.Write(deviceScale);
            writer.Write(read.Entry.Size);
            writer.Write((long)read.Data.Length);
            writer.Write(SHA256.HashData(read.Data));
            writer.Flush();
            return new ThumbnailCacheKey(identity.GetBuffer().AsSpan(0, checked((int)identity.Length)));
        }
        catch (EncoderFallbackException)
        {
            return null;
        }
    }
}
