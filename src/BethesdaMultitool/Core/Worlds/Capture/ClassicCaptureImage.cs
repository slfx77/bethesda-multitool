using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Png;
using ImageMagick;

namespace BethesdaMultitool.Core.Worlds.Capture;

/// <summary>
///     One classic world capture as the parity gate compares it: the receipt, the decoded RGBA8 pixels, and the digests
///     measured from the file and the pixels (which the comparer checks against the digests the receipt recorded).
/// </summary>
internal sealed class ClassicCaptureImage
{
    /// <summary>The receipt beside a capture PNG: the PNG's own path plus this suffix.</summary>
    internal const string ReceiptSuffix = ".capture.json";

    /// <summary>The largest PNG read: 80 MiB, the bound the capture itself re-opens a PNG under.</summary>
    internal const long MaximumPngBytes = 80L * 1024 * 1024;

    /// <summary>The largest receipt read: 16 MiB, far above the 92 KB of the largest retail receipt (a city exterior).</summary>
    internal const long MaximumReceiptBytes = 16L * 1024 * 1024;

    /// <summary>The largest side decoded: 4,096 pixels, the capture's own largest side.</summary>
    internal const int MaximumDimension = 4096;

    private const int BytesPerPixel = 4;

    private readonly byte[] _rgba;

    /// <summary>Creates a capture from its parts, measuring the pixels' digest.</summary>
    /// <param name="pngPath">The PNG's path, for reports.</param>
    /// <param name="receipt">The receipt.</param>
    /// <param name="pngSha256">The SHA-256 measured from the PNG file's bytes.</param>
    /// <param name="width">The decoded width.</param>
    /// <param name="height">The decoded height.</param>
    /// <param name="rgba">The decoded RGBA8 pixels, row-major from the top-left corner; kept, not copied.</param>
    /// <exception cref="ArgumentException">The pixels do not hold exactly width x height RGBA8 pixels.</exception>
    internal ClassicCaptureImage(string pngPath, ClassicCaptureReceipt receipt, string pngSha256, int width, int height,
        byte[] rgba)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pngPath);
        ArgumentNullException.ThrowIfNull(receipt);
        ArgumentException.ThrowIfNullOrWhiteSpace(pngSha256);
        ArgumentNullException.ThrowIfNull(rgba);
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        if ((long)width * height * BytesPerPixel != rgba.LongLength)
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"The pixels hold {rgba.LongLength} bytes, not the {(long)width * height * BytesPerPixel} of a {width}x{height} RGBA8 image."),
                nameof(rgba));
        PngPath = pngPath;
        Receipt = receipt;
        PngSha256 = pngSha256;
        Width = width;
        Height = height;
        _rgba = rgba;
        RgbaSha256 = Convert.ToHexStringLower(SHA256.HashData(rgba));
    }

    /// <summary>The PNG's path.</summary>
    internal string PngPath { get; }

    /// <summary>The receipt.</summary>
    internal ClassicCaptureReceipt Receipt { get; }

    /// <summary>The SHA-256 measured from the PNG file's bytes.</summary>
    internal string PngSha256 { get; }

    /// <summary>The SHA-256 measured from the decoded RGBA8 pixels, lowercase.</summary>
    internal string RgbaSha256 { get; }

    /// <summary>The decoded width, in pixels.</summary>
    internal int Width { get; }

    /// <summary>The decoded height, in pixels.</summary>
    internal int Height { get; }

    /// <summary>The decoded RGBA8 pixels, row-major from the top-left corner.</summary>
    internal ReadOnlySpan<byte> Rgba => _rgba;

    /// <summary>The receipt path of a capture PNG.</summary>
    /// <param name="pngPath">The PNG.</param>
    /// <returns>The PNG's path plus <see cref="ReceiptSuffix" />.</returns>
    internal static string ReceiptPathFor(string pngPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pngPath);
        return pngPath + ReceiptSuffix;
    }

    /// <summary>Reads a capture PNG and the receipt beside it, both bounded, and decodes the pixels.</summary>
    /// <param name="pngPath">The capture PNG.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The capture.</returns>
    /// <exception cref="IOException">A file is missing or cannot be read.</exception>
    /// <exception cref="InvalidDataException">
    ///     A file is empty or over its bound, the receipt is not a capture receipt, or the PNG is not a PNG, is larger than
    ///     <see cref="MaximumDimension" /> on a side, or cannot be decoded.
    /// </exception>
    internal static async Task<ClassicCaptureImage> LoadAsync(string pngPath, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pngPath);
        var fullPath = Path.GetFullPath(pngPath);
        var receiptBytes = await ReadBoundedAsync(ReceiptPathFor(fullPath), MaximumReceiptBytes, cancellationToken)
            .ConfigureAwait(false);
        var receipt = ClassicCaptureReceipt.Parse(receiptBytes);
        var pngBytes = await ReadBoundedAsync(fullPath, MaximumPngBytes, cancellationToken).ConfigureAwait(false);
        var pngSha256 = Convert.ToHexStringLower(SHA256.HashData(pngBytes));
        var info = PngImageDecoder.ReadInfo(pngBytes) ??
                   throw new InvalidDataException("'" + fullPath + "' is not a PNG image.");
        if (info.Width > MaximumDimension || info.Height > MaximumDimension)
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"'{fullPath}' is {info.Width}x{info.Height}; a capture is at most {MaximumDimension} pixels on a side."));
        try
        {
            var decoded = PngImageDecoder.Decode(pngBytes);
            return new ClassicCaptureImage(fullPath, receipt, pngSha256, decoded.Width, decoded.Height, decoded.Pixels);
        }
        catch (MagickException exception)
        {
            throw new InvalidDataException("'" + fullPath + "' could not be decoded: " + exception.Message, exception);
        }
    }

    /// <summary>Reads a whole nonempty file no larger than a bound.</summary>
    /// <param name="path">The file.</param>
    /// <param name="maximumBytes">The bound, inclusive.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The bytes.</returns>
    private static async Task<byte[]> ReadBoundedAsync(string path, long maximumBytes,
        CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (stream.Length is <= 0 || stream.Length > maximumBytes)
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"'{path}' holds {stream.Length} bytes; a capture file must hold 1 to {maximumBytes}."));
        var bytes = new byte[stream.Length];
        await stream.ReadExactlyAsync(bytes, cancellationToken).ConfigureAwait(false);
        return bytes;
    }
}
