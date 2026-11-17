using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.DiscImage;
using BethesdaMultitool.Core.Formats.DiscImage.Chd;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.FileFormat;

/// <summary>
///     Decides whether a file is classic-game content — the <c>ClassicGameData</c> arm of
///     <see cref="FileTypeDetector" />. Classic formats have weak or no magic (Fallout DAT1 has
///     none at all), so identity comes from LOCATION: the file must sit inside a detected classic
///     install (<see cref="ClassicGameLocator" />) AND itself be one of that game's declared
///     artifacts (an archive-glob match or an install marker). The second condition keeps stray
///     files inside an install (manuals, DOSBox binaries) honestly <c>Unknown</c>.
///     <para>
///         It also states the one rule for a disc image that IS an install
///         (<see cref="TryDetectDiscInstall" />), which Explore, <c>render classic-world</c> and
///         <c>stats</c>/<c>list</c>/<c>show</c> all apply.
///     </para>
/// </summary>
internal static class ClassicSourceProbe
{
    /// <summary>
    ///     The disc images that open as an install, as a refusal names them (see
    ///     <see cref="OpensDiscImageAsInstall" />).
    /// </summary>
    private const string DiscInstalls =
        "Fallout: Brotherhood of Steel's discs, the Oblivion PSP UMDs and the Arena CD";

    /// <summary>
    ///     The classic install owning <paramref name="filePath" /> when the file is one of its
    ///     declared artifacts; null otherwise.
    /// </summary>
    public static (GameProfile Profile, string Root)? TryDetect(string filePath)
    {
        if (ClassicGameLocator.DetectRootForFile(filePath) is not { } hit)
        {
            return null;
        }

        string relative;
        try
        {
            relative = Path.GetRelativePath(hit.Root, Path.GetFullPath(filePath));
        }
        catch (Exception e) when (e is ArgumentException or PathTooLongException or NotSupportedException)
        {
            return null;
        }

        return IsDeclaredArtifact(hit.Profile, relative) ? hit : null;
    }

    /// <summary>
    ///     The classic game packaged as a CD/DVD image — Fallout: Brotherhood of Steel ships as one
    ///     PS2 disc AND one original-Xbox disc, the way the J2ME titles ship as one JAR. Null for
    ///     anything that is not such an image, or whose contents match no profile's install markers.
    ///     <para>
    ///         ⚠ <see cref="ClassicGameLocator.DetectFromArchive" /> cannot do this: it reads
    ///         archives with the BCL zip reader, which covers a JAR and nothing else. Mounting an
    ///         ISO needs the format layer, so the walk happens here and only the ENTRY NAMES go back
    ///         to the locator's marker matching.
    ///     </para>
    ///     <para>
    ///         The mount is gated behind a cheap signature check so an ordinary file never pays for
    ///         one — this runs inside <see cref="FileTypeDetector.Detect" />, which is called on
    ///         arbitrary paths. ⚠ That gate is now TWO signatures, either of which admits an image:
    ///         the ISO9660 descriptor (the PS2 disc) and the XDVDFS one (the Xbox disc). An earlier
    ///         revision of this sentence named only ISO9660 and was left behind by the body below.
    ///     </para>
    /// </summary>
    public static GameProfile? TryDetectDiscImage(string filePath)
    {
        // Three gates, any of which admits an image: the ISO9660 signature (the PS2 disc), the
        // XDVDFS one (the Xbox disc), and the CHD magic. ⚠ The Xbox disc happens to carry a STUB
        // ISO9660 descriptor as well, so the first gate alone would in fact let it through — but
        // only by accident, and an Xbox title mastered without that stub would then be invisible
        // here. The XDVDFS check is the honest one for that family.
        // ⚠⚠ The CHD gate is not optional: the corpus stores EVERY optical original compressed, so
        // the raw-byte gates read a container header and match nothing, and each disc-as-install
        // (Brotherhood of Steel on PS2 and Xbox) silently stops being a recognised game. The read
        // is an eight-byte magic, no dearer than the other two, and ArchiveReader below opens the
        // container natively.
        if (!HasIso9660Descriptor(filePath) && !XdvdfsVolume.TryProbe(filePath) && !ChdFile.IsChd(filePath))
        {
            return null;
        }

        try
        {
            using var image = ArchiveReader.Open(filePath);
            return ClassicGameLocator.DetectFromArchiveNames(image.ListFiles().Select(e => e.FullPath));
        }
        catch (Exception e) when (e is IOException or InvalidDataException or NotSupportedException
                                      or UnauthorizedAccessException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    ///     The one rule for a disc image that IS a classic install: the game
    ///     <see cref="TryDetectDiscImage" /> names, when that game's readers open the image itself as
    ///     the install (<see cref="OpensDiscImageAsInstall" />), else the reason the image is refused.
    ///     Explore and <c>render classic-world</c> ask it through
    ///     <c>AssetBrowseSession.DetectInstallFile</c>, and <c>stats</c>, <c>list</c> and
    ///     <c>show</c> through <c>ClassicGameAnalyzer</c>, so an image one of them refuses none of
    ///     them opens, and each gives the same reason.
    ///     <para>
    ///         <see cref="FileTypeDetector" /> still classifies every image the probe names as classic
    ///         data, so <c>stats</c> on a refused image reaches the analyzer and reports this
    ///         reason rather than an unknown file type. <c>video</c> asks
    ///         <see cref="TryDetectDiscImage" /> directly: it needs only the game's identity.
    ///     </para>
    /// </summary>
    /// <param name="filePath">The file.</param>
    /// <returns>
    ///     The game's profile and no refusal; or no profile and the refusal, a clause naming the game
    ///     (<c>a disc image of Daggerfall, whose ...</c>) that each caller completes in its own words;
    ///     or neither, when the file is no disc image whose entries carry a classic game's install
    ///     markers.
    /// </returns>
    public static (GameProfile? Profile, string? Refusal) TryDetectDiscInstall(string filePath)
    {
        if (TryDetectDiscImage(filePath) is not { } disc)
        {
            return (null, null);
        }

        return OpensDiscImageAsInstall(disc.Game)
            ? (disc, null)
            : (null, "a disc image of " + disc.Game + ", whose world adapter and record synthesizers read an " +
                     "install directory, not an image (only " + DiscInstalls + " open as an install)");
    }

    /// <summary>
    ///     Whether <paramref name="game" />'s readers, its record synthesizer and its world adapter,
    ///     open a disc image as the install itself: Fallout: Brotherhood of Steel's (its PS2 and Xbox
    ///     discs), Oblivion PSP's (its UMDs, whose pack they read inside the image through
    ///     <c>OblivionPspPackSource</c>) and Arena's (the v1.07 CD, which its library and the scene
    ///     companions read as the directory it holds, <c>ImageDataRoot</c>). Every other
    ///     game's readers read an install directory, the J2ME and N-Gage titles included: their
    ///     installs are a JAR or a directory, which <see cref="ClassicGameLocator" /> claims before any
    ///     disc probe, and no image of one ships. <c>GameSourceResolver.ResolveDiscImage</c> applies the same rule to
    ///     the entry names it lists once.
    /// </summary>
    internal static bool OpensDiscImageAsInstall(BethesdaGame game)
    {
        return game is BethesdaGame.FalloutBrotherhoodOfSteel or BethesdaGame.OblivionPsp or BethesdaGame.Arena;
    }

    /// <summary>
    ///     Whether the file carries the ISO9660 volume-descriptor signature <c>CD001</c>, which sits
    ///     one byte into sector 16 of every conforming image.
    /// </summary>
    private static bool HasIso9660Descriptor(string filePath)
    {
        const int descriptorOffset = 16 * 2048 + 1;
        try
        {
            using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length < descriptorOffset + 5)
            {
                return false;
            }

            stream.Seek(descriptorOffset, SeekOrigin.Begin);
            Span<byte> signature = stackalloc byte[5];
            return stream.ReadAtLeast(signature, 5, false) == 5 &&
                   signature.SequenceEqual("CD001"u8);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>
    ///     Whether a root-relative path is one of the game's declared artifacts: a match of an archive glob, or a
    ///     marker alternative that is no packed container. A container the profile declares in
    ///     <see cref="GameProfile.ClassicPackedFiles" /> (the Daggerfall 1.0 CD's ARENA2\PACKED.DAT, a marker
    ///     alternative since the 1.0 CD became an install) is not one: opened by itself it stays the archive it is,
    ///     as before.
    /// </summary>
    private static bool IsDeclaredArtifact(GameProfile profile, string relativePath)
    {
        var normalized = relativePath.Replace('/', '\\');

        foreach (var glob in profile.ClassicArchiveGlobs)
        {
            if (GlobMatches(glob, normalized))
            {
                return true;
            }
        }

        foreach (var marker in profile.InstallMarkers)
        {
            foreach (var alternative in marker.Split('|'))
            {
                if (string.Equals(alternative, normalized, StringComparison.OrdinalIgnoreCase)
                    && !IsPackedContainer(profile, alternative))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Whether a root-relative path names a container of the profile's packed files.</summary>
    private static bool IsPackedContainer(GameProfile profile, string relativePath)
    {
        foreach (var packed in profile.ClassicPackedFiles)
        {
            if (string.Equals(packed.Container, relativePath, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Minimal case-insensitive wildcard match: <c>*</c> matches any run of characters (the
    ///     profile globs only ever combine literal path prefixes with <c>*</c>, e.g.
    ///     <c>ARENA2\*.BSA</c> or <c>patch*.dat</c>). Classic two-pointer backtracking, no allocation.
    /// </summary>
    internal static bool GlobMatches(string glob, string path)
    {
        int g = 0, p = 0, starG = -1, starP = -1;

        while (p < path.Length)
        {
            if (g < glob.Length &&
                (glob[g] == '*' || char.ToUpperInvariant(glob[g]) == char.ToUpperInvariant(path[p])))
            {
                if (glob[g] == '*')
                {
                    starG = g++;
                    starP = p;
                }
                else
                {
                    g++;
                    p++;
                }
            }
            else if (starG >= 0)
            {
                g = starG + 1;
                p = ++starP;
            }
            else
            {
                return false;
            }
        }

        while (g < glob.Length && glob[g] == '*')
        {
            g++;
        }

        return g == glob.Length;
    }
}
