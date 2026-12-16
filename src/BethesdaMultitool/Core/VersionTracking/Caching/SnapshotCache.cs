using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.VersionTracking.Models;

namespace BethesdaMultitool.Core.VersionTracking.Caching;

/// <summary>
///     Caches VersionSnapshot objects to disk as JSON.
///     Invalidates when source files change or schema version is bumped.
///     <para>
///         Deliberately NOT a <see cref="Resources.DiskBlobCache" /> — different shape (JSON
///         envelope, fingerprint invalidation, no byte cap, no negatives). Tracking-only registry
///         conformance so its hit rate is visible in <c>--resource-stats</c>.
///     </para>
/// </summary>
public class SnapshotCache : ITrackableResource
{
    /// <summary>
    ///     Bump this when extraction or snapshot code changes.
    ///     Forces re-extraction of all cached snapshots.
    ///     3: NV-INFO-FLAGS, a plugin INFO's InfoFlags is the Flags 1 byte its DATA stores (a version 2 plugin
    ///     snapshot holds 0).
    ///     4: MW-TEXT-ENCODING, a Morrowind plugin's strings (cell, region and map-marker names) read as Windows-1252
    ///     (a version 3 snapshot holds '?' for every byte above 0x7F).
    ///     5: F4-SCENE-READ, a Fallout 4 plugin INFO's PromptText is its RNAM prompt (a version 4 snapshot holds null).
    ///     6: FO76-DIALOGUE, the same for a Fallout 76 plugin, and no speaker of a Skyrim, Fallout 4 or Fallout 76 INFO
    ///     is read from a condition on somebody else.
    /// </summary>
    public const int SchemaVersion = 6;

    private readonly string _cacheDir;
    private long _hits;
    private long _misses;
    private long _stores;

    public SnapshotCache(string cacheDir)
    {
        _cacheDir = cacheDir;
        Directory.CreateDirectory(_cacheDir);
        // Process-lifetime registration (CLI version-tracking runs); intentionally never disposed.
        _ = ResourceRegistry.Instance.Register(this);
    }

    // Explicit implementation: the registry contracts are internal while this class is public.
    string ITrackableResource.ResourceName => nameof(SnapshotCache);

    ResourceCategory ITrackableResource.Category =>
        ResourceCategory.DiskCache;

    ResourceStats ITrackableResource.GetStats()
    {
        return new ResourceStats
        {
            Hits = Interlocked.Read(ref _hits),
            Misses = Interlocked.Read(ref _misses),
            Processed = Interlocked.Read(ref _stores)
        };
    }

    /// <summary>
    ///     Tries to load a cached snapshot for the given source file.
    ///     Returns null if cache miss, file changed, or schema version mismatch.
    /// </summary>
    public VersionSnapshot? TryLoad(string sourceFilePath)
    {
        var snapshot = TryLoadCore(sourceFilePath);
        if (snapshot is null)
        {
            Interlocked.Increment(ref _misses);
        }
        else
        {
            Interlocked.Increment(ref _hits);
        }

        return snapshot;
    }

    private VersionSnapshot? TryLoadCore(string sourceFilePath)
    {
        var cachePath = GetCachePath(sourceFilePath);
        if (!File.Exists(cachePath))
        {
            return null;
        }

        try
        {
            var json = File.ReadAllText(cachePath);
            var envelope = JsonSerializer.Deserialize(json, SnapshotCacheJsonContext.Default.CacheEnvelope);
            if (envelope == null)
            {
                return null;
            }

            // Check schema version
            if (envelope.CacheSchemaVersion != SchemaVersion)
            {
                Logger.Instance.Debug(
                    $"[SnapshotCache] Schema version mismatch for {Path.GetFileName(sourceFilePath)}: " +
                    $"cached={envelope.CacheSchemaVersion}, current={SchemaVersion}");
                return null;
            }

            // Check source file fingerprint
            var currentFingerprint = ComputeFingerprint(sourceFilePath);
            if (envelope.SourceFingerprint != currentFingerprint)
            {
                Logger.Instance.Debug($"[SnapshotCache] Source file changed: {Path.GetFileName(sourceFilePath)}");
                return null;
            }

            return envelope.Snapshot;
        }
        catch (Exception ex)
        {
            Logger.Instance.Warn(
                $"[SnapshotCache] Failed to load cache for {Path.GetFileName(sourceFilePath)}: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    ///     Saves a snapshot to the cache.
    /// </summary>
    public void Save(string sourceFilePath, VersionSnapshot snapshot)
    {
        var cachePath = GetCachePath(sourceFilePath);

        var envelope = new CacheEnvelope
        {
            CacheSchemaVersion = SchemaVersion,
            SourceFingerprint = ComputeFingerprint(sourceFilePath),
            CachedAt = DateTimeOffset.UtcNow,
            Snapshot = snapshot
        };

        try
        {
            var json = JsonSerializer.Serialize(envelope, SnapshotCacheJsonContext.Default.CacheEnvelope);
            File.WriteAllText(cachePath, json);
            Interlocked.Increment(ref _stores);
            Logger.Instance.Debug($"[SnapshotCache] Saved cache: {Path.GetFileName(cachePath)}");
        }
        catch (Exception ex)
        {
            Logger.Instance.Warn($"[SnapshotCache] Failed to save cache: {ex.Message}");
        }
    }

    private string GetCachePath(string sourceFilePath)
    {
        var hash = ComputePathHash(sourceFilePath);
        var fileName = Path.GetFileNameWithoutExtension(sourceFilePath);
        return Path.Combine(_cacheDir, $"{fileName}_{hash}.json");
    }

    /// <summary>
    ///     Fingerprint based on file size and last write time.
    /// </summary>
    private static string ComputeFingerprint(string filePath)
    {
        var info = new FileInfo(filePath);
        if (!info.Exists)
        {
            return "missing";
        }

        return $"{info.Length}_{info.LastWriteTimeUtc.Ticks}";
    }

    /// <summary>
    ///     Short hash of the file path for cache file naming.
    /// </summary>
    private static string ComputePathHash(string filePath)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(filePath)));
        return Convert.ToHexString(bytes, 0, 8).ToLowerInvariant();
    }

    internal sealed record CacheEnvelope
    {
        public int CacheSchemaVersion { get; init; }
        public string SourceFingerprint { get; init; } = "";
        public DateTimeOffset CachedAt { get; init; }
        public VersionSnapshot? Snapshot { get; init; }
    }
}
