namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Paints the frames of a multi-frame picture into one sheet image at the places a
///     <see cref="SpriteSheetLayout" /> gives them.
///     <para>
///         Pixels are copied as whole 4-byte units and never converted, so the same call composes straight RGBA
///         for a decoder and premultiplied BGRA for the preview surface. Every byte no frame covers (gutters,
///         cell margins around a smaller frame, unused cells in the last row) is zero, which is transparent in
///         both layouts.
///     </para>
/// </summary>
internal static class SpriteSheetComposer
{
    /// <summary>Bytes per pixel in both the frames and the sheet.</summary>
    internal const int BytesPerPixel = 4;

    /// <summary>Copies every frame into its cell of a new, otherwise transparent sheet.</summary>
    /// <param name="layout">The layout, normally from <see cref="SpriteSheetLayout.ForViewport" /> over these frames' sizes.</param>
    /// <param name="frames">
    ///     Each frame's width, height and <c>width * height * 4</c> pixel bytes, in layout order. The arrays are
    ///     only read.
    /// </param>
    /// <returns>A new <c>layout.Width * layout.Height * 4</c> byte sheet.</returns>
    /// <exception cref="ArgumentException">
    ///     The frame count differs from the layout's, the layout cannot hold its frames, or a frame's byte count
    ///     does not match its size.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">A frame has no size or is larger than its cell.</exception>
    internal static byte[] Compose(SpriteSheetLayout layout, IReadOnlyList<(int Width, int Height, byte[] Pixels)> frames)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(frames);
        if (frames.Count != layout.FrameCount)
        {
            throw new ArgumentException("The frames do not match the layout's frame count.", nameof(frames));
        }

        if (layout.Columns <= 0 || layout.Rows <= 0 || layout.CellWidth <= 0 || layout.CellHeight <= 0 ||
            layout.Gutter < 0 || (long)layout.Columns * layout.Rows < layout.FrameCount)
        {
            throw new ArgumentException("The layout cannot hold its frames.", nameof(layout));
        }

        var sheetStride = checked(layout.Width * BytesPerPixel);
        var sheet = new byte[checked(sheetStride * layout.Height)];
        for (var index = 0; index < frames.Count; index++)
        {
            var (width, height, pixels) = frames[index];
            var (x, y) = layout.FrameOrigin(index, width, height);
            if (pixels is null || (long)width * height * BytesPerPixel != pixels.Length)
            {
                throw new ArgumentException("A frame's pixel bytes do not match its size.", nameof(frames));
            }

            var rowBytes = width * BytesPerPixel;
            for (var row = 0; row < height; row++)
            {
                pixels.AsSpan(row * rowBytes, rowBytes)
                    .CopyTo(sheet.AsSpan(((y + row) * sheetStride) + (x * BytesPerPixel), rowBytes));
            }
        }

        return sheet;
    }
}
