using System.Security.Cryptography;
using System.Text;

namespace BethesdaMultitool.Core.Assets;

/// <summary>Stat-based cache admission; payload hashes belong to actual-read receipts.</summary>
internal static class AssetCacheIdentity
{
    internal const string Marker = "\u001easset=";
    internal static string PathOf(string key)
    {
        var markerIndex = key.IndexOf(Marker, StringComparison.Ordinal);
        return markerIndex < 0 ? key : key[..markerIndex];
    }

    internal static long? RetrySequence(AssetSelectionReceipt? receipt) =>
        receipt is not null && (receipt.Status == AssetSelectionStatus.Unavailable ||
            receipt.Attempts.Any(static attempt => attempt.Status != "read")) ? receipt.Sequence : null;

    internal static string FromObservation(string key, string identity) =>
        key + Marker + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));

    /// <summary>
    ///     Qualifies <paramref name="key" /> with the stat identity of <paramref name="sourcePath" />, the sibling paths
    ///     its loaders fall back to and the paths of <paramref name="dependencies" />. <paramref name="freshness" /> is how
    ///     recent those stat probes must be; a transient failure's receipt sequence is always read live.
    /// </summary>
    internal static string Qualify(AssetSelectionSession? session, string key, string sourcePath,
        IEnumerable<AssetSelectionReceipt>? dependencies = null,
        AssetProbeFreshness freshness = AssetProbeFreshness.Current)
    {
        if (session is null) return key;
        key = PathOf(key);
        var paths = new List<string> { sourcePath };
        if (new[] { ".tga", ".bmp", ".png", ".jpg", ".jpeg" }.Contains(Path.GetExtension(sourcePath), StringComparer.OrdinalIgnoreCase))
        {
            paths.Add(Path.ChangeExtension(sourcePath, ".dds"));
            paths.Add(Path.ChangeExtension(sourcePath, ".ddx"));
        }
        if (sourcePath.EndsWith(".dds", StringComparison.OrdinalIgnoreCase))
        {
            paths.Add(Path.ChangeExtension(sourcePath, ".ddx"));
            if (sourcePath.EndsWith("_n.dds", StringComparison.OrdinalIgnoreCase))
                paths.Add(sourcePath[..^6] + "_s.ddx");
        }
        if (sourcePath.EndsWith("_n.ddx", StringComparison.OrdinalIgnoreCase))
            paths.Add(sourcePath[..^6] + "_s.ddx");
        var identity = new StringBuilder();
        paths.AddRange((dependencies ?? []).Select(receipt => receipt.RequestedPath));
        foreach (var path in paths.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase))
        {
            identity.Append(session.StatIdentity(path, freshness));
            // A transient failure must be retried even when its file metadata did not change.
            if (RetrySequence(session.LastReceipt(path)) is { } sequence) identity.Append(':').Append(sequence);
        }
        return FromObservation(key, identity.ToString());
    }
}
