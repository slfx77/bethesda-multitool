using System.Globalization;
using BethesdaMultitool.Core.Formats.RenderWare;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using Slfx77.Multitool.Core.Documents;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The rasters of an Oblivion PSP loose texture dictionary member as pictures. A member of a <c>GR.ARC</c> layer named
///     <c>NAME.txd</c> is one whole RenderWare <c>0x16</c> texture dictionary chunk
///     (<see cref="OblivionPspMemberShape.LooseDictionary" />; the June 2006 build holds five by the member census, no other
///     build one). The Assets tree lists such a member as a texture by its name and its layer, with no read
///     (<see cref="IsPackDictionary" />), and the picture decode (<see cref="AssetImageDecoding" />) hands it here before
///     its whole-file read: one frame per raster in stored order, each the raster's base level, carrying the raster's
///     exact name as its label (the preview pane does not show frame labels).
/// </summary>
/// <remarks>
///     <para>
///         Bounds, checked before the bytes are held: a member listed larger than
///         <see cref="OblivionPspWorldZone.MaximumDictionaryBytes" /> (the zone path's own dictionary bound) is not read
///         and is declined with its reason; any other is read through the file system's bounded read under that bound, so it is
///         never read whole, and a read that falls through to another layer's copy is refused (those bytes would be
///         another file). Each raster decodes under <see cref="OblivionPspWorldTextures.MaximumDecodedBytes" /> and the
///         rasters of one member together under <see cref="MaximumDecodedBytes" />, both counted with the raster
///         decoder's own conservative admission (eight RGBA bytes per byte of the raster structure,
///         <see cref="RwPspTextureDictionaryRaster.TryDecode" />).
///     </para>
///     <para>
///         A raster that does not decode is skipped and named in the decode's diagnostic, at most
///         <see cref="MaximumNamesListed" /> names and then a count; a member with no raster that decodes returns the
///         diagnostic alone. Pixels are the decoder's (<see cref="RwPspTexture" />: unswizzled, a CLUT entry's four bytes
///         copied as stored, so its first byte is red).
///     </para>
/// </remarks>
internal static class OblivionPspDictionaryImages
{
    /// <summary>
    ///     The conservative decoding admission of all the rasters of one member together: four times one raster's bound.
    ///     No member of the June 2006 pack is over 4 MiB (Measured, the member census of the six builds), so one member
    ///     admits at most 32 MiB (Inferred).
    /// </summary>
    internal const long MaximumDecodedBytes = 256L * 1024 * 1024;

    /// <summary>The most skipped rasters the diagnostic names before it gives the count of the rest.</summary>
    internal const int MaximumNamesListed = 8;

    /// <summary>The resource key of the reason a member listed over the dictionary bound has no picture.</summary>
    internal const string OverBoundKey = "AssetGallery_PspDictionaryOverBound";

    /// <summary>The resource key of the reason a member that does not read as one dictionary has no picture.</summary>
    internal const string UnreadKey = "AssetGallery_PspDictionaryUnread";

    /// <summary>The resource key of the reason a dictionary that declares no raster has no picture.</summary>
    internal const string EmptyKey = "AssetGallery_PspDictionaryEmpty";

    /// <summary>The resource key that counts and names the rasters that did not decode, all of them listed.</summary>
    internal const string RastersUndecodedKey = "AssetGallery_PspDictionaryRastersUndecoded";

    /// <summary>The resource key that counts the rasters that did not decode, names the first and counts the rest.</summary>
    internal const string RastersUndecodedMoreKey = "AssetGallery_PspDictionaryRastersUndecodedMore";

    /// <summary>The raster decoder's admission: RGBA bytes reserved per byte of the raster structure.</summary>
    private const int RgbaBytesPerStructureByte = 8;

    /// <summary>The reason given when a reader returns none.</summary>
    private const string NoReasonStated = "no reason stated";

    /// <summary>
    ///     Whether a listed entry is a pack member named <c>NAME.txd</c>: its virtual path has no separator (a build tree
    ///     mounts GR.ARC at the tree root) and ends with <see cref="OblivionPspWorldInstall.DictionaryExtension" />,
    ///     ignoring case, and its layer is the pack (<see cref="OblivionPspMemberCatalog.IsPackLayer" />). No byte is read.
    /// </summary>
    /// <param name="virtualPath">The entry's virtual path.</param>
    /// <param name="layerSource">The label of the layer that lists it, or null.</param>
    /// <returns>Whether the entry is a loose dictionary member of the pack.</returns>
    internal static bool IsPackDictionary(string virtualPath, string? layerSource)
    {
        ArgumentNullException.ThrowIfNull(virtualPath);
        return virtualPath.AsSpan().IndexOfAny('\\', '/') < 0 &&
               virtualPath.EndsWith(OblivionPspWorldInstall.DictionaryExtension, StringComparison.OrdinalIgnoreCase) &&
               OblivionPspMemberCatalog.IsPackLayer(layerSource);
    }

    /// <summary>
    ///     Whether a node takes this decode: a texture node of a pack dictionary member (<see cref="IsPackDictionary" />).
    /// </summary>
    /// <param name="node">Any node.</param>
    /// <returns>Whether the node is a loose dictionary member the tree listed as a texture.</returns>
    internal static bool IsCandidate(AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.Kind == AssetNodeKind.Texture && IsPackDictionary(node.VirtualPath, node.Source);
    }

    /// <summary>
    ///     Reads a loose dictionary member under the dictionary bound and decodes its rasters (see the type remarks). A
    ///     member listed over the bound is declined with its reason without a read; null when the node is no candidate, the
    ///     member is absent or unreadable, or the bytes came from another layer than the one that lists it.
    /// </summary>
    /// <param name="session">The opened source the node belongs to.</param>
    /// <param name="node">The node.</param>
    /// <param name="maximumDecodedBytes">
    ///     The decoding admission of all the rasters together (<see cref="MaximumDecodedBytes" /> for the Assets pane).
    /// </param>
    /// <param name="cancellationToken">Observed before the read and before each raster.</param>
    /// <returns>The frames, the diagnostic alone, or null.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken" /> was signaled.</exception>
    internal static AssetImageDecoding.ImageDecode? TryDecode(AssetBrowseSession session, AssetNode node,
        long maximumDecodedBytes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumDecodedBytes);
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsCandidate(node))
        {
            return null;
        }

        if (node.Size > OblivionPspWorldZone.MaximumDictionaryBytes)
        {
            // A decline, as a movie over the poster ceiling is: the member was not tried. The bound is handed over as a
            // number, which the text formats in the display culture.
            return new AssetImageDecoding.ImageDecode(Array.Empty<AssetImageFrame>(), null, null)
            {
                Diagnostic = DocumentText.Resource(OverBoundKey, OblivionPspWorldZone.MaximumDictionaryBytes),
                Declined = true
            };
        }

        try
        {
            var read = session.FileSystem.TryReadAllBytesBounded(node.VirtualPath,
                OblivionPspWorldZone.MaximumDictionaryBytes);
            if (read is null || !string.Equals(read.Entry.Source, node.Source, StringComparison.Ordinal))
            {
                return null;
            }

            var origin = new RwPspTextureDictionaryOrigin(node.Source, 0, node.Name, 0, read.Data.Length, 0, 0,
                node.Name);
            var dictionary = RwPspTextureDictionaryReader.TryRead(read.Data, origin,
                OblivionPspWorldZone.MaximumDictionaryBytes, out var error);
            return dictionary is null
                ? Stated(DocumentText.Resource(UnreadKey, error ?? NoReasonStated))
                : Frames(dictionary, maximumDecodedBytes, cancellationToken);
        }
        catch (Exception e) when (e is InvalidDataException or NotSupportedException or IOException or ArgumentException)
        {
            // As every other picture in the gallery: one member that will not decode must not take out the whole view.
            return null;
        }
    }

    /// <summary>The label of a raster's frame: its exact name, else "raster" and its ordinal.</summary>
    /// <param name="raster">The raster.</param>
    /// <returns>The label.</returns>
    private static string FrameLabel(RwPspTextureDictionaryRaster raster)
    {
        return string.IsNullOrEmpty(raster.ExactName)
            ? "raster " + raster.Ordinal.ToString(CultureInfo.InvariantCulture)
            : raster.ExactName;
    }

    /// <summary>Decodes every raster that fits the admission, in stored order (see the type remarks).</summary>
    /// <param name="dictionary">The dictionary.</param>
    /// <param name="maximumDecodedBytes">The admission of all the rasters together.</param>
    /// <param name="cancellationToken">Observed before each raster.</param>
    /// <returns>The frames with the skipped rasters named, or the diagnostic alone.</returns>
    private static AssetImageDecoding.ImageDecode Frames(RwPspTextureDictionary dictionary, long maximumDecodedBytes,
        CancellationToken cancellationToken)
    {
        var frames = new List<AssetImageFrame>(dictionary.Rasters.Count);
        var skipped = new List<string>(MaximumNamesListed);
        var skippedCount = 0;
        var remaining = maximumDecodedBytes;
        // Bound: the dictionary's rasters, at most 65,535 (the reader requires the count of the low 16 bits of the
        // dictionary's structure word); at most MaximumNamesListed texts are kept.
        foreach (var raster in dictionary.Rasters)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var label = FrameLabel(raster);
            var texture = raster.TryDecode(Math.Min(OblivionPspWorldTextures.MaximumDecodedBytes, remaining),
                out var rasterError);
            if (texture is null)
            {
                skippedCount++;
                if (skipped.Count < MaximumNamesListed)
                {
                    skipped.Add(label + ": " + (rasterError ?? NoReasonStated));
                }

                continue;
            }

            // The decoder admitted the raster only within the remaining budget, so this never goes below zero.
            remaining -= (long)raster.Structure.Payload.Length * RgbaBytesPerStructureByte;
            frames.Add(new AssetImageFrame(label, texture.Width, texture.Height, texture.Rgba));
        }

        if (frames.Count == 0)
        {
            return Stated(skippedCount == 0
                ? DocumentText.Resource(EmptyKey)
                : Skipped(skipped, skippedCount, dictionary.Rasters.Count));
        }

        return new AssetImageDecoding.ImageDecode(frames.AsReadOnly(), null, null)
        {
            Diagnostic = skippedCount == 0 ? null : Skipped(skipped, skippedCount, dictionary.Rasters.Count)
        };
    }

    /// <summary>A decode with no frame and a stated reason.</summary>
    /// <param name="reason">The reason.</param>
    /// <returns>The decode.</returns>
    private static AssetImageDecoding.ImageDecode Stated(DocumentText reason)
    {
        return new AssetImageDecoding.ImageDecode(Array.Empty<AssetImageFrame>(), null, null)
        {
            Diagnostic = reason
        };
    }

    /// <summary>
    ///     The skipped rasters: their count, the dictionary's rasters, and the listed ones as "label: reason" separated by
    ///     "; " (<see cref="RastersUndecodedKey" />), with the count of the rest when more were skipped than are listed
    ///     (<see cref="RastersUndecodedMoreKey" />).
    /// </summary>
    /// <param name="listed">The first skipped rasters, "label: reason", at most <see cref="MaximumNamesListed" />.</param>
    /// <param name="skippedCount">The skipped rasters in all.</param>
    /// <param name="rasters">The rasters of the dictionary.</param>
    /// <returns>The text.</returns>
    private static DocumentText Skipped(List<string> listed, int skippedCount, int rasters)
    {
        var names = string.Join("; ", listed);
        return skippedCount > listed.Count
            ? DocumentText.Resource(RastersUndecodedMoreKey, skippedCount, rasters, names, skippedCount - listed.Count)
            : DocumentText.Resource(RastersUndecodedKey, skippedCount, rasters, names);
    }
}
