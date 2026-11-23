using BethesdaMultitool.Core.Formats.Dds;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>Fits the first DDS surface from encoded strips without allocating a full-size RGBA image for a tile.</summary>
internal sealed class DdsThumbnailSurface(int cellPixels, CancellationToken cancellationToken)
{
    private const int BlockRows = 4;
    private const int MaxStripBytes = 4 * 1024 * 1024;

    internal DecodedTexture? Decode(byte[] data, int offset, int width, int height,
        Func<byte[], int, int, int, byte[]?> decodeLevel, Func<int, int, int> encodedSize)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // A whole block row is the smallest independently decodable band in BC1–7.
        // Bound its RGBA working buffer before asking any level codec for 32-bit sizes.
        if ((long)width * BlockRows * ThumbnailScaler.BytesPerPixel > MaxStripBytes)
        {
            return null;
        }

        var lastRows = height % BlockRows;
        var baseBytes = (long)(height / BlockRows) * encodedSize(width, BlockRows)
            + (lastRows == 0 ? 0 : encodedSize(width, lastRows));
        if (baseBytes > data.Length - offset)
        {
            return null;
        }

        var longest = Math.Max(width, height);
        if (longest <= cellPixels)
        {
            // Preserve the underlying RGB of unscaled transparent pixels. Fit handles whole-factor enlargement.
            if ((long)width * height > Array.MaxLength / ThumbnailScaler.BytesPerPixel)
            {
                return null;
            }
            var pixels = decodeLevel(data, offset, width, height);
            return pixels is null ? null : DecodedTexture.FromBaseLevel(pixels, width, height, false);
        }

        var (tileWidth, tileHeight) = ThumbnailScaler.ReducedSize(width, height, cellPixels);
        if ((long)tileWidth * tileHeight > Array.MaxLength / ThumbnailScaler.BytesPerPixel)
        {
            return null;
        }
        var output = new byte[tileWidth * tileHeight * ThumbnailScaler.BytesPerPixel];
        var boxes = new ThumbnailScaler.PixelBox[tileWidth];
        var columns = new int[tileWidth + 1];
        for (var x = 0; x <= tileWidth; x++)
        {
            columns[x] = (int)((long)x * width / tileWidth) * ThumbnailScaler.BytesPerPixel;
        }

        var rowsPerStrip = Math.Min(64, MaxStripBytes / (width * ThumbnailScaler.BytesPerPixel)) / BlockRows * BlockRows;
        var tileY = 0;
        var nextBoundary = height / tileHeight;
        var sourceTop = 0;
        while (sourceTop < height)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var rows = Math.Min(rowsPerStrip, height - sourceTop);
            if (decodeLevel(data, offset, width, rows) is not { } strip)
            {
                return null;
            }

            for (var y = 0; y < rows; y++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var rowOffset = y * width * ThumbnailScaler.BytesPerPixel;
                for (var x = 0; x < tileWidth; x++)
                {
                    boxes[x].Add(strip.AsSpan(rowOffset + columns[x], columns[x + 1] - columns[x]));
                }
                if (sourceTop + y + 1 == nextBoundary)
                {
                    var target = tileY * tileWidth * ThumbnailScaler.BytesPerPixel;
                    foreach (ref var box in boxes.AsSpan())
                    {
                        box.Write(output.AsSpan(target));
                        box = default;
                        target += ThumbnailScaler.BytesPerPixel;
                    }
                    tileY++;
                    nextBoundary = tileY < tileHeight ? (int)((tileY + 1L) * height / tileHeight) : height;
                }
            }
            offset += encodedSize(width, rows);
            sourceTop += rows;
        }

        return DecodedTexture.FromBaseLevel(output, tileWidth, tileHeight, false);
    }
}
