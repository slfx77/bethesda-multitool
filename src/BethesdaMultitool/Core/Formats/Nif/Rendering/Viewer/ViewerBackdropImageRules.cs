using System.Globalization;
using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

/// <summary>
///     The rules of a Viewer background image: which files are taken, the size bounds, the copy's name in the app's
///     folder, the size the picture is decoded at, and the one fit (fill the view, centered, cropped). Ours: no game
///     draws a picture behind a standalone model.
/// </summary>
internal static class ViewerBackdropImageRules
{
    /// <summary>The largest file taken: 32 MiB.</summary>
    internal const long MaxFileBytes = 32L * 1024 * 1024;

    /// <summary>
    ///     The largest side a file may declare, in pixels: 8,192, so the decoder's whole frame stays at about 256 MiB
    ///     at worst before it is scaled (fix list S3; the peak is not measured, LOOK.md).
    /// </summary>
    internal const int MaxSourceSide = 8_192;

    /// <summary>The long side the picture is decoded at, at most, in pixels (16 MiB of pixels at most).</summary>
    internal const int MaxTextureSide = 2_048;

    /// <summary>The folder beside the app's <c>workflows.json</c> that holds the copy.</summary>
    internal const string FolderName = "ViewerBackground";

    private const string CopyPrefix = "background-";
    private const int CopyIdDigits = 16;

    /// <summary>The extensions taken, lower case, as the file picker lists them.</summary>
    internal static readonly string[] Extensions = [".png", ".jpg", ".jpeg", ".bmp"];

    /// <summary>
    ///     Whether <paramref name="name" /> is a copy's name as the app writes it: <c>background-</c>, sixteen
    ///     lower-case hexadecimal digits and one of <see cref="Extensions" />, nothing else (no folder, no other
    ///     characters).
    /// </summary>
    /// <param name="name">The stored name.</param>
    /// <returns>True when it is one.</returns>
    internal static bool IsStoredFileName(string? name)
    {
        if (name is null || !name.StartsWith(CopyPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        var dot = name.IndexOf('.', StringComparison.Ordinal);
        if (dot != CopyPrefix.Length + CopyIdDigits)
        {
            return false;
        }

        var digits = name.AsSpan(CopyPrefix.Length, CopyIdDigits);
        foreach (var digit in digits)
        {
            if (!char.IsAsciiHexDigitLower(digit))
            {
                return false;
            }
        }

        return Extensions.Contains(name[dot..], StringComparer.Ordinal);
    }

    /// <summary>A new copy's name for a chosen file of this extension.</summary>
    /// <param name="sourcePath">The chosen file.</param>
    /// <param name="id">Any 64-bit value; the app passes a random one.</param>
    /// <returns>A name <see cref="IsStoredFileName" /> takes.</returns>
    /// <exception cref="ArgumentException">The file's extension is not one of <see cref="Extensions" />.</exception>
    internal static string NewStoredFileName(string sourcePath, ulong id)
    {
        var extension = Path.GetExtension(sourcePath).ToLowerInvariant();
        if (!Extensions.Contains(extension, StringComparer.Ordinal))
        {
            throw new ArgumentException("Not a PNG, JPEG or BMP file.", nameof(sourcePath));
        }

        return CopyPrefix + id.ToString("x16", CultureInfo.InvariantCulture) + extension;
    }

    /// <summary>
    ///     Checks a file before it is copied or decoded: there, a taken extension (case ignored), at most
    ///     <see cref="MaxFileBytes" />. Reads the directory entry only.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <returns>The first problem found, or <see cref="ViewerBackdropImageProblem.None" />.</returns>
    internal static ViewerBackdropImageProblem CheckFile(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var file = new FileInfo(path);
        if (!file.Exists)
        {
            return ViewerBackdropImageProblem.Missing;
        }

        if (!Extensions.Contains(file.Extension.ToLowerInvariant(), StringComparer.Ordinal))
        {
            return ViewerBackdropImageProblem.Format;
        }

        return file.Length > MaxFileBytes ? ViewerBackdropImageProblem.TooLarge : ViewerBackdropImageProblem.None;
    }

    /// <summary>Checks the size a file declares, before its pixels are decoded.</summary>
    /// <param name="width">Declared width.</param>
    /// <param name="height">Declared height.</param>
    /// <returns>Unreadable for an empty side, TooLarge over the bound, else None.</returns>
    internal static ViewerBackdropImageProblem CheckDimensions(long width, long height)
    {
        if (width < 1 || height < 1)
        {
            return ViewerBackdropImageProblem.Unreadable;
        }

        return width > MaxSourceSide || height > MaxSourceSide
            ? ViewerBackdropImageProblem.TooLarge
            : ViewerBackdropImageProblem.None;
    }

    /// <summary>
    ///     The size the picture is decoded at: its own when its long side is at most <see cref="MaxTextureSide" />,
    ///     else scaled down to that long side with its proportions kept (each side rounded, at least 1).
    /// </summary>
    /// <param name="width">The file's width, 1 or more.</param>
    /// <param name="height">The file's height, 1 or more.</param>
    /// <returns>The decoded size.</returns>
    internal static (int Width, int Height) TextureSize(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        var longSide = Math.Max(width, height);
        if (longSide <= MaxTextureSide)
        {
            return (width, height);
        }

        var scale = MaxTextureSide / (double)longSide;
        return (Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)));
    }

    /// <summary>
    ///     Composes decoded straight-alpha pixels (R, G, B, A) over the app's navy (#1A1A2E) in place and makes them
    ///     opaque (fix list S2): a transparent area shows the navy the previews have when nothing is set. Each color
    ///     channel becomes (c x a + n x (255 - a) + 127) / 255 in whole numbers, on the display sRGB values as stored.
    /// </summary>
    /// <param name="rgba">The pixels; four bytes each.</param>
    /// <exception cref="ArgumentException">The length is not a multiple of four.</exception>
    internal static void ComposeOverNavy(byte[] rgba)
    {
        ArgumentNullException.ThrowIfNull(rgba);
        if (rgba.Length % 4 != 0)
        {
            throw new ArgumentException("Not whole R, G, B, A pixels.", nameof(rgba));
        }

        const int navyRed = (int)((ViewerBackdrop.NavyRgb >> 16) & 0xFF);
        const int navyGreen = (int)((ViewerBackdrop.NavyRgb >> 8) & 0xFF);
        const int navyBlue = (int)(ViewerBackdrop.NavyRgb & 0xFF);
        for (var i = 0; i < rgba.Length; i += 4)
        {
            int alpha = rgba[i + 3];
            if (alpha == 255)
            {
                continue;
            }

            var under = 255 - alpha;
            rgba[i] = (byte)(((rgba[i] * alpha) + (navyRed * under) + 127) / 255);
            rgba[i + 1] = (byte)(((rgba[i + 1] * alpha) + (navyGreen * under) + 127) / 255);
            rgba[i + 2] = (byte)(((rgba[i + 2] * alpha) + (navyBlue * under) + 127) / 255);
            rgba[i + 3] = 255;
        }
    }

    /// <summary>
    ///     The fill rule:the part of the picture a view shows, as texture coordinates (left, top, right, bottom). The
    ///     picture keeps its proportions, covers the whole view and is centered; what does not fit is cropped evenly
    ///     from both sides of the long axis. A view or picture with an empty side shows the whole picture.
    /// </summary>
    /// <param name="imageWidth">Picture width.</param>
    /// <param name="imageHeight">Picture height.</param>
    /// <param name="viewWidth">View width in pixels.</param>
    /// <param name="viewHeight">View height in pixels.</param>
    /// <returns>(u0, v0, u1, v1), each 0 to 1.</returns>
    internal static Vector4 FillCrop(int imageWidth, int imageHeight, uint viewWidth, uint viewHeight)
    {
        if (imageWidth < 1 || imageHeight < 1 || viewWidth == 0 || viewHeight == 0)
        {
            return new Vector4(0f, 0f, 1f, 1f);
        }

        var imageAspect = imageWidth / (double)imageHeight;
        var viewAspect = viewWidth / (double)viewHeight;
        if (imageAspect > viewAspect)
        {
            var shown = viewAspect / imageAspect;
            var left = (1.0 - shown) / 2.0;
            return new Vector4((float)left, 0f, (float)(left + shown), 1f);
        }

        var shownHeight = imageAspect / viewAspect;
        var top = (1.0 - shownHeight) / 2.0;
        return new Vector4(0f, (float)top, 1f, (float)(top + shownHeight));
    }
}
