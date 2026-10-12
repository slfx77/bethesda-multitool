using BethesdaMultitool.Core.Formats.DiscImage.Chd;

namespace BethesdaMultitool.Core.Modeling.Scene;

/// <summary>
///     Recognizes the disc images the <c>scene</c> command opens as containers (BoS level plan, slice S4: "extend
///     BethesdaModelWorkflow.IsArchive / SceneArchiveSource to disc images for the scene command"): a <c>.iso</c> carrying
///     the ISO 9660 volume descriptor signature, or a <c>.chd</c> carrying MAME's v5 header (read natively by the archive
///     layer). The Fallout: Brotherhood of Steel PS2 disc is both: <c>FALLOUTBOS.iso</c> where it is staged, the corpus CHD
///     otherwise. Only the <c>scene</c> command uses this; <c>mesh</c>'s archive kinds are unchanged.
/// </summary>
/// <remarks>
///     The extension selects which signature is checked, and the signature decides: a file named <c>.iso</c> without the
///     descriptor, or <c>.chd</c> without the header, is not a container. The descriptor sits one byte into sector 16 of a
///     2,048-byte-sector image (the gate <c>ClassicSourceProbe</c> applies to the same disc).
/// </remarks>
internal static class SceneDiscImage
{
    /// <summary>The disc-image kinds, for usage messages.</summary>
    public const string Kinds = "a disc image (.iso, .chd)";

    /// <summary>The offset of the ISO 9660 signature: one byte into sector 16 of 2,048-byte sectors.</summary>
    private const int DescriptorOffset = 16 * 2048 + 1;

    /// <summary>Whether <paramref name="path" /> is a disc image the scene command opens as a container.</summary>
    /// <param name="path">A file path.</param>
    /// <returns>True for a <c>.iso</c> with the ISO 9660 signature or a <c>.chd</c> with a v5 header.</returns>
    public static bool IsDiscImage(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var extension = Path.GetExtension(path);
        if (string.Equals(extension, ".chd", StringComparison.OrdinalIgnoreCase))
        {
            return File.Exists(path) && ChdFile.IsChd(path);
        }

        return string.Equals(extension, ".iso", StringComparison.OrdinalIgnoreCase) && File.Exists(path) &&
               HasIso9660Descriptor(path);
    }

    private static bool HasIso9660Descriptor(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length < DescriptorOffset + 5)
            {
                return false;
            }

            stream.Seek(DescriptorOffset, SeekOrigin.Begin);
            Span<byte> signature = stackalloc byte[5];
            return stream.ReadAtLeast(signature, 5, false) == 5 && signature.SequenceEqual("CD001"u8);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
    }
}
