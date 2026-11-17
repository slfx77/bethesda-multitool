using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.DiscImage;
using BethesdaMultitool.Core.Utils;
using Slfx77.Multitool.Media.Discs;

namespace BethesdaMultitool.Core.Formats.Arena;

/// <summary>
///     The Arena v1.04 Install Utility release read from its floppy images: Disk 1's image anchors it. The release is
///     the one <see cref="ArenaInstallerArchive" /> describes (ARENA.H1..Hn, ARENA.1..n, ARENA.TDS); here its volumes
///     are entries at the roots of the <c>.ima</c> files of the anchor's folder instead of loose files.
///     <para>
///         The rule mirrors the path route's <see cref="ArenaInstallerArchive.ResolveVolumes" />: the anchor's root
///         must hold <c>ARENA.H1</c> or <c>ARENA.1</c>; the images looked at are the anchor first, then the other
///         <c>.ima</c> files of its folder in name order (ignoring case), at most <see cref="MaxImages" /> files TRIED
///         in all (a file that turns out to be no floppy still counts); header volume n is the first of them whose
///         root holds <c>ARENA.Hn</c> and data volume n the first whose root holds <c>ARENA.n</c>, n = 1 upward until
///         one is missing; <c>ARENA.TDS</c> is the first that holds it. Then
///         <see cref="ArenaInstallerArchive.TryReadVolumes" /> decides, the same parse the files take.
///     </para>
///     <para>
///         Images are read one at a time: the anchor stays open (its caller owns it), and each other image is opened
///         once to read its root and once more for each volume it holds, and closed again at once. Peak memory is the
///         path route's: the parts of the data stream and their concatenation (2 x 11,083,470 bytes on the retail set)
///         and the 10,272-byte directory twice; no image is ever read whole.
///     </para>
///     <para>
///         When the set does not open, the anchor lists as a plain floppy and <see cref="TryRead" /> says only what is
///         established. It NAMES what no image holds (<c>notFound</c>) in three cases only: no header volume was
///         found (the names of volume 1, and ARENA.TDS when it is missing too); ARENA.TDS was found nowhere (ARENA.TDS
///         alone); the volumes found hold less than ARENA.TDS declares (the first volume no image holds: on the retail
///         set any missing disk leaves the directory short). Every other failure (a complete set that does not parse,
///         a volume that cannot be read, an image beside the anchor or the folder itself that could not be opened or
///         listed) is <c>unreadable</c> and names nothing; its cause goes to the log at Debug.
///     </para>
/// </summary>
internal static class ArenaFloppySet
{
    /// <summary>The most image files of one folder tried, the anchor included (the path route's bound).</summary>
    internal const int MaxImages = 26;

    /// <summary>Highest volume number looked for (the path route's bound).</summary>
    private const int MaxVolumes = 26;

    /// <summary>The total-size file every release carries once.</summary>
    private const string TotalSizeName = "ARENA.TDS";

    /// <summary>
    ///     Whether an open image's root holds <c>ARENA.H1</c> or <c>ARENA.1</c>, the names a release opens by.
    /// </summary>
    /// <param name="image">An open floppy image.</param>
    /// <returns>True for the anchor of a release.</returns>
    internal static bool IsAnchor(Fat12Image image)
    {
        return FloppyImage.FindAtRoot(image, "ARENA.H1") is not null ||
               FloppyImage.FindAtRoot(image, "ARENA.1") is not null;
    }

    /// <summary>
    ///     Reads the release <paramref name="image" /> anchors, from it and the floppy images beside it.
    /// </summary>
    /// <param name="imagePath">The anchor image's path.</param>
    /// <param name="image">The anchor image, open; the caller owns it and it stays open.</param>
    /// <param name="notFound">
    ///     When the image anchors a release that did not open and what no image holds is established (the type
    ///     remarks): those names; else empty.
    /// </param>
    /// <param name="unreadable">
    ///     True when the image anchors a release that did not open for any other reason (then
    ///     <paramref name="notFound" /> is empty); else false.
    /// </param>
    /// <param name="cancellationToken">Observed between images and by every read.</param>
    /// <returns>The release, or null.</returns>
    internal static ArenaInstallerArchive? TryRead(string imagePath, Fat12Image image,
        out IReadOnlyList<string> notFound, out bool unreadable, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(imagePath);
        ArgumentNullException.ThrowIfNull(image);
        notFound = [];
        unreadable = false;
        if (!IsAnchor(image))
        {
            return null;
        }

        var anchorPath = Path.GetFullPath(imagePath);
        var images = ListImages(anchorPath, image, out var skipped, cancellationToken);
        var headers = new List<ArenaInstallerVolume>();
        var data = new List<ArenaInstallerVolume>();
        var missing = new List<string>();
        for (var volume = 1; volume <= MaxVolumes; volume++)
        {
            var headerName = $"ARENA.H{volume}";
            var dataName = $"ARENA.{volume}";
            var header = Holder(images, headerName);
            var stream = Holder(images, dataName);
            if (header is null || stream is null)
            {
                if (header is null)
                {
                    missing.Add(headerName);
                }

                if (stream is null)
                {
                    missing.Add(dataName);
                }

                break;
            }

            headers.Add(Volume(anchorPath, image, header, headerName, cancellationToken));
            data.Add(Volume(anchorPath, image, stream, dataName, cancellationToken));
        }

        var totalSize = Holder(images, TotalSizeName);

        // An image that could not be opened may hold what is missing: then nothing missing can be named.
        if (skipped.Count > 0 && (headers.Count == 0 || totalSize is null))
        {
            unreadable = true;
            return Declined(anchorPath, string.Join("; ", skipped));
        }

        if (headers.Count == 0)
        {
            if (totalSize is null)
            {
                missing.Add(TotalSizeName);
            }

            notFound = missing;
            return null;
        }

        if (totalSize is null)
        {
            notFound = [TotalSizeName];
            return null;
        }

        string? reason;
        bool directoryShort;
        ArenaInstallerArchive? release;
        try
        {
            reason = ArenaInstallerArchive.TryReadVolumes(anchorPath, headers, data,
                Volume(anchorPath, image, totalSize, TotalSizeName, cancellationToken), out release,
                out directoryShort);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            // A volume that cannot be read is no release (as ArenaInstallerArchive.TryParse treats a file).
            unreadable = true;
            return Declined(anchorPath, e.GetType().Name + ": " + e.Message);
        }

        if (reason is null)
        {
            return release;
        }

        if (directoryShort && skipped.Count == 0 && missing.Count > 0)
        {
            notFound = missing;
            return null;
        }

        unreadable = true;
        return Declined(anchorPath, skipped.Count == 0 ? reason : reason + " (" + string.Join("; ", skipped) + ")");
    }

    /// <summary>Logs at Debug why the set did not open as its installer (the sentence names no cause).</summary>
    private static ArenaInstallerArchive? Declined(string anchorPath, string cause)
    {
        Logger.Instance.Debug("Archive probe: {0}: the Arena floppy set did not open as its installer: {1}",
            anchorPath, cause);
        return null;
    }

    /// <summary>
    ///     The anchor and the other floppy images of its folder (name order, ignoring case; at most
    ///     <see cref="MaxImages" /> files tried in all), each with the short names at its root; and, in
    ///     <paramref name="skipped" />, each file that could not be opened (or the folder, when it could not be
    ///     listed), with its exception's type and message.
    /// </summary>
    private static List<(string Path, HashSet<string> RootNames)> ListImages(string anchorPath, Fat12Image anchor,
        out List<string> skipped, CancellationToken cancellationToken)
    {
        skipped = [];
        var images = new List<(string Path, HashSet<string> RootNames)> { (anchorPath, RootNames(anchor)) };
        if (Path.GetDirectoryName(anchorPath) is not { Length: > 0 } directory)
        {
            return images;
        }

        List<string> siblings;
        try
        {
            siblings = HostPath.EnumerateFiles(directory, "*" + FloppyImage.Extension)
                .Where(path => !string.Equals(Path.GetFullPath(path), anchorPath, StringComparison.OrdinalIgnoreCase))
                .Order(StringComparer.OrdinalIgnoreCase)
                .Take(MaxImages - 1)
                .ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            skipped.Add(directory + ": " + e.GetType().Name + ": " + e.Message);
            return images;
        }

        foreach (var sibling in siblings)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var names = TryReadRootNames(sibling, cancellationToken);
                if (names is not null)
                {
                    images.Add((Path.GetFullPath(sibling), names));
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Not part of the set as far as it can be read; recorded, so nothing it may hold is named.
                skipped.Add(sibling + ": " + e.GetType().Name + ": " + e.Message);
            }
        }

        return images;
    }

    /// <summary>
    ///     Opens a sibling image, reads the short names at its root and closes it before it returns (the using closes
    ///     it on every path, an exception included); null when the file is no floppy.
    /// </summary>
    /// <param name="path">A floppy image beside the anchor.</param>
    /// <param name="cancellationToken">Passed to the reader.</param>
    /// <returns>The root names, or null.</returns>
    private static HashSet<string>? TryReadRootNames(string path, CancellationToken cancellationToken)
    {
        using var image = FloppyImage.TryOpen(path, cancellationToken);
        return image is null ? null : RootNames(image);
    }

    private static HashSet<string> RootNames(Fat12Image image)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in image.Entries)
        {
            if (entry.Directory.Length == 0)
            {
                names.Add(entry.Name);
            }
        }

        return names;
    }

    /// <summary>The path of the first image whose root holds <paramref name="name" />, or null.</summary>
    private static string? Holder(List<(string Path, HashSet<string> RootNames)> images, string name)
    {
        foreach (var (path, rootNames) in images)
        {
            if (rootNames.Contains(name))
            {
                return path;
            }
        }

        return null;
    }

    /// <summary>
    ///     A part read from the root of the image at <paramref name="holder" />: from the open anchor when it is the
    ///     anchor, else from that image opened for this one read and closed again.
    /// </summary>
    private static ArenaInstallerVolume Volume(string anchorPath, Fat12Image anchor, string holder, string name,
        CancellationToken cancellationToken)
    {
        var label = Path.GetFileName(holder) + "/" + name;
        if (string.Equals(holder, anchorPath, StringComparison.OrdinalIgnoreCase))
        {
            return new ArenaInstallerVolume(label, () => ReadAtRoot(anchor, name, cancellationToken));
        }

        return new ArenaInstallerVolume(label, () =>
        {
            using var image = FloppyImage.TryOpen(holder, cancellationToken) ??
                              throw new InvalidDataException(
                                  $"'{Path.GetFileName(holder)}' is no longer a floppy image.");
            return ReadAtRoot(image, name, cancellationToken);
        });
    }

    private static byte[] ReadAtRoot(Fat12Image image, string name, CancellationToken cancellationToken)
    {
        var entry = FloppyImage.FindAtRoot(image, name) ??
                    throw new InvalidDataException($"The image no longer holds {name} at its root.");
        return FloppyImage.ReadEntry(image, entry, cancellationToken);
    }
}
