using BethesdaMultitool.Core.Formats.DiscImage;
using BethesdaMultitool.Core.Formats.DiscImage.Chd;

namespace BethesdaMultitool.Core.Modeling.Scene;

/// <summary>
///     Recognizes the disc images the <c>scene</c> command opens as containers (BoS level plan, slice S4: "extend
///     BethesdaModelWorkflow.IsArchive / SceneArchiveSource to disc images for the scene command"; slice S5: the Xbox
///     disc): a <c>.iso</c> carrying the ISO 9660 volume descriptor signature, a <c>.iso</c> or <c>.xiso</c> carrying
///     the XDVDFS volume descriptor (an original Xbox disc, <see cref="XdvdfsVolume.TryProbe" />), or a <c>.chd</c>
///     carrying MAME's v5 header (read natively by the archive layer, which mounts a DVD-shaped one holding XDVDFS as
///     the Xbox disc). The Fallout: Brotherhood of Steel PS2 disc is <c>FALLOUTBOS.iso</c> where it is staged and the
///     corpus CHD otherwise; the Xbox disc is a trimmed XDVDFS image, stored as a CHD. Only the <c>scene</c> command uses
///     this; <c>mesh</c>'s archive kinds are unchanged.
/// </summary>
/// <remarks>
///     <para>
///         The extension selects which signature is checked, and the signature decides: a file named <c>.iso</c> with
///         neither descriptor, <c>.xiso</c> without the XDVDFS one, or <c>.chd</c> without the header, is not a container.
///         The ISO 9660 descriptor sits one byte into sector 16 of a 2,048-byte-sector image (the gate
///         <c>ClassicSourceProbe</c> applies to the same disc); the XDVDFS descriptor is the magic at <c>0x10000</c> of the
///         game partition, repeated at the end of that sector.
///     </para>
///     <para>
///         ⚑ Checked, not assumed (slice S5): the archive probe chain (<c>ArchiveProbe</c>) tries XDVDFS before ISO 9660,
///         so the retail Xbox image, which also carries a STUB ISO 9660 descriptor with an empty root, mounts as XDVDFS
///         with its 491 files (<c>XdvdfsRetailTests</c>); its CHD mounts the same way. Before slice S5 this gate admitted
///         that image only through the stub; an XDVDFS image without one (a <c>.xiso</c>, or a dump that drops the stub)
///         is admitted by its own descriptor now.
///     </para>
/// </remarks>
internal static class SceneDiscImage
{
    /// <summary>The disc-image kinds, for usage messages.</summary>
    public const string Kinds = "a disc image (.iso, .xiso, .chd)";

    /// <summary>The offset of the ISO 9660 signature: one byte into sector 16 of 2,048-byte sectors.</summary>
    private const int DescriptorOffset = 16 * 2048 + 1;

    /// <summary>Whether <paramref name="path" /> is a disc image the scene command opens as a container.</summary>
    /// <param name="path">A file path.</param>
    /// <returns>
    ///     True for a <c>.iso</c> with the ISO 9660 or the XDVDFS descriptor, a <c>.xiso</c> with the XDVDFS descriptor,
    ///     or a <c>.chd</c> with a v5 header.
    /// </returns>
    public static bool IsDiscImage(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var extension = Path.GetExtension(path);
        if (string.Equals(extension, ".chd", StringComparison.OrdinalIgnoreCase))
        {
            return File.Exists(path) && ChdFile.IsChd(path);
        }

        if (string.Equals(extension, ".xiso", StringComparison.OrdinalIgnoreCase))
        {
            return File.Exists(path) && XdvdfsVolume.TryProbe(path);
        }

        return string.Equals(extension, ".iso", StringComparison.OrdinalIgnoreCase) && File.Exists(path) &&
               (HasIso9660Descriptor(path) || XdvdfsVolume.TryProbe(path));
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
