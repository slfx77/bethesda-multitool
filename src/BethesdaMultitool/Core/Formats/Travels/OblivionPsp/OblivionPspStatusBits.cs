namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     The status array of an Oblivion PSP conversation or quest: two bits per element, element e in byte e / 4 at bits
///     2 (e mod 4) and 2 (e mod 4) + 1. Inferred from the array sizes (ceil(n / 4) bytes for n elements) and from where
///     the set bits fall, and held by the layout study's check C11 on every retail resource with status bytes
///     (docs/formats/reference/oblivion-psp.md, "Oblivion PSP: conversation and quest resources").
/// </summary>
internal static class OblivionPspStatusBits
{
    /// <summary>The status of one element, 0 to 3.</summary>
    /// <param name="bytes">The status array.</param>
    /// <param name="element">The element number.</param>
    /// <returns>The two bits.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     The element is negative or past the bytes: callers bound it by the element count.
    /// </exception>
    public static byte Get(ReadOnlySpan<byte> bytes, int element)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(element);
        if (element / 4 >= bytes.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(element), element,
                "The element lies past the status bytes.");
        }

        return (byte)((bytes[element / 4] >> (2 * (element % 4))) & 3);
    }
}
