using System.Globalization;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Formats the Details view's cells in the display language: sizes in binary units, dates in local time,
///     dimensions, frame counts, durations, the source layer's name and the file's folder. An unknown value formats
///     as empty text, which is
///     what a row the loader has not reached, or a kind nothing measures, shows. Sorting never reads this text; it uses
///     <see cref="AssetGalleryRowValues" />.
/// </summary>
internal static class AssetGalleryCells
{
    /// <summary>The resource key of a size below one KiB: <c>{0:N0} B</c>.</summary>
    internal const string BytesKey = "AssetDetails_SizeBytes";

    /// <summary>The resource key of a size in KiB: <c>{0:N1} KB</c>.</summary>
    internal const string KilobytesKey = "AssetDetails_SizeKilobytes";

    /// <summary>The resource key of a size in MiB: <c>{0:N1} MB</c>.</summary>
    internal const string MegabytesKey = "AssetDetails_SizeMegabytes";

    /// <summary>The resource key of a size in GiB and above: <c>{0:N1} GB</c>.</summary>
    internal const string GigabytesKey = "AssetDetails_SizeGigabytes";

    /// <summary>The resource key of a width and height: <c>{0:N0} × {1:N0}</c>.</summary>
    internal const string DimensionsKey = "AssetDetails_DimensionsValue";

    /// <summary>The resource key of a tile's line under the name: <c>{0}; {1}</c>, a kind and an abbreviated size.</summary>
    internal const string KindAndSizeKey = "AssetGallery_KindAndSize";

    private const long Kibibyte = 1024;
    private const long Mebibyte = Kibibyte * 1024;
    private const long Gibibyte = Mebibyte * 1024;

    /// <summary>The path separators a source label may use on any host.</summary>
    private static readonly char[] Separators = ['\\', '/'];

    /// <summary>
    ///     A size as Explorer abbreviates it, in binary units: whole bytes below 1 KiB, otherwise one decimal of the
    ///     largest unit not above it (1,536 bytes read 1.5 KB).
    /// </summary>
    /// <param name="bytes">The size the source reports.</param>
    /// <param name="catalog">The display catalog, which supplies the unit captions and the number culture.</param>
    /// <returns>The cell text.</returns>
    internal static string Size(long bytes, IStringCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        return bytes switch
        {
            < Kibibyte => catalog.Format(BytesKey, bytes),
            < Mebibyte => catalog.Format(KilobytesKey, bytes / (double)Kibibyte),
            < Gibibyte => catalog.Format(MegabytesKey, bytes / (double)Mebibyte),
            _ => catalog.Format(GigabytesKey, bytes / (double)Gibibyte)
        };
    }

    /// <summary>
    ///     The one line under a gallery tile's name: the kind and the size as <see cref="Size" /> abbreviates it
    ///     ("Video; 336.9 MB"). The tile is 112 DIP wide and draws this line once, so the decoded size, the frame count,
    ///     the duration and the exact byte count are left to the tooltip, the list row and the Details columns; with
    ///     them the line was cut after about twenty characters.
    /// </summary>
    /// <param name="kindLabel">The current-language name of the file's kind.</param>
    /// <param name="bytes">The size the source reports.</param>
    /// <param name="catalog">The display catalog.</param>
    /// <returns>The tile's line.</returns>
    internal static string TileCaption(string kindLabel, long bytes, IStringCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(kindLabel);
        ArgumentNullException.ThrowIfNull(catalog);
        return catalog.Format(KindAndSizeKey, kindLabel, Size(bytes, catalog));
    }

    /// <summary>A source-stated last write time in the viewer's time zone, in the display culture's short date and time.</summary>
    /// <param name="utc">The stated time in UTC, or null when the source states none.</param>
    /// <param name="culture">The display culture.</param>
    /// <param name="zone">The time zone to show the time in; the GUI passes the local zone.</param>
    /// <returns>The cell text, or empty for an unknown time.</returns>
    internal static string Modified(DateTime? utc, CultureInfo culture, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(culture);
        ArgumentNullException.ThrowIfNull(zone);
        if (utc is not { } value)
        {
            return string.Empty;
        }

        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(value, DateTimeKind.Utc), zone);
        return local.ToString("g", culture);
    }

    /// <summary>The decoded first frame's stored width and height.</summary>
    /// <param name="image">What the loader decoded, or null before or without a decode.</param>
    /// <param name="catalog">The display catalog.</param>
    /// <returns>The cell text, or empty when unknown.</returns>
    internal static string Dimensions(AssetImageInfo? image, IStringCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        return image is null ? string.Empty : catalog.Format(DimensionsKey, image.Width, image.Height);
    }

    /// <summary>The decoded frame count.</summary>
    /// <param name="image">What the loader decoded, or null before or without a decode.</param>
    /// <param name="culture">The display culture.</param>
    /// <returns>The cell text, or empty when unknown.</returns>
    internal static string Frames(AssetImageInfo? image, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        return image is null ? string.Empty : image.FrameCount.ToString("N0", culture);
    }

    /// <summary>
    ///     A movie's running time as minutes, seconds and a tenth (<c>0:05.1</c>), with hours in front from one hour
    ///     (<c>1:02:05.0</c>). The tenth is rounded UP exactly as the tile caption rounds it
    ///     (<see cref="AssetVideoPosterSource.CaptionDuration" />), so the two never disagree.
    /// </summary>
    /// <param name="duration">The running time, or null when unknown.</param>
    /// <param name="culture">The display culture, which supplies the decimal separator.</param>
    /// <returns>The cell text, or empty when unknown.</returns>
    internal static string Duration(TimeSpan? duration, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        if (duration is not { } value || value < TimeSpan.Zero)
        {
            return string.Empty;
        }

        var shown = AssetVideoPosterSource.CaptionDuration(value);
        var hours = (long)Math.Floor(shown.TotalHours);
        var tenths = shown.Milliseconds / 100;
        var separator = culture.NumberFormat.NumberDecimalSeparator;
        return hours > 0
            ? string.Create(culture, $"{hours}:{shown.Minutes:00}:{shown.Seconds:00}{separator}{tenths}")
            : string.Create(culture, $"{shown.Minutes}:{shown.Seconds:00}{separator}{tenths}");
    }

    /// <summary>
    ///     The name of the layer a file comes from: the archive's file name, or the loose folder's own name. Both
    ///     separators are honored so a Windows label reads the same on every host.
    /// </summary>
    /// <param name="label">The VFS source label: an archive path or a loose root.</param>
    /// <returns>The last path segment, or empty for an empty label.</returns>
    internal static string Source(string label)
    {
        ArgumentNullException.ThrowIfNull(label);
        var trimmed = label.TrimEnd(Separators);
        var separator = trimmed.LastIndexOfAny(Separators);
        return separator < 0 ? trimmed : trimmed[(separator + 1)..];
    }

    /// <summary>
    ///     The Folder cell: the source-relative path of the folder that holds the file, the parent's own path, so no
    ///     text is made per row.
    /// </summary>
    /// <param name="node">A listed node.</param>
    /// <returns>Its parent's virtual path; empty for a file at the source root and for an actor.</returns>
    internal static string Folder(AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (node.Kind == AssetNodeKind.Actor || node.Parent is not { } parent)
        {
            return string.Empty;
        }

        return parent.VirtualPath;
    }
}
