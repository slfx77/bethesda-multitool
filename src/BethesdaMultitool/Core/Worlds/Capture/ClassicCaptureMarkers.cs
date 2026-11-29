using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Scene;

namespace BethesdaMultitool.Core.Worlds.Capture;

/// <summary>One install marker a capture hashed: a file, an image member, or the marker entry with a note.</summary>
/// <param name="Path">
///     The file; for an image member the image's full path, a separator and the member's path in the host's separators
///     (the convention of <c>OblivionPspPackSource.PackPath</c>), so its path relative to the install root is the tree's;
///     or the marker entry when none of its alternatives exists.
/// </param>
/// <param name="Length">The file's or member's length, or zero.</param>
/// <param name="Sha256">The digest, or null with a note.</param>
/// <param name="Note">Why there is no digest.</param>
/// <param name="ImageMember">The member's path inside the image, with '/' separators, or null for a host file.</param>
internal sealed record ClassicCaptureMarker(string Path, long Length, string? Sha256, string? Note,
    string? ImageMember = null);

/// <summary>
///     Hashes the install markers that identified a classic game under a capture's install root, and proves them unchanged
///     before the capture publishes (psp-zone-export). Moved out of the Windows capture so it runs headless.
/// </summary>
/// <remarks>
///     <para>
///         <b>A directory root</b>: per marker entry, the first of its <c>|</c>-separated alternatives that exists as a
///         file under the root, its length, and its SHA-256 when the length is within the bound, else a note.
///     </para>
///     <para>
///         <b>A disc image root</b> (<see cref="SceneDiscImage.IsDiscImage" />: the Oblivion PSP UMDs, the Brotherhood of
///         Steel discs, the Arena v1.07 CD): the image is mounted once and, per marker entry, the first alternative the image
///         holds (<c>ArchiveHandle.FindEntry</c>: either separator, names compared without regard to case, as the pack is
///         found inside a UMD) is hashed through the image's window over the member (<c>Backend.OpenRead</c>), its path
///         recorded as the image's path, a separator and the member's path, so a receipt's relative input path is the
///         tree's (<c>PSP_GAME\PARAM.SFO</c>) and an image capture compares with a tree capture of the same build input by
///         input (owner call O-3: the members, not the image file). Before psp-zone-export an image root hashed no input
///         (every marker read as absent under the root).
///     </para>
///     <para>
///         <b>A J2ME JAR root</b> (travels-3d: a JAR whose entry names <see cref="ClassicGameLocator.DetectFromArchive" />
///         matches a game's markers, the JAR being the install): hashed as an image root, its markers being JAR
///         entries, so a JAR capture's relative input paths and digests are those of the folder it was unpacked into.
///         Before travels-3d a JAR root hashed no input.
///     </para>
///     <para>
///         Anything else: every marker is absent under the opened root, as before.
///     </para>
/// </remarks>
internal static class ClassicCaptureMarkers
{
    /// <summary>The note of a marker entry none of whose alternatives exists under the root.</summary>
    public const string AbsentNote = "absent under the opened root";

    /// <summary>Hashes the markers (see the type remarks).</summary>
    /// <param name="installMarkers">The profile's marker entries, alternatives separated by <c>|</c>.</param>
    /// <param name="installRoot">The opened install root: a directory, a disc image or a J2ME JAR.</param>
    /// <param name="opener">Mounts a disc image.</param>
    /// <param name="maximumBytes">The largest marker hashed; a longer one gets a note.</param>
    /// <param name="cancellationToken">Cancels hashing.</param>
    /// <returns>One record per marker entry.</returns>
    public static async Task<IReadOnlyList<ClassicCaptureMarker>> HashAsync(IReadOnlyList<string> installMarkers,
        string installRoot, IArchiveOpener opener, long maximumBytes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(installMarkers);
        ArgumentException.ThrowIfNullOrWhiteSpace(installRoot);
        ArgumentNullException.ThrowIfNull(opener);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumBytes);
        if (Directory.Exists(installRoot))
        {
            return await HashDirectoryAsync(installMarkers, installRoot, maximumBytes, cancellationToken)
                .ConfigureAwait(false);
        }

        if (File.Exists(installRoot) &&
            (SceneDiscImage.IsDiscImage(installRoot) || ClassicGameLocator.DetectFromArchive(installRoot) is not null))
        {
            return await HashImageAsync(installMarkers, Path.GetFullPath(installRoot), opener, maximumBytes,
                cancellationToken).ConfigureAwait(false);
        }

        return installMarkers.Select(static marker => new ClassicCaptureMarker(marker, 0, null, AbsentNote)).ToArray();
    }

    /// <summary>Proves every hashed marker still has its digest.</summary>
    /// <param name="markers">The markers <see cref="HashAsync" /> returned.</param>
    /// <param name="opener">Mounts a disc image again for its members.</param>
    /// <param name="maximumBytes">The bound the markers were hashed under.</param>
    /// <param name="cancellationToken">Cancels hashing.</param>
    /// <returns>Completion only if every digested marker still has its digest.</returns>
    /// <exception cref="IOException">A marker's bytes changed, or a member is gone.</exception>
    public static async Task VerifyUnchangedAsync(IReadOnlyList<ClassicCaptureMarker> markers, IArchiveOpener opener,
        long maximumBytes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(markers);
        ArgumentNullException.ThrowIfNull(opener);
        ArchiveHandle? image = null;
        try
        {
            foreach (var marker in markers)
            {
                if (marker.Sha256 is not { } expected)
                {
                    continue;
                }

                string actual;
                if (marker.ImageMember is { } member)
                {
                    image ??= opener.Open(ImagePath(marker));
                    var entry = image.FindEntry(member) ??
                                throw new IOException("Install marker '" + marker.Path + "' is gone from its image.");
                    if (entry.Size <= 0 || entry.Size > maximumBytes)
                    {
                        throw new IOException("Install marker '" + marker.Path + "' changed length during capture.");
                    }

                    await using var stream = image.Backend.OpenRead(entry);
                    actual = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken)
                        .ConfigureAwait(false));
                }
                else
                {
                    await using var stream = OpenBounded(marker.Path, maximumBytes);
                    actual = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken)
                        .ConfigureAwait(false));
                }

                if (!string.Equals(actual, expected, StringComparison.Ordinal))
                {
                    throw new IOException("Install marker bytes changed during capture: '" + marker.Path + "'.");
                }
            }
        }
        finally
        {
            image?.Dispose();
        }
    }

    private static async Task<IReadOnlyList<ClassicCaptureMarker>> HashDirectoryAsync(IReadOnlyList<string> markers,
        string root, long maximumBytes, CancellationToken cancellationToken)
    {
        var hashed = new List<ClassicCaptureMarker>(markers.Count);
        // One record a file: two entries can resolve to the same file (Daggerfall's MAPS.BSA|TEXT.RSC and
        // MAPS.BSA|FALL.EXE on a retail install, DF-DEMO-DETECT), and a receipt lists each file once, as it did
        // before those entries existed.
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var marker in markers)
        {
            string? path = null;
            foreach (var alternative in marker.Split('|'))
            {
                var candidate = Path.Combine(root, alternative);
                if (!File.Exists(candidate))
                {
                    continue;
                }

                path = candidate;
                break;
            }

            if (path is null)
            {
                hashed.Add(new ClassicCaptureMarker(marker, 0, null, AbsentNote));
                continue;
            }

            if (!seen.Add(path))
            {
                continue;
            }

            var length = new FileInfo(path).Length;
            if (length > maximumBytes)
            {
                hashed.Add(new ClassicCaptureMarker(path, length, null, BoundNote(maximumBytes)));
                continue;
            }

            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            var hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
            hashed.Add(new ClassicCaptureMarker(path, length, Convert.ToHexStringLower(hash), null));
        }

        return hashed;
    }

    private static async Task<IReadOnlyList<ClassicCaptureMarker>> HashImageAsync(IReadOnlyList<string> markers,
        string image, IArchiveOpener opener, long maximumBytes, CancellationToken cancellationToken)
    {
        var hashed = new List<ClassicCaptureMarker>(markers.Count);
        using var handle = opener.Open(image);
        // One record a member, as HashDirectoryAsync keeps one a file.
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var marker in markers)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ClassicCaptureMarker? found = null;
            var duplicate = false;
            foreach (var alternative in marker.Split('|'))
            {
                var member = alternative.Replace('\\', '/');
                if (handle.FindEntry(member) is not { } entry)
                {
                    continue;
                }

                if (!seen.Add(member))
                {
                    duplicate = true;
                    break;
                }

                var path = image + System.IO.Path.DirectorySeparatorChar +
                           member.Replace('/', System.IO.Path.DirectorySeparatorChar);
                if (entry.Size > maximumBytes)
                {
                    found = new ClassicCaptureMarker(path, entry.Size, null, BoundNote(maximumBytes), member);
                    break;
                }

                await using var stream = handle.Backend.OpenRead(entry);
                var hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
                found = new ClassicCaptureMarker(path, entry.Size, Convert.ToHexStringLower(hash), null, member);
                break;
            }

            if (!duplicate)
            {
                hashed.Add(found ?? new ClassicCaptureMarker(marker, 0, null, AbsentNote));
            }
        }

        return hashed;
    }

    /// <summary>The image a member's recorded path names: the path less the member's.</summary>
    private static string ImagePath(ClassicCaptureMarker marker)
    {
        var member = marker.ImageMember!.Replace('/', System.IO.Path.DirectorySeparatorChar);
        return marker.Path[..(marker.Path.Length - member.Length - 1)];
    }

    private static string BoundNote(long maximumBytes)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"larger than the {maximumBytes / (1024 * 1024)} MiB hash bound");
    }

    /// <summary>Opens a nonempty bounded file read-only.</summary>
    private static FileStream OpenBounded(string path, long maximumBytes)
    {
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        try
        {
            if (stream.Length is <= 0 || stream.Length > maximumBytes)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"'{path}' exceeds the nonempty {maximumBytes}-byte capture admission."));
            }

            return stream;
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }
}
