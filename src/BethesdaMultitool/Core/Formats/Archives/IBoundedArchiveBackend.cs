namespace BethesdaMultitool.Core.Formats.Archives;

/// <summary>Extraction that bounds stored and decoded payloads inside the owning archive backend.</summary>
internal interface IBoundedArchiveBackend : IArchiveBackend
{
    /// <summary>Reads an entry while enforcing the limit before storing or expanding bytes beyond it.</summary>
    /// <param name="entry">An entry produced by this backend.</param>
    /// <param name="maximumBytes">The nonnegative limit for each stored or decoded form, in bytes.</param>
    /// <returns>The decoded payload within the requested limit.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The limit is negative.</exception>
    /// <exception cref="InvalidDataException">The stored or decoded payload exceeds the limit.</exception>
    byte[] ExtractBounded(ArchiveEntry entry, int maximumBytes);
}
