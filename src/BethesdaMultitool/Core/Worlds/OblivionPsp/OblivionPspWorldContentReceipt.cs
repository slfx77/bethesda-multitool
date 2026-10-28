using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>A compact receipt of bytes already read by the world catalog; never owns a payload buffer.</summary>
/// <param name="Name">The dependency's entry name, or requested name when missing.</param>
/// <param name="Index">Its directory occurrence, or -1 when missing.</param>
/// <param name="Offset">Its directory extent start, or -1 when missing.</param>
/// <param name="Length">Its declared extent length, or -1 when missing.</param>
/// <param name="ReadLength">The length actually read, or zero when missing.</param>
/// <param name="Sha256">The digest of those exact bytes, or empty when missing.</param>
/// <param name="Outcome">Invariant read, malformed or missing classification; never a diagnostic sentence.</param>
internal sealed record OblivionPspWorldContentReceipt(string Name, int Index, long Offset, long Length,
    int ReadLength, string Sha256, string Outcome)
{
    /// <summary>Hashes the existing parser input without copying it or reopening the source.</summary>
    public static OblivionPspWorldContentReceipt Read(OblivionPspArchiveEntry entry, ReadOnlySpan<byte> bytes) =>
        new(entry.Name, entry.Index, entry.Offset, entry.Size, bytes.Length,
            Convert.ToHexStringLower(SHA256.HashData(bytes)), "read");

    /// <summary>Records an absent dependency without inventing bytes for it.</summary>
    public static OblivionPspWorldContentReceipt Missing(string name) =>
        new(name, -1, -1, -1, 0, string.Empty, "missing");

    /// <summary>Refuses a geometry reread that differs from the catalog snapshot used by its thumbnail identity.</summary>
    /// <exception cref="InvalidDataException">The dependency changed and the caller must reload the world source.</exception>
    public void RequireSameContent(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != ReadLength ||
            !string.Equals(Sha256, Convert.ToHexStringLower(SHA256.HashData(bytes)), StringComparison.Ordinal))
        {
            throw new InvalidDataException("The world dependency '" + Name +
                "' changed after catalog creation; reload the world source.");
        }
    }
}
