using BethesdaMultitool.Core.Assets;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     Compares mesh admission keys by their stem: the key without the asset stat digest that
///     <see cref="AssetCacheIdentity.Qualify" /> appends (the marker and its 64 lowercase hex characters). Two keys of
///     one path, appearance, flame mode and combined origin whose source files changed between them have equal stems
///     (FO76-REFS-MOTION C.10). Case-insensitive like the demand's own comparer; allocates nothing.
/// </summary>
internal sealed class AdmissionKeyStemComparer : IEqualityComparer<string>
{
    /// <summary>Length of the SHA-256 hex digest that follows the marker.</summary>
    internal const int DigestLength = 64;

    private AdmissionKeyStemComparer()
    {
    }

    /// <summary>Gets the shared instance.</summary>
    internal static AdmissionKeyStemComparer Instance { get; } = new();

    /// <summary>Tests whether two keys have the same stem, ignoring case.</summary>
    /// <param name="x">First key.</param>
    /// <param name="y">Second key.</param>
    /// <returns>Whether both stems are equal.</returns>
    public bool Equals(string? x, string? y)
    {
        if (ReferenceEquals(x, y))
        {
            return true;
        }
        if (x is null || y is null)
        {
            return false;
        }
        Split(x, out var xHead, out var xTail);
        Split(y, out var yHead, out var yTail);
        return xHead.Equals(yHead, StringComparison.OrdinalIgnoreCase) &&
               xTail.Equals(yTail, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Hashes a key's stem, ignoring case.</summary>
    /// <param name="obj">The key.</param>
    /// <returns>The stem's hash.</returns>
    public int GetHashCode(string obj)
    {
        ArgumentNullException.ThrowIfNull(obj);
        Split(obj, out var head, out var tail);
        return HashCode.Combine(
            string.GetHashCode(head, StringComparison.OrdinalIgnoreCase),
            string.GetHashCode(tail, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Splits a key around its marker and digest; a key without them is all head.</summary>
    /// <param name="key">The key.</param>
    /// <param name="head">The part before the marker.</param>
    /// <param name="tail">The part after the digest.</param>
    private static void Split(string key, out ReadOnlySpan<char> head, out ReadOnlySpan<char> tail)
    {
        var index = key.IndexOf(AssetCacheIdentity.Marker, StringComparison.Ordinal);
        var end = index + AssetCacheIdentity.Marker.Length + DigestLength;
        if (index < 0 || end > key.Length)
        {
            head = key.AsSpan();
            tail = ReadOnlySpan<char>.Empty;
            return;
        }
        head = key.AsSpan(0, index);
        tail = key.AsSpan(end);
    }
}
