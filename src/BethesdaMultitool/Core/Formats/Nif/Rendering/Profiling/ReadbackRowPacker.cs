namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Profiling;

/// <summary>
///     Packs the rows of a GPU texture readback, each row padded out to the copy footprint's row pitch, into one
///     tightly packed buffer. The D3D12 caller maps the readback and passes the mapped bytes as a span; keeping the
///     row arithmetic here, free of any device, is what lets it be tested for real.
/// </summary>
internal static class ReadbackRowPacker
{
    /// <summary>Copies <paramref name="rowCount" /> rows of <paramref name="rowBytes" /> bytes, dropping the padding.</summary>
    /// <param name="source">The mapped readback, starting at row 0.</param>
    /// <param name="rowBytes">Meaningful bytes per row: the image width times the bytes per pixel.</param>
    /// <param name="rowPitch">Distance in bytes between the starts of consecutive rows (the footprint's row pitch).</param>
    /// <param name="rowCount">Number of rows: the image height.</param>
    /// <returns>A new array of exactly <paramref name="rowBytes" /> times <paramref name="rowCount" /> bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     A dimension is not positive, the pitch is shorter than a row, or the packed image exceeds one array.
    /// </exception>
    /// <exception cref="ArgumentException"><paramref name="source" /> ends before the last row's bytes.</exception>
    internal static byte[] Pack(ReadOnlySpan<byte> source, int rowBytes, int rowPitch, int rowCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rowBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rowCount);
        ArgumentOutOfRangeException.ThrowIfLessThan(rowPitch, rowBytes);

        // The final row needs only its own bytes, never its trailing padding. Wide products keep malformed
        // dimensions from wrapping into an apparently valid range.
        var requiredBytes = ((long)(rowCount - 1) * rowPitch) + rowBytes;
        if (source.Length < requiredBytes)
        {
            throw new ArgumentException("The readback ends before the last row at the stated pitch.", nameof(source));
        }

        var packedBytes = (long)rowBytes * rowCount;
        if (packedBytes > Array.MaxLength)
        {
            throw new ArgumentOutOfRangeException(
                nameof(rowCount), rowCount, "The packed image does not fit in one managed array.");
        }

        // requiredBytes <= source.Length <= int.MaxValue bounds every row offset below, and packedBytes bounds
        // every destination offset, so the int products cannot overflow.
        var packed = new byte[packedBytes];
        for (var row = 0; row < rowCount; row++)
        {
            source.Slice(row * rowPitch, rowBytes).CopyTo(packed.AsSpan(row * rowBytes, rowBytes));
        }

        return packed;
    }
}
