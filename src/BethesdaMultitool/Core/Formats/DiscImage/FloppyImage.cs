using Slfx77.Multitool.Media.Discs;

namespace BethesdaMultitool.Core.Formats.DiscImage;

/// <summary>
///     Recognizes a FAT12 floppy image (<c>.ima</c>) for Shared's reader, <see cref="Fat12Image" />. A floppy image has
///     no magic, so the claim is exact arithmetic first and the reader second: the extension is <c>.ima</c> (never
///     <c>.img</c>, which is the picture format of Arena and Daggerfall), the length is one of the five standard
///     formatted floppy sizes, and then the reader checks the boot sector, the FAT copies and every live chain. An
///     <see cref="InvalidDataException" /> from it, the type it documents for an image that is no complete FAT12
///     volume, means "not a floppy", and the next step of the archive probe decides. Every other exception passes
///     through: a cancellation, and an I/O error on a file the user chose, which is reported as any archive's is.
///     <para>
///         The reader keeps the image open (<see cref="Fat12Image" /> owns one read handle) and every entry stream
///         borrows it, so the image must outlive the streams: <see cref="ReadEntry" /> reads an entry to its end and
///         closes its stream before it returns, and no entry stream leaves this class.
///     </para>
/// </summary>
internal static class FloppyImage
{
    /// <summary>The one extension a floppy image is tried for, compared ignoring case.</summary>
    internal const string Extension = ".ima";

    /// <summary>
    ///     The formatted sizes of the standard PC floppies: 360 KB, 720 KB, 1.2 MB, 1.44 MB and 2.88 MB (the eight
    ///     Arena v1.04 images are 1,474,560 bytes each).
    /// </summary>
    private static readonly long[] StandardLengths = [368_640, 737_280, 1_228_800, 1_474_560, 2_949_120];

    /// <summary>
    ///     Whether a file is worth handing to the reader: a <c>.ima</c> whose length is a standard floppy size. Reads
    ///     the file's length only.
    /// </summary>
    /// <param name="path">A file path.</param>
    /// <returns>True for an existing <c>.ima</c> of a standard floppy length.</returns>
    internal static bool IsCandidate(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!string.Equals(Path.GetExtension(path), Extension, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var file = new FileInfo(path);
        return file.Exists && Array.IndexOf(StandardLengths, file.Length) >= 0;
    }

    /// <summary>
    ///     Opens a candidate (<see cref="IsCandidate" />) through the reader, or null when it is no candidate or the
    ///     reader finds no FAT12 volume in it (<see cref="InvalidDataException" />). The caller owns the image.
    /// </summary>
    /// <param name="path">A file path.</param>
    /// <param name="cancellationToken">Passed to the reader's metadata scan; a cancellation is not swallowed.</param>
    /// <returns>The open image, which the caller disposes, or null.</returns>
    internal static Fat12Image? TryOpen(string path, CancellationToken cancellationToken)
    {
        if (!IsCandidate(path))
        {
            return null;
        }

        try
        {
            return Fat12Image.Open(path, cancellationToken);
        }
        catch (InvalidDataException)
        {
            // The reader's documented refusal of an image that is no complete FAT12 volume: not a floppy.
            return null;
        }
    }

    /// <summary>
    ///     Reads one entry whole: exactly its declared length (the reader never exposes cluster slack), through an
    ///     entry stream that is closed before this returns.
    /// </summary>
    /// <param name="image">The open image the entry belongs to.</param>
    /// <param name="entry">An entry of <paramref name="image" />'s <see cref="Fat12Image.Entries" />.</param>
    /// <param name="cancellationToken">Observed by every read of the entry stream.</param>
    /// <returns>The entry's bytes.</returns>
    internal static byte[] ReadEntry(Fat12Image image, Fat12Entry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(entry);
        var bytes = new byte[entry.Length];
        using var stream = image.OpenEntry(entry, cancellationToken);
        stream.ReadExactly(bytes);
        return bytes;
    }

    /// <summary>
    ///     The entry at the image's root whose short name is <paramref name="name" /> (ignoring case), or null.
    /// </summary>
    /// <param name="image">The open image.</param>
    /// <param name="name">A DOS short name such as <c>ARENA.H1</c>.</param>
    /// <returns>The first such entry in the image's authored order, or null.</returns>
    internal static Fat12Entry? FindAtRoot(Fat12Image image, string name)
    {
        ArgumentNullException.ThrowIfNull(image);
        foreach (var entry in image.Entries)
        {
            if (entry.Directory.Length == 0 && string.Equals(entry.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return entry;
            }
        }

        return null;
    }
}
